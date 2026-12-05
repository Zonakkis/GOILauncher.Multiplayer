using System;
using System.Globalization;
using System.Linq;
using FluentUGUI;
using FluentUGUI.Core;
using FluentUGUI.Reactive;
using FluentUGUI.Theme;
using GOILauncher.Multiplayer.Core.Data.Models;
using GOILauncher.Multiplayer.Unity;
using UnityEngine;
using static FluentUGUI.UI;

namespace GOILauncher.Multiplayer.Android.UI.Pages;

/// <summary>
/// MGC 移动端风格的房间列表页：顶部定高胶囊操作条 + 无边框圆角房间卡片。
/// </summary>
internal sealed class RoomListPage
{
    private readonly RoomModalDialog _roomDialog;
    private readonly Action<string> _showToast;
    private readonly ISignal<UiTheme> _theme;

    private IMultiplayerClient _client;
    private int _joiningRoomId;

    private readonly ReactiveList<RoomInfo> _rooms = new();
    private readonly Signal<int?> _currentRoomId = Signal.Of<int?>(null);
    private readonly Signal<bool> _canOperate = Signal.Of(false);
    private readonly Signal<bool> _showEdit = Signal.Of(false);
    private readonly Signal<bool> _showLeave = Signal.Of(false);
    private readonly Signal<string> _emptyMessage = Signal.Of("联机未启用");

    public RoomListPage(RoomModalDialog roomDialog, Action<string> showToast, ISignal<UiTheme> theme)
    {
        _roomDialog = roomDialog ?? throw new ArgumentNullException(nameof(roomDialog));
        _showToast = showToast;
        _theme = theme ?? throw new ArgumentNullException(nameof(theme));

        _roomDialog.OpenChanged += _ => Refresh();
        Refresh();
    }

    public UiNode Build()
    {
        Computed<bool> hasEmpty = _emptyMessage.Select(m => !string.IsNullOrEmpty(m));

        return Column(spacing: 14f, padding: Insets.V(6f), children:
        [
            Row(spacing: 12f, crossAlign: CrossAxisAlign.Center, children:
            [
                Label("房间列表").Heading().Flex(1),
                Button("创建房间", () => _roomDialog.ShowCreate())
                    .Primary()
                    .FontSize(24)
                    .Radius(22f)
                    .Enabled(_canOperate)
                    .Size(148f, 54f),
                Button("编辑房间", () => _roomDialog.ShowEdit())
                    .Bg(t => t.ButtonBg)
                    .TextColor(t => t.TextPrimary)
                    .FontSize(24)
                    .Radius(22f)
                    .Enabled(_canOperate)
                    .Visible(_showEdit)
                    .Size(148f, 54f),
                Button("返回大厅", OnLeaveClicked)
                    .Danger()
                    .FontSize(24)
                    .Radius(22f)
                    .Enabled(_canOperate)
                    .Visible(_showLeave)
                    .Size(148f, 54f),
                Button("刷新", OnRefreshClicked)
                    .Bg(t => t.ButtonBg)
                    .TextColor(t => t.TextPrimary)
                    .FontSize(24)
                    .Radius(22f)
                    .Enabled(_canOperate)
                    .Size(112f, 54f),
            ]).Height(56f),

            FluentUGUI.UI.ScrollView(spacing: 12f, padding: Insets.All(2f), children:
            [
                Label(_emptyMessage)
                    .Secondary()
                    .Align(TextAnchor.MiddleCenter)
                    .Height(160f)
                    .Visible(hasEmpty),
                ForEach(_rooms, BuildRoomCard, spacing: 12f),
            ]).Flex(1),
        ]).Name("RoomListPage").Fill();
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

    public void Refresh()
    {
        bool canOperate = CanOperateRooms;
        RoomInfo current = _client?.CurrentRoom;
        bool isNonLobby = current != null && !current.IsLobby;
        bool isOwner = isNonLobby && current.OwnerPlayerId == _client.LocalPlayer.Id;

        _currentRoomId.Value = current?.Id;
        _canOperate.Value = canOperate;
        _showEdit.Value = isOwner;
        _showLeave.Value = isNonLobby;

        if (_client == null)
            _emptyMessage.Value = "联机未启用";
        else if (!_client.IsConnected)
            _emptyMessage.Value = "未连接到服务器，请先在「连接服务器」页连接。";
        else if (_client.CurrentRoom == null)
            _emptyMessage.Value = "正在同步房间列表...";
        else if (_rooms.Count == 0)
            _emptyMessage.Value = "暂无房间";
        else
            _emptyMessage.Value = string.Empty;
    }

    private UiNode BuildRoomCard(RoomInfo room)
    {
        string countText = FormatCount(room);
        Computed<bool> isCurrent = _currentRoomId.Select(id => id.HasValue && id.Value == room.Id);

        Computed<string> metaText = isCurrent.Select(curr =>
            curr ? $"{countText} 人  ·  当前所在房间"
            : room.IsFull ? $"{countText} 人  ·  房间已满"
            : room.HasPassword ? $"{countText} 人  ·  需要密码"
            : $"{countText} 人  ·  公开房间");

        Computed<Color> metaColor = Signal.Combine(isCurrent, _theme, (curr, t) =>
            curr ? t.StatusSuccess
            : room.IsFull ? t.TextSecondary
            : room.HasPassword ? t.StatusWarning
            : t.TextSecondary);

        Computed<bool> showJoin = isCurrent.Select(curr => !curr && !room.IsFull);
        Computed<bool> showBadge = isCurrent.Select(curr => curr || room.IsFull);

        Computed<string> badgeText = isCurrent.Select(curr => curr ? "当前房间" : "已满");
        Computed<Color> badgeBg = Signal.Combine(isCurrent, _theme, (curr, t) =>
            curr ? t.Primary : t.ButtonBg);
        Computed<Color> badgeFg = Signal.Combine(isCurrent, _theme, (curr, t) =>
            curr ? t.TextOnPrimary : t.TextSecondary);

        return Card(
            padding: Insets.LTRB(24f, 14f, 20f, 14f),
            child: Row(spacing: 18f, crossAlign: CrossAxisAlign.Center, children:
            [
                Column(spacing: 4f, children:
                [
                    Label(room.Name).Size(27).Bold().Truncate().Height(34f),
                    Label(metaText).Size(22).Color(metaColor).Height(28f),
                ]).Flex(1),

                Stack(children:
                [
                    Button("加入", () => OnJoinClicked(room))
                        .Primary()
                        .FontSize(24)
                        .Radius(22f)
                        .Enabled(_canOperate)
                        .Visible(showJoin)
                        .Fill(),

                    Card(
                        padding: Insets.Symmetric(10f, 4f),
                        child: Label(badgeText)
                            .Size(22)
                            .Bold()
                            .Color(badgeFg)
                            .Align(TextAnchor.MiddleCenter))
                        .Bg(badgeBg)
                        .Radius(22f)
                        .Visible(showBadge)
                        .Fill(),
                ]).Size(144f, 54f),
            ]))
            .Name("Room_" + room.Id)
            .Height(94f);
    }

    private bool CanOperateRooms =>
        _client != null
        && _client.IsConnected
        && _client.CurrentRoom != null
        && !_client.IsRoomOperationPending
        && !_roomDialog.IsOpen;

    private void PopulateRooms()
    {
        if (_client == null || !_client.IsConnected)
        {
            _rooms.Clear();
            return;
        }

        _rooms.ReplaceAll(_client.Rooms);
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
}
