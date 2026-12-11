using GOILauncher.Multiplayer.Core.Utils;
using LiteNetLib.Utils;

namespace GOILauncher.Multiplayer.Core.Data.Models
{
    /// <summary>A membership incarnation, not just a reusable network peer ID.</summary>
    public struct RoomMemberInfo : INetSerializable
    {
        public PlayerInfo Player { get; private set; }
        public ulong MembershipId { get; private set; }
        public RoomMemberInfo(PlayerInfo player, ulong membershipId)
        { Player = player; MembershipId = membershipId; }
        public void Serialize(NetDataWriter writer)
        {
            writer.Put(Player.Id); writer.Put(Player.Name); writer.Put((byte)Player.Platform);
            writer.Put((byte)Player.Status); writer.PutVarULong(MembershipId);
        }
        public void Deserialize(NetDataReader reader)
        {
            Player = new PlayerInfo(reader.GetInt(), reader.GetString(), (Platform)reader.GetByte(), (PlayerStatus)reader.GetByte());
            MembershipId = reader.GetVarULong();
        }
    }

    /// <summary>Guards both ends against packets queued before either player's last room change.</summary>
    public struct RoomPacketScope : INetSerializable
    {
        public ulong RecipientMembershipId { get; set; }
        public ulong PlayerMembershipId { get; set; }
        public RoomPacketScope(ulong recipientMembershipId, ulong playerMembershipId)
        { RecipientMembershipId = recipientMembershipId; PlayerMembershipId = playerMembershipId; }
        public void Serialize(NetDataWriter writer)
        { writer.PutVarULong(RecipientMembershipId); writer.PutVarULong(PlayerMembershipId); }
        public void Deserialize(NetDataReader reader)
        { RecipientMembershipId = reader.GetVarULong(); PlayerMembershipId = reader.GetVarULong(); }
    }
}
