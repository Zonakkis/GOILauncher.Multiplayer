using UnityEngine;

namespace FluentUGUI.Theme;

/// <summary>
/// 默认字体解析器：优先尝试系统清晰中文字体，再安全回退 Unity 内置字体。
/// 宿主也可在 <see cref="Core.UiContext"/> 中注入自定义字体。
/// </summary>
public static class UiFontProvider
{
    private static readonly string[] PreferredOsFonts =
    [
        "Microsoft YaHei",
        "Microsoft YaHei UI",
        "PingFang SC",
        "Noto Sans CJK SC",
        "Segoe UI",
        "Arial"
    ];

    private static Font _cachedDefaultFont;

    public static Font DefaultFont
    {
        get
        {
            if (_cachedDefaultFont != null)
                return _cachedDefaultFont;

            _cachedDefaultFont = ResolveDefaultFont();
            return _cachedDefaultFont;
        }
    }

    private static Font ResolveDefaultFont()
    {
        try
        {
            string[] installed = Font.GetOSInstalledFontNames();
            if (installed != null && installed.Length > 0)
            {
                for (int i = 0; i < PreferredOsFonts.Length; i++)
                {
                    string candidate = PreferredOsFonts[i];
                    for (int j = 0; j < installed.Length; j++)
                    {
                        if (string.Equals(installed[j], candidate, System.StringComparison.OrdinalIgnoreCase))
                        {
                            Font dynamicFont = Font.CreateDynamicFontFromOSFont(installed[j], 16);
                            if (dynamicFont != null)
                                return dynamicFont;
                        }
                    }
                }
            }
        }
        catch
        {
            // 部分精简或移动端环境不支持 OS 动态字体扫描，静默回退内置字体。
        }

        Font builtin = TryBuiltin("Arial.ttf") ?? TryBuiltin("LegacyRuntime.ttf");
        return builtin;
    }

    private static Font TryBuiltin(string resourceName)
    {
        try
        {
            return Resources.GetBuiltinResource<Font>(resourceName);
        }
        catch
        {
            return null;
        }
    }
}
