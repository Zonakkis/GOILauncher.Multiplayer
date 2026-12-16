using System;
using System.Collections.Generic;
using FluentUGUI;
using FluentUGUI.Core;
using FluentUGUI.Reactive;
using FluentUGUI.Theme;
using GOILauncher.Multiplayer.Core.Data.Models;
using GOILauncher.Multiplayer.Localization;
using GOILauncher.Multiplayer.Unity;
using GOILauncher.Multiplayer.Unity.Extensions;
using GOILauncher.Multiplayer.Unity.Player;
using UnityEngine;
using static FluentUGUI.UI;

namespace GOILauncher.Multiplayer.Android.UI.Pages;

/// <summary>
/// MGC 风格玩家列表页：展示当前房间与房主、在线玩家卡片、实时距离（0.15s 原地节流更新）与一键传送。
/// </summary>
internal sealed class PlayerListPage
{
    private const float DistanceRefreshInterval = 0.15f;

    private readonly Action<string> _showToast;
    private readonly Action _closePanel;
    private readonly ISignal<UiTheme> _theme;

    private IMultiplayerClient _client;
    private float _distanceTimer;

    private readonly Signal<string> _roomSummary = Signal.Of(string.Empty);
    private readonly Signal<string> _emptyMessage = Signal.Of(string.Empty);
    private readonly ReactiveList<PlayerRowState> _rowList = new();
    private readonly Dictionary<int, PlayerRowState> _rowsById = new();
    private readonly List<PlayerView> _ordered = new();
    private readonly List<int> _staleIds = new();

    public PlayerListPage(Action<string> showToast, Action closePanel, ISignal<UiTheme> theme)
    {
        _showToast = showToast;
        _closePanel = closePanel;
        _theme = theme ?? throw new ArgumentNullException(nameof(theme));

        Refresh();
    }

    public UiNode Build()
    {
        Computed<bool> hasEmpty = _emptyMessage.Select(m => !string.IsNullOrEmpty(m));

        return Column(spacing: 14f, padding: Insets.V(6f), children:
        [
            Row(spacing: 16f, crossAlign: CrossAxisAlign.Center, children:
            [
                Label(L10n.Text("android.nav.players")).Heading().Width(180f),
                Label(_roomSummary).Size(23).Secondary().Align(TextAnchor.MiddleRight).Truncate().Flex(1),
            ]).Height(52f),

            FluentUGUI.UI.ScrollView(spacing: 12f, padding: Insets.All(2f), children:
            [
                Label(_emptyMessage)
                    .Secondary()
                    .Align(TextAnchor.MiddleCenter)
                    .Height(160f)
                    .Visible(hasEmpty),
                ForEach(_rowList, BuildPlayerCard, spacing: 12f),
            ]).Flex(1),
        ]).Name("PlayerListPage").Fill();
    }

    public void Bind(IMultiplayerClient client)
    {
        if (client == null || _client != null)
            throw new InvalidOperationException("PlayerListPage: Bind and Unbind must alternate.");

        _client = client;
        _client.Connected += OnRosterChanged;
        _client.Disconnected += OnDisconnected;
        _client.PlayerListUpdated += OnRosterChanged;
        _client.CurrentRoomChanged += OnRosterChanged;
        _client.SpectateStateChanged += OnRosterChanged;

        SyncRoster();
        Refresh();
    }

    public void Unbind()
    {
        if (_client == null)
            return;

        _client.Connected -= OnRosterChanged;
        _client.Disconnected -= OnDisconnected;
        _client.PlayerListUpdated -= OnRosterChanged;
        _client.CurrentRoomChanged -= OnRosterChanged;
        _client.SpectateStateChanged -= OnRosterChanged;
        _client = null;

        // 必须清掉上一轮的 PlayerView（它引用了上一轮容器的服务）。
        SyncRoster();
        Refresh();
    }

    public void OnActivated()
    {
        _distanceTimer = 0f;
        SyncRoster();
        Refresh();
    }

    public void Tick(float unscaledDeltaTime, bool isActivePage)
    {
        if (!isActivePage || _client == null || !_client.IsConnected || _rowList.Count == 0)
            return;

        _distanceTimer += unscaledDeltaTime;
        if (_distanceTimer < DistanceRefreshInterval)
            return;

        _distanceTimer = 0f;
        RefreshDynamicFields();
    }

    public void Refresh()
    {
        RefreshRoomSummary();
        RefreshDynamicFields();
        RefreshEmptyState();
    }

    private UiNode BuildPlayerCard(PlayerRowState row)
    {
        Computed<Color> nameColor = Signal.Combine(row.IsLocal, _theme, (local, t) =>
            local ? t.StatusSuccess : t.TextPrimary);

        Computed<bool> showActions = row.IsLocal.Select(local => !local);
        Computed<Color> tpBg = Signal.Combine(row.CanTeleport, _theme, (canTp, t) =>
            canTp ? t.Primary : t.ButtonBg);
        Computed<Color> tpFg = Signal.Combine(row.CanTeleport, _theme, (canTp, t) =>
            canTp ? t.TextOnPrimary : t.TextSecondary);
        Computed<Color> specBg = Signal.Combine(row.IsSpectatingTarget, row.CanSpectateAction, _theme,
            (isTarget, canSpec, t) => isTarget ? t.Danger : (canSpec ? t.Confirm : t.ButtonBg));
        Computed<Color> specFg = Signal.Combine(row.IsSpectatingTarget, row.CanSpectateAction, _theme,
            (isTarget, canSpec, t) => (isTarget || canSpec) ? t.TextOnAction : t.TextSecondary);

        return Card(
            padding: Insets.LTRB(24f, 14f, 20f, 14f),
            child: Row(spacing: 18f, crossAlign: CrossAxisAlign.Center, children:
            [
                Column(spacing: 4f, children:
                [
                    Label(row.Name).Size(27).Bold().Color(nameColor).Truncate().Height(34f),
                    Label(row.Meta).Size(22).Secondary().Truncate().Height(28f),
                ]).Flex(1),

                Stack(children:
                [
                    Row(spacing: 10f, crossAlign: CrossAxisAlign.Center, children:
                    [
                        Button(L10n.Text("player.action.teleport"), () => OnTeleportClicked(row.PlayerId))
                            .Bg(tpBg)
                            .TextColor(tpFg)
                            .FontSize(23)
                            .Radius(22f)
                            .Enabled(row.CanTeleport)
                            .Size(128f, 52f),

                        Button(row.SpectateLabel, () => OnSpectateClicked(row.PlayerId))
                            .Bg(specBg)
                            .TextColor(specFg)
                            .FontSize(23)
                            .Radius(22f)
                            .Enabled(row.CanSpectateAction)
                            .Size(128f, 52f),
                    ])
                        .Visible(showActions)
                        .Fill(),

                    Card(
                        padding: Insets.Symmetric(10f, 4f),
                        child: Label(L10n.Text("android.players.self_badge"))
                            .Size(22)
                            .Bold()
                            .Secondary()
                            .Align(TextAnchor.MiddleCenter))
                        .Bg(t => t.ButtonBg)
                        .Radius(22f)
                        .Visible(row.IsLocal)
                        .Size(128f, 52f)
                        .AnchorAlign(TextAnchor.MiddleRight),
                ]).Size(266f, 52f),
            ]))
            .Name("Player_" + row.PlayerId)
            .Height(90f);
    }

    private void SyncRoster()
    {
        _ordered.Clear();
        if (_client != null && _client.IsConnected)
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

    private void RefreshRoomSummary()
    {
        if (_client == null || !_client.IsConnected)
        {
            _roomSummary.Value = string.Empty;
            return;
        }

        RoomInfo room = _client.CurrentRoom;
        if (room == null)
        {
            _roomSummary.Value = L10n.Get("android.players.summary_syncing");
            return;
        }

        string roomName = RoomUiText.RoomName(room);
        if (!room.IsLobby && room.OwnerPlayerId.HasValue
            && _client.TryGetPlayer(room.OwnerPlayerId.Value, out PlayerView owner)
            && !string.IsNullOrEmpty(owner.Name))
        {
            _roomSummary.Value = L10n.Format("android.players.summary_room_owner", roomName, owner.Name, _rowList.Count);
            return;
        }

        _roomSummary.Value = L10n.Format("android.players.summary_room", roomName, _rowList.Count);
    }

    private void RefreshDynamicFields()
    {
        RoomInfo room = _client?.CurrentRoom;

        foreach (PlayerRowState row in _rowsById.Values)
        {
            PlayerView p = row.View;
            bool isOwner = room != null && !room.IsLobby && room.OwnerPlayerId == p.Id;
            row.Name.Value = isOwner ? L10n.Format("android.players.owner_tag", p.Name) : p.Name;
            row.IsLocal.Value = p.IsLocal;

            string platform = p.Platform.ToReadableString();
            string state = FormatPlayerStatus(p.Status);
            float? distance = p.Distance;
            string distText = distance.HasValue
                ? "  ·  " + L10n.Format("android.players.distance", distance.Value.ToString("F1"))
                : string.Empty;

            row.Meta.Value = $"{platform}  ·  {state}{distText}";
            row.CanTeleport.Value = p.CanTeleport;

            bool isTarget = p.IsSpectatingTarget;
            row.IsSpectatingTarget.Value = isTarget;
            row.CanSpectateAction.Value = isTarget || p.CanSpectate;
            row.SpectateLabel.Value = L10n.Get(isTarget ? "player.action.exit_spectate" : "player.action.spectate");
        }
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
                return L10n.Get("android.players.status.main_menu");
        }
    }

    private void RefreshEmptyState()
    {
        if (_client == null)
            _emptyMessage.Value = L10n.Get("common.module_not_enabled");
        else if (!_client.IsConnected)
            _emptyMessage.Value = L10n.Get("android.rooms.empty.not_connected");
        else if (_client.CurrentRoom == null)
            _emptyMessage.Value = L10n.Get("android.players.empty.syncing");
        else if (_rowList.Count == 0)
            _emptyMessage.Value = L10n.Get("android.players.empty.none");
        else
            _emptyMessage.Value = string.Empty;
    }

    private void OnTeleportClicked(int playerId)
    {
        if (_client == null || !_client.IsConnected)
            return;

        if (!_client.TryGetPlayer(playerId, out PlayerView target) || !target.CanTeleport)
        {
            _showToast?.Invoke(L10n.Get(_client.IsSpectating
                ? "android.players.toast.teleport_while_spectating"
                : "android.players.toast.cannot_teleport"));
            RefreshDynamicFields();
            return;
        }

        _client.TeleportTo(playerId);
        _closePanel?.Invoke();
        _showToast?.Invoke(L10n.Format("android.players.toast.teleported", target.Name));
    }

    private void OnSpectateClicked(int playerId)
    {
        if (_client == null || !_client.IsConnected)
            return;

        if (_client.IsSpectating && _client.SpectatingPlayerId == playerId)
        {
            _client.StopSpectating();
            _showToast?.Invoke(L10n.Get("android.players.toast.stopped_spectating"));
            RefreshDynamicFields();
            return;
        }

        if (!_client.TryGetPlayer(playerId, out PlayerView target) || !target.CanSpectate)
        {
            _showToast?.Invoke(L10n.Get("android.players.toast.cannot_spectate"));
            RefreshDynamicFields();
            return;
        }

        if (_client.StartSpectating(playerId))
        {
            _closePanel?.Invoke();
            _showToast?.Invoke(L10n.Format("android.players.toast.started_spectating", target.Name));
        }
    }

    private void OnRosterChanged()
    {
        SyncRoster();
        Refresh();
    }

    private void OnDisconnected(string reason)
    {
        SyncRoster();
        Refresh();
    }

    private sealed class PlayerRowState
    {
        public int PlayerId { get; }
        public PlayerView View { get; set; }
        public Signal<bool> IsLocal { get; } = Signal.Of(false);
        public Signal<string> Name { get; } = Signal.Of(string.Empty);
        public Signal<string> Meta { get; } = Signal.Of(string.Empty);
        public Signal<bool> CanTeleport { get; } = Signal.Of(false);
        public Signal<bool> IsSpectatingTarget { get; } = Signal.Of(false);
        public Signal<bool> CanSpectateAction { get; } = Signal.Of(false);
        public Signal<string> SpectateLabel { get; } = Signal.Of(string.Empty);

        public PlayerRowState(int playerId)
        {
            PlayerId = playerId;
        }
    }
}
