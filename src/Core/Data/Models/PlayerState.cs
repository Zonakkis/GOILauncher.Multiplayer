using System;
using LiteNetLib.Utils;

namespace GOILauncher.Multiplayer.Core.Data.Models
{
    /// <summary>
    /// 缸人 5 自由度姿态（线上固定 14 字节）：
    /// PlayerX / PlayerY（各 float32）、PlayerRotation / HammerAngle（各 ushort 量化至 [0, 360°)）、
    /// HammerExtension（short 量化至 [-4, +4] 米）。
    /// </summary>
    public struct PlayerState : INetSerializable
    {
        public const int SerializedByteLength = 14;
        public const float MaxHammerExtension = 4f;

        private const float AngleScale = 65536f / 360f;
        private const float AngleInverseScale = 360f / 65536f;

        public float PlayerX { get; set; }
        public float PlayerY { get; set; }
        public float PlayerRotation { get; set; }
        public float HammerAngle { get; set; }
        public float HammerExtension { get; set; }

        public void Serialize(NetDataWriter writer)
        {
            writer.Put(PlayerX);
            writer.Put(PlayerY);
            writer.Put(QuantizeAngle(PlayerRotation));
            writer.Put(QuantizeAngle(HammerAngle));
            writer.Put(QuantizeExtension(HammerExtension));
        }

        public void Deserialize(NetDataReader reader)
        {
            PlayerX = reader.GetFloat();
            PlayerY = reader.GetFloat();
            PlayerRotation = DequantizeAngle(reader.GetUShort());
            HammerAngle = DequantizeAngle(reader.GetUShort());
            HammerExtension = DequantizeExtension(reader.GetShort());
        }

        internal static ushort QuantizeAngle(float degrees)
        {
            if (float.IsNaN(degrees) || float.IsInfinity(degrees))
                return 0;

            var wrapped = degrees % 360f;
            if (wrapped < 0f)
                wrapped += 360f;

            var scaled = (int)Math.Floor(wrapped * AngleScale + 0.5f);
            return (ushort)(scaled & 0xFFFF);
        }

        internal static float DequantizeAngle(ushort encoded)
        {
            return encoded * AngleInverseScale;
        }

        internal static short QuantizeExtension(float extension)
        {
            if (float.IsNaN(extension))
                return 0;

            var normalized = extension / MaxHammerExtension;
            if (normalized > 1f)
                normalized = 1f;
            else if (normalized < -1f)
                normalized = -1f;

            return (short)Math.Round(normalized * short.MaxValue);
        }

        internal static float DequantizeExtension(short encoded)
        {
            return (encoded / (float)short.MaxValue) * MaxHammerExtension;
        }
    }
}
