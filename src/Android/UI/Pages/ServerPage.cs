using System;
using FluentUGUI.Core;
using FluentUGUI.Reactive;
using FluentUGUI.Theme;
using GOILauncher.Multiplayer.Android.Config;
using GOILauncher.Multiplayer.Unity;
using MGC;
using UnityEngine;
using static FluentUGUI.UI;

namespace GOILauncher.Multiplayer.Android.UI.Pages;

/// <summary>
/// MGC 风格「建立服务器」页：状态卡片 + 自动保存端口配置卡片 + 启停操作按钮。
/// </summary>
internal sealed class ServerPage
{
    private enum ServerTone
    {
        Secondary,
        Primary,
        Success
    }

    private readonly string _logCategory;
    private readonly MultiplayerSettings _settings;
    private readonly Action<string> _showToast;
    private readonly ISignal<UiTheme> _theme;

    private IMultiplayerServer _server;
    private bool _suppressAutoSave;
    private int _lastListenPort;

    private readonly Signal<string> _statusTitle = Signal.Of("未启动");
    private readonly Signal<string> _statusDetail = Signal.Of(string.Empty);
    private readonly Signal<ServerTone> _statusTone = Signal.Of(ServerTone.Primary);
    private readonly Signal<string> _portText = Signal.Of(MultiplayerSettings.FormatPort(MultiplayerSettings.DefaultServerPort));
    private readonly Signal<bool> _portReadOnly = Signal.Of(true);
    private readonly Signal<bool> _showStart = Signal.Of(true);
    private readonly Signal<bool> _canStart = Signal.Of(false);
    private readonly Signal<bool> _showStop = Signal.Of(false);
    private readonly Signal<bool> _canStop = Signal.Of(false);

    public ServerPage(
        string logCategory,
        MultiplayerSettings settings,
        Action<string> showToast,
        ISignal<UiTheme> theme)
    {
        _logCategory = logCategory;
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _showToast = showToast;
        _theme = theme ?? throw new ArgumentNullException(nameof(theme));

        _lastListenPort = _settings.ServerPort;
        SyncInputsFromSettings();

        _portText.Subscribe(OnServerPortChanged);

        Refresh();
    }

    public UiNode Build()
    {
        Computed<Color> statusTitleColor = Signal.Combine(_statusTone, _theme, ResolveToneColor);

        return Column(spacing: 18f, padding: Insets.V(6f), children:
        [
            // 状态卡片
            Card(
                padding: Insets.LTRB(24f, 18f, 24f, 18f),
                child: Column(spacing: 6f, children:
                [
                    Label(_statusTitle).Size(30).Bold().Color(statusTitleColor).Height(38f),
                    Label(_statusDetail).Size(23).Secondary().Height(30f),
                ]))
                .Name("ServerStatusCard")
                .Height(108f),

            // 服务端配置卡片
            Card(
                padding: Insets.LTRB(24f, 20f, 24f, 22f),
                child: Column(spacing: 16f, children:
                [
                    Label("服务端配置").Size(27).Bold().Height(34f),

                    Row(spacing: 16f, crossAlign: CrossAxisAlign.Center, children:
                    [
                        Label("启动端口").Secondary().Width(136f),
                        TextInput(_portText, placeholder: MultiplayerSettings.FormatPort(MultiplayerSettings.DefaultServerPort))
                            .NoBorder()
                            .Padding(Insets.Symmetric(18f, 6f))
                            .IntegerOnly()
                            .MaxLength(5)
                            .ReadOnly(_portReadOnly)
                            .Size(220f, 62f),
                        Spacer(),
                    ]),
                ]))
                .Name("ServerFormCard"),

            // 操作按钮行
            Row(spacing: 16f, children:
            [
                Button("启动服务端", OnStartClicked)
                    .Primary()
                    .FontSize(27)
                    .Radius(22f)
                    .Enabled(_canStart)
                    .Visible(_showStart)
                    .Height(68f)
                    .Flex(1),
                Button("停止服务端", OnStopClicked)
                    .Danger()
                    .FontSize(27)
                    .Radius(22f)
                    .Enabled(_canStop)
                    .Visible(_showStop)
                    .Height(68f)
                    .Flex(1),
            ]),

            Spacer(),
        ]).Name("ServerPage").Fill();
    }

    public void Bind(IMultiplayerServer server)
    {
        if (server == null || _server != null)
            throw new InvalidOperationException("ServerPage: Bind and Unbind must alternate.");

        _server = server;
        _lastListenPort = _settings.ServerPort;
        Refresh();
    }

    public void Unbind()
    {
        if (_server == null)
            return;

        _server = null;
        _lastListenPort = _settings.ServerPort;
        Refresh();
    }

    public void SyncInputsFromSettings()
    {
        if (_server != null && _server.IsRunning)
            return;

        _suppressAutoSave = true;
        try
        {
            _lastListenPort = _settings.ServerPort;
            _portText.Value = MultiplayerSettings.FormatPort(_settings.ServerPort);
        }
        finally
        {
            _suppressAutoSave = false;
        }
    }

    public void Refresh()
    {
        bool loaded = _server != null;
        bool running = loaded && _server.IsRunning;

        if (!loaded)
        {
            _statusTitle.Value = "联机模块未启用";
            _statusTone.Value = ServerTone.Secondary;
            _statusDetail.Value = "请先在 MGC 模组菜单中开启本 Mod。";
        }
        else if (running)
        {
            _statusTitle.Value = $"运行中 · 端口 {_lastListenPort}";
            _statusTone.Value = ServerTone.Success;
            _statusDetail.Value = "内嵌服务端正在接受局域网或本机连接。";
        }
        else
        {
            _statusTitle.Value = "未启动";
            _statusTone.Value = ServerTone.Primary;
            _statusDetail.Value = "填好监听端口后点击「启动服务端」开启内嵌服务端。";
        }

        _portReadOnly.Value = !loaded || running;
        _showStart.Value = !running;
        _canStart.Value = loaded && !running;
        _showStop.Value = loaded && running;
        _canStop.Value = loaded && running;
    }

    private static Color ResolveToneColor(ServerTone tone, UiTheme theme)
    {
        switch (tone)
        {
            case ServerTone.Success: return theme.StatusSuccess;
            case ServerTone.Primary: return theme.TextPrimary;
            default: return theme.TextSecondary;
        }
    }

    private void OnServerPortChanged(string value)
    {
        if (_suppressAutoSave)
            return;

        if (MultiplayerSettings.TryParsePort(value, out int port))
        {
            _settings.SetServerPort(port);
            if (_server == null || !_server.IsRunning)
                _lastListenPort = port;
        }
    }

    private void OnStartClicked()
    {
        if (_server == null || _server.IsRunning)
        {
            Refresh();
            return;
        }

        if (!MultiplayerSettings.TryParsePort(_portText.Value, out int port))
        {
            _showToast?.Invoke(MultiplayerSettings.InvalidPortMessage);
            return;
        }

        _settings.SetServerPort(port);
        _suppressAutoSave = true;
        try
        {
            _portText.Value = MultiplayerSettings.FormatPort(port);
        }
        finally
        {
            _suppressAutoSave = false;
        }

        try
        {
            _server.Start(port);
            _lastListenPort = port;
            _showToast?.Invoke($"服务端已启动，监听端口 {port}");
        }
        catch (Exception ex)
        {
            DebugLogger.LogException(_logCategory, "启动服务端失败", ex);
            _showToast?.Invoke($"服务端启动失败: {ex.Message}");
        }
        finally
        {
            Refresh();
        }
    }

    private void OnStopClicked()
    {
        if (_server == null || !_server.IsRunning)
        {
            Refresh();
            return;
        }

        try
        {
            _server.Stop();
            _showToast?.Invoke("服务端已停止");
        }
        catch (Exception ex)
        {
            DebugLogger.LogException(_logCategory, "停止服务端失败", ex);
            _showToast?.Invoke($"服务端停止失败: {ex.Message}");
        }
        finally
        {
            Refresh();
        }
    }
}
