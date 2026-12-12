using System;
using FluentUGUI;
using FluentUGUI.Core;
using FluentUGUI.Reactive;
using FluentUGUI.Theme;
using GOILauncher.Multiplayer.UI.Config;
using static FluentUGUI.UI;

namespace GOILauncher.Multiplayer.UI.Pages;

/// <summary>
/// 设置页：仅保留「常规」设置项（联机总开关、隐藏服务端页面、自动检查更新、界面主题）。
/// 客户端与服务端参数由对应页面自动保存。
/// </summary>
internal sealed class SettingsPage
{
    private static readonly UiTheme[] ThemeOptions =
    [
        UiTheme.LightFrosted,
        UiTheme.DarkFrosted
    ];

    private readonly MultiplayerSettings _settings;
    private readonly Signal<UiTheme> _theme;

    private readonly Signal<bool> _loaded = Signal.Of(false);
    private readonly Signal<bool> _hideServerPage = Signal.Of(MultiplayerSettings.DefaultHideServerPage);
    private readonly Signal<bool> _autoCheckUpdates = Signal.Of(MultiplayerSettings.DefaultAutoCheckUpdates);

    /// <summary>玩家点击联机总开关。真值在宿主，这里只发出意图。</summary>
    public event Action<bool> LoadToggled;

    /// <summary>玩家切换“隐藏服务端页面”。已落盘，由宿主应用到导航栏。</summary>
    public event Action<bool> HideServerPageToggled;

    public SettingsPage(MultiplayerSettings settings, Signal<UiTheme> theme)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _theme = theme ?? throw new ArgumentNullException(nameof(theme));
        RefreshFromSettings();
    }

    public void SetLoaded(bool loaded)
    {
        _loaded.Value = loaded;
    }

    public void RefreshFromSettings()
    {
        _hideServerPage.Value = _settings.HideServerPage;
        _autoCheckUpdates.Value = _settings.AutoCheckUpdates;
        _theme.Value = MultiplayerOverlay.ResolveTheme(_settings.Theme);
    }

    public UiNode Build()
    {
        return FluentUGUI.UI.ScrollView(spacing: 20f, padding: Insets.LTRB(0f, 2f, 2f, 10f), children:
        [
            BuildSection(
                header: Label("常规").Heading(),
                card: Card(
                    padding: Insets.Symmetric(20f, 16f),
                    child: Column(spacing: 14f, children:
                    [
                        BuildToggleRow(
                            title: "启用联机",
                            subtitle: "",
                            toggle: Toggle(Val<bool>.From(_loaded), OnLoadToggleClicked)),
                        Divider(),
                        BuildToggleRow(
                            title: "隐藏服务端页面",
                            subtitle: "",
                            toggle: Toggle(Val<bool>.From(_hideServerPage), OnHideServerPageClicked)),
                        Divider(),
                        BuildToggleRow(
                            title: "自动检查更新",
                            subtitle: "首次打开联机面板时自动检查新版本",
                            toggle: Toggle(Val<bool>.From(_autoCheckUpdates), OnAutoCheckUpdatesClicked)),
                        Divider(),
                        BuildSettingRow(
                            title: "界面主题",
                            subtitle: "",
                            control: Dropdown(
                                Val<UiTheme>.From(_theme),
                                ThemeOptions,
                                OnThemeSelected,
                                labelSelector: t => t.IsLight ? "浅色" : "深色")
                                .Width(148f)),
                    ])).Border(1f)),
        ]).Fill();
    }

    private static UiNode BuildSection(UiNode header, UiNode card)
    {
        return Column(spacing: 8f, children:
        [
            Row(padding: Insets.H(4f), children: [header]),
            card,
        ]);
    }

    private static UiNode BuildToggleRow(string title, string subtitle, UiNode toggle) =>
        BuildSettingRow(title, subtitle, toggle);

    private static UiNode BuildSettingRow(string title, string subtitle, UiNode control)
    {
        UiNode textNode = string.IsNullOrWhiteSpace(subtitle)
            ? Label(title).Bold().Flex(1)
            : Column(spacing: 4f, children:
            [
                Label(title).Bold(),
                Label(subtitle).Small().Secondary().Wrap(),
            ]).Flex(1);

        return Row(spacing: 16f, crossAlign: CrossAxisAlign.Center, children:
        [
            textNode,
            control,
        ]);
    }

    private void OnLoadToggleClicked(bool requestedLoad)
    {
        LoadToggled?.Invoke(requestedLoad);
    }

    private void OnHideServerPageClicked(bool hide)
    {
        _settings.SetHideServerPage(hide);
        _hideServerPage.Value = _settings.HideServerPage;
        HideServerPageToggled?.Invoke(_settings.HideServerPage);
    }

    private void OnAutoCheckUpdatesClicked(bool enabled)
    {
        _settings.SetAutoCheckUpdates(enabled);
        _autoCheckUpdates.Value = _settings.AutoCheckUpdates;
    }

    private void OnThemeSelected(UiTheme selected)
    {
        if (selected == null)
            return;

        UiThemeMode mode = selected.IsLight ? UiThemeMode.Light : UiThemeMode.Dark;
        _settings.SetTheme(mode);
        _theme.Value = MultiplayerOverlay.ResolveTheme(_settings.Theme);
    }
}
