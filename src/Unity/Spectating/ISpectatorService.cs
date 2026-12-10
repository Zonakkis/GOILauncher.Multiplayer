namespace GOILauncher.Multiplayer.Unity.Spectating
{
    public interface ISpectatorService
    {
        bool IsSpectating { get; }
        int? TargetPlayerId { get; }
        bool CanSpectate(int playerId);
        bool StartSpectating(int playerId);
        void StopSpectating();
        bool SwitchTarget(int direction);
    }
}
