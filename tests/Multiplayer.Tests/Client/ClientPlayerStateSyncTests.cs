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
            ((C2SPlayerStatePacket)_networkClient.Sent[0].Packet).Sequence.Should().Be(0);
            ((C2SPlayerStatePacket)_networkClient.Sent[1].Packet).Sequence.Should().Be(1);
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

        [Test]
        public void SendThrottle_SendsImmediatelyOnFirstSample_SuppressesMicroJitter_AndHeartbeatsEvery250ms()
        {
            var throttle = new PlayerStateSendThrottle(1f / 60f, 0.25f);
            var baseState = new PlayerState
            {
                PlayerX = 10f,
                PlayerY = 20f,
                PlayerRotation = 30f,
                HammerAngle = 45f,
                HammerExtension = -0.5f
            };
            var jitterState = new PlayerState
            {
                PlayerX = 10.0004f,
                PlayerY = 19.9997f,
                PlayerRotation = 30.02f,
                HammerAngle = 44.98f,
                HammerExtension = -0.5003f
            };

            // 首次采样立即发
            throttle.AdvanceSampleTick(1f / 60f).Should().BeTrue();
            throttle.ShouldSend(baseState).Should().BeTrue();

            // 接下来 14 帧（~0.233s）在死区内的微颤不发送
            for (var i = 0; i < 14; i++)
            {
                throttle.AdvanceSampleTick(1f / 60f).Should().BeTrue();
                throttle.ShouldSend(jitterState).Should().BeFalse();
            }

            // 第 15 帧到达 0.25s，触发保活发送
            throttle.AdvanceSampleTick(1f / 60f).Should().BeTrue();
            throttle.ShouldSend(jitterState).Should().BeTrue();

            // 一旦真正移动，立刻在下一帧发送
            var moved = baseState;
            moved.HammerAngle = 46f;
            throttle.AdvanceSampleTick(1f / 60f).Should().BeTrue();
            throttle.ShouldSend(moved).Should().BeTrue();
        }

        [Test]
        public void SendThrottle_ClampsHitchAccumulatorAndResetsCleanly()
        {
            var throttle = new PlayerStateSendThrottle(1f / 60f, 0.25f);
            var state = new PlayerState { PlayerX = 1f, PlayerY = 2f };

            // 卡顿 0.5s 后只触发一次采样，下一帧 8ms 不应连续突发补发
            throttle.AdvanceSampleTick(0.5f).Should().BeTrue();
            throttle.ShouldSend(state).Should().BeTrue();
            throttle.AdvanceSampleTick(0.008f).Should().BeFalse();

            // Reset 后即使姿态未变也立即发送
            throttle.Reset();
            throttle.AdvanceSampleTick(1f / 60f).Should().BeTrue();
            throttle.ShouldSend(state).Should().BeTrue();
        }
    }
}
