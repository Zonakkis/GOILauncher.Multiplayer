using System;
using FluentUGUI.Core;
using FluentUGUI.Reactive;
using FluentUGUI.Theme;
using GOILauncher.Multiplayer.Android.Config;
using UnityEngine;
using static FluentUGUI.UI;

namespace GOILauncher.Multiplayer.Android.UI.Pages;

/// <summary>
/// MGC 风格设置页：仅包含「常规」区块及「隐藏服务端」开关。
/// </summary>
internal sealed class SettingsPage
{
    private readonly MultiplayerSettings _settings;
    private readonly Signal<bool> _hideServerPage = Signal.Of(MultiplayerSettings.DefaultHideServerPage);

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
            Label("常规").Heading().Height(46f),

            Card(
                padding: Insets.LTRB(24f, 20f, 24f, 20f),
                child: Row(spacing: 20f, crossAlign: CrossAxisAlign.Center, children:
                [
                    Column(spacing: 6f, children:
                    [
                        Label("隐藏服务端").Size(26).Bold(),
                        Label("仅隐藏左侧「建立服务器」导航项，不影响内嵌服务端本身").Size(22).Secondary().Wrap(),
                    ]).Flex(1),

                    Toggle(Val<bool>.From(_hideServerPage), OnHideServerPageChanged)
                        .TrackSize(76f, 42f, thumbInset: 4f)
                        .OnColor(t => t.IsLight ? new Color(0.20f, 0.52f, 0.94f, 1f) : t.Primary)
                        .OffColor(t => t.IsLight ? new Color(0.80f, 0.84f, 0.90f, 1f) : t.InputBg),
                ]))
                .Name("GeneralSettingsCard"),

            Spacer(),
        ]).Name("SettingsPage").Fill();
    }

    public void SyncFromSettings()
    {
        _hideServerPage.Value = _settings.HideServerPage;
    }

    private void OnHideServerPageChanged(bool hide)
    {
        _settings.SetHideServerPage(hide);
        _hideServerPage.Value = _settings.HideServerPage;
        HideServerPageToggled?.Invoke(_settings.HideServerPage);
    }
}
