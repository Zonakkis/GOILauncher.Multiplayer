using System;
using System.Text;
using BepInEx;
using FluentUGUI.Core;
using FluentUGUI.Reactive;
using FluentUGUI.Theme;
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

    private static readonly (string Name, string Role)[] Credits =
    [
        ("Autofac", "依赖注入库"),
        ("NLog", "兼容性极好的日志库"),
        ("LiteNetLib", "轻量可靠的 UDP 网络传输库"),
        ("Oxide.GettingOverItMP", "经典 GOI 联机 Mod，部分功能参考该项目"),
        ("BepInEx", "桌面端Mod框架"),
        ("MGC Modpack", "安卓端Mod框架"),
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
                header: Label("版本信息").Heading(),
                card: BuildOverviewCard()),
            BuildSection(
                header: Label("项目信息").Heading(),
                card: BuildLinksCard()),
            BuildSection(
                header: Label("鸣谢").Heading(),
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

        Computed<string> checkButtonText = _updateService.Phase.Select(p =>
            p == UpdatePhase.Checking ? "检查中..." : "检查更新");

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
                        Label("跨平台的Getting Over It联机Mod")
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
                        Label("版本更新").Bold(),
                        Label(Val<string>.From(_updateService.StatusText))
                            .Small()
                            .Color(statusColor)
                            .Wrap(),
                    ]).Flex(1),
                    Button(checkButtonText, OnCheckUpdatesClicked)
                        .Enabled(canCheck)
                        .Size(96f, 34f)
                        .Visible(showCheckButton),
                    Button("更新日志", OnOpenAvailableReleaseClicked)
                        .Size(96f, 34f)
                        .Visible(showReleaseNotesButton),
                    Button("更新", OnDownloadUpdateClicked)
                        .Confirm()
                        .Size(80f, 34f)
                        .Visible(showUpdateButton),
                    Button("前往下载", OnOpenAvailableReleaseClicked)
                        .Primary()
                        .Size(96f, 34f)
                        .Visible(showManualDownloadButton),
                    Button("重启游戏", OnQuitToApplyClicked)
                        .Confirm()
                        .Size(128f, 34f)
                        .Visible(showRestartButton),
                ]),
                Divider(),
                Row(spacing: 12f, crossAlign: CrossAxisAlign.Center, children:
                [
                    Column(spacing: 4f, children:
                    [
                        Label("环境诊断").Bold()
                    ]).Flex(1),
                    Button("复制诊断信息", CopyDiagnosticInfo)
                        .Size(116f, 34f),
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
                    Button("GitHub 仓库", () => OpenExternalUrl(RepoUrl, "GitHub 仓库"))
                        .Height(36f)
                        .Flex(1),
                    Button("在线文档", () => OpenExternalUrl(DocsUrl, "在线文档"))
                        .Height(36f)
                        .Flex(1),
                    Button("更新日志", () => OpenExternalUrl(ReleasesUrl, "更新日志"))
                        .Height(36f)
                        .Flex(1),
                    Button("反馈问题", () => OpenExternalUrl(IssuesUrl, "问题反馈页"))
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
            Label("作者与开源协议").Bold().Flex(1),
            Label("Zonakkis · MIT License").Secondary(),
        ]);
        children[1] = Divider();

        for (int i = 0; i < Credits.Length; i++)
        {
            (string name, string role) = Credits[i];
            children[2 + i] = Row(spacing: 16f, crossAlign: CrossAxisAlign.Center, children:
            [
                Label(name).Bold().Width(190f),
                Label(role).Small().Secondary().Wrap().Flex(1),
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

        OpenExternalUrl(url, "更新日志");
    }

    private void OnQuitToApplyClicked()
    {
        _showToast("正在退出游戏，下次启动将自动安装更新...");
        Application.Quit();
    }

    private void OpenExternalUrl(string url, string label)
    {
        try
        {
            Application.OpenURL(url);
            _showToast($"已在浏览器中打开{label}");
        }
        catch (Exception ex)
        {
            Plugin.Logger?.LogWarning($"Failed to open URL '{url}': {ex.Message}");
            _showToast($"无法打开{label}，请手动访问");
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
            _showToast("已复制诊断信息到剪贴板");
        }
        catch (Exception ex)
        {
            Plugin.Logger?.LogWarning("Failed to copy diagnostic info: " + ex.Message);
            _showToast("复制诊断信息失败");
        }
    }
}
