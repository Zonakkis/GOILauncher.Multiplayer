using System;
using FluentUGUI.Core;
using FluentUGUI.Reactive;
using FluentUGUI.Theme;
using UnityEngine;
using UnityEngine.UI;

namespace FluentUGUI.Widgets;

/// <summary>
/// 细分隔线，不拦截点击事件，默认跟随父布局方向自动取横/竖分割。
/// </summary>
public sealed class DividerNode : UiNode
{
    private readonly float _thickness;
    private readonly LayoutAxis? _explicitAxis;
    private ThemeVal<Color> _color = new(t => t.Divider);

    public DividerNode(float thickness = 1f, LayoutAxis? axis = null)
    {
        _thickness = thickness;
        _explicitAxis = axis;
    }

    protected override string DefaultName => "Divider";

    public DividerNode Color(ThemeVal<Color> color)
    {
        _color = color;
        return this;
    }

    public DividerNode Color(Func<UiTheme, Color> selector) => Color(new ThemeVal<Color>(selector));

    protected override GameObject CreateGameObject(Transform parent, UiContext context)
    {
        GameObject go = RectTransformHelper.CreateNode(ResolveName(), parent);
        Image image = go.AddComponent<Image>();
        image.raycastTarget = false;

        _color.Bind(context.Theme, context.Scope, c =>
        {
            if (image != null)
                image.color = c;
        });

        LayoutAxis axis = _explicitAxis ?? (context.ParentAxis == LayoutAxis.Horizontal
            ? LayoutAxis.Vertical
            : LayoutAxis.Horizontal);

        if (axis == LayoutAxis.Horizontal)
        {
            PreferredHeight ??= _thickness;
            MinHeightValue ??= _thickness;
            ExplicitFlexibleHeight ??= 0f;
            ExplicitFlexibleWidth ??= 1f;
        }
        else
        {
            PreferredWidth ??= _thickness;
            MinWidthValue ??= _thickness;
            ExplicitFlexibleWidth ??= 0f;
            ExplicitFlexibleHeight ??= 1f;
        }

        return go;
    }
}
