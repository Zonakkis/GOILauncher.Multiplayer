using FluentUGUI.Core;
using FluentUGUI.Theme;
using UnityEngine;

namespace FluentUGUI.Widgets;

/// <summary>
/// 叠层容器（类似 Flutter <c>Stack</c> / Compose <c>Box</c>）。
/// 子节点未指定锚点或宽高时默认铺满容器，可用于遮罩 + 居中弹窗、角标与轻提示叠加。
/// </summary>
public sealed class StackNode : UiNode
{
    private readonly UiNode[] _children;
    private Insets _padding;

    public StackNode(UiNode[] children, Insets? padding = null)
    {
        _children = children ?? [];
        _padding = padding ?? Insets.Zero;
    }

    protected override string DefaultName => "Stack";

    public StackNode Padding(Insets padding)
    {
        _padding = padding;
        return this;
    }

    protected override GameObject CreateGameObject(Transform parent, UiContext context)
    {
        GameObject go = RectTransformHelper.CreateNode(ResolveName(), parent);
        UiContext childContext = context.WithParentAxis(null);

        for (int i = 0; i < _children.Length; i++)
        {
            UiNode child = _children[i];
            if (child == null)
                continue;

            bool hasExplicitPlacement =
                child.ExplicitAnchor.HasValue ||
                child.AnchorFillEnabled ||
                child.PreferredWidth.HasValue ||
                child.PreferredHeight.HasValue;

            GameObject childGo = child.Mount(go.transform, childContext);
            if (!hasExplicitPlacement)
                RectTransformHelper.Stretch(childGo.GetComponent<RectTransform>(), _padding);
        }

        return go;
    }
}
