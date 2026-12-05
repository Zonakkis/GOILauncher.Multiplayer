using System;
using FluentUGUI.Core;
using FluentUGUI.Graphics;
using FluentUGUI.Reactive;
using FluentUGUI.Theme;
using UnityEngine;
using UnityEngine.UI;

namespace FluentUGUI.Widgets;

/// <summary>
/// 圆角按钮控件，支持文本或自定义子节点、主题联动配色、禁用态与不拦截滑动的按压反馈。
/// </summary>
public sealed class ButtonNode : UiNode
{
    private readonly Val<string> _label;
    private readonly UiNode _customChild;
    private readonly Action _onClick;

    private ThemeVal<Color> _bg = new(t => t.ButtonBg);
    private ThemeVal<Color> _textColor = new(t => t.TextPrimary);
    private ThemeVal<CornerRadius> _radius = new(t => CornerRadius.All(t.RadiusControl));
    private ThemeVal<int> _fontSize = new(t => t.FontBody);
    private FontStyle _fontStyle = FontStyle.Normal;
    private TextAnchor _labelAlignment = TextAnchor.MiddleCenter;
    private float _strokeWidth;
    private ThemeVal<Color> _strokeColor;
    private Insets _padding = Insets.Symmetric(14f, 6f);
    private Val<bool>? _enabled;
    private bool _pressFeedback = true;
    private float _pressScale = 0.97f;

    public ButtonNode(Val<string> label, Action onClick)
    {
        _label = label;
        _onClick = onClick;
    }

    public ButtonNode(UiNode child, Action onClick)
    {
        _customChild = child;
        _onClick = onClick;
    }

    protected override string DefaultName => "Button";

    public ButtonNode Bg(ThemeVal<Color> color)
    {
        _bg = color;
        return this;
    }

    public ButtonNode Bg(Func<UiTheme, Color> selector) => Bg(new ThemeVal<Color>(selector));

    public ButtonNode TextColor(ThemeVal<Color> color)
    {
        _textColor = color;
        return this;
    }

    public ButtonNode TextColor(Func<UiTheme, Color> selector) => TextColor(new ThemeVal<Color>(selector));

    public ButtonNode Primary() => Bg(t => t.Primary).TextColor(t => t.TextOnPrimary);

    public ButtonNode Confirm() => Bg(t => t.Confirm).TextColor(t => t.TextOnAction);

    public ButtonNode Danger() => Bg(t => t.Danger).TextColor(t => t.TextOnAction);

    public ButtonNode Ghost() => Bg(Color.clear).TextColor(t => t.TextSecondary);

    public ButtonNode Radius(ThemeVal<CornerRadius> radius)
    {
        _radius = radius;
        return this;
    }

    public ButtonNode Radius(Func<UiTheme, CornerRadius> selector) => Radius(new ThemeVal<CornerRadius>(selector));

    public ButtonNode Radius(float radius) => Radius(new ThemeVal<CornerRadius>(CornerRadius.All(radius)));

    public ButtonNode Pill() => Radius(t => CornerRadius.All(t.RadiusPill));

    public ButtonNode Stroke(float width, ThemeVal<Color> color)
    {
        _strokeWidth = width;
        _strokeColor = color;
        return this;
    }

    public ButtonNode Stroke(float width, Func<UiTheme, Color> selector) => Stroke(width, new ThemeVal<Color>(selector));

    public ButtonNode FontSize(ThemeVal<int> size)
    {
        _fontSize = size;
        return this;
    }

    public ButtonNode FontSize(Func<UiTheme, int> selector) => FontSize(new ThemeVal<int>(selector));

    public ButtonNode FontSize(int size) => FontSize(new ThemeVal<int>(size));

    public ButtonNode Bold(bool bold = true)
    {
        _fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
        return this;
    }

    public ButtonNode LabelAlign(TextAnchor alignment)
    {
        _labelAlignment = alignment;
        return this;
    }

    public ButtonNode Padding(Insets padding)
    {
        _padding = padding;
        return this;
    }

    public ButtonNode Enabled(Val<bool> enabled)
    {
        _enabled = enabled;
        return this;
    }

    public ButtonNode PressScale(float scale)
    {
        _pressFeedback = scale < 0.999f;
        _pressScale = scale;
        return this;
    }

    public ButtonNode NoPressFeedback()
    {
        _pressFeedback = false;
        return this;
    }

    protected override GameObject CreateGameObject(Transform parent, UiContext context)
    {
        GameObject go = RectTransformHelper.CreateNode(ResolveName(), parent);

        RoundedRectGraphic bg = go.AddComponent<RoundedRectGraphic>();
        bg.color = Color.white;
        bg.Feather = 1.2f;
        bg.raycastTarget = true;

        _bg.Bind(context.Theme, context.Scope, c =>
        {
            if (bg != null)
                bg.FillColor = c;
        });

        _radius.Bind(context.Theme, context.Scope, r =>
        {
            if (bg != null)
                bg.Radius = r;
        });

        if (_strokeWidth > 0f && _strokeColor.HasValue)
        {
            float width = _strokeWidth;
            _strokeColor.Bind(context.Theme, context.Scope, c =>
            {
                if (bg != null)
                    bg.SetStroke(width, c);
            });
        }

        Button button = go.AddComponent<Button>();
        button.targetGraphic = bg;

        ColorBlock colors = button.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(1.07f, 1.07f, 1.07f, 1f);
        colors.pressedColor = new Color(0.88f, 0.88f, 0.88f, 1f);
        colors.disabledColor = new Color(0.65f, 0.65f, 0.65f, 0.55f);
        colors.colorMultiplier = 1f;
        colors.fadeDuration = 0.08f;
        button.colors = colors;

        if (_onClick != null)
        {
            Action handler = _onClick;
            button.onClick.AddListener(() => handler());
        }

        if (_enabled.HasValue)
        {
            _enabled.Value.Bind(context.Scope, interactable =>
            {
                if (button != null)
                    button.interactable = interactable;
            });
        }

        if (_pressFeedback)
        {
            PressFeedback feedback = go.AddComponent<PressFeedback>();
            feedback.Target = go.GetComponent<RectTransform>();
            feedback.GuardSelectable = button;
            feedback.PressedScale = _pressScale;
        }

        if (_customChild != null)
        {
            VerticalLayoutGroup layout = go.AddComponent<VerticalLayoutGroup>();
            layout.padding = _padding.ToRectOffset();
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = true;

            if (context.ParentAxis == LayoutAxis.Vertical && !FlexWeight.HasValue && !ExplicitFlexibleHeight.HasValue)
                ExplicitFlexibleHeight = 0f;
            else if (context.ParentAxis == LayoutAxis.Horizontal && !FlexWeight.HasValue && !ExplicitFlexibleWidth.HasValue)
                ExplicitFlexibleWidth = 0f;

            _customChild.Mount(go.transform, context.WithParentAxis(LayoutAxis.Vertical));
        }
        else
        {
            GameObject labelGo = RectTransformHelper.CreateNode("Label", go.transform);
            RectTransformHelper.Stretch(labelGo.GetComponent<RectTransform>(), _padding);

            Text text = labelGo.AddComponent<Text>();
            text.font = context.Font;
            text.fontStyle = _fontStyle;
            text.alignment = _labelAlignment;
            text.supportRichText = false;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;

            _label.Bind(context.Scope, v =>
            {
                if (text != null)
                    text.text = v ?? string.Empty;
            });

            _textColor.Bind(context.Theme, context.Scope, c =>
            {
                if (text != null)
                    text.color = c;
            });

            _fontSize.Bind(context.Theme, context.Scope, size =>
            {
                if (text != null)
                    text.fontSize = size;
            });
        }

        if (!PreferredHeight.HasValue)
            PreferredHeight = context.Theme.Value.ControlHeight;

        return go;
    }
}
