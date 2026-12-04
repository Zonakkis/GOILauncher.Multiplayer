using FluentUGUI.Core;
using FluentUGUI.Theme;
using UnityEngine;
using UnityEngine.UI;

namespace FluentUGUI.Widgets;

/// <summary>
/// 预配置 <see cref="ScrollRect"/> + <see cref="RectMask2D"/> 滚动容器，默认使用鼠标滚轮/触控滑动，不占额外滑条宽。
/// </summary>
public sealed class ScrollViewNode : UiNode
{
    private readonly UiNode[] _children;
    private LayoutAxis _axis = LayoutAxis.Vertical;
    private float _spacing;
    private Insets _padding;
    private float _scrollSensitivity = 36f;

    public ScrollViewNode(UiNode[] children, float spacing = 0f, Insets? padding = null, LayoutAxis axis = LayoutAxis.Vertical)
    {
        _children = children ?? [];
        _spacing = spacing;
        _padding = padding ?? Insets.Zero;
        _axis = axis;
    }

    protected override string DefaultName => "ScrollView";

    public ScrollViewNode Axis(LayoutAxis axis)
    {
        _axis = axis;
        return this;
    }

    public ScrollViewNode Spacing(float spacing)
    {
        _spacing = spacing;
        return this;
    }

    public ScrollViewNode Padding(Insets padding)
    {
        _padding = padding;
        return this;
    }

    public ScrollViewNode Sensitivity(float sensitivity)
    {
        _scrollSensitivity = sensitivity;
        return this;
    }

    protected override GameObject CreateGameObject(Transform parent, UiContext context)
    {
        GameObject root = RectTransformHelper.CreateNode(ResolveName(), parent);

        // 透明射线承接层，确保鼠标停在卡片缝隙上也能正常响应滚轮与拖拽。
        Image hitImage = root.AddComponent<Image>();
        hitImage.color = Color.clear;
        hitImage.raycastTarget = true;

        ScrollRect scroll = root.AddComponent<ScrollRect>();
        scroll.vertical = _axis == LayoutAxis.Vertical;
        scroll.horizontal = _axis == LayoutAxis.Horizontal;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.inertia = true;
        scroll.decelerationRate = 0.135f;
        scroll.scrollSensitivity = _scrollSensitivity;

        GameObject viewport = RectTransformHelper.CreateNode("Viewport", root.transform);
        RectTransform viewportRt = viewport.GetComponent<RectTransform>();
        RectTransformHelper.Stretch(viewportRt, Insets.Zero);
        viewport.AddComponent<RectMask2D>();
        scroll.viewport = viewportRt;

        GameObject content = RectTransformHelper.CreateNode("Content", viewport.transform);
        RectTransform contentRt = content.GetComponent<RectTransform>();

        if (_axis == LayoutAxis.Vertical)
        {
            contentRt.anchorMin = new Vector2(0f, 1f);
            contentRt.anchorMax = new Vector2(1f, 1f);
            contentRt.pivot = new Vector2(0.5f, 1f);
            contentRt.offsetMin = Vector2.zero;
            contentRt.offsetMax = Vector2.zero;

            VerticalLayoutGroup layout = content.AddComponent<VerticalLayoutGroup>();
            layout.spacing = _spacing;
            layout.padding = _padding.ToRectOffset();
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            layout.childAlignment = TextAnchor.UpperLeft;

            ContentSizeFitter fitter = content.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        }
        else
        {
            contentRt.anchorMin = new Vector2(0f, 0f);
            contentRt.anchorMax = new Vector2(0f, 1f);
            contentRt.pivot = new Vector2(0f, 0.5f);
            contentRt.offsetMin = Vector2.zero;
            contentRt.offsetMax = Vector2.zero;

            HorizontalLayoutGroup layout = content.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = _spacing;
            layout.padding = _padding.ToRectOffset();
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = true;
            layout.childAlignment = TextAnchor.MiddleLeft;

            ContentSizeFitter fitter = content.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            fitter.verticalFit = ContentSizeFitter.FitMode.Unconstrained;
        }

        scroll.content = contentRt;

        UiContext childContext = context.WithParentAxis(_axis);
        for (int i = 0; i < _children.Length; i++)
        {
            UiNode child = _children[i];
            if (child != null)
                child.Mount(content.transform, childContext);
        }

        return root;
    }
}
