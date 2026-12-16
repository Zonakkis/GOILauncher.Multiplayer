using System;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace GOILauncher.Multiplayer.Localization;

/// <summary>
/// 支持的语言元数据（原生展示名不随当前语言翻译，避免用户切错语言后找不到切回入口）。
/// </summary>
public sealed class LanguageOption
{
    public string Code { get; }
    public string NativeName { get; }

    public LanguageOption(string code, string nativeName)
    {
        Code = code ?? throw new ArgumentNullException(nameof(code));
        NativeName = nativeName ?? throw new ArgumentNullException(nameof(nativeName));
    }
}

/// <summary>
/// 语言代码定义、别名归一化与系统语言自动检测。
/// </summary>
public static class AppLanguage
{
    public const string Auto = "auto";
    public const string ZhCn = "zh-CN";
    public const string EnUs = "en-US";
    public const string Default = ZhCn;

    public static ReadOnlyCollection<LanguageOption> SupportedLanguages { get; } =
        new ReadOnlyCollection<LanguageOption>(
        [
            new LanguageOption(ZhCn, "简体中文"),
            new LanguageOption(EnUs, "English"),
        ]);

    /// <summary>
    /// 设置页下拉选项顺序：自动 + 所有内置语言。
    /// </summary>
    public static ReadOnlyCollection<string> SettingOptions { get; } =
        new ReadOnlyCollection<string>([Auto, ZhCn, EnUs]);

    /// <summary>
    /// 将持久化配置值归一化为 <see cref="Auto"/>、<see cref="ZhCn"/> 或 <see cref="EnUs"/>。
    /// 未知值或空白一律归一化为 <see cref="Auto"/>。
    /// </summary>
    public static string NormalizeSetting(string value)
    {
        if (IsNullOrWhiteSpace(value))
            return Auto;

        string trimmed = value.Trim();
        if (string.Equals(trimmed, Auto, StringComparison.OrdinalIgnoreCase))
            return Auto;

        return TryMatchSupportedCode(trimmed, out string matched) ? matched : Auto;
    }

    /// <summary>
    /// 将语言代码归一化为内置支持的具体语言码（不返回 <see cref="Auto"/>），无法识别时回退 <see cref="Default"/>。
    /// </summary>
    public static string NormalizeLanguageCode(string value)
    {
        if (IsNullOrWhiteSpace(value))
            return Default;

        return TryMatchSupportedCode(value.Trim(), out string matched) ? matched : Default;
    }

    /// <summary>
    /// 将配置值（允许 <see cref="Auto"/> 或具体语言码）解析为最终生效语言码。
    /// </summary>
    public static string ResolveEffective(string settingOrCode, Func<string> systemLanguageDetector = null)
    {
        string setting = NormalizeSetting(settingOrCode);
        if (!string.Equals(setting, Auto, StringComparison.Ordinal))
            return setting;

        string detected = systemLanguageDetector != null
            ? systemLanguageDetector()
            : DetectSystemLanguage();

        return NormalizeLanguageCode(detected);
    }

    /// <summary>
    /// 按 .NET Culture 名称（如 <c>zh-CN</c>、<c>zh-TW</c>、<c>en-US</c>、<c>ja-JP</c>）推导内置语言。
    /// 所有中文区域（含繁中）归入 <see cref="ZhCn"/>，其余归入 <see cref="EnUs"/>。
    /// </summary>
    public static string ResolveFromCultureName(string cultureName)
    {
        if (IsNullOrWhiteSpace(cultureName))
            return Default;

        string trimmed = cultureName.Trim();
        if (IsChineseTag(trimmed))
            return ZhCn;

        return EnUs;
    }

    /// <summary>
    /// 按 Unity <see cref="SystemLanguage"/> 推导内置语言；<see cref="SystemLanguage.Unknown"/> 返回 <c>null</c> 以便调用方继续回退。
    /// </summary>
    public static string ResolveFromUnitySystemLanguage(SystemLanguage language)
    {
        switch (language)
        {
            case SystemLanguage.Chinese:
            case SystemLanguage.ChineseSimplified:
            case SystemLanguage.ChineseTraditional:
                return ZhCn;
            case SystemLanguage.Unknown:
                return null;
            default:
                return EnUs;
        }
    }

    /// <summary>
    /// 优先读取 Unity 运行时系统语言，非 Unity 环境（例如单元测试）安全回退到 <see cref="CultureInfo.CurrentUICulture"/>。
    /// </summary>
    public static string DetectSystemLanguage()
    {
        try
        {
            string unityLanguage = ReadUnitySystemLanguage();
            if (unityLanguage != null)
                return unityLanguage;
        }
        catch
        {
            // 非 Unity 运行时环境下 CLR 在 JIT ECall 方法时会抛出 SecurityException，必须在外层捕获并回退到 CultureInfo。
        }

        CultureInfo culture = CultureInfo.CurrentUICulture;
        return ResolveFromCultureName(culture != null ? culture.Name : null);
    }

    public static string GetNativeName(string languageCode)
    {
        string normalized = NormalizeLanguageCode(languageCode);
        for (int i = 0; i < SupportedLanguages.Count; i++)
        {
            if (string.Equals(SupportedLanguages[i].Code, normalized, StringComparison.Ordinal))
                return SupportedLanguages[i].NativeName;
        }

        return normalized;
    }

    // 独立 NoInlining 方法隔离 Unity ECall，使外层 try/catch 能安全拦截非 Unity 宿主的 JIT/ECall 异常。
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static string ReadUnitySystemLanguage()
    {
        return ResolveFromUnitySystemLanguage(Application.systemLanguage);
    }

    private static bool TryMatchSupportedCode(string trimmed, out string matched)
    {
        if (IsChineseTag(trimmed))
        {
            matched = ZhCn;
            return true;
        }

        if (IsEnglishTag(trimmed))
        {
            matched = EnUs;
            return true;
        }

        matched = null;
        return false;
    }

    private static bool IsChineseTag(string tag)
    {
        return string.Equals(tag, "zh", StringComparison.OrdinalIgnoreCase)
            || tag.StartsWith("zh-", StringComparison.OrdinalIgnoreCase)
            || tag.StartsWith("zh_", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsEnglishTag(string tag)
    {
        return string.Equals(tag, "en", StringComparison.OrdinalIgnoreCase)
            || tag.StartsWith("en-", StringComparison.OrdinalIgnoreCase)
            || tag.StartsWith("en_", StringComparison.OrdinalIgnoreCase);
    }

    internal static bool IsNullOrWhiteSpace(string value)
    {
        if (string.IsNullOrEmpty(value))
            return true;

        for (int i = 0; i < value.Length; i++)
        {
            if (!char.IsWhiteSpace(value[i]))
                return false;
        }

        return true;
    }
}
