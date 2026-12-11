using System;
using System.Collections.Generic;
using GOILauncher.Multiplayer.Core.Data.Packets;
using LiteNetLib.Utils;

namespace GOILauncher.Multiplayer.Core.Data
{
    /// <summary>
    /// 全协议单字节包头枚举（替代 8 字节 FNV-1a 类型名哈希）。
    /// C2S 占用 1..99，S2C 占用 100..239，240..255 预留给单元测试。
    /// </summary>
    public enum PacketType : byte
    {
        C2SClientHandShake = 1,
        C2SPlayerState = 2,
        C2SPlayerStatusUpdate = 3,
        C2SChatMessage = 4,
        C2SRoomOperation = 5,
        C2SOpeningState = 6,
        C2SSkinManifest = 7,
        C2SSkinData = 8,
        C2SSkinRequest = 9,

        S2CServerHandShake = 100,
        S2CPlayerList = 101,
        S2CPlayerJoined = 102,
        S2CPlayerLeft = 103,
        S2CPlayerState = 104,
        S2CPlayerStatusUpdate = 105,
        S2CChatMessage = 106,
        S2CRoomList = 107,
        S2CRoomOperationResult = 108,
        S2COpeningState = 109,
        S2CSkinManifest = 110,
        S2CSkinData = 111,
        S2CSkinUnavailable = 112
    }

    internal static class PacketRegistry
    {
        private static readonly object SyncRoot = new object();
        private static readonly Dictionary<Type, PacketType> TypeToId = new Dictionary<Type, PacketType>
        {
            { typeof(C2SClientHandShakePacket), PacketType.C2SClientHandShake },
            { typeof(C2SPlayerStatePacket), PacketType.C2SPlayerState },
            { typeof(C2SPlayerStatusUpdatePacket), PacketType.C2SPlayerStatusUpdate },
            { typeof(C2SChatMessagePacket), PacketType.C2SChatMessage },
            { typeof(C2SRoomOperationPacket), PacketType.C2SRoomOperation },
            { typeof(C2SOpeningStatePacket), PacketType.C2SOpeningState },
            { typeof(C2SSkinManifestPacket), PacketType.C2SSkinManifest },
            { typeof(C2SSkinDataPacket), PacketType.C2SSkinData },
            { typeof(C2SSkinRequestPacket), PacketType.C2SSkinRequest },

            { typeof(S2CServerHandShakePacket), PacketType.S2CServerHandShake },
            { typeof(S2CPlayerListPacket), PacketType.S2CPlayerList },
            { typeof(S2CPlayerJoinedPacket), PacketType.S2CPlayerJoined },
            { typeof(S2CPlayerLeftPacket), PacketType.S2CPlayerLeft },
            { typeof(S2CPlayerStatePacket), PacketType.S2CPlayerState },
            { typeof(S2CPlayerStatusUpdatePacket), PacketType.S2CPlayerStatusUpdate },
            { typeof(S2CChatMessagePacket), PacketType.S2CChatMessage },
            { typeof(S2CRoomListPacket), PacketType.S2CRoomList },
            { typeof(S2CRoomOperationResultPacket), PacketType.S2CRoomOperationResult },
            { typeof(S2COpeningStatePacket), PacketType.S2COpeningState },
            { typeof(S2CSkinManifestPacket), PacketType.S2CSkinManifest },
            { typeof(S2CSkinDataPacket), PacketType.S2CSkinData },
            { typeof(S2CSkinUnavailablePacket), PacketType.S2CSkinUnavailable }
        };

        public static PacketType GetId<TPacket>()
            where TPacket : INetSerializable
        {
            return TypeIdCache<TPacket>.Id;
        }

        public static PacketType GetId(Type packetType)
        {
            if (packetType == null)
                throw new ArgumentNullException("packetType");

            PacketType id;
            lock (SyncRoot)
            {
                if (TypeToId.TryGetValue(packetType, out id))
                    return id;
            }

            throw new InvalidOperationException("Unregistered packet type: " + packetType.FullName);
        }

        internal static void RegisterForTests<TPacket>(PacketType id)
            where TPacket : INetSerializable
        {
            lock (SyncRoot)
            {
                TypeToId[typeof(TPacket)] = id;
            }
        }

        private static class TypeIdCache<TPacket>
            where TPacket : INetSerializable
        {
            public static readonly PacketType Id = GetId(typeof(TPacket));
        }
    }
}
