using System;
using FluentUGUI.Core;
using FluentUGUI.Reactive;
using FluentUGUI.Theme;
using GOILauncher.Multiplayer.UI.Config;
using GOILauncher.Multiplayer.Unity;
using UnityEngine;
using static FluentUGUI.UI;

namespace GOILauncher.Multiplayer.UI.Pages;

/// <summary>
/// 内嵌服务端页（无外层卡片，直接铺在内容区平面上）：上方为居中状态展示，下方为端口与启停操作。
/// </summary>
internal sealed class ServerPage
{
    private readonly MultiplayerSettings _settings;
    private readonly Action<string> _showToast;
    private readonly ISignal<UiTheme> _theme;

    private IMultiplayerServer _server;
    private bool _suppressAutoSave;
    private int _lastListenPort;

    private readonly Signal<string> _statusTitle = Signal.Of("联机未启用");
    private readonly Signal<string> _statusDetail = Signal.Of("请先在「设置」页启用联机模块");
    private readonly Signal<bool> _isRunning = Signal.Of(false);
    private readonly Signal<bool> _isLoaded = Signal.Of(false);
    private readonly Signal<string> _portText = Signal.Of(PortInputHelper.FormatPort(MultiplayerSettings.DefaultServerPort));
    private readonly Signal<bool> _portReadOnly = Signal.Of(true);
    private readonly Signal<bool> _canStart = Signal.Of(false);
    private readonly Signal<bool> _canStop = Signal.Of(false);

    public ServerPage(MultiplayerSettings settings, Action<string> showToast, ISignal<UiTheme> theme)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _showToast = showToast ?? throw new ArgumentNullException(nameof(showToast));
        _theme = theme ?? throw new ArgumentNullException(nameof(theme));

        _lastListenPort = _settings.ServerPort;
        SyncInputsFromSettings();
        _portText.Subscribe(OnServerPortChanged, emitImmediately: false);

        RefreshState();
    }

    public void Bind(IMultiplayerServer server)
    {
        if (server == null || _server != null)
            throw new InvalidOperationException("ServerPage: Bind and Unbind must alternate.");

        _server = server;
        RefreshState();
    }

    public void Unbind()
    {
        if (_server == null)
            return;

        _server = null;
        _lastListenPort = _settings.ServerPort;
        RefreshState();
    }

    public void OnVisibilityChanged(bool visible)
    {
        if (visible)
            RefreshState();
    }

    public UiNode Build()
    {
        Computed<Color> dotColor = Signal.Combine(_isRunning, _theme, (running, t) =>
            running ? t.StatusSuccess : t.TextMuted);

        Computed<Color> titleColor = Signal.Combine(_isRunning, _isLoaded, _theme, (running, loaded, t) =>
            running ? t.Primary : loaded ? t.TextPrimary : t.TextSecondary);

        return Column(spacing: 14f, children:
        [
            // 上段：居中状态区（平铺，不套卡片）
            Column(
                spacing: 8f,
                mainAlign: MainAxisAlign.Center,
                crossAlign: CrossAxisAlign.Center,
                children:
                [
                    Row(spacing: 10f, mainAlign: MainAxisAlign.Center, crossAlign: CrossAxisAlign.Center, children:
                    [
                        Card().Bg(dotColor).Radius(5f).Size(10f, 10f),
                        Label(_statusTitle).Title().Color(titleColor),
                    ]),
                    Label(_statusDetail).Secondary().Align(TextAnchor.MiddleCenter),
                ]).Flex(1),

            Divider(),

            // 下段：端口与启停操作（贴底，位置与客户端页对齐）
            Column(spacing: 10f, children:
            [
                Row(spacing: 12f, crossAlign: CrossAxisAlign.Center, children:
                [
                    Label("启动端口").Secondary().Width(84f),
                    TextInput(_portText, placeholder: PortInputHelper.FormatPort(MultiplayerSettings.DefaultServerPort))
                        .IntegerOnly()
                        .MaxLength(5)
                        .ReadOnly(_portReadOnly)
                        .Width(140f),
                    Spacer(),
                ]),
                Gap(2f),
                Row(spacing: 12f, children:
                [
                    Button("启动", OnStartClicked).Confirm().Enabled(_canStart).Flex(1),
                    Button("停止", OnStopClicked).Danger().Enabled(_canStop).Flex(1),
                ]),
            ]),
        ]).Fill();
    }

    private void OnStartClicked()
    {
        if (_server == null || _server.IsRunning)
        {
            RefreshState();
            return;
        }

        if (!PortInputHelper.TryParsePort(_portText.Value, out int port))
        {
            _showToast(PortInputHelper.InvalidPortMessage);
            return;
        }

        _settings.SetServerPort(port);
        SyncInputsFromSettings();

        try
        {
            _server.Start(port);
            _lastListenPort = port;
            _showToast($"服务端已启动，监听端口 {port}");
        }
        catch (Exception ex)
        {
            Plugin.Logger.LogError("Failed to start server: " + ex);
            _showToast($"服务端启动失败: {ex.Message}");
        }
        finally
        {
            RefreshState();
        }
    }

    private void OnStopClicked()
    {
        if (_server == null || !_server.IsRunning)
        {
            RefreshState();
            return;
        }

        try
        {
            _server.Stop();
            _showToast("服务端已停止");
        }
        catch (Exception ex)
        {
            Plugin.Logger.LogError("Failed to stop server: " + ex);
            _showToast($"服务端停止失败: {ex.Message}");
        }
        finally
        {
            RefreshState();
        }
    }

    private void RefreshState()
    {
        bool loaded = _server != null;
        bool running = loaded && _server.IsRunning;

        _isLoaded.Value = loaded;
        _isRunning.Value = running;
        _canStart.Value = loaded && !running;
        _canStop.Value = loaded && running;
        _portReadOnly.Value = !loaded || running;

        if (!loaded)
        {
            _statusTitle.Value = "联机未启用";
            _statusDetail.Value = "请先在「设置」页启用联机模块";
        }
        else if (running)
        {
            _statusTitle.Value = $"运行中 · 端口 {_lastListenPort}";
            _statusDetail.Value = "内嵌服务端正在接受局域网或本机连接";
        }
        else
        {
            _statusTitle.Value = "未启动";
            _statusDetail.Value = "设置监听端口后点击下方「启动」开启内嵌服务端";
        }
    }

    private void SyncInputsFromSettings()
    {
        _suppressAutoSave = true;
        try
        {
            _portText.Value = PortInputHelper.FormatPort(_settings.ServerPort);
        }
        finally
        {
            _suppressAutoSave = false;
        }
    }

    private void OnServerPortChanged(string value)
    {
        if (_suppressAutoSave)
            return;

        if (PortInputHelper.TryParsePort(value, out int port))
        {
            _settings.SetServerPort(port);
            if (_server == null || !_server.IsRunning)
                _lastListenPort = port;
        }
    }
}
