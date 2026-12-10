using Autofac;
using FluentAssertions;
using GOILauncher.Multiplayer.Client.Events;
using GOILauncher.Multiplayer.Client.Synchronization;
using GOILauncher.Multiplayer.Core.Data.Models;
using GOILauncher.Multiplayer.Core.Data.Packets;
using GOILauncher.Multiplayer.Core.Event;
using GOILauncher.Multiplayer.Core.Log;
using LiteNetLib;
using Moq;
using NUnit.Framework;

namespace GOILauncher.Multiplayer.Tests.Client
{
    [TestFixture]
    public class ClientPlayerStateSyncTests
    {
        private RecordingClientDispatcher _dispatcher;
        private FakeNetworkClient _networkClient;
        private ClientEventBus _eventBus;
        private ClientPlayerStateSync _sync;

        [SetUp]
        public void Setup()
        {
            _dispatcher = new RecordingClientDispatcher();
            _networkClient = new FakeNetworkClient();
            _eventBus = new ClientEventBus(new Mock<ILogger<EventBus>>().Object);
            _sync = new ClientPlayerStateSync(_networkClient, _dispatcher, _eventBus, TestClientRoster.Create());
            ((IStartable)_sync).Start();
        }

        [Test]
        public void Send_UsesUnreliableDeliveryAndPersistentSequence()
        {
            _sync.Send(default(PlayerState));
            _sync.Send(default(PlayerState));

            _networkClient.Sent.Count.Should().Be(2);
            _networkClient.Sent[0].Method.Should().Be(DeliveryMethod.Unreliable);
            ((C2SPlayerStatePacket)_networkClient.Sent[0].Packet).Sequence.Should().Be(0u);
            ((C2SPlayerStatePacket)_networkClient.Sent[1].Packet).Sequence.Should().Be(1u);
        }

        [Test]
        public void Receive_DropsStaleStatePerPlayer()
        {
            var received = 0;
            _eventBus.Subscribe<PlayerStateReceivedEvent>(e => received++);

            _dispatcher.Receive(new S2CPlayerStatePacket { Scope = TestClientRoster.Scope(4), PlayerId = 4, Sequence = 10 });
            _dispatcher.Receive(new S2CPlayerStatePacket { Scope = TestClientRoster.Scope(4), PlayerId = 4, Sequence = 9 });
            _dispatcher.Receive(new S2CPlayerStatePacket { Scope = TestClientRoster.Scope(4), PlayerId = 4, Sequence = 11 });

            received.Should().Be(2);
        }

        [Test]
        public void PlayerLeft_ClearsSequenceSoReentryCanStartAtAnySequence()
        {
            var received = 0;
            _eventBus.Subscribe<PlayerStateReceivedEvent>(e => received++);

            _dispatcher.Receive(new S2CPlayerStatePacket { Scope = TestClientRoster.Scope(4), PlayerId = 4, Sequence = 10 });
            _eventBus.Publish(new PlayerLeftEvent(4, "remote", Platform.PC));
            _dispatcher.Receive(new S2CPlayerStatePacket { Scope = TestClientRoster.Scope(4), PlayerId = 4, Sequence = 0 });

            received.Should().Be(2);
        }

        [Test]
        public void Send_WhileSpectating_DoesNotSendStatePackets()
        {
            var roster = TestClientRoster.Create();
            var sync = new ClientPlayerStateSync(_networkClient, _dispatcher, _eventBus, roster);
            ((IStartable)sync).Start();
            roster.SetStatus(PlayerStatus.Spectating);
            _networkClient.Sent.Clear();

            sync.Send(default(PlayerState));

            _networkClient.Sent.Should().BeEmpty();
        }
    }
}
