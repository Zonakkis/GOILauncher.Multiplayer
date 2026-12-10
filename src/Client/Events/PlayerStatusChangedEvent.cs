using GOILauncher.Multiplayer.Core.Data.Models;

namespace GOILauncher.Multiplayer.Client.Events
{
    /// <summary>
    /// 某个远端玩家的游戏状态发生变化时发布（此时 IPlayerService 中的名单已更新为最新状态）。
    /// </summary>
    public class PlayerStatusChangedEvent
    {
        public PlayerInfo Player { get; }
        public PlayerStatus PreviousStatus { get; }

        public PlayerStatusChangedEvent(PlayerInfo player, PlayerStatus previousStatus)
        {
            Player = player;
            PreviousStatus = previousStatus;
        }
    }
}
