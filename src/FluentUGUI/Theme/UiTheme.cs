using UnityEngine;

namespace FluentUGUI.Theme;

/// <summary>
/// 不可变 UI 主题令牌：统一色彩、字号阶梯、圆角与控件默认尺寸。
/// 宿主可将自定义色板（如安卓 MGC ThemeManager）映射为 <see cref="UiTheme"/> 推入主题信号实现全局热切换。
/// </summary>
public sealed class UiTheme
{
    public bool IsLight { get; }

    // 遮罩与背景层级
    public Color Backdrop { get; }
    public Color ModalBackdrop { get; }
    public Color WindowBg { get; }
    public Color SidebarBg { get; }
    public Color CardBg { get; }
    public Color InputBg { get; }
    public Color ButtonBg { get; }
    public Color NavIdleBg { get; }

    // 强调色与语义色
    public Color Primary { get; }
    public Color Confirm { get; }
    public Color Danger { get; }
    public Color Border { get; }
    public Color Divider { get; }

    // 文字色
    public Color TextPrimary { get; }
    public Color TextSecondary { get; }
    public Color TextMuted { get; }
    public Color TextOnPrimary { get; }
    public Color TextOnAction { get; }

    // 状态与轻提示
    public Color StatusSuccess { get; }
    public Color StatusWarning { get; }
    public Color StatusDanger { get; }
    public Color ToastBg { get; }
    public Color ToastText { get; }

    // 排版与几何默认尺寸
    public int FontTitle { get; }
    public int FontHeading { get; }
    public int FontBody { get; }
    public int FontSmall { get; }

    public float RadiusWindow { get; }
    public float RadiusCard { get; }
    public float RadiusControl { get; }
    public float RadiusPill { get; }

    public float ControlHeight { get; }
    public float SpaceXs { get; }
    public float SpaceSm { get; }
    public float SpaceMd { get; }
    public float SpaceLg { get; }

    public UiTheme(
        bool isLight,
        Color backdrop,
        Color modalBackdrop,
        Color windowBg,
        Color sidebarBg,
        Color cardBg,
        Color inputBg,
        Color buttonBg,
        Color navIdleBg,
        Color primary,
        Color confirm,
        Color danger,
        Color border,
        Color divider,
        Color textPrimary,
        Color textSecondary,
        Color textMuted,
        Color textOnPrimary,
        Color textOnAction,
        Color statusSuccess,
        Color statusWarning,
        Color statusDanger,
        Color toastBg,
        Color toastText,
        int fontTitle = 23,
        int fontHeading = 17,
        int fontBody = 15,
        int fontSmall = 13,
        float radiusWindow = 16f,
        float radiusCard = 12f,
        float radiusControl = 8f,
        float radiusPill = 999f,
        float controlHeight = 38f,
        float spaceXs = 4f,
        float spaceSm = 8f,
        float spaceMd = 14f,
        float spaceLg = 20f)
    {
        IsLight = isLight;
        Backdrop = backdrop;
        ModalBackdrop = modalBackdrop;
        WindowBg = windowBg;
        SidebarBg = sidebarBg;
        CardBg = cardBg;
        InputBg = inputBg;
        ButtonBg = buttonBg;
        NavIdleBg = navIdleBg;
        Primary = primary;
        Confirm = confirm;
        Danger = danger;
        Border = border;
        Divider = divider;
        TextPrimary = textPrimary;
        TextSecondary = textSecondary;
        TextMuted = textMuted;
        TextOnPrimary = textOnPrimary;
        TextOnAction = textOnAction;
        StatusSuccess = statusSuccess;
        StatusWarning = statusWarning;
        StatusDanger = statusDanger;
        ToastBg = toastBg;
        ToastText = toastText;
        FontTitle = fontTitle;
        FontHeading = fontHeading;
        FontBody = fontBody;
        FontSmall = fontSmall;
        RadiusWindow = radiusWindow;
        RadiusCard = radiusCard;
        RadiusControl = radiusControl;
        RadiusPill = radiusPill;
        ControlHeight = controlHeight;
        SpaceXs = spaceXs;
        SpaceSm = spaceSm;
        SpaceMd = spaceMd;
        SpaceLg = spaceLg;
    }

    // 直接写字段而非调 Color 构造函数，使预设主题在脱离 Unity 运行时（甚至面对裁剪版参考程序集）时也可安全初始化。
    private static Color Rgba(float r, float g, float b, float a = 1f) =>
        new Color { r = r, g = g, b = b, a = a };

    /// <summary>桌面端默认深色主题：中性炭灰阶梯 + 高不透明度防游戏杂色透底 + 克制细边框。</summary>
    public static UiTheme DarkFrosted { get; } = new(
        isLight: false,
        backdrop: Rgba(0.02f, 0.02f, 0.04f, 0.62f),
        modalBackdrop: Rgba(0.01f, 0.01f, 0.03f, 0.72f),
        windowBg: Rgba(0.118f, 0.125f, 0.145f, 0.985f),
        sidebarBg: Rgba(0.094f, 0.100f, 0.118f, 0.995f),
        cardBg: Rgba(0.153f, 0.163f, 0.188f, 1f),
        inputBg: Rgba(0.106f, 0.114f, 0.133f, 1f),
        buttonBg: Rgba(0.204f, 0.218f, 0.251f, 1f),
        navIdleBg: Rgba(1f, 1f, 1f, 0.03f),
        primary: Rgba(0.23f, 0.53f, 0.96f, 1f),
        confirm: Rgba(0.18f, 0.66f, 0.44f, 1f),
        danger: Rgba(0.84f, 0.28f, 0.30f, 1f),
        border: Rgba(1f, 1f, 1f, 0.055f),
        divider: Rgba(1f, 1f, 1f, 0.06f),
        textPrimary: Rgba(0.93f, 0.94f, 0.96f, 1f),
        textSecondary: Rgba(0.66f, 0.69f, 0.75f, 1f),
        textMuted: Rgba(0.47f, 0.50f, 0.56f, 1f),
        textOnPrimary: Rgba(1f, 1f, 1f, 1f),
        textOnAction: Rgba(1f, 1f, 1f, 1f),
        statusSuccess: Rgba(0.28f, 0.80f, 0.53f, 1f),
        statusWarning: Rgba(0.95f, 0.74f, 0.26f, 1f),
        statusDanger: Rgba(0.94f, 0.38f, 0.40f, 1f),
        toastBg: Rgba(0.16f, 0.17f, 0.20f, 0.98f),
        toastText: Rgba(0.94f, 0.95f, 0.97f, 1f));

    /// <summary>浅色磨砂主题（接近 MGC 默认浅色卡片风）。</summary>
    public static UiTheme LightFrosted { get; } = new(
        isLight: true,
        backdrop: Rgba(0.06f, 0.09f, 0.14f, 0.38f),
        modalBackdrop: Rgba(0.06f, 0.09f, 0.14f, 0.48f),
        windowBg: Rgba(0.96f, 0.97f, 0.99f, 0.97f),
        sidebarBg: Rgba(0.92f, 0.94f, 0.97f, 0.98f),
        cardBg: Rgba(1f, 1f, 1f, 0.98f),
        inputBg: Rgba(0.94f, 0.95f, 0.98f, 1f),
        buttonBg: Rgba(0.89f, 0.92f, 0.96f, 1f),
        navIdleBg: Rgba(0.08f, 0.12f, 0.20f, 0.03f),
        primary: Rgba(0.20f, 0.52f, 0.94f, 1f),
        confirm: Rgba(0.15f, 0.64f, 0.42f, 1f),
        danger: Rgba(0.85f, 0.26f, 0.29f, 1f),
        border: Rgba(0.10f, 0.14f, 0.22f, 0.09f),
        divider: Rgba(0.10f, 0.14f, 0.22f, 0.08f),
        textPrimary: Rgba(0.12f, 0.15f, 0.20f, 1f),
        textSecondary: Rgba(0.36f, 0.41f, 0.49f, 1f),
        textMuted: Rgba(0.54f, 0.59f, 0.66f, 1f),
        textOnPrimary: Rgba(1f, 1f, 1f, 1f),
        textOnAction: Rgba(1f, 1f, 1f, 1f),
        statusSuccess: Rgba(0.13f, 0.60f, 0.37f, 1f),
        statusWarning: Rgba(0.84f, 0.56f, 0.08f, 1f),
        statusDanger: Rgba(0.82f, 0.22f, 0.25f, 1f),
        toastBg: Rgba(0.12f, 0.15f, 0.20f, 0.95f),
        toastText: Rgba(1f, 1f, 1f, 1f));
}
