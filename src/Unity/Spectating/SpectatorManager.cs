using System;
using System.Collections.Generic;
using Autofac;
using GOILauncher.Multiplayer.Client.Events;
using GOILauncher.Multiplayer.Client.Services;
using GOILauncher.Multiplayer.Core.Data.Models;
using GOILauncher.Multiplayer.Core.Event;
using GOILauncher.Multiplayer.Core.Log;
using GOILauncher.Multiplayer.Unity.Events;
using GOILauncher.Multiplayer.Unity.Player;

namespace GOILauncher.Multiplayer.Unity.Spectating
{
    /// <summary>
    /// 管理本地玩家的旁观状态机（纯 C#，不直接触碰 Unity ECall，便于单测）：
    /// 负责旁观目标合法性校验、状态上报、切换目标，以及在目标失效、换房、断线、
    /// 退出/重开关卡或卸载联机时自动退出旁观。
    /// </summary>
    public sealed class SpectatorManager : ISpectatorService, IStartable, IDisposable
    {
        private readonly IClientEventBus _eventBus;
        private readonly IGameManager _gameManager;
        private readonly IPlayerService _playerService;
        private readonly IPlayerManager _playerManager;
        private readonly ILogger<SpectatorManager> _logger;
        private readonly List<IDisposable> _subscriptions = new List<IDisposable>();

        private int? _targetPlayerId;
        private bool _disposed;

        public bool IsSpectating => _targetPlayerId.HasValue;

        public int? TargetPlayerId => _targetPlayerId;

        public SpectatorManager(
            IClientEventBus eventBus,
            IGameManager gameManager,
            IPlayerService playerService,
            IPlayerManager playerManager,
            ILogger<SpectatorManager> logger)
        {
            _eventBus = eventBus;
            _gameManager = gameManager;
            _playerService = playerService;
            _playerManager = playerManager;
            _logger = logger;
        }

        void IStartable.Start()
        {
            _subscriptions.Add(_eventBus.Subscribe<PlayerLeftEvent>(OnPlayerLeft));
            _subscriptions.Add(_eventBus.Subscribe<PlayerStatusChangedEvent>(OnPlayerStatusChanged));
            _subscriptions.Add(_eventBus.Subscribe<RoomMembershipChangedEvent>(OnRoomMembershipChanged));
            _subscriptions.Add(_eventBus.Subscribe<ServerDisconnectedEvent>(OnServerDisconnected));
            _subscriptions.Add(_eventBus.Subscribe<GameQuitEvent>(OnGameQuit));
            _subscriptions.Add(_eventBus.Subscribe<GameRestartedEvent>(OnGameRestarted));
        }

        public bool CanSpectate(int playerId)
        {
            if (_disposed || !_gameManager.IsInGame || _playerService.LocalMembershipId == 0)
            {
                return false;
            }

            var local = _playerService.LocalPlayer;
            if (local == null || playerId == local.Id)
            {
                return false;
            }

            PlayerInfo target;
            if (!_playerService.TryGetPlayer(playerId, out target) || target == null || !target.IsPlaying)
            {
                return false;
            }

            return _playerManager.HasRemotePlayer(playerId);
        }

        public bool StartSpectating(int playerId)
        {
            if (!CanSpectate(playerId))
            {
                return false;
            }

            if (_targetPlayerId.HasValue && _targetPlayerId.Value == playerId)
            {
                return true;
            }

            var wasSpectating = _targetPlayerId.HasValue;
            _targetPlayerId = playerId;

            if (!wasSpectating)
            {
                _playerService.SetStatus(PlayerStatus.Spectating);
                _logger.Info("Entered spectator mode, following player {PlayerId}.", playerId);
            }
            else
            {
                _logger.Info("Switched spectator target to player {PlayerId}.", playerId);
            }

            _eventBus.Publish(new SpectateStateChangedEvent(true, playerId, wasSpectating));
            return true;
        }

        public void StopSpectating()
        {
            ExitSpectating(true);
        }

        public bool SwitchTarget(int direction)
        {
            if (!_targetPlayerId.HasValue || direction == 0)
            {
                return false;
            }

            var candidates = new List<int>();
            foreach (var player in _playerService.Players)
            {
                if (player != null && CanSpectate(player.Id))
                {
                    candidates.Add(player.Id);
                }
            }

            if (candidates.Count <= 1)
            {
                return false;
            }

            candidates.Sort();
            var currentIndex = candidates.IndexOf(_targetPlayerId.Value);
            var step = direction > 0 ? 1 : -1;
            var nextIndex = currentIndex < 0
                ? 0
                : (currentIndex + step + candidates.Count) % candidates.Count;

            return StartSpectating(candidates[nextIndex]);
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            // 先退出旁观并触发事件，让 Unity 适配层在销毁前把本地玩家和相机恢复原状。
            ExitSpectating(false);
            _disposed = true;

            foreach (var subscription in _subscriptions)
            {
                subscription.Dispose();
            }
            _subscriptions.Clear();
        }

        private void OnPlayerLeft(PlayerLeftEvent e)
        {
            if (_targetPlayerId.HasValue && _targetPlayerId.Value == e.PlayerId)
            {
                ExitSpectating(true);
            }
        }

        private void OnPlayerStatusChanged(PlayerStatusChangedEvent e)
        {
            if (_targetPlayerId.HasValue && e.Player != null
                && _targetPlayerId.Value == e.Player.Id && !e.Player.IsPlaying)
            {
                ExitSpectating(true);
            }
        }

        private void OnRoomMembershipChanged(RoomMembershipChangedEvent e)
        {
            ExitSpectating(true);
        }

        private void OnServerDisconnected(ServerDisconnectedEvent e)
        {
            ExitSpectating(false);
        }

        private void OnGameQuit(GameQuitEvent e)
        {
            ExitSpectating(false);
        }

        private void OnGameRestarted(GameRestartedEvent e)
        {
            ExitSpectating(true);
        }

        private void ExitSpectating(bool restorePlayingStatus)
        {
            if (!_targetPlayerId.HasValue)
            {
                return;
            }

            var previousTarget = _targetPlayerId.Value;
            _targetPlayerId = null;

            if (restorePlayingStatus && _gameManager.IsInGame
                && _playerService.LocalPlayer != null && _playerService.LocalPlayer.IsSpectating)
            {
                _playerService.SetStatus(PlayerStatus.Playing);
            }

            _logger.Info("Exited spectator mode (previous target: {PlayerId}).", previousTarget);
            _eventBus.Publish(new SpectateStateChangedEvent(false, null, true));
        }
    }
}
