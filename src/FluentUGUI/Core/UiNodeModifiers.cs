using System;
using System.Collections.Generic;
using FluentUGUI.Reactive;
using FluentUGUI.Theme;
using UnityEngine;

namespace FluentUGUI.Core;

/// <summary>
/// 通用流式修饰器。使用泛型扩展方法确保链式调用后保留具体控件类型，修饰器可按任意顺序组合。
/// </summary>
public static class UiNodeModifiers
{
    public static T Name<T>(this T node, string name) where T : UiNode
    {
        node.NodeName = name;
        return node;
    }

    public static T Width<T>(this T node, float width) where T : UiNode
    {
        node.PreferredWidth = width;
        return node;
    }

    public static T Height<T>(this T node, float height) where T : UiNode
    {
        node.PreferredHeight = height;
        return node;
    }

    public static T Size<T>(this T node, float width, float height) where T : UiNode
    {
        node.PreferredWidth = width;
        node.PreferredHeight = height;
        return node;
    }

    public static T MinWidth<T>(this T node, float minWidth) where T : UiNode
    {
        node.MinWidthValue = minWidth;
        return node;
    }

    public static T MinHeight<T>(this T node, float minHeight) where T : UiNode
    {
        node.MinHeightValue = minHeight;
        return node;
    }

    public static T MinSize<T>(this T node, float minWidth, float minHeight) where T : UiNode
    {
        node.MinWidthValue = minWidth;
        node.MinHeightValue = minHeight;
        return node;
    }

    /// <summary>
    /// 沿父布局主轴按权重占用剩余空间（类似 Flutter <c>Expanded(flex)</c>）。
    /// </summary>
    public static T Flex<T>(this T node, float weight = 1f) where T : UiNode
    {
        node.FlexWeight = weight;
        return node;
    }

    public static T FlexWidth<T>(this T node, float weight = 1f) where T : UiNode
    {
        node.ExplicitFlexibleWidth = weight;
        return node;
    }

    public static T FlexHeight<T>(this T node, float weight = 1f) where T : UiNode
    {
        node.ExplicitFlexibleHeight = weight;
        return node;
    }

    public static T IgnoreLayout<T>(this T node, bool ignore = true) where T : UiNode
    {
        node.IgnoreLayoutValue = ignore;
        return node;
    }

    /// <summary>铺满父节点区域，可选内缩边距。</summary>
    public static T Fill<T>(this T node, Insets? margin = null) where T : UiNode
    {
        node.AnchorFillEnabled = true;
        node.AnchorFillInsets = margin ?? Insets.Zero;
        return node;
    }

    /// <summary>按比例锚点定位（适合居中浮窗、悬浮遮罩等）。</summary>
    public static T Anchor<T>(
        this T node,
        Vector2 min,
        Vector2 max,
        Vector2? pivot = null,
        Vector2? offsetMin = null,
        Vector2? offsetMax = null) where T : UiNode
    {
        node.ExplicitAnchor = new UiNode.AnchorSpec(
            min,
            max,
            pivot ?? new Vector2(0.5f, 0.5f),
            offsetMin ?? Vector2.zero,
            offsetMax ?? Vector2.zero);
        return node;
    }

    /// <summary>在 Stack 等自由定位容器中按九宫格锚点定位。</summary>
    public static T AnchorAlign<T>(this T node, TextAnchor alignment, Vector2? offset = null, Vector2? size = null)
        where T : UiNode
    {
        Vector2 anchor = RectTransformHelper.AnchorToNormalized(alignment);
        node.ExplicitAnchor = new UiNode.AnchorSpec(anchor, anchor, offset ?? Vector2.zero, size);
        return node;
    }

    public static T Visible<T>(this T node, Val<bool> visible) where T : UiNode
    {
        node.VisibleBinding = visible;
        return node;
    }

    /// <summary>挂载完成后的原生 UGUI 逃生舱回调。</summary>
    public static T OnMounted<T>(this T node, Action<GameObject> callback) where T : UiNode
    {
        if (callback == null)
            return node;

        node.MountedCallbacks ??= new List<Action<GameObject>>();
        node.MountedCallbacks.Add(callback);
        return node;
    }
}
