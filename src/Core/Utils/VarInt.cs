using LiteNetLib.Utils;

namespace GOILauncher.Multiplayer.Core.Utils
{
    /// <summary>
    /// LEB128 无符号变长整数读写扩展，用于压缩 MembershipId / PlayerId 等高频单调整数。
    /// 畸形或截断载荷统一抛出 <see cref="ParseException"/>，由 PacketDispatcher 安全丢弃。
    /// </summary>
    public static class VarInt
    {
        public static void PutVarULong(this NetDataWriter writer, ulong value)
        {
            while (value >= 0x80UL)
            {
                writer.Put((byte)((value & 0x7FUL) | 0x80UL));
                value >>= 7;
            }
            writer.Put((byte)value);
        }

        public static ulong GetVarULong(this NetDataReader reader)
        {
            ulong result = 0;
            var shift = 0;
            while (true)
            {
                if (reader.AvailableBytes < 1)
                    throw new ParseException("Unexpected end of packet while reading VarULong.");

                var b = reader.GetByte();
                if (shift == 63 && b > 1)
                    throw new ParseException("VarULong exceeds 64 bits.");

                result |= (ulong)(b & 0x7F) << shift;
                if ((b & 0x80) == 0)
                    return result;

                shift += 7;
                if (shift > 63)
                    throw new ParseException("VarULong exceeds maximum encoded length.");
            }
        }

        public static void PutVarUInt(this NetDataWriter writer, uint value)
        {
            while (value >= 0x80u)
            {
                writer.Put((byte)((value & 0x7Fu) | 0x80u));
                value >>= 7;
            }
            writer.Put((byte)value);
        }

        public static uint GetVarUInt(this NetDataReader reader)
        {
            uint result = 0;
            var shift = 0;
            while (true)
            {
                if (reader.AvailableBytes < 1)
                    throw new ParseException("Unexpected end of packet while reading VarUInt.");

                var b = reader.GetByte();
                if (shift == 28 && b > 0x0F)
                    throw new ParseException("VarUInt exceeds 32 bits.");

                result |= (uint)(b & 0x7F) << shift;
                if ((b & 0x80) == 0)
                    return result;

                shift += 7;
                if (shift > 28)
                    throw new ParseException("VarUInt exceeds maximum encoded length.");
            }
        }
    }
}
