import { useCallback, useEffect, useState } from "react";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { LoaderCircle } from "lucide-react";
import { fetchSnapshot, logout, UnauthorizedError } from "@/api/client";
import { ConnectionPanel } from "@/components/dashboard/connection-panel";
import { LoginScreen } from "@/components/dashboard/login-screen";
import { LogPanel } from "@/components/dashboard/log-panel";
import { OfflineBanner } from "@/components/dashboard/offline-banner";
import { RoomRail } from "@/components/dashboard/room-rail";
import { TopBar } from "@/components/dashboard/top-bar";
import { useLogs } from "@/hooks/use-logs";
import { useRoomSelection } from "@/hooks/use-room-selection";
import { useTimezone } from "@/hooks/use-timezone";
import { buildDashboard } from "@/lib/dashboard";

export default function App() {
  // Keep the session token strictly in memory so every fresh visit or page refresh requires login.
  const [token, setToken] = useState<string | null>(null);
  const [authNotice, setAuthNotice] = useState<string | null>(null);
  const queryClient = useQueryClient();

  const handleUnauthorized = useCallback(() => {
    setToken(null);
    setAuthNotice("会话已失效，请重新登录");
    queryClient.removeQueries({ queryKey: ["observation-snapshot"] });
  }, [queryClient]);

  const handleLogout = useCallback(() => {
    if (token) void logout(token);
    setToken(null);
    setAuthNotice(null);
    queryClient.removeQueries({ queryKey: ["observation-snapshot"] });
  }, [queryClient, token]);

  if (!token) {
    return (
      <LoginScreen
        notice={authNotice}
        onLogin={(nextToken) => {
          setAuthNotice(null);
          setToken(nextToken);
        }}
      />
    );
  }

  return (
    <AuthenticatedDashboard
      token={token}
      onLogout={handleLogout}
      onUnauthorized={handleUnauthorized}
    />
  );
}

interface AuthenticatedDashboardProps {
  token: string;
  onLogout: () => void;
  onUnauthorized: () => void;
}

function AuthenticatedDashboard({
  token,
  onLogout,
  onUnauthorized,
}: AuthenticatedDashboardProps) {
  const { roomId, selectRoom } = useRoomSelection();
  const { offsetMinutes, selectOffset } = useTimezone();
  const logs = useLogs(token, offsetMinutes, onUnauthorized);

  const snapshotQuery = useQuery({
    queryKey: ["observation-snapshot", token],
    queryFn: ({ signal }) => fetchSnapshot(token, signal),
    refetchInterval: 1000,
    retry: (failureCount, error) => !(error instanceof UnauthorizedError) && failureCount < 1,
  });

  useEffect(() => {
    if (snapshotQuery.error instanceof UnauthorizedError) {
      onUnauthorized();
    }
  }, [onUnauthorized, snapshotQuery.error]);

  const dashboard = snapshotQuery.data
    ? buildDashboard(snapshotQuery.data, roomId, offsetMinutes)
    : null;

  return (
    <>
      {snapshotQuery.isError && !(snapshotQuery.error instanceof UnauthorizedError) ? <OfflineBanner /> : null}
      <div className="app-shell">
        <TopBar
          status={dashboard?.status ?? null}
          timeZoneOffsetMinutes={offsetMinutes}
          onTimeZoneChange={selectOffset}
          onLogout={onLogout}
        />
        <RoomRail rooms={dashboard?.rail ?? []} onSelect={selectRoom} />

        <main className="dashboard-main">
          {!snapshotQuery.data ? (
            <div className="loading-state">
              <LoaderCircle className="loading-icon" />
              <span>{snapshotQuery.isError ? "等待服务器恢复…" : "正在载入观测快照…"}</span>
            </div>
          ) : (
            <ConnectionPanel
              selected={dashboard?.selected ?? null}
              connections={dashboard?.connections ?? []}
              isRunning={snapshotQuery.data.server.isRunning}
            />
          )}
        </main>

        <LogPanel
          rows={logs.visibleRows}
          hiddenCount={logs.hiddenCount}
          totalCount={logs.rows.length}
          paused={logs.paused}
          level={logs.level}
          query={logs.query}
          connectionState={logs.connectionState}
          setLevel={logs.setLevel}
          setQuery={logs.setQuery}
          togglePause={logs.togglePause}
        />
      </div>
    </>
  );
}
