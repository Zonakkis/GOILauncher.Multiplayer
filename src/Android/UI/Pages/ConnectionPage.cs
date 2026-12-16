using System;
using System.Linq;
using FluentUGUI.Core;
using FluentUGUI.Reactive;
using FluentUGUI.Theme;
using GOILauncher.Multiplayer.Android.Config;
using GOILauncher.Multiplayer.Core.Data.Models;
using GOILauncher.Multiplayer.Localization;
using GOILauncher.Multiplayer.Unity;
using MGC;
using UnityEngine;
using static FluentUGUI.UI;

namespace GOILauncher.Multiplayer.Android.UI.Pages;

/// <summary>
/// MGC 风格「连接服务器」页：状态卡片 + 自动保存服务器配置卡片 + 胶囊连接操作按钮。
/// </summary>
internal sealed class ConnectionPage
{
    private enum ConnectionTone
    {
        Secondary,
        Primary,
        Warning,
        Success
    }

    private readonly string _logCategory;
    private readonly MultiplayerSettings _settings;
    private readonly Action<string> _showToast;
    private readonly Action _statusChanged;
    private readonly ISignal<UiTheme> _theme;

    private IMultiplayerClient _client;
    private bool _suppressAutoSave;
    private bool _isConnecting;
    private bool _disconnectRequested;
    private bool _hasEndpoint;
    private string _lastServerHost = MultiplayerSettings.DefaultClientHost;
    private int _lastServerPort = MultiplayerSettings.DefaultClientPort;

    private readonly Signal<string> _statusTitle = Signal.Of(string.Empty);
    private readonly Signal<string> _statusDetail = Signal.Of(string.Empty);
    private readonly Signal<ConnectionTone> _statusTone = Signal.Of(ConnectionTone.Primary);
    private readonly Signal<string> _headerSummary = Signal.Of(string.Empty);
    private readonly Signal<ConnectionTone> _headerTone = Signal.Of(ConnectionTone.Secondary);

    private readonly Signal<string> _playerName = Signal.Of(string.Empty);
    private readonly Signal<string> _serverHost = Signal.Of(MultiplayerSettings.DefaultClientHost);
    private readonly Signal<string> _serverPort = Signal.Of(MultiplayerSettings.FormatPort(MultiplayerSettings.DefaultClientPort));

    private readonly Signal<bool> _inputsReadOnly = Signal.Of(true);
    private readonly Signal<bool> _showConnect = Signal.Of(true);
    private readonly Signal<bool> _canConnect = Signal.Of(false);
    private readonly Signal<bool> _showDisconnect = Signal.Of(false);
    private readonly Signal<bool> _canDisconnect = Signal.Of(false);
    private readonly Signal<string> _disconnectLabel = Signal.Of(string.Empty);

    public ISignal<string> HeaderSummary => _headerSummary;

    public ISignal<Color> HeaderSummaryColor { get; }

    public ConnectionPage(
        string logCategory,
        MultiplayerSettings settings,
        Action<string> showToast,
        Action statusChanged,
        ISignal<UiTheme> theme)
    {
        _logCategory = logCategory;
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _showToast = showToast;
        _statusChanged = statusChanged;
        _theme = theme ?? throw new ArgumentNullException(nameof(theme));

        HeaderSummaryColor = Signal.Combine(_headerTone, _theme, ResolveToneColor);

        SyncInputsFromSettings();

        _playerName.Subscribe(OnPlayerNameChanged);
        _serverHost.Subscribe(OnServerHostChanged);
        _serverPort.Subscribe(OnServerPortChanged);

        Refresh();
    }

    public UiNode Build()
    {
        Computed<Color> statusTitleColor = Signal.Combine(_statusTone, _theme, ResolveToneColor);

        return Column(spacing: 18f, padding: Insets.V(6f), children:
        [
            // 状态卡片
            Card(
                padding: Insets.LTRB(24f, 18f, 24f, 18f),
                child: Column(spacing: 6f, children:
                [
                    Label(_statusTitle).Size(30).Bold().Color(statusTitleColor).Height(38f),
                    Label(_statusDetail).Size(23).Secondary().Height(30f),
                ]))
                .Name("StatusCard")
                .Height(108f),

            // 服务器配置卡片
            Card(
                padding: Insets.LTRB(24f, 20f, 24f, 22f),
                child: Column(spacing: 16f, children:
                [
                    Label(L10n.Text("android.connection.section_config")).Size(27).Bold().Height(34f),

                    Row(spacing: 16f, crossAlign: CrossAxisAlign.Center, children:
                    [
                        Label(L10n.Text("android.connection.player_name")).Secondary().Width(176f),
                        TextInput(_playerName, placeholder: L10n.Text("android.connection.player_name_placeholder"))
                            .NoBorder()
                            .Padding(Insets.Symmetric(18f, 6f))
                            .ReadOnly(_inputsReadOnly)
                            .Height(62f)
                            .Flex(1),
                    ]),

                    Row(spacing: 16f, crossAlign: CrossAxisAlign.Center, children:
                    [
                        Label(L10n.Text("client.server_address")).Secondary().Width(176f),
                        TextInput(_serverHost, placeholder: MultiplayerSettings.DefaultClientHost)
                            .NoBorder()
                            .Padding(Insets.Symmetric(18f, 6f))
                            .ReadOnly(_inputsReadOnly)
                            .Height(62f)
                            .Flex(1),
                        Label(L10n.Text("client.port")).Secondary().Align(TextAnchor.MiddleRight).Width(80f),
                        TextInput(_serverPort, placeholder: MultiplayerSettings.FormatPort(MultiplayerSettings.DefaultClientPort))
                            .NoBorder()
                            .Padding(Insets.Symmetric(18f, 6f))
                            .IntegerOnly()
                            .MaxLength(5)
                            .ReadOnly(_inputsReadOnly)
                            .Size(164f, 62f),
                    ]),
                ]))
                .Name("FormCard"),

            // 操作按钮行
            Row(spacing: 16f, children:
            [
                Button(L10n.Text("android.connection.btn_connect"), OnConnectClicked)
                    .Primary()
                    .FontSize(27)
                    .Radius(22f)
                    .Enabled(_canConnect)
                    .Visible(_showConnect)
                    .Height(68f)
                    .Flex(1),
                Button(_disconnectLabel, OnDisconnectClicked)
                    .Danger()
                    .FontSize(27)
                    .Radius(22f)
                    .Enabled(_canDisconnect)
                    .Visible(_showDisconnect)
                    .Height(68f)
                    .Flex(1),
            ]),

            Spacer(),
        ]).Name("ConnectionPage").Fill();
    }

    public void Bind(IMultiplayerClient client)
    {
        if (client == null || _client != null)
            throw new InvalidOperationException("ConnectionPage: Bind and Unbind must alternate.");

        _client = client;
        _client.Connected += OnServerConnected;
        _client.Disconnected += OnServerDisconnected;
        _client.CurrentRoomChanged += OnRoomOrPlayersChanged;
        _client.PlayerListUpdated += OnRoomOrPlayersChanged;

        Refresh();
    }

    public void Unbind()
    {
        if (_client == null)
            return;

        _client.Connected -= OnServerConnected;
        _client.Disconnected -= OnServerDisconnected;
        _client.CurrentRoomChanged -= OnRoomOrPlayersChanged;
        _client.PlayerListUpdated -= OnRoomOrPlayersChanged;
        _client = null;

        _isConnecting = false;
        _disconnectRequested = false;
        Refresh();
    }

    public void SyncInputsFromSettings()
    {
        _suppressAutoSave = true;
        try
        {
            _playerName.Value = _settings.PlayerName;
            _serverHost.Value = _settings.ClientHost;
            _serverPort.Value = MultiplayerSettings.FormatPort(_settings.ClientPort);
        }
        finally
        {
            _suppressAutoSave = false;
        }
    }

    public string FormatStatusSummary()
    {
        if (_client == null)
            return L10n.Get("android.status.disabled_short");

        if (_isConnecting)
            return L10n.Format("android.status.connecting_short", _lastServerHost, _lastServerPort);

        if (_client.IsConnected)
        {
            RoomInfo room = _client.CurrentRoom;
            if (room != null)
            {
                int count = _client.Players.Count();
                return L10n.Format("android.status.connected_room_short", RoomUiText.RoomName(room), count);
            }

            return L10n.Get("android.status.connected_syncing_short");
        }

        return L10n.Get("android.status.not_connected_short");
    }

    public void Refresh()
    {
        bool loaded = _client != null;
        bool connected = loaded && _client.IsConnected && !_isConnecting;
        bool canEdit = loaded && !_isConnecting && !connected;

        if (!loaded)
        {
            _statusTitle.Value = L10n.Get("android.connection.status.disabled_title");
            _statusTone.Value = ConnectionTone.Secondary;
            _statusDetail.Value = L10n.Get("android.connection.status.disabled_detail");
        }
        else if (_isConnecting)
        {
            _statusTitle.Value = L10n.Get("android.connection.status.connecting_title");
            _statusTone.Value = ConnectionTone.Warning;
            _statusDetail.Value = L10n.Format("android.connection.status.connecting_detail", _lastServerHost, _lastServerPort);
        }
        else if (connected)
        {
            _statusTitle.Value = _hasEndpoint
                ? L10n.Format("client.toast.connected", _lastServerHost, _lastServerPort)
                : L10n.Get("android.connection.status.connected_generic");
            _statusTone.Value = ConnectionTone.Success;

            RoomInfo room = _client.CurrentRoom;
            if (room != null)
            {
                int playerCount = _client.Players.Count();
                _statusDetail.Value = L10n.Format("android.connection.status.connected_detail", RoomUiText.RoomName(room), playerCount);
            }
            else
            {
                _statusDetail.Value = L10n.Get("android.connection.status.syncing_detail");
            }
        }
        else
        {
            _statusTitle.Value = L10n.Get("android.status.not_connected_short");
            _statusTone.Value = ConnectionTone.Primary;
            _statusDetail.Value = L10n.Get("android.connection.status.disconnected_detail");
        }

        _headerSummary.Value = "● " + FormatStatusSummary();
        _headerTone.Value = !loaded
            ? ConnectionTone.Secondary
            : _isConnecting
                ? ConnectionTone.Warning
                : _client.IsConnected
                    ? ConnectionTone.Success
                    : ConnectionTone.Secondary;

        _inputsReadOnly.Value = !canEdit;

        _showConnect.Value = !connected && !_isConnecting;
        _canConnect.Value = canEdit;

        bool canDisconnect = loaded && (_isConnecting || connected);
        _showDisconnect.Value = canDisconnect;
        _canDisconnect.Value = canDisconnect;
        _disconnectLabel.Value = L10n.Get(_isConnecting ? "android.connection.btn_cancel" : "android.connection.btn_disconnect");

        _statusChanged?.Invoke();
    }

    private static Color ResolveToneColor(ConnectionTone tone, UiTheme theme)
    {
        switch (tone)
        {
            case ConnectionTone.Success: return theme.StatusSuccess;
            case ConnectionTone.Warning: return theme.StatusWarning;
            case ConnectionTone.Primary: return theme.TextPrimary;
            default: return theme.TextSecondary;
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

        string trimmed = MultiplayerSettings.TrimOrEmpty(value);
        if (trimmed.Length > 0)
            _settings.SetClientHost(trimmed);
    }

    private void OnServerPortChanged(string value)
    {
        if (_suppressAutoSave)
            return;

        if (MultiplayerSettings.TryParsePort(value, out int port))
            _settings.SetClientPort(port);
    }

    private void OnConnectClicked()
    {
        if (_client == null || _isConnecting || _client.IsConnected)
        {
            Refresh();
            return;
        }

        string playerName = MultiplayerSettings.TrimOrEmpty(_playerName.Value);
        if (playerName.Length == 0)
        {
            _showToast?.Invoke(L10n.Get("client.toast.name_required"));
            return;
        }

        string serverHost = MultiplayerSettings.NormalizeHost(_serverHost.Value, _settings.ClientHost);
        if (!MultiplayerSettings.TryParsePort(_serverPort.Value, out int serverPort))
        {
            _showToast?.Invoke(MultiplayerSettings.InvalidPortMessage);
            return;
        }

        _settings.Save(playerName, serverHost, serverPort);
        SyncInputsFromSettings();

        _hasEndpoint = true;
        _lastServerHost = serverHost;
        _lastServerPort = serverPort;
        _isConnecting = true;
        _disconnectRequested = false;
        Refresh();

        try
        {
            _client.Connect(serverHost, serverPort, playerName);
            _showToast?.Invoke(L10n.Format("client.toast.connecting", serverHost, serverPort));
        }
        catch (Exception ex)
        {
            _isConnecting = false;
            DebugLogger.LogException(_logCategory, "Failed to connect to server", ex);
            _showToast?.Invoke(L10n.Format("client.toast.connect_failed", ex.Message));
            Refresh();
        }
    }

    private void OnDisconnectClicked()
    {
        if (_client == null || (!_isConnecting && !_client.IsConnected))
        {
            Refresh();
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
            DebugLogger.LogException(_logCategory, "Failed to disconnect from server", ex);
            _showToast?.Invoke(L10n.Format("client.toast.disconnect_failed", ex.Message));
            Refresh();
        }
    }

    private void OnServerConnected()
    {
        _isConnecting = false;
        _disconnectRequested = false;
        _showToast?.Invoke(_hasEndpoint
            ? L10n.Format("client.toast.connected", _lastServerHost, _lastServerPort)
            : L10n.Get("android.connection.status.connected_generic"));
        Refresh();
    }

    private void OnServerDisconnected(string reason)
    {
        bool wasConnecting = _isConnecting;
        bool wasDisconnectRequested = _disconnectRequested;
        _isConnecting = false;
        _disconnectRequested = false;

        if (wasDisconnectRequested)
            _showToast?.Invoke(L10n.Get("client.toast.disconnected"));
        else if (wasConnecting)
            _showToast?.Invoke(L10n.Format("client.toast.connect_failed", reason));
        else
            _showToast?.Invoke(L10n.Format("client.toast.disconnected_reason", reason));

        Refresh();
    }

    private void OnRoomOrPlayersChanged()
    {
        Refresh();
    }
}
