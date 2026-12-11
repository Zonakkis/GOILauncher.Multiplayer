using GOILauncher.Multiplayer.Core.Data.Models;
using GOILauncher.Multiplayer.Core.Utils;
using LiteNetLib.Utils;

namespace GOILauncher.Multiplayer.Core.Data.Packets
{
    public struct C2SPlayerStatePacket : INetSerializable
    {
        public ulong MembershipId { get; set; }
        public ushort Sequence { get; set; }
        public PlayerState State { get; set; }

        public void Serialize(NetDataWriter writer)
        {
            writer.PutVarULong(MembershipId);
            writer.Put(Sequence);
            writer.Put(State);
        }

        public void Deserialize(NetDataReader reader)
        {
            MembershipId = reader.GetVarULong();
            Sequence = reader.GetUShort();
            State = reader.Get<PlayerState>();
        }
    }
}
