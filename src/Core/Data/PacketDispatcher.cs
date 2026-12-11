using System;
using GOILauncher.Multiplayer.Core.Log;
using LiteNetLib.Utils;

namespace GOILauncher.Multiplayer.Core.Data
{
    public abstract class PacketDispatcher : IPacketDispatcher
    {
        private readonly Action<NetDataReader, PacketSender>[] _handlers = new Action<NetDataReader, PacketSender>[256];
        private readonly ILogger<PacketDispatcher> _logger;

        protected PacketDispatcher(ILogger<PacketDispatcher> logger)
        {
            _logger = logger;
        }

        public void RegisterStruct<TPacket>(Action<TPacket, PacketSender> onReceive)
             where TPacket : struct, INetSerializable
        {
            if (onReceive == null)
                throw new ArgumentNullException("onReceive");

            var id = (byte)PacketRegistry.GetId<TPacket>();
            _handlers[id] = (reader, sender) =>
            {
                var packet = default(TPacket);
                packet.Deserialize(reader);
                onReceive(packet, sender);
            };
        }

        public void RegisterClass<TPacket>(Action<TPacket, PacketSender> onReceive)
             where TPacket : class, INetSerializable, new()
        {
            if (onReceive == null)
                throw new ArgumentNullException("onReceive");

            var id = (byte)PacketRegistry.GetId<TPacket>();
            _handlers[id] = (reader, sender) =>
            {
                var packet = new TPacket();
                packet.Deserialize(reader);
                onReceive(packet, sender);
            };
        }

        public void Dispatch(PacketSender sender, NetDataReader reader)
        {
            try
            {
                while (!reader.EndOfData)
                {
                    var rawId = reader.GetByte();
                    var handler = _handlers[rawId];
                    if (handler == null)
                    {
                        if (_logger != null)
                            _logger.Warn("Discarded unhandled packet {PacketType} ({RawId}) from peer {PeerId}.",
                                (PacketType)rawId, rawId, sender.Id);
                        return;
                    }

                    handler(reader, sender);
                }
            }
            catch (ParseException ex)
            {
                // A packet belonging to the other role, or a malformed one, must not
                // abort the whole PollEvents pass.
                if (_logger != null)
                    _logger.Warn("Discarded malformed packet from peer {PeerId}: {Reason}", sender.Id, ex.Message);
            }
            catch (IndexOutOfRangeException ex)
            {
                if (_logger != null)
                    _logger.Warn("Discarded truncated packet from peer {PeerId}: {Reason}", sender.Id, ex.Message);
            }
            catch (ArgumentException ex)
            {
                if (_logger != null)
                    _logger.Warn("Discarded truncated packet from peer {PeerId}: {Reason}", sender.Id, ex.Message);
            }
        }
    }

    public sealed class ClientPacketDispatcher : PacketDispatcher, IClientPacketDispatcher
    {
        public ClientPacketDispatcher(ILogger<PacketDispatcher> logger)
            : base(logger)
        {
        }
    }

    public sealed class ServerPacketDispatcher : PacketDispatcher, IServerPacketDispatcher
    {
        public ServerPacketDispatcher(ILogger<PacketDispatcher> logger)
            : base(logger)
        {
        }
    }
}
