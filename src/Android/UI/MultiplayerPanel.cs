using System;
using System.Collections.Generic;
using GOILauncher.Multiplayer.Android.Config;
using GOILauncher.Multiplayer.Android.UI.Pages;
using GOILauncher.Multiplayer.Unity;
using MGC.Managers;
using MGC.UI;
using MGC.UI.Controls;
using UnityEngine;
using UnityEngine.UI;

namespace GOILauncher.Multiplayer.Android.UI;

/// <summary>
/// MGC 风格独立联机浮窗：无描边磨砂圆角主窗体，内置左侧胶囊导航 + 右侧内容区 + 居中模态弹窗，
/// 实时跟随 <see cref="ThemeManager"/> 主题变化。
/// </summary>
internal sealed class MultiplayerPanel : IDisposable
{
    private const int PanelSortingOrder = 31500;
    private const float ToastDurationSeconds = 3f;

    private readonly Func<IGameManager> _getGameManager;
    private readonly List<NavEntry> _pages = new List<NavEntry>();

    private readonly RoomModalDialog _roomDialog;
    private readonly ConnectionPage _connectionPage;
    private readonly RoomListPage _roomListPage;
    private readonly PlayerListPage _playerListPage;
    private readonly ChatPage _chatPage;

    private IMultiplayerClient _client;
    private GameObject _canvasRoot;
    private GameObject _panelOverlayRoot;
    private Image _backdropImage;
    private RoundedRect _windowBg;
    private RoundedRect _closeBtnBg;
    private Text _titleText;
    private Text _headerStatusText;
    private Text _closeBtnLabel;
    private Transform _navContainer;
    private Transform _pageContainer;
    private RoundedRect _toastBg;
    private Text _toastText;
    private float _toastRemaining;

    private int _activePageIndex = -1;
    private Rigidbody2D _blockedCursorBody;
    private bool _themeSubscribed;

    public bool IsVisible => _panelOverlayRoot != null && _panelOverlayRoot.activeSelf;

    public bool IsBound => _client != null;

    public event Action StatusChanged;

    public MultiplayerPanel(string logCategory, MultiplayerSettings settings, Func<IGameManager> getGameManager)
    {
        _getGameManager = getGameManager;

        _roomDialog = new RoomModalDialog(ShowToast);
        _connectionPage = new ConnectionPage(
            logCategory,
            settings,
            ShowToast,
            OnConnectionStatusChanged);
        _roomListPage = new RoomListPage(_roomDialog, ShowToast);
        _playerListPage = new PlayerListPage(ShowToast, () => SetVisible(false));
        _chatPage = new ChatPage(ShowToast);
    }

    public void EnsureCreated()
    {
        if (_canvasRoot != null)
            return;

        MgcPalette theme = AndroidTheme.Current;

        _canvasRoot = new GameObject("GOILauncher_MultiplayerPanel");
        Canvas canvas = _canvasRoot.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = PanelSortingOrder;

        CanvasScaler scaler = _canvasRoot.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        _canvasRoot.AddComponent<GraphicRaycaster>();

        PanelDriver driver = _canvasRoot.AddComponent<PanelDriver>();
        driver.Tick = OnTick;
        driver.Destroyed = ReleaseCursorPhysics;

        // 浮窗层根容器：遮罩与主窗体作为兄弟节点（而非父子），避免点击窗体空白处把事件冒泡到遮罩 Button 误关面板。
        _panelOverlayRoot = MobileUiKit.CreateNode("OverlayRoot", _canvasRoot.transform);
        MobileUiKit.Stretch(_panelOverlayRoot);

        GameObject backdrop = MobileUiKit.CreateFlatPanel("Backdrop", _panelOverlayRoot.transform, theme.Backdrop, raycastTarget: true);
        _backdropImage = backdrop.GetComponent<Image>();
        MobileUiKit.Stretch(backdrop);
        Button backdropBtn = backdrop.AddComponent<Button>();
        backdropBtn.transition = Selectable.Transition.None;
        backdropBtn.onClick.AddListener(() =>
        {
            if (!_roomDialog.IsOpen)
                SetVisible(false);
        });

        // 居中磨砂圆角主面板（左侧导航内置在面板内，无多余描边）
        _windowBg = MobileUiKit.CreateRoundedPanel("Window", _panelOverlayRoot.transform, theme.WindowBg,
            radius: 26f, strokeWidth: 0f, strokeColor: null, raycastTarget: true);
        GameObject window = _windowBg.gameObject;
        RectTransform windowRt = window.GetComponent<RectTransform>();
        windowRt.anchorMin = new Vector2(0.09f, 0.08f);
        windowRt.anchorMax = new Vector2(0.91f, 0.92f);
        windowRt.pivot = new Vector2(0.5f, 0.5f);
        windowRt.offsetMin = Vector2.zero;
        windowRt.offsetMax = Vector2.zero;

        MobileUiKit.AddVerticalLayout(window, spacing: 14f, padLeft: 28, padRight: 28, padTop: 22, padBottom: 22, forceExpandHeight: false);

        BuildHeader(window.transform, theme);
        BuildBody(window.transform);

        // 注册侧边栏导航页面
        RegisterPage(_connectionPage);
        RegisterPage(_roomListPage);
        RegisterPage(_playerListPage);
        RegisterPage(_chatPage);
        SelectPage(0);

        // 居中模态弹窗（作为兄弟层盖在主窗体之上）
        _roomDialog.CreateContent(_panelOverlayRoot.transform);

        // 画布内 Toast
        BuildToast(_canvasRoot.transform, theme);

        _panelOverlayRoot.SetActive(false);

        if (!_themeSubscribed)
        {
            ThemeManager.OnThemeChanged += OnMgcThemeChanged;
            _themeSubscribed = true;
        }

        ApplyTheme(theme);
    }

    public void Bind(IMultiplayerClient client)
    {
        if (client == null || _client != null)
            throw new InvalidOperationException("MultiplayerPanel: Bind and Unbind must alternate.");

        _client = client;
        BindChildren(client);
        RefreshHeader();
    }

    public void Unbind()
    {
        if (_client == null)
            return;

        _client = null;
        UnbindChildren();

        SetVisible(false);
        RefreshHeader();
    }

    public void SyncInputsFromSettings()
    {
        _connectionPage.SyncInputsFromSettings();
    }

    public string FormatStatusSummary()
    {
        return _connectionPage.FormatHeaderSummary();
    }

    public void Toggle()
    {
        SetVisible(!IsVisible);
    }

    public void SetVisible(bool visible)
    {
        if (visible)
            EnsureCreated();

        if (_panelOverlayRoot == null)
            return;

        if (!visible)
            _roomDialog.Close();

        _panelOverlayRoot.SetActive(visible);
        if (visible)
        {
            _panelOverlayRoot.transform.SetAsLastSibling();
            if (_toastBg != null)
                _toastBg.transform.SetAsLastSibling();

            ApplyTheme(AndroidTheme.Current);
            if (_activePageIndex >= 0 && _activePageIndex < _pages.Count)
                _pages[_activePageIndex].Page.Refresh();
        }

        ApplyCursorPhysicsState(visible);
    }

    public void Dispose()
    {
        if (_themeSubscribed)
        {
            ThemeManager.OnThemeChanged -= OnMgcThemeChanged;
            _themeSubscribed = false;
        }

        Unbind();
        ReleaseCursorPhysics();

        if (_canvasRoot != null)
        {
            _canvasRoot.SetActive(false);
            UnityEngine.Object.Destroy(_canvasRoot);
            _canvasRoot = null;
        }

        _panelOverlayRoot = null;
        _backdropImage = null;
        _windowBg = null;
        _closeBtnBg = null;
        _titleText = null;
        _headerStatusText = null;
        _closeBtnLabel = null;
        _navContainer = null;
        _pageContainer = null;
        _toastBg = null;
        _toastText = null;
        _pages.Clear();
        _activePageIndex = -1;
    }

    public void ShowToast(string message)
    {
        if (string.IsNullOrEmpty(message))
            return;

        if (IsVisible && _toastBg != null && _toastText != null)
        {
            _toastText.text = message;
            _toastBg.gameObject.SetActive(true);
            _toastBg.transform.SetAsLastSibling();
            _toastRemaining = ToastDurationSeconds;
            return;
        }

        ToastStack.Show(message, ToastDurationSeconds);
    }

    private void BuildHeader(Transform windowRoot, MgcPalette theme)
    {
        GameObject header = MobileUiKit.CreateNode("Header", windowRoot);
        MobileUiKit.AddHorizontalLayout(header, spacing: 18f, forceExpandHeight: false, childAlignment: TextAnchor.MiddleLeft);
        MobileUiKit.SetLayout(header, minHeight: 56f, preferredHeight: 56f, flexibleHeight: 0f);

        _titleText = MobileUiKit.CreateText("Title", header.transform, "多人联机", 34, theme.TextPrimary, TextAnchor.MiddleLeft, FontStyle.Bold);
        MobileUiKit.SetLayout(_titleText.gameObject, minWidth: 160f, preferredWidth: 170f, flexibleWidth: 0f, minHeight: 52f, preferredHeight: 52f, flexibleHeight: 0f);

        _headerStatusText = MobileUiKit.CreateText("StatusSummary", header.transform, "● 未连接", 24, theme.TextSecondary, TextAnchor.MiddleLeft);
        MobileUiKit.SetLayout(_headerStatusText.gameObject, flexibleWidth: 1f, minHeight: 48f, preferredHeight: 48f, flexibleHeight: 0f);

        MobileUiKit.CreateRoundedButton("CloseButton", header.transform, "关闭", theme.ButtonIdleBg,
            () => SetVisible(false), out _closeBtnBg, out _closeBtnLabel,
            fontSize: 24, width: 120f, height: 50f, radius: 25f, textColor: theme.TextPrimary);
    }

    private void BuildBody(Transform windowRoot)
    {
        GameObject body = MobileUiKit.CreateNode("Body", windowRoot);
        MobileUiKit.AddHorizontalLayout(body, spacing: 24f, forceExpandHeight: true);
        MobileUiKit.SetLayout(body, minHeight: 200f, flexibleWidth: 1f, flexibleHeight: 1f);

        // 内置左侧导航列（无边框，直接放 MGC 风格胶囊按钮）
        GameObject sidebar = MobileUiKit.CreateNode("Sidebar", body.transform);
        MobileUiKit.AddVerticalLayout(sidebar, spacing: 14f, padTop: 6);
        MobileUiKit.SetLayout(sidebar, minWidth: 224f, preferredWidth: 224f, flexibleWidth: 0f, flexibleHeight: 1f);
        _navContainer = sidebar.transform;

        // 右侧页面承载区（无边框）
        GameObject contentHost = MobileUiKit.CreateNode("PageContainer", body.transform);
        MobileUiKit.SetLayout(contentHost, minHeight: 200f, flexibleWidth: 1f, flexibleHeight: 1f);
        _pageContainer = contentHost.transform;
    }

    private void BuildToast(Transform canvasRoot, MgcPalette theme)
    {
        _toastBg = MobileUiKit.CreateRoundedPanel("PanelToast", canvasRoot, theme.ToastBg,
            radius: 26f, strokeWidth: 0f, strokeColor: null, raycastTarget: false);
        RectTransform rt = _toastBg.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0f);
        rt.anchorMax = new Vector2(0.5f, 0f);
        rt.pivot = new Vector2(0.5f, 0f);
        rt.anchoredPosition = new Vector2(0f, 36f);
        rt.sizeDelta = new Vector2(720f, 60f);

        _toastText = MobileUiKit.CreateText("ToastText", _toastBg.transform, string.Empty, 25, theme.ToastText, TextAnchor.MiddleCenter);
        MobileUiKit.Stretch(_toastText.gameObject, 24f, 6f, 24f, 6f);

        _toastBg.gameObject.SetActive(false);
    }

    private void RegisterPage(IAndroidPage page)
    {
        MgcPalette theme = AndroidTheme.Current;
        int index = _pages.Count;
        page.CreateContent(_pageContainer);
        page.SetActive(false);

        Button navButton = MobileUiKit.CreateRoundedButton(
            "Nav_" + page.Title,
            _navContainer,
            page.Title,
            theme.NavIdleBg,
            () => SelectPage(index),
            out RoundedRect navBg,
            out Text navLabel,
            fontSize: 26,
            height: 66f,
            radius: 33f,
            textColor: theme.TextNavIdle);

        _pages.Add(new NavEntry
        {
            Page = page,
            Button = navButton,
            Background = navBg,
            Label = navLabel
        });
    }

    private void SelectPage(int index)
    {
        if (index < 0 || index >= _pages.Count || index == _activePageIndex)
            return;

        _activePageIndex = index;
        RefreshNavStyles(AndroidTheme.Current);
    }

    private void RefreshNavStyles(MgcPalette theme)
    {
        for (int i = 0; i < _pages.Count; i++)
        {
            bool active = i == _activePageIndex;
            NavEntry entry = _pages[i];
            entry.Page.SetActive(active);
            entry.Background.SetFill(active ? theme.Highlight : theme.NavIdleBg);
            entry.Label.color = active ? theme.TextOnHighlight : theme.TextNavIdle;
            entry.Label.fontStyle = active ? FontStyle.Bold : FontStyle.Normal;
        }
    }

    private void OnMgcThemeChanged(ThemeManager.ThemeColors _)
    {
        ApplyTheme(AndroidTheme.Current);
    }

    private void ApplyTheme(MgcPalette theme)
    {
        if (_canvasRoot == null)
            return;

        _backdropImage.color = theme.Backdrop;
        _windowBg.SetFill(theme.WindowBg);
        _titleText.color = theme.TextPrimary;

        _closeBtnBg.SetFill(theme.ButtonIdleBg);
        _closeBtnLabel.color = theme.TextPrimary;

        if (_toastBg != null)
        {
            _toastBg.SetFill(theme.ToastBg);
            _toastText.color = theme.ToastText;
        }

        RefreshNavStyles(theme);
        for (int i = 0; i < _pages.Count; i++)
            _pages[i].Page.ApplyTheme(theme);

        _roomDialog.ApplyTheme(theme);
        RefreshHeader();
    }

    private void BindChildren(IMultiplayerClient client)
    {
        _roomDialog.Bind(client);
        _connectionPage.Bind(client);
        _roomListPage.Bind(client);
        _playerListPage.Bind(client);
        _chatPage.Bind(client);
    }

    private void UnbindChildren()
    {
        _roomDialog.Unbind();
        _connectionPage.Unbind();
        _roomListPage.Unbind();
        _playerListPage.Unbind();
        _chatPage.Unbind();
    }

    private void OnConnectionStatusChanged()
    {
        RefreshHeader();
        StatusChanged?.Invoke();
    }

    private void RefreshHeader()
    {
        if (_headerStatusText == null)
            return;

        MgcPalette theme = AndroidTheme.Current;
        _headerStatusText.text = "● " + _connectionPage.FormatHeaderSummary();
        _headerStatusText.color = _connectionPage.ResolveHeaderSummaryColor(theme);
    }

    private void OnTick()
    {
        if (_toastBg != null && _toastBg.gameObject.activeSelf)
        {
            _toastRemaining -= Time.unscaledDeltaTime;
            if (_toastRemaining <= 0f)
                _toastBg.gameObject.SetActive(false);
        }

        if (IsVisible)
        {
            ApplyCursorPhysicsState(true);
            _playerListPage.Tick(Time.unscaledDeltaTime);

            if (Input.GetKeyDown(KeyCode.Escape))
            {
                if (_roomDialog.IsOpen)
                    _roomDialog.Close();
                else
                    SetVisible(false);
            }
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

    private sealed class NavEntry
    {
        public IAndroidPage Page;
        public Button Button;
        public RoundedRect Background;
        public Text Label;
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
