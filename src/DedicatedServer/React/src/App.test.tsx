import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import App from "@/App";
import { TooltipProvider } from "@/components/ui/tooltip";

function renderApp() {
  const queryClient = new QueryClient({
    defaultOptions: {
      queries: {
        retry: false,
      },
    },
  });

  return render(
    <QueryClientProvider client={queryClient}>
      <TooltipProvider>
        <App />
      </TooltipProvider>
    </QueryClientProvider>,
  );
}

describe("App authentication flow", () => {
  afterEach(() => {
    vi.restoreAllMocks();
    window.localStorage.clear();
    window.sessionStorage.clear();
  });

  it("shows login screen before calling protected endpoints and keeps token only in memory", async () => {
    const user = userEvent.setup();
    const fetchMock = vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const url = typeof input === "string" ? input : input.toString();
      if (url === "/api/v1/auth/login") {
        const body = JSON.parse(String(init?.body)) as { username: string; password: string };
        if (body.username === "goi" && body.password === "goi") {
          return new Response(JSON.stringify({ token: "test-token-123" }), {
            status: 200,
            headers: { "Content-Type": "application/json" },
          });
        }
        return new Response(JSON.stringify({ error: "用户名或密码错误" }), {
          status: 401,
          headers: { "Content-Type": "application/json" },
        });
      }

      if (url === "/api/v1/auth/logout") {
        return new Response(null, { status: 204 });
      }

      const authHeader = new Headers(init?.headers).get("Authorization");
      if (authHeader !== "Bearer test-token-123") {
        return new Response(null, { status: 401 });
      }

      if (url === "/api/v1/snapshot") {
        return new Response(JSON.stringify({
          schemaVersion: 1,
          generatedAt: "2026-12-02T00:00:00Z",
          server: {
            isRunning: true,
            startedAt: "2026-12-02T00:00:00Z",
            uptimeSeconds: 10,
            pollCount: 1,
            maxPollGapMs: 15,
            unattributedNetworkErrors: 0,
            gamePort: 9027,
          },
          traffic: {
            packetsSent: 0,
            packetsReceived: 0,
            bytesSent: 0,
            bytesReceived: 0,
            packetLoss: 0,
            packetLossPercent: 0,
          },
          rooms: [
            { id: 0, name: "大厅", isLobby: true, hasPassword: false, playerCount: 0, maxPlayers: null, ownerPlayerId: null, ownerName: null },
          ],
          connections: [],
        }), { status: 200, headers: { "Content-Type": "application/json" } });
      }

      if (url.startsWith("/api/v1/logs")) {
        return new Response(JSON.stringify({ rows: [], nextSeq: 0, reset: false }), {
          status: 200,
          headers: { "Content-Type": "application/json" },
        });
      }

      return new Response(null, { status: 404 });
    });

    vi.stubGlobal("fetch", fetchMock);

    renderApp();

    expect(screen.getByLabelText("用户名")).toBeInTheDocument();
    expect(screen.getByLabelText("密码")).toBeInTheDocument();
    expect(fetchMock).not.toHaveBeenCalled();

    await user.type(screen.getByLabelText("用户名"), "goi");
    await user.type(screen.getByLabelText("密码"), "wrong");
    await user.click(screen.getByRole("button", { name: "登录" }));

    expect(await screen.findByRole("alert")).toHaveTextContent("用户名或密码错误");

    await user.clear(screen.getByLabelText("密码"));
    await user.type(screen.getByLabelText("密码"), "goi");
    await user.click(screen.getByRole("button", { name: "登录" }));

    expect(await screen.findByRole("heading", { name: "大厅" })).toBeInTheDocument();
    expect(window.localStorage.length).toBe(0);
    expect(window.sessionStorage.length).toBe(0);

    await user.click(screen.getByRole("button", { name: "退出登录" }));

    await waitFor(() => {
      expect(screen.getByLabelText("用户名")).toBeInTheDocument();
    });
  });
});
