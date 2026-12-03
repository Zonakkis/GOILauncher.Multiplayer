using System;
using System.Linq;
using GOILauncher.Multiplayer.Android.Config;
using GOILauncher.Multiplayer.Core.Data.Models;
using GOILauncher.Multiplayer.Unity;
using MGC;
using MGC.UI.Controls;
using UnityEngine;
using UnityEngine.UI;

namespace GOILauncher.Multiplayer.Android.UI.Pages;

/// <summary>
/// MGC 风格联机连接页：无边框柔和卡片 + 自动保存输入项 + 胶囊操作按钮。
/// </summary>
internal sealed class ConnectionPage : IAndroidPage
{
    private readonly string _logCategory;
    private readonly MultiplayerSettings _settings;
    private readonly Action<string> _showToast;
    private readonly Action _statusChanged;

    private IMultiplayerClient _client;
    private RoundedRect _statusCardBg;
    private RoundedRect _formCardBg;
    private Text _statusTitle;
    private Text _statusDetail;
    private Text _formHeading;
    private Text _autoSaveHint;
    private Text _nameLabel;
    private Text _hostLabel;
    private Text _portLabel;
    private InputField _playerNameInput;
    private InputField _serverHostInput;
    private InputField _serverPortInput;
    private RoundedRect _playerNameBg;
    private RoundedRect _serverHostBg;
    private RoundedRect _serverPortBg;
    private Button _connectButton;
    private Button _disconnectButton;
    private RoundedRect _connectBg;
    private RoundedRect _disconnectBg;
    private Text _connectLabel;
    private Text _disconnectLabel;

    private bool _suppressInputEvents;
    private bool _isConnecting;
    private bool _disconnectRequested;
    private bool _hasEndpoint;
    private string _lastServerHost = MultiplayerSettings.DefaultClientHost;
    private int _lastServerPort = MultiplayerSettings.DefaultClientPort;

    public string Title => "联机连接";

    public GameObject Root { get; private set; }

    public ConnectionPage(
        string logCategory,
        MultiplayerSettings settings,
        Action<string> showToast,
        Action statusChanged)
    {
        _logCategory = logCategory;
        _settings = settings;
        _showToast = showToast;
        _statusChanged = statusChanged;
    }

    public void CreateContent(Transform parent)
    {
        MgcPalette theme = AndroidTheme.Current;

        Root = MobileUiKit.CreateNode("ConnectionPage", parent);
        MobileUiKit.Stretch(Root);
        MobileUiKit.AddVerticalLayout(Root, spacing: 18f, padTop: 6, padBottom: 6, forceExpandHeight: false);

        // 状态卡片（无描边）
        _statusCardBg = MobileUiKit.CreateRoundedPanel("StatusCard", Root.transform, theme.CardBg,
            radius: 18f, strokeWidth: 0f, strokeColor: null, raycastTarget: false);
        MobileUiKit.AddVerticalLayout(_statusCardBg.gameObject, spacing: 6f, padLeft: 24, padRight: 24, padTop: 18, padBottom: 18);
        MobileUiKit.SetLayout(_statusCardBg.gameObject, minHeight: 108f, preferredHeight: 108f, flexibleHeight: 0f);

        _statusTitle = MobileUiKit.CreateText("StatusTitle", _statusCardBg.transform, "未连接", 30, theme.TextPrimary, TextAnchor.MiddleLeft, FontStyle.Bold);
        MobileUiKit.SetLayout(_statusTitle.gameObject, minHeight: 38f, preferredHeight: 38f, flexibleHeight: 0f);

        _statusDetail = MobileUiKit.CreateText("StatusDetail", _statusCardBg.transform, string.Empty, 23, theme.TextSecondary, TextAnchor.MiddleLeft);
        MobileUiKit.SetLayout(_statusDetail.gameObject, minHeight: 30f, preferredHeight: 30f, flexibleHeight: 0f);

        // 服务器配置卡片（无描边，输入自动保存）
        _formCardBg = MobileUiKit.CreateRoundedPanel("FormCard", Root.transform, theme.CardBg,
            radius: 18f, strokeWidth: 0f, strokeColor: null, raycastTarget: false);
        MobileUiKit.AddVerticalLayout(_formCardBg.gameObject, spacing: 16f, padLeft: 24, padRight: 24, padTop: 20, padBottom: 22);
        MobileUiKit.SetLayout(_formCardBg.gameObject, flexibleHeight: 0f);

        GameObject formTitleRow = MobileUiKit.CreateNode("FormHeader", _formCardBg.transform);
        MobileUiKit.AddHorizontalLayout(formTitleRow, spacing: 12f, forceExpandHeight: false);
        MobileUiKit.SetLayout(formTitleRow, minHeight: 34f, preferredHeight: 34f, flexibleHeight: 0f);

        _formHeading = MobileUiKit.CreateText("FormHeading", formTitleRow.transform, "服务器配置", 27, theme.TextPrimary, TextAnchor.MiddleLeft, FontStyle.Bold);
        MobileUiKit.SetLayout(_formHeading.gameObject, flexibleWidth: 1f, minHeight: 34f, preferredHeight: 34f, flexibleHeight: 0f);

        _autoSaveHint = MobileUiKit.CreateText("AutoSaveHint", formTitleRow.transform, "输入自动保存", 22, theme.TextSecondary, TextAnchor.MiddleRight);
        MobileUiKit.SetLayout(_autoSaveHint.gameObject, minWidth: 150f, preferredWidth: 150f, flexibleWidth: 0f, minHeight: 34f, preferredHeight: 34f, flexibleHeight: 0f);

        // 第一行：玩家名字
        GameObject nameRow = MobileUiKit.CreateNode("NameRow", _formCardBg.transform);
        MobileUiKit.AddHorizontalLayout(nameRow, spacing: 16f, forceExpandHeight: false, childAlignment: TextAnchor.MiddleLeft);
        MobileUiKit.SetLayout(nameRow, minHeight: 62f, preferredHeight: 62f, flexibleHeight: 0f);

        _nameLabel = MobileUiKit.CreateText("NameLabel", nameRow.transform, "玩家名字", 25, theme.TextSecondary);
        MobileUiKit.SetLayout(_nameLabel.gameObject, minWidth: 136f, preferredWidth: 136f, flexibleWidth: 0f, minHeight: 62f, preferredHeight: 62f, flexibleHeight: 0f);

        _playerNameInput = MobileUiKit.CreateRoundedInputField("PlayerNameInput", nameRow.transform, "输入联机昵称（不能为空）",
            _settings.PlayerName, out _playerNameBg, fontSize: 25, height: 62f, radius: 14f);
        _playerNameInput.onValueChanged.AddListener(OnPlayerNameChanged);

        // 第二行：服务器地址 + 端口
        GameObject addrRow = MobileUiKit.CreateNode("AddressRow", _formCardBg.transform);
        MobileUiKit.AddHorizontalLayout(addrRow, spacing: 16f, forceExpandHeight: false, childAlignment: TextAnchor.MiddleLeft);
        MobileUiKit.SetLayout(addrRow, minHeight: 62f, preferredHeight: 62f, flexibleHeight: 0f);

        _hostLabel = MobileUiKit.CreateText("HostLabel", addrRow.transform, "服务器地址", 25, theme.TextSecondary);
        MobileUiKit.SetLayout(_hostLabel.gameObject, minWidth: 136f, preferredWidth: 136f, flexibleWidth: 0f, minHeight: 62f, preferredHeight: 62f, flexibleHeight: 0f);

        _serverHostInput = MobileUiKit.CreateRoundedInputField("ServerHostInput", addrRow.transform, MultiplayerSettings.DefaultClientHost,
            _settings.ClientHost, out _serverHostBg, fontSize: 25, height: 62f, radius: 14f);
        _serverHostInput.onValueChanged.AddListener(OnServerHostChanged);

        _portLabel = MobileUiKit.CreateText("PortLabel", addrRow.transform, "端口", 25, theme.TextSecondary, TextAnchor.MiddleRight);
        MobileUiKit.SetLayout(_portLabel.gameObject, minWidth: 70f, preferredWidth: 70f, flexibleWidth: 0f, minHeight: 62f, preferredHeight: 62f, flexibleHeight: 0f);

        _serverPortInput = MobileUiKit.CreateRoundedInputField("ServerPortInput", addrRow.transform,
            MultiplayerSettings.FormatPort(MultiplayerSettings.DefaultClientPort),
            MultiplayerSettings.FormatPort(_settings.ClientPort),
            out _serverPortBg, fontSize: 25, height: 62f, radius: 14f,
            contentType: InputField.ContentType.IntegerNumber, characterLimit: 5);
        MobileUiKit.SetLayout(_serverPortInput.gameObject, minWidth: 164f, preferredWidth: 164f, flexibleWidth: 0f, minHeight: 62f, preferredHeight: 62f, flexibleHeight: 0f);
        _serverPortInput.onValueChanged.AddListener(OnServerPortChanged);

        // 操作按钮行
        GameObject actionRow = MobileUiKit.CreateNode("ActionRow", Root.transform);
        MobileUiKit.AddHorizontalLayout(actionRow, spacing: 16f, forceExpandWidth: true, forceExpandHeight: false, childAlignment: TextAnchor.MiddleLeft);
        MobileUiKit.SetLayout(actionRow, minHeight: 68f, preferredHeight: 68f, flexibleHeight: 0f);

        _connectButton = MobileUiKit.CreateRoundedButton("ConnectButton", actionRow.transform, "连接服务器", theme.Highlight,
            OnConnectClicked, out _connectBg, out _connectLabel, fontSize: 27, height: 68f, radius: 22f, textColor: theme.TextOnHighlight);
        _disconnectButton = MobileUiKit.CreateRoundedButton("DisconnectButton", actionRow.transform, "断开连接", theme.CancelBg,
            OnDisconnectClicked, out _disconnectBg, out _disconnectLabel, fontSize: 27, height: 68f, radius: 22f, textColor: theme.TextOnAction);

        GameObject spacer = MobileUiKit.CreateNode("Spacer", Root.transform);
        MobileUiKit.SetLayout(spacer, minHeight: 0f, flexibleHeight: 1f);

        Refresh();
    }

    public void ApplyTheme(MgcPalette theme)
    {
        if (Root == null)
            return;

        _statusCardBg.SetFill(theme.CardBg);
        _statusDetail.color = theme.TextSecondary;

        _formCardBg.SetFill(theme.CardBg);
        _formHeading.color = theme.TextPrimary;
        _autoSaveHint.color = theme.TextSecondary;
        _nameLabel.color = theme.TextSecondary;
        _hostLabel.color = theme.TextSecondary;
        _portLabel.color = theme.TextSecondary;

        ApplyInputTheme(_playerNameInput, _playerNameBg, theme);
        ApplyInputTheme(_serverHostInput, _serverHostBg, theme);
        ApplyInputTheme(_serverPortInput, _serverPortBg, theme);

        _connectBg.SetFill(theme.Highlight);
        _connectLabel.color = theme.TextOnHighlight;

        _disconnectBg.SetFill(theme.CancelBg);
        _disconnectLabel.color = theme.TextOnAction;

        Refresh();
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

    public void SetActive(bool active)
    {
        if (Root != null)
            Root.SetActive(active);

        if (active)
            Refresh();
    }

    public void SyncInputsFromSettings()
    {
        if (_playerNameInput == null)
            return;

        _suppressInputEvents = true;
        try
        {
            _playerNameInput.text = _settings.PlayerName;
            _serverHostInput.text = _settings.ClientHost;
            _serverPortInput.text = MultiplayerSettings.FormatPort(_settings.ClientPort);
        }
        finally
        {
            _suppressInputEvents = false;
        }
    }

    public string FormatHeaderSummary()
    {
        if (_client == null)
            return "未启用";

        if (_isConnecting)
            return $"正在连接 {_lastServerHost}:{_lastServerPort} ...";

        if (_client.IsConnected)
        {
            RoomInfo room = _client.CurrentRoom;
            if (room != null)
            {
                int count = _client.Players.Count();
                return $"已连接 · {room.Name} ({count} 人)";
            }

            return "已连接 · 同步房间中...";
        }

        return "未连接";
    }

    public Color ResolveHeaderSummaryColor(MgcPalette theme)
    {
        if (_client == null)
            return theme.TextSecondary;
        if (_isConnecting)
            return theme.StatusWarning;
        if (_client.IsConnected)
            return theme.StatusSuccess;
        return theme.TextSecondary;
    }

    public void Refresh()
    {
        if (Root == null)
        {
            _statusChanged?.Invoke();
            return;
        }

        MgcPalette theme = AndroidTheme.Current;
        bool loaded = _client != null;
        bool connected = loaded && _client.IsConnected && !_isConnecting;
        bool canEdit = loaded && !_isConnecting && !connected;

        if (!loaded)
        {
            _statusTitle.text = "联机模块未启用";
            _statusTitle.color = theme.TextSecondary;
            _statusDetail.text = "请先在 MGC 模组菜单中开启本 Mod。";
        }
        else if (_isConnecting)
        {
            _statusTitle.text = "正在连接服务器...";
            _statusTitle.color = theme.StatusWarning;
            _statusDetail.text = $"目标地址：{_lastServerHost}:{_lastServerPort}";
        }
        else if (connected)
        {
            _statusTitle.text = _hasEndpoint
                ? $"已连接 {_lastServerHost}:{_lastServerPort}"
                : "已连接到服务器";
            _statusTitle.color = theme.StatusSuccess;

            RoomInfo room = _client.CurrentRoom;
            if (room != null)
            {
                int playerCount = _client.Players.Count();
                _statusDetail.text = $"当前房间：{room.Name}（当前 {playerCount} 人在线）";
            }
            else
            {
                _statusDetail.text = "正在同步房间与玩家信息...";
            }
        }
        else
        {
            _statusTitle.text = "未连接";
            _statusTitle.color = theme.TextPrimary;
            _statusDetail.text = "填好昵称与服务器地址后点击「连接服务器」。";
        }

        SetInputReadOnly(_playerNameInput, !canEdit);
        SetInputReadOnly(_serverHostInput, !canEdit);
        SetInputReadOnly(_serverPortInput, !canEdit);

        _connectButton.gameObject.SetActive(!connected && !_isConnecting);
        _connectButton.interactable = canEdit;

        _disconnectButton.gameObject.SetActive(loaded && (_isConnecting || connected));
        _disconnectButton.interactable = loaded && (_isConnecting || connected);
        _disconnectLabel.text = _isConnecting ? "取消连接" : "断开连接";

        _statusChanged?.Invoke();
    }

    private void OnPlayerNameChanged(string value)
    {
        if (_suppressInputEvents)
            return;

        _settings.SetPlayerName(value);
    }

    private void OnServerHostChanged(string value)
    {
        if (_suppressInputEvents)
            return;

        string trimmed = MultiplayerSettings.TrimOrEmpty(value);
        if (trimmed.Length > 0)
            _settings.SetClientHost(trimmed);
    }

    private void OnServerPortChanged(string value)
    {
        if (_suppressInputEvents)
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

        string playerName = MultiplayerSettings.TrimOrEmpty(_playerNameInput.text);
        if (playerName.Length == 0)
        {
            _showToast?.Invoke("名字不能为空");
            return;
        }

        string serverHost = MultiplayerSettings.NormalizeHost(_serverHostInput.text, _settings.ClientHost);
        if (!MultiplayerSettings.TryParsePort(_serverPortInput.text, out int serverPort))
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
            _showToast?.Invoke($"正在连接 {serverHost}:{serverPort}");
        }
        catch (Exception ex)
        {
            _isConnecting = false;
            DebugLogger.LogException(_logCategory, "连接服务器失败", ex);
            _showToast?.Invoke($"连接失败: {ex.Message}");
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
            DebugLogger.LogException(_logCategory, "断开连接失败", ex);
            _showToast?.Invoke($"断开失败: {ex.Message}");
            Refresh();
        }
    }

    private void OnServerConnected()
    {
        _isConnecting = false;
        _disconnectRequested = false;
        _showToast?.Invoke(_hasEndpoint ? $"已连接 {_lastServerHost}:{_lastServerPort}" : "已连接到服务器");
        Refresh();
    }

    private void OnServerDisconnected(string reason)
    {
        bool wasConnecting = _isConnecting;
        bool wasDisconnectRequested = _disconnectRequested;
        _isConnecting = false;
        _disconnectRequested = false;

        if (wasDisconnectRequested)
            _showToast?.Invoke("已断开连接");
        else if (wasConnecting)
            _showToast?.Invoke($"连接失败: {reason}");
        else
            _showToast?.Invoke($"连接已断开: {reason}");

        Refresh();
    }

    private void OnRoomOrPlayersChanged()
    {
        Refresh();
    }

    private static void ApplyInputTheme(InputField input, RoundedRect bg, MgcPalette theme)
    {
        bg.SetFill(theme.InputBg);
        input.caretColor = theme.TextPrimary;
        if (input.textComponent != null)
            input.textComponent.color = theme.TextPrimary;
        if (input.placeholder is Text ph)
            ph.color = theme.TextSecondary;
    }

    private static void SetInputReadOnly(InputField input, bool readOnly)
    {
        if (input == null)
            return;

        input.readOnly = readOnly;
        if (readOnly && input.isFocused)
            input.DeactivateInputField();
    }
}
