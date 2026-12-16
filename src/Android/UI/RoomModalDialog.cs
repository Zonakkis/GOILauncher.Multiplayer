using System;
using System.Globalization;
using FluentUGUI.Core;
using FluentUGUI.Reactive;
using FluentUGUI.Theme;
using GOILauncher.Multiplayer.Android.Config;
using GOILauncher.Multiplayer.Core.Data.Constants;
using GOILauncher.Multiplayer.Core.Data.Models;
using GOILauncher.Multiplayer.Localization;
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
    private int _roomId;
    private bool _submitted;

    private readonly Signal<bool> _isOpen = Signal.Of(false);
    private readonly Signal<RoomOperation> _operation = Signal.Of(RoomOperation.Create);
    private readonly Signal<string> _subtitle = Signal.Of(string.Empty);
    private readonly Signal<string> _status = Signal.Of(string.Empty);
    private readonly Signal<bool> _isErrorStatus = Signal.Of(true);
    private readonly Signal<bool> _showRoomFields = Signal.Of(true);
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

        Computed<string> heading = Signal.Combine(_operation, L10n.Language, (op, _) =>
        {
            if (op == RoomOperation.Create) return L10n.Get("room.create");
            if (op == RoomOperation.Update) return L10n.Get("room.edit");
            return L10n.Get("room.join_title");
        });

        Computed<string> passwordPlaceholder = Signal.Combine(_operation, L10n.Language, (op, _) =>
        {
            if (op == RoomOperation.Join) return L10n.Get("room.placeholder.enter_password");
            if (op == RoomOperation.Update) return L10n.Get("room.placeholder.password_keep");
            return L10n.Get("room.placeholder.password_optional");
        });

        Computed<string> submitLabel = Signal.Combine(_operation, L10n.Language, (op, _) =>
        {
            if (op == RoomOperation.Join) return L10n.Get("room.join_title");
            if (op == RoomOperation.Create) return L10n.Get("room.create_and_join");
            return L10n.Get("common.save");
        });

        Computed<string> cancelLabel = Signal.Combine(_editable, L10n.Language, (editable, _) =>
            L10n.Get(editable ? "common.cancel" : "common.close"));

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
                    Label(heading).Size(32).Bold(),
                    Label(_subtitle).Size(24).Secondary().Wrap().Visible(hasSubtitle),

                    Row(spacing: 16f, crossAlign: CrossAxisAlign.Center, children:
                    [
                        Label(L10n.Text("room.field.name")).Secondary().Width(176f),
                        TextInput(_name, placeholder: L10n.Text("room.placeholder.max_name_length", RoomConstants.MaxNameLength))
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
                        Label(L10n.Text("room.field.max_players")).Secondary().Width(176f),
                        TextInput(_capacity, placeholder: L10n.Text("room.placeholder.unlimited_capacity"))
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
                        Label(L10n.Text("room.field.password")).Secondary().Width(176f),
                        TextInput(_password, placeholder: passwordPlaceholder)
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
                        Button(cancelLabel, Close)
                            .Bg(t => t.ButtonBg)
                            .TextColor(t => t.TextPrimary)
                            .FontSize(27)
                            .Radius(22f)
                            .Height(64f)
                            .Flex(1),
                        Button(submitLabel, Submit)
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
                .Width(820f)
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

        _operation.Value = RoomOperation.Create;
        _roomId = 0;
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

        _operation.Value = RoomOperation.Update;
        _roomId = current.Id;
        _subtitle.Value = string.Empty;
        _name.Value = current.Name;
        _capacity.Value = current.MaxPlayers.ToString(CultureInfo.InvariantCulture);
        Open();
    }

    public void ShowJoin(RoomInfo room)
    {
        if (!CanOpen || room == null)
            return;

        _operation.Value = RoomOperation.Join;
        _roomId = room.Id;
        string maxText = room.MaxPlayers == 0 ? "∞" : room.MaxPlayers.ToString(CultureInfo.InvariantCulture);
        _subtitle.Value = L10n.Format("room.join_subtitle", RoomUiText.RoomName(room), room.PlayerCount, maxText);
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

        bool isJoin = _operation.Value == RoomOperation.Join;
        _showRoomFields.Value = !isJoin;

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

        RoomOperation operation = _operation.Value;
        int maxPlayers = 0;
        string trimmedName = MultiplayerSettings.TrimOrEmpty(_name.Value);
        if (operation != RoomOperation.Join)
        {
            if (trimmedName.Length == 0)
            {
                SetStatus(L10n.Get("room.validation.name_empty"), isError: true);
                return;
            }

            string capText = MultiplayerSettings.TrimOrEmpty(_capacity.Value);
            if (capText.Length > 0
                && (!int.TryParse(capText, NumberStyles.Integer, CultureInfo.InvariantCulture, out maxPlayers)
                    || maxPlayers < 0))
            {
                SetStatus(L10n.Get("room.validation.invalid_capacity"), isError: true);
                return;
            }
        }

        _submitted = true;
        SetStatus(L10n.Get("room.status.waiting_server"), isError: false);
        RefreshControls();

        if (operation == RoomOperation.Create)
        {
            _client.CreateRoom(trimmedName, _password.Value, maxPlayers);
        }
        else if (operation == RoomOperation.Join)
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
        _editable.Value = !_submitted;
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
            || (_operation.Value == RoomOperation.Update
                && (room.Id != _roomId || room.OwnerPlayerId != _client.LocalPlayer.Id)))
        {
            Close();
        }
    }

    private void OnCompleted(RoomOperationResult result)
    {
        if (!IsOpen || !_submitted || result.Operation != _operation.Value)
            return;

        if (result.Error == RoomError.Busy && _client != null && _client.IsRoomOperationPending)
            return;

        _submitted = false;
        if (result.IsSuccess)
        {
            Close();
            if (result.Operation == RoomOperation.Create)
                _showToast?.Invoke(L10n.Get("android.rooms.toast.created"));
            else if (result.Operation == RoomOperation.Update)
                _showToast?.Invoke(L10n.Get("android.rooms.toast.updated"));
            else if (result.Operation == RoomOperation.Join)
                _showToast?.Invoke(L10n.Get("android.rooms.toast.joined"));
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
    public static string RoomName(RoomInfo room)
    {
        if (room == null)
            return string.Empty;

        return room.IsLobby ? L10n.Get("room.lobby_name") : room.Name;
    }

    public static string FormatError(RoomError error)
    {
        switch (error)
        {
            case RoomError.NotReady: return L10n.Get("room.error.not_ready");
            case RoomError.Busy: return L10n.Get("room.error.busy");
            case RoomError.RoomNotFound: return L10n.Get("room.error.not_found");
            case RoomError.IncorrectPassword: return L10n.Get("room.error.incorrect_password");
            case RoomError.RoomFull: return L10n.Get("room.error.full");
            case RoomError.NotOwner: return L10n.Get("room.error.not_owner");
            case RoomError.InvalidName: return L10n.Format("room.error.invalid_name", RoomConstants.MaxNameLength);
            case RoomError.InvalidCapacity: return L10n.Get("room.error.invalid_capacity");
            case RoomError.InvalidPassword: return L10n.Get("room.error.invalid_password");
            case RoomError.StaleMembership: return L10n.Get("room.error.stale_membership");
            default: return L10n.Get("room.error.not_allowed");
        }
    }
}
