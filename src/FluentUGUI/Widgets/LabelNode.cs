using System;
using FluentUGUI.Core;
using FluentUGUI.Reactive;
using FluentUGUI.Theme;
using UnityEngine;
using UnityEngine.UI;

namespace FluentUGUI.Widgets;

/// <summary>
/// 响应式文本控件，同时支持静态字符串与 <see cref="ISignal{T}"/> 文本绑定。
/// </summary>
public sealed class LabelNode : UiNode
{
    private readonly Val<string> _text;
    private ThemeVal<Color> _color = new(t => t.TextPrimary);
    private ThemeVal<int> _fontSize = new(t => t.FontBody);
    private FontStyle _fontStyle = FontStyle.Normal;
    private TextAnchor _alignment = TextAnchor.MiddleLeft;
    private bool _wrap;
    private bool _truncate;
    private bool _richText;
    private float _lineSpacing = 1.05f;
    private bool _raycastTarget;

    public LabelNode(Val<string> text)
    {
        _text = text;
    }

    protected override string DefaultName => "Label";

    public LabelNode Color(ThemeVal<Color> color)
    {
        _color = color;
        return this;
    }

    public LabelNode Color(Func<UiTheme, Color> selector) => Color(new ThemeVal<Color>(selector));

    public LabelNode Secondary() => Color(t => t.TextSecondary);

    public LabelNode Muted() => Color(t => t.TextMuted);

    public LabelNode Size(ThemeVal<int> fontSize)
    {
        _fontSize = fontSize;
        return this;
    }

    public LabelNode Size(Func<UiTheme, int> selector) => Size(new ThemeVal<int>(selector));

    public LabelNode Size(int fontSize) => Size(new ThemeVal<int>(fontSize));

    public LabelNode Title() => Size(t => t.FontTitle).Bold();

    public LabelNode Heading() => Size(t => t.FontHeading).Bold();

    public LabelNode Small() => Size(t => t.FontSmall);

    public LabelNode Bold(bool bold = true)
    {
        _fontStyle = bold
            ? (_fontStyle == FontStyle.Italic || _fontStyle == FontStyle.BoldAndItalic ? FontStyle.BoldAndItalic : FontStyle.Bold)
            : (_fontStyle == FontStyle.BoldAndItalic ? FontStyle.Italic : FontStyle.Normal);
        return this;
    }

    public LabelNode Italic(bool italic = true)
    {
        _fontStyle = italic
            ? (_fontStyle == FontStyle.Bold || _fontStyle == FontStyle.BoldAndItalic ? FontStyle.BoldAndItalic : FontStyle.Italic)
            : (_fontStyle == FontStyle.BoldAndItalic ? FontStyle.Bold : FontStyle.Normal);
        return this;
    }

    public LabelNode Align(TextAnchor alignment)
    {
        _alignment = alignment;
        return this;
    }

    public LabelNode Wrap(bool wrap = true)
    {
        _wrap = wrap;
        return this;
    }

    public LabelNode Truncate(bool truncate = true)
    {
        _truncate = truncate;
        return this;
    }

    public LabelNode RichText(bool enabled = true)
    {
        _richText = enabled;
        return this;
    }

    public LabelNode LineSpacing(float lineSpacing)
    {
        _lineSpacing = lineSpacing;
        return this;
    }

    public LabelNode RaycastTarget(bool enabled)
    {
        _raycastTarget = enabled;
        return this;
    }

    protected override GameObject CreateGameObject(Transform parent, UiContext context)
    {
        GameObject go = RectTransformHelper.CreateNode(ResolveName(), parent);
        Text text = go.AddComponent<Text>();
        text.font = context.Font;
        text.fontStyle = _fontStyle;
        text.alignment = _alignment;
        text.supportRichText = _richText;
        text.lineSpacing = _lineSpacing;
        text.raycastTarget = _raycastTarget;
        text.horizontalOverflow = _wrap ? HorizontalWrapMode.Wrap : HorizontalWrapMode.Overflow;
        text.verticalOverflow = _truncate ? VerticalWrapMode.Truncate : VerticalWrapMode.Overflow;

        _text.Bind(context.Scope, value =>
        {
            if (text != null)
                text.text = value ?? string.Empty;
        });

        _color.Bind(context.Theme, context.Scope, c =>
        {
            if (text != null)
                text.color = c;
        });

        _fontSize.Bind(context.Theme, context.Scope, size =>
        {
            if (text != null)
                text.fontSize = size;
        });

        return go;
    }
}
