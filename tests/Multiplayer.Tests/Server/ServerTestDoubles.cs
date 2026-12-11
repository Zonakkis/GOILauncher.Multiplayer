using System;
using System.Collections.Generic;
using GOILauncher.Multiplayer.Core.Data;
using GOILauncher.Multiplayer.Core.Data.Constants;
using GOILauncher.Multiplayer.Network;
using LiteNetLib;
using LiteNetLib.Utils;

namespace GOILauncher.Multiplayer.Tests.Server
{
    /// <summary>
    /// Records what the server tried to put on the wire so packet handlers can be
    /// asserted on without a live socket.
    /// </summary>
    internal sealed class FakeNetworkServer : INetworkServer
    {
        public List<SentPacket> Sent { get; private set; }

        public FakeNetworkServer()
        {
            Sent = new List<SentPacket>();
        }

        public bool IsRunning { get; set; }

        public void Start(int port) { IsRunning = true; }
        public void Stop() { IsRunning = false; }
        public void Poll() { }
        public void Dispose() { }

        /// <summary>Tests feed the traffic rows the observation facade pulls each poll.</summary>
        public List<PeerTraffic> PeerTraffic = new List<PeerTraffic>();
        public List<PeerTraffic> SamplePeerTraffic() { return new List<PeerTraffic>(PeerTraffic); }

        public ServerTraffic TotalTraffic = ServerTraffic.Empty;
        public ServerTraffic SampleServerTraffic() { return TotalTraffic; }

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
            Sent.Add(new SentPacket(clientId, packet, channel, method));
        }

        public void Send<TPacket>(int clientId, TPacket packet, byte channel, DeliveryMethod method)
            where TPacket : INetSerializable
        {
            Sent.Add(new SentPacket(clientId, packet, channel, method));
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
            foreach (var clientId in clientIds)
            {
                Send(clientId, packet, channel, method);
            }
        }

        public void Multicast<TPacket>(IEnumerable<int> clientIds, TPacket packet, byte channel, DeliveryMethod method)
            where TPacket : INetSerializable
        {
            foreach (var clientId in clientIds)
            {
                Send(clientId, packet, channel, method);
            }
        }

        public void Broadcast(INetSerializable packet, DeliveryMethod method)
        {
            throw new NotSupportedException("Broadcast is not exercised by these tests.");
        }

        public void Broadcast<TPacket>(TPacket packet, DeliveryMethod method)
            where TPacket : INetSerializable
        {
            throw new NotSupportedException("Broadcast is not exercised by these tests.");
        }
    }

    internal sealed class SentPacket
    {
        public int ClientId { get; private set; }
        public INetSerializable Packet { get; private set; }
        public byte Channel { get; private set; }
        public DeliveryMethod Method { get; private set; }

         public SentPacket(int clientId, INetSerializable packet, byte channel, DeliveryMethod method)
        {
            ClientId = clientId;
            Packet = packet;
            Channel = channel;
            Method = method;
        }
    }

    /// <summary>
    /// Captures the handlers a server module registers, so tests can feed packets in
    /// with an arbitrary <see cref="PacketSender"/>.
    /// </summary>
    internal sealed class RecordingServerDispatcher : IServerPacketDispatcher
    {
        private readonly Dictionary<Type, Delegate> _handlers = new Dictionary<Type, Delegate>();

        public void RegisterStruct<TPacket>(Action<TPacket, PacketSender> onReceive)
            where TPacket : struct, INetSerializable
        {
            _handlers[typeof(TPacket)] = onReceive;
        }

        public void RegisterClass<TPacket>(Action<TPacket, PacketSender> onReceive)
            where TPacket : class, INetSerializable, new()
        {
            _handlers[typeof(TPacket)] = onReceive;
        }

        public void Dispatch(PacketSender sender, NetDataReader reader)
        {
        }

        public void Receive<TPacket>(TPacket packet, int senderId)
            where TPacket : INetSerializable
        {
            Delegate handler;
            if (!_handlers.TryGetValue(typeof(TPacket), out handler))
            {
                throw new InvalidOperationException(
                    "No handler registered for " + typeof(TPacket).Name);
            }

            ((Action<TPacket, PacketSender>)handler)(packet, new PacketSender(senderId));
        }

        public void ReceivePacket(INetSerializable packet, int senderId)
        { _handlers[packet.GetType()].DynamicInvoke(packet, new PacketSender(senderId)); }

        public bool HasHandlerFor<TPacket>()
        {
            return _handlers.ContainsKey(typeof(TPacket));
        }
    }
}
