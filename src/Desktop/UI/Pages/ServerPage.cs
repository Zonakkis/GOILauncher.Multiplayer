using System;
using FluentUGUI.Core;
using FluentUGUI.Reactive;
using FluentUGUI.Theme;
using GOILauncher.Multiplayer.Localization;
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

    private readonly Signal<bool> _isRunning = Signal.Of(false);
    private readonly Signal<bool> _isLoaded = Signal.Of(false);
    private readonly Signal<int> _listenPort = Signal.Of(MultiplayerSettings.DefaultServerPort);
    private readonly Signal<string> _portText = Signal.Of(PortInputHelper.FormatPort(MultiplayerSettings.DefaultServerPort));
    private readonly Signal<bool> _portReadOnly = Signal.Of(true);
    private readonly Signal<bool> _canStart = Signal.Of(false);
    private readonly Signal<bool> _canStop = Signal.Of(false);

    public ServerPage(MultiplayerSettings settings, Action<string> showToast, ISignal<UiTheme> theme)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _showToast = showToast ?? throw new ArgumentNullException(nameof(showToast));
        _theme = theme ?? throw new ArgumentNullException(nameof(theme));

        _listenPort.Value = _settings.ServerPort;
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
        _listenPort.Value = _settings.ServerPort;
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

        Computed<string> statusTitle = Signal.Combine(
            Signal.Combine(_isLoaded, _isRunning, _listenPort, (loaded, running, port) => (loaded, running, port)),
            L10n.Language,
            (state, _) =>
            {
                if (!state.loaded)
                    return L10n.Get("common.module_not_enabled");
                return state.running
                    ? L10n.Format("server.status.running_title", state.port)
                    : L10n.Get("server.status.stopped_title");
            });

        Computed<string> statusDetail = Signal.Combine(_isLoaded, _isRunning, L10n.Language, (loaded, running, _) =>
        {
            if (!loaded)
                return L10n.Get("server.status.not_loaded_detail");
            return L10n.Get(running ? "server.status.running_detail" : "server.status.stopped_detail");
        });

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
                        Label(statusTitle).Title().Color(titleColor),
                    ]),
                    Label(statusDetail).Secondary().Align(TextAnchor.MiddleCenter),
                ]).Flex(1),

            Divider(),

            // 下段：端口与启停操作（贴底，位置与客户端页对齐）
            Column(spacing: 10f, children:
            [
                Row(spacing: 12f, crossAlign: CrossAxisAlign.Center, children:
                [
                    Label(L10n.Text("server.listen_port")).Secondary().Width(104f),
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
                    Button(L10n.Text("server.start"), OnStartClicked).Confirm().Enabled(_canStart).Flex(1),
                    Button(L10n.Text("server.stop"), OnStopClicked).Danger().Enabled(_canStop).Flex(1),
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
            _listenPort.Value = port;
            _showToast(L10n.Format("server.toast.started", port));
        }
        catch (Exception ex)
        {
            Plugin.Logger.LogError("Failed to start server: " + ex);
            _showToast(L10n.Format("server.toast.start_failed", ex.Message));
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
            _showToast(L10n.Get("server.toast.stopped"));
        }
        catch (Exception ex)
        {
            Plugin.Logger.LogError("Failed to stop server: " + ex);
            _showToast(L10n.Format("server.toast.stop_failed", ex.Message));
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
                _listenPort.Value = port;
        }
    }
}
