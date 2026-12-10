using System;
using System.Collections.Generic;
using Autofac;
using GOILauncher.Multiplayer.Client.Events;
using GOILauncher.Multiplayer.Client.Services;
using GOILauncher.Multiplayer.Core.Data.Models;
using GOILauncher.Multiplayer.Core.Event;
using GOILauncher.Multiplayer.Core.Log;
using GOILauncher.Multiplayer.Unity;
using GOILauncher.Multiplayer.Unity.Events;
using GOILauncher.Multiplayer.Unity.Player;
using Moq;
using NUnit.Framework;

namespace GOILauncher.Multiplayer.Tests.Unity
{
    /// <summary>
    /// PlayerManager owns remote instance lifecycle only; the roster it reads belongs to
    /// the client PlayerService. The pool is mocked, so these tests assert on the decision
    /// (rent / don't rent) rather than on the resulting MonoBehaviour, which cannot be
    /// constructed outside a Unity runtime.
    /// </summary>
    [TestFixture]
    public class PlayerManagerTests
    {
        private const int LocalPlayerId = 7;

        private ClientEventBus _eventBus;
        private Mock<IGameManager> _gameManager;
        private Mock<IPlayerInstancePool> _instancePool;
        private FakePlayerService _playerService;
        private PlayerManager _playerManager;

        [SetUp]
        public void Setup()
        {
            _eventBus = new ClientEventBus(new Mock<ILogger<EventBus>>().Object);
            _gameManager = new Mock<IGameManager>();
            _gameManager.SetupGet(m => m.IsInGame).Returns(true);
            _instancePool = new Mock<IPlayerInstancePool>();
            _playerService = new FakePlayerService();
            _playerService.SetLocalPlayerInfo(new PlayerInfo(LocalPlayerId, "me", Platform.PC, PlayerStatus.Playing));
            _playerService.Add(_playerService.LocalPlayer);

            _playerManager = new PlayerManager(
                _eventBus,
                _gameManager.Object,
                _playerService,
                _instancePool.Object,
                new Mock<ILogger<PlayerManager>>().Object);
            ((IStartable)_playerManager).Start();
        }

        [Test]
        public void RoomMembershipChange_DoesNotReleaseLocalPlayerOrClearTheInstancePool()
        {
            _eventBus.Publish(new RoomMembershipChangedEvent());
            _instancePool.Verify(pool => pool.Clear(), Times.Never);
            _instancePool.Verify(pool => pool.WarmUp(It.IsAny<int>()), Times.Never);
            _gameManager.VerifyGet(game => game.Player, Times.Never);
            _playerService.ReplaceRoomRoster(new[]
            {
                new RoomMemberInfo(_playerService.LocalPlayer, 10),
                new RoomMemberInfo(new PlayerInfo(2, "new room", Platform.PC, PlayerStatus.Playing), 11)
            });
            _eventBus.Publish(new PlayerRosterReceivedEvent());
            _instancePool.Verify(pool => pool.Rent(It.Is<PlayerInfo>(p => p.Id == 2)), Times.Once);
        }

        [Test]
        public void HandshakeWhileAlreadyInGame_InitializesGamePlayerLifecycle()
        {
            _eventBus.Publish(new LocalPlayerReadyEvent(_playerService.LocalPlayer));

            _instancePool.Verify(pool => pool.WarmUp(4), Times.Once);
        }

        [Test]
        public void HandshakeWhileOutsideGame_DoesNotTouchThePool()
        {
            _gameManager.SetupGet(m => m.IsInGame).Returns(false);

            _eventBus.Publish(new LocalPlayerReadyEvent(_playerService.LocalPlayer));

            _instancePool.Verify(pool => pool.WarmUp(It.IsAny<int>()), Times.Never);
        }

        [Test]
        public void RosterReceived_RentsOnlyForPlayingRemotePlayers()
        {
            _playerService.Add(new PlayerInfo(2, "alice", Platform.PC, PlayerStatus.Playing));
            _playerService.Add(new PlayerInfo(3, "bob", Platform.PC, PlayerStatus.NotInGame));
            _playerService.Add(new PlayerInfo(4, "charlie", Platform.PC, PlayerStatus.Spectating));

            _eventBus.Publish(new PlayerRosterReceivedEvent());

            _instancePool.Verify(pool => pool.Rent(It.Is<PlayerInfo>(p => p.Id == 2)), Times.Once);
            _instancePool.Verify(pool => pool.Rent(It.Is<PlayerInfo>(p => p.Id == 3)), Times.Never);
            _instancePool.Verify(pool => pool.Rent(It.Is<PlayerInfo>(p => p.Id == 4)), Times.Never);
            _instancePool.Verify(pool => pool.Rent(It.Is<PlayerInfo>(p => p.Id == LocalPlayerId)), Times.Never);
        }

        [Test]
        public void RosterReceived_OutsideGame_RentsNothing()
        {
            _gameManager.SetupGet(m => m.IsInGame).Returns(false);
            _playerService.Add(new PlayerInfo(2, "alice", Platform.PC, PlayerStatus.Playing));

            _eventBus.Publish(new PlayerRosterReceivedEvent());

            _instancePool.Verify(pool => pool.Rent(It.IsAny<PlayerInfo>()), Times.Never);
        }

        [Test]
        public void PlayerJoinedPlaying_RentsAnInstance()
        {
            // PlayerService writes the roster before publishing, so the info is readable here.
            _playerService.Add(new PlayerInfo(4, "carol", Platform.PC, PlayerStatus.Playing));

            _eventBus.Publish(new PlayerJoinedEvent(4, "carol", Platform.PC, PlayerStatus.Playing));

            _instancePool.Verify(pool => pool.Rent(It.Is<PlayerInfo>(p => p.Id == 4)), Times.Once);
        }

        [Test]
        public void PlayerJoinedNotPlaying_RentsNothing()
        {
            _playerService.Add(new PlayerInfo(4, "carol", Platform.PC, PlayerStatus.NotInGame));
            _playerService.Add(new PlayerInfo(5, "dan", Platform.PC, PlayerStatus.Spectating));

            _eventBus.Publish(new PlayerJoinedEvent(4, "carol", Platform.PC, PlayerStatus.NotInGame));
            _eventBus.Publish(new PlayerJoinedEvent(5, "dan", Platform.PC, PlayerStatus.Spectating));

            _instancePool.Verify(pool => pool.Rent(It.IsAny<PlayerInfo>()), Times.Never);
        }

        [Test]
        public void PlayerStatusChangedToPlaying_RentsAnInstance()
        {
            var player = new PlayerInfo(5, "dave", Platform.PC, PlayerStatus.Playing);
            _playerService.Add(player);

            _eventBus.Publish(new PlayerStatusChangedEvent(player, PlayerStatus.NotInGame));

            _instancePool.Verify(pool => pool.Rent(It.Is<PlayerInfo>(p => p.Id == 5)), Times.Once);
        }

        [Test]
        public void PlayerStatusChangedToSpectating_DoesNotRentAnInstance()
        {
            var player = new PlayerInfo(5, "dave", Platform.PC, PlayerStatus.Spectating);
            _playerService.Add(player);

            _eventBus.Publish(new PlayerStatusChangedEvent(player, PlayerStatus.Playing));

            _instancePool.Verify(pool => pool.Rent(It.IsAny<PlayerInfo>()), Times.Never);
        }

        [Test]
        public void LocalPlayer_NeverGetsARemoteInstance()
        {
            _eventBus.Publish(new PlayerStatusChangedEvent(_playerService.LocalPlayer, PlayerStatus.NotInGame));

            _instancePool.Verify(pool => pool.Rent(It.IsAny<PlayerInfo>()), Times.Never);
        }

        /// <summary>
        /// Regression guard for the single-driver rule: PlayerListUpdatedEvent is a UI
        /// refresh signal. If it ever drives instance lifecycle again, the same roster
        /// change would be handled twice.
        /// </summary>
        [Test]
        public void PlayerListUpdated_DoesNotDriveInstanceLifecycle()
        {
            _playerService.Add(new PlayerInfo(2, "alice", Platform.PC, PlayerStatus.Playing));

            _eventBus.Publish(new PlayerListUpdatedEvent());

            _instancePool.Verify(pool => pool.Rent(It.IsAny<PlayerInfo>()), Times.Never);
        }

        /// <summary>
        /// Turning multiplayer off is now disposal, not a switch: whatever this cycle built has to be
        /// gone when the container goes, because the next cycle builds its own.
        /// </summary>
        [Test]
        public void Dispose_ReleasesWhatThisCycleBuilt()
        {
            _eventBus.Publish(new GameStartedEvent());

            _playerManager.Dispose();

            _instancePool.Verify(pool => pool.Clear(), Times.Once);
        }

        /// <summary>
        /// The core disposes the graph twice on a bad shutdown path (explicitly, then through the
        /// container), so a second Dispose must be a no-op rather than an exception.
        /// </summary>
        [Test]
        public void Dispose_Twice_IsHarmless()
        {
            _eventBus.Publish(new GameStartedEvent());

            _playerManager.Dispose();
            _playerManager.Dispose();

            _instancePool.Verify(pool => pool.Clear(), Times.Exactly(2));
        }

        private sealed class FakePlayerService : IPlayerService
        {
            private readonly Dictionary<int, PlayerInfo> _players = new Dictionary<int, PlayerInfo>();

            public PlayerInfo LocalPlayer { get; private set; }
            public ulong LocalMembershipId => 1;
            public bool AcceptsRemote(int playerId, RoomPacketScope scope) => false;
            public void ReplaceRoomRoster(IEnumerable<RoomMemberInfo> members)
            { _players.Clear(); foreach (var member in members) _players[member.Player.Id] = member.Player; }

            public IEnumerable<PlayerInfo> Players
            {
                get { return _players.Values; }
            }

            public bool TryGetPlayer(int playerId, out PlayerInfo player)
            {
                return _players.TryGetValue(playerId, out player);
            }

            public void SetLocalPlayerInfo(PlayerInfo info)
            {
                LocalPlayer = info;
            }

            public void SetStatus(PlayerStatus status)
            {
                if (LocalPlayer != null)
                {
                    LocalPlayer = LocalPlayer.WithStatus(status);
                    _players[LocalPlayer.Id] = LocalPlayer;
                }
            }

            public void Add(PlayerInfo info)
            {
                _players[info.Id] = info;
            }
        }
    }
}
