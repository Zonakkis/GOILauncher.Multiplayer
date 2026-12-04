using System.Globalization;
using GOILauncher.Multiplayer.UI.Config;

namespace GOILauncher.Multiplayer.UI;

/// <summary>
/// 桌面端共享的端口解析与格式化工具：客户端页、服务端页与设置页共用同一套合法范围与错误文案。
/// </summary>
internal static class PortInputHelper
{
    public const string InvalidPortMessage = "端口必须是 1-65535 之间的数字";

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
