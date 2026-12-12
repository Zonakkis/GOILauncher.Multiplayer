using System;
using FluentUGUI;
using FluentUGUI.Core;
using FluentUGUI.Reactive;
using FluentUGUI.Theme;
using GOILauncher.Multiplayer.UI.Config;
using GOILauncher.Multiplayer.UI.Pages;
using GOILauncher.Multiplayer.Unity;
using GOILauncher.Multiplayer.Updating;
using UnityEngine;
using static FluentUGUI.UI;

namespace GOILauncher.Multiplayer.UI;

/// <summary>
/// 桌面端联机主浮窗（按 F2 开关）：居中圆角面板 + 左侧导航栏 + 客户端/服务端/设置/关于页 + 居中房间模态弹窗 + 底部 Toast。
/// </summary>
internal sealed class MultiplayerOverlay : IDisposable
{
    private const int OverlaySortingOrder = 30500;
    private const float ToastDurationSeconds = 2.8f;

    private enum NavTab
    {
        Client,
        Server,
        Settings,
        About
    }

    private readonly Signal<UiTheme> _theme;
    private readonly DesktopUpdateService _updateService;
    private readonly Signal<NavTab> _activeTab = Signal.Of(NavTab.Client);
    private readonly Signal<bool> _loaded = Signal.Of(false);
    private readonly Signal<bool> _showServerTab = Signal.Of(!MultiplayerSettings.DefaultHideServerPage);
    private readonly Signal<string> _toastMessage = Signal.Of(string.Empty);
    private readonly Signal<bool> _toastVisible = Signal.Of(false);

    private readonly RoomDialogOverlay _roomDialog;
    private readonly ClientPage _clientPage;
    private readonly ServerPage _serverPage;
    private readonly SettingsPage _settingsPage;
    private readonly AboutPage _aboutPage;

    private UiRoot _root;
    private float _toastRemaining;
    private bool _disposed;

    public bool IsVisible => _root != null && _root.IsVisible;

    public bool BlocksGameplayShortcuts => IsVisible || _roomDialog.BlocksGameplayShortcuts;

    public event Action<bool> LoadToggled
    {
        add => _settingsPage.LoadToggled += value;
        remove => _settingsPage.LoadToggled -= value;
    }

    public event Action<bool> HideServerPageToggled
    {
        add => _settingsPage.HideServerPageToggled += value;
        remove => _settingsPage.HideServerPageToggled -= value;
    }

    public event Action<bool> VisibilityChanged;

    public MultiplayerOverlay(MultiplayerSettings settings, DesktopUpdateService updateService, Signal<UiTheme> theme)
    {
        _updateService = updateService ?? throw new ArgumentNullException(nameof(updateService));
        _theme = theme ?? throw new ArgumentNullException(nameof(theme));
        _roomDialog = new RoomDialogOverlay();
        _clientPage = new ClientPage(settings, ShowToast, _roomDialog, _theme);
        _serverPage = new ServerPage(settings, ShowToast, _theme);
        _settingsPage = new SettingsPage(settings, _theme);
        _aboutPage = new AboutPage(updateService, _theme, ShowToast);
        _showServerTab.Value = !settings.HideServerPage;
    }

    public static UiTheme ResolveTheme(UiThemeMode mode) =>
        mode == UiThemeMode.Dark ? UiTheme.DarkFrosted : UiTheme.LightFrosted;

    public void EnsureCreated()
    {
        if (_root != null || _disposed)
            return;

        _root = UiRoot.Create(
            BuildRoot(),
            new UiRootOptions
            {
                Name = "GOILauncher_MultiplayerOverlay",
                SortingOrder = OverlaySortingOrder,
                ReferenceResolution = new Vector2(1920f, 1080f),
                MatchWidthOrHeight = 0.5f,
                Theme = _theme,
                DontDestroyOnLoad = true,
                EnsureEventSystem = true
            });

        OverlayTicker ticker = _root.CanvasObject.AddComponent<OverlayTicker>();
        ticker.Tick = OnTick;

        _root.SetVisible(false);
    }

    public void Bind(IMultiplayerClient client, IMultiplayerServer server)
    {
        _roomDialog.Bind(client);
        _clientPage.Bind(client);
        _serverPage.Bind(server);
    }

    public void Unbind()
    {
        _roomDialog.Unbind();
        _clientPage.Unbind();
        _serverPage.Unbind();
    }

    public void SetVisible(bool visible)
    {
        if (_disposed)
            return;

        if (visible)
        {
            EnsureCreated();
            if (_root.IsVisible)
                return;

            _settingsPage.RefreshFromSettings();
            _clientPage.OnVisibilityChanged(true);
            _serverPage.OnVisibilityChanged(true);
            _root.SetVisible(true);
            VisibilityChanged?.Invoke(true);
            return;
        }

        if (_root == null || !_root.IsVisible)
            return;

        _roomDialog.Close();
        _clientPage.OnVisibilityChanged(false);
        _serverPage.OnVisibilityChanged(false);
        _root.SetVisible(false);
        VisibilityChanged?.Invoke(false);
    }

    public void SetLoaded(bool loaded)
    {
        _loaded.Value = loaded;
        _settingsPage.SetLoaded(loaded);
    }

    public void SetServerPageVisible(bool visible)
    {
        _showServerTab.Value = visible;
        if (!visible && _activeTab.Value == NavTab.Server)
            SwitchTab(NavTab.Client);
    }

    public void ShowToast(string message)
    {
        if (string.IsNullOrEmpty(message))
            return;

        _toastMessage.Value = message;
        _toastVisible.Value = true;
        _toastRemaining = ToastDurationSeconds;
    }

    /// <summary>处理主浮窗及内置弹窗快捷键，返回本帧是否消费了 Esc 键。</summary>
    public bool HandleKeyboard()
    {
        if (!IsVisible)
            return false;

        if (Input.GetKeyDown(KeyCode.Escape) && UiRoot.TryCloseActivePopup())
            return true;

        if (_roomDialog.IsOpen)
        {
            bool pressedEsc = Input.GetKeyDown(KeyCode.Escape);
            _roomDialog.HandleKeyboard();
            return pressedEsc;
        }

        if (Input.GetKeyDown(KeyCode.Escape))
        {
            if (!UiRoot.IsTextInputFocused)
                SetVisible(false);
            return true;
        }

        return false;
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _root?.Dispose();
        _root = null;
    }

    private UiNode BuildRoot()
    {
        return Stack(children:
        [
            // 背景遮罩：点击空白处关闭主浮窗（模态弹窗打开时由弹窗层接管）。
            Panel()
                .Name("Backdrop")
                .Bg(t => t.Backdrop)
                .OnClick(() =>
                {
                    if (!_roomDialog.IsOpen)
                        SetVisible(false);
                })
                .Fill(),

            // 居中圆角主窗体：整数尺寸居中，避免半像素坐标导致字体发糊。
            Card(child: Row(spacing: 0f, children:
            [
                BuildSidebar(),
                Divider(1f, LayoutAxis.Vertical),
                BuildContentArea(),
            ]))
            .Name("MainWindow")
            .Bg(t => t.WindowBg)
            .Radius(t => CornerRadius.All(t.RadiusWindow))
            .Border(1f)
            .RaycastTarget(true)
            .AnchorAlign(TextAnchor.MiddleCenter, size: new Vector2(1180f, 740f)),

            // 居中房间模态弹窗（位于主窗体之上、Toast 之下）
            _roomDialog.Build(_theme),

            // 底部居中胶囊 Toast
            Card(
                padding: Insets.Symmetric(20f, 10f),
                child: Label(_toastMessage)
                    .Color(t => t.ToastText)
                    .Align(TextAnchor.MiddleCenter))
            .Name("Toast")
            .Bg(t => t.ToastBg)
            .Radius(t => CornerRadius.All(t.RadiusPill))
            .Border(1f)
            .FitContent()
            .AnchorAlign(TextAnchor.LowerCenter, offset: new Vector2(0f, 36f))
            .Visible(_toastVisible),
        ]).Fill();
    }

    private UiNode BuildSidebar()
    {
        Computed<string> statusText = _loaded.Select(v => v ? "模块已加载" : "模块未加载");
        Computed<Color> statusDotColor = Signal.Combine(_loaded, _theme, (v, t) => v ? t.StatusSuccess : t.TextMuted);

        return Card(
            padding: Insets.LTRB(16f, 22f, 16f, 18f),
            child: Column(spacing: 10f, children:
            [
                Label("GOI 联机").Title(),
                Row(spacing: 8f, crossAlign: CrossAxisAlign.Center, children:
                [
                    Card().Bg(statusDotColor).Radius(4f).Size(8f, 8f),
                    Label(statusText).Small().Secondary(),
                ]),
                Gap(8f),
                Divider(),
                Gap(4f),
                BuildNavButton(NavTab.Client, "客户端"),
                BuildNavButton(NavTab.Server, "服务端").Visible(_showServerTab),
                BuildNavButton(NavTab.Settings, "设置"),
                BuildNavButton(NavTab.About, "关于", _updateService.HasUpdateAttention),
                Spacer(),
                Divider(),
                Gap(4f),
                Label("F2 开关 · Esc 关闭")
                    .Small()
                    .Muted()
                    .Align(TextAnchor.MiddleCenter),
            ]))
            .Name("Sidebar")
            .Bg(t => t.SidebarBg)
            .Radius(t => CornerRadius.Left(t.RadiusWindow))
            .Width(220f);
    }

    private UiNode BuildNavButton(NavTab tab, string label, ISignal<bool> badgeVisible = null)
    {
        Computed<Color> bg = Signal.Combine(_activeTab, _theme, (active, t) =>
            active == tab ? t.Primary : t.NavIdleBg);
        Computed<Color> fg = Signal.Combine(_activeTab, _theme, (active, t) =>
            active == tab ? t.TextOnPrimary : t.TextSecondary);

        if (badgeVisible == null)
        {
            return Button(label, () => SwitchTab(tab))
                .Name("Nav_" + tab)
                .Bg(bg)
                .TextColor(fg)
                .Radius(10f)
                .LabelAlign(TextAnchor.MiddleLeft)
                .Padding(Insets.Symmetric(14f, 6f))
                .Height(40f);
        }

        Computed<Color> dotColor = Signal.Combine(_activeTab, _theme, (active, t) =>
            active == tab ? t.TextOnPrimary : t.StatusWarning);

        return Button(
                Row(spacing: 8f, crossAlign: CrossAxisAlign.Center, children:
                [
                    Label(label).Color(fg).Flex(1),
                    Card().Bg(dotColor).Radius(4f).Size(8f, 8f).Visible(Val<bool>.From(badgeVisible)),
                ]),
                () => SwitchTab(tab))
            .Name("Nav_" + tab)
            .Bg(bg)
            .Radius(10f)
            .Padding(Insets.Symmetric(14f, 6f))
            .Height(40f);
    }

    private UiNode BuildContentArea()
    {
        Computed<string> pageTitle = _activeTab.Select(tab => tab switch
        {
            NavTab.Client => "客户端",
            NavTab.Server => "服务端",
            NavTab.Settings => "设置",
            _ => "关于"
        });

        return Column(
            spacing: 16f,
            padding: Insets.LTRB(26f, 22f, 26f, 20f),
            children:
            [
                Row(spacing: 12f, crossAlign: CrossAxisAlign.Center, children:
                [
                    Label(pageTitle).Title().Flex(1),
                    Button("关闭", () => SetVisible(false))
                        .Ghost()
                        .Radius(8f)
                        .Size(64f, 34f),
                ]),
                Divider(),
                Stack(children:
                [
                    Show(_activeTab.Select(t => t == NavTab.Client), () => _clientPage.Build()),
                    Show(_activeTab.Select(t => t == NavTab.Server), () => _serverPage.Build()),
                    Show(_activeTab.Select(t => t == NavTab.Settings), () => _settingsPage.Build()),
                    Show(_activeTab.Select(t => t == NavTab.About), () => _aboutPage.Build()),
                ]).Flex(1),
            ]).Flex(1);
    }

    private void SwitchTab(NavTab target)
    {
        if (_activeTab.Value == target)
            return;

        if (_activeTab.Value == NavTab.Client)
            _clientPage.OnVisibilityChanged(false);

        _activeTab.Value = target;

        if (target == NavTab.Settings)
            _settingsPage.RefreshFromSettings();
        else if (target == NavTab.Client)
            _clientPage.OnVisibilityChanged(true);
        else if (target == NavTab.Server)
            _serverPage.OnVisibilityChanged(true);
    }

    private void OnTick(float deltaTime)
    {
        if (!_toastVisible.Value)
            return;

        _toastRemaining -= deltaTime;
        if (_toastRemaining <= 0f)
            _toastVisible.Value = false;
    }

    private sealed class OverlayTicker : MonoBehaviour
    {
        public Action<float> Tick;

        private void Update()
        {
            Tick?.Invoke(Time.unscaledDeltaTime);
        }
    }
}
