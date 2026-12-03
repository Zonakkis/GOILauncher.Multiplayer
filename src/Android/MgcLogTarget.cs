using MGC;
using NLog;
using NLog.Targets;
using MgcLogLevel = MGC.LogLevel;

namespace GOILauncher.Multiplayer.Android;

[Target("MgcLogTarget")]
public sealed class MgcLogTarget : TargetWithLayout
{
    private readonly string _category;

    public MgcLogTarget(string category)
    {
        Name = "MgcLogTarget";
        _category = string.IsNullOrEmpty(category) ? "GOILauncher.Multiplayer" : category;
        Layout = @"[${logger:shortName=true}] ${message}${onexception:inner=${newline}${exception:format=tostring}}";
    }

    protected override void Write(LogEventInfo logEvent)
    {
        string message = Layout.Render(logEvent);
        MgcLogLevel level = MapLevel(logEvent.Level);
        DebugLogger.Log(level, _category, message);
    }

    private static MgcLogLevel MapLevel(NLog.LogLevel level)
    {
        if (level == null)
            return MgcLogLevel.Info;

        if (level >= NLog.LogLevel.Error)
            return MgcLogLevel.Error;

        if (level >= NLog.LogLevel.Warn)
            return MgcLogLevel.Warn;

        if (level >= NLog.LogLevel.Info)
            return MgcLogLevel.Info;

        return MgcLogLevel.Debug;
    }
}
