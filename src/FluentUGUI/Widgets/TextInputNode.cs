using System;
using System.Reflection;
using FluentUGUI.Core;
using FluentUGUI.Graphics;
using FluentUGUI.Reactive;
using FluentUGUI.Theme;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace FluentUGUI.Widgets;

/// <summary>
/// 双向绑定 <see cref="Signal{T}"/> 的圆角文本输入框，内置防递归同步保护。
/// </summary>
public sealed class TextInputNode : UiNode
{
    // InputField.onEndEdit 的返回类型在 Unity 2019 (1.7) 为 SubmitEvent，在 Unity 6 (1.86) 改为 EndEditEvent，
    // 直接调用 getter 会在高版本触发 MissingMethodException；二者共同基类为 UnityEvent<string>，通过属性反射兼容全版本。
    private static readonly PropertyInfo InputFieldOnEndEditProperty =
        typeof(InputField).GetProperty("onEndEdit", BindingFlags.Instance | BindingFlags.Public);

    private readonly Signal<string> _value;
    private readonly Val<string> _placeholder;

    private ThemeVal<Color> _bg = new(t => t.InputBg);
    private ThemeVal<Color> _strokeColor = new(t => t.Border);
    private ThemeVal<Color> _textColor = new(t => t.TextPrimary);
    private ThemeVal<Color> _placeholderColor = new(t => t.TextMuted);
    private ThemeVal<CornerRadius> _radius = new(t => CornerRadius.All(t.RadiusControl));
    private ThemeVal<int> _fontSize = new(t => t.FontBody);
    private float _strokeWidth = 1f;
    private Insets _padding = Insets.Symmetric(12f, 6f);
    private InputField.ContentType _contentType = InputField.ContentType.Standard;
    private int _characterLimit;
    private bool _multiline;
    private Val<bool>? _readOnly;
    private Val<bool>? _enabled;
    private Action<string> _onEndEdit;
    private Action<string> _onSubmit;

    public TextInputNode(Signal<string> value, Val<string> placeholder = default)
    {
        _value = value ?? throw new ArgumentNullException(nameof(value));
        _placeholder = placeholder;
    }

    protected override string DefaultName => "TextInput";

    public TextInputNode Bg(ThemeVal<Color> color)
    {
        _bg = color;
        return this;
    }

    public TextInputNode Bg(Func<UiTheme, Color> selector) => Bg(new ThemeVal<Color>(selector));

    public TextInputNode Radius(ThemeVal<CornerRadius> radius)
    {
        _radius = radius;
        return this;
    }

    public TextInputNode Radius(Func<UiTheme, CornerRadius> selector) => Radius(new ThemeVal<CornerRadius>(selector));

    public TextInputNode Radius(float radius) => Radius(new ThemeVal<CornerRadius>(CornerRadius.All(radius)));

    public TextInputNode Stroke(float width, ThemeVal<Color> color)
    {
        _strokeWidth = width;
        _strokeColor = color;
        return this;
    }

    public TextInputNode Stroke(float width, Func<UiTheme, Color> selector) => Stroke(width, new ThemeVal<Color>(selector));

    public TextInputNode NoBorder()
    {
        _strokeWidth = 0f;
        return this;
    }

    public TextInputNode FontSize(ThemeVal<int> size)
    {
        _fontSize = size;
        return this;
    }

    public TextInputNode FontSize(Func<UiTheme, int> selector) => FontSize(new ThemeVal<int>(selector));

    public TextInputNode FontSize(int size) => FontSize(new ThemeVal<int>(size));

    public TextInputNode ContentType(InputField.ContentType contentType)
    {
        _contentType = contentType;
        return this;
    }

    public TextInputNode IntegerOnly() => ContentType(InputField.ContentType.IntegerNumber);

    public TextInputNode Password() => ContentType(InputField.ContentType.Password);

    public TextInputNode MaxLength(int limit)
    {
        _characterLimit = limit < 0 ? 0 : limit;
        return this;
    }

    public TextInputNode Multiline(bool multiline = true)
    {
        _multiline = multiline;
        return this;
    }

    public TextInputNode ReadOnly(Val<bool> readOnly)
    {
        _readOnly = readOnly;
        return this;
    }

    public TextInputNode ReadOnly() => ReadOnly(true);

    public TextInputNode Enabled(Val<bool> enabled)
    {
        _enabled = enabled;
        return this;
    }

    public TextInputNode Padding(Insets padding)
    {
        _padding = padding;
        return this;
    }

    public TextInputNode OnEndEdit(Action<string> callback)
    {
        _onEndEdit = callback;
        return this;
    }

    public TextInputNode OnSubmit(Action<string> callback)
    {
        _onSubmit = callback;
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

        TextAnchor textAlign = _multiline ? TextAnchor.UpperLeft : TextAnchor.MiddleLeft;

        // Placeholder 与 Text 直接作为 InputField 根节点子对象并应用 _padding，
        // 确保 Unity 自动生成的 Input Caret 复制相同的 RectTransform 偏移，光标与文字像素级对齐。
        GameObject placeholderGo = RectTransformHelper.CreateNode("Placeholder", go.transform);
        RectTransformHelper.Stretch(placeholderGo.GetComponent<RectTransform>(), _padding);
        Text placeholderText = placeholderGo.AddComponent<Text>();
        placeholderText.font = context.Font;
        placeholderText.alignment = textAlign;
        placeholderText.supportRichText = false;
        placeholderText.raycastTarget = false;
        placeholderText.horizontalOverflow = _multiline ? HorizontalWrapMode.Wrap : HorizontalWrapMode.Overflow;
        placeholderText.verticalOverflow = VerticalWrapMode.Overflow;

        GameObject textGo = RectTransformHelper.CreateNode("Text", go.transform);
        RectTransformHelper.Stretch(textGo.GetComponent<RectTransform>(), _padding);
        Text valueText = textGo.AddComponent<Text>();
        valueText.font = context.Font;
        valueText.alignment = textAlign;
        valueText.supportRichText = false;
        valueText.raycastTarget = false;
        valueText.horizontalOverflow = _multiline ? HorizontalWrapMode.Wrap : HorizontalWrapMode.Overflow;
        valueText.verticalOverflow = VerticalWrapMode.Overflow;

        InputField input = go.AddComponent<InputField>();
        input.targetGraphic = bg;
        input.textComponent = valueText;
        input.placeholder = placeholderText;
        input.lineType = _multiline ? InputField.LineType.MultiLineNewline : InputField.LineType.SingleLine;
        input.contentType = _contentType;
        input.characterLimit = _characterLimit;
        input.customCaretColor = true;
        input.caretWidth = 2;

        if (_readOnly.HasValue)
        {
            _readOnly.Value.Bind(context.Scope, ro =>
            {
                if (input != null)
                {
                    input.readOnly = ro;
                    if (ro && input.isFocused)
                        input.DeactivateInputField();
                }
            });
        }

        _placeholder.Bind(context.Scope, text =>
        {
            if (placeholderText != null)
                placeholderText.text = text ?? string.Empty;
        });

        _textColor.Bind(context.Theme, context.Scope, c =>
        {
            if (valueText != null) valueText.color = c;
            if (input != null) input.caretColor = c;
        });

        _placeholderColor.Bind(context.Theme, context.Scope, c =>
        {
            if (placeholderText != null) placeholderText.color = c;
        });

        context.Theme.Bind(context.Scope, theme =>
        {
            if (input != null)
                input.selectionColor = new Color(theme.Primary.r, theme.Primary.g, theme.Primary.b, 0.35f);
        });

        _fontSize.Bind(context.Theme, context.Scope, size =>
        {
            if (valueText != null) valueText.fontSize = size;
            if (placeholderText != null) placeholderText.fontSize = size;
        });

        if (_enabled.HasValue)
        {
            _enabled.Value.Bind(context.Scope, interactable =>
            {
                if (input != null)
                    input.interactable = interactable;
            });
        }

        // 双向绑定 + 防重入保护（兼容 Unity 2017/2018 没有 SetTextWithoutNotify 的环境）。
        bool syncing = false;
        _value.Bind(context.Scope, next =>
        {
            if (syncing || input == null)
                return;

            string normalized = next ?? string.Empty;
            if (input.text == normalized)
                return;

            syncing = true;
            try
            {
                input.text = normalized;
            }
            finally
            {
                syncing = false;
            }
        });

        input.onValueChanged.AddListener(text =>
        {
            if (syncing)
                return;

            syncing = true;
            try
            {
                _value.Value = text ?? string.Empty;
            }
            finally
            {
                syncing = false;
            }
        });

        if (_onEndEdit != null || _onSubmit != null)
        {
            Action<string> endEdit = _onEndEdit;
            Action<string> submit = _onSubmit;
            UnityEvent<string> onEndEditEvent = InputFieldOnEndEditProperty?.GetValue(input, null) as UnityEvent<string>;
            onEndEditEvent?.AddListener(text =>
            {
                endEdit?.Invoke(text);
                if (submit != null && (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)))
                    submit(text);
            });
        }

        if (!PreferredHeight.HasValue && !_multiline)
            PreferredHeight = context.Theme.Value.ControlHeight;

        return go;
    }
}
