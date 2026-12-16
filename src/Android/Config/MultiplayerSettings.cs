using System;
using System.Globalization;
using GOILauncher.Multiplayer.Localization;
using MGC.Services;

namespace GOILauncher.Multiplayer.Android.Config;

/// <summary>
/// Android 宿主的联机设置，持久化到 MGC 的 <see cref="ConfigService"/>（Mods/&lt;ModName&gt;/&lt;ModName&gt;.xml）。
/// 语义与 Desktop 保持一致：PlayerName 允许为空（连接时拦下，不做兜底名）；
/// ClientHost 留空恢复默认值；端口范围 1-65535；HideServerPage 默认隐藏服务端页签。
/// </summary>
public sealed class MultiplayerSettings
{
    public const string DefaultPlayerName = "";
    public const string DefaultClientHost = "23.99.123.67";
    public const int DefaultClientPort = 9027;
    public const int DefaultServerPort = 9027;
    public const bool DefaultHideServerPage = true;
    public const string DefaultLanguage = AppLanguage.Auto;

    public const int MinPort = 1;
    public const int MaxPort = 65535;
    public static string InvalidPortMessage => L10n.Get("common.invalid_port");

    private const string KeyPlayerName = "PlayerName";
    private const string KeyClientHost = "ClientHost";
    private const string KeyClientPort = "ClientPort";
    private const string KeyServerPort = "ServerPort";
    private const string KeyHideServerPage = "HideServerPage";
    private const string KeyLanguage = "Language";

    private readonly string _ownerName;

    public MultiplayerSettings(string ownerName)
    {
        if (string.IsNullOrEmpty(ownerName))
            throw new ArgumentException("Owner name cannot be null or empty.", nameof(ownerName));

        _ownerName = ownerName;
        PlayerName = DefaultPlayerName;
        ClientHost = DefaultClientHost;
        ClientPort = DefaultClientPort;
        ServerPort = DefaultServerPort;
        HideServerPage = DefaultHideServerPage;
        Language = DefaultLanguage;
    }

    public string PlayerName { get; private set; }

    public string ClientHost { get; private set; }

    public int ClientPort { get; private set; }

    public int ServerPort { get; private set; }

    public bool HideServerPage { get; private set; }

    public string Language { get; private set; }

    public void Reload()
    {
        PlayerName = TrimOrEmpty(ConfigService.Get(ConfigCategory.Mod, _ownerName, KeyPlayerName, DefaultPlayerName));
        ClientHost = NormalizeHost(ConfigService.Get(ConfigCategory.Mod, _ownerName, KeyClientHost, DefaultClientHost));
        ClientPort = NormalizePort(ConfigService.Get(ConfigCategory.Mod, _ownerName, KeyClientPort, DefaultClientPort), DefaultClientPort);
        ServerPort = NormalizePort(ConfigService.Get(ConfigCategory.Mod, _ownerName, KeyServerPort, DefaultServerPort), DefaultServerPort);
        HideServerPage = ConfigService.Get(ConfigCategory.Mod, _ownerName, KeyHideServerPage, DefaultHideServerPage);
        Language = AppLanguage.NormalizeSetting(ConfigService.Get(ConfigCategory.Mod, _ownerName, KeyLanguage, DefaultLanguage));
    }

    public void SetPlayerName(string playerName)
    {
        string value = TrimOrEmpty(playerName);
        if (PlayerName == value)
            return;

        PlayerName = value;
        ConfigService.Set(ConfigCategory.Mod, _ownerName, KeyPlayerName, value);
        ConfigService.FlushAll();
    }

    public void SetClientHost(string clientHost)
    {
        string value = NormalizeHost(clientHost);
        if (ClientHost == value)
            return;

        ClientHost = value;
        ConfigService.Set(ConfigCategory.Mod, _ownerName, KeyClientHost, value);
        ConfigService.FlushAll();
    }

    public void SetClientPort(int clientPort)
    {
        if (!IsValidPort(clientPort))
            throw new ArgumentOutOfRangeException(nameof(clientPort), clientPort, InvalidPortMessage);

        if (ClientPort == clientPort)
            return;

        ClientPort = clientPort;
        ConfigService.Set(ConfigCategory.Mod, _ownerName, KeyClientPort, clientPort);
        ConfigService.FlushAll();
    }

    public void SetServerPort(int serverPort)
    {
        if (!IsValidPort(serverPort))
            throw new ArgumentOutOfRangeException(nameof(serverPort), serverPort, InvalidPortMessage);

        if (ServerPort == serverPort)
            return;

        ServerPort = serverPort;
        ConfigService.Set(ConfigCategory.Mod, _ownerName, KeyServerPort, serverPort);
        ConfigService.FlushAll();
    }

    public void SetHideServerPage(bool hideServerPage)
    {
        if (HideServerPage == hideServerPage)
            return;

        HideServerPage = hideServerPage;
        ConfigService.Set(ConfigCategory.Mod, _ownerName, KeyHideServerPage, hideServerPage);
        ConfigService.FlushAll();
    }

    public void SetLanguage(string language)
    {
        string value = AppLanguage.NormalizeSetting(language);
        if (string.Equals(Language, value, StringComparison.Ordinal))
            return;

        Language = value;
        ConfigService.Set(ConfigCategory.Mod, _ownerName, KeyLanguage, value);
        ConfigService.FlushAll();
    }

    public void Save(string playerName, string clientHost, int clientPort)
    {
        if (!IsValidPort(clientPort))
            throw new ArgumentOutOfRangeException(nameof(clientPort), clientPort, InvalidPortMessage);

        PlayerName = TrimOrEmpty(playerName);
        ClientHost = NormalizeHost(clientHost);
        ClientPort = clientPort;

        WriteToConfig();
        ConfigService.FlushAll();
    }

    /// <summary>
    /// 在 ModBase.SaveConfig() 的 CollectConfig 阶段写入当前配置（由 ModBase 统一 FlushAll）。
    /// </summary>
    public void WriteToConfig()
    {
        ConfigService.Set(ConfigCategory.Mod, _ownerName, KeyPlayerName, PlayerName);
        ConfigService.Set(ConfigCategory.Mod, _ownerName, KeyClientHost, ClientHost);
        ConfigService.Set(ConfigCategory.Mod, _ownerName, KeyClientPort, ClientPort);
        ConfigService.Set(ConfigCategory.Mod, _ownerName, KeyServerPort, ServerPort);
        ConfigService.Set(ConfigCategory.Mod, _ownerName, KeyHideServerPage, HideServerPage);
        ConfigService.Set(ConfigCategory.Mod, _ownerName, KeyLanguage, Language);
    }

    public static bool IsValidPort(int port)
    {
        return port >= MinPort && port <= MaxPort;
    }

    public static bool TryParsePort(string text, out int port)
    {
        string trimmed = TrimOrEmpty(text);
        if (int.TryParse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture, out port)
            && IsValidPort(port))
        {
            return true;
        }

        port = 0;
        return false;
    }

    public static string FormatPort(int port)
    {
        return port.ToString(CultureInfo.InvariantCulture);
    }

    public static string TrimOrEmpty(string value)
    {
        return value == null ? string.Empty : value.Trim();
    }

    public static string NormalizeHost(string host, string fallback = DefaultClientHost)
    {
        string trimmed = TrimOrEmpty(host);
        if (trimmed.Length > 0)
            return trimmed;

        string normalizedFallback = TrimOrEmpty(fallback);
        return normalizedFallback.Length > 0 ? normalizedFallback : DefaultClientHost;
    }

    private static int NormalizePort(int port, int defaultValue)
    {
        return IsValidPort(port) ? port : defaultValue;
    }
}
