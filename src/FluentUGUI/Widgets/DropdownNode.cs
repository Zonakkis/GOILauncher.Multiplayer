using System;
using System.Collections.Generic;
using FluentUGUI.Core;
using FluentUGUI.Graphics;
using FluentUGUI.Reactive;
using FluentUGUI.Theme;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace FluentUGUI.Widgets;

/// <summary>
/// 泛型下拉选择框：
/// 展开时自动将浮层菜单投射（Portal）到根 Canvas 顶层，避免被外层 ScrollView 的 RectMask2D 裁切；
/// 空间不足时自动向上翻转，触发器隐藏或作用域释放时自动清理浮层。
/// </summary>
public sealed class DropdownNode<T> : UiNode
{
    private readonly Val<T> _selected;
    private readonly IEnumerable<T> _optionsSource;
    private readonly Action<T> _onChanged;
    private readonly Func<T, string> _labelSelector;
    private readonly IEqualityComparer<T> _comparer;

    private Val<string> _placeholder = new("...");
    private ThemeVal<Color> _bg = new(t => t.InputBg);
    private ThemeVal<Color> _strokeColor = new(t => t.Border);
    private ThemeVal<Color> _textColor = new(t => t.TextPrimary);
    private ThemeVal<CornerRadius> _radius = new(t => CornerRadius.All(t.RadiusControl));
    private ThemeVal<int> _fontSize = new(t => t.FontBody);
    private float _strokeWidth = 1f;
    private float _maxDropdownHeight = 260f;
    private float _itemHeight = 34f;
    private Val<bool>? _enabled;
    private List<Func<UiScope, Action, IDisposable>> _refreshTriggers;

    public DropdownNode(
        Signal<T> selected,
        IEnumerable<T> options,
        Func<T, string> labelSelector = null,
        IEqualityComparer<T> comparer = null)
        : this(
            new Val<T>(selected ?? throw new ArgumentNullException(nameof(selected))),
            options,
            next => selected.Value = next,
            labelSelector,
            comparer)
    {
    }

    public DropdownNode(
        Val<T> selected,
        IEnumerable<T> options,
        Action<T> onChanged,
        Func<T, string> labelSelector = null,
        IEqualityComparer<T> comparer = null)
    {
        _selected = selected;
        _optionsSource = options ?? throw new ArgumentNullException(nameof(options));
        _onChanged = onChanged;
        _labelSelector = labelSelector ?? DefaultLabel;
        _comparer = comparer ?? EqualityComparer<T>.Default;
    }

    protected override string DefaultName => "Dropdown";

    public DropdownNode<T> Placeholder(Val<string> placeholder)
    {
        _placeholder = placeholder;
        return this;
    }

    public DropdownNode<T> Bg(ThemeVal<Color> color)
    {
        _bg = color;
        return this;
    }

    public DropdownNode<T> Bg(Func<UiTheme, Color> selector) => Bg(new ThemeVal<Color>(selector));

    public DropdownNode<T> Radius(ThemeVal<CornerRadius> radius)
    {
        _radius = radius;
        return this;
    }

    public DropdownNode<T> Radius(float radius) => Radius(new ThemeVal<CornerRadius>(CornerRadius.All(radius)));

    public DropdownNode<T> Stroke(float width, ThemeVal<Color> color)
    {
        _strokeWidth = width;
        _strokeColor = color;
        return this;
    }

    public DropdownNode<T> Stroke(float width, Func<UiTheme, Color> selector) => Stroke(width, new ThemeVal<Color>(selector));

    public DropdownNode<T> FontSize(ThemeVal<int> size)
    {
        _fontSize = size;
        return this;
    }

    public DropdownNode<T> FontSize(int size) => FontSize(new ThemeVal<int>(size));

    public DropdownNode<T> MaxDropdownHeight(float height)
    {
        _maxDropdownHeight = height < 60f ? 60f : height;
        return this;
    }

    public DropdownNode<T> ItemHeight(float height)
    {
        _itemHeight = height < 24f ? 24f : height;
        return this;
    }

    public DropdownNode<T> Enabled(Val<bool> enabled)
    {
        _enabled = enabled;
        return this;
    }

    /// <summary>
    /// 订阅外部刷新信号（例如语言切换）：信号变更时重算触发器显示文本并收起已展开的菜单浮层，
    /// 使 <c>labelSelector</c> 返回的文案可随外部状态热更新。
    /// </summary>
    public DropdownNode<T> RefreshOn<TTrigger>(ISignal<TTrigger> trigger)
    {
        if (trigger == null)
            throw new ArgumentNullException(nameof(trigger));

        _refreshTriggers ??= new List<Func<UiScope, Action, IDisposable>>();
        _refreshTriggers.Add((scope, onRefresh) =>
            trigger.Bind(scope, _ => onRefresh(), emitImmediately: false));
        return this;
    }

    internal void BindRefreshTriggers(UiScope scope, Action onRefresh)
    {
        if (_refreshTriggers == null || scope == null || onRefresh == null)
            return;

        for (int i = 0; i < _refreshTriggers.Count; i++)
            _refreshTriggers[i](scope, onRefresh);
    }

    protected override GameObject CreateGameObject(Transform parent, UiContext context)
    {
        GameObject triggerGo = RectTransformHelper.CreateNode(ResolveName(), parent);
        RectTransform triggerRt = triggerGo.GetComponent<RectTransform>();

        RoundedRectGraphic bg = triggerGo.AddComponent<RoundedRectGraphic>();
        bg.color = Color.white;
        bg.Feather = 1.2f;
        bg.raycastTarget = true;

        _bg.Bind(context.Theme, context.Scope, c =>
        {
            if (bg != null) bg.FillColor = c;
        });

        _radius.Bind(context.Theme, context.Scope, r =>
        {
            if (bg != null) bg.Radius = r;
        });

        if (_strokeWidth > 0f && _strokeColor.HasValue)
        {
            float sw = _strokeWidth;
            _strokeColor.Bind(context.Theme, context.Scope, c =>
            {
                if (bg != null) bg.SetStroke(sw, c);
            });
        }

        HorizontalLayoutGroup row = triggerGo.AddComponent<HorizontalLayoutGroup>();
        row.spacing = 8f;
        row.padding = Insets.Symmetric(12f, 6f).ToRectOffset();
        row.childControlWidth = true;
        row.childControlHeight = true;
        row.childForceExpandWidth = false;
        row.childForceExpandHeight = false;
        row.childAlignment = TextAnchor.MiddleLeft;

        // 选中项文字
        GameObject labelGo = RectTransformHelper.CreateNode("ValueLabel", triggerGo.transform);
        LayoutElement labelLe = labelGo.AddComponent<LayoutElement>();
        labelLe.flexibleWidth = 1f;
        labelLe.minWidth = 0f;

        Text valueText = labelGo.AddComponent<Text>();
        valueText.font = context.Font;
        valueText.alignment = TextAnchor.MiddleLeft;
        valueText.supportRichText = false;
        valueText.raycastTarget = false;
        valueText.horizontalOverflow = HorizontalWrapMode.Overflow;
        valueText.verticalOverflow = VerticalWrapMode.Truncate;

        // 右侧程序化箭头
        GameObject chevronGo = RectTransformHelper.CreateNode("Chevron", triggerGo.transform);
        LayoutElement chevronLe = chevronGo.AddComponent<LayoutElement>();
        chevronLe.minWidth = 14f;
        chevronLe.preferredWidth = 14f;
        chevronLe.minHeight = 14f;
        chevronLe.preferredHeight = 14f;
        chevronLe.flexibleWidth = 0f;
        chevronLe.flexibleHeight = 0f;

        ChevronGraphic chevron = chevronGo.AddComponent<ChevronGraphic>();
        chevron.Thickness = 1.8f;
        chevron.raycastTarget = false;

        _fontSize.Bind(context.Theme, context.Scope, size =>
        {
            if (valueText != null) valueText.fontSize = size;
        });

        Color resolvedPrimaryText = Color.white;
        Color resolvedMutedText = Color.gray;
        T currentValue = _selected.Current;
        string currentPlaceholder = _placeholder.Current ?? string.Empty;

        void RefreshTriggerText()
        {
            if (valueText == null)
                return;

            bool hasMatch = TryResolveLabel(currentValue, out string label);
            valueText.text = hasMatch ? label : currentPlaceholder;
            valueText.color = hasMatch ? resolvedPrimaryText : resolvedMutedText;
        }

        _textColor.Bind(context.Theme, context.Scope, c =>
        {
            resolvedPrimaryText = c;
            RefreshTriggerText();
        });

        context.Theme.Bind(context.Scope, theme =>
        {
            resolvedMutedText = theme.TextMuted;
            if (chevron != null) chevron.color = theme.TextSecondary;
            RefreshTriggerText();
        });

        _placeholder.Bind(context.Scope, ph =>
        {
            currentPlaceholder = ph ?? string.Empty;
            RefreshTriggerText();
        });

        _selected.Bind(context.Scope, val =>
        {
            currentValue = val;
            RefreshTriggerText();
        });

        Button button = triggerGo.AddComponent<Button>();
        button.targetGraphic = bg;
        RectTransformHelper.BindInteractiveColors(
            button,
            context,
            darkHover: 1.06f,
            lightHover: 0.94f,
            darkPressed: 0.90f,
            lightPressed: 0.88f,
            disabledAlpha: 0.55f);

        if (_enabled.HasValue)
        {
            _enabled.Value.Bind(context.Scope, interactable =>
            {
                if (button != null) button.interactable = interactable;
            });
        }

        MountedNode openPopup = null;
        Action closeAction = null;

        void ClosePopup()
        {
            if (openPopup == null)
                return;

            if (closeAction != null)
                UiRoot.UnregisterOpenPopup(closeAction);

            MountedNode popup = openPopup;
            openPopup = null;
            popup.Dispose();

            if (chevron != null)
                chevron.Flipped = false;
        }

        closeAction = ClosePopup;

        void OpenPopup()
        {
            if (openPopup != null || triggerRt == null)
                return;

            Canvas rootCanvas = triggerGo.GetComponentInParent<Canvas>();
            if (rootCanvas != null)
                rootCanvas = rootCanvas.rootCanvas;
            if (rootCanvas == null)
                return;

            List<T> items = SnapshotOptions();
            if (items.Count == 0)
                return;

            RectTransform canvasRt = rootCanvas.GetComponent<RectTransform>();
            var corners = new Vector3[4];
            triggerRt.GetWorldCorners(corners);

            Vector3 bl = canvasRt.InverseTransformPoint(corners[0]);
            Vector3 tr = canvasRt.InverseTransformPoint(corners[2]);
            float triggerWidth = Mathf.Max(tr.x - bl.x, 120f);
            float triggerBottomY = bl.y;
            float triggerTopY = tr.y;
            float triggerLeftX = bl.x;

            const float popupGap = 4f;
            const float popupPadding = 5f;
            const float itemSpacing = 2f;
            const float screenMargin = 10f;

            float rawHeight = items.Count * _itemHeight + Mathf.Max(0, items.Count - 1) * itemSpacing + popupPadding * 2f;
            float desiredHeight = Mathf.Min(rawHeight, _maxDropdownHeight);

            Rect canvasRect = canvasRt.rect;
            float spaceBelow = triggerBottomY - canvasRect.yMin - popupGap - screenMargin;
            float spaceAbove = canvasRect.yMax - triggerTopY - popupGap - screenMargin;

            bool openDown = spaceBelow >= desiredHeight || spaceBelow >= spaceAbove;
            float finalHeight = Mathf.Max(
                Mathf.Min(_itemHeight + popupPadding * 2f, desiredHeight),
                Mathf.Min(desiredHeight, openDown ? spaceBelow : spaceAbove));

            float clampedLeftX = Mathf.Clamp(
                triggerLeftX,
                canvasRect.xMin + screenMargin,
                Mathf.Max(canvasRect.xMin + screenMargin, canvasRect.xMax - screenMargin - triggerWidth));

            UiNode[] optionNodes = new UiNode[items.Count];
            for (int i = 0; i < items.Count; i++)
            {
                T item = items[i];
                bool isSelected = _comparer.Equals(currentValue, item);
                string itemLabel = _labelSelector(item) ?? string.Empty;

                optionNodes[i] = BuildOptionRow(item, itemLabel, isSelected, context.Theme, () =>
                {
                    ClosePopup();
                    _onChanged?.Invoke(item);
                });
            }

            UiNode popupTree = UI.Stack(children:
            [
                // 全屏透明遮罩，点外部立即收起下拉框。
                UI.Panel()
                    .Name("DropdownBackdrop")
                    .Bg(Color.clear)
                    .OnClick(ClosePopup)
                    .Fill(),

                UI.Card(
                    padding: Insets.All(popupPadding),
                    child: UI.ScrollView(spacing: itemSpacing, children: optionNodes).Fill())
                    .Name("DropdownMenu")
                    .Bg(t => t.WindowBg)
                    .Radius(10f)
                    .Border(1f)
                    .RaycastTarget(true)
                    .Size(triggerWidth, finalHeight)
                    .OnMounted(menuGo =>
                    {
                        RectTransform menuRt = menuGo.GetComponent<RectTransform>();
                        menuRt.anchorMin = new Vector2(0.5f, 0.5f);
                        menuRt.anchorMax = new Vector2(0.5f, 0.5f);
                        menuRt.pivot = openDown ? new Vector2(0f, 1f) : new Vector2(0f, 0f);
                        menuRt.sizeDelta = new Vector2(triggerWidth, finalHeight);
                        menuRt.anchoredPosition = openDown
                            ? new Vector2(clampedLeftX, triggerBottomY - popupGap)
                            : new Vector2(clampedLeftX, triggerTopY + popupGap);
                    }),
            ]).Name("DropdownPortal").Fill();

            openPopup = popupTree.MountManaged(rootCanvas.transform, context.WithParentAxis(null));
            openPopup.GameObject.transform.SetAsLastSibling();
            UiRoot.RegisterOpenPopup(closeAction);

            if (chevron != null)
                chevron.Flipped = true;
        }

        button.onClick.AddListener(() =>
        {
            if (openPopup != null)
                ClosePopup();
            else
                OpenPopup();
        });

        DropdownLifecycleGuard guard = triggerGo.AddComponent<DropdownLifecycleGuard>();
        guard.OnClosed = ClosePopup;
        context.Scope.OnDispose(ClosePopup);
        BindRefreshTriggers(context.Scope, () =>
        {
            RefreshTriggerText();
            ClosePopup();
        });

        if (!PreferredHeight.HasValue)
            PreferredHeight = context.Theme.Value.ControlHeight;

        return triggerGo;
    }

    private UiNode BuildOptionRow(T item, string label, bool isSelected, ISignal<UiTheme> themeSignal, Action onPick)
    {
        var hovered = Signal.Of(false);

        Computed<Color> rowBg = Signal.Combine(hovered, themeSignal, (isHover, t) =>
        {
            if (isSelected)
                return new Color(t.Primary.r, t.Primary.g, t.Primary.b, t.IsLight ? 0.14f : 0.24f);
            if (isHover)
                return t.IsLight ? new Color(0.08f, 0.12f, 0.20f, 0.07f) : new Color(1f, 1f, 1f, 0.07f);
            return Color.clear;
        });

        Computed<Color> textCol = themeSignal.Select(t => isSelected ? t.Primary : t.TextPrimary);

        UiNode content = UI.Label(label)
            .Color(textCol)
            .Bold(isSelected)
            .Truncate();

        return UI.Button(content, onPick)
            .Name("Option")
            .Bg(rowBg)
            .Radius(7f)
            .Padding(Insets.Symmetric(10f, 4f))
            .NoPressFeedback()
            .Height(_itemHeight)
            .OnMounted(go =>
            {
                OptionHoverTracker tracker = go.AddComponent<OptionHoverTracker>();
                tracker.OnHoverChanged = h => hovered.Value = h;
            });
    }

    private bool TryResolveLabel(T value, out string label)
    {
        foreach (T option in _optionsSource)
        {
            if (_comparer.Equals(option, value))
            {
                label = _labelSelector(option) ?? string.Empty;
                return true;
            }
        }

        label = null;
        return false;
    }

    private List<T> SnapshotOptions()
    {
        var list = new List<T>();
        foreach (T item in _optionsSource)
            list.Add(item);
        return list;
    }

    private static string DefaultLabel(T value) => value == null ? string.Empty : value.ToString();
}

/// <summary>
/// 非泛型宿主组件（Unity 不支持在泛型类内部嵌套 MonoBehaviour），用于随触发器隐藏/销毁自动关闭下拉浮层。
/// </summary>
internal sealed class DropdownLifecycleGuard : MonoBehaviour
{
    public Action OnClosed;

    private void OnDisable()
    {
        OnClosed?.Invoke();
    }

    private void OnDestroy()
    {
        OnClosed?.Invoke();
    }
}

internal sealed class OptionHoverTracker : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    public Action<bool> OnHoverChanged;

    public void OnPointerEnter(PointerEventData eventData) => OnHoverChanged?.Invoke(true);

    public void OnPointerExit(PointerEventData eventData) => OnHoverChanged?.Invoke(false);

    private void OnDisable() => OnHoverChanged?.Invoke(false);
}
