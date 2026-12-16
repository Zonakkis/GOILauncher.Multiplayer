using System.Linq;
using Autofac;
using FluentAssertions;
using GOILauncher.Multiplayer.Client.Events;
using GOILauncher.Multiplayer.Client.Models;
using GOILauncher.Multiplayer.Client.Services;
using GOILauncher.Multiplayer.Core.Data.Constants;
using GOILauncher.Multiplayer.Core.Data.Models;
using GOILauncher.Multiplayer.Core.Data.Packets;
using GOILauncher.Multiplayer.Core.Event;
using GOILauncher.Multiplayer.Core.Log;
using Moq;
using NUnit.Framework;

namespace GOILauncher.Multiplayer.Tests.Client
{
    [TestFixture]
    public class ChatServiceTests
    {
        private FakeNetworkClient _network;
        private RecordingClientDispatcher _dispatcher;
        private ClientEventBus _events;
        private Mock<IPlayerService> _players;
        private Mock<IRoomService> _rooms;
        private ChatService _chat;

        [SetUp]
        public void SetUp()
        {
            _network = new FakeNetworkClient();
            _dispatcher = new RecordingClientDispatcher();
            _events = new ClientEventBus(new Mock<ILogger<EventBus>>().Object);
            _players = new Mock<IPlayerService>();
            _rooms = new Mock<IRoomService>();

            var logger = new Mock<ILogger<ChatService>>();
            _chat = new ChatService(
                _network,
                _dispatcher,
                _events,
                logger.Object,
                _players.Object,
                _rooms.Object);
            ((IStartable)_chat).Start();
        }

        [Test]
        public void SendPlayerMessage_WhenDisconnected_AddsStructuredNotConnectedSystemMessage()
        {
            _network.IsConnected = false;

            _chat.SendMessage(MessageType.Player, "hello");

            _network.Sent.Should().BeEmpty();
            var message = _chat.Messages.Should().ContainSingle().Subject;
            message.Type.Should().Be(MessageType.System);
            message.Kind.Should().Be(ChatMessageKind.NotConnected);
            message.Sender.Should().BeEmpty();
            message.Content.Should().BeEmpty();
        }

        [Test]
        public void SendPlayerMessage_WhenConnected_SendsPacketAndEchoesPlainTextMessage()
        {
            _network.IsConnected = true;
            _players.SetupGet(p => p.LocalMembershipId).Returns(7UL);
            _players.SetupGet(p => p.LocalPlayer).Returns(new PlayerInfo(1, "Alice", Platform.PC, PlayerStatus.Playing));

            _chat.SendMessage(MessageType.Player, "hi all");

            _network.Sent.Select(s => s.Packet).OfType<C2SChatMessagePacket>().Should().ContainSingle()
                .Which.Content.Should().Be("hi all");

            var message = _chat.Messages.Should().ContainSingle().Subject;
            message.Type.Should().Be(MessageType.Player);
            message.Kind.Should().Be(ChatMessageKind.Text);
            message.Sender.Should().Be("Alice");
            message.Content.Should().Be("hi all");
        }

        [Test]
        public void PlayerJoinedAndLeft_AddStructuredSystemMessages()
        {
            _events.Publish(new PlayerJoinedEvent(2, "Bob", Platform.PC, PlayerStatus.Playing));
            _events.Publish(new PlayerLeftEvent(2, "Bob", Platform.PC));

            _chat.Messages.Should().HaveCount(2);

            _chat.Messages[0].Type.Should().Be(MessageType.System);
            _chat.Messages[0].Kind.Should().Be(ChatMessageKind.PlayerJoined);
            _chat.Messages[0].Arg0.Should().Be("Bob");
            _chat.Messages[0].Sender.Should().BeEmpty();

            _chat.Messages[1].Type.Should().Be(MessageType.System);
            _chat.Messages[1].Kind.Should().Be(ChatMessageKind.PlayerLeft);
            _chat.Messages[1].Arg0.Should().Be("Bob");
            _chat.Messages[1].Sender.Should().BeEmpty();
        }

        [Test]
        public void RoomMembershipChanged_EmitsEnteredLobbyOrEnteredRoomSystemMessage()
        {
            _rooms.SetupGet(r => r.CurrentRoom).Returns(new RoomInfo(
                RoomConstants.LobbyId,
                RoomConstants.LobbyName,
                hasPassword: false,
                maxPlayers: 0,
                playerCount: 1,
                ownerPlayerId: null));
            _events.Publish(new RoomMembershipChangedEvent());

            var lobbyMsg = _chat.Messages.Should().ContainSingle().Subject;
            lobbyMsg.Type.Should().Be(MessageType.System);
            lobbyMsg.Kind.Should().Be(ChatMessageKind.EnteredLobby);
            lobbyMsg.Arg0.Should().BeNull();

            _rooms.SetupGet(r => r.CurrentRoom).Returns(new RoomInfo(
                id: 3,
                name: "Speedrun",
                hasPassword: false,
                maxPlayers: 4,
                playerCount: 1,
                ownerPlayerId: 1));
            _events.Publish(new RoomMembershipChangedEvent());

            var roomMsg = _chat.Messages.Should().ContainSingle().Subject;
            roomMsg.Type.Should().Be(MessageType.System);
            roomMsg.Kind.Should().Be(ChatMessageKind.EnteredRoom);
            roomMsg.Arg0.Should().Be("Speedrun");
        }

        [Test]
        public void SendMessage_CustomSystemAndServerText_UsesTextKindWithoutHardcodedSender()
        {
            _chat.SendMessage(MessageType.System, "local notice");
            _chat.SendMessage(MessageType.Server, "server announcement");

            _chat.Messages.Should().HaveCount(2);

            _chat.Messages[0].Type.Should().Be(MessageType.System);
            _chat.Messages[0].Kind.Should().Be(ChatMessageKind.Text);
            _chat.Messages[0].Sender.Should().BeEmpty();
            _chat.Messages[0].Content.Should().Be("local notice");

            _chat.Messages[1].Type.Should().Be(MessageType.Server);
            _chat.Messages[1].Kind.Should().Be(ChatMessageKind.Text);
            _chat.Messages[1].Sender.Should().BeEmpty();
            _chat.Messages[1].Content.Should().Be("server announcement");
        }

        [Test]
        public void IncomingChatPacket_AddsPlayerTextMessage()
        {
            var remote = new PlayerInfo(2, "Bob", Platform.PC, PlayerStatus.Playing);
            var scope = new RoomPacketScope(1UL, 2UL);
            _players.Setup(p => p.AcceptsRemote(2, scope)).Returns(true);
            _players.Setup(p => p.TryGetPlayer(2, out remote)).Returns(true);

            _dispatcher.Receive(new S2CChatMessagePacket
            {
                PlayerId = 2,
                Scope = scope,
                Content = "hello from bob",
                Timestamp = 1700000000L
            });

            var message = _chat.Messages.Should().ContainSingle().Subject;
            message.Type.Should().Be(MessageType.Player);
            message.Kind.Should().Be(ChatMessageKind.Text);
            message.Sender.Should().Be("Bob");
            message.Content.Should().Be("hello from bob");
        }
    }
}
