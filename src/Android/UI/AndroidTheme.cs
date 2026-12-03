using MGC.Managers;
using MGC.UI;
using UnityEngine;
using UnityEngine.UI;

namespace GOILauncher.Multiplayer.Android.UI;

/// <summary>
/// 跟随 MGC <see cref="ThemeManager"/> 的实时色板与字体：
/// 默认浅色贴近 MGC 主菜单的半透明磨砂白 + 冰蓝胶囊风格；暗黑深空 / 极客翡翠同步读取 MGC 主题色。
/// </summary>
internal readonly struct MgcPalette
{
    public readonly bool IsLight;
    public readonly Color Backdrop;
    public readonly Color ModalBackdrop;

    public readonly Color WindowBg;
    public readonly Color CardBg;
    public readonly Color InputBg;

    public readonly Color Highlight;
    public readonly Color NavIdleBg;
    public readonly Color ButtonIdleBg;

    public readonly Color TextPrimary;
    public readonly Color TextSecondary;
    public readonly Color TextOnHighlight;
    public readonly Color TextNavIdle;

    public readonly Color ConfirmBg;
    public readonly Color CancelBg;
    public readonly Color TextOnAction;

    public readonly Color StatusSuccess;
    public readonly Color StatusWarning;
    public readonly Color StatusDanger;
    public readonly Color ToastBg;
    public readonly Color ToastText;

    public MgcPalette(
        bool isLight,
        Color backdrop,
        Color modalBackdrop,
        Color windowBg,
        Color cardBg,
        Color inputBg,
        Color highlight,
        Color navIdleBg,
        Color buttonIdleBg,
        Color textPrimary,
        Color textSecondary,
        Color textOnHighlight,
        Color textNavIdle,
        Color confirmBg,
        Color cancelBg,
        Color textOnAction,
        Color statusSuccess,
        Color statusWarning,
        Color statusDanger,
        Color toastBg,
        Color toastText)
    {
        IsLight = isLight;
        Backdrop = backdrop;
        ModalBackdrop = modalBackdrop;
        WindowBg = windowBg;
        CardBg = cardBg;
        InputBg = inputBg;
        Highlight = highlight;
        NavIdleBg = navIdleBg;
        ButtonIdleBg = buttonIdleBg;
        TextPrimary = textPrimary;
        TextSecondary = textSecondary;
        TextOnHighlight = textOnHighlight;
        TextNavIdle = textNavIdle;
        ConfirmBg = confirmBg;
        CancelBg = cancelBg;
        TextOnAction = textOnAction;
        StatusSuccess = statusSuccess;
        StatusWarning = statusWarning;
        StatusDanger = statusDanger;
        ToastBg = toastBg;
        ToastText = toastText;
    }
}

internal static class AndroidTheme
{
    private static Font _cachedFont;

    public static Color TextDanger => Current.StatusDanger;

    public static MgcPalette Current
    {
        get
        {
            ThemeManager.ThemeColors mgc = null;
            bool isThemed = false;
            try
            {
                mgc = ThemeManager.Current;
                isThemed = ThemeManager.IsThemed && mgc != null;
            }
            catch
            {
            }

            if (isThemed)
            {
                return new MgcPalette(
                    isLight: false,
                    backdrop: new Color(0f, 0f, 0f, 0.50f),
                    modalBackdrop: new Color(0f, 0f, 0f, 0.56f),
                    windowBg: WithAlpha(mgc.MainPanelBg, 0.94f),
                    cardBg: WithAlpha(mgc.CardItemBg, 0.90f),
                    inputBg: WithAlpha(mgc.GlobalBg, 0.92f),
                    highlight: mgc.PrimaryHighlight,
                    navIdleBg: WithAlpha(mgc.InactiveBg, 0.90f),
                    buttonIdleBg: WithAlpha(mgc.InactiveBg, 0.94f),
                    textPrimary: mgc.TextPrimary,
                    textSecondary: mgc.TextSecondary,
                    textOnHighlight: mgc.TextActive,
                    textNavIdle: mgc.TextInactive,
                    confirmBg: new Color(0.20f, 0.58f, 0.36f, 0.95f),
                    cancelBg: new Color(0.68f, 0.25f, 0.25f, 0.95f),
                    textOnAction: Color.white,
                    statusSuccess: new Color(0.36f, 0.86f, 0.52f, 1f),
                    statusWarning: new Color(0.96f, 0.78f, 0.36f, 1f),
                    statusDanger: new Color(0.98f, 0.46f, 0.44f, 1f),
                    toastBg: WithAlpha(mgc.GlobalBg, 0.94f),
                    toastText: mgc.TextPrimary);
            }

            // MGC 默认浅色（经典冰蓝）：对齐 MGC 主菜单的磨砂白面板 + 纯白/冰蓝胶囊按钮
            Color iceBlue = new Color(0.808f, 0.898f, 1f, 1f);
            return new MgcPalette(
                isLight: true,
                backdrop: new Color(0f, 0f, 0f, 0.32f),
                modalBackdrop: new Color(0f, 0f, 0f, 0.42f),
                windowBg: new Color(0.945f, 0.962f, 0.985f, 0.92f),
                cardBg: new Color(1f, 1f, 1f, 0.76f),
                inputBg: new Color(0.89f, 0.92f, 0.96f, 0.82f),
                highlight: iceBlue,
                navIdleBg: new Color(1f, 1f, 1f, 0.92f),
                buttonIdleBg: new Color(1f, 1f, 1f, 0.88f),
                textPrimary: new Color(0.11f, 0.14f, 0.19f, 1f),
                textSecondary: new Color(0.42f, 0.48f, 0.56f, 1f),
                textOnHighlight: new Color(0.08f, 0.13f, 0.22f, 1f),
                textNavIdle: new Color(0.18f, 0.22f, 0.29f, 1f),
                confirmBg: new Color(0.24f, 0.66f, 0.42f, 0.94f),
                cancelBg: new Color(0.84f, 0.32f, 0.32f, 0.94f),
                textOnAction: Color.white,
                statusSuccess: new Color(0.14f, 0.56f, 0.30f, 1f),
                statusWarning: new Color(0.78f, 0.52f, 0.08f, 1f),
                statusDanger: new Color(0.82f, 0.22f, 0.22f, 1f),
                toastBg: new Color(0.12f, 0.15f, 0.20f, 0.90f),
                toastText: Color.white);
        }
    }

    public static Font Font
    {
        get
        {
            if (_cachedFont != null)
                return _cachedFont;

            try
            {
                GameObject mainMenu = UIRegistry.MainMenu;
                if (mainMenu != null)
                {
                    Text sample = mainMenu.GetComponentInChildren<Text>(true);
                    if (sample != null && sample.font != null)
                    {
                        _cachedFont = sample.font;
                        return _cachedFont;
                    }
                }
            }
            catch
            {
            }

            _cachedFont = Resources.GetBuiltinResource<Font>("Arial.ttf");
            return _cachedFont;
        }
    }

    private static Color WithAlpha(Color c, float minAlpha)
    {
        if (c.a < minAlpha)
            c.a = minAlpha;
        return c;
    }
}
