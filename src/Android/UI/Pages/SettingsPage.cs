using System;
using FluentUGUI.Core;
using FluentUGUI.Reactive;
using FluentUGUI.Theme;
using GOILauncher.Multiplayer.Android.Config;
using GOILauncher.Multiplayer.Localization;
using UnityEngine;
using static FluentUGUI.UI;

namespace GOILauncher.Multiplayer.Android.UI.Pages;

/// <summary>
/// MGC 风格设置页：包含「常规」区块（「隐藏服务端」开关与「界面语言」下拉选择）。
/// </summary>
internal sealed class SettingsPage
{
    private readonly MultiplayerSettings _settings;
    private readonly Signal<bool> _hideServerPage = Signal.Of(MultiplayerSettings.DefaultHideServerPage);
    private readonly Signal<string> _language = Signal.Of(MultiplayerSettings.DefaultLanguage);

    public event Action<bool> HideServerPageToggled;

    public SettingsPage(MultiplayerSettings settings)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        SyncFromSettings();
    }

    public UiNode Build()
    {
        return Column(spacing: 14f, padding: Insets.V(6f), children:
        [
            Label(L10n.Text("settings.general")).Heading().Height(46f),

            Card(
                padding: Insets.LTRB(24f, 20f, 24f, 20f),
                child: Column(spacing: 18f, children:
                [
                    Row(spacing: 20f, crossAlign: CrossAxisAlign.Center, children:
                    [
                        Column(spacing: 6f, children:
                        [
                            Label(L10n.Text("android.settings.hide_server")).Size(26).Bold(),
                            Label(L10n.Text("android.settings.hide_server_desc")).Size(22).Secondary().Wrap(),
                        ]).Flex(1),

                        Toggle(Val<bool>.From(_hideServerPage), OnHideServerPageChanged)
                            .TrackSize(76f, 42f, thumbInset: 4f)
                            .OnColor(t => t.IsLight ? new Color(0.20f, 0.52f, 0.94f, 1f) : t.Primary)
                            .OffColor(t => t.IsLight ? new Color(0.80f, 0.84f, 0.90f, 1f) : t.InputBg),
                    ]),

                    Divider(),

                    Row(spacing: 20f, crossAlign: CrossAxisAlign.Center, children:
                    [
                        Label(L10n.Text("settings.language")).Size(26).Bold().Flex(1),

                        Dropdown(
                            Val<string>.From(_language),
                            AppLanguage.SettingOptions,
                            OnLanguageSelected,
                            labelSelector: L10n.GetSettingDisplayName,
                            comparer: StringComparer.Ordinal)
                            .Placeholder(L10n.Text("common.select_placeholder"))
                            .RefreshOn(L10n.Language)
                            .ItemHeight(56f)
                            .MaxDropdownHeight(260f)
                            .Size(290f, 56f),
                    ]),
                ]))
                .Name("GeneralSettingsCard"),

            Spacer(),
        ]).Name("SettingsPage").Fill();
    }

    public void SyncFromSettings()
    {
        _hideServerPage.Value = _settings.HideServerPage;
        _language.Value = _settings.Language;
    }

    private void OnHideServerPageChanged(bool hide)
    {
        _settings.SetHideServerPage(hide);
        _hideServerPage.Value = _settings.HideServerPage;
        HideServerPageToggled?.Invoke(_settings.HideServerPage);
    }

    private void OnLanguageSelected(string selected)
    {
        _settings.SetLanguage(selected);
        _language.Value = _settings.Language;
        L10n.SetLanguage(_settings.Language);
    }
}
