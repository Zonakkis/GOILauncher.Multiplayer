using Autofac;
using GOILauncher.Multiplayer.Core.Data;
using GOILauncher.Multiplayer.Core.Data.Packets;
using GOILauncher.Multiplayer.Network;
using LiteNetLib;

namespace GOILauncher.Multiplayer.Server.Services
{
    public class ChatService : IStartable
    {
        private readonly IRoomService _rooms;
        private readonly INetworkServer _network;
        private readonly IServerPacketDispatcher _dispatcher;
        public ChatService(IRoomService rooms, INetworkServer network, IServerPacketDispatcher dispatcher)
        { _rooms = rooms; _network = network; _dispatcher = dispatcher; }
        void IStartable.Start() { _dispatcher.RegisterStruct<C2SChatMessagePacket>(OnChatMessage); }
        private void OnChatMessage(C2SChatMessagePacket packet, PacketSender sender)
        {
            RoomMembership membership;
            if (!_rooms.TryGetMembership(sender.Id, out membership)) return;
            if (!_rooms.IsCurrentMembership(sender.Id, packet.MembershipId)) return;
            foreach (var peer in _rooms.Peers(sender.Id))
                _network.Send(peer.PlayerId, new S2CChatMessagePacket
                {
                    Scope = peer.Scope,
                    PlayerId = sender.Id, Content = packet.Content, Timestamp = packet.Timestamp
                }, DeliveryMethod.ReliableOrdered);
        }
    }
}
