using System;
using System.Text;
using BepInEx;
using FluentUGUI.Core;
using FluentUGUI.Reactive;
using FluentUGUI.Theme;
using GOILauncher.Multiplayer.Localization;
using GOILauncher.Multiplayer.Updating;
using UnityEngine;
using static FluentUGUI.UI;

namespace GOILauncher.Multiplayer.UI.Pages;

/// <summary>
/// 关于页：展示模组版本、GitHub Release 自动更新（配合 Preloader Patcher）、相关链接与开源鸣谢。
/// </summary>
internal sealed class AboutPage
{
    private const string RepoUrl = "https://github.com/Zonakkis/GOILauncher.Multiplayer";
    private const string DocsUrl = "https://zonakkis.github.io/GOILauncher.Multiplayer/";
    private const string ReleasesUrl = "https://github.com/Zonakkis/GOILauncher.Multiplayer/releases";
    private const string IssuesUrl = "https://github.com/Zonakkis/GOILauncher.Multiplayer/issues";

    private static readonly (string Name, string RoleKey)[] Credits =
    [
        ("Autofac", "about.credits.autofac"),
        ("NLog", "about.credits.nlog"),
        ("LiteNetLib", "about.credits.litenetlib"),
        ("Oxide.GettingOverItMP", "about.credits.oxide_mp"),
        ("BepInEx", "about.credits.bepinex"),
        ("MGC Modpack", "about.credits.mgc"),
    ];

    private readonly DesktopUpdateService _updateService;
    private readonly ISignal<UiTheme> _theme;
    private readonly Action<string> _showToast;

    public AboutPage(
        DesktopUpdateService updateService,
        ISignal<UiTheme> theme,
        Action<string> showToast)
    {
        _updateService = updateService ?? throw new ArgumentNullException(nameof(updateService));
        _theme = theme ?? throw new ArgumentNullException(nameof(theme));
        _showToast = showToast ?? throw new ArgumentNullException(nameof(showToast));
    }

    public UiNode Build()
    {
        return FluentUGUI.UI.ScrollView(spacing: 20f, padding: Insets.LTRB(0f, 2f, 2f, 10f), children:
        [
            BuildSection(
                header: Label(L10n.Text("about.section.version")).Heading(),
                card: BuildOverviewCard()),
            BuildSection(
                header: Label(L10n.Text("about.section.project")).Heading(),
                card: BuildLinksCard()),
            BuildSection(
                header: Label(L10n.Text("about.section.credits")).Heading(),
                card: BuildCreditsCard()),
        ]).Fill();
    }

    private UiNode BuildOverviewCard()
    {
        string versionTag = "v" + MyPluginInfo.PLUGIN_VERSION;

        Computed<Color> statusColor = Signal.Combine(_updateService.Phase, _theme, (phase, t) => phase switch
        {
            UpdatePhase.UpdateAvailable => t.Primary,
            UpdatePhase.StagedRestartRequired => t.StatusSuccess,
            UpdatePhase.Error => t.StatusDanger,
            _ => t.TextSecondary,
        });

        Computed<bool> showCheckButton = _updateService.Phase.Select(p =>
            p is UpdatePhase.Idle or UpdatePhase.Checking or UpdatePhase.UpToDate or UpdatePhase.Error);

        Computed<bool> canCheck = _updateService.Phase.Select(p => p != UpdatePhase.Checking);

        Computed<string> checkButtonText = Signal.Combine(_updateService.Phase, L10n.Language, (p, _) =>
            L10n.Get(p == UpdatePhase.Checking ? "about.updates.checking" : "about.updates.check"));

        Computed<bool> showReleaseNotesButton = Signal.Combine(
            _updateService.Phase,
            _updateService.AvailableRelease,
            (phase, release) => release != null
                && phase is UpdatePhase.UpdateAvailable or UpdatePhase.StagedRestartRequired);

        Computed<bool> showUpdateButton = _updateService.Phase.Select(p =>
            p == UpdatePhase.UpdateAvailable && _updateService.CanAutoApplyOnRestart);

        Computed<bool> showManualDownloadButton = _updateService.Phase.Select(p =>
            p == UpdatePhase.UpdateAvailable && !_updateService.CanAutoApplyOnRestart);

        Computed<bool> showRestartButton = _updateService.Phase.Select(p =>
            p == UpdatePhase.StagedRestartRequired && _updateService.CanAutoApplyOnRestart);

        return Card(
            padding: Insets.Symmetric(20f, 16f),
            child: Column(spacing: 14f, children:
            [
                Row(spacing: 12f, crossAlign: CrossAxisAlign.Center, children:
                [
                    Column(spacing: 4f, children:
                    [
                        Label(MyPluginInfo.PLUGIN_NAME).Heading(),
                        Label(L10n.Text("about.tagline"))
                            .Small()
                            .Secondary()
                            .Wrap(),
                    ]).Flex(1),
                    Card(
                        padding: Insets.Symmetric(12f, 5f),
                        child: Label(versionTag)
                            .Small()
                            .Bold()
                            .Color(t => t.Primary)
                            .Align(TextAnchor.MiddleCenter))
                        .Bg(t => t.NavIdleBg)
                        .Radius(t => CornerRadius.All(t.RadiusPill))
                        .Border(1f),
                ]),
                Divider(),
                Row(spacing: 10f, crossAlign: CrossAxisAlign.Center, children:
                [
                    Column(spacing: 4f, children:
                    [
                        Label(L10n.Text("about.updates.title")).Bold(),
                        Label(Val<string>.From(_updateService.StatusText))
                            .Small()
                            .Color(statusColor)
                            .Wrap(),
                    ]).Flex(1),
                    Button(checkButtonText, OnCheckUpdatesClicked)
                        .Enabled(canCheck)
                        .Size(124f, 34f)
                        .Visible(showCheckButton),
                    Button(L10n.Text("about.updates.release_notes"), OnOpenAvailableReleaseClicked)
                        .Size(116f, 34f)
                        .Visible(showReleaseNotesButton),
                    Button(L10n.Text("about.updates.update"), OnDownloadUpdateClicked)
                        .Confirm()
                        .Size(88f, 34f)
                        .Visible(showUpdateButton),
                    Button(L10n.Text("about.updates.manual_download"), OnOpenAvailableReleaseClicked)
                        .Primary()
                        .Size(108f, 34f)
                        .Visible(showManualDownloadButton),
                    Button(L10n.Text("about.updates.restart_game"), OnQuitToApplyClicked)
                        .Confirm()
                        .Size(136f, 34f)
                        .Visible(showRestartButton),
                ]),
                Divider(),
                Row(spacing: 12f, crossAlign: CrossAxisAlign.Center, children:
                [
                    Column(spacing: 4f, children:
                    [
                        Label(L10n.Text("about.diagnostics.title")).Bold()
                    ]).Flex(1),
                    Button(L10n.Text("about.diagnostics.copy"), CopyDiagnosticInfo)
                        .Size(144f, 34f),
                ]),
            ])).Border(1f);
    }

    private UiNode BuildLinksCard()
    {
        return Card(
            padding: Insets.Symmetric(20f, 16f),
            child: Column(spacing: 12f, children:
            [
                Row(spacing: 10f, children:
                [
                    Button(L10n.Text("about.link.github"), () => OpenExternalUrl(RepoUrl, "about.link.github"))
                        .Height(36f)
                        .Flex(1),
                    Button(L10n.Text("about.link.docs"), () => OpenExternalUrl(DocsUrl, "about.link.docs"))
                        .Height(36f)
                        .Flex(1),
                    Button(L10n.Text("about.link.releases"), () => OpenExternalUrl(ReleasesUrl, "about.link.releases"))
                        .Height(36f)
                        .Flex(1),
                    Button(L10n.Text("about.link.issues"), () => OpenExternalUrl(IssuesUrl, "about.link.issues_label"))
                        .Height(36f)
                        .Flex(1),
                ]),
            ])).Border(1f);
    }

    private static UiNode BuildCreditsCard()
    {
        UiNode[] children = new UiNode[2 + Credits.Length];
        children[0] = Row(spacing: 16f, crossAlign: CrossAxisAlign.Center, children:
        [
            Label(L10n.Text("about.credits.author_license")).Bold().Flex(1),
            Label("Zonakkis · MIT License").Secondary(),
        ]);
        children[1] = Divider();

        for (int i = 0; i < Credits.Length; i++)
        {
            (string name, string roleKey) = Credits[i];
            children[2 + i] = Row(spacing: 16f, crossAlign: CrossAxisAlign.Center, children:
            [
                Label(name).Bold().Width(190f),
                Label(L10n.Text(roleKey)).Small().Secondary().Wrap().Flex(1),
            ]);
        }

        return Card(
            padding: Insets.Symmetric(20f, 16f),
            child: Column(spacing: 10f, children: children)).Border(1f);
    }

    private static UiNode BuildSection(UiNode header, UiNode card)
    {
        return Column(spacing: 8f, children:
        [
            Row(padding: Insets.H(4f), children: [header]),
            card,
        ]);
    }

    private void OnCheckUpdatesClicked()
    {
        _updateService.CheckForUpdates(userInitiated: true);
    }

    private void OnDownloadUpdateClicked()
    {
        _updateService.DownloadAndStageUpdate();
    }

    private void OnOpenAvailableReleaseClicked()
    {
        string url = _updateService.AvailableRelease.Value?.HtmlUrl;
        if (string.IsNullOrWhiteSpace(url))
            url = ReleasesUrl;

        OpenExternalUrl(url, "about.updates.release_notes");
    }

    private void OnQuitToApplyClicked()
    {
        _showToast(L10n.Get("about.toast.quitting_to_update"));
        Application.Quit();
    }

    private void OpenExternalUrl(string url, string labelKey)
    {
        string label = L10n.Get(labelKey);
        try
        {
            Application.OpenURL(url);
            _showToast(L10n.Format("about.toast.opened_url", label));
        }
        catch (Exception ex)
        {
            Plugin.Logger?.LogWarning($"Failed to open URL '{url}': {ex.Message}");
            _showToast(L10n.Format("about.toast.open_url_failed", label));
        }
    }

    private void CopyDiagnosticInfo()
    {
        try
        {
            string bepInExVersion = typeof(BaseUnityPlugin).Assembly.GetName().Version?.ToString() ?? "Unknown";
            string patcherState = _updateService.IsPatcherLoadedInSession
                ? "Loaded"
                : _updateService.IsPatcherFilePresent ? "PresentOnly" : "Missing";
            StringBuilder sb = new();
            sb.AppendLine($"Mod: {MyPluginInfo.PLUGIN_NAME} v{MyPluginInfo.PLUGIN_VERSION} ({MyPluginInfo.PLUGIN_GUID})");
            sb.AppendLine($"BepInEx: {bepInExVersion}");
            sb.AppendLine($"UpdaterPatcher: {patcherState}");
            sb.AppendLine($"Unity: {Application.unityVersion}");
            sb.AppendLine($"OS: {SystemInfo.operatingSystem}");

            GUIUtility.systemCopyBuffer = sb.ToString().TrimEnd();
            _showToast(L10n.Get("about.toast.diagnostics_copied"));
        }
        catch (Exception ex)
        {
            Plugin.Logger?.LogWarning("Failed to copy diagnostic info: " + ex.Message);
            _showToast(L10n.Get("about.toast.diagnostics_copy_failed"));
        }
    }
}
