using System;
using System.Globalization;
using FluentUGUI.Core;
using FluentUGUI.Reactive;
using FluentUGUI.Theme;
using GOILauncher.Multiplayer.Android.Config;
using GOILauncher.Multiplayer.Core.Data.Constants;
using GOILauncher.Multiplayer.Core.Data.Models;
using GOILauncher.Multiplayer.Unity;
using UnityEngine;
using UnityEngine.UI;
using static FluentUGUI.UI;

namespace GOILauncher.Multiplayer.Android.UI;

/// <summary>
/// MGC 圆角风格的居中模态弹窗：复用同一套表单承担「创建房间」「编辑房间」「输入密码加入」三种形态。
/// </summary>
internal sealed class RoomModalDialog
{
    private readonly Action<string> _showToast;

    private IMultiplayerClient _client;
    private RoomOperation _operation;
    private int _roomId;
    private bool _submitted;

    private readonly Signal<bool> _isOpen = Signal.Of(false);
    private readonly Signal<string> _heading = Signal.Of(string.Empty);
    private readonly Signal<string> _subtitle = Signal.Of(string.Empty);
    private readonly Signal<string> _status = Signal.Of(string.Empty);
    private readonly Signal<bool> _isErrorStatus = Signal.Of(true);
    private readonly Signal<bool> _showRoomFields = Signal.Of(true);
    private readonly Signal<string> _passwordPlaceholder = Signal.Of("输入房间密码");
    private readonly Signal<string> _submitLabel = Signal.Of("确认");
    private readonly Signal<string> _cancelLabel = Signal.Of("取消");
    private readonly Signal<bool> _editable = Signal.Of(true);

    private readonly Signal<string> _name = Signal.Of(string.Empty);
    private readonly Signal<string> _capacity = Signal.Of("0");
    private readonly Signal<string> _password = Signal.Of(string.Empty);

    private InputField _nameInput;
    private InputField _capacityInput;
    private InputField _passwordInput;

    public bool IsOpen => _isOpen.Value;

    public event Action<bool> OpenChanged;

    public RoomModalDialog(Action<string> showToast)
    {
        _showToast = showToast;
    }

    public UiNode Build(ISignal<UiTheme> themeSignal)
    {
        Computed<bool> hasSubtitle = _subtitle.Select(s => !string.IsNullOrEmpty(s));
        Computed<bool> hasStatus = _status.Select(s => !string.IsNullOrEmpty(s));
        Computed<Color> statusColor = Signal.Combine(_isErrorStatus, themeSignal, (isErr, t) =>
            isErr ? t.StatusDanger : t.TextSecondary);

        return Stack(children:
        [
            Panel()
                .Name("RoomModalBackdrop")
                .Bg(t => t.ModalBackdrop)
                .OnClick(() =>
                {
                    if (!_submitted)
                        Close();
                })
                .Fill(),

            Card(
                padding: Insets.LTRB(34f, 30f, 34f, 30f),
                child: Column(spacing: 18f, children:
                [
                    Label(_heading).Size(32).Bold(),
                    Label(_subtitle).Size(24).Secondary().Wrap().Visible(hasSubtitle),

                    Row(spacing: 16f, crossAlign: CrossAxisAlign.Center, children:
                    [
                        Label("房间名").Secondary().Width(136f),
                        TextInput(_name, placeholder: $"最多 {RoomConstants.MaxNameLength} 个字符")
                            .NoBorder()
                            .Padding(Insets.Symmetric(18f, 6f))
                            .MaxLength(RoomConstants.MaxNameLength)
                            .Enabled(_editable)
                            .OnMounted(go => _nameInput = go.GetComponent<InputField>())
                            .Height(62f)
                            .Flex(1),
                    ]).Visible(_showRoomFields),

                    Row(spacing: 16f, crossAlign: CrossAxisAlign.Center, children:
                    [
                        Label("人数上限").Secondary().Width(136f),
                        TextInput(_capacity, placeholder: "0 表示不限")
                            .NoBorder()
                            .Padding(Insets.Symmetric(18f, 6f))
                            .IntegerOnly()
                            .MaxLength(4)
                            .Enabled(_editable)
                            .OnMounted(go => _capacityInput = go.GetComponent<InputField>())
                            .Height(62f)
                            .Flex(1),
                    ]).Visible(_showRoomFields),

                    Row(spacing: 16f, crossAlign: CrossAxisAlign.Center, children:
                    [
                        Label("密码").Secondary().Width(136f),
                        TextInput(_password, placeholder: _passwordPlaceholder)
                            .NoBorder()
                            .Padding(Insets.Symmetric(18f, 6f))
                            .Password()
                            .MaxLength(RoomConstants.MaxPasswordLength)
                            .Enabled(_editable)
                            .OnMounted(go => _passwordInput = go.GetComponent<InputField>())
                            .Height(62f)
                            .Flex(1),
                    ]),

                    Label(_status)
                        .Size(24)
                        .Color(statusColor)
                        .Wrap()
                        .Visible(hasStatus),

                    Row(spacing: 16f, children:
                    [
                        Button(_cancelLabel, Close)
                            .Bg(t => t.ButtonBg)
                            .TextColor(t => t.TextPrimary)
                            .FontSize(27)
                            .Radius(22f)
                            .Height(64f)
                            .Flex(1),
                        Button(_submitLabel, Submit)
                            .Primary()
                            .FontSize(27)
                            .Radius(22f)
                            .Enabled(_editable)
                            .Height(64f)
                            .Flex(1),
                    ]),
                ]))
                .Name("RoomModalCard")
                .Bg(t => t.WindowBg)
                .Radius(t => CornerRadius.All(t.RadiusWindow))
                .RaycastTarget(true)
                .FitContent(horizontal: false, vertical: true)
                .Width(800f)
                .AnchorAlign(TextAnchor.MiddleCenter),
        ])
        .Name("RoomModalRoot")
        .Fill()
        .Visible(_isOpen);
    }

    public void Bind(IMultiplayerClient client)
    {
        if (client == null || _client != null)
            throw new InvalidOperationException("RoomModalDialog: Bind and Unbind must alternate.");

        _client = client;
        _client.Disconnected += OnDisconnected;
        _client.CurrentRoomChanged += OnCurrentRoomChanged;
        _client.RoomOperationCompleted += OnCompleted;
    }

    public void Unbind()
    {
        if (_client == null)
            return;

        _client.Disconnected -= OnDisconnected;
        _client.CurrentRoomChanged -= OnCurrentRoomChanged;
        _client.RoomOperationCompleted -= OnCompleted;
        _client = null;
        Close();
    }

    public void ShowCreate()
    {
        if (!CanOpen)
            return;

        _operation = RoomOperation.Create;
        _roomId = 0;
        _heading.Value = "创建房间";
        _subtitle.Value = string.Empty;
        _name.Value = string.Empty;
        _capacity.Value = "0";
        Open();
    }

    public void ShowEdit()
    {
        if (!CanOpen)
            return;

        RoomInfo current = _client.CurrentRoom;
        if (current == null || current.IsLobby || current.OwnerPlayerId != _client.LocalPlayer.Id)
            return;

        _operation = RoomOperation.Update;
        _roomId = current.Id;
        _heading.Value = "编辑房间";
        _subtitle.Value = string.Empty;
        _name.Value = current.Name;
        _capacity.Value = current.MaxPlayers.ToString(CultureInfo.InvariantCulture);
        Open();
    }

    public void ShowJoin(RoomInfo room)
    {
        if (!CanOpen || room == null)
            return;

        _operation = RoomOperation.Join;
        _roomId = room.Id;
        _heading.Value = "加入房间";
        string maxText = room.MaxPlayers == 0 ? "∞" : room.MaxPlayers.ToString(CultureInfo.InvariantCulture);
        _subtitle.Value = $"{room.Name}  ·  {room.PlayerCount} / {maxText} 人";
        Open();
    }

    public void Close()
    {
        bool wasOpen = _isOpen.Value;
        _submitted = false;
        _password.Value = string.Empty;
        Deactivate(_passwordInput);
        Deactivate(_nameInput);
        Deactivate(_capacityInput);

        _isOpen.Value = false;
        if (wasOpen)
            OpenChanged?.Invoke(false);
    }

    private bool CanOpen =>
        _client != null
        && _client.IsConnected
        && _client.CurrentRoom != null
        && !_client.IsRoomOperationPending;

    private void Open()
    {
        _submitted = false;
        _password.Value = string.Empty;
        SetStatus(null, isError: true);

        bool isJoin = _operation == RoomOperation.Join;
        _showRoomFields.Value = !isJoin;
        _passwordPlaceholder.Value = isJoin
            ? "请输入房间密码"
            : _operation == RoomOperation.Update ? "留空表示不修改密码" : "留空表示不设密码";
        _submitLabel.Value = isJoin ? "加入房间" : _operation == RoomOperation.Create ? "创建并加入" : "保存修改";

        RefreshControls();

        bool wasOpen = _isOpen.Value;
        _isOpen.Value = true;
        if (!wasOpen)
            OpenChanged?.Invoke(true);
    }

    private void Submit()
    {
        if (_submitted || _client == null || !_client.IsConnected || _client.IsRoomOperationPending)
            return;

        int maxPlayers = 0;
        string trimmedName = MultiplayerSettings.TrimOrEmpty(_name.Value);
        if (_operation != RoomOperation.Join)
        {
            if (trimmedName.Length == 0)
            {
                SetStatus("房间名不能为空。", isError: true);
                return;
            }

            string capText = MultiplayerSettings.TrimOrEmpty(_capacity.Value);
            if (capText.Length > 0
                && (!int.TryParse(capText, NumberStyles.Integer, CultureInfo.InvariantCulture, out maxPlayers)
                    || maxPlayers < 0))
            {
                SetStatus("人数上限必须是非负整数，0 表示不限。", isError: true);
                return;
            }
        }

        _submitted = true;
        SetStatus("正在等待服务器确认...", isError: false);
        RefreshControls();

        if (_operation == RoomOperation.Create)
        {
            _client.CreateRoom(trimmedName, _password.Value, maxPlayers);
        }
        else if (_operation == RoomOperation.Join)
        {
            _client.JoinRoom(_roomId, _password.Value);
        }
        else
        {
            RoomPasswordChange change = string.IsNullOrEmpty(_password.Value)
                ? RoomPasswordChange.Keep
                : RoomPasswordChange.Set;
            _client.UpdateRoom(_roomId, trimmedName, maxPlayers, change, _password.Value);
        }
    }

    private void RefreshControls()
    {
        bool editable = !_submitted;
        _editable.Value = editable;
        _cancelLabel.Value = editable ? "取消" : "关闭";
    }

    private void SetStatus(string text, bool isError)
    {
        _isErrorStatus.Value = isError;
        _status.Value = text ?? string.Empty;
    }

    private void OnDisconnected(string reason)
    {
        Close();
    }

    private void OnCurrentRoomChanged()
    {
        if (!IsOpen)
            return;

        RoomInfo room = _client?.CurrentRoom;
        if (room == null
            || (_operation == RoomOperation.Update
                && (room.Id != _roomId || room.OwnerPlayerId != _client.LocalPlayer.Id)))
        {
            Close();
        }
    }

    private void OnCompleted(RoomOperationResult result)
    {
        if (!IsOpen || !_submitted || result.Operation != _operation)
            return;

        if (result.Error == RoomError.Busy && _client != null && _client.IsRoomOperationPending)
            return;

        _submitted = false;
        if (result.IsSuccess)
        {
            Close();
            if (result.Operation == RoomOperation.Create)
                _showToast?.Invoke("房间已创建");
            else if (result.Operation == RoomOperation.Update)
                _showToast?.Invoke("房间设置已更新");
            else if (result.Operation == RoomOperation.Join)
                _showToast?.Invoke("已加入房间");
            return;
        }

        SetStatus(RoomUiText.FormatError(result.Error), isError: true);
        RefreshControls();
    }

    private static void Deactivate(InputField input)
    {
        if (input != null && input.isFocused)
            input.DeactivateInputField();
    }
}

internal static class RoomUiText
{
    public static string FormatError(RoomError error)
    {
        switch (error)
        {
            case RoomError.NotReady: return "尚未进入服务器房间，请等待连接完成。";
            case RoomError.Busy: return "另一个房间操作尚未完成。";
            case RoomError.RoomNotFound: return "房间已不存在，请刷新列表。";
            case RoomError.IncorrectPassword: return "房间密码不正确，请重新输入。";
            case RoomError.RoomFull: return "房间人数已满。";
            case RoomError.NotOwner: return "只有当前房主可以修改房间。";
            case RoomError.InvalidName: return $"房间名不能为空，且不能超过 {RoomConstants.MaxNameLength} 个字符。";
            case RoomError.InvalidCapacity: return "人数上限不能为负数或低于现有人数；0 表示不限。";
            case RoomError.InvalidPassword: return "密码无效，请检查密码设置。";
            case RoomError.StaleMembership: return "所在房间已变化，请重试。";
            default: return "不允许进行此房间操作。";
        }
    }
}
