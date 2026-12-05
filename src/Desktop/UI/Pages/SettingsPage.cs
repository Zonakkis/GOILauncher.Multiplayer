using System;
using FluentUGUI;
using FluentUGUI.Core;
using FluentUGUI.Reactive;
using FluentUGUI.Theme;
using GOILauncher.Multiplayer.UI.Config;
using UnityEngine;
using static FluentUGUI.UI;

namespace GOILauncher.Multiplayer.UI.Pages;

/// <summary>
/// 设置页：持久化设置的唯一写入方。
/// 区块标题置于卡片外部，卡片内部只保留设置项与柔和分隔线。
/// </summary>
internal sealed class SettingsPage
{
    private static readonly UiTheme[] ThemeOptions =
    [
        UiTheme.LightFrosted,
        UiTheme.DarkFrosted
    ];

    private readonly MultiplayerSettings _settings;
    private readonly Action<string> _showToast;
    private readonly Signal<UiTheme> _theme;

    private readonly Signal<bool> _loaded = Signal.Of(false);
    private readonly Signal<bool> _hideServerPage = Signal.Of(MultiplayerSettings.DefaultHideServerPage);
    private readonly Signal<string> _playerName = Signal.Of(string.Empty);
    private readonly Signal<string> _clientHost = Signal.Of(MultiplayerSettings.DefaultClientHost);
    private readonly Signal<string> _clientPort = Signal.Of(PortInputHelper.FormatPort(MultiplayerSettings.DefaultClientPort));
    private readonly Signal<string> _serverPort = Signal.Of(PortInputHelper.FormatPort(MultiplayerSettings.DefaultServerPort));

    /// <summary>玩家点击联机总开关。真值在宿主，这里只发出意图。</summary>
    public event Action<bool> LoadToggled;

    /// <summary>玩家切换“隐藏服务端页面”。已落盘，由宿主应用到导航栏。</summary>
    public event Action<bool> HideServerPageToggled;

    public SettingsPage(MultiplayerSettings settings, Signal<UiTheme> theme, Action<string> showToast)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _theme = theme ?? throw new ArgumentNullException(nameof(theme));
        _showToast = showToast ?? throw new ArgumentNullException(nameof(showToast));
        RefreshFromSettings();
    }

    public void SetLoaded(bool loaded)
    {
        _loaded.Value = loaded;
    }

    public void RefreshFromSettings()
    {
        _hideServerPage.Value = _settings.HideServerPage;
        _theme.Value = MultiplayerOverlay.ResolveTheme(_settings.Theme);
        _playerName.Value = _settings.PlayerName;
        _clientHost.Value = _settings.ClientHost;
        _clientPort.Value = PortInputHelper.FormatPort(_settings.ClientPort);
        _serverPort.Value = PortInputHelper.FormatPort(_settings.ServerPort);
    }

    public void CommitInputs()
    {
        OnPlayerNameEndEdit(_playerName.Value);
        OnClientHostEndEdit(_clientHost.Value);
        OnClientPortEndEdit(_clientPort.Value);
        OnServerPortEndEdit(_serverPort.Value);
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
                            subtitle: "关闭即销毁联机模块，开启后立即重新加载并同步保存配置",
                            toggle: Toggle(Val<bool>.From(_loaded), OnLoadToggleClicked)),
                        Divider(),
                        BuildToggleRow(
                            title: "隐藏服务端页面",
                            subtitle: "仅收起左侧「服务端」导航项，不影响内嵌服务端本身",
                            toggle: Toggle(Val<bool>.From(_hideServerPage), OnHideServerPageClicked)),
                        Divider(),
                        BuildSettingRow(
                            title: "界面主题",
                            subtitle: "即时切换所有联机面板与浮层的配色方案",
                            control: Dropdown(
                                Val<UiTheme>.From(_theme),
                                ThemeOptions,
                                OnThemeSelected,
                                labelSelector: t => t.IsLight ? "浅色" : "深色")
                                .Width(148f)),
                    ])).Border(1f)),

            BuildSection(
                header: Row(spacing: 8f, crossAlign: CrossAxisAlign.Center, children:
                [
                    Label("客户端默认配置").Heading().Flex(1),
                    Label("失焦自动保存").Small().Muted(),
                ]),
                card: Card(
                    padding: Insets.Symmetric(20f, 16f),
                    child: Column(spacing: 14f, children:
                    [
                        Row(spacing: 12f, crossAlign: CrossAxisAlign.Center, children:
                        [
                            Label("名字").Secondary().Width(84f),
                            TextInput(_playerName)
                                .OnEndEdit(OnPlayerNameEndEdit)
                                .Flex(1),
                        ]),
                        Row(spacing: 12f, crossAlign: CrossAxisAlign.Center, children:
                        [
                            Label("默认主机").Secondary().Width(84f),
                            TextInput(_clientHost, placeholder: MultiplayerSettings.DefaultClientHost)
                                .OnEndEdit(OnClientHostEndEdit)
                                .Flex(1),
                            Gap(6f),
                            Label("端口").Secondary().Align(TextAnchor.MiddleRight).Width(44f),
                            TextInput(_clientPort, placeholder: PortInputHelper.FormatPort(MultiplayerSettings.DefaultClientPort))
                                .IntegerOnly()
                                .MaxLength(5)
                                .OnEndEdit(OnClientPortEndEdit)
                                .Width(104f),
                        ]),
                    ])).Border(1f)),

            BuildSection(
                header: Label("服务端默认配置").Heading(),
                card: Card(
                    padding: Insets.Symmetric(20f, 16f),
                    child: Row(spacing: 12f, crossAlign: CrossAxisAlign.Center, children:
                    [
                        Label("默认端口").Secondary().Width(84f),
                        TextInput(_serverPort, placeholder: PortInputHelper.FormatPort(MultiplayerSettings.DefaultServerPort))
                            .IntegerOnly()
                            .MaxLength(5)
                            .OnEndEdit(OnServerPortEndEdit)
                            .Width(120f),
                        Spacer(),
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
        return Row(spacing: 16f, crossAlign: CrossAxisAlign.Center, children:
        [
            Column(spacing: 4f, children:
            [
                Label(title).Bold(),
                Label(subtitle).Small().Secondary().Wrap(),
            ]).Flex(1),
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

    private void OnThemeSelected(UiTheme selected)
    {
        if (selected == null)
            return;

        UiThemeMode mode = selected.IsLight ? UiThemeMode.Light : UiThemeMode.Dark;
        _settings.SetTheme(mode);
        _theme.Value = MultiplayerOverlay.ResolveTheme(_settings.Theme);
    }

    private void OnPlayerNameEndEdit(string value)
    {
        _settings.SetPlayerName(value);
        _playerName.Value = _settings.PlayerName;
    }

    private void OnClientHostEndEdit(string value)
    {
        _settings.SetClientHost(value);
        _clientHost.Value = _settings.ClientHost;
    }

    private void OnClientPortEndEdit(string value)
    {
        CommitPort(_clientPort, value, _settings.ClientPort, _settings.SetClientPort);
    }

    private void OnServerPortEndEdit(string value)
    {
        CommitPort(_serverPort, value, _settings.ServerPort, _settings.SetServerPort);
    }

    private void CommitPort(Signal<string> field, string rawValue, int currentValue, Action<int> apply)
    {
        if (PortInputHelper.TryParsePort(rawValue, out int port))
        {
            apply(port);
            field.Value = PortInputHelper.FormatPort(port);
            return;
        }

        _showToast(PortInputHelper.InvalidPortMessage);
        field.Value = PortInputHelper.FormatPort(currentValue);
    }
}
