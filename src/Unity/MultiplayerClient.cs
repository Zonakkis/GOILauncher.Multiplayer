using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using GOILauncher.Multiplayer.Client.Events;
using GOILauncher.Multiplayer.Client.Models;
using GOILauncher.Multiplayer.Client.Services;
using GOILauncher.Multiplayer.Core.Data.Models;
using GOILauncher.Multiplayer.Core.Event;
using GOILauncher.Multiplayer.Unity.Events;
using GOILauncher.Multiplayer.Unity.Extensions;
using GOILauncher.Multiplayer.Unity.Models;
using GOILauncher.Multiplayer.Unity.Player;
using GOILauncher.Multiplayer.Unity.Spectating;
using UnityEngine;

namespace GOILauncher.Multiplayer.Unity
{

    public class MultiplayerClient : MonoBehaviour, IMultiplayerClient
    {
        private bool _initialized;

        /// <summary>
        /// 读透当前有没有连接。门面没有"关着但还在"这种状态：整张对象图随联机一起销毁，
        /// 所以这里不需要再 AND 一次开关。
        /// </summary>
        public bool IsConnected => ClientService.IsConnected;
        public ReadOnlyCollection<Message> ChatMessages => ChatService.Messages;
        public IClientService ClientService { get; set; }
        public IPlayerService PlayerService { get; set; }
        public IChatService ChatService { get; set; }
        public IRoomService RoomService { get; set; }
        public IEnumerable<RoomInfo> Rooms => RoomService.Rooms;
        public RoomInfo CurrentRoom => RoomService.CurrentRoom;
        public bool IsRoomOperationPending => RoomService.IsOperationPending;
        public event Action RoomListUpdated;
        public event Action CurrentRoomChanged;
        public event Action<RoomOperationResult> RoomOperationCompleted;
        public event Action ChatHistoryReset;
        public IClientEventBus EventBus { get; set; }
        public IGameManager GameManager { get; set; }
        public IPlayerManager PlayerManager { get; set; }
        public ISpectatorService SpectatorService { get; set; }

        public bool IsSpectating => SpectatorService != null && SpectatorService.IsSpectating;
        public int? SpectatingPlayerId => SpectatorService?.TargetPlayerId;

        public event Action Connected;
        public event Action<string> Disconnected;
        public event Action<Message> ChatMessageReceived;
        public event Action PlayerListUpdated;
        public event Action SpectateStateChanged;


        /// <summary>
        /// 本地玩家的视图。只读。
        /// </summary>
        public PlayerView LocalPlayer => new PlayerView(PlayerService.LocalPlayer.Id, PlayerService, PlayerManager, SpectatorService);


        /// <summary>
        /// 每次枚举都现场造 PlayerView，不留副本：名单的唯一所有者是 PlayerService。
        /// </summary>
        public IEnumerable<PlayerView> Players
        {
            get
            {
                foreach (PlayerInfo info in PlayerService.Players)
                    yield return new PlayerView(info.Id, PlayerService, PlayerManager, SpectatorService);
            }
        }

        public bool TryGetPlayer(int playerId, out PlayerView player)
        {
            PlayerInfo info;
            if (!PlayerService.TryGetPlayer(playerId, out info))
            {
                player = default(PlayerView);
                return false;
            }

            player = new PlayerView(info.Id, PlayerService, PlayerManager, SpectatorService);
            return true;
        }

        public void Init()
        {
            if (_initialized)
                return;

            _initialized = true;
            EventBus.Subscribe<GameStartedEvent>(OnGameStartedEvent);
            EventBus.Subscribe<GameQuitEvent>(OnGameQuitEvent);
            EventBus.Subscribe<PlayerListUpdatedEvent>(OnPlayerListUpdatedEvent);
            // 门面把下层事件转成自己的事件，UI 不需要认识 EventBus 上的事件类型，
            // 也不会看到服务端角色的事件（两个角色使用独立总线）。
            EventBus.Subscribe<ServerConnectedEvent>(OnServerConnectedEvent);
            EventBus.Subscribe<ServerDisconnectedEvent>(OnServerDisconnectedEvent);
            EventBus.Subscribe<ChatMessageEvent>(OnChatMessageEvent);
            EventBus.Subscribe<RoomListUpdatedEvent>(e => RoomListUpdated?.Invoke());
            EventBus.Subscribe<CurrentRoomChangedEvent>(e => CurrentRoomChanged?.Invoke());
            EventBus.Subscribe<RoomOperationCompletedEvent>(e => RoomOperationCompleted?.Invoke(e.Result));
            EventBus.Subscribe<ChatHistoryResetEvent>(e => ChatHistoryReset?.Invoke());
            EventBus.Subscribe<SpectateStateChangedEvent>(e => SpectateStateChanged?.Invoke());
        }

        private void Update()
        {
            ClientService?.Poll();
        }

        public void Connect(string host, int port, string playerName)
        {
            var status = GameManager.IsInGame ? PlayerStatus.Playing : PlayerStatus.NotInGame;
            var playerInfo = new PlayerInfo(0, playerName, Application.platform.ToPlatform(), status);

            PlayerService.SetLocalPlayerInfo(playerInfo);
            ClientService.Connect(host, port);
        }

        public void RefreshRooms() { RoomService.RefreshRooms(); }
        public void CreateRoom(string name, string password, int maxPlayers)
        { RoomService.CreateRoom(name, password, maxPlayers); }
        public void JoinRoom(int roomId, string password)
        { RoomService.JoinRoom(roomId, password); }
        public void LeaveRoom() { RoomService.LeaveRoom(); }
        public void UpdateRoom(int roomId, string name, int maxPlayers, RoomPasswordChange passwordChange, string password)
        { RoomService.UpdateRoom(roomId, name, maxPlayers, passwordChange, password); }

        public void Disconnect()
        {
            ClientService.Disconnect();
        }

        public void SendMessage(MessageType type, string message)
        {
            ChatService.SendMessage(type, message);
        }

        /// <summary>
        /// 门面只做取件：拿到本地玩家和目标实例两个对象，具体怎么搬在 LocalPlayer.TeleportTo。
        /// </summary>
        public void TeleportTo(int playerId)
        {
            if (IsSpectating)
                return;

            // 本地不在游戏里时 PlayerManager.LocalPlayer 为 null；
            // 传自己的 Id 时 GetPlayer 返回的是 LocalPlayer，as RemotePlayer 自然落空，
            // 所以"能不能传"这两种情况都不用单独判。
            LocalPlayer local = PlayerManager.LocalPlayer;
            RemotePlayer target = PlayerManager.GetPlayer(playerId) as RemotePlayer;
            if (local == null || target == null)
                return;

            local.TeleportTo(target.transform);
        }

        public bool StartSpectating(int playerId)
        {
            return SpectatorService != null && SpectatorService.StartSpectating(playerId);
        }

        public void StopSpectating()
        {
            SpectatorService?.StopSpectating();
        }

        public bool SwitchSpectateTarget(int direction)
        {
            return SpectatorService != null && SpectatorService.SwitchTarget(direction);
        }

        private void OnGameStartedEvent(GameStartedEvent @event)
        {
            PlayerService.SetStatus(PlayerStatus.Playing);
        }

        private void OnGameQuitEvent(GameQuitEvent @event)
        {
            PlayerService.SetStatus(PlayerStatus.NotInGame);
        }

        private void OnPlayerListUpdatedEvent(PlayerListUpdatedEvent @event)
        {
            PlayerListUpdated?.Invoke();
        }

        private void OnServerConnectedEvent(ServerConnectedEvent @event)
        {
            Connected?.Invoke();
        }

        private void OnServerDisconnectedEvent(ServerDisconnectedEvent @event)
        {
            Disconnected?.Invoke(@event.Reason);
        }

        private void OnChatMessageEvent(ChatMessageEvent @event)
        {
            ChatMessageReceived?.Invoke(@event.Message);
        }
    }
}
