using System;
using System.Collections.Generic;
using FluentUGUI;
using FluentUGUI.Core;
using FluentUGUI.Reactive;
using FluentUGUI.Theme;
using GOILauncher.Multiplayer.Core.Data.Models;
using GOILauncher.Multiplayer.Localization;
using GOILauncher.Multiplayer.Unity;
using GOILauncher.Multiplayer.Unity.Player;
using UnityEngine;
using static FluentUGUI.UI;

namespace GOILauncher.Multiplayer.UI;

/// <summary>
/// 桌面端 Tab 玩家列表浮层：按住 Tab 展示当前房间、房主及玩家表；按住 Tab + Space 解锁鼠标点击行内传送按钮。
/// 距离按 10 Hz 原地刷新行信号，不销毁/重建行对象。
/// </summary>
internal sealed class PlayerListOverlay : IDisposable
{
    private const int OverlaySortingOrder = 30200;
    private const float DistanceRefreshInterval = 0.1f;
    private const float DistanceEpsilon = 0.05f;
    private const string NoDistanceText = "-";

    private const float PlatformColumnWidth = 84f;
    private const float StatusColumnWidth = 112f;
    private const float DistanceColumnWidth = 78f;
    private const float ActionColumnWidth = 168f;

    private readonly ISignal<UiTheme> _theme;
    private readonly Signal<string> _currentRoomText = Signal.Of(string.Empty);
    private readonly Signal<string> _roomOwnerText = Signal.Of(string.Empty);
    private readonly ReactiveList<PlayerRowState> _rowList = new();
    private readonly Dictionary<int, PlayerRowState> _rowsById = new();
    private readonly List<PlayerView> _ordered = new();
    private readonly List<int> _staleIds = new();

    private IMultiplayerClient _client;
    private UiRoot _root;
    private float _distanceTimer;
    private bool _disposed;

    public bool IsVisible => _root != null && _root.IsVisible;

    /// <summary>纯视图层向上发出的传送请求，由本类 Bind 接到 <see cref="IMultiplayerClient.TeleportTo"/>。</summary>
    private event Action<int> TeleportRequested;
    private event Action<int> SpectateToggleRequested;

    public PlayerListOverlay(ISignal<UiTheme> theme)
    {
        _theme = theme ?? throw new ArgumentNullException(nameof(theme));
        L10n.LanguageChanged += OnLanguageChanged;
        RefreshRoomInfo();
    }

    public void EnsureCreated()
    {
        if (_root != null || _disposed)
            return;

        _root = UiRoot.Create(
            BuildRoot(),
            new UiRootOptions
            {
                Name = "GOILauncher_PlayerListOverlay",
                SortingOrder = OverlaySortingOrder,
                ReferenceResolution = new Vector2(1920f, 1080f),
                MatchWidthOrHeight = 0.5f,
                Theme = _theme,
                DontDestroyOnLoad = true,
                EnsureEventSystem = false
            });

        _root.SetVisible(false);
    }

    public void Bind(IMultiplayerClient client)
    {
        if (client == null || _client != null)
            throw new InvalidOperationException("PlayerListOverlay: Bind and Unbind must alternate.");

        _client = client;
        _client.PlayerListUpdated += OnPlayerListUpdated;
        _client.CurrentRoomChanged += OnCurrentRoomChanged;
        _client.SpectateStateChanged += OnPlayerListUpdated;
        TeleportRequested += _client.TeleportTo;
        SpectateToggleRequested += OnSpectateToggleRequested;
    }

    public void Unbind()
    {
        if (_client == null)
            return;

        _client.PlayerListUpdated -= OnPlayerListUpdated;
        _client.CurrentRoomChanged -= OnCurrentRoomChanged;
        _client.SpectateStateChanged -= OnPlayerListUpdated;
        TeleportRequested -= _client.TeleportTo;
        SpectateToggleRequested -= OnSpectateToggleRequested;
        _client = null;
        RefreshPlayers();
    }

    public void SetVisible(bool visible)
    {
        if (_disposed)
            return;

        if (visible)
        {
            EnsureCreated();
            _root.SetVisible(true);
            RefreshPlayers();
            RefreshDistances();
            _distanceTimer = 0f;
            return;
        }

        _root?.SetVisible(false);
    }

    public void Tick()
    {
        if (!IsVisible)
            return;

        _distanceTimer += Time.unscaledDeltaTime;
        if (_distanceTimer < DistanceRefreshInterval)
            return;

        _distanceTimer = 0f;
        RefreshDistances();
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        L10n.LanguageChanged -= OnLanguageChanged;
        _root?.Dispose();
        _root = null;
    }

    private UiNode BuildRoot()
    {
        return Stack(children:
        [
            Card(
                padding: Insets.LTRB(18f, 16f, 18f, 14f),
                child: Column(spacing: 10f, children:
                [
                    // 顶部房间 / 房主信息
                    Row(spacing: 12f, crossAlign: CrossAxisAlign.Center, children:
                    [
                        Label(_currentRoomText).Bold().Truncate().Flex(1),
                        Label(_roomOwnerText).Secondary().Align(TextAnchor.MiddleRight).Truncate().Flex(1),
                    ]),

                    Divider(),

                    // 表头
                    Row(spacing: 8f, padding: Insets.H(8f), crossAlign: CrossAxisAlign.Center, children:
                    [
                        Label(L10n.Text("player.col.player")).Small().Secondary().Flex(1),
                        Label(L10n.Text("player.col.platform")).Small().Secondary().Align(TextAnchor.MiddleCenter).Width(PlatformColumnWidth),
                        Label(L10n.Text("player.col.status")).Small().Secondary().Align(TextAnchor.MiddleCenter).Width(StatusColumnWidth),
                        Label(L10n.Text("player.col.distance")).Small().Secondary().Align(TextAnchor.MiddleCenter).Width(DistanceColumnWidth),
                        Label(string.Empty).Width(ActionColumnWidth),
                    ]),

                    Divider(),

                    FluentUGUI.UI.ScrollView(spacing: 4f, children:
                    [
                        ForEach(_rowList, BuildPlayerRow, spacing: 4f),
                    ]).Flex(1),

                    Label(L10n.Text("player.hint.unlock_mouse"))
                        .Small()
                        .Muted()
                        .Align(TextAnchor.MiddleRight),
                ]))
                .Name("PlayerListWindow")
                .Bg(t => t.WindowBg)
                .Radius(t => CornerRadius.All(t.RadiusCard))
                .Border(1f)
                .RaycastTarget(true)
                .AnchorAlign(TextAnchor.MiddleCenter, size: new Vector2(740f, 400f)),
        ]).Fill();
    }

    private UiNode BuildPlayerRow(PlayerRowState row)
    {
        Computed<Color> nameColor = Signal.Combine(row.IsLocal, _theme, (local, t) =>
            local ? t.Primary : t.TextPrimary);
        Computed<string> spectateLabel = Signal.Combine(row.IsSpectatingTarget, L10n.Language, (isTarget, _) =>
            L10n.Get(isTarget ? "player.action.exit_spectate" : "player.action.spectate"));

        return Row(spacing: 8f, padding: Insets.Symmetric(8f, 4f), crossAlign: CrossAxisAlign.Center, children:
        [
            Label(row.Name).Color(nameColor).Truncate().Flex(1),
            Label(row.Platform).Small().Secondary().Align(TextAnchor.MiddleCenter).Width(PlatformColumnWidth),
            Label(row.Status).Small().Secondary().Align(TextAnchor.MiddleCenter).Width(StatusColumnWidth),
            Label(row.Distance).Small().Secondary().Align(TextAnchor.MiddleCenter).Width(DistanceColumnWidth),
            Row(spacing: 6f, crossAlign: CrossAxisAlign.Center, children:
            [
                Stack(children:
                [
                    Button(L10n.Text("player.action.teleport"), () => TeleportRequested?.Invoke(row.PlayerId))
                        .Primary()
                        .FontSize(t => t.FontSmall)
                        .Visible(row.CanTeleport)
                        .Height(28f)
                        .Fill(),
                ]).Size(80f, 28f),
                Stack(children:
                [
                    Button(spectateLabel, () => SpectateToggleRequested?.Invoke(row.PlayerId))
                        .FontSize(t => t.FontSmall)
                        .Visible(row.ShowSpectateAction)
                        .Height(28f)
                        .Fill(),
                ]).Size(80f, 28f),
            ]).Size(ActionColumnWidth, 28f),
        ]).Height(34f);
    }

    private void RefreshPlayers()
    {
        RefreshRoomInfo();

        _ordered.Clear();
        if (_client != null)
        {
            foreach (PlayerView player in _client.Players)
                _ordered.Add(player);
        }

        _ordered.Sort((left, right) =>
        {
            if (left.IsLocal != right.IsLocal)
                return left.IsLocal ? -1 : 1;
            return left.Id.CompareTo(right.Id);
        });

        _staleIds.Clear();
        foreach (int id in _rowsById.Keys)
            _staleIds.Add(id);

        bool structureChanged = _ordered.Count != _rowList.Count;

        for (int i = 0; i < _ordered.Count; i++)
        {
            PlayerView view = _ordered[i];
            _staleIds.Remove(view.Id);

            if (!_rowsById.TryGetValue(view.Id, out PlayerRowState row))
            {
                row = new PlayerRowState(view.Id);
                _rowsById[view.Id] = row;
                structureChanged = true;
            }

            row.View = view;
            row.IsLocal.Value = view.IsLocal;
            row.Name.Value = FormatPlayerName(view);
            row.Platform.Value = view.Platform.ToString();
            row.Status.Value = FormatPlayerStatus(view.Status);
            UpdateActionSignals(row, view);

            if (!structureChanged && (i >= _rowList.Count || _rowList[i].PlayerId != view.Id))
                structureChanged = true;
        }

        for (int i = 0; i < _staleIds.Count; i++)
        {
            _rowsById.Remove(_staleIds[i]);
            structureChanged = true;
        }

        if (structureChanged)
        {
            var nextOrder = new List<PlayerRowState>(_ordered.Count);
            for (int i = 0; i < _ordered.Count; i++)
                nextOrder.Add(_rowsById[_ordered[i].Id]);
            _rowList.ReplaceAll(nextOrder);
        }
    }

    private void RefreshRoomInfo()
    {
        RoomInfo room = _client?.CurrentRoom;
        string roomDisplay = room == null ? L10n.Get("player.not_in_room") : RoomUiText.RoomName(room);
        _currentRoomText.Value = L10n.Format("player.current_room", roomDisplay);

        string ownerName = room == null ? "-" : L10n.Get("common.none");
        if (room != null && room.OwnerPlayerId.HasValue)
        {
            ownerName = _client.TryGetPlayer(room.OwnerPlayerId.Value, out PlayerView owner) && !string.IsNullOrEmpty(owner.Name)
                ? owner.Name
                : L10n.Get("common.unknown");
        }
        _roomOwnerText.Value = L10n.Format("player.room_owner", ownerName);
    }

    private void RefreshDistances()
    {
        foreach (PlayerRowState row in _rowsById.Values)
        {
            PlayerView view = row.View;
            float? distance = view.Distance;
            UpdateActionSignals(row, view);

            if (!distance.HasValue)
            {
                if (row.HasDistance)
                {
                    row.Distance.Value = NoDistanceText;
                    row.HasDistance = false;
                }
                continue;
            }

            float meters = distance.Value;
            if (row.HasDistance && Mathf.Abs(meters - row.LastDistance) < DistanceEpsilon)
                continue;

            row.Distance.Value = meters.ToString("0.0") + "m";
            row.LastDistance = meters;
            row.HasDistance = true;
        }
    }

    private void OnSpectateToggleRequested(int playerId)
    {
        if (_client == null)
            return;

        if (_client.IsSpectating && _client.SpectatingPlayerId == playerId)
        {
            _client.StopSpectating();
            return;
        }

        _client.StartSpectating(playerId);
    }

    private static void UpdateActionSignals(PlayerRowState row, PlayerView view)
    {
        row.CanTeleport.Value = view.CanTeleport;
        bool isTarget = view.IsSpectatingTarget;
        row.IsSpectatingTarget.Value = isTarget;
        row.ShowSpectateAction.Value = isTarget || view.CanSpectate;
    }

    private static string FormatPlayerStatus(PlayerStatus status)
    {
        switch (status)
        {
            case PlayerStatus.Playing:
                return L10n.Get("player.status.playing");
            case PlayerStatus.Spectating:
                return L10n.Get("player.status.spectating");
            default:
                return L10n.Get("player.status.not_in_game");
        }
    }

    private void OnPlayerListUpdated()
    {
        if (IsVisible)
            RefreshPlayers();
    }

    private void OnCurrentRoomChanged()
    {
        if (IsVisible)
            RefreshRoomInfo();
    }

    private void OnLanguageChanged(string _)
    {
        if (IsVisible)
            RefreshPlayers();
        else
            RefreshRoomInfo();
    }

    private static string FormatPlayerName(PlayerView player)
    {
        string baseName = string.IsNullOrWhiteSpace(player.Name)
            ? L10n.Format("player.fallback_name", player.Id)
            : player.Name;
        return player.IsLocal ? L10n.Format("player.local_suffix", baseName) : baseName;
    }

    private sealed class PlayerRowState
    {
        public int PlayerId { get; }
        public PlayerView View { get; set; }
        public Signal<bool> IsLocal { get; } = Signal.Of(false);
        public Signal<string> Name { get; } = Signal.Of(string.Empty);
        public Signal<string> Platform { get; } = Signal.Of(string.Empty);
        public Signal<string> Status { get; } = Signal.Of(string.Empty);
        public Signal<string> Distance { get; } = Signal.Of(NoDistanceText);
        public Signal<bool> CanTeleport { get; } = Signal.Of(false);
        public Signal<bool> ShowSpectateAction { get; } = Signal.Of(false);
        public Signal<bool> IsSpectatingTarget { get; } = Signal.Of(false);
        public bool HasDistance { get; set; }
        public float LastDistance { get; set; }

        public PlayerRowState(int playerId)
        {
            PlayerId = playerId;
        }
    }
}
