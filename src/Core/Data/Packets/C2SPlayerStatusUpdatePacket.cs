using GOILauncher.Multiplayer.Core.Data.Models;
using GOILauncher.Multiplayer.Core.Extensions;
using LiteNetLib.Utils;

namespace GOILauncher.Multiplayer.Core.Data.Packets
{
    public struct C2SPlayerStatusUpdatePacket : INetSerializable
    {
        public PlayerStatus Status { get; set; }

        public C2SPlayerStatusUpdatePacket(PlayerStatus status)
        {
            Status = status;
        }

        public void Serialize(NetDataWriter writer)
        {
            writer.Put(Status);
        }

        public void Deserialize(NetDataReader reader)
        {
            Status = reader.GetPlayerStatus();
        }
    }
}
