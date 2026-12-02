import { Activity, ArrowDown, ArrowUp, ChevronDown, Clock3, DoorOpen, Globe, HeartPulse, LogOut, Network, Package, TriangleAlert, Users } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Tooltip, TooltipContent, TooltipTrigger } from "@/components/ui/tooltip";
import { TIMEZONE_OPTIONS, type StatusView } from "@/lib/dashboard";
import { cn } from "@/lib/utils";

interface TopBarProps {
  status: StatusView | null;
  timeZoneOffsetMinutes: number;
  onTimeZoneChange: (offsetMinutes: number) => void;
  onLogout: () => void;
}

export function TopBar({ status, timeZoneOffsetMinutes, onTimeZoneChange, onLogout }: TopBarProps) {
  const state = !status?.isRunning ? "stopped" : status.isStalled ? "stalled" : "running";
  const stateText = !status?.isRunning ? "未运行" : status.isStalled ? "疑似卡顿" : "运行中";

  return (
    <header className={cn("top-bar", `top-bar-${state}`)}>
      <div className="brand-lockup">
        <span className="status-dot" />
        <span className="brand-name">GOILauncher.Multiplayer</span>
        <span className="server-state">{stateText}</span>
      </div>

      <div className="metrics-strip">
        <Metric icon={Network} value={status?.port ?? "-"} label="游戏端口" />
        <Metric icon={Users} value={status?.onlineCount ?? "-"} label="在线" />
        <Metric icon={DoorOpen} value={status?.roomCount ?? "-"} label="房间" />
        <Metric
          icon={ArrowUp}
          value={status?.traffic.bytesSent ?? "-"}
          label="累计发送"
          title={status ? `累计发送 ${status.traffic.packetsSent} 个包；丢包 ${status.traffic.packetLoss}（${status.traffic.packetLossPercent}）` : undefined}
        />
        <Metric
          icon={ArrowDown}
          value={status?.traffic.bytesReceived ?? "-"}
          label="累计接收"
          title={status ? `累计接收 ${status.traffic.packetsReceived} 个包` : undefined}
        />
        <Metric
          icon={Package}
          value={status?.traffic.totalPackets ?? "-"}
          label="累计包数"
          title={status ? `发送 ${status.traffic.packetsSent} / 接收 ${status.traffic.packetsReceived}` : undefined}
        />
        <Metric icon={Clock3} value={status?.uptime ?? "-"} label="运行时长" title={status ? `服务器启动于 ${status.startedAt}` : undefined} />
        <Metric
          icon={HeartPulse}
          value={status ? `${status.pollGapMs} ms` : "-"}
          label="心跳间隔"
          tone={status?.isStalled ? "bad" : "neutral"}
          title="最近一次 Poll 循环里间隔的最大值"
        />
        <Metric
          icon={TriangleAlert}
          value={status?.totalErrors ?? "-"}
          label="错误"
          tone={status && status.totalErrors > 0 ? "bad" : "ok"}
          title="无法归属到具体连接的错误 + 各连接的收发错误"
        />
      </div>

      <div className="top-bar-meta">
        <label className="timezone-select-wrap" title="切换显示时区">
          <Globe className="timezone-select-icon" aria-hidden="true" />
          <select
            className="timezone-select"
            aria-label="显示时区"
            value={timeZoneOffsetMinutes}
            onChange={(event) => onTimeZoneChange(Number(event.target.value))}
          >
            {TIMEZONE_OPTIONS.map((option) => (
              <option key={option.offsetMinutes} value={option.offsetMinutes}>
                {option.label}
              </option>
            ))}
          </select>
          <ChevronDown className="timezone-select-chevron" aria-hidden="true" />
        </label>
        <Tooltip>
          <TooltipTrigger asChild>
            <Button
              type="button"
              variant="ghost"
              size="icon-sm"
              onClick={onLogout}
              aria-label="退出登录"
            >
              <LogOut />
            </Button>
          </TooltipTrigger>
          <TooltipContent>退出登录</TooltipContent>
        </Tooltip>
      </div>
    </header>
  );
}

function Metric({
  icon: Icon,
  value,
  label,
  title,
  tone = "neutral",
}: {
  icon: typeof Activity;
  value: string | number;
  label: string;
  title?: string;
  tone?: "neutral" | "ok" | "bad";
}) {
  return (
    <div className="metric" title={title}>
      <Icon className="metric-icon" aria-hidden="true" />
      <span className={cn("metric-value", tone === "ok" && "metric-ok", tone === "bad" && "metric-bad")}>{value}</span>
      <span className="metric-label">{label}</span>
    </div>
  );
}
