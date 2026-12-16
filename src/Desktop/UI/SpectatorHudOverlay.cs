using System;
using FluentUGUI;
using FluentUGUI.Core;
using FluentUGUI.Reactive;
using FluentUGUI.Theme;
using GOILauncher.Multiplayer.Localization;
using GOILauncher.Multiplayer.Unity;
using GOILauncher.Multiplayer.Unity.Player;
using UnityEngine;
using static FluentUGUI.UI;

namespace GOILauncher.Multiplayer.UI;

/// <summary>
/// 桌面端旁观 HUD（屏幕底部居中）：显示当前被旁观玩家与切换/退出快捷键提示。
/// 全程不拦截鼠标事件，不干扰视野。
/// </summary>
internal sealed class SpectatorHudOverlay : IDisposable
{
    private const int HudSortingOrder = 30150;

    private readonly ISignal<UiTheme> _theme;
    private readonly Signal<string> _targetText = Signal.Of(string.Empty);

    private IMultiplayerClient _client;
    private UiRoot _root;
    private bool _disposed;

    public bool IsVisible => _root != null && _root.IsVisible;

    public SpectatorHudOverlay(ISignal<UiTheme> theme)
    {
        _theme = theme ?? throw new ArgumentNullException(nameof(theme));
        L10n.LanguageChanged += OnLanguageChanged;
    }

    public void Bind(IMultiplayerClient client)
    {
        if (client == null || _client != null)
            throw new InvalidOperationException("SpectatorHudOverlay: Bind and Unbind must alternate.");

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
        _root?.SetVisible(false);
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        L10n.LanguageChanged -= OnLanguageChanged;
        Unbind();
        _root?.Dispose();
        _root = null;
    }

    private void EnsureCreated()
    {
        if (_root != null || _disposed)
            return;

        _root = UiRoot.Create(
            BuildRoot(),
            new UiRootOptions
            {
                Name = "GOILauncher_SpectatorHud",
                SortingOrder = HudSortingOrder,
                ReferenceResolution = new Vector2(1920f, 1080f),
                MatchWidthOrHeight = 0.5f,
                Theme = _theme,
                DontDestroyOnLoad = true,
                EnsureEventSystem = false,
                AddGraphicRaycaster = false
            });

        _root.SetVisible(false);
    }

    private UiNode BuildRoot()
    {
        return Stack(children:
        [
            Card(
                padding: Insets.Symmetric(20f, 10f),
                child: Row(spacing: 20f, crossAlign: CrossAxisAlign.Center, children:
                [
                    Label(_targetText)
                        .Bold()
                        .Color(t => t.Primary)
                        .Truncate()
                        .Flex(1),

                    Label(L10n.Text("spectator.desktop_hint"))
                        .Small()
                        .Secondary()
                        .Align(TextAnchor.MiddleRight),
                ]))
                .Name("SpectatorHudBar")
                .Bg(t => t.WindowBg)
                .Radius(t => CornerRadius.All(t.RadiusCard))
                .Border(1f)
                .AnchorAlign(TextAnchor.LowerCenter, size: new Vector2(560f, 44f), offset: new Vector2(0f, 28f)),
        ]).Fill();
    }

    private void OnDisconnected(string reason)
    {
        Refresh();
    }

    private void OnLanguageChanged(string _)
    {
        Refresh();
    }

    private void Refresh()
    {
        if (_disposed)
            return;

        if (_client == null || !_client.IsSpectating || !_client.SpectatingPlayerId.HasValue)
        {
            _root?.SetVisible(false);
            return;
        }

        EnsureCreated();

        int targetId = _client.SpectatingPlayerId.Value;
        string targetName = _client.TryGetPlayer(targetId, out PlayerView target) && !string.IsNullOrWhiteSpace(target.Name)
            ? target.Name
            : L10n.Format("player.fallback_name", targetId);

        _targetText.Value = L10n.Format("spectator.watching", targetName);
        _root.SetVisible(true);
    }
}
