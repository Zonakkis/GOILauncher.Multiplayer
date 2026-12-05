using FluentUGUI.Theme;
using MGC.Managers;
using MGC.UI;
using UnityEngine;
using UnityEngine.UI;

namespace GOILauncher.Multiplayer.Android.UI;

/// <summary>
/// 将 MGC <see cref="ThemeManager"/> 的实时色板与字体桥接为 <see cref="UiTheme"/>：
/// 默认浅色贴近 MGC 主菜单的半透明磨砂白 + 冰蓝胶囊风格；暗黑深空 / 极客翡翠等自定义主题同步读取 MGC 主题色。
/// </summary>
internal static class AndroidTheme
{
    private static Font _cachedFont;

    public static Color TextDanger => ResolveCurrent().StatusDanger;

    public static UiTheme ResolveCurrent()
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
            Color windowBg = WithAlpha(mgc.MainPanelBg, 0.94f);
            Color muted = mgc.TextSecondary;
            muted.a *= 0.78f;

            return new UiTheme(
                isLight: false,
                backdrop: new Color(0f, 0f, 0f, 0.50f),
                modalBackdrop: new Color(0f, 0f, 0f, 0.56f),
                windowBg: windowBg,
                sidebarBg: windowBg,
                cardBg: WithAlpha(mgc.CardItemBg, 0.90f),
                inputBg: WithAlpha(mgc.GlobalBg, 0.92f),
                buttonBg: WithAlpha(mgc.InactiveBg, 0.94f),
                navIdleBg: WithAlpha(mgc.InactiveBg, 0.90f),
                primary: mgc.PrimaryHighlight,
                confirm: new Color(0.20f, 0.58f, 0.36f, 0.95f),
                danger: new Color(0.68f, 0.25f, 0.25f, 0.95f),
                border: new Color(1f, 1f, 1f, 0.08f),
                divider: new Color(1f, 1f, 1f, 0.08f),
                textPrimary: mgc.TextPrimary,
                textSecondary: mgc.TextSecondary,
                textMuted: muted,
                textOnPrimary: mgc.TextActive,
                textOnAction: Color.white,
                statusSuccess: new Color(0.36f, 0.86f, 0.52f, 1f),
                statusWarning: new Color(0.96f, 0.78f, 0.36f, 1f),
                statusDanger: new Color(0.98f, 0.46f, 0.44f, 1f),
                toastBg: WithAlpha(mgc.GlobalBg, 0.94f),
                toastText: mgc.TextPrimary,
                fontTitle: 34,
                fontHeading: 28,
                fontBody: 25,
                fontSmall: 22,
                radiusWindow: 26f,
                radiusCard: 18f,
                radiusControl: 14f,
                radiusPill: 999f,
                controlHeight: 62f,
                spaceXs: 6f,
                spaceSm: 12f,
                spaceMd: 18f,
                spaceLg: 26f);
        }

        // MGC 默认浅色（经典冰蓝）：对齐 MGC 主菜单的磨砂白面板 + 纯白/冰蓝胶囊按钮
        Color iceBlue = new Color(0.808f, 0.898f, 1f, 1f);
        Color lightWindow = new Color(0.945f, 0.962f, 0.985f, 0.92f);

        return new UiTheme(
            isLight: true,
            backdrop: new Color(0f, 0f, 0f, 0.32f),
            modalBackdrop: new Color(0f, 0f, 0f, 0.42f),
            windowBg: lightWindow,
            sidebarBg: lightWindow,
            cardBg: new Color(1f, 1f, 1f, 0.76f),
            inputBg: new Color(0.89f, 0.92f, 0.96f, 0.82f),
            buttonBg: new Color(1f, 1f, 1f, 0.88f),
            navIdleBg: new Color(1f, 1f, 1f, 0.92f),
            primary: iceBlue,
            confirm: new Color(0.24f, 0.66f, 0.42f, 0.94f),
            danger: new Color(0.84f, 0.32f, 0.32f, 0.94f),
            border: new Color(0.10f, 0.14f, 0.22f, 0.08f),
            divider: new Color(0.10f, 0.14f, 0.22f, 0.08f),
            textPrimary: new Color(0.11f, 0.14f, 0.19f, 1f),
            textSecondary: new Color(0.42f, 0.48f, 0.56f, 1f),
            textMuted: new Color(0.54f, 0.60f, 0.68f, 1f),
            textOnPrimary: new Color(0.08f, 0.13f, 0.22f, 1f),
            textOnAction: Color.white,
            statusSuccess: new Color(0.14f, 0.56f, 0.30f, 1f),
            statusWarning: new Color(0.78f, 0.52f, 0.08f, 1f),
            statusDanger: new Color(0.82f, 0.22f, 0.22f, 1f),
            toastBg: new Color(0.12f, 0.15f, 0.20f, 0.90f),
            toastText: Color.white,
            fontTitle: 34,
            fontHeading: 28,
            fontBody: 25,
            fontSmall: 22,
            radiusWindow: 26f,
            radiusCard: 18f,
            radiusControl: 14f,
            radiusPill: 999f,
            controlHeight: 62f,
            spaceXs: 6f,
            spaceSm: 12f,
            spaceMd: 18f,
            spaceLg: 26f);
    }

    public static Color ResolveHudBubbleBackground()
    {
        try
        {
            ThemeManager.ThemeColors current = ThemeManager.Current;
            if (ThemeManager.IsThemed && current != null)
            {
                Color bg = current.CardItemBg;
                bg.a = 0.72f;
                return bg;
            }
        }
        catch
        {
        }

        // 默认浅色主题下采用深色半透明底，在雪山亮背景与夜空暗背景上都能看清。
        return new Color(0.08f, 0.10f, 0.14f, 0.62f);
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

            _cachedFont = UiFontProvider.DefaultFont;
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
