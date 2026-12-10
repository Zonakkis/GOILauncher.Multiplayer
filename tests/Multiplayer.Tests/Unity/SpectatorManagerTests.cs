using System.Collections.Generic;
using Autofac;
using FluentAssertions;
using GOILauncher.Multiplayer.Client.Events;
using GOILauncher.Multiplayer.Client.Services;
using GOILauncher.Multiplayer.Core.Data.Models;
using GOILauncher.Multiplayer.Core.Event;
using GOILauncher.Multiplayer.Core.Log;
using GOILauncher.Multiplayer.Unity;
using GOILauncher.Multiplayer.Unity.Events;
using GOILauncher.Multiplayer.Unity.Models;
using GOILauncher.Multiplayer.Unity.Player;
using GOILauncher.Multiplayer.Unity.Spectating;
using Moq;
using NUnit.Framework;

namespace GOILauncher.Multiplayer.Tests.Unity
{
    [TestFixture]
    public class SpectatorManagerTests
    {
        private const int LocalId = 7;

        private ClientEventBus _eventBus;
        private Mock<IGameManager> _gameManager;
        private StubPlayerService _playerService;
        private StubPlayerManager _playerManager;
        private SpectatorManager _spectator;
        private List<SpectateStateChangedEvent> _events;

        [SetUp]
        public void Setup()
        {
            _eventBus = new ClientEventBus(new Mock<ILogger<EventBus>>().Object);
            _gameManager = new Mock<IGameManager>();
            _gameManager.SetupGet(g => g.IsInGame).Returns(true);
            _playerService = new StubPlayerService();
            _playerService.SetLocalPlayerInfo(new PlayerInfo(LocalId, "me", Platform.PC, PlayerStatus.Playing));
            _playerService.Add(_playerService.LocalPlayer);
            _playerManager = new StubPlayerManager();

            _spectator = new SpectatorManager(
                _eventBus,
                _gameManager.Object,
                _playerService,
                _playerManager,
                new Mock<ILogger<SpectatorManager>>().Object);
            ((IStartable)_spectator).Start();

            _events = new List<SpectateStateChangedEvent>();
            _eventBus.Subscribe<SpectateStateChangedEvent>(e => _events.Add(e));
        }

        [Test]
        public void StartSpectating_RequiresInGame_PlayingRemoteWithInstance()
        {
            _playerService.Add(new PlayerInfo(2, "alice", Platform.PC, PlayerStatus.Playing));
            _playerService.Add(new PlayerInfo(3, "bob", Platform.PC, PlayerStatus.NotInGame));
            _playerService.Add(new PlayerInfo(4, "carol", Platform.PC, PlayerStatus.Spectating));
            _playerManager.RemoteIds.Add(3);
            _playerManager.RemoteIds.Add(4);

            // 尚无远端实例时不可旁观
            _spectator.CanSpectate(2).Should().BeFalse();
            _spectator.StartSpectating(2).Should().BeFalse();
            // 非 Playing 状态不可旁观
            _spectator.CanSpectate(3).Should().BeFalse();
            _spectator.CanSpectate(4).Should().BeFalse();
            // 不能旁观自己
            _spectator.CanSpectate(LocalId).Should().BeFalse();

            // 分配实例后可以旁观
            _playerManager.RemoteIds.Add(2);
            _spectator.CanSpectate(2).Should().BeTrue();
            _spectator.StartSpectating(2).Should().BeTrue();

            _spectator.IsSpectating.Should().BeTrue();
            _spectator.TargetPlayerId.Should().Be(2);
            _playerService.LocalPlayer.Status.Should().Be(PlayerStatus.Spectating);
            _playerService.StatusChanges.Should().Equal(PlayerStatus.Spectating);
            _events.Should().ContainSingle();
            _events[0].IsSpectating.Should().BeTrue();
            _events[0].WasSpectating.Should().BeFalse();
            _events[0].TargetPlayerId.Should().Be(2);
        }

        [Test]
        public void StartSpectating_LocalPlayerIdZero_IsAllowedWhenInRoom()
        {
            _playerService.SetLocalPlayerInfo(new PlayerInfo(0, "first-peer", Platform.PC, PlayerStatus.Playing));
            _playerService.Add(_playerService.LocalPlayer);
            AddPlayingRemote(1);

            _spectator.CanSpectate(0).Should().BeFalse();
            _spectator.CanSpectate(1).Should().BeTrue();
            _spectator.StartSpectating(1).Should().BeTrue();
            _spectator.TargetPlayerId.Should().Be(1);

            _spectator.StopSpectating();
            _playerService.LocalMembershipId = 0;
            _spectator.CanSpectate(1).Should().BeFalse();
        }

        [Test]
        public void StartSpectating_OutsideGameplayScene_IsRejected()
        {
            _gameManager.SetupGet(g => g.IsInGame).Returns(false);
            AddPlayingRemote(2);

            _spectator.CanSpectate(2).Should().BeFalse();
            _spectator.StartSpectating(2).Should().BeFalse();
            _spectator.IsSpectating.Should().BeFalse();
        }

        [Test]
        public void SwitchingTarget_KeepsSpectatingStatusWithoutDuplicateStatusUpdate()
        {
            AddPlayingRemote(2);
            AddPlayingRemote(5);
            AddPlayingRemote(9);

            _spectator.StartSpectating(2).Should().BeTrue();
            _events.Clear();
            _playerService.StatusChanges.Clear();

            _spectator.SwitchTarget(1).Should().BeTrue();
            _spectator.TargetPlayerId.Should().Be(5);
            _playerService.StatusChanges.Should().BeEmpty();
            _events.Should().ContainSingle();
            _events[0].WasSpectating.Should().BeTrue();
            _events[0].IsSpectating.Should().BeTrue();
            _events[0].TargetPlayerId.Should().Be(5);

            _spectator.SwitchTarget(1).Should().BeTrue();
            _spectator.TargetPlayerId.Should().Be(9);
            _spectator.SwitchTarget(1).Should().BeTrue();
            _spectator.TargetPlayerId.Should().Be(2);
            _spectator.SwitchTarget(-1).Should().BeTrue();
            _spectator.TargetPlayerId.Should().Be(9);
        }

        [Test]
        public void StopSpectating_RestoresPlayingStatusAndPublishesEvent()
        {
            AddPlayingRemote(2);
            _spectator.StartSpectating(2);
            _events.Clear();
            _playerService.StatusChanges.Clear();

            _spectator.StopSpectating();

            _spectator.IsSpectating.Should().BeFalse();
            _spectator.TargetPlayerId.Should().BeNull();
            _playerService.LocalPlayer.Status.Should().Be(PlayerStatus.Playing);
            _playerService.StatusChanges.Should().Equal(PlayerStatus.Playing);
            _events.Should().ContainSingle();
            _events[0].IsSpectating.Should().BeFalse();
            _events[0].WasSpectating.Should().BeTrue();
        }

        [Test]
        public void TargetLeavingRoom_AutoExitsSpectatingAndRestoresPlaying()
        {
            AddPlayingRemote(2);
            AddPlayingRemote(3);
            _spectator.StartSpectating(2);
            _playerService.StatusChanges.Clear();

            // 其他玩家离开不影响当前旁观
            _eventBus.Publish(new PlayerLeftEvent(3, "p3", Platform.PC));
            _spectator.IsSpectating.Should().BeTrue();

            // 被旁观目标离开立即自动退出旁观
            _eventBus.Publish(new PlayerLeftEvent(2, "p2", Platform.PC));
            _spectator.IsSpectating.Should().BeFalse();
            _playerService.LocalPlayer.Status.Should().Be(PlayerStatus.Playing);
        }

        [TestCase(PlayerStatus.NotInGame)]
        [TestCase(PlayerStatus.Spectating)]
        public void TargetBecomingNonPlaying_AutoExitsSpectating(PlayerStatus nextStatus)
        {
            AddPlayingRemote(2);
            _spectator.StartSpectating(2);

            var updated = new PlayerInfo(2, "p2", Platform.PC, nextStatus);
            _playerService.Add(updated);
            _eventBus.Publish(new PlayerStatusChangedEvent(updated, PlayerStatus.Playing));

            _spectator.IsSpectating.Should().BeFalse();
            _playerService.LocalPlayer.Status.Should().Be(PlayerStatus.Playing);
        }

        [Test]
        public void RoomChangeAndGameRestart_AutoExitAndRestorePlaying()
        {
            AddPlayingRemote(2);
            _spectator.StartSpectating(2);

            _eventBus.Publish(new RoomMembershipChangedEvent());
            _spectator.IsSpectating.Should().BeFalse();
            _playerService.LocalPlayer.Status.Should().Be(PlayerStatus.Playing);

            _spectator.StartSpectating(2).Should().BeTrue();
            _eventBus.Publish(new GameRestartedEvent());
            _spectator.IsSpectating.Should().BeFalse();
            _playerService.LocalPlayer.Status.Should().Be(PlayerStatus.Playing);
        }

        [Test]
        public void DisconnectAndGameQuit_AutoExitWithoutForcingPlayingStatus()
        {
            AddPlayingRemote(2);
            _spectator.StartSpectating(2);
            _playerService.StatusChanges.Clear();

            _eventBus.Publish(new ServerDisconnectedEvent("lost"));
            _spectator.IsSpectating.Should().BeFalse();
            _playerService.StatusChanges.Should().BeEmpty();

            _playerService.SetLocalPlayerInfo(new PlayerInfo(LocalId, "me", Platform.PC, PlayerStatus.Playing));
            _spectator.StartSpectating(2).Should().BeTrue();
            _playerService.StatusChanges.Clear();
            _gameManager.SetupGet(g => g.IsInGame).Returns(false);

            _eventBus.Publish(new GameQuitEvent());
            _spectator.IsSpectating.Should().BeFalse();
            _playerService.StatusChanges.Should().BeEmpty();
        }

        [Test]
        public void Dispose_ExitsSpectatingAndNotifiesControllerWithoutSendingPlayingStatus()
        {
            AddPlayingRemote(2);
            _spectator.StartSpectating(2);
            _events.Clear();
            _playerService.StatusChanges.Clear();

            _spectator.Dispose();

            _spectator.IsSpectating.Should().BeFalse();
            _playerService.StatusChanges.Should().BeEmpty();
            _events.Should().ContainSingle(e => !e.IsSpectating && e.WasSpectating);
        }

        private void AddPlayingRemote(int id)
        {
            _playerService.Add(new PlayerInfo(id, "p" + id, Platform.PC, PlayerStatus.Playing));
            _playerManager.RemoteIds.Add(id);
        }

        private sealed class StubPlayerService : IPlayerService
        {
            private readonly Dictionary<int, PlayerInfo> _players = new Dictionary<int, PlayerInfo>();
            public readonly List<PlayerStatus> StatusChanges = new List<PlayerStatus>();

            public PlayerInfo LocalPlayer { get; private set; }
            public ulong LocalMembershipId { get; set; } = 1;
            public IEnumerable<PlayerInfo> Players => _players.Values;
            public bool AcceptsRemote(int playerId, RoomPacketScope scope) => false;
            public void ReplaceRoomRoster(IEnumerable<RoomMemberInfo> members) { }
            public bool TryGetPlayer(int playerId, out PlayerInfo player) => _players.TryGetValue(playerId, out player);
            public void SetLocalPlayerInfo(PlayerInfo info) { LocalPlayer = info; }
            public void SetStatus(PlayerStatus status)
            {
                StatusChanges.Add(status);
                LocalPlayer = LocalPlayer.WithStatus(status);
                _players[LocalPlayer.Id] = LocalPlayer;
            }
            public void Add(PlayerInfo info) { _players[info.Id] = info; }
        }

        private sealed class StubPlayerManager : IPlayerManager
        {
            public readonly HashSet<int> RemoteIds = new HashSet<int>();
            public LocalPlayer LocalPlayer => null;
            public PlayerBase GetPlayer(int playerId) => null;
            public bool HasRemotePlayer(int playerId) => RemoteIds.Contains(playerId);
            public IEnumerable<PlayerBase> Players => new PlayerBase[0];
        }
    }
}
