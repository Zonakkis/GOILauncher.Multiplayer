using System;
using System.Collections.ObjectModel;
using FluentUGUI;
using FluentUGUI.Core;
using FluentUGUI.Reactive;
using FluentUGUI.Theme;
using GOILauncher.Multiplayer.Android.Config;
using GOILauncher.Multiplayer.Client.Models;
using GOILauncher.Multiplayer.Unity;
using UnityEngine;
using UnityEngine.UI;
using static FluentUGUI.UI;

namespace GOILauncher.Multiplayer.Android.UI.Pages;

/// <summary>
/// MGC 风格房间聊天页：直接从 <see cref="IMultiplayerClient.ChatMessages"/> 渲染消息列表，不维护独立消息副本。
/// </summary>
internal sealed class ChatPage
{
    private readonly Action<string> _showToast;
    private readonly ISignal<UiTheme> _theme;

    private IMultiplayerClient _client;
    private ScrollRect _scrollRect;

    private readonly Signal<string> _roomBadge = Signal.Of("未启用");
    private readonly Signal<string> _emptyMessage = Signal.Of("联机未启用");
    private readonly ReactiveList<Message> _messages = new();
    private readonly Signal<string> _inputText = Signal.Of(string.Empty);
    private readonly Signal<bool> _inputReadOnly = Signal.Of(true);
    private readonly Signal<bool> _canSend = Signal.Of(false);

    public ChatPage(Action<string> showToast, ISignal<UiTheme> theme)
    {
        _showToast = showToast;
        _theme = theme ?? throw new ArgumentNullException(nameof(theme));

        Refresh();
    }

    public UiNode Build()
    {
        Computed<bool> hasEmpty = _emptyMessage.Select(m => !string.IsNullOrEmpty(m));

        return Column(spacing: 14f, padding: Insets.V(6f), children:
        [
            Row(spacing: 16f, crossAlign: CrossAxisAlign.Center, children:
            [
                Label("房间聊天").Heading().Width(150f),
                Label(_roomBadge).Size(23).Secondary().Align(TextAnchor.MiddleRight).Truncate().Flex(1),
            ]).Height(50f),

            Card(
                padding: Insets.LTRB(18f, 14f, 18f, 14f),
                child: FluentUGUI.UI.ScrollView(spacing: 10f, padding: Insets.All(6f), children:
                [
                    Label(_emptyMessage)
                        .Size(24)
                        .Secondary()
                        .Align(TextAnchor.MiddleCenter)
                        .Height(120f)
                        .Visible(hasEmpty),
                    ForEach(_messages, BuildMessageRow, spacing: 10f),
                ])
                .OnMounted(go => _scrollRect = go.GetComponent<ScrollRect>()))
                .Name("MessageCard")
                .MinHeight(200f)
                .Flex(1),

            Row(spacing: 14f, crossAlign: CrossAxisAlign.Center, children:
            [
                TextInput(_inputText, placeholder: "输入聊天内容...")
                    .NoBorder()
                    .Radius(18f)
                    .Padding(Insets.Symmetric(18f, 6f))
                    .ReadOnly(_inputReadOnly)
                    .Height(62f)
                    .Flex(1),

                Button("发送", OnSendClicked)
                    .Primary()
                    .FontSize(25)
                    .Radius(22f)
                    .Enabled(_canSend)
                    .Size(144f, 62f),
            ]).Height(62f),
        ]).Name("ChatPage").Fill();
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

    public void OnActivated()
    {
        RebuildMessages();
        Refresh();
        ScrollToBottom();
    }

    public void Refresh()
    {
        bool canSend = _client != null && _client.IsConnected && _client.CurrentRoom != null;
        if (_client == null)
            _roomBadge.Value = "未启用";
        else if (!_client.IsConnected)
            _roomBadge.Value = "未连接";
        else if (_client.CurrentRoom == null)
            _roomBadge.Value = "正在进入房间...";
        else
            _roomBadge.Value = $"当前房间：{_client.CurrentRoom.Name}";

        _inputReadOnly.Value = !canSend;
        _canSend.Value = canSend;
        RefreshEmptyState();
    }

    private UiNode BuildMessageRow(Message message)
    {
        MessageType type = message != null ? message.Type : MessageType.Player;
        Computed<Color> color = _theme.Select(t => ResolveMessageColor(type, t));

        return Label(FormatMessage(message))
            .Size(24)
            .Color(color)
            .Align(TextAnchor.UpperLeft)
            .Wrap();
    }

    private void RebuildMessages()
    {
        if (_client == null)
        {
            _messages.Clear();
            RefreshEmptyState();
            return;
        }

        ReadOnlyCollection<Message> messages = _client.ChatMessages;
        if (messages == null || messages.Count == 0)
            _messages.Clear();
        else
            _messages.ReplaceAll(messages);

        RefreshEmptyState();
        ScrollToBottom();
    }

    private void RefreshEmptyState()
    {
        if (_client == null)
            _emptyMessage.Value = "联机未启用";
        else if (!_client.IsConnected && _messages.Count == 0)
            _emptyMessage.Value = "未连接到服务器，连接后可与房间内玩家聊天。";
        else if (_messages.Count == 0)
            _emptyMessage.Value = "暂无聊天消息";
        else
            _emptyMessage.Value = string.Empty;
    }

    private void ScrollToBottom()
    {
        if (_scrollRect == null || !_scrollRect.gameObject.activeInHierarchy || _scrollRect.content == null)
            return;

        Canvas.ForceUpdateCanvases();
        LayoutRebuilder.ForceRebuildLayoutImmediate(_scrollRect.content);
        _scrollRect.verticalNormalizedPosition = 0f;
    }

    private void OnSendClicked()
    {
        if (_client == null || !_client.IsConnected || _client.CurrentRoom == null)
        {
            _showToast?.Invoke("尚未进入房间，无法发送消息");
            return;
        }

        string text = MultiplayerSettings.TrimOrEmpty(_inputText.Value);
        if (text.Length == 0)
            return;

        _client.SendMessage(MessageType.Player, text);
        _inputText.Value = string.Empty;
    }

    private void OnChatMessageReceived(Message message)
    {
        if (message == null)
            return;

        // 直接以 _client.ChatMessages 为权威来源：条数刚好递增 1 时增量追加，否则全量重绘。
        ReadOnlyCollection<Message> messages = _client?.ChatMessages;
        if (messages != null && _messages.Count == messages.Count - 1)
        {
            _messages.Add(message);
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
        if (message == null)
            return string.Empty;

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

    private static Color ResolveMessageColor(MessageType type, UiTheme theme)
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
}
