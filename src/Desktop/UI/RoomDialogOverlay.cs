using System;
using System.Collections.Generic;
using FluentUGUI.Core;
using FluentUGUI.Reactive;
using FluentUGUI.Theme;
using GOILauncher.Multiplayer.Core.Data.Constants;
using GOILauncher.Multiplayer.Core.Data.Models;
using GOILauncher.Multiplayer.Unity;
using UnityEngine;
using UnityEngine.UI;
using static FluentUGUI.UI;

namespace GOILauncher.Multiplayer.UI;

/// <summary>
/// 复用房间模态弹窗（创建房间 / 编辑房间 / 输入密码加入），嵌入在主浮窗的根 Stack 中。
/// </summary>
internal sealed class RoomDialogOverlay
{
    private IMultiplayerClient _client;
    private RoomOperation _operation;
    private int _roomId;
    private bool _submitted;
    private int _keyboardGuardFrame = -1;

    private readonly Signal<bool> _isOpen = Signal.Of(false);
    private readonly Signal<string> _heading = Signal.Of(string.Empty);
    private readonly Signal<string> _subtitle = Signal.Of(string.Empty);
    private readonly Signal<string> _error = Signal.Of(string.Empty);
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

    public bool BlocksGameplayShortcuts => IsOpen || _keyboardGuardFrame == Time.frameCount;

    public event Action<bool> ActiveChanged;

    public void Bind(IMultiplayerClient client)
    {
        if (client == null || _client != null)
            throw new InvalidOperationException("RoomDialogOverlay: Bind and Unbind must alternate.");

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

    public UiNode Build(ISignal<UiTheme> themeSignal)
    {
        Computed<bool> hasSubtitle = _subtitle.Select(s => !string.IsNullOrEmpty(s));
        Computed<bool> hasError = _error.Select(s => !string.IsNullOrEmpty(s));
        Computed<Color> statusColor = Signal.Combine(_isErrorStatus, themeSignal, (isErr, t) =>
            isErr ? t.StatusDanger : t.TextSecondary);

        return Stack(children:
        [
            Panel()
                .Name("RoomDialogBackdrop")
                .Bg(t => t.ModalBackdrop)
                .OnClick(Close)
                .Fill(),

            Card(
                padding: Insets.LTRB(24f, 22f, 24f, 22f),
                child: Column(spacing: 14f, children:
                [
                    Column(spacing: 4f, children:
                    [
                        Label(_heading).Heading(),
                        Label(_subtitle).Small().Secondary().Wrap().Visible(hasSubtitle),
                    ]),
                    Divider(),
                    Row(spacing: 12f, crossAlign: CrossAxisAlign.Center, children:
                    [
                        Label("房间名").Secondary().Width(76f),
                        TextInput(_name, placeholder: $"最多 {RoomConstants.MaxNameLength} 个字符")
                            .MaxLength(RoomConstants.MaxNameLength)
                            .Enabled(_editable)
                            .OnMounted(go => _nameInput = go.GetComponent<InputField>())
                            .Flex(1),
                    ]).Visible(_showRoomFields),
                    Row(spacing: 12f, crossAlign: CrossAxisAlign.Center, children:
                    [
                        Label("人数上限").Secondary().Width(76f),
                        TextInput(_capacity, placeholder: "0 表示不限")
                            .IntegerOnly()
                            .Enabled(_editable)
                            .OnMounted(go => _capacityInput = go.GetComponent<InputField>())
                            .Flex(1),
                    ]).Visible(_showRoomFields),
                    Row(spacing: 12f, crossAlign: CrossAxisAlign.Center, children:
                    [
                        Label("密码").Secondary().Width(76f),
                        TextInput(_password, placeholder: _passwordPlaceholder)
                            .Password()
                            .MaxLength(RoomConstants.MaxPasswordLength)
                            .Enabled(_editable)
                            .OnMounted(go => _passwordInput = go.GetComponent<InputField>())
                            .Flex(1),
                    ]),
                    Label(_error)
                        .Small()
                        .Color(statusColor)
                        .Wrap()
                        .Visible(hasError),
                    Gap(2f),
                    Row(spacing: 10f, children:
                    [
                        Spacer(),
                        Button(_cancelLabel, Close).Width(92f),
                        Button(_submitLabel, Submit).Confirm().Enabled(_editable).Width(116f),
                    ]),
                ]))
                .Name("RoomDialogCard")
                .Bg(t => t.WindowBg)
                .Radius(t => CornerRadius.All(t.RadiusWindow))
                .Border(1f)
                .RaycastTarget(true)
                .FitContent(horizontal: false, vertical: true)
                .Width(480f)
                .AnchorAlign(TextAnchor.MiddleCenter),
        ])
        .Name("RoomDialogLayer")
        .Fill()
        .Visible(_isOpen);
    }

    public void ShowCreate()
    {
        if (!CanOpen) return;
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
        if (!CanOpen) return;
        RoomInfo current = _client.CurrentRoom;
        if (current == null || current.IsLobby || current.OwnerPlayerId != _client.LocalPlayer.Id)
            return;

        _operation = RoomOperation.Update;
        _roomId = current.Id;
        _heading.Value = "编辑房间";
        _subtitle.Value = string.Empty;
        _name.Value = current.Name;
        _capacity.Value = current.MaxPlayers.ToString();
        Open();
    }

    public void ShowJoin(RoomInfo room)
    {
        if (!CanOpen || room == null) return;
        _operation = RoomOperation.Join;
        _roomId = room.Id;
        _heading.Value = "加入房间";
        _subtitle.Value = $"{room.Name} · {room.PlayerCount} / {(room.MaxPlayers == 0 ? "∞" : room.MaxPlayers.ToString())} 人";
        Open();
    }

    public void Close()
    {
        SetOpen(false);
    }

    public void HandleKeyboard()
    {
        if (!IsOpen)
            return;

        if (Input.GetKeyDown(KeyCode.Escape))
        {
            Close();
            return;
        }

        if (Input.GetKeyDown(KeyCode.Tab) && !_submitted)
        {
            var inputs = new List<InputField>(3);
            if (_nameInput != null && _nameInput.gameObject.activeInHierarchy) inputs.Add(_nameInput);
            if (_capacityInput != null && _capacityInput.gameObject.activeInHierarchy) inputs.Add(_capacityInput);
            if (_passwordInput != null && _passwordInput.gameObject.activeInHierarchy) inputs.Add(_passwordInput);

            if (inputs.Count > 0)
            {
                int index = inputs.FindIndex(i => i.isFocused);
                int direction = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift) ? -1 : 1;
                InputField next = inputs[(index + direction + inputs.Count) % inputs.Count];
                next.Select();
                next.ActivateInputField();
            }
            return;
        }

        if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
            Submit();
    }

    private bool CanOpen =>
        _client != null &&
        _client.IsConnected &&
        _client.CurrentRoom != null &&
        !_client.IsRoomOperationPending;

    private void Open()
    {
        _submitted = false;
        _password.Value = string.Empty;
        SetStatus(null, isError: true);

        bool join = _operation == RoomOperation.Join;
        _showRoomFields.Value = !join;
        _passwordPlaceholder.Value = join
            ? "输入房间密码"
            : _operation == RoomOperation.Update ? "留空表示不修改" : "留空表示不设密码";
        _submitLabel.Value = join ? "加入" : _operation == RoomOperation.Create ? "创建并加入" : "保存";

        RefreshControls();
        SetOpen(true);

        InputField focusTarget = join ? _passwordInput : _nameInput;
        if (focusTarget != null)
        {
            focusTarget.Select();
            focusTarget.ActivateInputField();
        }
    }

    private void SetOpen(bool open)
    {
        bool changed = _isOpen.Value != open;
        if (changed)
            _keyboardGuardFrame = Time.frameCount;

        if (!open)
        {
            _submitted = false;
            _password.Value = string.Empty;
            Deactivate(_passwordInput);
            Deactivate(_nameInput);
            Deactivate(_capacityInput);
        }

        _isOpen.Value = open;
        if (changed)
            ActiveChanged?.Invoke(open);
    }

    private void Submit()
    {
        if (_submitted || _client == null || !_client.IsConnected || _client.IsRoomOperationPending)
            return;

        int maxPlayers = 0;
        if (_operation != RoomOperation.Join)
        {
            if (string.IsNullOrWhiteSpace(_name.Value))
            {
                SetStatus("房间名不能为空。", isError: true);
                return;
            }

            if (!int.TryParse(_capacity.Value, out maxPlayers) || maxPlayers < 0)
            {
                SetStatus("人数上限必须是非负整数，0 表示不限。", isError: true);
                return;
            }
        }

        _submitted = true;
        SetStatus("正在等待服务器确认…", isError: false);
        RefreshControls();

        if (_operation == RoomOperation.Create)
            _client.CreateRoom(_name.Value, _password.Value, maxPlayers);
        else if (_operation == RoomOperation.Join)
            _client.JoinRoom(_roomId, _password.Value);
        else
        {
            RoomPasswordChange change = string.IsNullOrEmpty(_password.Value)
                ? RoomPasswordChange.Keep
                : RoomPasswordChange.Set;
            _client.UpdateRoom(_roomId, _name.Value, maxPlayers, change, _password.Value);
        }
    }

    private void RefreshControls()
    {
        bool editable = !_submitted;
        _editable.Value = editable;
        _cancelLabel.Value = editable ? "取消" : "关闭";
    }

    private void SetStatus(string message, bool isError)
    {
        _isErrorStatus.Value = isError;
        _error.Value = message ?? string.Empty;
    }

    private void OnDisconnected(string reason) => Close();

    private void OnCompleted(RoomOperationResult result)
    {
        if (!IsOpen || !_submitted || result.Operation != _operation)
            return;

        if (result.Error == RoomError.Busy && _client.IsRoomOperationPending)
            return;

        _submitted = false;
        if (result.IsSuccess)
            Close();
        else
        {
            SetStatus(RoomUiText.Error(result.Error), isError: true);
            RefreshControls();
        }
    }

    private void OnCurrentRoomChanged()
    {
        if (!IsOpen || _client == null)
            return;

        RoomInfo room = _client.CurrentRoom;
        if (room == null || (_operation == RoomOperation.Update && (room.Id != _roomId || room.OwnerPlayerId != _client.LocalPlayer.Id)))
            Close();
    }

    private static void Deactivate(InputField input)
    {
        if (input != null && input.isFocused)
            input.DeactivateInputField();
    }
}
