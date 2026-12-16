using System;
using System.Linq;
using FluentUGUI;
using FluentUGUI.Core;
using FluentUGUI.Reactive;
using FluentUGUI.Theme;
using GOILauncher.Multiplayer.Core.Data.Models;
using GOILauncher.Multiplayer.Localization;
using GOILauncher.Multiplayer.UI.Config;
using GOILauncher.Multiplayer.Unity;
using UnityEngine;
using static FluentUGUI.UI;

namespace GOILauncher.Multiplayer.UI.Pages;

/// <summary>
/// 客户端页（无外层卡片，直接铺在内容区平面上）：上方为房间目录表，下方为服务器连接区。
/// </summary>
internal sealed class ClientPage
{
    private const float StatusColumnWidth = 96f;
    private const float CountColumnWidth = 88f;
    private const float ActionColumnWidth = 88f;

    private readonly MultiplayerSettings _settings;
    private readonly Action<string> _showToast;
    private readonly RoomDialogOverlay _roomDialog;
    private readonly ISignal<UiTheme> _theme;

    private IMultiplayerClient _client;
    private bool _suppressAutoSave;
    private bool _isConnecting;
    private bool _disconnectRequested;
    private int _joiningRoomId;
    private string _lastServerHost;
    private int _lastServerPort;

    private readonly ReactiveList<RoomInfo> _rooms = new();
    private readonly Signal<int?> _currentRoomId = Signal.Of<int?>(null);
    private readonly Signal<string> _emptyMessageKey = Signal.Of("common.module_not_enabled");
    private readonly Signal<bool> _canOperateRooms = Signal.Of(false);
    private readonly Signal<bool> _showEditRoom = Signal.Of(false);

    private readonly Signal<string> _playerName = Signal.Of(string.Empty);
    private readonly Signal<string> _serverHost = Signal.Of(MultiplayerSettings.DefaultClientHost);
    private readonly Signal<string> _serverPort = Signal.Of(PortInputHelper.FormatPort(MultiplayerSettings.DefaultClientPort));
    private readonly Signal<bool> _connectionReadOnly = Signal.Of(true);
    private readonly Signal<bool> _canConnect = Signal.Of(false);
    private readonly Signal<bool> _canDisconnect = Signal.Of(false);

    public ClientPage(
        MultiplayerSettings settings,
        Action<string> showToast,
        RoomDialogOverlay roomDialog,
        ISignal<UiTheme> theme)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _showToast = showToast ?? throw new ArgumentNullException(nameof(showToast));
        _roomDialog = roomDialog ?? throw new ArgumentNullException(nameof(roomDialog));
        _theme = theme ?? throw new ArgumentNullException(nameof(theme));

        _lastServerHost = _settings.ClientHost;
        _lastServerPort = _settings.ClientPort;

        SyncInputsFromSettings();

        _roomDialog.ActiveChanged += _ => RefreshState();
        _playerName.Subscribe(OnPlayerNameChanged, emitImmediately: false);
        _serverHost.Subscribe(OnServerHostChanged, emitImmediately: false);
        _serverPort.Subscribe(OnServerPortChanged, emitImmediately: false);

        RefreshState();
    }

    public void Bind(IMultiplayerClient client)
    {
        if (client == null || _client != null)
            throw new InvalidOperationException("ClientPage: Bind and Unbind must alternate.");

        _client = client;
        _client.RoomListUpdated += OnRoomsUpdated;
        _client.CurrentRoomChanged += OnCurrentRoomChanged;
        _client.RoomOperationCompleted += OnRoomOperationCompleted;
        _client.Connected += OnServerConnected;
        _client.Disconnected += OnServerDisconnected;

        PopulateRoomList();
        RefreshState();
    }

    public void Unbind()
    {
        if (_client == null)
            return;

        _client.RoomListUpdated -= OnRoomsUpdated;
        _client.CurrentRoomChanged -= OnCurrentRoomChanged;
        _client.RoomOperationCompleted -= OnRoomOperationCompleted;
        _client.Connected -= OnServerConnected;
        _client.Disconnected -= OnServerDisconnected;
        _client = null;

        _isConnecting = false;
        _disconnectRequested = false;
        _joiningRoomId = 0;

        PopulateRoomList();
        RefreshState();
    }

    public void OnVisibilityChanged(bool visible)
    {
        if (!visible)
            _roomDialog.Close();
        else
            RefreshState();
    }

    public UiNode Build()
    {
        Computed<bool> hasEmptyMessage = _emptyMessageKey.Select(k => !string.IsNullOrEmpty(k));
        Computed<string> emptyMessage = Signal.Combine(_emptyMessageKey, L10n.Language, (key, _) =>
            string.IsNullOrEmpty(key) ? string.Empty : L10n.Get(key));

        return Column(spacing: 14f, children:
        [
            // 上段：房间列表（平铺，不套卡片）
            Column(spacing: 8f, children:
            [
                Row(spacing: 8f, crossAlign: CrossAxisAlign.Center, children:
                [
                    Label(L10n.Text("room.list")).Heading().Flex(1),
                    Button(L10n.Text("room.create"), () => _roomDialog.ShowCreate())
                        .Confirm()
                        .Enabled(_canOperateRooms)
                        .Size(116f, 34f),
                    Button(L10n.Text("room.settings"), () => _roomDialog.ShowEdit())
                        .Enabled(_canOperateRooms)
                        .Visible(_showEditRoom)
                        .Size(124f, 34f),
                    Button(L10n.Text("common.refresh"), OnRefreshClicked)
                        .Enabled(_canOperateRooms)
                        .Size(84f, 34f),
                ]),

                // 表头行
                Row(
                    spacing: 10f,
                    padding: Insets.Symmetric(12f, 6f),
                    crossAlign: CrossAxisAlign.Center,
                    children:
                    [
                        Label(L10n.Text("room.col.name")).Small().Secondary().Flex(1),
                        Label(L10n.Text("room.col.status")).Small().Secondary().Align(TextAnchor.MiddleCenter).Width(StatusColumnWidth),
                        Label(L10n.Text("room.col.players")).Small().Secondary().Align(TextAnchor.MiddleCenter).Width(CountColumnWidth),
                        Label(string.Empty).Width(ActionColumnWidth),
                    ]),

                Divider(),

                FluentUGUI.UI.ScrollView(spacing: 4f, padding: Insets.V(2f), children:
                [
                    Label(emptyMessage)
                        .Secondary()
                        .Align(TextAnchor.MiddleCenter)
                        .Height(80f)
                        .Visible(hasEmptyMessage),
                    ForEach(_rooms, BuildRoomRow, spacing: 4f),
                ]).Flex(1),
            ]).Flex(1),

            Divider(),

            // 下段：连接配置（平铺固定在底部）
            Column(spacing: 10f, children:
            [
                Label(L10n.Text("client.connection")).Heading(),
                Row(spacing: 12f, crossAlign: CrossAxisAlign.Center, children:
                [
                    Label(L10n.Text("client.player_name")).Secondary().Width(116f),
                    TextInput(_playerName)
                        .ReadOnly(_connectionReadOnly)
                        .Flex(1),
                ]),
                Row(spacing: 12f, crossAlign: CrossAxisAlign.Center, children:
                [
                    Label(L10n.Text("client.server_address")).Secondary().Width(116f),
                    TextInput(_serverHost, placeholder: MultiplayerSettings.DefaultClientHost)
                        .ReadOnly(_connectionReadOnly)
                        .Flex(1),
                    Gap(4f),
                    Label(L10n.Text("client.port")).Secondary().Align(TextAnchor.MiddleRight).Width(52f),
                    TextInput(_serverPort, placeholder: PortInputHelper.FormatPort(MultiplayerSettings.DefaultClientPort))
                        .IntegerOnly()
                        .MaxLength(5)
                        .ReadOnly(_connectionReadOnly)
                        .Width(104f),
                ]),
                Gap(2f),
                Row(spacing: 12f, children:
                [
                    Button(L10n.Text("client.connect"), OnConnectClicked).Confirm().Enabled(_canConnect).Flex(1),
                    Button(L10n.Text("client.disconnect"), OnDisconnectClicked).Danger().Enabled(_canDisconnect).Flex(1),
                ]),
            ]),
        ]).Fill();
    }

    private UiNode BuildRoomRow(RoomInfo room)
    {
        Computed<bool> isCurrent = _currentRoomId.Select(id => id.HasValue && id.Value == room.Id);

        Computed<Color> rowBg = Signal.Combine(isCurrent, _theme, (curr, t) =>
            curr ? t.CardBg : Color.clear);

        Computed<Color> nameColor = Signal.Combine(isCurrent, _theme, (curr, t) =>
            curr ? t.Primary : t.TextPrimary);

        Val<string> roomName = room.IsLobby
            ? L10n.Text("room.lobby_name")
            : new Val<string>(room.Name);

        Computed<string> statusText = Signal.Combine(isCurrent, L10n.Language, (curr, _) =>
            curr ? L10n.Get("room.status.current")
            : room.IsFull ? L10n.Get("room.status.full")
            : room.HasPassword ? L10n.Get("room.status.password")
            : string.Empty);

        Computed<Color> statusColor = Signal.Combine(isCurrent, _theme, (curr, t) =>
            curr ? t.Primary
            : room.IsFull ? t.TextMuted
            : room.HasPassword ? t.StatusWarning
            : t.TextSecondary);

        Computed<bool> showJoin = isCurrent.Select(curr => !curr && !room.IsFull);

        return Card(
            padding: Insets.Symmetric(12f, 6f),
            child: Row(spacing: 10f, crossAlign: CrossAxisAlign.Center, children:
            [
                Label(roomName)
                    .Color(nameColor)
                    .Truncate()
                    .Flex(1),
                Label(statusText)
                    .Small()
                    .Color(statusColor)
                    .Align(TextAnchor.MiddleCenter)
                    .Width(StatusColumnWidth),
                Label(FormatCount(room))
                    .Secondary()
                    .Align(TextAnchor.MiddleCenter)
                    .Width(CountColumnWidth),
                // 固定宽度操作槽：隐藏按钮时仍占位，确保与表头对齐。
                Stack(children:
                [
                    Button(L10n.Text("room.join"), () => OnJoinClicked(room))
                        .Confirm()
                        .Enabled(_canOperateRooms)
                        .Visible(showJoin)
                        .Height(30f)
                        .Fill(),
                ]).Size(ActionColumnWidth, 30f),
            ]))
            .Bg(rowBg)
            .Radius(8f)
            .Height(42f);
    }

    private static string FormatCount(RoomInfo room) =>
        $"{room.PlayerCount} / {(room.MaxPlayers == 0 ? "∞" : room.MaxPlayers.ToString())}";

    private bool IsLoaded => _client != null;

    private bool CanOperateRooms =>
        IsLoaded &&
        _client.IsConnected &&
        _client.CurrentRoom != null &&
        !_client.IsRoomOperationPending &&
        !_roomDialog.IsOpen;

    private void PopulateRoomList()
    {
        if (_client == null)
        {
            _rooms.Clear();
            return;
        }

        _rooms.ReplaceAll(_client.Rooms);
    }

    private void RefreshState()
    {
        bool loaded = IsLoaded;
        bool connected = loaded && _client.IsConnected && !_isConnecting;
        bool canEditConnection = loaded && !_isConnecting && !connected;

        _canConnect.Value = canEditConnection;
        _canDisconnect.Value = loaded && (_isConnecting || connected);
        _connectionReadOnly.Value = !canEditConnection;

        RoomInfo current = _client?.CurrentRoom;
        _currentRoomId.Value = current?.Id;
        _canOperateRooms.Value = CanOperateRooms;
        _showEditRoom.Value = current != null && !current.IsLobby && current.OwnerPlayerId == _client.LocalPlayer.Id;

        _emptyMessageKey.Value = !loaded
            ? "common.module_not_enabled"
            : !_client.IsConnected
                ? "client.not_connected"
                : string.Empty;
    }

    private void OnRefreshClicked()
    {
        if (!CanOperateRooms) return;
        _client.RefreshRooms();
        RefreshState();
    }

    private void OnRoomsUpdated()
    {
        PopulateRoomList();
        RefreshState();
    }

    private void OnCurrentRoomChanged()
    {
        RefreshState();
    }

    private void OnRoomOperationCompleted(RoomOperationResult result)
    {
        RefreshState();
        if (result.IsSuccess) return;

        if (result.Operation == RoomOperation.Join && result.Error == RoomError.IncorrectPassword && !_roomDialog.IsOpen)
        {
            RoomInfo target = _client.Rooms.FirstOrDefault(r => r.Id == _joiningRoomId);
            if (target != null)
            {
                _roomDialog.ShowJoin(target);
                return;
            }
        }

        if (!_roomDialog.IsOpen)
            _showToast(RoomUiText.Error(result.Error));
    }

    private void OnJoinClicked(RoomInfo room)
    {
        if (!CanOperateRooms) return;
        _joiningRoomId = room.Id;
        if (room.HasPassword)
            _roomDialog.ShowJoin(room);
        else
            _client.JoinRoom(room.Id, null);

        RefreshState();
    }

    private void OnConnectClicked()
    {
        if (!IsLoaded || _isConnecting || _client.IsConnected)
        {
            RefreshState();
            return;
        }

        string playerName = (_playerName.Value ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(playerName))
        {
            _showToast(L10n.Get("client.toast.name_required"));
            RefreshState();
            return;
        }

        string serverHost = (_serverHost.Value ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(serverHost))
            serverHost = _settings.ClientHost;

        if (!PortInputHelper.TryParsePort(_serverPort.Value, out int serverPort))
        {
            _showToast(PortInputHelper.InvalidPortMessage);
            return;
        }

        _settings.SetPlayerName(playerName);
        _settings.SetClientHost(serverHost);
        _settings.SetClientPort(serverPort);
        SyncInputsFromSettings();

        _lastServerHost = serverHost;
        _lastServerPort = serverPort;
        _isConnecting = true;
        _disconnectRequested = false;
        RefreshState();

        try
        {
            _client.Connect(serverHost, serverPort, playerName);
            _showToast(L10n.Format("client.toast.connecting", serverHost, serverPort));
        }
        catch (Exception ex)
        {
            _isConnecting = false;
            Plugin.Logger.LogError("Failed to connect to server: " + ex);
            _showToast(L10n.Format("client.toast.connect_failed", ex.Message));
            RefreshState();
        }
    }

    private void OnDisconnectClicked()
    {
        if (!IsLoaded || (!_isConnecting && !_client.IsConnected))
        {
            RefreshState();
            return;
        }

        _disconnectRequested = true;
        try
        {
            _client.Disconnect();
        }
        catch (Exception ex)
        {
            _disconnectRequested = false;
            Plugin.Logger.LogError("Failed to disconnect from server: " + ex);
            _showToast(L10n.Format("client.toast.disconnect_failed", ex.Message));
            RefreshState();
        }
    }

    private void OnServerConnected()
    {
        _isConnecting = false;
        _disconnectRequested = false;
        _showToast(L10n.Format("client.toast.connected", _lastServerHost, _lastServerPort));
        RefreshState();
    }

    private void OnServerDisconnected(string reason)
    {
        bool wasConnecting = _isConnecting;
        bool wasDisconnectRequested = _disconnectRequested;
        _isConnecting = false;
        _disconnectRequested = false;

        if (wasDisconnectRequested)
            _showToast(L10n.Get("client.toast.disconnected"));
        else if (wasConnecting)
            _showToast(L10n.Format("client.toast.connect_failed", reason));
        else
            _showToast(L10n.Format("client.toast.disconnected_reason", reason));

        PopulateRoomList();
        RefreshState();
    }

    private void SyncInputsFromSettings()
    {
        _suppressAutoSave = true;
        try
        {
            _playerName.Value = _settings.PlayerName;
            _serverHost.Value = _settings.ClientHost;
            _serverPort.Value = PortInputHelper.FormatPort(_settings.ClientPort);
        }
        finally
        {
            _suppressAutoSave = false;
        }
    }

    private void OnPlayerNameChanged(string value)
    {
        if (_suppressAutoSave)
            return;

        _settings.SetPlayerName(value);
    }

    private void OnServerHostChanged(string value)
    {
        if (_suppressAutoSave)
            return;

        string trimmed = (value ?? string.Empty).Trim();
        if (trimmed.Length > 0)
            _settings.SetClientHost(trimmed);
    }

    private void OnServerPortChanged(string value)
    {
        if (_suppressAutoSave)
            return;

        if (PortInputHelper.TryParsePort(value, out int port))
            _settings.SetClientPort(port);
    }
}
