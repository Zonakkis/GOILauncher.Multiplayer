using System;
using GOILauncher.Multiplayer.Core.Event;
using System.Collections.Generic;
using GOILauncher.Multiplayer.Core.Data.Constants;
using GOILauncher.Multiplayer.Core.Log;
using LiteNetLib;
using LiteNetLib.Utils;

namespace GOILauncher.Multiplayer.Network
{
    public class NetworkServer : INetworkServer
    {
        public bool IsRunning => _netManager.IsRunning;
        private readonly NetManager _netManager;
        private readonly IServerEventBus _eventBus;
        private readonly ILogger<NetworkServer> _logger;

        public NetworkServer(
            NetManager netManager,
            IServerEventBus eventBus,
            ILogger<NetworkServer> logger)
        {
            _netManager = netManager;
            _eventBus = eventBus;
            _logger = logger;
        }

        public void Dispose()
        {
            Stop();
        }

        public void Start(int port)
        {
            _netManager.Statistics.Reset();
            _netManager.Start(port);
            _logger.Info($"Server started on {port}.");
        }

        public void Stop()
        {
            // NetManager.Stop 对没在跑的实例是空操作，日志不该跟着空跑一趟：
            // 上次退出时联机是关闭状态的话，启动就会走一次 Stop，那时什么都没停下来。
            if (!_netManager.IsRunning)
                return;

            _netManager.Stop();
            _eventBus.Publish(new ServerStoppedEvent());
            _logger.Info("Server stopped.");
        }

        public void Poll()
        {
            _netManager.PollEvents();
        }

        public List<PeerTraffic> SamplePeerTraffic()
        {
            // ConnectedPeerList hands back NetManager's shared cache, so copy out the
            // counters immediately and never retain the list. Poll-thread only by contract.
            var traffic = new List<PeerTraffic>();
            foreach (var peer in _netManager.ConnectedPeerList)
            {
                var s = peer.Statistics;
                if (s == null) continue;
                traffic.Add(new PeerTraffic(peer.Id, s.PacketsSent, s.PacketsReceived,
                    s.BytesSent, s.BytesReceived, s.PacketLoss, s.PacketLossPercent));
            }
            return traffic;
        }

        public ServerTraffic SampleServerTraffic()
        {
            var statistics = _netManager.Statistics;
            return new ServerTraffic(
                statistics.PacketsSent,
                statistics.PacketsReceived,
                statistics.BytesSent,
                statistics.BytesReceived,
                statistics.PacketLoss,
                statistics.PacketLossPercent);
        }

        public void Send(int clientId, INetSerializable packet, DeliveryMethod method)
        {
            Send(clientId, packet, NetworkChannels.Default, method);
        }

        public void Send<TPacket>(int clientId, TPacket packet, DeliveryMethod method)
            where TPacket : INetSerializable
        {
            Send(clientId, packet, NetworkChannels.Default, method);
        }

        public void Send(int clientId, INetSerializable packet, byte channel, DeliveryMethod method)
        {
            var peer = _netManager.GetPeerById(clientId);
            if (peer == null) return;

            var writer = NetSerializablePacketWriter.WriteToShared(packet);
            peer.Send(writer, channel, method);
        }

        public void Send<TPacket>(int clientId, TPacket packet, byte channel, DeliveryMethod method)
            where TPacket : INetSerializable
        {
            var peer = _netManager.GetPeerById(clientId);
            if (peer == null) return;

            var writer = NetSerializablePacketWriter.WriteToShared(packet);
            peer.Send(writer, channel, method);
        }

        public void Multicast(IEnumerable<int> clientIds, INetSerializable packet, DeliveryMethod method)
        {
            Multicast(clientIds, packet, NetworkChannels.Default, method);
        }

        public void Multicast<TPacket>(IEnumerable<int> clientIds, TPacket packet, DeliveryMethod method)
            where TPacket : INetSerializable
        {
            Multicast(clientIds, packet, NetworkChannels.Default, method);
        }

        public void Multicast(IEnumerable<int> clientIds, INetSerializable packet, byte channel, DeliveryMethod method)
        {
            NetDataWriter writer = null;
            foreach (var clientId in clientIds)
            {
                try
                {
                    var peer = _netManager.GetPeerById(clientId);
                    if (peer == null) continue;
                    if (writer == null)
                        writer = NetSerializablePacketWriter.WriteToShared(packet);
                    peer.Send(writer, channel, method);
                }
                catch (Exception e)
                {
                    _logger.Error($"Failed to send packet to client {clientId}: {e.Message}");
                }
            }
        }

        public void Multicast<TPacket>(IEnumerable<int> clientIds, TPacket packet, byte channel, DeliveryMethod method)
            where TPacket : INetSerializable
        {
            NetDataWriter writer = null;
            foreach (var clientId in clientIds)
            {
                try
                {
                    var peer = _netManager.GetPeerById(clientId);
                    if (peer == null) continue;
                    if (writer == null)
                        writer = NetSerializablePacketWriter.WriteToShared(packet);
                    peer.Send(writer, channel, method);
                }
                catch (Exception e)
                {
                    _logger.Error($"Failed to send packet to client {clientId}: {e.Message}");
                }
            }
        }

        public void Broadcast(INetSerializable packet, DeliveryMethod method)
        {
            NetDataWriter writer = null;
            var peers = _netManager.ConnectedPeerList;
            for (var i = 0; i < peers.Count; i++)
            {
                var peer = peers[i];
                try
                {
                    if (writer == null)
                        writer = NetSerializablePacketWriter.WriteToShared(packet);
                    peer.Send(writer, NetworkChannels.Default, method);
                }
                catch (Exception e)
                {
                    _logger.Error($"Failed to send packet to client {peer.Id}: {e.Message}");
                }
            }
        }

        public void Broadcast<TPacket>(TPacket packet, DeliveryMethod method)
            where TPacket : INetSerializable
        {
            NetDataWriter writer = null;
            var peers = _netManager.ConnectedPeerList;
            for (var i = 0; i < peers.Count; i++)
            {
                var peer = peers[i];
                try
                {
                    if (writer == null)
                        writer = NetSerializablePacketWriter.WriteToShared(packet);
                    peer.Send(writer, NetworkChannels.Default, method);
                }
                catch (Exception e)
                {
                    _logger.Error($"Failed to send packet to client {peer.Id}: {e.Message}");
                }
            }
        }
    }
}
