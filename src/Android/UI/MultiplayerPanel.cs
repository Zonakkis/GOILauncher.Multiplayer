using System;
using FluentUGUI;
using FluentUGUI.Core;
using FluentUGUI.Reactive;
using FluentUGUI.Theme;
using GOILauncher.Multiplayer.Android.Config;
using GOILauncher.Multiplayer.Android.UI.Pages;
using GOILauncher.Multiplayer.Localization;
using GOILauncher.Multiplayer.Unity;
using MGC.Managers;
using MGC.UI;
using UnityEngine;
using static FluentUGUI.UI;

namespace GOILauncher.Multiplayer.Android.UI;

/// <summary>
/// MGC 风格独立联机浮窗：基于 FluentUGUI 构建的无描边磨砂圆角主窗体，
/// 内置左侧胶囊导航 + 右侧内容区 + 居中模态弹窗 + 底部 Toast，实时跟随 <see cref="ThemeManager"/> 主题变化。
/// </summary>
internal sealed class MultiplayerPanel : IDisposable
{
    private const int PanelSortingOrder = 31500;
    private const float ToastDurationSeconds = 3f;

    private enum NavTab
    {
        Connection,
        Server,
        Rooms,
        Players,
        Chat,
        Settings
    }

    private readonly Func<IGameManager> _getGameManager;
    private readonly MultiplayerSettings _settings;

    private readonly Signal<UiTheme> _theme = Signal.Of(AndroidTheme.ResolveCurrent());
    private readonly Signal<NavTab> _activeTab = Signal.Of(NavTab.Connection);
    private readonly Signal<bool> _showServerTab = Signal.Of(!MultiplayerSettings.DefaultHideServerPage);
    private readonly Signal<string> _toastMessage = Signal.Of(string.Empty);
    private readonly Signal<bool> _toastVisible = Signal.Of(false);

    private readonly RoomModalDialog _roomDialog;
    private readonly ConnectionPage _connectionPage;
    private readonly ServerPage _serverPage;
    private readonly RoomListPage _roomListPage;
    private readonly PlayerListPage _playerListPage;
    private readonly ChatPage _chatPage;
    private readonly SettingsPage _settingsPage;

    private IMultiplayerClient _client;
    private IMultiplayerServer _server;
    private UiRoot _root;
    private float _toastRemaining;
    private Rigidbody2D _blockedCursorBody;
    private bool _themeSubscribed;
    private bool _languageSubscribed;

    public bool IsVisible => _root != null && _root.IsVisible;

    public bool IsBound => _client != null;

    public event Action StatusChanged;

    public MultiplayerPanel(string logCategory, MultiplayerSettings settings, Func<IGameManager> getGameManager)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _getGameManager = getGameManager;

        _roomDialog = new RoomModalDialog(ShowToast);
        _connectionPage = new ConnectionPage(
            logCategory,
            settings,
            ShowToast,
            OnConnectionStatusChanged,
            _theme);
        _serverPage = new ServerPage(logCategory, settings, ShowToast, _theme);
        _roomListPage = new RoomListPage(_roomDialog, ShowToast, _theme);
        _playerListPage = new PlayerListPage(ShowToast, () => SetVisible(false), _theme);
        _chatPage = new ChatPage(ShowToast, _theme);
        _settingsPage = new SettingsPage(settings);
        _settingsPage.HideServerPageToggled += OnHideServerPageToggled;

        _showServerTab.Value = !settings.HideServerPage;
    }

    public void EnsureCreated()
    {
        if (_root != null)
            return;

        _theme.Value = AndroidTheme.ResolveCurrent();

        _root = UiRoot.Create(
            BuildRoot(),
            new UiRootOptions
            {
                Name = "GOILauncher_MultiplayerPanel",
                SortingOrder = PanelSortingOrder,
                ReferenceResolution = new Vector2(1920f, 1080f),
                MatchWidthOrHeight = 0.5f,
                Theme = _theme,
                Font = AndroidTheme.Font,
                DontDestroyOnLoad = false,
                EnsureEventSystem = true
            });

        PanelDriver driver = _root.CanvasObject.AddComponent<PanelDriver>();
        driver.Tick = OnTick;
        driver.Destroyed = ReleaseCursorPhysics;

        _root.SetVisible(false);

        if (!_themeSubscribed)
        {
            ThemeManager.OnThemeChanged += OnMgcThemeChanged;
            _themeSubscribed = true;
        }

        if (!_languageSubscribed)
        {
            L10n.LanguageChanged += OnLanguageChanged;
            _languageSubscribed = true;
        }
    }

    public void Bind(IMultiplayerClient client, IMultiplayerServer server)
    {
        if (client == null || server == null || _client != null || _server != null)
            throw new InvalidOperationException("MultiplayerPanel: Bind and Unbind must alternate.");

        _client = client;
        _server = server;

        _roomDialog.Bind(client);
        _connectionPage.Bind(client);
        _serverPage.Bind(server);
        _roomListPage.Bind(client);
        _playerListPage.Bind(client);
        _chatPage.Bind(client);
    }

    public void Unbind()
    {
        if (_client == null && _server == null)
            return;

        _client = null;
        _server = null;

        _roomDialog.Unbind();
        _connectionPage.Unbind();
        _serverPage.Unbind();
        _roomListPage.Unbind();
        _playerListPage.Unbind();
        _chatPage.Unbind();

        SetVisible(false);
    }

    public void SyncFromSettings()
    {
        _connectionPage.SyncInputsFromSettings();
        _serverPage.SyncInputsFromSettings();
        _settingsPage.SyncFromSettings();
        SetServerTabVisible(!_settings.HideServerPage);
    }

    public string FormatStatusSummary()
    {
        return _connectionPage.FormatStatusSummary();
    }

    public void Toggle()
    {
        SetVisible(!IsVisible);
    }

    public void SetVisible(bool visible)
    {
        if (visible)
            EnsureCreated();

        if (_root == null)
            return;

        if (!visible)
        {
            _roomDialog.Close();
            _toastVisible.Value = false;
            _root.SetVisible(false);
            ApplyCursorPhysicsState(false);
            return;
        }

        _theme.Value = AndroidTheme.ResolveCurrent();
        _root.SetVisible(true);
        RefreshActivePage();
        ApplyCursorPhysicsState(true);
    }

    public void Dispose()
    {
        if (_themeSubscribed)
        {
            ThemeManager.OnThemeChanged -= OnMgcThemeChanged;
            _themeSubscribed = false;
        }

        if (_languageSubscribed)
        {
            L10n.LanguageChanged -= OnLanguageChanged;
            _languageSubscribed = false;
        }

        Unbind();
        ReleaseCursorPhysics();

        _root?.Dispose();
        _root = null;
    }

    public void ShowToast(string message)
    {
        if (string.IsNullOrEmpty(message))
            return;

        if (IsVisible)
        {
            _toastMessage.Value = message;
            _toastVisible.Value = true;
            _toastRemaining = ToastDurationSeconds;
            return;
        }

        ToastStack.Show(message, ToastDurationSeconds);
    }

    private UiNode BuildRoot()
    {
        return Stack(children:
        [
            // 全屏半透明遮罩：点击主窗体外部关闭面板（模态弹窗打开时由弹窗层接管）
            Panel()
                .Name("Backdrop")
                .Bg(t => t.Backdrop)
                .OnClick(() =>
                {
                    if (!_roomDialog.IsOpen)
                        SetVisible(false);
                })
                .Fill(),

            // 居中磨砂圆角主面板（左侧导航内置在面板内，无描边）
            Card(
                padding: Insets.LTRB(28f, 22f, 28f, 22f),
                child: Column(spacing: 14f, children:
                [
                    BuildHeader(),
                    BuildBody(),
                ]))
                .Name("Window")
                .Bg(t => t.WindowBg)
                .Radius(t => CornerRadius.All(t.RadiusWindow))
                .RaycastTarget(true)
                .Anchor(new Vector2(0.09f, 0.08f), new Vector2(0.91f, 0.92f)),

            // 居中模态弹窗（作为兄弟层盖在主窗体之上）
            _roomDialog.Build(_theme),

            // 底部居中胶囊 Toast
            Card(
                padding: Insets.Symmetric(26f, 12f),
                child: Label(_toastMessage)
                    .Size(25)
                    .Color(t => t.ToastText)
                    .Align(TextAnchor.MiddleCenter))
                .Name("PanelToast")
                .Bg(t => t.ToastBg)
                .Radius(26f)
                .MinSize(280f, 60f)
                .FitContent()
                .AnchorAlign(TextAnchor.LowerCenter, offset: new Vector2(0f, 36f))
                .Visible(_toastVisible),
        ]).Fill();
    }

    private UiNode BuildHeader()
    {
        return Row(spacing: 18f, crossAlign: CrossAxisAlign.Center, children:
        [
            Label(L10n.Text("android.mod.title")).Title().Width(210f),
            Label(Val<string>.From(_connectionPage.HeaderSummary))
                .Size(24)
                .Color(ThemeVal<Color>.From(_connectionPage.HeaderSummaryColor))
                .Truncate()
                .Flex(1),
            Button(L10n.Text("common.close"), () => SetVisible(false))
                .Bg(t => t.ButtonBg)
                .TextColor(t => t.TextPrimary)
                .FontSize(24)
                .Radius(25f)
                .Size(128f, 50f),
        ]).Name("Header").Height(56f);
    }

    private UiNode BuildBody()
    {
        return Row(spacing: 24f, children:
        [
            // 左侧胶囊导航栏
            Column(spacing: 14f, padding: Insets.LTRB(0f, 6f, 0f, 0f), children:
            [
                BuildNavButton(NavTab.Connection, L10n.Text("android.nav.connection")),
                BuildNavButton(NavTab.Server, L10n.Text("android.nav.server")).Visible(_showServerTab),
                BuildNavButton(NavTab.Rooms, L10n.Text("android.nav.rooms")),
                BuildNavButton(NavTab.Players, L10n.Text("android.nav.players")),
                BuildNavButton(NavTab.Chat, L10n.Text("android.nav.chat")),
                BuildNavButton(NavTab.Settings, L10n.Text("overlay.nav.settings")),
                Spacer(),
            ]).Name("Sidebar").Width(256f),

            // 右侧页面承载区
            Stack(children:
            [
                Show(_activeTab.Select(t => t == NavTab.Connection), () => _connectionPage.Build()),
                Show(_activeTab.Select(t => t == NavTab.Server), () => _serverPage.Build()),
                Show(_activeTab.Select(t => t == NavTab.Rooms), () => _roomListPage.Build()),
                Show(_activeTab.Select(t => t == NavTab.Players), () => _playerListPage.Build()),
                Show(_activeTab.Select(t => t == NavTab.Chat), () => _chatPage.Build()),
                Show(_activeTab.Select(t => t == NavTab.Settings), () => _settingsPage.Build()),
            ]).Name("PageContainer").MinHeight(200f).Flex(1),
        ]).Name("Body").MinHeight(200f).Flex(1);
    }

    private UiNode BuildNavButton(NavTab tab, Val<string> title)
    {
        Computed<Color> bg = Signal.Combine(_activeTab, _theme, (active, t) =>
            active == tab ? t.Primary : t.NavIdleBg);
        Computed<Color> fg = Signal.Combine(_activeTab, _theme, (active, t) =>
            active == tab
                ? t.TextOnPrimary
                : (t.IsLight ? t.TextPrimary : t.TextSecondary));

        return Button(title, () => SelectTab(tab))
            .Name("Nav_" + tab)
            .Bg(bg)
            .TextColor(fg)
            .FontSize(26)
            .Radius(33f)
            .Height(66f);
    }

    private void SelectTab(NavTab target)
    {
        if (_activeTab.Value == target)
            return;

        _activeTab.Value = target;
        RefreshActivePage();
    }

    private void RefreshActivePage()
    {
        switch (_activeTab.Value)
        {
            case NavTab.Connection:
                _connectionPage.Refresh();
                break;
            case NavTab.Server:
                _serverPage.Refresh();
                break;
            case NavTab.Rooms:
                _roomListPage.Refresh();
                break;
            case NavTab.Players:
                _playerListPage.OnActivated();
                break;
            case NavTab.Chat:
                _chatPage.OnActivated();
                break;
            case NavTab.Settings:
                _settingsPage.SyncFromSettings();
                break;
        }
    }

    private void OnHideServerPageToggled(bool hide)
    {
        SetServerTabVisible(!hide);
    }

    private void SetServerTabVisible(bool visible)
    {
        _showServerTab.Value = visible;
        if (!visible && _activeTab.Value == NavTab.Server)
            SelectTab(NavTab.Connection);
    }

    private void OnMgcThemeChanged(ThemeManager.ThemeColors _)
    {
        _theme.Value = AndroidTheme.ResolveCurrent();
    }

    private void OnLanguageChanged(string _)
    {
        _connectionPage.Refresh();
        _serverPage.Refresh();
        _roomListPage.Refresh();
        _playerListPage.Refresh();
        _chatPage.Refresh();
    }

    private void OnConnectionStatusChanged()
    {
        StatusChanged?.Invoke();
    }

    private void OnTick()
    {
        float dt = Time.unscaledDeltaTime;

        if (_toastVisible.Value)
        {
            _toastRemaining -= dt;
            if (_toastRemaining <= 0f)
                _toastVisible.Value = false;
        }

        if (!IsVisible)
            return;

        ApplyCursorPhysicsState(true);
        _playerListPage.Tick(dt, _activeTab.Value == NavTab.Players);

        if (Input.GetKeyDown(KeyCode.Escape))
        {
            if (UiRoot.TryCloseActivePopup())
                return;

            if (_roomDialog.IsOpen)
                _roomDialog.Close();
            else
                SetVisible(false);
        }
    }

    private void ApplyCursorPhysicsState(bool blocked)
    {
        IGameManager gameManager = blocked ? _getGameManager?.Invoke() : null;
        GameObject cursor = gameManager != null ? gameManager.Cursor : null;
        Rigidbody2D cursorBody = cursor != null ? cursor.GetComponent<Rigidbody2D>() : null;

        if (_blockedCursorBody != null && _blockedCursorBody != cursorBody && !_blockedCursorBody.simulated)
            _blockedCursorBody.simulated = true;

        _blockedCursorBody = cursorBody;
        if (cursorBody != null && cursorBody.simulated)
            cursorBody.simulated = false;
    }

    private void ReleaseCursorPhysics()
    {
        if (_blockedCursorBody != null && !_blockedCursorBody.simulated)
            _blockedCursorBody.simulated = true;
        _blockedCursorBody = null;
    }

    private sealed class PanelDriver : MonoBehaviour
    {
        public Action Tick;
        public Action Destroyed;

        private void Update()
        {
            Tick?.Invoke();
        }

        private void OnDestroy()
        {
            Destroyed?.Invoke();
        }
    }
}
