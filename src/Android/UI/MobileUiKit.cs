using MGC.UI.Controls;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace GOILauncher.Multiplayer.Android.UI;

/// <summary>
/// 基于 MGC <see cref="RoundedRect"/> 的圆角 UGUI 构建工具，统一圆角、描边、按压反馈与触控尺寸。
/// </summary>
internal static class MobileUiKit
{
    public static GameObject CreateNode(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return go;
    }

    public static void Stretch(GameObject go, float left = 0f, float bottom = 0f, float right = 0f, float top = 0f)
    {
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.offsetMin = new Vector2(left, bottom);
        rt.offsetMax = new Vector2(-right, -top);
    }

    public static GameObject CreateFlatPanel(string name, Transform parent, Color color, bool raycastTarget = true)
    {
        GameObject go = CreateNode(name, parent);
        Image image = go.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = raycastTarget;
        return go;
    }

    public static RoundedRect CreateRoundedPanel(
        string name,
        Transform parent,
        Color fillColor,
        float radius = 16f,
        float strokeWidth = 0f,
        Color? strokeColor = null,
        bool raycastTarget = true)
    {
        GameObject go = CreateNode(name, parent);
        RoundedRect rect = go.AddComponent<RoundedRect>();
        rect.Radius = radius;
        rect.Feather = 1.2f;
        rect.Segments = 12;
        rect.raycastTarget = raycastTarget;
        rect.SetFill(fillColor);
        if (strokeWidth > 0f && strokeColor.HasValue)
            rect.SetStroke(strokeWidth, strokeColor.Value);
        else
            rect.StrokeWidth = 0f;
        return rect;
    }

    public static VerticalLayoutGroup AddVerticalLayout(
        GameObject go,
        float spacing = 12f,
        int padLeft = 0,
        int padRight = 0,
        int padTop = 0,
        int padBottom = 0,
        bool controlHeight = true,
        bool forceExpandHeight = false,
        TextAnchor childAlignment = TextAnchor.UpperLeft)
    {
        VerticalLayoutGroup layout = go.AddComponent<VerticalLayoutGroup>();
        layout.spacing = spacing;
        layout.padding = new RectOffset(padLeft, padRight, padTop, padBottom);
        layout.childControlWidth = true;
        layout.childControlHeight = controlHeight;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = forceExpandHeight;
        layout.childAlignment = childAlignment;
        return layout;
    }

    public static HorizontalLayoutGroup AddHorizontalLayout(
        GameObject go,
        float spacing = 12f,
        int padLeft = 0,
        int padRight = 0,
        int padTop = 0,
        int padBottom = 0,
        bool controlWidth = true,
        bool controlHeight = true,
        bool forceExpandWidth = false,
        bool forceExpandHeight = false,
        TextAnchor childAlignment = TextAnchor.MiddleLeft)
    {
        HorizontalLayoutGroup layout = go.AddComponent<HorizontalLayoutGroup>();
        layout.spacing = spacing;
        layout.padding = new RectOffset(padLeft, padRight, padTop, padBottom);
        layout.childControlWidth = controlWidth;
        layout.childControlHeight = controlHeight;
        layout.childForceExpandWidth = forceExpandWidth;
        layout.childForceExpandHeight = forceExpandHeight;
        layout.childAlignment = childAlignment;
        return layout;
    }

    public static LayoutElement SetLayout(
        GameObject go,
        float minWidth = -1f,
        float minHeight = -1f,
        float preferredWidth = -1f,
        float preferredHeight = -1f,
        float flexibleWidth = -1f,
        float flexibleHeight = -1f)
    {
        LayoutElement le = go.GetComponent<LayoutElement>() ?? go.AddComponent<LayoutElement>();
        if (minWidth >= 0f) le.minWidth = minWidth;
        if (minHeight >= 0f) le.minHeight = minHeight;
        if (preferredWidth >= 0f) le.preferredWidth = preferredWidth;
        if (preferredHeight >= 0f) le.preferredHeight = preferredHeight;
        if (flexibleWidth >= 0f) le.flexibleWidth = flexibleWidth;
        if (flexibleHeight >= 0f) le.flexibleHeight = flexibleHeight;
        return le;
    }

    public static Text CreateText(
        string name,
        Transform parent,
        string content,
        int fontSize = 26,
        Color? color = null,
        TextAnchor alignment = TextAnchor.MiddleLeft,
        FontStyle fontStyle = FontStyle.Normal,
        bool wrap = false)
    {
        GameObject go = CreateNode(name, parent);
        Text text = go.AddComponent<Text>();
        text.font = AndroidTheme.Font;
        text.text = content ?? string.Empty;
        text.fontSize = fontSize;
        text.color = color ?? AndroidTheme.Current.TextPrimary;
        text.alignment = alignment;
        text.fontStyle = fontStyle;
        text.supportRichText = false;
        text.raycastTarget = false;
        text.horizontalOverflow = wrap ? HorizontalWrapMode.Wrap : HorizontalWrapMode.Overflow;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        return text;
    }

    /// <summary>
    /// 创建 MGC 风格的圆角按钮。<paramref name="pressFeedback"/> 开启时会绑定 <see cref="RoundedRect.BindPress"/>
    /// 按压缩放反馈（ScrollRect 内部行按钮应传 false，以免 EventTrigger 截获列表滑动手势）。
    /// </summary>
    public static Button CreateRoundedButton(
        string name,
        Transform parent,
        string label,
        Color bgColor,
        UnityAction onClick,
        out RoundedRect background,
        out Text labelText,
        int fontSize = 26,
        float width = -1f,
        float height = 64f,
        float radius = 14f,
        Color? textColor = null,
        float strokeWidth = 0f,
        Color? strokeColor = null,
        bool pressFeedback = true)
    {
        background = CreateRoundedPanel(name, parent, bgColor, radius, strokeWidth, strokeColor, raycastTarget: true);
        GameObject go = background.gameObject;

        Button button = go.AddComponent<Button>();
        button.targetGraphic = background;

        ColorBlock colors = button.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(1.04f, 1.04f, 1.04f, 1f);
        colors.pressedColor = new Color(0.88f, 0.88f, 0.88f, 1f);
        colors.disabledColor = new Color(0.65f, 0.65f, 0.65f, 0.55f);
        colors.colorMultiplier = 1f;
        colors.fadeDuration = 0.08f;
        button.colors = colors;

        if (onClick != null)
            button.onClick.AddListener(onClick);

        if (pressFeedback)
            RoundedRect.BindPress(go.GetComponent<RectTransform>(), 0.96f);

        labelText = CreateText(
            "Label",
            go.transform,
            label,
            fontSize,
            textColor ?? AndroidTheme.Current.TextPrimary,
            TextAnchor.MiddleCenter);
        Stretch(labelText.gameObject, 14f, 4f, 14f, 4f);

        SetLayout(
            go,
            minWidth: width > 0f ? width : 0f,
            preferredWidth: width > 0f ? width : -1f,
            flexibleWidth: width > 0f ? 0f : 1f,
            minHeight: height,
            preferredHeight: height,
            flexibleHeight: 0f);

        return button;
    }

    public static InputField CreateRoundedInputField(
        string name,
        Transform parent,
        string placeholderText,
        string initialValue,
        out RoundedRect background,
        int fontSize = 26,
        float height = 62f,
        float radius = 14f,
        InputField.ContentType contentType = InputField.ContentType.Standard,
        int characterLimit = 0)
    {
        MgcPalette theme = AndroidTheme.Current;
        background = CreateRoundedPanel(name, parent, theme.InputBg, radius, strokeWidth: 0f, strokeColor: null, raycastTarget: true);
        GameObject go = background.gameObject;

        Text placeholder = CreateText(
            "Placeholder",
            go.transform,
            placeholderText ?? string.Empty,
            fontSize,
            theme.TextSecondary,
            TextAnchor.MiddleLeft);
        Stretch(placeholder.gameObject, 18f, 6f, 18f, 6f);
        placeholder.horizontalOverflow = HorizontalWrapMode.Overflow;

        Text text = CreateText(
            "Text",
            go.transform,
            string.Empty,
            fontSize,
            theme.TextPrimary,
            TextAnchor.MiddleLeft);
        Stretch(text.gameObject, 18f, 6f, 18f, 6f);
        text.horizontalOverflow = HorizontalWrapMode.Overflow;

        InputField input = go.AddComponent<InputField>();
        input.targetGraphic = background;
        input.textComponent = text;
        input.placeholder = placeholder;
        input.contentType = contentType;
        input.characterLimit = characterLimit;
        input.lineType = InputField.LineType.SingleLine;
        input.caretColor = theme.TextPrimary;
        input.caretWidth = 3;
        input.selectionColor = new Color(0.28f, 0.56f, 0.88f, 0.35f);
        input.text = initialValue ?? string.Empty;

        SetLayout(go, minHeight: height, preferredHeight: height, flexibleHeight: 0f, flexibleWidth: 1f);
        return input;
    }

    public static ScrollRect CreateVerticalScrollView(
        string name,
        Transform parent,
        out Transform contentTransform,
        float spacing = 12f,
        int padding = 4)
    {
        GameObject root = CreateFlatPanel(name, parent, new Color(0f, 0f, 0f, 0f), raycastTarget: true);
        SetLayout(root, minHeight: 160f, flexibleHeight: 1f, flexibleWidth: 1f);

        GameObject viewport = CreateFlatPanel("Viewport", root.transform, new Color(0f, 0f, 0f, 0f), raycastTarget: true);
        Stretch(viewport);
        viewport.AddComponent<RectMask2D>();

        GameObject content = CreateNode("Content", viewport.transform);
        RectTransform contentRt = content.GetComponent<RectTransform>();
        contentRt.anchorMin = new Vector2(0f, 1f);
        contentRt.anchorMax = new Vector2(1f, 1f);
        contentRt.pivot = new Vector2(0.5f, 1f);
        contentRt.anchoredPosition = Vector2.zero;
        contentRt.sizeDelta = Vector2.zero;

        AddVerticalLayout(content, spacing, padding, padding, padding, padding);
        ContentSizeFitter fitter = content.AddComponent<ContentSizeFitter>();
        fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        ScrollRect scroll = root.AddComponent<ScrollRect>();
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.viewport = viewport.GetComponent<RectTransform>();
        scroll.content = contentRt;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.inertia = true;
        scroll.decelerationRate = 0.135f;
        scroll.scrollSensitivity = 35f;

        contentTransform = content.transform;
        return scroll;
    }

    public static void ClearChildren(Transform parent)
    {
        if (parent == null)
            return;

        for (int i = parent.childCount - 1; i >= 0; i--)
        {
            Transform child = parent.GetChild(i);
            if (child == null)
                continue;

            child.gameObject.SetActive(false);
            child.SetParent(null, false);
            UnityEngine.Object.Destroy(child.gameObject);
        }
    }
}
