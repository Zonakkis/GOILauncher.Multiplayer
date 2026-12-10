using System.Collections.Generic;
using Autofac;
using GOILauncher.Multiplayer.Core.Data;
using GOILauncher.Multiplayer.Core.Data.Models;
using GOILauncher.Multiplayer.Core.Data.Packets;
using GOILauncher.Multiplayer.Core.Event;
using GOILauncher.Multiplayer.Server.Events;

namespace GOILauncher.Multiplayer.Server.Services
{
    /// <summary>Connection-wide identity and scene facts; RoomService owns membership and roster routing.</summary>
    public class PlayerService : IPlayerService, IStartable
    {
        private readonly Dictionary<int, PlayerInfo> _players = new Dictionary<int, PlayerInfo>();
        private readonly IServerPacketDispatcher _dispatcher;
        private readonly IServerEventBus _events;

        public IEnumerable<PlayerInfo> Players { get { return _players.Values; } }

        public bool TryGetPlayer(int playerId, out PlayerInfo player)
        {
            return _players.TryGetValue(playerId, out player);
        }

        public PlayerService(IServerPacketDispatcher dispatcher, IServerEventBus events)
        { _dispatcher = dispatcher; _events = events; }
        void IStartable.Start()
        {
            _dispatcher.RegisterStruct<C2SClientHandShakePacket>(OnClientHandshake);
            _dispatcher.RegisterStruct<C2SPlayerStatusUpdatePacket>(OnPlayerStatusUpdate);
            _events.Subscribe<ClientDisconnectedEvent>(e => _players.Remove(e.ClientId));
            _events.Subscribe<ServerStoppedEvent>(e => _players.Clear());
        }
        private void OnClientHandshake(C2SClientHandShakePacket packet, PacketSender sender)
        {
            // A second handshake must not rename/reinitialize an already authenticated connection.
            PlayerInfo existing;
            if (_players.TryGetValue(sender.Id, out existing)) return;
            var status = packet.Status.IsValid() ? packet.Status : PlayerStatus.NotInGame;
            var player = new PlayerInfo(sender.Id, packet.PlayerName, packet.Platform, status);
            _players.Add(sender.Id, player);
            _events.Publish(new ClientHandshakeEvent(player.Id, player.Name, player.Platform));
        }
        private void OnPlayerStatusUpdate(C2SPlayerStatusUpdatePacket packet, PacketSender sender)
        {
            PlayerInfo player;
            if (!packet.Status.IsValid() || !_players.TryGetValue(sender.Id, out player) || player.Status == packet.Status) return;
            var previousStatus = player.Status;
            player = player.WithStatus(packet.Status);
            _players[sender.Id] = player;
            _events.Publish(new PlayerStatusChangedEvent(player, previousStatus));
        }
    }
}
