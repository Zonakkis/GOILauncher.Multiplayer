using System;
using System.Reflection;
using System.Text;
using GOILauncher.Multiplayer.Android.Config;
using GOILauncher.Multiplayer.Android.UI;
using GOILauncher.Multiplayer.Localization;
using GOILauncher.Multiplayer.Unity;
using MGC;
using MGC.ModSystem;
using MGC.UI;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GOILauncher.Multiplayer.Android;

/// <summary>
/// Android 端 MGC Modpack 入口，同时是唯一持有 <see cref="MultiplayerCore"/> 的宿主类。
/// 由 <see cref="ModpackManager"/> 扫描 <see cref="ModBase"/> 子类并通过无参构造函数实例化注册。
/// </summary>
public class MultiplayerMod : ModBase
{
    private const string ActionTogglePanelId = "goi.multiplayer.panel";

    public override string Name => "多人联机";

    private static readonly string _modVersion = ReadModVersion();

    public override string ModVersion => _modVersion;

    public override string SupportedModpackVersion => "1.28.0";

    public override string Description => L10n.Get("about.tagline");

    public override bool HotReload => true;

    private readonly MgcLogTarget _logTarget;
    private readonly MultiplayerSettings _settings;
    private readonly MultiplayerPanel _panel;
    private readonly ChatHudOverlay _chatHud;
    private readonly SpectatorHudOverlay _spectatorHud;
    private readonly ModSettingsView _settingsView;
    private MultiplayerCore _core;
    private bool _draftsInitialized;

    public MultiplayerMod()
    {
        // NLog 落地端挂在全局配置上且 ExternallyOwned，整个进程只建一次，不随联机模块销毁。
        _logTarget = new MgcLogTarget(Name);
        _settings = new MultiplayerSettings(Name);
        _panel = new MultiplayerPanel(Name, _settings, () => _core?.GameManager);
        _chatHud = new ChatHudOverlay(() => _panel.IsVisible);
        _spectatorHud = new SpectatorHudOverlay(() => _panel.IsVisible);
        _settingsView = new ModSettingsView(
            () => _core != null,
            () => _panel.FormatStatusSummary(),
            OpenPanel);
        _panel.StatusChanged += () => _settingsView.Refresh();
    }

    private static string ReadModVersion()
    {
        var attributes = typeof(MultiplayerMod)
            .Assembly
            .GetCustomAttributes(typeof(AssemblyFileVersionAttribute), false);
        if(attributes.Length > 0 && attributes[0] is AssemblyFileVersionAttribute assmeblyFileVersionAttribute
            && !string.IsNullOrEmpty(assmeblyFileVersionAttribute.Version))
        {
            return assmeblyFileVersionAttribute.Version;
        }

        return typeof(MultiplayerMod).Assembly.GetName().Version.ToString(3);
    }

    public override void LoadConfig()
    {
        base.LoadConfig();
        _settings.Reload();
        L10n.SetLanguage(_settings.Language);

        if (!_draftsInitialized)
        {
            _draftsInitialized = true;
            _panel.SyncFromSettings();
        }
    }

    protected override void CollectConfig()
    {
        _settings.WriteToConfig();
    }

    protected override void OnLoad()
    {
        LoadOrAttachMultiplayerCore();
        RegisterAction(ActionTogglePanelId, L10n.Get("android.mod.action_panel"), TogglePanel, null, Name);
    }

    protected override void OnUnload()
    {
        UnloadMultiplayerCore();
    }

    protected override void RegisterEvents()
    {
        EnsurePanelBound();
    }

    protected override void UnregisterEvents()
    {
        // MGC 的 ModManager 不是 DontDestroyOnLoad：切场景重开时旧 ModManager.OnDestroy 只调
        // UnregisterEvents() 而不调 Unload()，随后新场景会通过 Assembly.Load 再建一个新 Mod 实例。
        // 这里销毁旧场景的浮窗和聊天 HUD 并解绑 UI 事件，不销毁常驻的 MultiplayerCore，让新实例在 OnLoad 时重新接管。
        _settingsView.Dispose();
        _spectatorHud.Dispose();
        _chatHud.Dispose();
        _panel.Dispose();
    }

    public override void OnCreateModSettingUI(Transform parent)
    {
        _settingsView.Build(parent);
    }

    public override void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
    }

    private void OpenPanel()
    {
        if (_core == null)
        {
            ToastStack.Show(L10n.Get("android.mod.toast.enable_first"));
            return;
        }

        _panel.EnsureCreated();
        EnsurePanelBound();
        _panel.SetVisible(true);
    }

    private void TogglePanel()
    {
        if (_core == null)
        {
            ToastStack.Show(L10n.Get("android.mod.toast.enable_first"));
            return;
        }

        _panel.EnsureCreated();
        EnsurePanelBound();
        _panel.Toggle();
    }

    private void LoadOrAttachMultiplayerCore()
    {
        if (_core != null)
        {
            EnsurePanelBound();
            _settingsView.Refresh();
            return;
        }

        // 若上一个场景留下的 MultiplayerCore 仍然存活，直接接管它，保持联机连接不断开且避免重复实例。
        if (MultiplayerCore.Current != null)
        {
            _core = MultiplayerCore.Current;
            _settingsView.ClearInitializeError();
            EnsurePanelBound();
            _settingsView.Refresh();
            DebugLogger.Log(Name, $"[{Name}] 已接管存活的 MultiplayerCore 实例。");
            return;
        }

        Exception initException = null;
        try
        {
            _core = MultiplayerCore.Initialize(options => options.LogTarget = _logTarget);
            if (_core == null)
                initException = MultiplayerCore.LastInitializeException;
        }
        catch (Exception ex)
        {
            _core = null;
            initException = ex;
        }

        if (_core == null)
        {
            string summary = FormatExceptionSummary(initException);
            string fullDetail = initException != null ? initException.ToString() : L10n.Get("android.mod.error.init_null");

            if (initException != null)
                DebugLogger.LogException(Name, $"[{Name}] MultiplayerCore initialize failed", initException);
            else
                DebugLogger.LogError(Name, $"[{Name}] {fullDetail}");

            _settingsView.SetInitializeError(summary, fullDetail);
            ToastStack.Show(L10n.Format("android.mod.toast.init_failed", GetRootCauseLine(initException)), 6f);
            return;
        }

        _settingsView.ClearInitializeError();
        EnsurePanelBound();
        _settingsView.Refresh();
        DebugLogger.Log(Name, $"[{Name}] v{ModVersion} loaded.");
    }

    private void EnsurePanelBound()
    {
        if (_core == null)
            return;

        if (!_panel.IsBound)
            _panel.Bind(_core.MultiplayerClient, _core.MultiplayerServer);
        if (!_chatHud.IsBound)
            _chatHud.Bind(_core.MultiplayerClient);
        if (!_spectatorHud.IsBound)
            _spectatorHud.Bind(_core.MultiplayerClient);
    }

    private void UnloadMultiplayerCore()
    {
        _settingsView.ClearInitializeError();
        _spectatorHud.Dispose();
        _chatHud.Dispose();
        _panel.Dispose();

        MultiplayerCore core = _core ?? MultiplayerCore.Current;
        _core = null;
        if (core != null)
        {
            core.Dispose();
            DebugLogger.Log(Name, $"[{Name}] unloaded.");
        }

        _settingsView.Refresh();
    }

    private static string GetRootCauseLine(Exception ex)
    {
        if (ex == null)
            return L10n.Get("android.mod.error.unknown");

        Exception current = ex;
        int guard = 0;
        while (current.InnerException != null && guard < 16)
        {
            current = current.InnerException;
            guard++;
        }

        return $"{current.GetType().Name}: {current.Message}";
    }

    private static string FormatExceptionSummary(Exception ex)
    {
        if (ex == null)
            return L10n.Get("android.mod.error.no_details");

        var sb = new StringBuilder();
        Exception current = ex;
        int depth = 0;
        while (current != null && depth < 12)
        {
            if (depth > 0)
                sb.Append('\n').Append("---> ");
            sb.Append(current.GetType().FullName).Append(": ").Append(current.Message);
            current = current.InnerException;
            depth++;
        }

        string stack = ex.StackTrace;
        if (!string.IsNullOrEmpty(stack))
        {
            string[] lines = stack.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            int maxLines = lines.Length < 6 ? lines.Length : 6;
            sb.Append('\n').Append(L10n.Get("android.mod.error.stack_trace"));
            for (int i = 0; i < maxLines; i++)
                sb.Append('\n').Append(lines[i].Trim());
        }

        return sb.ToString();
    }
}
