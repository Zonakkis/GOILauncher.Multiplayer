using System;
using GOILauncher.Multiplayer.Core.Data;
using LiteNetLib.Utils;

namespace GOILauncher.Multiplayer.Network
{
    internal static class NetSerializablePacketWriter
    {
        [ThreadStatic]
        private static NetDataWriter _sharedWriter;

        public static NetDataWriter WriteToShared<TPacket>(TPacket packet)
            where TPacket : INetSerializable
        {
            if (packet == null)
                throw new ArgumentNullException("packet");

            var writer = RentWriter();
            writer.Put((byte)PacketRegistry.GetId<TPacket>());
            packet.Serialize(writer);
            return writer;
        }

        public static NetDataWriter WriteToShared(INetSerializable packet)
        {
            if (packet == null)
                throw new ArgumentNullException("packet");

            var writer = RentWriter();
            writer.Put((byte)PacketRegistry.GetId(packet.GetType()));
            packet.Serialize(writer);
            return writer;
        }

        public static byte[] Write<TPacket>(TPacket packet)
            where TPacket : INetSerializable
        {
            return WriteToShared(packet).CopyData();
        }

        public static byte[] Write(INetSerializable packet)
        {
            return WriteToShared(packet).CopyData();
        }

        private static NetDataWriter RentWriter()
        {
            var writer = _sharedWriter;
            if (writer == null)
            {
                writer = new NetDataWriter();
                _sharedWriter = writer;
            }
            writer.Reset();
            return writer;
        }
    }
}
