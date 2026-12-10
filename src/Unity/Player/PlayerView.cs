using GOILauncher.Multiplayer.Client.Services;
using GOILauncher.Multiplayer.Core.Data.Models;
using GOILauncher.Multiplayer.Unity.Models;
using GOILauncher.Multiplayer.Unity.Spectating;

namespace GOILauncher.Multiplayer.Unity.Player
{
    /// <summary>
    /// UI 看到的一名玩家。它不保存任何事实，只记住 Id 和权威来源，每次读属性都回去取，
    /// 所以可以存在列表行上跨帧复用——换成存 PlayerInfo 就会在对方改名或状态变化后读到旧值。
    ///
    /// 派生显示值（距离，以后可能的高度差、进度）放在这里，不放在 IMultiplayerClient 上：
    /// 否则每加一列就得给门面加一个方法。也不要放进 PlayerInfo——那是协议模型，服务端也在用。
    ///
    /// 用值类型是为了让 UI 按帧重新枚举名单时不给每个玩家分配对象，
    /// 也省掉一份要跟着名单增删的 id→条目 字典。
    /// </summary>
    public struct PlayerView
    {
        private readonly int _id;
        private readonly IPlayerService _roster;
        private readonly IPlayerManager _instances;
        private readonly ISpectatorService _spectator;

        public PlayerView(int id, IPlayerService roster, IPlayerManager instances, ISpectatorService spectator = null)
        {
            _id = id;
            _roster = roster;
            _instances = instances;
            _spectator = spectator;
        }

        public int Id
        {
            get { return _id; }
        }

        public string Name
        {
            get
            {
                PlayerInfo info = Info;
                return info == null ? string.Empty : info.Name;
            }
        }

        public Platform Platform
        {
            get
            {
                PlayerInfo info = Info;
                return info == null ? default(Platform) : info.Platform;
            }
        }

        public PlayerStatus Status
        {
            get
            {
                PlayerInfo info = Info;
                return info == null ? PlayerStatus.NotInGame : info.Status;
            }
        }

        public bool IsInGame
        {
            get { return Status.IsInGame(); }
        }

        public bool IsPlaying
        {
            get { return Status.IsPlaying(); }
        }

        public bool IsSpectating
        {
            get { return Status.IsSpectating(); }
        }

        public bool IsLocal
        {
            get
            {
                if (_roster == null)
                    return false;

                PlayerInfo local = _roster.LocalPlayer;
                return local != null && local.Id == _id;
            }
        }

        /// <summary>
        /// 到本地玩家的直线距离（米）。null 表示这名玩家当前没有远端实例——未在游戏中、
        /// 旁观中、实例池已满、首个状态包还没到都属于正常情况，本地玩家自己也是 null。
        /// </summary>
        public float? Distance
        {
            get
            {
                if (_instances == null)
                    return null;

                RemotePlayer remote = _instances.GetPlayer(_id) as RemotePlayer;
                return remote == null ? (float?)null : remote.DistanceToLocalPlayer;
            }
        }

        /// <summary>能否传送到该玩家（旁观期间禁传送，且对方必须有活跃的远端实例）。</summary>
        public bool CanTeleport
        {
            get
            {
                if (IsLocal)
                    return false;

                if (_spectator != null && _spectator.IsSpectating)
                    return false;

                return Distance.HasValue;
            }
        }

        /// <summary>能否进入或切换到旁观该玩家。</summary>
        public bool CanSpectate
        {
            get
            {
                return _spectator != null && _spectator.CanSpectate(_id);
            }
        }

        /// <summary>本地玩家当前是否正在旁观该玩家。</summary>
        public bool IsSpectatingTarget
        {
            get
            {
                return _spectator != null && _spectator.TargetPlayerId == _id;
            }
        }

        // 名单里已经没有这个 Id（刚离开），或者拿到的是 default(PlayerView) 时返回 null，
        // 让调用方读到空值而不是抛异常。
        private PlayerInfo Info
        {
            get
            {
                PlayerInfo info;
                if (_roster != null && _roster.TryGetPlayer(_id, out info))
                    return info;

                return null;
            }
        }
    }
}
