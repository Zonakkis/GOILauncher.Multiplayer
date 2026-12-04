using System;
using FluentUGUI.Core;
using FluentUGUI.Graphics;
using FluentUGUI.Reactive;
using FluentUGUI.Theme;
using UnityEngine;
using UnityEngine.UI;

namespace FluentUGUI.Widgets;

/// <summary>
/// 现代胶囊开关（Switch）控件。支持双向绑定 <see cref="Signal{T}"/>，也支持受控模式（只读信号 + 切换回调）。
/// </summary>
public sealed class ToggleNode : UiNode
{
    private readonly Val<bool> _value;
    private readonly Action<bool> _onChanged;
    private readonly Val<string>? _label;

    private float _trackWidth = 44f;
    private float _trackHeight = 24f;
    private float _thumbInset = 3f;
    private ThemeVal<Color> _onColor = new(t => t.Primary);
    private ThemeVal<Color> _offColor = new(t => t.ButtonBg);
    private ThemeVal<Color> _thumbOnColor = new(Color.white);
    private ThemeVal<Color> _thumbOffColor = new(t => t.IsLight ? Color.white : new Color(0.76f, 0.79f, 0.84f, 1f));
    private ThemeVal<Color> _labelColor = new(t => t.TextPrimary);
    private ThemeVal<int> _fontSize = new(t => t.FontBody);
    private Val<bool>? _enabled;

    public ToggleNode(Signal<bool> value, Val<string>? label = null)
        : this(new Val<bool>(value), next => value.Value = next, label)
    {
        if (value == null)
            throw new ArgumentNullException(nameof(value));
    }

    public ToggleNode(Val<bool> value, Action<bool> onChanged, Val<string>? label = null)
    {
        _value = value;
        _onChanged = onChanged;
        _label = label;
    }

    protected override string DefaultName => "Toggle";

    public ToggleNode TrackSize(float width, float height, float thumbInset = 3f)
    {
        _trackWidth = width;
        _trackHeight = height;
        _thumbInset = thumbInset;
        return this;
    }

    public ToggleNode OnColor(ThemeVal<Color> color)
    {
        _onColor = color;
        return this;
    }

    public ToggleNode OnColor(Func<UiTheme, Color> selector) => OnColor(new ThemeVal<Color>(selector));

    public ToggleNode OffColor(ThemeVal<Color> color)
    {
        _offColor = color;
        return this;
    }

    public ToggleNode OffColor(Func<UiTheme, Color> selector) => OffColor(new ThemeVal<Color>(selector));

    public ToggleNode Enabled(Val<bool> enabled)
    {
        _enabled = enabled;
        return this;
    }

    protected override GameObject CreateGameObject(Transform parent, UiContext context)
    {
        GameObject root = RectTransformHelper.CreateNode(ResolveName(), parent);

        bool hasLabel = _label.HasValue;
        GameObject trackGo;

        if (hasLabel)
        {
            HorizontalLayoutGroup row = root.AddComponent<HorizontalLayoutGroup>();
            row.spacing = 10f;
            row.childControlWidth = true;
            row.childControlHeight = true;
            row.childForceExpandWidth = false;
            row.childForceExpandHeight = false;
            row.childAlignment = TextAnchor.MiddleLeft;

            // 透明命中区，点文字区域也能切换开关。
            Image hitArea = root.AddComponent<Image>();
            hitArea.color = Color.clear;
            hitArea.raycastTarget = true;

            trackGo = RectTransformHelper.CreateNode("Track", root.transform);
            LayoutElement trackLe = trackGo.AddComponent<LayoutElement>();
            trackLe.minWidth = _trackWidth;
            trackLe.preferredWidth = _trackWidth;
            trackLe.minHeight = _trackHeight;
            trackLe.preferredHeight = _trackHeight;
            trackLe.flexibleWidth = 0f;
            trackLe.flexibleHeight = 0f;
        }
        else
        {
            trackGo = root;
            PreferredWidth ??= _trackWidth;
            PreferredHeight ??= _trackHeight;
        }

        RoundedRectGraphic trackGraphic = trackGo.AddComponent<RoundedRectGraphic>();
        trackGraphic.color = Color.white;
        trackGraphic.Radius = CornerRadius.All(_trackHeight * 0.5f);
        trackGraphic.Feather = 1.2f;
        trackGraphic.raycastTarget = !hasLabel;

        float thumbSize = Mathf.Max(4f, _trackHeight - _thumbInset * 2f);
        GameObject thumbGo = RectTransformHelper.CreateNode("Thumb", trackGo.transform);
        RectTransform thumbRt = thumbGo.GetComponent<RectTransform>();
        thumbRt.sizeDelta = new Vector2(thumbSize, thumbSize);

        RoundedRectGraphic thumbGraphic = thumbGo.AddComponent<RoundedRectGraphic>();
        thumbGraphic.color = Color.white;
        thumbGraphic.Radius = CornerRadius.All(thumbSize * 0.5f);
        thumbGraphic.Feather = 1.0f;
        thumbGraphic.raycastTarget = false;

        if (hasLabel)
        {
            GameObject labelGo = RectTransformHelper.CreateNode("Label", root.transform);
            LayoutElement labelLe = labelGo.AddComponent<LayoutElement>();
            labelLe.flexibleWidth = 1f;
            labelLe.minHeight = _trackHeight;

            Text text = labelGo.AddComponent<Text>();
            text.font = context.Font;
            text.alignment = TextAnchor.MiddleLeft;
            text.supportRichText = false;
            text.raycastTarget = false;

            _label.Value.Bind(context.Scope, v =>
            {
                if (text != null) text.text = v ?? string.Empty;
            });
            _labelColor.Bind(context.Theme, context.Scope, c =>
            {
                if (text != null) text.color = c;
            });
            _fontSize.Bind(context.Theme, context.Scope, s =>
            {
                if (text != null) text.fontSize = s;
            });
        }

        Button button = root.AddComponent<Button>();
        button.targetGraphic = trackGraphic;
        ColorBlock colors = button.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(1.06f, 1.06f, 1.06f, 1f);
        colors.pressedColor = new Color(0.90f, 0.90f, 0.90f, 1f);
        colors.disabledColor = new Color(0.65f, 0.65f, 0.65f, 0.50f);
        colors.fadeDuration = 0.08f;
        button.colors = colors;

        bool currentState = _value.Current;
        Color resolvedOn = Color.white;
        Color resolvedOff = Color.gray;
        Color resolvedThumbOn = Color.white;
        Color resolvedThumbOff = Color.white;

        void RefreshVisual()
        {
            if (trackGraphic != null)
                trackGraphic.FillColor = currentState ? resolvedOn : resolvedOff;

            if (thumbGraphic != null)
                thumbGraphic.FillColor = currentState ? resolvedThumbOn : resolvedThumbOff;

            if (thumbRt != null)
            {
                if (currentState)
                {
                    thumbRt.anchorMin = new Vector2(1f, 0.5f);
                    thumbRt.anchorMax = new Vector2(1f, 0.5f);
                    thumbRt.pivot = new Vector2(1f, 0.5f);
                    thumbRt.anchoredPosition = new Vector2(-_thumbInset, 0f);
                }
                else
                {
                    thumbRt.anchorMin = new Vector2(0f, 0.5f);
                    thumbRt.anchorMax = new Vector2(0f, 0.5f);
                    thumbRt.pivot = new Vector2(0f, 0.5f);
                    thumbRt.anchoredPosition = new Vector2(_thumbInset, 0f);
                }
            }
        }

        _onColor.Bind(context.Theme, context.Scope, c =>
        {
            resolvedOn = c;
            RefreshVisual();
        });

        _offColor.Bind(context.Theme, context.Scope, c =>
        {
            resolvedOff = c;
            RefreshVisual();
        });

        _thumbOnColor.Bind(context.Theme, context.Scope, c =>
        {
            resolvedThumbOn = c;
            RefreshVisual();
        });

        _thumbOffColor.Bind(context.Theme, context.Scope, c =>
        {
            resolvedThumbOff = c;
            RefreshVisual();
        });

        _value.Bind(context.Scope, state =>
        {
            currentState = state;
            RefreshVisual();
        });

        if (_enabled.HasValue)
        {
            _enabled.Value.Bind(context.Scope, interactable =>
            {
                if (button != null)
                    button.interactable = interactable;
            });
        }

        Action<bool> onChanged = _onChanged;
        button.onClick.AddListener(() => onChanged?.Invoke(!currentState));

        return root;
    }
}
