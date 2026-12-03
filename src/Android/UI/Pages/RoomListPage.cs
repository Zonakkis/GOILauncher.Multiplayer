using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GOILauncher.Multiplayer.Core.Data.Models;
using GOILauncher.Multiplayer.Unity;
using MGC.UI.Controls;
using UnityEngine;
using UnityEngine.UI;

namespace GOILauncher.Multiplayer.Android.UI.Pages;

/// <summary>
/// MGC 移动端风格的房间列表页：
/// 顶部定高胶囊操作条 + 无边框圆角房间卡片。
/// </summary>
internal sealed class RoomListPage : IAndroidPage
{
    private readonly RoomModalDialog _roomDialog;
    private readonly Action<string> _showToast;

    private IMultiplayerClient _client;
    private Text _pageTitle;
    private Button _createButton;
    private Button _editButton;
    private Button _leaveButton;
    private Button _refreshButton;
    private RoundedRect _createBg;
    private RoundedRect _editBg;
    private RoundedRect _leaveBg;
    private RoundedRect _refreshBg;
    private Text _createLabel;
    private Text _editLabel;
    private Text _leaveLabel;
    private Text _refreshLabel;
    private Transform _listContent;
    private Text _emptyText;
    private readonly List<RoomCard> _cards = new List<RoomCard>();
    private int _joiningRoomId;

    public string Title => "房间列表";

    public GameObject Root { get; private set; }

    public RoomListPage(RoomModalDialog roomDialog, Action<string> showToast)
    {
        _roomDialog = roomDialog;
        _showToast = showToast;
        _roomDialog.OpenChanged += _ => Refresh();
    }

    public void CreateContent(Transform parent)
    {
        MgcPalette theme = AndroidTheme.Current;

        Root = MobileUiKit.CreateNode("RoomListPage", parent);
        MobileUiKit.Stretch(Root);
        MobileUiKit.AddVerticalLayout(Root, spacing: 14f, padTop: 6, padBottom: 6, forceExpandHeight: false);

        // 顶部定高操作条：flexibleHeight 必须为 0 且不 forceExpandHeight，避免按钮被纵向拉成高柱
        GameObject toolbar = MobileUiKit.CreateNode("Toolbar", Root.transform);
        MobileUiKit.AddHorizontalLayout(toolbar, spacing: 12f, forceExpandHeight: false, childAlignment: TextAnchor.MiddleLeft);
        MobileUiKit.SetLayout(toolbar, minHeight: 56f, preferredHeight: 56f, flexibleHeight: 0f);

        _pageTitle = MobileUiKit.CreateText("SectionTitle", toolbar.transform, "房间列表", 28, theme.TextPrimary, TextAnchor.MiddleLeft, FontStyle.Bold);
        MobileUiKit.SetLayout(_pageTitle.gameObject, flexibleWidth: 1f, minHeight: 52f, preferredHeight: 52f, flexibleHeight: 0f);

        _createButton = MobileUiKit.CreateRoundedButton("CreateRoom", toolbar.transform, "创建房间", theme.Highlight,
            () => _roomDialog.ShowCreate(), out _createBg, out _createLabel,
            fontSize: 24, width: 148f, height: 54f, radius: 22f, textColor: theme.TextOnHighlight);
        _editButton = MobileUiKit.CreateRoundedButton("EditRoom", toolbar.transform, "编辑房间", theme.ButtonIdleBg,
            () => _roomDialog.ShowEdit(), out _editBg, out _editLabel,
            fontSize: 24, width: 148f, height: 54f, radius: 22f, textColor: theme.TextPrimary);
        _leaveButton = MobileUiKit.CreateRoundedButton("LeaveRoom", toolbar.transform, "返回大厅", theme.CancelBg,
            OnLeaveClicked, out _leaveBg, out _leaveLabel,
            fontSize: 24, width: 148f, height: 54f, radius: 22f, textColor: theme.TextOnAction);
        _refreshButton = MobileUiKit.CreateRoundedButton("RefreshRooms", toolbar.transform, "刷新", theme.ButtonIdleBg,
            OnRefreshClicked, out _refreshBg, out _refreshLabel,
            fontSize: 24, width: 112f, height: 54f, radius: 22f, textColor: theme.TextPrimary);

        MobileUiKit.CreateVerticalScrollView("RoomScrollView", Root.transform, out _listContent, spacing: 12f, padding: 2);

        _emptyText = MobileUiKit.CreateText("EmptyState", _listContent, string.Empty, 25, theme.TextSecondary, TextAnchor.MiddleCenter);
        MobileUiKit.SetLayout(_emptyText.gameObject, minHeight: 160f, preferredHeight: 160f, flexibleWidth: 1f, flexibleHeight: 0f);

        PopulateRooms();
        Refresh();
    }

    public void ApplyTheme(MgcPalette theme)
    {
        if (Root == null)
            return;

        _pageTitle.color = theme.TextPrimary;

        _createBg.SetFill(theme.Highlight);
        _createLabel.color = theme.TextOnHighlight;

        _editBg.SetFill(theme.ButtonIdleBg);
        _editLabel.color = theme.TextPrimary;

        _leaveBg.SetFill(theme.CancelBg);
        _leaveLabel.color = theme.TextOnAction;

        _refreshBg.SetFill(theme.ButtonIdleBg);
        _refreshLabel.color = theme.TextPrimary;

        _emptyText.color = theme.TextSecondary;
        Refresh();
    }

    public void Bind(IMultiplayerClient client)
    {
        if (client == null || _client != null)
            throw new InvalidOperationException("RoomListPage: Bind and Unbind must alternate.");

        _client = client;
        _client.Connected += OnConnectionChanged;
        _client.Disconnected += OnDisconnected;
        _client.RoomListUpdated += OnRoomsUpdated;
        _client.CurrentRoomChanged += OnCurrentRoomChanged;
        _client.RoomOperationCompleted += OnRoomOperationCompleted;

        PopulateRooms();
        Refresh();
    }

    public void Unbind()
    {
        if (_client == null)
            return;

        _client.Connected -= OnConnectionChanged;
        _client.Disconnected -= OnDisconnected;
        _client.RoomListUpdated -= OnRoomsUpdated;
        _client.CurrentRoomChanged -= OnCurrentRoomChanged;
        _client.RoomOperationCompleted -= OnRoomOperationCompleted;
        _client = null;
        _joiningRoomId = 0;

        PopulateRooms();
        Refresh();
    }

    public void SetActive(bool active)
    {
        if (Root != null)
            Root.SetActive(active);

        if (active)
            Refresh();
    }

    public void Refresh()
    {
        if (Root == null)
            return;

        bool canOperate = CanOperateRooms;
        _createButton.interactable = canOperate;
        _refreshButton.interactable = canOperate;

        RoomInfo current = _client?.CurrentRoom;
        bool isNonLobby = current != null && !current.IsLobby;
        bool isOwner = isNonLobby && current.OwnerPlayerId == _client.LocalPlayer.Id;

        _editButton.gameObject.SetActive(isOwner);
        _editButton.interactable = canOperate;

        _leaveButton.gameObject.SetActive(isNonLobby);
        _leaveButton.interactable = canOperate;

        RefreshCards(current, canOperate);
        RefreshEmptyState();
    }

    private bool CanOperateRooms =>
        _client != null
        && _client.IsConnected
        && _client.CurrentRoom != null
        && !_client.IsRoomOperationPending
        && !_roomDialog.IsOpen;

    private void PopulateRooms()
    {
        if (_listContent == null)
            return;

        for (int i = _cards.Count - 1; i >= 0; i--)
        {
            if (_cards[i].Root != null)
            {
                _cards[i].Root.SetActive(false);
                UnityEngine.Object.Destroy(_cards[i].Root);
            }
        }
        _cards.Clear();

        if (_client == null || !_client.IsConnected)
            return;

        foreach (RoomInfo room in _client.Rooms)
            _cards.Add(CreateRoomCard(room));
    }

    private RoomCard CreateRoomCard(RoomInfo room)
    {
        MgcPalette theme = AndroidTheme.Current;

        RoundedRect cardBg = MobileUiKit.CreateRoundedPanel("Room_" + room.Id, _listContent, theme.CardBg,
            radius: 18f, strokeWidth: 0f, strokeColor: null, raycastTarget: false);
        GameObject cardGo = cardBg.gameObject;
        MobileUiKit.AddHorizontalLayout(cardGo, spacing: 18f, padLeft: 24, padRight: 20, padTop: 14, padBottom: 14, forceExpandHeight: false, childAlignment: TextAnchor.MiddleLeft);
        MobileUiKit.SetLayout(cardGo, minHeight: 94f, preferredHeight: 94f, flexibleWidth: 1f, flexibleHeight: 0f);

        GameObject infoCol = MobileUiKit.CreateNode("Info", cardGo.transform);
        MobileUiKit.AddVerticalLayout(infoCol, spacing: 4f, forceExpandHeight: false, childAlignment: TextAnchor.MiddleLeft);
        MobileUiKit.SetLayout(infoCol, flexibleWidth: 1f, flexibleHeight: 0f);

        Text name = MobileUiKit.CreateText("Name", infoCol.transform, room.Name, 27, theme.TextPrimary, TextAnchor.MiddleLeft, FontStyle.Bold);
        MobileUiKit.SetLayout(name.gameObject, minHeight: 34f, preferredHeight: 34f, flexibleHeight: 0f);

        Text meta = MobileUiKit.CreateText("Meta", infoCol.transform, string.Empty, 22, theme.TextSecondary, TextAnchor.MiddleLeft);
        MobileUiKit.SetLayout(meta.gameObject, minHeight: 28f, preferredHeight: 28f, flexibleHeight: 0f);

        GameObject rightCol = MobileUiKit.CreateNode("Action", cardGo.transform);
        MobileUiKit.AddHorizontalLayout(rightCol, spacing: 0f, forceExpandWidth: true, forceExpandHeight: false, childAlignment: TextAnchor.MiddleRight);
        MobileUiKit.SetLayout(rightCol, minWidth: 148f, preferredWidth: 148f, flexibleWidth: 0f, minHeight: 54f, preferredHeight: 54f, flexibleHeight: 0f);

        RoomInfo captured = room;
        Button joinBtn = MobileUiKit.CreateRoundedButton(
            "Join", rightCol.transform, "加入", theme.Highlight,
            () => OnJoinClicked(captured), out RoundedRect joinBg, out Text joinLabel,
            fontSize: 24, width: 142f, height: 54f, radius: 22f,
            textColor: theme.TextOnHighlight, pressFeedback: false);

        RoundedRect badgeBg = MobileUiKit.CreateRoundedPanel("Badge", rightCol.transform, theme.ButtonIdleBg,
            radius: 22f, raycastTarget: false);
        MobileUiKit.SetLayout(badgeBg.gameObject, minWidth: 142f, preferredWidth: 142f, minHeight: 48f, preferredHeight: 48f, flexibleHeight: 0f);
        Text badgeLabel = MobileUiKit.CreateText("BadgeText", badgeBg.transform, string.Empty, 22, theme.TextSecondary, TextAnchor.MiddleCenter, FontStyle.Bold);
        MobileUiKit.Stretch(badgeLabel.gameObject, 10f, 4f, 10f, 4f);

        return new RoomCard
        {
            Root = cardGo,
            CardBg = cardBg,
            Name = name,
            Meta = meta,
            JoinButton = joinBtn,
            JoinBg = joinBg,
            JoinLabel = joinLabel,
            BadgeBg = badgeBg,
            BadgeLabel = badgeLabel,
            Room = room
        };
    }

    private void RefreshCards(RoomInfo current, bool canOperate)
    {
        MgcPalette theme = AndroidTheme.Current;

        for (int i = 0; i < _cards.Count; i++)
        {
            RoomCard card = _cards[i];
            RoomInfo room = card.Room;
            bool isCurrent = current != null && room.Id == current.Id;
            string countText = FormatCount(room);

            card.CardBg.SetFill(theme.CardBg);
            card.CardBg.StrokeWidth = 0f;
            card.Name.color = theme.TextPrimary;

            if (isCurrent)
            {
                card.Meta.text = $"{countText} 人  ·  当前所在房间";
                card.Meta.color = theme.StatusSuccess;

                card.JoinButton.gameObject.SetActive(false);
                card.BadgeBg.gameObject.SetActive(true);
                card.BadgeBg.SetFill(theme.Highlight);
                card.BadgeLabel.text = "当前房间";
                card.BadgeLabel.color = theme.TextOnHighlight;
            }
            else if (room.IsFull)
            {
                card.Meta.text = $"{countText} 人  ·  房间已满";
                card.Meta.color = theme.TextSecondary;

                card.JoinButton.gameObject.SetActive(false);
                card.BadgeBg.gameObject.SetActive(true);
                card.BadgeBg.SetFill(theme.ButtonIdleBg);
                card.BadgeLabel.text = "已满";
                card.BadgeLabel.color = theme.TextSecondary;
            }
            else
            {
                card.Meta.text = room.HasPassword
                    ? $"{countText} 人  ·  需要密码"
                    : $"{countText} 人  ·  公开房间";
                card.Meta.color = room.HasPassword ? theme.StatusWarning : theme.TextSecondary;

                card.BadgeBg.gameObject.SetActive(false);
                card.JoinButton.gameObject.SetActive(true);
                card.JoinButton.interactable = canOperate;
                card.JoinBg.SetFill(theme.Highlight);
                card.JoinLabel.color = theme.TextOnHighlight;
            }
        }
    }

    private void RefreshEmptyState()
    {
        if (_emptyText == null)
            return;

        string msg = null;
        if (_client == null)
            msg = "联机未启用";
        else if (!_client.IsConnected)
            msg = "未连接到服务器，请先在「联机连接」页连接。";
        else if (_client.CurrentRoom == null)
            msg = "正在同步房间列表...";
        else if (_cards.Count == 0)
            msg = "暂无房间";

        _emptyText.text = msg ?? string.Empty;
        _emptyText.gameObject.SetActive(!string.IsNullOrEmpty(msg));
    }

    private void OnRefreshClicked()
    {
        if (!CanOperateRooms)
            return;

        _client.RefreshRooms();
        _showToast?.Invoke("正在刷新房间列表...");
        Refresh();
    }

    private void OnJoinClicked(RoomInfo room)
    {
        if (!CanOperateRooms || room == null)
            return;

        _joiningRoomId = room.Id;
        if (room.HasPassword)
            _roomDialog.ShowJoin(room);
        else
            _client.JoinRoom(room.Id, null);

        Refresh();
    }

    private void OnLeaveClicked()
    {
        if (!CanOperateRooms)
            return;

        _client.LeaveRoom();
        Refresh();
    }

    private void OnConnectionChanged()
    {
        PopulateRooms();
        Refresh();
    }

    private void OnDisconnected(string reason)
    {
        _joiningRoomId = 0;
        PopulateRooms();
        Refresh();
    }

    private void OnRoomsUpdated()
    {
        PopulateRooms();
        Refresh();
    }

    private void OnCurrentRoomChanged()
    {
        Refresh();
    }

    private void OnRoomOperationCompleted(RoomOperationResult result)
    {
        Refresh();
        if (result.IsSuccess)
        {
            if (!_roomDialog.IsOpen && result.Operation == RoomOperation.Join)
                _showToast?.Invoke("已加入房间");
            else if (result.Operation == RoomOperation.Leave)
                _showToast?.Invoke("已返回大厅");
            return;
        }

        if (result.Operation == RoomOperation.Join
            && result.Error == RoomError.IncorrectPassword
            && !_roomDialog.IsOpen
            && _client != null)
        {
            RoomInfo target = _client.Rooms.FirstOrDefault(r => r.Id == _joiningRoomId);
            if (target != null)
            {
                _roomDialog.ShowJoin(target);
                return;
            }
        }

        if (!_roomDialog.IsOpen)
            _showToast?.Invoke(RoomUiText.FormatError(result.Error));
    }

    private static string FormatCount(RoomInfo room)
    {
        string max = room.MaxPlayers == 0 ? "∞" : room.MaxPlayers.ToString(CultureInfo.InvariantCulture);
        return room.PlayerCount.ToString(CultureInfo.InvariantCulture) + " / " + max;
    }

    private sealed class RoomCard
    {
        public GameObject Root;
        public RoundedRect CardBg;
        public Text Name;
        public Text Meta;
        public Button JoinButton;
        public RoundedRect JoinBg;
        public Text JoinLabel;
        public RoundedRect BadgeBg;
        public Text BadgeLabel;
        public RoomInfo Room;
    }
}
