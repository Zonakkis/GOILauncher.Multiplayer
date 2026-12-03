using System;
using System.Globalization;
using GOILauncher.Multiplayer.Android.Config;
using GOILauncher.Multiplayer.Core.Data.Constants;
using GOILauncher.Multiplayer.Core.Data.Models;
using GOILauncher.Multiplayer.Unity;
using MGC.UI.Controls;
using UnityEngine;
using UnityEngine.UI;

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

    private GameObject _modalRoot;
    private Image _backdropImage;
    private RoundedRect _cardBg;
    private Text _heading;
    private Text _subtitle;
    private Text _statusText;
    private GameObject _nameRow;
    private GameObject _capacityRow;
    private Text _nameLabel;
    private Text _capacityLabel;
    private Text _passwordLabel;
    private InputField _nameInput;
    private InputField _capacityInput;
    private InputField _passwordInput;
    private RoundedRect _nameInputBg;
    private RoundedRect _capacityInputBg;
    private RoundedRect _passwordInputBg;
    private Button _submitButton;
    private Button _cancelButton;
    private RoundedRect _submitBg;
    private RoundedRect _cancelBg;
    private Text _submitLabel;
    private Text _cancelLabel;

    public bool IsOpen => _modalRoot != null && _modalRoot.activeSelf;

    public event Action<bool> OpenChanged;

    public RoomModalDialog(Action<string> showToast)
    {
        _showToast = showToast;
    }

    public void CreateContent(Transform canvasRoot)
    {
        MgcPalette theme = AndroidTheme.Current;

        // 遮罩与弹窗卡片作为兄弟节点，避免点击卡片空白处事件冒泡到遮罩 Button 误关弹窗。
        _modalRoot = MobileUiKit.CreateNode("RoomModalRoot", canvasRoot);
        MobileUiKit.Stretch(_modalRoot);

        GameObject backdrop = MobileUiKit.CreateFlatPanel("RoomModalBackdrop", _modalRoot.transform, theme.ModalBackdrop, raycastTarget: true);
        _backdropImage = backdrop.GetComponent<Image>();
        MobileUiKit.Stretch(backdrop);
        Button backdropButton = backdrop.AddComponent<Button>();
        backdropButton.transition = Selectable.Transition.None;
        backdropButton.onClick.AddListener(() =>
        {
            if (!_submitted)
                Close();
        });

        _cardBg = MobileUiKit.CreateRoundedPanel("RoomModalCard", _modalRoot.transform, theme.WindowBg,
            radius: 26f, strokeWidth: 0f, strokeColor: null, raycastTarget: true);
        GameObject card = _cardBg.gameObject;
        RectTransform cardRt = card.GetComponent<RectTransform>();
        cardRt.anchorMin = new Vector2(0.5f, 0.5f);
        cardRt.anchorMax = new Vector2(0.5f, 0.5f);
        cardRt.pivot = new Vector2(0.5f, 0.5f);
        cardRt.sizeDelta = new Vector2(800f, 0f);
        cardRt.anchoredPosition = Vector2.zero;

        MobileUiKit.AddVerticalLayout(card, spacing: 18f, padLeft: 34, padRight: 34, padTop: 30, padBottom: 30);
        ContentSizeFitter fitter = card.AddComponent<ContentSizeFitter>();
        fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        _heading = MobileUiKit.CreateText("Heading", card.transform, string.Empty, 32, theme.TextPrimary, TextAnchor.MiddleLeft, FontStyle.Bold);
        MobileUiKit.SetLayout(_heading.gameObject, minHeight: 42f, preferredHeight: 42f, flexibleHeight: 0f);

        _subtitle = MobileUiKit.CreateText("Subtitle", card.transform, string.Empty, 24, theme.TextSecondary, TextAnchor.MiddleLeft, FontStyle.Normal, wrap: true);
        MobileUiKit.SetLayout(_subtitle.gameObject, minHeight: 32f, preferredHeight: 32f, flexibleHeight: 0f);

        _nameInput = CreateFieldRow(card.transform, "Name", "房间名", $"最多 {RoomConstants.MaxNameLength} 个字符",
            InputField.ContentType.Standard, RoomConstants.MaxNameLength, out _nameRow, out _nameLabel, out _nameInputBg);
        _capacityInput = CreateFieldRow(card.transform, "Capacity", "人数上限", "0 表示不限",
            InputField.ContentType.IntegerNumber, 4, out _capacityRow, out _capacityLabel, out _capacityInputBg);
        _passwordInput = CreateFieldRow(card.transform, "Password", "密码", "输入房间密码",
            InputField.ContentType.Password, RoomConstants.MaxPasswordLength, out _, out _passwordLabel, out _passwordInputBg);

        _statusText = MobileUiKit.CreateText("Status", card.transform, string.Empty, 24, theme.StatusDanger, TextAnchor.MiddleLeft, FontStyle.Normal, wrap: true);
        MobileUiKit.SetLayout(_statusText.gameObject, minHeight: 32f, preferredHeight: 32f, flexibleHeight: 0f);
        _statusText.gameObject.SetActive(false);

        GameObject buttonRow = MobileUiKit.CreateNode("Buttons", card.transform);
        MobileUiKit.AddHorizontalLayout(buttonRow, spacing: 16f, forceExpandWidth: true, forceExpandHeight: false, childAlignment: TextAnchor.MiddleLeft);
        MobileUiKit.SetLayout(buttonRow, minHeight: 64f, preferredHeight: 64f, flexibleHeight: 0f);

        _cancelButton = MobileUiKit.CreateRoundedButton("Cancel", buttonRow.transform, "取消", theme.ButtonIdleBg,
            Close, out _cancelBg, out _cancelLabel, fontSize: 27, height: 64f, radius: 22f, textColor: theme.TextPrimary);
        _submitButton = MobileUiKit.CreateRoundedButton("Submit", buttonRow.transform, "确认", theme.Highlight,
            Submit, out _submitBg, out _submitLabel, fontSize: 27, height: 64f, radius: 22f, textColor: theme.TextOnHighlight);

        _modalRoot.SetActive(false);
    }

    public void ApplyTheme(MgcPalette theme)
    {
        if (_modalRoot == null)
            return;

        _backdropImage.color = theme.ModalBackdrop;
        _cardBg.SetFill(theme.WindowBg);
        _heading.color = theme.TextPrimary;
        _subtitle.color = theme.TextSecondary;

        ApplyFieldTheme(_nameLabel, _nameInput, _nameInputBg, theme);
        ApplyFieldTheme(_capacityLabel, _capacityInput, _capacityInputBg, theme);
        ApplyFieldTheme(_passwordLabel, _passwordInput, _passwordInputBg, theme);

        _cancelBg.SetFill(theme.ButtonIdleBg);
        _cancelLabel.color = theme.TextPrimary;

        _submitBg.SetFill(theme.Highlight);
        _submitLabel.color = theme.TextOnHighlight;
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
        _heading.text = "创建房间";
        SetSubtitle(null);
        _nameInput.text = string.Empty;
        _capacityInput.text = "0";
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
        _heading.text = "编辑房间";
        SetSubtitle(null);
        _nameInput.text = current.Name;
        _capacityInput.text = current.MaxPlayers.ToString(CultureInfo.InvariantCulture);
        Open();
    }

    public void ShowJoin(RoomInfo room)
    {
        if (!CanOpen || room == null)
            return;

        _operation = RoomOperation.Join;
        _roomId = room.Id;
        _heading.text = "加入房间";
        string maxText = room.MaxPlayers == 0 ? "∞" : room.MaxPlayers.ToString(CultureInfo.InvariantCulture);
        SetSubtitle($"{room.Name}  ·  {room.PlayerCount} / {maxText} 人");
        Open();
    }

    public void Close()
    {
        bool wasOpen = IsOpen;
        _submitted = false;
        if (_passwordInput != null)
        {
            _passwordInput.DeactivateInputField();
            _passwordInput.text = string.Empty;
        }
        if (_nameInput != null)
            _nameInput.DeactivateInputField();
        if (_capacityInput != null)
            _capacityInput.DeactivateInputField();

        if (_modalRoot != null)
            _modalRoot.SetActive(false);

        if (wasOpen)
            OpenChanged?.Invoke(false);
    }

    private bool CanOpen => _client != null && _client.IsConnected && _client.CurrentRoom != null && !_client.IsRoomOperationPending;

    private void Open()
    {
        _submitted = false;
        _passwordInput.text = string.Empty;
        SetStatus(null, AndroidTheme.Current.StatusDanger);

        bool isJoin = _operation == RoomOperation.Join;
        _nameRow.SetActive(!isJoin);
        _capacityRow.SetActive(!isJoin);

        SetPlaceholder(_passwordInput, isJoin
            ? "请输入房间密码"
            : _operation == RoomOperation.Update ? "留空表示不修改密码" : "留空表示不设密码");

        _submitLabel.text = isJoin ? "加入房间" : _operation == RoomOperation.Create ? "创建并加入" : "保存修改";

        bool wasOpen = IsOpen;
        _modalRoot.SetActive(true);
        _modalRoot.transform.SetAsLastSibling();
        RefreshControls();

        if (!wasOpen)
            OpenChanged?.Invoke(true);
    }

    private void Submit()
    {
        if (_submitted || _client == null || !_client.IsConnected || _client.IsRoomOperationPending)
            return;

        MgcPalette theme = AndroidTheme.Current;
        int maxPlayers = 0;
        string trimmedName = MultiplayerSettings.TrimOrEmpty(_nameInput.text);
        if (_operation != RoomOperation.Join)
        {
            if (trimmedName.Length == 0)
            {
                SetStatus("房间名不能为空。", theme.StatusDanger);
                return;
            }

            string capText = MultiplayerSettings.TrimOrEmpty(_capacityInput.text);
            if (capText.Length > 0
                && (!int.TryParse(capText, NumberStyles.Integer, CultureInfo.InvariantCulture, out maxPlayers)
                    || maxPlayers < 0))
            {
                SetStatus("人数上限必须是非负整数，0 表示不限。", theme.StatusDanger);
                return;
            }
        }

        _submitted = true;
        SetStatus("正在等待服务器确认...", theme.TextSecondary);
        RefreshControls();

        if (_operation == RoomOperation.Create)
        {
            _client.CreateRoom(trimmedName, _passwordInput.text, maxPlayers);
        }
        else if (_operation == RoomOperation.Join)
        {
            _client.JoinRoom(_roomId, _passwordInput.text);
        }
        else
        {
            RoomPasswordChange change = string.IsNullOrEmpty(_passwordInput.text)
                ? RoomPasswordChange.Keep
                : RoomPasswordChange.Set;
            _client.UpdateRoom(_roomId, trimmedName, maxPlayers, change, _passwordInput.text);
        }
    }

    private void RefreshControls()
    {
        bool editable = !_submitted;
        _submitButton.interactable = editable;
        _cancelLabel.text = editable ? "取消" : "关闭";
        _nameInput.interactable = editable;
        _capacityInput.interactable = editable;
        _passwordInput.interactable = editable;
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

        SetStatus(RoomUiText.FormatError(result.Error), AndroidTheme.Current.StatusDanger);
        RefreshControls();
    }

    private void SetSubtitle(string text)
    {
        _subtitle.text = text ?? string.Empty;
        _subtitle.gameObject.SetActive(!string.IsNullOrEmpty(text));
    }

    private void SetStatus(string text, Color color)
    {
        _statusText.text = text ?? string.Empty;
        _statusText.color = color;
        _statusText.gameObject.SetActive(!string.IsNullOrEmpty(text));
    }

    private static void SetPlaceholder(InputField input, string text)
    {
        if (input != null && input.placeholder is Text placeholder)
            placeholder.text = text ?? string.Empty;
    }

    private static void ApplyFieldTheme(Text label, InputField input, RoundedRect bg, MgcPalette theme)
    {
        label.color = theme.TextSecondary;
        bg.SetFill(theme.InputBg);
        input.caretColor = theme.TextPrimary;
        if (input.textComponent != null)
            input.textComponent.color = theme.TextPrimary;
        if (input.placeholder is Text ph)
            ph.color = theme.TextSecondary;
    }

    private static InputField CreateFieldRow(
        Transform parent,
        string id,
        string label,
        string placeholder,
        InputField.ContentType contentType,
        int characterLimit,
        out GameObject row,
        out Text labelText,
        out RoundedRect inputBg)
    {
        row = MobileUiKit.CreateNode(id + "Row", parent);
        MobileUiKit.AddHorizontalLayout(row, spacing: 16f, forceExpandWidth: false, forceExpandHeight: false, childAlignment: TextAnchor.MiddleLeft);
        MobileUiKit.SetLayout(row, minHeight: 62f, preferredHeight: 62f, flexibleHeight: 0f);

        labelText = MobileUiKit.CreateText(id + "Label", row.transform, label, 25, AndroidTheme.Current.TextSecondary, TextAnchor.MiddleLeft);
        MobileUiKit.SetLayout(labelText.gameObject, minWidth: 136f, preferredWidth: 136f, flexibleWidth: 0f, minHeight: 62f, preferredHeight: 62f, flexibleHeight: 0f);

        return MobileUiKit.CreateRoundedInputField(id + "Input", row.transform, placeholder, string.Empty,
            out inputBg, fontSize: 25, height: 62f, radius: 14f, contentType: contentType, characterLimit: characterLimit);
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
