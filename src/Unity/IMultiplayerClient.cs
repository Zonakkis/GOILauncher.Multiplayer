using GOILauncher.Multiplayer.Core.Data.Models;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using GOILauncher.Multiplayer.Client.Models;
using GOILauncher.Multiplayer.Unity.Player;

namespace GOILauncher.Multiplayer.Unity
{
    /// <summary>
    /// UI 宿主访问客户端的唯一入口。约定见 docs/agent/ui-facade.md：
    /// 新增能力挂在这里（或 IMultiplayerServer）下面，不要为它新开一个根接口，
    /// 也不要让 UI 直接订阅 IClientEventBus。
    /// </summary>
    public interface IMultiplayerClient
    {
        bool IsConnected { get; }
        /// <summary>Server-wide public directory; no room passwords or foreign rosters.</summary>
        IEnumerable<RoomInfo> Rooms { get; }
        /// <summary>Null until the first authoritative room snapshot, and after disconnect.</summary>
        RoomInfo CurrentRoom { get; }
        bool IsRoomOperationPending { get; }
        event Action RoomListUpdated;
        /// <summary>Membership or current room metadata changed. Does not necessarily mean a room switch.</summary>
        event Action CurrentRoomChanged;
        event Action<RoomOperationResult> RoomOperationCompleted;
        /// <summary>Re-read ChatMessages even when no new message was appended.</summary>
        event Action ChatHistoryReset;
        void RefreshRooms();
        void CreateRoom(string name, string password, int maxPlayers);
        void JoinRoom(int roomId, string password);
        void LeaveRoom();
        void UpdateRoom(int roomId, string name, int maxPlayers, RoomPasswordChange passwordChange, string password);
        ReadOnlyCollection<Message> ChatMessages { get; }

        /// <summary>
        /// 本地玩家的视图。只读。
        /// </summary>
        PlayerView LocalPlayer { get; }
        
        /// <summary>
        /// 当前名单（含本地玩家）。条目是读透权威来源的视图而不是快照，
        /// 可以存在 UI 行上跨帧复用。
        /// </summary>
        IEnumerable<PlayerView> Players { get; }

        bool TryGetPlayer(int playerId, out PlayerView player);

        /// <summary>
        /// 连接建立。此时 IsConnected 已经为 true。
        /// </summary>
        event Action Connected;

        /// <summary>
        /// 连接断开，参数是原因文本。主动断开、连接失败和掉线都走这一个事件，
        /// 是哪一种由 UI 自己记录的意图判断（门面不猜 UI 的状态机）。
        /// </summary>
        event Action<string> Disconnected;

        /// <summary>
        /// 收到聊天消息，参数是这一条消息。UI 可以二选一：
        /// 忽略参数、从 ChatMessages 读全量重绘（要完整聊天记录时最省事），
        /// 或者按参数的 Type 过滤、自攒一份自己的记录（只关心部分消息时不用每次扫全量）。
        /// </summary>
        event Action<Message> ChatMessageReceived;

        /// <summary>
        /// 名单结构变化（加入 / 离开 / 进出游戏 / 断线）时触发。
        /// 距离这类每帧都在变的值不走事件，由 UI 自己按需读 PlayerView。
        /// </summary>
        event Action PlayerListUpdated;

        void Connect(string host, int port, string playerName);
        void Disconnect();
        void SendMessage(MessageType type, string message);

        /// <summary>
        /// 把本地玩家传送到指定玩家处。对方当前没有远端实例（未在游戏中、旁观中、实例池已满、
        /// 本地自己不在游戏里或正在旁观）或传的是自己的 Id 时什么都不做。
        /// UI 按 <see cref="PlayerView.CanTeleport"/> 决定按钮可用性。
        /// </summary>
        void TeleportTo(int playerId);

        /// <summary>当前本地玩家是否处于旁观模式。</summary>
        bool IsSpectating { get; }

        /// <summary>当前正在旁观的目标玩家 ID；未旁观时为 null。</summary>
        int? SpectatingPlayerId { get; }

        /// <summary>进入旁观、切换旁观目标或退出旁观时触发。</summary>
        event Action SpectateStateChanged;

        /// <summary>开始旁观指定玩家，或在旁观期间无缝切换到该玩家。</summary>
        bool StartSpectating(int playerId);

        /// <summary>退出旁观模式并恢复本地玩家控制。</summary>
        void StopSpectating();

        /// <summary>在当前可旁观玩家之间切换目标（正数下一个，负数上一个）。</summary>
        bool SwitchSpectateTarget(int direction);
    }
}
