using FluentUGUI.Core;
using FluentUGUI.Theme;
using UnityEngine;
using UnityEngine.UI;

namespace FluentUGUI.Widgets;

/// <summary>
/// 线性布局容器（纵向 <c>Column</c> / 横向 <c>Row</c>），封装 UGUI <see cref="HorizontalOrVerticalLayoutGroup"/>。
/// </summary>
public sealed class FlexNode : UiNode
{
    private readonly LayoutAxis _axis;
    private readonly UiNode[] _children;
    private float _spacing;
    private Insets _padding;
    private MainAxisAlign _mainAlign = MainAxisAlign.Start;
    private CrossAxisAlign _crossAlign = CrossAxisAlign.Stretch;
    private bool _fitMainAxis;
    private bool _fitCrossAxis;

    public FlexNode(
        LayoutAxis axis,
        UiNode[] children,
        float spacing = 0f,
        Insets? padding = null,
        MainAxisAlign mainAlign = MainAxisAlign.Start,
        CrossAxisAlign crossAlign = CrossAxisAlign.Stretch)
    {
        _axis = axis;
        _children = children ?? [];
        _spacing = spacing;
        _padding = padding ?? Insets.Zero;
        _mainAlign = mainAlign;
        _crossAlign = crossAlign;
    }

    protected override string DefaultName => _axis == LayoutAxis.Vertical ? "Column" : "Row";

    public FlexNode Spacing(float spacing)
    {
        _spacing = spacing;
        return this;
    }

    public FlexNode Padding(Insets padding)
    {
        _padding = padding;
        return this;
    }

    public FlexNode Padding(float all) => Padding(Insets.All(all));

    public FlexNode Padding(float horizontal, float vertical) => Padding(Insets.Symmetric(horizontal, vertical));

    public FlexNode Align(MainAxisAlign main, CrossAxisAlign cross = CrossAxisAlign.Stretch)
    {
        _mainAlign = main;
        _crossAlign = cross;
        return this;
    }

    /// <summary>在自由定位容器（如 Stack）中按内容尺寸自动包裹。</summary>
    public FlexNode FitContent(bool mainAxis = true, bool crossAxis = false)
    {
        _fitMainAxis = mainAxis;
        _fitCrossAxis = crossAxis;
        return this;
    }

    protected override GameObject CreateGameObject(Transform parent, UiContext context)
    {
        GameObject go = RectTransformHelper.CreateNode(ResolveName(), parent);

        HorizontalOrVerticalLayoutGroup layout = _axis == LayoutAxis.Vertical
            ? go.AddComponent<VerticalLayoutGroup>()
            : go.AddComponent<HorizontalLayoutGroup>();

        layout.spacing = _spacing;
        layout.padding = _padding.ToRectOffset();
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childAlignment = RectTransformHelper.ResolveChildAlignment(_axis, _mainAlign, _crossAlign);

        if (_axis == LayoutAxis.Vertical)
        {
            layout.childForceExpandWidth = _crossAlign == CrossAxisAlign.Stretch;
            layout.childForceExpandHeight = false;

            // 防止 Unity VerticalLayoutGroup 在 childForceExpandWidth=true 时向父 Row 泄漏 flexibleWidth=1，
            // 未显式声明 .Flex() 的 Column 应保持自然宽度。
            if (context.ParentAxis == LayoutAxis.Horizontal && !FlexWeight.HasValue && !ExplicitFlexibleWidth.HasValue)
                ExplicitFlexibleWidth = 0f;
        }
        else
        {
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = _crossAlign == CrossAxisAlign.Stretch;

            // 防止 Unity HorizontalLayoutGroup 在 childForceExpandHeight=true 时向父 Column 泄漏 flexibleHeight=1，
            // 否则按钮行等未声明 .Flex() 的 Row 会和弹性列表平分纵向高度。
            if (context.ParentAxis == LayoutAxis.Vertical && !FlexWeight.HasValue && !ExplicitFlexibleHeight.HasValue)
                ExplicitFlexibleHeight = 0f;
        }

        if (_fitMainAxis || _fitCrossAxis)
        {
            ContentSizeFitter fitter = go.AddComponent<ContentSizeFitter>();
            if (_axis == LayoutAxis.Vertical)
            {
                fitter.verticalFit = _fitMainAxis ? ContentSizeFitter.FitMode.PreferredSize : ContentSizeFitter.FitMode.Unconstrained;
                fitter.horizontalFit = _fitCrossAxis ? ContentSizeFitter.FitMode.PreferredSize : ContentSizeFitter.FitMode.Unconstrained;
            }
            else
            {
                fitter.horizontalFit = _fitMainAxis ? ContentSizeFitter.FitMode.PreferredSize : ContentSizeFitter.FitMode.Unconstrained;
                fitter.verticalFit = _fitCrossAxis ? ContentSizeFitter.FitMode.PreferredSize : ContentSizeFitter.FitMode.Unconstrained;
            }
        }

        UiContext childContext = context.WithParentAxis(_axis);
        for (int i = 0; i < _children.Length; i++)
        {
            UiNode child = _children[i];
            if (child != null)
                child.Mount(go.transform, childContext);
        }

        return go;
    }
}
