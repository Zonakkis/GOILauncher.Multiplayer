using System;
using FluentUGUI;
using FluentUGUI.Core;
using FluentUGUI.Reactive;
using FluentUGUI.Theme;
using GOILauncher.Multiplayer.Localization;
using GOILauncher.Multiplayer.Unity;
using GOILauncher.Multiplayer.Unity.Player;
using MGC.Managers;
using MGC.ModSystem;
using UnityEngine;
using static FluentUGUI.UI;

namespace GOILauncher.Multiplayer.Android.UI;

/// <summary>
/// Android 游戏内底部居中旁观控制条：展示当前被旁观玩家，并提供上一个 / 下一个 / 退出旁观触控按钮。
/// 打开 MGC 主菜单或联机面板时自动隐藏，其余区域触控完全穿透。
/// </summary>
internal sealed class SpectatorHudOverlay : IDisposable
{
    private const int HudSortingOrder = 29600;

    private readonly Func<bool> _isPanelVisible;
    private readonly Signal<UiTheme> _theme = Signal.Of(AndroidTheme.ResolveCurrent());
    private readonly Signal<string> _targetText = Signal.Of(string.Empty);

    private IMultiplayerClient _client;
    private UiRoot _root;
    private GameObject _barRoot;
    private bool _themeSubscribed;
    private bool _languageSubscribed;

    public bool IsBound => _client != null;

    public SpectatorHudOverlay(Func<bool> isPanelVisible)
    {
        _isPanelVisible = isPanelVisible;
    }

    public void Bind(IMultiplayerClient client)
    {
        if (client == null || _client != null)
            throw new InvalidOperationException("SpectatorHudOverlay: Bind and Unbind must alternate.");

        EnsureCreated();

        _client = client;
        _client.SpectateStateChanged += Refresh;
        _client.PlayerListUpdated += Refresh;
        _client.Disconnected += OnDisconnected;
        Refresh();
    }

    public void Unbind()
    {
        if (_client == null)
            return;

        _client.SpectateStateChanged -= Refresh;
        _client.PlayerListUpdated -= Refresh;
        _client.Disconnected -= OnDisconnected;
        _client = null;

        if (_barRoot != null)
            _barRoot.SetActive(false);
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

        _root?.Dispose();
        _root = null;
        _barRoot = null;
    }

    private void EnsureCreated()
    {
        if (_root != null)
            return;

        _theme.Value = AndroidTheme.ResolveCurrent();

        _root = UiRoot.Create(
            BuildRoot(),
            new UiRootOptions
            {
                Name = "GOILauncher_SpectatorHud",
                SortingOrder = HudSortingOrder,
                ReferenceResolution = new Vector2(1920f, 1080f),
                MatchWidthOrHeight = 0.5f,
                Theme = _theme,
                Font = AndroidTheme.Font,
                DontDestroyOnLoad = false,
                EnsureEventSystem = true,
                AddGraphicRaycaster = true
            });

        HudDriver driver = _root.CanvasObject.AddComponent<HudDriver>();
        driver.Tick = UpdateVisibility;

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

    private UiNode BuildRoot()
    {
        return Stack(children:
        [
            Card(
                padding: Insets.Symmetric(18f, 12f),
                child: Row(spacing: 12f, crossAlign: CrossAxisAlign.Center, children:
                [
                    Button(L10n.Text("android.spectator.prev"), () => _client?.SwitchSpectateTarget(-1))
                        .FontSize(22)
                        .Radius(18f)
                        .Size(116f, 48f),

                    Label(_targetText)
                        .Size(24)
                        .Bold()
                        .Align(TextAnchor.MiddleCenter)
                        .Truncate()
                        .Flex(1),

                    Button(L10n.Text("android.spectator.next"), () => _client?.SwitchSpectateTarget(1))
                        .FontSize(22)
                        .Radius(18f)
                        .Size(116f, 48f),

                    Button(L10n.Text("android.spectator.exit"), () => _client?.StopSpectating())
                        .Bg(t => t.Danger)
                        .TextColor(t => t.TextOnAction)
                        .FontSize(22)
                        .Radius(18f)
                        .Size(134f, 48f),
                ]))
                .Name("SpectatorHudBar")
                .Bg(t => t.WindowBg)
                .Radius(24f)
                .RaycastTarget(true)
                .AnchorAlign(TextAnchor.LowerCenter, size: new Vector2(780f, 74f), offset: new Vector2(0f, 34f))
                .OnMounted(go =>
                {
                    _barRoot = go;
                    go.SetActive(false);
                }),
        ]).Fill();
    }

    private void OnDisconnected(string reason)
    {
        Refresh();
    }

    private void Refresh()
    {
        if (_client != null && _client.IsSpectating && _client.SpectatingPlayerId.HasValue)
        {
            int targetId = _client.SpectatingPlayerId.Value;
            string targetName = _client.TryGetPlayer(targetId, out PlayerView target)
                && !string.IsNullOrEmpty(target.Name)
                && target.Name.Trim().Length > 0
                ? target.Name
                : L10n.Format("player.fallback_name", targetId);
            _targetText.Value = L10n.Format("spectator.watching", targetName);
        }

        UpdateVisibility();
    }

    private void UpdateVisibility()
    {
        if (_barRoot == null)
            return;

        bool visible = _client != null
            && _client.IsConnected
            && _client.IsSpectating
            && !ModActionGate.IsMenuOpen
            && (_isPanelVisible == null || !_isPanelVisible());

        if (_barRoot.activeSelf != visible)
            _barRoot.SetActive(visible);
    }

    private void OnMgcThemeChanged(ThemeManager.ThemeColors _)
    {
        _theme.Value = AndroidTheme.ResolveCurrent();
    }

    private void OnLanguageChanged(string _)
    {
        Refresh();
    }

    private sealed class HudDriver : MonoBehaviour
    {
        public Action Tick;

        private void Update()
        {
            Tick?.Invoke();
        }
    }
}
