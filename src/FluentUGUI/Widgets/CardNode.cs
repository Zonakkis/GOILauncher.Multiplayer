using System;
using FluentUGUI.Core;
using FluentUGUI.Graphics;
using FluentUGUI.Reactive;
using FluentUGUI.Theme;
using UnityEngine;
using UnityEngine.UI;

namespace FluentUGUI.Widgets;

/// <summary>
/// 基于 <see cref="RoundedRectGraphic"/> 的圆角表面容器（卡片 / 面板 / 遮罩）。
/// 内置单子布局组，在 Column / Row 内自动按子内容 + 内边距计算高度，在定高或锚点拉伸时自动铺满子内容。
/// </summary>
public sealed class CardNode : UiNode
{
    private readonly UiNode _child;
    private ThemeVal<Color> _bg = new(t => t.CardBg);
    private ThemeVal<CornerRadius> _radius = new(t => CornerRadius.All(t.RadiusCard));
    private float _strokeWidth;
    private ThemeVal<Color> _strokeColor;
    private float _feather = 1.2f;
    private Insets _padding;
    private bool _raycastTarget;
    private Action _onClick;
    private bool _fitHorizontal;
    private bool _fitVertical;

    public CardNode(UiNode child = null, Insets? padding = null)
    {
        _child = child;
        _padding = padding ?? Insets.Zero;
    }

    protected override string DefaultName => "Card";

    public CardNode Bg(ThemeVal<Color> color)
    {
        _bg = color;
        return this;
    }

    public CardNode Bg(Func<UiTheme, Color> selector) => Bg(new ThemeVal<Color>(selector));

    public CardNode Radius(ThemeVal<CornerRadius> radius)
    {
        _radius = radius;
        return this;
    }

    public CardNode Radius(Func<UiTheme, CornerRadius> selector) => Radius(new ThemeVal<CornerRadius>(selector));

    public CardNode Radius(float radius) => Radius(new ThemeVal<CornerRadius>(CornerRadius.All(radius)));

    public CardNode Stroke(float width, ThemeVal<Color> color)
    {
        _strokeWidth = width;
        _strokeColor = color;
        return this;
    }

    public CardNode Stroke(float width, Func<UiTheme, Color> selector) => Stroke(width, new ThemeVal<Color>(selector));

    public CardNode Border(float width = 1f) => Stroke(width, t => t.Border);

    public CardNode Feather(float feather)
    {
        _feather = feather;
        return this;
    }

    public CardNode Padding(Insets padding)
    {
        _padding = padding;
        return this;
    }

    public CardNode Padding(float all) => Padding(Insets.All(all));

    public CardNode Padding(float horizontal, float vertical) => Padding(Insets.Symmetric(horizontal, vertical));

    public CardNode RaycastTarget(bool enabled)
    {
        _raycastTarget = enabled;
        return this;
    }

    public CardNode OnClick(Action onClick)
    {
        _onClick = onClick;
        _raycastTarget = true;
        return this;
    }

    /// <summary>在 Stack 等自由定位容器中按内容尺寸自动包裹（适合 Toast / 徽章）。</summary>
    public CardNode FitContent(bool horizontal = true, bool vertical = true)
    {
        _fitHorizontal = horizontal;
        _fitVertical = vertical;
        return this;
    }

    protected override GameObject CreateGameObject(Transform parent, UiContext context)
    {
        GameObject go = RectTransformHelper.CreateNode(ResolveName(), parent);

        RoundedRectGraphic graphic = go.AddComponent<RoundedRectGraphic>();
        graphic.color = Color.white;
        graphic.Feather = _feather;
        graphic.raycastTarget = _raycastTarget || _onClick != null;

        _bg.Bind(context.Theme, context.Scope, c =>
        {
            if (graphic != null)
                graphic.FillColor = c;
        });

        _radius.Bind(context.Theme, context.Scope, r =>
        {
            if (graphic != null)
                graphic.Radius = r;
        });

        if (_strokeWidth > 0f && _strokeColor.HasValue)
        {
            float width = _strokeWidth;
            _strokeColor.Bind(context.Theme, context.Scope, c =>
            {
                if (graphic != null)
                    graphic.SetStroke(width, c);
            });
        }

        if (_onClick != null)
        {
            Button btn = go.AddComponent<Button>();
            btn.transition = Selectable.Transition.None;
            btn.targetGraphic = graphic;
            Action clickHandler = _onClick;
            btn.onClick.AddListener(() => clickHandler());
        }

        if (_child != null)
        {
            VerticalLayoutGroup layout = go.AddComponent<VerticalLayoutGroup>();
            layout.padding = _padding.ToRectOffset();
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = true;

            // 防止 Unity VerticalLayoutGroup 在 childForceExpand=true 时向父布局主轴泄漏 flexible=1，
            // 未显式声明 .Flex() 的 Card 应保持自然内容尺寸，不与 Spacer 等弹性节点平分剩余空间。
            if (context.ParentAxis == LayoutAxis.Vertical && !FlexWeight.HasValue && !ExplicitFlexibleHeight.HasValue)
                ExplicitFlexibleHeight = 0f;
            else if (context.ParentAxis == LayoutAxis.Horizontal && !FlexWeight.HasValue && !ExplicitFlexibleWidth.HasValue)
                ExplicitFlexibleWidth = 0f;

            _child.Mount(go.transform, context.WithParentAxis(LayoutAxis.Vertical));
        }

        if (_fitHorizontal || _fitVertical)
        {
            ContentSizeFitter fitter = go.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = _fitHorizontal ? ContentSizeFitter.FitMode.PreferredSize : ContentSizeFitter.FitMode.Unconstrained;
            fitter.verticalFit = _fitVertical ? ContentSizeFitter.FitMode.PreferredSize : ContentSizeFitter.FitMode.Unconstrained;
        }

        return go;
    }
}
