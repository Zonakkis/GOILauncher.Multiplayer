using System;
using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using GOILauncher.Multiplayer.Core.Data;
using GOILauncher.Multiplayer.Core.Data.Packets;
using GOILauncher.Multiplayer.Network;
using LiteNetLib.Utils;
using NUnit.Framework;

namespace GOILauncher.Multiplayer.Tests.Data
{
    [TestFixture]
    public class PacketDispatcherTests
    {
        private const PacketType TestStructPacketType = (PacketType)240;
        private const PacketType TestClassPacketType = (PacketType)241;

        private ClientPacketDispatcher _dispatcher;

        [OneTimeSetUp]
        public void OneTimeSetup()
        {
            PacketRegistry.RegisterForTests<TestStructPacket>(TestStructPacketType);
            PacketRegistry.RegisterForTests<TestClassPacket>(TestClassPacketType);
        }

        [SetUp]
        public void Setup()
        {
            _dispatcher = new ClientPacketDispatcher(null);
        }

        [Test]
        public void RegisterStruct_And_Dispatch_CallsAction_WithSingleByteHeader()
        {
            var called = false;
            TestStructPacket receivedPacket = default;

            _dispatcher.RegisterStruct<TestStructPacket>((packet, sender) =>
            {
                called = true;
                receivedPacket = packet;
            });

            var bytes = NetSerializablePacketWriter.Write(new TestStructPacket { Value = 42 });
            bytes.Length.Should().Be(1 + sizeof(int));
            bytes[0].Should().Be((byte)TestStructPacketType);

            _dispatcher.Dispatch(new PacketSender(7), new NetDataReader(bytes));

            called.Should().BeTrue();
            receivedPacket.Value.Should().Be(42);
        }

        [Test]
        public void RuntimeNetSerializableWriter_WithInterfaceTypedPacket_WritesConcretePacketType()
        {
            var called = false;
            TestStructPacket receivedPacket = default;

            _dispatcher.RegisterStruct<TestStructPacket>((packet, sender) =>
            {
                called = true;
                receivedPacket = packet;
            });

            INetSerializable sendPacket = new TestStructPacket { Value = 42 };
            var bytes = NetSerializablePacketWriter.Write(sendPacket);

            _dispatcher.Dispatch(default, new NetDataReader(bytes));

            called.Should().BeTrue();
            receivedPacket.Value.Should().Be(42);
        }

        [Test]
        public void RegisterClass_And_Dispatch_CallsAction_WithCorrectData()
        {
            var called = false;
            TestClassPacket receivedPacket = null;

            _dispatcher.RegisterClass<TestClassPacket>((packet, sender) =>
            {
                called = true;
                receivedPacket = packet;
            });

            var bytes = NetSerializablePacketWriter.Write(new TestClassPacket { Message = "Hello World" });

            _dispatcher.Dispatch(default, new NetDataReader(bytes));

            called.Should().BeTrue();
            receivedPacket.Should().NotBeNull();
            receivedPacket.Message.Should().Be("Hello World");
        }

        [Test]
        public void Dispatch_DiscardsUnhandledOrTruncatedPacketWithoutThrowing()
        {
            _dispatcher.RegisterStruct<TestStructPacket>((_, __) => { });

            Action unhandled = () => _dispatcher.Dispatch(default, new NetDataReader(new byte[] { 250, 1, 2, 3 }));
            Action truncated = () => _dispatcher.Dispatch(default, new NetDataReader(new byte[] { (byte)TestStructPacketType, 1 }));

            unhandled.Should().NotThrow();
            truncated.Should().NotThrow();
        }

        [Test]
        public void PacketRegistry_CoversAllProtocolPacketsWithUniquePacketTypes()
        {
            var packetTypes = typeof(C2SPlayerStatePacket).Assembly
                .GetTypes()
                .Where(t => t.Namespace == typeof(C2SPlayerStatePacket).Namespace
                    && typeof(INetSerializable).IsAssignableFrom(t)
                    && !t.IsInterface && !t.IsAbstract)
                .ToList();

            packetTypes.Should().NotBeEmpty();

            var seen = new HashSet<PacketType>();
            foreach (var type in packetTypes)
            {
                var id = PacketRegistry.GetId(type);
                seen.Add(id).Should().BeTrue("packet type {0} should map to a unique PacketType", type.Name);
            }
        }

        public struct TestStructPacket : INetSerializable
        {
            public int Value { get; set; }

            public void Serialize(NetDataWriter writer)
            {
                writer.Put(Value);
            }

            public void Deserialize(NetDataReader reader)
            {
                Value = reader.GetInt();
            }
        }

        public class TestClassPacket : INetSerializable
        {
            public string Message { get; set; }

            public void Serialize(NetDataWriter writer)
            {
                writer.Put(Message);
            }

            public void Deserialize(NetDataReader reader)
            {
                Message = reader.GetString();
            }
        }
    }
}
