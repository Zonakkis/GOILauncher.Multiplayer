namespace GOILauncher.Multiplayer.Core.Utils
{
    public static class SequenceNumber
    {
        private const ushort HalfRange = 0x8000;

        /// <summary>
        /// Compares 16-bit sequence numbers while allowing the counter to wrap around
        /// (~18.2 minutes at 60 Hz). The exact half-range distance is treated as ambiguous
        /// and rejected.
        /// </summary>
        public static bool IsNewer(ushort candidate, ushort current)
        {
            var distance = unchecked((ushort)(candidate - current));
            return distance != 0 && distance < HalfRange;
        }
    }
}
