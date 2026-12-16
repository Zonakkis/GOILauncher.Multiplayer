using System;
using FluentUGUI;
using FluentUGUI.Core;
using FluentUGUI.Reactive;
using FluentUGUI.Theme;
using GOILauncher.Multiplayer.Localization;
using GOILauncher.Multiplayer.UI.Config;
using static FluentUGUI.UI;

namespace GOILauncher.Multiplayer.UI.Pages;

/// <summary>
/// 设置页：仅保留「常规」设置项（联机总开关、隐藏服务端页面、自动检查更新、界面主题、界面语言）。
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
    private readonly Signal<string> _language = Signal.Of(MultiplayerSettings.DefaultLanguage);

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
        _language.Value = _settings.Language;
    }

    public UiNode Build()
    {
        return FluentUGUI.UI.ScrollView(spacing: 20f, padding: Insets.LTRB(0f, 2f, 2f, 10f), children:
        [
            BuildSection(
                header: Label(L10n.Text("settings.general")).Heading(),
                card: Card(
                    padding: Insets.Symmetric(20f, 16f),
                    child: Column(spacing: 14f, children:
                    [
                        BuildToggleRow(
                            title: L10n.Text("settings.enable_multiplayer"),
                            subtitle: null,
                            toggle: Toggle(Val<bool>.From(_loaded), OnLoadToggleClicked)),
                        Divider(),
                        BuildToggleRow(
                            title: L10n.Text("settings.hide_server_page"),
                            subtitle: null,
                            toggle: Toggle(Val<bool>.From(_hideServerPage), OnHideServerPageClicked)),
                        Divider(),
                        BuildToggleRow(
                            title: L10n.Text("settings.auto_check_updates"),
                            subtitle: L10n.Text("settings.auto_check_updates_desc"),
                            toggle: Toggle(Val<bool>.From(_autoCheckUpdates), OnAutoCheckUpdatesClicked)),
                        Divider(),
                        BuildSettingRow(
                            title: L10n.Text("settings.theme"),
                            subtitle: null,
                            control: Dropdown(
                                Val<UiTheme>.From(_theme),
                                ThemeOptions,
                                OnThemeSelected,
                                labelSelector: t => L10n.Get(t.IsLight ? "settings.theme.light" : "settings.theme.dark"))
                                .Placeholder(L10n.Text("common.select_placeholder"))
                                .RefreshOn(L10n.Language)
                                .Width(180f)),
                        Divider(),
                        BuildSettingRow(
                            title: L10n.Text("settings.language"),
                            subtitle: null,
                            control: Dropdown(
                                Val<string>.From(_language),
                                AppLanguage.SettingOptions,
                                OnLanguageSelected,
                                labelSelector: L10n.GetSettingDisplayName,
                                comparer: StringComparer.Ordinal)
                                .Placeholder(L10n.Text("common.select_placeholder"))
                                .RefreshOn(L10n.Language)
                                .Width(180f)),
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

    private static UiNode BuildToggleRow(Val<string> title, Val<string>? subtitle, UiNode toggle) =>
        BuildSettingRow(title, subtitle, toggle);

    private static UiNode BuildSettingRow(Val<string> title, Val<string>? subtitle, UiNode control)
    {
        UiNode textNode = !subtitle.HasValue
            ? Label(title).Bold().Flex(1)
            : Column(spacing: 4f, children:
            [
                Label(title).Bold(),
                Label(subtitle.Value).Small().Secondary().Wrap(),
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

    private void OnLanguageSelected(string selected)
    {
        _settings.SetLanguage(selected);
        _language.Value = _settings.Language;
        L10n.SetLanguage(_settings.Language);
    }
}
