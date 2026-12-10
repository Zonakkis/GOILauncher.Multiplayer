namespace GOILauncher.Multiplayer.Unity.Events
{
    /// <summary>
    /// 本地旁观状态发生变化（进入旁观、切换目标、退出旁观）时发布。
    /// 发布前 ISpectatorService 的状态已完成更新。
    /// </summary>
    public sealed class SpectateStateChangedEvent
    {
        public bool IsSpectating { get; }
        public int? TargetPlayerId { get; }
        public bool WasSpectating { get; }

        public SpectateStateChangedEvent(bool isSpectating, int? targetPlayerId, bool wasSpectating)
        {
            IsSpectating = isSpectating;
            TargetPlayerId = targetPlayerId;
            WasSpectating = wasSpectating;
        }
    }
}
