using System;
using System.Collections.ObjectModel;
using FluentUGUI;
using FluentUGUI.Core;
using FluentUGUI.Reactive;
using FluentUGUI.Theme;
using GOILauncher.Multiplayer.Client.Models;
using GOILauncher.Multiplayer.Localization;
using GOILauncher.Multiplayer.Unity;
using MGC.Managers;
using MGC.ModSystem;
using UnityEngine;
using static FluentUGUI.UI;

namespace GOILauncher.Multiplayer.Android.UI;

/// <summary>
/// 游戏内左下角只读聊天消息流 HUD：
/// 仅展示最近若干条消息并在静默后自动淡出，全程完全穿透触控（无 GraphicRaycaster），
/// 打开 MGC 主菜单或联机面板时自动隐藏。
/// </summary>
internal sealed class ChatHudOverlay : IDisposable
{
    private const int HudSortingOrder = 29500;
    private const int MaxVisibleMessages = 5;
    private const float HoldSeconds = 8f;
    private const float FadeSeconds = 1.2f;
    private const float HudWidth = 660f;

    private readonly Func<bool> _isPanelVisible;
    private readonly Signal<UiTheme> _theme = Signal.Of(AndroidTheme.ResolveCurrent());
    private readonly Signal<Color> _bubbleBg = Signal.Of(AndroidTheme.ResolveHudBubbleBackground());
    private readonly ReactiveList<Message> _messages = new();

    private IMultiplayerClient _client;
    private UiRoot _root;
    private GameObject _containerRoot;
    private CanvasGroup _canvasGroup;
    private float _remainingVisible;
    private bool _themeSubscribed;

    public bool IsBound => _client != null;

    public ChatHudOverlay(Func<bool> isPanelVisible)
    {
        _isPanelVisible = isPanelVisible;
    }

    public void Bind(IMultiplayerClient client)
    {
        if (client == null || _client != null)
            throw new InvalidOperationException("ChatHudOverlay: Bind and Unbind must alternate.");

        EnsureCreated();

        _client = client;
        _client.ChatMessageReceived += OnChatMessageReceived;
        _client.ChatHistoryReset += OnChatHistoryReset;
        _client.Disconnected += OnDisconnected;

        SeedRecentMessages();
    }

    public void Unbind()
    {
        if (_client == null)
            return;

        _client.ChatMessageReceived -= OnChatMessageReceived;
        _client.ChatHistoryReset -= OnChatHistoryReset;
        _client.Disconnected -= OnDisconnected;
        _client = null;

        _messages.Clear();
        HideImmediate();
    }

    public void Dispose()
    {
        if (_themeSubscribed)
        {
            ThemeManager.OnThemeChanged -= OnMgcThemeChanged;
            _themeSubscribed = false;
        }

        Unbind();

        _root?.Dispose();
        _root = null;
        _containerRoot = null;
        _canvasGroup = null;
    }

    private void EnsureCreated()
    {
        if (_root != null)
            return;

        _theme.Value = AndroidTheme.ResolveCurrent();
        _bubbleBg.Value = AndroidTheme.ResolveHudBubbleBackground();

        _root = UiRoot.Create(
            BuildRoot(),
            new UiRootOptions
            {
                Name = "GOILauncher_ChatHud",
                SortingOrder = HudSortingOrder,
                ReferenceResolution = new Vector2(1920f, 1080f),
                MatchWidthOrHeight = 0.5f,
                Theme = _theme,
                Font = AndroidTheme.Font,
                DontDestroyOnLoad = false,
                EnsureEventSystem = false,
                // 刻意不挂 GraphicRaycaster：保证游戏内划动挥锤完全穿透，零误触。
                AddGraphicRaycaster = false
            });

        HudDriver driver = _root.CanvasObject.AddComponent<HudDriver>();
        driver.Tick = OnTick;

        if (!_themeSubscribed)
        {
            ThemeManager.OnThemeChanged += OnMgcThemeChanged;
            _themeSubscribed = true;
        }
    }

    private UiNode BuildRoot()
    {
        return Stack(children:
        [
            Card(child: ForEach(_messages, BuildMessageBubble, spacing: 8f))
                .Name("Messages")
                .Bg(Color.clear)
                .Radius(0f)
                .RaycastTarget(false)
                .FitContent(horizontal: false, vertical: true)
                .Width(HudWidth)
                .AnchorAlign(TextAnchor.LowerLeft, offset: new Vector2(30f, 30f))
                .OnMounted(go =>
                {
                    _containerRoot = go;
                    _canvasGroup = go.GetComponent<CanvasGroup>() ?? go.AddComponent<CanvasGroup>();
                    _canvasGroup.interactable = false;
                    _canvasGroup.blocksRaycasts = false;
                    _canvasGroup.alpha = 0f;
                    go.SetActive(false);
                }),
        ]).Fill();
    }

    private UiNode BuildMessageBubble(Message message)
    {
        MessageType type = message != null ? message.Type : MessageType.Player;
        Val<string> text = NeedsLocalization(message)
            ? L10n.Language.Select(_ => FormatLine(message))
            : new Val<string>(FormatLine(message));

        return Card(
            padding: Insets.Symmetric(16f, 8f),
            child: Label(text)
                .Size(23)
                .Color(ResolveMessageTextColor(type))
                .Align(TextAnchor.MiddleLeft)
                .Wrap())
            .Name("HudMsg")
            .Bg(_bubbleBg)
            .Radius(14f)
            .RaycastTarget(false);
    }

    private void SeedRecentMessages()
    {
        _messages.Clear();
        if (_client == null || !_client.IsConnected)
        {
            HideImmediate();
            return;
        }

        ReadOnlyCollection<Message> messages = _client.ChatMessages;
        if (messages == null || messages.Count == 0)
        {
            HideImmediate();
            return;
        }

        // 重开接管连接时，只回显最近 8 秒内的消息，避免旧记录反复弹出。
        DateTime cutoff = DateTime.Now.AddSeconds(-HoldSeconds);
        int start = Math.Max(0, messages.Count - MaxVisibleMessages);
        bool addedAny = false;
        for (int i = start; i < messages.Count; i++)
        {
            if (messages[i] != null && messages[i].DateTime >= cutoff)
            {
                AddMessageRow(messages[i]);
                addedAny = true;
            }
        }

        if (addedAny)
            TriggerVisible();
        else
            HideImmediate();
    }

    private void OnChatMessageReceived(Message message)
    {
        if (message == null || _containerRoot == null)
            return;

        AddMessageRow(message);
        TriggerVisible();
    }

    private void OnChatHistoryReset()
    {
        _messages.Clear();
        HideImmediate();
    }

    private void OnDisconnected(string reason)
    {
        _messages.Clear();
        HideImmediate();
    }

    private void AddMessageRow(Message message)
    {
        while (_messages.Count >= MaxVisibleMessages)
            _messages.RemoveAt(0);

        _messages.Add(message);
    }

    private void TriggerVisible()
    {
        _remainingVisible = HoldSeconds + FadeSeconds;
        UpdateVisibilityAndAlpha(0f);
    }

    private void HideImmediate()
    {
        _remainingVisible = 0f;
        if (_canvasGroup != null)
            _canvasGroup.alpha = 0f;
        if (_containerRoot != null)
            _containerRoot.SetActive(false);
    }

    private void OnTick()
    {
        UpdateVisibilityAndAlpha(Time.unscaledDeltaTime);
    }

    private void UpdateVisibilityAndAlpha(float dt)
    {
        if (_containerRoot == null || _canvasGroup == null)
            return;

        bool suppressed = _client == null
            || !_client.IsConnected
            || _messages.Count == 0
            || ModActionGate.IsMenuOpen
            || (_isPanelVisible != null && _isPanelVisible());

        if (suppressed)
        {
            if (_containerRoot.activeSelf)
                _containerRoot.SetActive(false);
            return;
        }

        if (_remainingVisible <= 0f)
        {
            if (_containerRoot.activeSelf)
                _containerRoot.SetActive(false);
            return;
        }

        _remainingVisible -= dt;
        if (_remainingVisible <= 0f)
        {
            _remainingVisible = 0f;
            _canvasGroup.alpha = 0f;
            _containerRoot.SetActive(false);
            return;
        }

        if (!_containerRoot.activeSelf)
            _containerRoot.SetActive(true);

        _canvasGroup.alpha = _remainingVisible >= FadeSeconds
            ? 1f
            : Mathf.Clamp01(_remainingVisible / FadeSeconds);
    }

    private void OnMgcThemeChanged(ThemeManager.ThemeColors _)
    {
        _theme.Value = AndroidTheme.ResolveCurrent();
        _bubbleBg.Value = AndroidTheme.ResolveHudBubbleBackground();
    }

    private static Color ResolveMessageTextColor(MessageType type)
    {
        switch (type)
        {
            case MessageType.Server:
                return new Color(0.76f, 0.84f, 0.94f, 1f);
            case MessageType.System:
                return new Color(1f, 0.84f, 0.46f, 1f);
            default:
                return new Color(0.96f, 0.97f, 0.99f, 1f);
        }
    }

    internal static bool NeedsLocalization(Message message)
    {
        return message != null && (message.Kind != ChatMessageKind.Text || message.Type != MessageType.Player);
    }

    internal static string ResolveMessageBody(Message message)
    {
        if (message == null)
            return string.Empty;

        switch (message.Kind)
        {
            case ChatMessageKind.EnteredLobby:
                return L10n.Get("chat.system.entered_lobby");
            case ChatMessageKind.EnteredRoom:
                return L10n.Format("chat.system.entered_room", message.Arg0 ?? string.Empty);
            case ChatMessageKind.NotConnected:
                return L10n.Get("chat.system.not_connected");
            case ChatMessageKind.PlayerJoined:
                return L10n.Format("chat.system.player_joined", message.Arg0 ?? string.Empty);
            case ChatMessageKind.PlayerLeft:
                return L10n.Format("chat.system.player_left", message.Arg0 ?? string.Empty);
            default:
                return message.Content ?? string.Empty;
        }
    }

    private static string FormatLine(Message message)
    {
        if (message == null)
            return string.Empty;

        string body = ResolveMessageBody(message);
        switch (message.Type)
        {
            case MessageType.Player:
                return $"{message.Sender}: {body}";
            case MessageType.Server:
                return $"[{L10n.Get("chat.sender.server")}] {body}";
            case MessageType.System:
                return $"[{L10n.Get("chat.sender.system")}] {body}";
            default:
                return body;
        }
    }

    private sealed class HudDriver : MonoBehaviour
    {
        public Action Tick;

        private void Update()
        {
            Tick?.Invoke();
        }
    }
}
