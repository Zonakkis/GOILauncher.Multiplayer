using GOILauncher.Multiplayer.Core.Data.Models;
using GOILauncher.Multiplayer.Core.Utils;
using LiteNetLib.Utils;

namespace GOILauncher.Multiplayer.Core.Data.Packets
{
    public struct S2CPlayerStatePacket : INetSerializable
    {
        public RoomPacketScope Scope { get; set; }
        public int PlayerId { get; set; }
        public ushort Sequence { get; set; }
        public PlayerState State { get; set; }

        public void Serialize(NetDataWriter writer)
        {
            writer.Put(Scope);
            writer.PutVarUInt(unchecked((uint)PlayerId));
            writer.Put(Sequence);
            writer.Put(State);
        }

        public void Deserialize(NetDataReader reader)
        {
            Scope = reader.Get<RoomPacketScope>();
            PlayerId = unchecked((int)reader.GetVarUInt());
            Sequence = reader.GetUShort();
            State = reader.Get<PlayerState>();
        }
    }
}
