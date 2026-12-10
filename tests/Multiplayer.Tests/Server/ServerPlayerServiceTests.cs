using System.Linq;
using Autofac;
using FluentAssertions;
using GOILauncher.Multiplayer.Core.Data.Models;
using GOILauncher.Multiplayer.Core.Data.Packets;
using GOILauncher.Multiplayer.Core.Event;
using GOILauncher.Multiplayer.Core.Log;
using GOILauncher.Multiplayer.Server.Services;
using LiteNetLib;
using Moq;
using NUnit.Framework;

namespace GOILauncher.Multiplayer.Tests.Server
{
    [TestFixture]
    public class ServerPlayerServiceTests
    {
        private FakeNetworkServer _networkServer;
        private RecordingServerDispatcher _dispatcher;
        private ServerEventBus _eventBus;
        private PlayerService _playerService;

        [SetUp]
        public void Setup()
        {
            _networkServer = new FakeNetworkServer();
            _dispatcher = new RecordingServerDispatcher();
            _eventBus = new ServerEventBus(new Mock<ILogger<EventBus>>().Object);
            _playerService = new PlayerService(_dispatcher, _eventBus);
            ((IStartable)_playerService).Start();
            var rooms = new RoomService(_playerService, _networkServer, _dispatcher, _eventBus, new Mock<ILogger<RoomService>>().Object);
            ((IStartable)rooms).Start();
        }

        [Test]
        public void Handshake_UsesSenderIdAsPlayerId()
        {
            Handshake(3, "alice", true);

            PlayerInfo player;
            _playerService.TryGetPlayer(3, out player).Should().BeTrue();
            player.Name.Should().Be("alice");
            player.IsInGame.Should().BeTrue();
        }

        [Test]
        public void Handshake_NotifiesExistingPlayers_ButNotTheJoiner()
        {
            Handshake(1, "alice", false);
            _networkServer.Sent.Clear();

            Handshake(2, "bob", false);

            var joined = _networkServer.Sent
                .Where(s => s.Packet is S2CPlayerJoinedPacket)
                .ToList();
            joined.Select(s => s.ClientId).Should().BeEquivalentTo(new[] { 1 });
            ((S2CPlayerJoinedPacket)joined.Single().Packet).PlayerId.Should().Be(2);
        }

        [Test]
        public void Handshake_SendsRoomRosterToJoiner_IncludingSelf()
        {
            Handshake(1, "alice", false);
            _networkServer.Sent.Clear();

            Handshake(2, "bob", false);

            var listSend = _networkServer.Sent.Single(s => s.Packet is S2CPlayerListPacket);
            listSend.ClientId.Should().Be(2);
            var list = (S2CPlayerListPacket)listSend.Packet;
            list.Members.Select(p => p.Player.Id).Should().BeEquivalentTo(new[] { 1, 2 });
        }

        [Test]
        public void Disconnect_RemovesPlayerAndNotifiesRemaining()
        {
            Handshake(1, "alice", false);
            Handshake(2, "bob", false);
            _networkServer.Sent.Clear();

            _eventBus.Publish(new ClientDisconnectedEvent(2, "test"));

            PlayerInfo removed;
            _playerService.TryGetPlayer(2, out removed).Should().BeFalse();
            var left = _networkServer.Sent.Single(s => s.Packet is S2CPlayerLeftPacket);
            left.ClientId.Should().Be(1);
            ((S2CPlayerLeftPacket)left.Packet).PlayerId.Should().Be(2);
        }

        [Test]
        public void StatusUpdate_UsesSenderIdAndFansOutToOthers()
        {
            Handshake(1, "alice", PlayerStatus.NotInGame);
            Handshake(2, "bob", PlayerStatus.NotInGame);
            _networkServer.Sent.Clear();

            _dispatcher.Receive(new C2SPlayerStatusUpdatePacket(PlayerStatus.Spectating), 2);

            PlayerInfo player;
            _playerService.TryGetPlayer(2, out player).Should().BeTrue();
            player.Status.Should().Be(PlayerStatus.Spectating);
            var update = _networkServer.Sent.Single(s => s.Packet is S2CPlayerStatusUpdatePacket);
            update.ClientId.Should().Be(1);
            var payload = (S2CPlayerStatusUpdatePacket)update.Packet;
            payload.PlayerId.Should().Be(2);
            payload.Status.Should().Be(PlayerStatus.Spectating);
            update.Method.Should().Be(DeliveryMethod.ReliableOrdered);
        }

        [Test]
        public void StatusUpdate_WithInvalidStatusOrUnknownSender_IsIgnored()
        {
            Handshake(1, "alice", PlayerStatus.Playing);
            _networkServer.Sent.Clear();

            _dispatcher.Receive(new C2SPlayerStatusUpdatePacket((PlayerStatus)99), 1);
            _dispatcher.Receive(new C2SPlayerStatusUpdatePacket(PlayerStatus.Playing), 9);

            _networkServer.Sent.Should().BeEmpty();
            PlayerInfo alice;
            _playerService.TryGetPlayer(1, out alice).Should().BeTrue();
            alice.Status.Should().Be(PlayerStatus.Playing);
        }

        private void Handshake(int senderId, string name, bool isInGame)
        {
            Handshake(senderId, name, isInGame ? PlayerStatus.Playing : PlayerStatus.NotInGame);
        }

        private void Handshake(int senderId, string name, PlayerStatus status)
        {
            _dispatcher.Receive(
                new C2SClientHandShakePacket
                {
                    PlayerName = name,
                    Platform = Platform.PC,
                    Status = status
                },
                senderId);
        }
    }
}
