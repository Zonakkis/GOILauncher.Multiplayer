using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using GOILauncher.Multiplayer.Client.Models;
using GOILauncher.Multiplayer.Core.Data.Models;
using GOILauncher.Multiplayer.Unity;
using MGC.Managers;
using MGC.ModSystem;
using MGC.UI.Controls;
using UnityEngine;
using UnityEngine.UI;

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

    private IMultiplayerClient _client;
    private GameObject _canvasRoot;
    private GameObject _containerRoot;
    private CanvasGroup _canvasGroup;
    private readonly List<HudRow> _rows = new List<HudRow>();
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

        ClearRows();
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

        if (_canvasRoot != null)
        {
            _canvasRoot.SetActive(false);
            UnityEngine.Object.Destroy(_canvasRoot);
            _canvasRoot = null;
        }

        _containerRoot = null;
        _canvasGroup = null;
        _rows.Clear();
    }

    private void EnsureCreated()
    {
        if (_canvasRoot != null)
            return;

        _canvasRoot = new GameObject("GOILauncher_ChatHud");
        Canvas canvas = _canvasRoot.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = HudSortingOrder;

        CanvasScaler scaler = _canvasRoot.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        // 刻意不挂 GraphicRaycaster：保证游戏内划动挥锤完全穿透，零误触。

        HudDriver driver = _canvasRoot.AddComponent<HudDriver>();
        driver.Tick = OnTick;

        _containerRoot = MobileUiKit.CreateNode("Messages", _canvasRoot.transform);
        RectTransform rt = _containerRoot.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0f, 0f);
        rt.anchorMax = new Vector2(0f, 0f);
        rt.pivot = new Vector2(0f, 0f);
        rt.anchoredPosition = new Vector2(30f, 30f);
        rt.sizeDelta = new Vector2(HudWidth, 0f);

        MobileUiKit.AddVerticalLayout(
            _containerRoot,
            spacing: 8f,
            controlHeight: true,
            forceExpandHeight: false,
            childAlignment: TextAnchor.LowerLeft);

        ContentSizeFitter fitter = _containerRoot.AddComponent<ContentSizeFitter>();
        fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        _canvasGroup = _containerRoot.AddComponent<CanvasGroup>();
        _canvasGroup.interactable = false;
        _canvasGroup.blocksRaycasts = false;
        _canvasGroup.alpha = 0f;

        _containerRoot.SetActive(false);

        if (!_themeSubscribed)
        {
            ThemeManager.OnThemeChanged += OnMgcThemeChanged;
            _themeSubscribed = true;
        }
    }

    private void SeedRecentMessages()
    {
        ClearRows();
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
        ClearRows();
        HideImmediate();
    }

    private void OnDisconnected(string reason)
    {
        ClearRows();
        HideImmediate();
    }

    private void AddMessageRow(Message message)
    {
        while (_rows.Count >= MaxVisibleMessages)
        {
            HudRow oldest = _rows[0];
            _rows.RemoveAt(0);
            if (oldest.Root != null)
            {
                oldest.Root.SetActive(false);
                UnityEngine.Object.Destroy(oldest.Root);
            }
        }

        Color bgColor = ResolveBubbleBackground();
        Color textColor = ResolveMessageTextColor(message.Type);

        RoundedRect bubble = MobileUiKit.CreateRoundedPanel(
            "HudMsg",
            _containerRoot.transform,
            bgColor,
            radius: 14f,
            strokeWidth: 0f,
            strokeColor: null,
            raycastTarget: false);
        MobileUiKit.AddVerticalLayout(bubble.gameObject, spacing: 0f, padLeft: 16, padRight: 16, padTop: 8, padBottom: 8, forceExpandHeight: false);
        MobileUiKit.SetLayout(bubble.gameObject, flexibleWidth: 1f, flexibleHeight: 0f);

        Text label = MobileUiKit.CreateText(
            "Text",
            bubble.transform,
            FormatLine(message),
            fontSize: 23,
            color: textColor,
            alignment: TextAnchor.MiddleLeft,
            fontStyle: FontStyle.Normal,
            wrap: true);
        ContentSizeFitter textFitter = label.gameObject.AddComponent<ContentSizeFitter>();
        textFitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        textFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        MobileUiKit.SetLayout(label.gameObject, flexibleWidth: 1f, flexibleHeight: 0f);

        _rows.Add(new HudRow
        {
            Root = bubble.gameObject,
            Background = bubble,
            Label = label,
            Type = message.Type
        });
    }

    private void ClearRows()
    {
        for (int i = _rows.Count - 1; i >= 0; i--)
        {
            if (_rows[i].Root != null)
            {
                _rows[i].Root.SetActive(false);
                UnityEngine.Object.Destroy(_rows[i].Root);
            }
        }
        _rows.Clear();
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
            || _rows.Count == 0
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
        Color bgColor = ResolveBubbleBackground();
        for (int i = 0; i < _rows.Count; i++)
        {
            if (_rows[i].Background != null)
                _rows[i].Background.SetFill(bgColor);
            if (_rows[i].Label != null)
                _rows[i].Label.color = ResolveMessageTextColor(_rows[i].Type);
        }
    }

    private static Color ResolveBubbleBackground()
    {
        try
        {
            ThemeManager.ThemeColors current = ThemeManager.Current;
            if (ThemeManager.IsThemed && current != null)
            {
                Color bg = current.CardItemBg;
                bg.a = 0.72f;
                return bg;
            }
        }
        catch
        {
        }

        // 默认浅色主题下采用深色半透明底，在雪山亮背景与夜空暗背景上都能看清。
        return new Color(0.08f, 0.10f, 0.14f, 0.62f);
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

    private static string FormatLine(Message message)
    {
        switch (message.Type)
        {
            case MessageType.Player:
                return $"{message.Sender}: {message.Content}";
            case MessageType.Server:
                return $"[服务器] {message.Content}";
            case MessageType.System:
                return $"[系统] {message.Content}";
            default:
                return message.Content ?? string.Empty;
        }
    }

    private sealed class HudRow
    {
        public GameObject Root;
        public RoundedRect Background;
        public Text Label;
        public MessageType Type;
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
