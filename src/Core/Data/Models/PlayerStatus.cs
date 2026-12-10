namespace GOILauncher.Multiplayer.Core.Data.Models
{
    public enum PlayerStatus : byte
    {
        NotInGame = 0,
        Playing = 1,
        Spectating = 2,
    }

    public static class PlayerStatusExtensions
    {
        public static bool IsValid(this PlayerStatus status)
        {
            return status == PlayerStatus.NotInGame
                || status == PlayerStatus.Playing
                || status == PlayerStatus.Spectating;
        }

        public static bool IsInGame(this PlayerStatus status)
        {
            return status != PlayerStatus.NotInGame;
        }

        public static bool IsPlaying(this PlayerStatus status)
        {
            return status == PlayerStatus.Playing;
        }

        public static bool IsSpectating(this PlayerStatus status)
        {
            return status == PlayerStatus.Spectating;
        }
    }
}
