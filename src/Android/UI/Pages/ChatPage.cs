using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using GOILauncher.Multiplayer.Android.Config;
using GOILauncher.Multiplayer.Client.Models;
using GOILauncher.Multiplayer.Core.Data.Models;
using GOILauncher.Multiplayer.Unity;
using MGC.UI.Controls;
using UnityEngine;
using UnityEngine.UI;

namespace GOILauncher.Multiplayer.Android.UI.Pages;

/// <summary>
/// MGC 风格房间聊天页：直接从 <see cref="IMultiplayerClient.ChatMessages"/> 渲染系统消息列表，不维护独立消息副本。
/// </summary>
internal sealed class ChatPage : IAndroidPage
{
    private readonly Action<string> _showToast;

    private IMultiplayerClient _client;
    private Text _pageTitle;
    private Text _roomBadgeText;
    private RoundedRect _messageCardBg;
    private ScrollRect _scrollRect;
    private Transform _listContent;
    private Text _emptyText;
    private InputField _messageInput;
    private RoundedRect _messageInputBg;
    private Button _sendButton;
    private RoundedRect _sendBg;
    private Text _sendLabel;
    private readonly List<MessageRow> _rows = new List<MessageRow>();

    public string Title => "房间聊天";

    public GameObject Root { get; private set; }

    public ChatPage(Action<string> showToast)
    {
        _showToast = showToast;
    }

    public void CreateContent(Transform parent)
    {
        MgcPalette theme = AndroidTheme.Current;

        Root = MobileUiKit.CreateNode("ChatPage", parent);
        MobileUiKit.Stretch(Root);
        MobileUiKit.AddVerticalLayout(Root, spacing: 14f, padTop: 6, padBottom: 6, forceExpandHeight: false);

        // 顶部栏
        GameObject header = MobileUiKit.CreateNode("Header", Root.transform);
        MobileUiKit.AddHorizontalLayout(header, spacing: 16f, forceExpandHeight: false, childAlignment: TextAnchor.MiddleLeft);
        MobileUiKit.SetLayout(header, minHeight: 50f, preferredHeight: 50f, flexibleHeight: 0f);

        _pageTitle = MobileUiKit.CreateText("SectionTitle", header.transform, "房间聊天", 28, theme.TextPrimary, TextAnchor.MiddleLeft, FontStyle.Bold);
        MobileUiKit.SetLayout(_pageTitle.gameObject, minWidth: 140f, preferredWidth: 150f, flexibleWidth: 0f, minHeight: 46f, preferredHeight: 46f, flexibleHeight: 0f);

        _roomBadgeText = MobileUiKit.CreateText("RoomName", header.transform, string.Empty, 23, theme.TextSecondary, TextAnchor.MiddleRight);
        MobileUiKit.SetLayout(_roomBadgeText.gameObject, flexibleWidth: 1f, minHeight: 42f, preferredHeight: 42f, flexibleHeight: 0f);

        // 消息列表圆角卡片
        _messageCardBg = MobileUiKit.CreateRoundedPanel("MessageCard", Root.transform, theme.CardBg,
            radius: 18f, strokeWidth: 0f, strokeColor: null, raycastTarget: false);
        MobileUiKit.AddVerticalLayout(_messageCardBg.gameObject, spacing: 0f, padLeft: 18, padRight: 18, padTop: 14, padBottom: 14, forceExpandHeight: true);
        MobileUiKit.SetLayout(_messageCardBg.gameObject, minHeight: 200f, flexibleWidth: 1f, flexibleHeight: 1f);

        _scrollRect = MobileUiKit.CreateVerticalScrollView("ChatScrollView", _messageCardBg.transform, out _listContent, spacing: 10f, padding: 6);

        _emptyText = MobileUiKit.CreateText("EmptyState", _listContent, string.Empty, 24, theme.TextSecondary, TextAnchor.MiddleCenter);
        MobileUiKit.SetLayout(_emptyText.gameObject, minHeight: 120f, preferredHeight: 120f, flexibleWidth: 1f, flexibleHeight: 0f);

        // 底部输入行
        GameObject inputRow = MobileUiKit.CreateNode("InputRow", Root.transform);
        MobileUiKit.AddHorizontalLayout(inputRow, spacing: 14f, forceExpandHeight: false, childAlignment: TextAnchor.MiddleLeft);
        MobileUiKit.SetLayout(inputRow, minHeight: 62f, preferredHeight: 62f, flexibleHeight: 0f);

        _messageInput = MobileUiKit.CreateRoundedInputField("ChatInput", inputRow.transform, "输入聊天内容...",
            string.Empty, out _messageInputBg, fontSize: 25, height: 62f, radius: 18f);

        _sendButton = MobileUiKit.CreateRoundedButton("SendButton", inputRow.transform, "发送", theme.Highlight,
            OnSendClicked, out _sendBg, out _sendLabel,
            fontSize: 25, width: 144f, height: 62f, radius: 22f, textColor: theme.TextOnHighlight);

        RebuildMessages();
        Refresh();
    }

    public void ApplyTheme(MgcPalette theme)
    {
        if (Root == null)
            return;

        _pageTitle.color = theme.TextPrimary;
        _roomBadgeText.color = theme.TextSecondary;
        _messageCardBg.SetFill(theme.CardBg);
        _emptyText.color = theme.TextSecondary;

        _messageInputBg.SetFill(theme.InputBg);
        _messageInput.caretColor = theme.TextPrimary;
        if (_messageInput.textComponent != null)
            _messageInput.textComponent.color = theme.TextPrimary;
        if (_messageInput.placeholder is Text ph)
            ph.color = theme.TextSecondary;

        _sendBg.SetFill(theme.Highlight);
        _sendLabel.color = theme.TextOnHighlight;

        for (int i = 0; i < _rows.Count; i++)
            _rows[i].Text.color = ResolveMessageColor(_rows[i].Type, theme);

        Refresh();
    }

    public void Bind(IMultiplayerClient client)
    {
        if (client == null || _client != null)
            throw new InvalidOperationException("ChatPage: Bind and Unbind must alternate.");

        _client = client;
        _client.Connected += OnStateChanged;
        _client.Disconnected += OnDisconnected;
        _client.CurrentRoomChanged += OnStateChanged;
        _client.ChatMessageReceived += OnChatMessageReceived;
        _client.ChatHistoryReset += OnChatHistoryReset;

        RebuildMessages();
        Refresh();
    }

    public void Unbind()
    {
        if (_client == null)
            return;

        _client.Connected -= OnStateChanged;
        _client.Disconnected -= OnDisconnected;
        _client.CurrentRoomChanged -= OnStateChanged;
        _client.ChatMessageReceived -= OnChatMessageReceived;
        _client.ChatHistoryReset -= OnChatHistoryReset;
        _client = null;

        RebuildMessages();
        Refresh();
    }

    public void SetActive(bool active)
    {
        if (Root != null)
            Root.SetActive(active);

        if (active)
        {
            RebuildMessages();
            Refresh();
            ScrollToBottom();
        }
    }

    public void Refresh()
    {
        if (Root == null)
            return;

        bool canSend = _client != null && _client.IsConnected && _client.CurrentRoom != null;
        if (_client == null)
            _roomBadgeText.text = "未启用";
        else if (!_client.IsConnected)
            _roomBadgeText.text = "未连接";
        else if (_client.CurrentRoom == null)
            _roomBadgeText.text = "正在进入房间...";
        else
            _roomBadgeText.text = $"当前房间：{_client.CurrentRoom.Name}";

        _messageInput.readOnly = !canSend;
        if (!canSend && _messageInput.isFocused)
            _messageInput.DeactivateInputField();

        _sendButton.interactable = canSend;
        RefreshEmptyState();
    }

    private void RebuildMessages()
    {
        if (_listContent == null)
            return;

        for (int i = _rows.Count - 1; i >= 0; i--)
        {
            if (_rows[i].Text != null)
            {
                _rows[i].Text.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(_rows[i].Text.gameObject);
            }
        }
        _rows.Clear();

        if (_client == null)
        {
            RefreshEmptyState();
            return;
        }

        ReadOnlyCollection<Message> messages = _client.ChatMessages;
        if (messages != null)
        {
            for (int i = 0; i < messages.Count; i++)
                AppendRow(messages[i]);
        }

        RefreshEmptyState();
        ScrollToBottom();
    }

    private void AppendRow(Message message)
    {
        if (message == null || _listContent == null)
            return;

        MgcPalette theme = AndroidTheme.Current;
        string line = FormatMessage(message);

        Text text = MobileUiKit.CreateText(
            "Msg_" + _rows.Count,
            _listContent,
            line,
            24,
            ResolveMessageColor(message.Type, theme),
            TextAnchor.UpperLeft,
            FontStyle.Normal,
            wrap: true);
        ContentSizeFitter fitter = text.gameObject.AddComponent<ContentSizeFitter>();
        fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        MobileUiKit.SetLayout(text.gameObject, flexibleWidth: 1f, flexibleHeight: 0f);

        _rows.Add(new MessageRow
        {
            Type = message.Type,
            Text = text
        });
    }

    private void RefreshEmptyState()
    {
        if (_emptyText == null)
            return;

        string msg = null;
        if (_client == null)
            msg = "联机未启用";
        else if (!_client.IsConnected && _rows.Count == 0)
            msg = "未连接到服务器，连接后可与房间内玩家聊天。";
        else if (_rows.Count == 0)
            msg = "暂无聊天消息";

        _emptyText.text = msg ?? string.Empty;
        _emptyText.gameObject.SetActive(!string.IsNullOrEmpty(msg));
    }

    private void ScrollToBottom()
    {
        if (_scrollRect == null || Root == null || !Root.activeInHierarchy)
            return;

        Canvas.ForceUpdateCanvases();
        _scrollRect.verticalNormalizedPosition = 0f;
    }

    private void OnSendClicked()
    {
        if (_client == null || !_client.IsConnected || _client.CurrentRoom == null)
        {
            _showToast?.Invoke("尚未进入房间，无法发送消息");
            return;
        }

        string text = MultiplayerSettings.TrimOrEmpty(_messageInput.text);
        if (text.Length == 0)
            return;

        _client.SendMessage(MessageType.Player, text);
        _messageInput.text = string.Empty;
    }

    private void OnChatMessageReceived(Message message)
    {
        if (_listContent == null)
            return;

        // 直接以 _client.ChatMessages 为权威来源：条数刚好递增 1 时增量追加，否则全量重绘。
        ReadOnlyCollection<Message> messages = _client?.ChatMessages;
        if (messages != null && _rows.Count == messages.Count - 1)
        {
            AppendRow(message);
            RefreshEmptyState();
            ScrollToBottom();
        }
        else
        {
            RebuildMessages();
        }
    }

    private void OnChatHistoryReset()
    {
        RebuildMessages();
        Refresh();
    }

    private void OnStateChanged()
    {
        Refresh();
    }

    private void OnDisconnected(string reason)
    {
        RebuildMessages();
        Refresh();
    }

    private static string FormatMessage(Message message)
    {
        string time = message.DateTime.ToString("HH:mm:ss");
        switch (message.Type)
        {
            case MessageType.Player:
                return $"[{time}] {message.Sender}: {message.Content}";
            case MessageType.Server:
                return $"[{time}] [服务器] {message.Content}";
            case MessageType.System:
                return $"[{time}] [系统] {message.Content}";
            default:
                return $"[{time}] {message.Content}";
        }
    }

    private static Color ResolveMessageColor(MessageType type, MgcPalette theme)
    {
        switch (type)
        {
            case MessageType.Server:
                return theme.TextSecondary;
            case MessageType.System:
                return theme.StatusWarning;
            default:
                return theme.TextPrimary;
        }
    }

    private sealed class MessageRow
    {
        public MessageType Type;
        public Text Text;
    }
}
