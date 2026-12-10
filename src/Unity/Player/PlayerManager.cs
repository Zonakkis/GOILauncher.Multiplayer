using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Autofac;
using GOILauncher.Multiplayer.Client.Events;
using GOILauncher.Multiplayer.Client.Services;
using GOILauncher.Multiplayer.Core.Data.Models;
using GOILauncher.Multiplayer.Core.Event;
using GOILauncher.Multiplayer.Core.Log;
using GOILauncher.Multiplayer.Unity.Events;
using GOILauncher.Multiplayer.Unity.Models;
using Object = UnityEngine.Object;

namespace GOILauncher.Multiplayer.Unity.Player
{
    /// <summary>
    /// 只负责远端玩家的 Unity 实例生命周期。名单本身不在这里维护——身份、名字和
    /// IsInGame 一律从 IPlayerService 读取，本类只保存"哪个玩家当前有实例"。
    /// </summary>
    public class PlayerManager : IPlayerManager, IStartable, IDisposable
    {
        private const int DefaultInstanceWarmUpCount = 4;

        private readonly IClientEventBus _eventBus;
        private readonly IGameManager _gameManager;
        private readonly IPlayerService _playerService;
        private readonly IPlayerInstancePool _instancePool;
        private readonly ILogger<PlayerManager> _logger;

        private readonly Dictionary<int, PlayerBase> _players = new Dictionary<int, PlayerBase>();
        private readonly List<IDisposable> _subscriptions = new List<IDisposable>();

        private LocalPlayer _localPlayer;

        public LocalPlayer LocalPlayer
        {
            get { return _localPlayer; }
        }

        public PlayerManager(IClientEventBus eventBus,
            IGameManager gameManager,
            IPlayerService playerService,
            IPlayerInstancePool instancePool,
            ILogger<PlayerManager> logger)
        {
            _eventBus = eventBus;
            _gameManager = gameManager;
            _playerService = playerService;
            _instancePool = instancePool;
            _logger = logger;
        }

        public PlayerBase GetPlayer(int playerId)
        {
            PlayerBase player;
            return _players.TryGetValue(playerId, out player) ? player : null;
        }

        public bool HasRemotePlayer(int playerId)
        {
            PlayerBase player;
            return _players.TryGetValue(playerId, out player) && player is RemotePlayer;
        }

        public IEnumerable<PlayerBase> Players
        {
            get { return _players.Values; }
        }

        void IStartable.Start()
        {
            // 订阅的都是"发生了什么"的事件。PlayerListUpdatedEvent 只是 UI 刷新信号，
            // 拿它驱动实例增删会让同一次变化走两条路径。
            _subscriptions.Add(_eventBus.Subscribe<LocalPlayerReadyEvent>(OnLocalPlayerReadyEvent));
            _subscriptions.Add(_eventBus.Subscribe<PlayerRosterReceivedEvent>(OnPlayerRosterReceivedEvent));
            _subscriptions.Add(_eventBus.Subscribe<RoomMembershipChangedEvent>(e => RemoveAllRemotePlayers()));
            _subscriptions.Add(_eventBus.Subscribe<GameStartedEvent>(OnGameStartedEvent));
            _subscriptions.Add(_eventBus.Subscribe<GameRestartedEvent>(OnGameRestartedEvent));
            _subscriptions.Add(_eventBus.Subscribe<GameQuitEvent>(OnGameQuitEvent));
            _subscriptions.Add(_eventBus.Subscribe<PlayerJoinedEvent>(OnPlayerJoinedEvent));
            _subscriptions.Add(_eventBus.Subscribe<PlayerStatusChangedEvent>(OnPlayerStatusChangedEvent));
            _subscriptions.Add(_eventBus.Subscribe<PlayerLeftEvent>(OnPlayerLeftEvent));
            _subscriptions.Add(_eventBus.Subscribe<ServerDisconnectedEvent>(OnServerDisconnectedEvent));
        }

        /// <summary>
        /// 关掉联机就是销毁整张对象图，本类是其中的一员。除了退订，还要把这一轮
        /// 建进场景里的东西撤干净——远端实例、实例池，以及挂在场景 Player 上的 LocalPlayer
        /// 组件。那个组件不在 _core 底下，不手动销毁就会活到下一轮，而下一轮的
        /// EnsureLocalPlayer 会 GetComponent 拿到它，附在它身上的却是一批已销毁的服务。
        /// 本方法自身不能出现任何 Unity 调用，Unity 对象的销毁走 DestroyLocalPlayer。
        /// </summary>
        public void Dispose()
        {
            foreach (var subscription in _subscriptions)
            {
                subscription.Dispose();
            }
            _subscriptions.Clear();

            var localPlayer = _localPlayer;
            ReleaseGamePlayers();
            if (IsAlive(localPlayer))
            {
                DestroyLocalPlayer(localPlayer);
            }
        }

        /// <summary>
        /// 先做托管引用判空再走 Unity 重载的 != 运算符：
        /// 在 Unity 运行时等价于 <c>obj != null</c>（仍能识别已销毁的伪 null）；
        /// 在无 Unity 运行时且引用裁剪版参考程序集的测试宿主里，托管 null 提前短路，
        /// 不会触发 <see cref="Object"/> 静态构造函数。
        /// </summary>
        private static bool IsAlive(Object obj)
        {
            return !ReferenceEquals(obj, null) && IsUnityObjectAlive(obj);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool IsUnityObjectAlive(Object obj)
        {
            return obj != null;
        }

        /// <summary>
        /// 单独拆出来，是因为本方法碰 Unity 引擎对象（Object.Destroy）：在没有 Unity 运行时的
        /// 进程里连进来都进不来——ECall 是在 JIT 编译整个方法时解析失败的，不是执行到那一行才
        /// 失败，所以 Dispose 里那个空判挡不住它。Dispose 本身必须保持不含任何 Unity 调用，
        /// 否则 PlayerManagerTests 里那两条 Dispose 测试连调用都进不去。
        /// 同一个理由见 MultiplayerCore.TearDown。
        /// NoInlining 是必须的：本方法只有一行，JIT 会把它内联回 Dispose，
        /// 那样 ECall 又回到 Dispose 的编译单元里，等于没拆。
        /// </summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void DestroyLocalPlayer(LocalPlayer localPlayer)
        {
            Object.Destroy(localPlayer);
        }
        private int LocalPlayerId
        {
            get
            {
                var local = _playerService.LocalPlayer;
                return local == null ? 0 : local.Id;
            }
        }

        private void OnLocalPlayerReadyEvent(LocalPlayerReadyEvent e)
        {
            _logger.Info("Handshake completed, local player id: {PlayerId}", LocalPlayerId);

            if (_gameManager.IsInGame)
            {
                InitializeGamePlayers();
            }
        }

        /// <summary>
        /// 加入一个已经有人的房间时，这些玩家不会再产生 PlayerJoinedEvent，
        /// 只能靠这一次名单快照补齐实例。
        /// </summary>
        private void OnPlayerRosterReceivedEvent(PlayerRosterReceivedEvent e)
        {
            SyncRemotePlayers();
        }

        private void OnGameStartedEvent(GameStartedEvent e)
        {
            InitializeGamePlayers();
        }

        private void OnGameRestartedEvent(GameRestartedEvent e)
        {
            ReleaseGamePlayers();
            InitializeGamePlayers();
        }

        private void OnGameQuitEvent(GameQuitEvent e)
        {
            ReleaseGamePlayers();
        }

        private void OnPlayerJoinedEvent(PlayerJoinedEvent e)
        {
            // PlayerService 先写名单再发事件，这里一定读得到。
            PlayerInfo info;
            if (_playerService.TryGetPlayer(e.PlayerId, out info))
            {
                EnsureRemoteInstance(info);
            }
        }

        private void OnPlayerStatusChangedEvent(PlayerStatusChangedEvent e)
        {
            var info = e.Player;
            if (info == null)
            {
                return;
            }

            if (info.IsPlaying)
            {
                EnsureRemoteInstance(info);
                return;
            }

            if (ReleaseRemoteInstance(info.Id))
            {
                _logger.Info("Player {PlayerName} ({PlayerId}) status changed to {Status}, remote instance released.",
                    info.Name, info.Id, info.Status);
            }
        }

        private void OnPlayerLeftEvent(PlayerLeftEvent e)
        {
            if (ReleaseRemoteInstance(e.PlayerId))
            {
                _logger.Info("Player {PlayerName} ({PlayerId}) removed.", e.PlayerName, e.PlayerId);
            }
        }

        private void OnServerDisconnectedEvent(ServerDisconnectedEvent e)
        {
            ReleaseGamePlayers();
        }

        private void SyncRemotePlayers()
        {
            if (!_gameManager.IsInGame)
            {
                return;
            }

            foreach (var info in _playerService.Players)
            {
                EnsureRemoteInstance(info);
            }
        }

        /// <summary>
        /// 远端玩家出现的唯一入口：名单快照、中途加入、中途进入游戏都走这里，
        /// 避免同一段创建逻辑散在多个事件处理器里。
        /// </summary>
        private void EnsureRemoteInstance(PlayerInfo info)
        {
            if (info == null || info.Id == LocalPlayerId || !info.IsPlaying || !_gameManager.IsInGame)
            {
                return;
            }

            PlayerBase existing;
            if (_players.TryGetValue(info.Id, out existing))
            {
                existing.Name = info.Name;
                return;
            }

            var instance = _instancePool.Rent(info);
            if (IsAlive(instance))
            {
                _players[info.Id] = instance;
                _logger.Info("Instance created for remote player {PlayerName} ({PlayerId}).", info.Name, info.Id);
                // 先入表再发事件：订阅者（比如皮肤）第一件事就是 GetPlayer 拿这个实例。
                _eventBus.Publish(new RemotePlayerInstanceCreatedEvent(info.Id));
            }
        }

        private bool ReleaseRemoteInstance(int playerId)
        {
            PlayerBase player;
            if (!_players.TryGetValue(playerId, out player))
            {
                return false;
            }

            _players.Remove(playerId);
            var remote = player as RemotePlayer;
            if (IsAlive(remote))
            {
                _instancePool.Return(remote);
            }
            return true;
        }

        private void InitializeGamePlayers()
        {
            EnsureLocalPlayer();
            _instancePool.WarmUp(DefaultInstanceWarmUpCount);
            SyncRemotePlayers();
        }

        private void ReleaseGamePlayers()
        {
            RemoveAllRemotePlayers();
            ReleaseLocalPlayer();
            _instancePool.Clear();
        }

        private void EnsureLocalPlayer()
        {
            if (IsAlive(_localPlayer))
            {
                BindLocalPlayer(_localPlayer);
                return;
            }

            var player = _gameManager.Player;
            if (!IsAlive(player))
            {
                _logger.Warn("Local player GameObject not found, cannot attach LocalPlayer.");
                return;
            }

            var localPlayer = player.GetComponent<LocalPlayer>();
            if (!IsAlive(localPlayer))
            {
                localPlayer = player.AddComponent<LocalPlayer>();
            }

            BindLocalPlayer(localPlayer);
        }

        private void BindLocalPlayer(LocalPlayer localPlayer)
        {
            _players.Remove(localPlayer.Id);

            var localId = LocalPlayerId;
            PlayerInfo self;
            var name = _playerService.TryGetPlayer(localId, out self) && self != null
                ? self.Name
                : localPlayer.Name;
            localPlayer.Init(new PlayerInfo(localId, name, Platform.PC, PlayerStatus.Playing));
            _localPlayer = localPlayer;
            _players[localId] = localPlayer;
        }

        private void ReleaseLocalPlayer()
        {
            // 用实例上记录的 Id 而不是当前 LocalPlayerId：断线时 PlayerService 会先把
            // 本地身份重置为 0，那时再去查 Id 就删不掉这条记录了。
            if (IsAlive(_localPlayer))
            {
                _players.Remove(_localPlayer.Id);
            }
            _localPlayer = null;
            // 场景重载后 Unity 对象可能已销毁，但仍需清除托管引用。
        }

        private void RemoveAllRemotePlayers()
        {
            foreach (var pair in _players)
            {
                if (ReferenceEquals(pair.Value, _localPlayer))
                {
                    continue;
                }

                var remote = pair.Value as RemotePlayer;
                if (IsAlive(remote))
                {
                    _instancePool.Return(remote);
                }
            }
            _players.Clear();
            if (IsAlive(_localPlayer)) _players[_localPlayer.Id] = _localPlayer;
        }
    }
}
