using FluentUGUI.Core;
using UnityEngine;

namespace FluentUGUI.Widgets;

/// <summary>
/// 弹性占位节点，用于将同级元素推向两端或按权重留白。
/// </summary>
public sealed class SpacerNode : UiNode
{
    public SpacerNode(float flex = 1f)
    {
        FlexWeight = flex;
    }

    protected override string DefaultName => "Spacer";

    protected override GameObject CreateGameObject(Transform parent, UiContext context)
    {
        return RectTransformHelper.CreateNode(ResolveName(), parent);
    }
}

/// <summary>
/// 固定像素间距节点，沿父布局主轴占位。
/// </summary>
public sealed class GapNode : UiNode
{
    private readonly float _size;

    public GapNode(float size)
    {
        _size = size;
    }

    protected override string DefaultName => "Gap";

    protected override GameObject CreateGameObject(Transform parent, UiContext context)
    {
        if (context.ParentAxis == LayoutAxis.Horizontal)
            PreferredWidth = _size;
        else if (context.ParentAxis == LayoutAxis.Vertical)
            PreferredHeight = _size;
        else
        {
            PreferredWidth = _size;
            PreferredHeight = _size;
        }

        return RectTransformHelper.CreateNode(ResolveName(), parent);
    }
}
