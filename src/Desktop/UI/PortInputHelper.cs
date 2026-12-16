using System.Globalization;
using GOILauncher.Multiplayer.Localization;
using GOILauncher.Multiplayer.UI.Config;

namespace GOILauncher.Multiplayer.UI;

/// <summary>
/// 桌面端共享的端口解析与格式化工具：客户端页与服务端页共用同一套合法范围与错误文案。
/// </summary>
internal static class PortInputHelper
{
    public static string InvalidPortMessage => L10n.Get("common.invalid_port");

    public static bool TryParsePort(string raw, out int port)
    {
        port = 0;
        if (string.IsNullOrEmpty(raw))
            return false;

        if (!int.TryParse(raw.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out port))
            return false;

        return MultiplayerSettings.IsValidPort(port);
    }

    public static string FormatPort(int port) => port.ToString(CultureInfo.InvariantCulture);
}
