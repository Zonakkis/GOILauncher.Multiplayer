using System.IO;
using System.Reflection;
using BepInEx;
using BepInEx.Logging;
using FluentUGUI;
using FluentUGUI.Reactive;
using FluentUGUI.Theme;
using GOILauncher.Multiplayer.Localization;
using GOILauncher.Multiplayer.UI;
using GOILauncher.Multiplayer.UI.Config;
using GOILauncher.Multiplayer.Unity;
using GOILauncher.Multiplayer.Updating;
using HarmonyLib;
using NLog.Targets;
using UnityEngine;

namespace GOILauncher.Multiplayer;

[BepInPlugin(MyPluginInfo.PLUGIN_GUID, MyPluginInfo.PLUGIN_NAME, MyPluginInfo.PLUGIN_VERSION)]
public class Plugin : BaseUnityPlugin
{
    internal static new ManualLogSource Logger;
    private static Plugin _instance;

    private Harmony _harmony;
    private MultiplayerSettings _settings;
    private Target _logTarget;
    private DesktopUpdateService _updateService;
    private MultiplayerCore _core;

    private Signal<UiTheme> _theme;
    private MultiplayerOverlay _multiplayerOverlay;
    private ChatHudOverlay _chatHudOverlay;
    private PlayerListOverlay _playerListOverlay;
    private SpectatorHudOverlay _spectatorHudOverlay;

    private Rigidbody2D _blockedCursorBody;
    private bool _cursorUnlockedByUi;
    private CursorLockMode _savedCursorLockMode = CursorLockMode.None;
    private bool _savedCursorVisible = true;
    private int _escapeConsumedFrame = -1;
    private bool _pendingInitialLoad;
    private bool _hasAutoCheckedOnFirstOpen;

    private void Awake()
    {
        Application.runInBackground = true;
        _instance = this;
        Logger = base.Logger;
        Logger.LogInfo($"{MyPluginInfo.PLUGIN_GUID} is loading...");

        PatchGameMenuEscape();

        _settings = new MultiplayerSettings(Config);
        L10n.SetLanguage(_settings.Language);
        _logTarget = new BepInExTarget(Logger);
        _theme = Signal.Of(MultiplayerOverlay.ResolveTheme(_settings.Theme));
        _updateService = CreateUpdateService();

        _multiplayerOverlay = new MultiplayerOverlay(_settings, _updateService, _theme);
        _chatHudOverlay = new ChatHudOverlay(_theme, () => _multiplayerOverlay != null && _multiplayerOverlay.BlocksGameplayShortcuts);
        _playerListOverlay = new PlayerListOverlay(_theme);
        _spectatorHudOverlay = new SpectatorHudOverlay(_theme);

        _multiplayerOverlay.LoadToggled += OnLoadToggled;
        _multiplayerOverlay.HideServerPageToggled += OnHideServerPageToggled;
        _multiplayerOverlay.VisibilityChanged += OnOverlayVisibilityChanged;
        _chatHudOverlay.ActiveModeChanged += OnChatActiveModeChanged;

        // Unity 6 + BepInEx 5 默认在 Application..cctor 期间执行插件 Awake，此时引擎 Start 队列尚未就绪，
        // 在此阶段 AddComponent 任何带 Start() 的 MonoBehaviour（如 GameManager / UGUI）会触发原生崩溃。
        // 将首次自动加载延后到首帧 Update 执行，同时保持 Plugin 自身不定义 Start()。
        _pendingInitialLoad = _settings.Enabled;
        if (!_pendingInitialLoad)
        {
            SyncLoadedState();
            ApplyCursorState();
        }
        Logger.LogInfo($"{MyPluginInfo.PLUGIN_GUID} is loaded!");
    }

    private void OnLoadToggled(bool load)
    {
        _pendingInitialLoad = false;

        if (load)
            Load();
        else
            Unload();

        SyncLoadedState();
    }

    private void OnHideServerPageToggled(bool hide)
    {
        _multiplayerOverlay?.SetServerPageVisible(!hide);
    }

    private void OnOverlayVisibilityChanged(bool visible)
    {
        if (visible)
        {
            _chatHudOverlay?.ExitActiveMode();
            _playerListOverlay?.SetVisible(false);

            if (!_hasAutoCheckedOnFirstOpen)
            {
                _hasAutoCheckedOnFirstOpen = true;
                if (_settings.AutoCheckUpdates)
                    _updateService?.CheckForUpdates(userInitiated: false);
            }
        }

        ApplyCursorState();
    }

    private void OnChatActiveModeChanged(bool active)
    {
        ApplyCursorState();
    }

    private void SyncLoadedState()
    {
        bool loaded = _core != null;
        _settings.SetEnabled(loaded);
        _multiplayerOverlay?.SetLoaded(loaded);
        ApplyMultiplayerUiState(loaded);
    }

    private void Load()
    {
        if (_core != null)
            return;

        _core = MultiplayerCore.Initialize(options => options.LogTarget = _logTarget);
        if (_core == null)
            return;

        IMultiplayerClient client = _core.MultiplayerClient;
        IMultiplayerServer server = _core.MultiplayerServer;
        _multiplayerOverlay.Bind(client, server);
        _chatHudOverlay.Bind(client);
        _playerListOverlay.Bind(client);
        _spectatorHudOverlay.Bind(client);
        ApplyMultiplayerUiState(true);
    }

    private void Unload()
    {
        if (_core == null)
            return;

        _multiplayerOverlay.Unbind();
        _chatHudOverlay.Unbind();
        _playerListOverlay.Unbind();
        _spectatorHudOverlay.Unbind();
        ApplyMultiplayerUiState(false);

        _core.Dispose();
        _core = null;
    }

    private void Update()
    {
        if (_multiplayerOverlay == null || _playerListOverlay == null || _chatHudOverlay == null)
            return;

        if (_pendingInitialLoad)
        {
            _pendingInitialLoad = false;
            Load();
            SyncLoadedState();
            ApplyCursorState();
        }

        _updateService?.Tick();

        // F2 不看联机加没加载：关着也能打开设置页重新启用。
        if (Input.GetKeyDown(KeyCode.F2))
        {
            _multiplayerOverlay.SetVisible(!_multiplayerOverlay.IsVisible);
            ApplyCursorState();
        }

        if (_multiplayerOverlay.HandleKeyboard())
            _escapeConsumedFrame = Time.frameCount;

        if (_chatHudOverlay.Tick())
            _escapeConsumedFrame = Time.frameCount;

        _playerListOverlay.Tick();

        if (_core == null)
        {
            if (_playerListOverlay.IsVisible)
                _playerListOverlay.SetVisible(false);

            ApplyCursorState();
            return;
        }

        if (_multiplayerOverlay.BlocksGameplayShortcuts || UiRoot.IsTextInputFocused)
        {
            if (_playerListOverlay.IsVisible)
                _playerListOverlay.SetVisible(false);

            ApplyCursorState();
            return;
        }

        if (Input.GetKeyDown(KeyCode.Tab))
        {
            _playerListOverlay.SetVisible(true);
            ApplyCursorState();
        }
        else if (Input.GetKeyUp(KeyCode.Tab))
        {
            _playerListOverlay.SetVisible(false);
            ApplyCursorState();
        }

        HandleSpectatorShortcuts();

        ApplyCursorState();
    }

    private void HandleSpectatorShortcuts()
    {
        IMultiplayerClient client = _core?.MultiplayerClient;
        if (client == null || !client.IsSpectating)
            return;

        if (_chatHudOverlay.IsActiveMode)
            return;

        if (Input.GetKeyDown(KeyCode.Escape))
        {
            client.StopSpectating();
            _escapeConsumedFrame = Time.frameCount;
            return;
        }

        if (Input.GetKeyDown(KeyCode.LeftArrow) || Input.GetKeyDown(KeyCode.A))
        {
            client.SwitchSpectateTarget(-1);
        }
        else if (Input.GetKeyDown(KeyCode.RightArrow) || Input.GetKeyDown(KeyCode.D))
        {
            client.SwitchSpectateTarget(1);
        }
    }

    private void LateUpdate()
    {
        // 在游戏逻辑 Update 之后再次兜底系统鼠标解锁，防止游戏把光标重新锁回去。
        if (_cursorUnlockedByUi)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
    }

    private void OnDisable()
    {
        RestoreCursorState();
        ApplyCursorPhysicsState(false);
    }

    private void OnDestroy()
    {
        _pendingInitialLoad = false;
        _hasAutoCheckedOnFirstOpen = false;
        RestoreCursorState();
        ApplyCursorPhysicsState(false);

        if (_multiplayerOverlay != null)
        {
            _multiplayerOverlay.LoadToggled -= OnLoadToggled;
            _multiplayerOverlay.HideServerPageToggled -= OnHideServerPageToggled;
            _multiplayerOverlay.VisibilityChanged -= OnOverlayVisibilityChanged;
        }

        if (_chatHudOverlay != null)
            _chatHudOverlay.ActiveModeChanged -= OnChatActiveModeChanged;

        Unload();

        _multiplayerOverlay?.Dispose();
        _chatHudOverlay?.Dispose();
        _playerListOverlay?.Dispose();
        _spectatorHudOverlay?.Dispose();
        _updateService?.Dispose();
        _updateService = null;

        _harmony?.UnpatchSelf();
        _harmony = null;
        if (_instance == this)
            _instance = null;
    }

    private DesktopUpdateService CreateUpdateService()
    {
        string pluginDir = Path.GetDirectoryName(Info.Location);
        if (string.IsNullOrWhiteSpace(pluginDir))
            pluginDir = Path.Combine(Paths.PluginPath, "GOILauncher.Multiplayer");

        DesktopUpdateOptions options = new()
        {
            CurrentVersion = MyPluginInfo.PLUGIN_VERSION,
            BepInExCachePath = Paths.CachePath,
            BepInExPatcherPath = Paths.PatcherPluginPath,
            PluginInstallDir = pluginDir,
            GetMirrorPrefix = () => _settings.UpdateMirrorPrefix,
            GetCustomFeedUrl = () => _settings.UpdateFeedUrl,
            LogInfo = msg => Logger?.LogInfo("[Updater] " + msg),
            LogWarning = msg => Logger?.LogWarning("[Updater] " + msg),
        };

        return new DesktopUpdateService(
            options,
            new UnityUpdateHttpClient($"{MyPluginInfo.PLUGIN_NAME}/{MyPluginInfo.PLUGIN_VERSION}"));
    }

    private void PatchGameMenuEscape()
    {
        try
        {
            MethodInfo toggleMenu = AccessTools.Method(typeof(SettingsManager), nameof(SettingsManager.ToggleMenu));
            if (toggleMenu == null)
                return;

            _harmony = new Harmony(MyPluginInfo.PLUGIN_GUID);
            MethodInfo prefix = AccessTools.Method(typeof(Plugin), nameof(PrefixSettingsManagerToggleMenu));
            _harmony.Patch(toggleMenu, prefix: new HarmonyMethod(prefix));
        }
        catch (System.Exception ex)
        {
            Logger.LogWarning("Failed to patch SettingsManager.ToggleMenu for Escape suppression: " + ex.Message);
        }
    }

    private static bool PrefixSettingsManagerToggleMenu()
    {
        Plugin plugin = _instance;
        if (plugin == null)
            return true;

        // 当本 Mod 面板或聊天输入正在显示，或本帧刚用 Esc 关闭了它们时，阻止同一帧 Esc 顺带打开游戏设置菜单。
        bool suppress =
            (plugin._multiplayerOverlay != null && plugin._multiplayerOverlay.IsVisible)
            || (plugin._chatHudOverlay != null && plugin._chatHudOverlay.IsActiveMode)
            || plugin._escapeConsumedFrame == Time.frameCount;

        return !suppress;
    }

    private void ApplyMultiplayerUiState(bool loaded)
    {
        _chatHudOverlay?.SetVisible(loaded);

        if (!loaded && _playerListOverlay != null && _playerListOverlay.IsVisible)
            _playerListOverlay.SetVisible(false);
    }

    private void ApplyCursorState()
    {
        bool shouldUnlock = ShouldUnlockCursor();

        if (shouldUnlock)
            UiRoot.EnsureEventSystemExists();

        // 刚体屏蔽每帧校验：UI 开着切场景时会生成新 Cursor 物体。
        ApplyCursorPhysicsState(isActiveAndEnabled && shouldUnlock);

        if (shouldUnlock)
        {
            if (!_cursorUnlockedByUi)
            {
                _savedCursorLockMode = Cursor.lockState;
                _savedCursorVisible = Cursor.visible;
                _cursorUnlockedByUi = true;
            }

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
        else
        {
            RestoreCursorState();
        }
    }

    private void RestoreCursorState()
    {
        if (!_cursorUnlockedByUi)
            return;

        _cursorUnlockedByUi = false;
        Cursor.lockState = _savedCursorLockMode;
        Cursor.visible = _savedCursorVisible;
    }

    private void ApplyCursorPhysicsState(bool blocked)
    {
        IGameManager gameManager = _core?.GameManager;
        GameObject cursor = blocked && gameManager != null ? gameManager.Cursor : null;
        Rigidbody2D cursorBody = cursor != null ? cursor.GetComponent<Rigidbody2D>() : null;

        if (_blockedCursorBody != null && _blockedCursorBody != cursorBody && !_blockedCursorBody.simulated)
            _blockedCursorBody.simulated = true;

        _blockedCursorBody = cursorBody;
        if (cursorBody != null && cursorBody.simulated)
            cursorBody.simulated = false;
    }

    private bool ShouldUnlockCursor()
    {
        return (_multiplayerOverlay != null && _multiplayerOverlay.IsVisible)
            || IsPlayerListMouseRequested()
            || (_chatHudOverlay != null && _chatHudOverlay.IsActiveMode);
    }

    // 玩家列表只是展示，按住 Tab 时游戏输入照常；Tab + Space 才交出鼠标用于点传送按钮。
    private bool IsPlayerListMouseRequested()
    {
        return _playerListOverlay != null
            && _playerListOverlay.IsVisible
            && Input.GetKey(KeyCode.Space);
    }
}
