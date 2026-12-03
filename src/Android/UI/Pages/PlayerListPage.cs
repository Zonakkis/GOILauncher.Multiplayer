using System;
using System.Collections.Generic;
using GOILauncher.Multiplayer.Core.Data.Models;
using GOILauncher.Multiplayer.Unity;
using GOILauncher.Multiplayer.Unity.Extensions;
using GOILauncher.Multiplayer.Unity.Player;
using MGC.UI.Controls;
using UnityEngine;
using UnityEngine.UI;

namespace GOILauncher.Multiplayer.Android.UI.Pages;

/// <summary>
/// MGC 风格玩家列表页：展示当前房间与房主、在线玩家卡片、实时距离（节流刷新）与一键传送。
/// </summary>
internal sealed class PlayerListPage : IAndroidPage
{
    private const float DistanceRefreshInterval = 0.15f;

    private readonly Action<string> _showToast;
    private readonly Action _closePanel;

    private IMultiplayerClient _client;
    private Text _pageTitle;
    private Text _roomSummaryText;
    private Transform _listContent;
    private Text _emptyText;
    private readonly List<PlayerCard> _cards = new List<PlayerCard>();
    private float _distanceTimer;

    public string Title => "玩家列表";

    public GameObject Root { get; private set; }

    public PlayerListPage(Action<string> showToast, Action closePanel)
    {
        _showToast = showToast;
        _closePanel = closePanel;
    }

    public void CreateContent(Transform parent)
    {
        MgcPalette theme = AndroidTheme.Current;

        Root = MobileUiKit.CreateNode("PlayerListPage", parent);
        MobileUiKit.Stretch(Root);
        MobileUiKit.AddVerticalLayout(Root, spacing: 14f, padTop: 6, padBottom: 6, forceExpandHeight: false);

        // 顶部栏：标题 + 当前房间与房主摘要
        GameObject header = MobileUiKit.CreateNode("Header", Root.transform);
        MobileUiKit.AddHorizontalLayout(header, spacing: 16f, forceExpandHeight: false, childAlignment: TextAnchor.MiddleLeft);
        MobileUiKit.SetLayout(header, minHeight: 52f, preferredHeight: 52f, flexibleHeight: 0f);

        _pageTitle = MobileUiKit.CreateText("SectionTitle", header.transform, "玩家列表", 28, theme.TextPrimary, TextAnchor.MiddleLeft, FontStyle.Bold);
        MobileUiKit.SetLayout(_pageTitle.gameObject, minWidth: 140f, preferredWidth: 150f, flexibleWidth: 0f, minHeight: 48f, preferredHeight: 48f, flexibleHeight: 0f);

        _roomSummaryText = MobileUiKit.CreateText("RoomSummary", header.transform, string.Empty, 23, theme.TextSecondary, TextAnchor.MiddleRight);
        MobileUiKit.SetLayout(_roomSummaryText.gameObject, flexibleWidth: 1f, minHeight: 44f, preferredHeight: 44f, flexibleHeight: 0f);

        MobileUiKit.CreateVerticalScrollView("PlayerScrollView", Root.transform, out _listContent, spacing: 12f, padding: 2);

        _emptyText = MobileUiKit.CreateText("EmptyState", _listContent, string.Empty, 25, theme.TextSecondary, TextAnchor.MiddleCenter);
        MobileUiKit.SetLayout(_emptyText.gameObject, minHeight: 160f, preferredHeight: 160f, flexibleWidth: 1f, flexibleHeight: 0f);

        PopulatePlayers();
        Refresh();
    }

    public void ApplyTheme(MgcPalette theme)
    {
        if (Root == null)
            return;

        _pageTitle.color = theme.TextPrimary;
        _roomSummaryText.color = theme.TextSecondary;
        _emptyText.color = theme.TextSecondary;
        Refresh();
    }

    public void Bind(IMultiplayerClient client)
    {
        if (client == null || _client != null)
            throw new InvalidOperationException("PlayerListPage: Bind and Unbind must alternate.");

        _client = client;
        _client.Connected += OnRosterChanged;
        _client.Disconnected += OnDisconnected;
        _client.PlayerListUpdated += OnRosterChanged;
        _client.CurrentRoomChanged += OnRosterChanged;

        PopulatePlayers();
        Refresh();
    }

    public void Unbind()
    {
        if (_client == null)
            return;

        _client.Connected -= OnRosterChanged;
        _client.Disconnected -= OnDisconnected;
        _client.PlayerListUpdated -= OnRosterChanged;
        _client.CurrentRoomChanged -= OnRosterChanged;
        _client = null;

        // 必须清掉上一轮的 PlayerView（它引用了上一轮容器的服务）。
        PopulatePlayers();
        Refresh();
    }

    public void SetActive(bool active)
    {
        if (Root != null)
            Root.SetActive(active);

        if (active)
        {
            _distanceTimer = 0f;
            PopulatePlayers();
            Refresh();
        }
    }

    public void Tick(float unscaledDeltaTime)
    {
        if (Root == null || !Root.activeSelf || _client == null || !_client.IsConnected || _cards.Count == 0)
            return;

        _distanceTimer += unscaledDeltaTime;
        if (_distanceTimer < DistanceRefreshInterval)
            return;

        _distanceTimer = 0f;
        RefreshDynamicFields();
    }

    public void Refresh()
    {
        if (Root == null)
            return;

        RefreshRoomSummary();
        RefreshDynamicFields();
        RefreshEmptyState();
    }

    private void PopulatePlayers()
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

        foreach (PlayerView player in _client.Players)
            _cards.Add(CreatePlayerCard(player));
    }

    private PlayerCard CreatePlayerCard(PlayerView player)
    {
        MgcPalette theme = AndroidTheme.Current;

        RoundedRect cardBg = MobileUiKit.CreateRoundedPanel("Player_" + player.Id, _listContent, theme.CardBg,
            radius: 18f, strokeWidth: 0f, strokeColor: null, raycastTarget: false);
        GameObject cardGo = cardBg.gameObject;
        MobileUiKit.AddHorizontalLayout(cardGo, spacing: 18f, padLeft: 24, padRight: 20, padTop: 14, padBottom: 14, forceExpandHeight: false, childAlignment: TextAnchor.MiddleLeft);
        MobileUiKit.SetLayout(cardGo, minHeight: 90f, preferredHeight: 90f, flexibleWidth: 1f, flexibleHeight: 0f);

        GameObject infoCol = MobileUiKit.CreateNode("Info", cardGo.transform);
        MobileUiKit.AddVerticalLayout(infoCol, spacing: 4f, forceExpandHeight: false, childAlignment: TextAnchor.MiddleLeft);
        MobileUiKit.SetLayout(infoCol, flexibleWidth: 1f, flexibleHeight: 0f);

        Text name = MobileUiKit.CreateText("Name", infoCol.transform, string.Empty, 27, theme.TextPrimary, TextAnchor.MiddleLeft, FontStyle.Bold);
        MobileUiKit.SetLayout(name.gameObject, minHeight: 34f, preferredHeight: 34f, flexibleHeight: 0f);

        Text meta = MobileUiKit.CreateText("Meta", infoCol.transform, string.Empty, 22, theme.TextSecondary, TextAnchor.MiddleLeft);
        MobileUiKit.SetLayout(meta.gameObject, minHeight: 28f, preferredHeight: 28f, flexibleHeight: 0f);

        GameObject rightCol = MobileUiKit.CreateNode("Action", cardGo.transform);
        MobileUiKit.AddHorizontalLayout(rightCol, spacing: 0f, forceExpandWidth: true, forceExpandHeight: false, childAlignment: TextAnchor.MiddleRight);
        MobileUiKit.SetLayout(rightCol, minWidth: 144f, preferredWidth: 144f, flexibleWidth: 0f, minHeight: 52f, preferredHeight: 52f, flexibleHeight: 0f);

        int playerId = player.Id;
        Button tpBtn = MobileUiKit.CreateRoundedButton(
            "Teleport", rightCol.transform, "传送", theme.Highlight,
            () => OnTeleportClicked(playerId), out RoundedRect tpBg, out Text tpLabel,
            fontSize: 24, width: 138f, height: 52f, radius: 22f,
            textColor: theme.TextOnHighlight, pressFeedback: false);

        RoundedRect selfBadgeBg = MobileUiKit.CreateRoundedPanel("SelfBadge", rightCol.transform, theme.ButtonIdleBg,
            radius: 22f, raycastTarget: false);
        MobileUiKit.SetLayout(selfBadgeBg.gameObject, minWidth: 138f, preferredWidth: 138f, minHeight: 46f, preferredHeight: 46f, flexibleHeight: 0f);
        Text selfBadgeLabel = MobileUiKit.CreateText("SelfLabel", selfBadgeBg.transform, "自己", 22, theme.TextSecondary, TextAnchor.MiddleCenter, FontStyle.Bold);
        MobileUiKit.Stretch(selfBadgeLabel.gameObject, 10f, 4f, 10f, 4f);

        return new PlayerCard
        {
            Root = cardGo,
            CardBg = cardBg,
            Name = name,
            Meta = meta,
            TeleportButton = tpBtn,
            TeleportBg = tpBg,
            TeleportLabel = tpLabel,
            SelfBadgeBg = selfBadgeBg,
            SelfBadgeLabel = selfBadgeLabel,
            View = player
        };
    }

    private void RefreshRoomSummary()
    {
        if (_roomSummaryText == null)
            return;

        if (_client == null || !_client.IsConnected)
        {
            _roomSummaryText.text = string.Empty;
            return;
        }

        RoomInfo room = _client.CurrentRoom;
        if (room == null)
        {
            _roomSummaryText.text = "正在同步房间信息...";
            return;
        }

        string ownerText = string.Empty;
        if (!room.IsLobby && room.OwnerPlayerId.HasValue
            && _client.TryGetPlayer(room.OwnerPlayerId.Value, out PlayerView owner)
            && !string.IsNullOrEmpty(owner.Name))
        {
            ownerText = $"  ·  房主：{owner.Name}";
        }

        _roomSummaryText.text = $"{room.Name}{ownerText}  ·  {_cards.Count} 人在线";
    }

    private void RefreshDynamicFields()
    {
        MgcPalette theme = AndroidTheme.Current;
        RoomInfo room = _client?.CurrentRoom;

        for (int i = 0; i < _cards.Count; i++)
        {
            PlayerCard card = _cards[i];
            PlayerView p = card.View;

            card.CardBg.SetFill(theme.CardBg);

            bool isOwner = room != null && !room.IsLobby && room.OwnerPlayerId == p.Id;
            string nameSuffix = isOwner ? "  [房主]" : string.Empty;
            card.Name.text = p.Name + nameSuffix;
            card.Name.color = p.IsLocal ? theme.StatusSuccess : theme.TextPrimary;

            string platform = p.Platform.ToReadableString();
            string state = p.IsInGame ? "游戏中" : "主菜单";
            float? distance = p.Distance;
            string distText = distance.HasValue
                ? $"  ·  距离 {distance.Value:F1}m"
                : string.Empty;

            card.Meta.text = $"{platform}  ·  {state}{distText}";
            card.Meta.color = theme.TextSecondary;

            if (p.IsLocal)
            {
                card.TeleportButton.gameObject.SetActive(false);
                card.SelfBadgeBg.gameObject.SetActive(true);
                card.SelfBadgeBg.SetFill(theme.ButtonIdleBg);
                card.SelfBadgeLabel.color = theme.TextSecondary;
            }
            else
            {
                card.SelfBadgeBg.gameObject.SetActive(false);
                card.TeleportButton.gameObject.SetActive(true);
                bool canTeleport = distance.HasValue;
                card.TeleportButton.interactable = canTeleport;
                card.TeleportBg.SetFill(canTeleport ? theme.Highlight : theme.ButtonIdleBg);
                card.TeleportLabel.color = canTeleport ? theme.TextOnHighlight : theme.TextSecondary;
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
            msg = "正在同步玩家名单...";
        else if (_cards.Count == 0)
            msg = "当前房间暂无玩家";

        _emptyText.text = msg ?? string.Empty;
        _emptyText.gameObject.SetActive(!string.IsNullOrEmpty(msg));
    }

    private void OnTeleportClicked(int playerId)
    {
        if (_client == null || !_client.IsConnected)
            return;

        if (!_client.TryGetPlayer(playerId, out PlayerView target) || !target.Distance.HasValue)
        {
            _showToast?.Invoke("该玩家当前不在可传送状态");
            RefreshDynamicFields();
            return;
        }

        _client.TeleportTo(playerId);
        _closePanel?.Invoke();
        _showToast?.Invoke($"已传送到 {target.Name}");
    }

    private void OnRosterChanged()
    {
        PopulatePlayers();
        Refresh();
    }

    private void OnDisconnected(string reason)
    {
        PopulatePlayers();
        Refresh();
    }

    private sealed class PlayerCard
    {
        public GameObject Root;
        public RoundedRect CardBg;
        public Text Name;
        public Text Meta;
        public Button TeleportButton;
        public RoundedRect TeleportBg;
        public Text TeleportLabel;
        public RoundedRect SelfBadgeBg;
        public Text SelfBadgeLabel;
        public PlayerView View;
    }
}
