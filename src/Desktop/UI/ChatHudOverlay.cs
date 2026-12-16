using System;
using System.Collections.Generic;
using FluentUGUI;
using FluentUGUI.Core;
using FluentUGUI.Reactive;
using FluentUGUI.Theme;
using GOILauncher.Multiplayer.Client.Models;
using GOILauncher.Multiplayer.Localization;
using GOILauncher.Multiplayer.Unity;
using UnityEngine;
using UnityEngine.UI;
using static FluentUGUI.UI;

namespace GOILauncher.Multiplayer.UI;

/// <summary>
/// 桌面端聊天 HUD：
/// 被动模式不拦截鼠标且空闲 6 秒后渐隐；按回车进入输入态（展开输入框并聚焦），按 Esc 或点击外部退回被动模式。
/// </summary>
internal sealed class ChatHudOverlay : IDisposable
{
    private const int HudSortingOrder = 30100;
    private const float PassiveVisibleSeconds = 6f;
    private const float PassiveFadeSeconds = 0.75f;

    private static readonly Color MessageScrimColor = new(0.05f, 0.06f, 0.08f, 0.56f);
    private static readonly Color ActiveScrimColor = new(0.05f, 0.06f, 0.08f, 0.76f);

    private readonly ISignal<UiTheme> _theme;
    private readonly Func<bool> _blocksShortcuts;
    private readonly ReactiveList<Message> _messages = new();
    private readonly Signal<string> _inputText = Signal.Of(string.Empty);
    private readonly Signal<bool> _isActiveMode = Signal.Of(false);

    private IMultiplayerClient _client;
    private UiRoot _root;
    private CanvasGroup _canvasGroup;
    private RectTransform _hudPanelRect;
    private RectTransform _scrollViewRect;
    private ScrollRect _scrollRect;
    private InputField _inputField;

    private int _lastMessageCount;
    private float _lastPassiveActivityTime;
    private bool _disposed;

    public bool IsActiveMode => _isActiveMode.Value;

    public bool IsVisible => _root != null && _root.IsVisible;

    public event Action<bool> ActiveModeChanged;

    public ChatHudOverlay(ISignal<UiTheme> theme, Func<bool> blocksShortcuts)
    {
        _theme = theme ?? throw new ArgumentNullException(nameof(theme));
        _blocksShortcuts = blocksShortcuts;
    }

    public void EnsureCreated()
    {
        if (_root != null || _disposed)
            return;

        _root = UiRoot.Create(
            BuildRoot(),
            new UiRootOptions
            {
                Name = "GOILauncher_ChatHud",
                SortingOrder = HudSortingOrder,
                ReferenceResolution = new Vector2(1920f, 1080f),
                MatchWidthOrHeight = 0.5f,
                Theme = _theme,
                DontDestroyOnLoad = true,
                EnsureEventSystem = false
            });

        _root.SetVisible(false);
    }

    public void Bind(IMultiplayerClient client)
    {
        if (client == null || _client != null)
            throw new InvalidOperationException("ChatHudOverlay: Bind and Unbind must alternate.");

        _client = client;
        _client.ChatMessageReceived += OnChatMessageReceived;
        _client.ChatHistoryReset += OnChatHistoryReset;
        RefreshMessages(autoScroll: true);
    }

    public void Unbind()
    {
        if (_client == null)
            return;

        _client.ChatMessageReceived -= OnChatMessageReceived;
        _client.ChatHistoryReset -= OnChatHistoryReset;
        _client = null;
        SetActiveMode(false);
        _inputText.Value = string.Empty;
        RefreshMessages(autoScroll: false);
    }

    public void SetVisible(bool visible)
    {
        if (_disposed)
            return;

        if (visible)
        {
            EnsureCreated();
            _root.SetVisible(true);
            if (!IsActiveMode)
                ShowPassiveNow();
            return;
        }

        if (_root == null)
            return;

        if (IsActiveMode)
            SetActiveMode(false);
        _root.SetVisible(false);
    }

    public void ExitActiveMode()
    {
        if (IsActiveMode)
            SetActiveMode(false);
    }

    /// <summary>驱动聊天 HUD 输入与淡出，返回本帧是否消费了 Esc 键。</summary>
    public bool Tick()
    {
        if (_root == null || !_root.IsVisible)
            return false;

        if (_blocksShortcuts != null && _blocksShortcuts())
        {
            if (IsActiveMode)
                SetActiveMode(false);
            UpdatePassiveFade();
            return false;
        }

        if (!IsActiveMode)
        {
            if (UiRoot.IsTextInputFocused)
            {
                UpdatePassiveFade();
                return false;
            }

            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
            {
                SetActiveMode(true);
                return false;
            }

            UpdatePassiveFade();
            return false;
        }

        if (Input.GetKeyDown(KeyCode.Escape))
        {
            SetActiveMode(false);
            return true;
        }

        if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
        {
            OnSendClicked();
            return false;
        }

        if (Input.GetMouseButtonDown(0) && !IsPointerInside(_hudPanelRect))
            SetActiveMode(false);

        return false;
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _root?.Dispose();
        _root = null;
    }

    private UiNode BuildRoot()
    {
        Computed<Color> panelBg = _isActiveMode.Select(active => active ? ActiveScrimColor : MessageScrimColor);

        return Stack(children:
        [
            Card(
                padding: Insets.All(10f),
                child: Column(spacing: 8f, children:
                [
                    FluentUGUI.UI.ScrollView(spacing: 4f, padding: Insets.Symmetric(6f, 4f), children:
                    [
                        ForEach(_messages, BuildMessageRow, spacing: 4f),
                    ])
                    .OnMounted(go =>
                    {
                        _scrollViewRect = go.GetComponent<RectTransform>();
                        _scrollRect = go.GetComponent<ScrollRect>();
                    })
                    .Flex(1),

                    Row(spacing: 8f, crossAlign: CrossAxisAlign.Center, children:
                    [
                        TextInput(_inputText, placeholder: L10n.Text("chat.hud.placeholder"))
                            .Height(36f)
                            .OnMounted(go => _inputField = go.GetComponent<InputField>())
                            .Flex(1),
                        Button(L10n.Text("chat.send"), OnSendClicked)
                            .Primary()
                            .Size(76f, 36f),
                    ]).Visible(_isActiveMode),
                ]))
                .Name("ChatHudPanel")
                .Bg(panelBg)
                .Radius(12f)
                .OnMounted(go =>
                {
                    _hudPanelRect = go.GetComponent<RectTransform>();
                    _canvasGroup = go.GetComponent<CanvasGroup>() ?? go.AddComponent<CanvasGroup>();
                    _canvasGroup.alpha = 0f;
                    _canvasGroup.blocksRaycasts = false;
                })
                .AnchorAlign(TextAnchor.LowerLeft, offset: new Vector2(24f, 120f), size: new Vector2(560f, 300f)),
        ]).Fill();
    }

    private UiNode BuildMessageRow(Message message)
    {
        MessageType type = message != null ? message.Type : MessageType.Player;
        Val<string> text = NeedsLocalization(message)
            ? L10n.Language.Select(_ => FormatLine(message))
            : new Val<string>(FormatLine(message));

        return Label(text)
            .Size(14)
            .Color(ResolveMessageTextColor(type))
            .Wrap()
            .LineSpacing(1.15f);
    }

    private static bool NeedsLocalization(Message message) =>
        message != null && (message.Kind != ChatMessageKind.Text || message.Type != MessageType.Player);

    private static Color ResolveMessageTextColor(MessageType type) => type switch
    {
        MessageType.System => new Color(0.95f, 0.80f, 0.42f, 1f),
        MessageType.Server => new Color(0.76f, 0.84f, 0.94f, 1f),
        _ => new Color(0.95f, 0.96f, 0.98f, 1f)
    };

    private static string FormatLine(Message message)
    {
        if (message == null)
            return string.Empty;

        string body = ResolveMessageBody(message);
        return message.Type switch
        {
            MessageType.Player => $"[{message.Sender}] {body}",
            MessageType.Server => $"[{L10n.Get("chat.sender.server")}] {body}",
            MessageType.System => $"[{L10n.Get("chat.sender.system")}] {body}",
            _ => body
        };
    }

    private static string ResolveMessageBody(Message message) => message.Kind switch
    {
        ChatMessageKind.EnteredLobby => L10n.Get("chat.system.entered_lobby"),
        ChatMessageKind.EnteredRoom => L10n.Format("chat.system.entered_room", message.Arg0 ?? string.Empty),
        ChatMessageKind.NotConnected => L10n.Get("chat.system.not_connected"),
        ChatMessageKind.PlayerJoined => L10n.Format("chat.system.player_joined", message.Arg0 ?? string.Empty),
        ChatMessageKind.PlayerLeft => L10n.Format("chat.system.player_left", message.Arg0 ?? string.Empty),
        _ => message.Content ?? string.Empty
    };

    private void OnSendClicked()
    {
        if (_client == null)
            return;

        string text = (_inputText.Value ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(text))
            return;

        _client.SendMessage(MessageType.Player, text);
        _inputText.Value = string.Empty;
        FocusInput();
    }

    private void OnChatHistoryReset()
    {
        _inputText.Value = string.Empty;
        RefreshMessages(autoScroll: false);
    }

    private void OnChatMessageReceived(Message message)
    {
        bool shouldAutoScroll = !IsPointerInside(_scrollViewRect);
        RefreshMessages(shouldAutoScroll);
    }

    private void RefreshMessages(bool autoScroll)
    {
        IList<Message> source = _client?.ChatMessages;
        int currentCount = source?.Count ?? 0;
        bool hasNewMessages = currentCount > _lastMessageCount;

        if (currentCount == 0)
        {
            _messages.Clear();
        }
        else if (_messages.Count == currentCount - 1)
        {
            // 常规增量追加：避免整表重建闪烁。
            _messages.Add(source[currentCount - 1]);
        }
        else
        {
            _messages.ReplaceAll(source);
        }

        _lastMessageCount = currentCount;

        if (hasNewMessages)
        {
            if (autoScroll)
                ScrollToBottom();
            ShowPassiveNow();
        }
    }

    private void ScrollToBottom()
    {
        if (_scrollRect == null || _scrollRect.content == null)
            return;

        Canvas.ForceUpdateCanvases();
        LayoutRebuilder.ForceRebuildLayoutImmediate(_scrollRect.content);
        _scrollRect.verticalNormalizedPosition = 0f;
    }

    private void SetActiveMode(bool active)
    {
        bool changed = _isActiveMode.Value != active;
        _isActiveMode.Value = active;

        if (_canvasGroup != null)
        {
            _canvasGroup.alpha = 1f;
            _canvasGroup.blocksRaycasts = active;
        }

        if (active)
        {
            UiRoot.EnsureEventSystemExists();
            FocusInput();
        }
        else
        {
            if (_inputField != null && _inputField.isFocused)
                _inputField.DeactivateInputField();
            ShowPassiveNow();
        }

        if (changed)
            ActiveModeChanged?.Invoke(active);
    }

    private void FocusInput()
    {
        if (_inputField == null)
            return;

        _inputField.Select();
        _inputField.ActivateInputField();
    }

    private void ShowPassiveNow()
    {
        _lastPassiveActivityTime = Time.unscaledTime;
        if (_canvasGroup != null)
            _canvasGroup.alpha = _messages.Count > 0 || IsActiveMode ? 1f : 0f;
    }

    private void UpdatePassiveFade()
    {
        if (_canvasGroup == null)
            return;

        if (_messages.Count == 0)
        {
            _canvasGroup.alpha = 0f;
            return;
        }

        float elapsed = Time.unscaledTime - _lastPassiveActivityTime;
        if (elapsed <= PassiveVisibleSeconds)
        {
            _canvasGroup.alpha = 1f;
            return;
        }

        float progress = PassiveFadeSeconds > 0f
            ? Mathf.Clamp01((elapsed - PassiveVisibleSeconds) / PassiveFadeSeconds)
            : 1f;
        _canvasGroup.alpha = 1f - progress;
    }

    private static bool IsPointerInside(RectTransform rect) =>
        rect != null && RectTransformUtility.RectangleContainsScreenPoint(rect, Input.mousePosition);
}
