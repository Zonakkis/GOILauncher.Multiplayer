import {
  OBSERVATION_SCHEMA_VERSION,
  type LogBatchDto,
  type LoginRequestDto,
  type LoginResponseDto,
  type ObservationSnapshotDto,
} from "@/api/contracts";

export class UnauthorizedError extends Error {
  constructor(message = "未登录或会话已失效") {
    super(message);
    this.name = "UnauthorizedError";
  }
}

async function getJson<T>(path: string, token: string, signal?: AbortSignal): Promise<T> {
  const response = await fetch(path, {
    headers: {
      Accept: "application/json",
      Authorization: `Bearer ${token}`,
    },
    signal,
  });

  if (response.status === 401) {
    throw new UnauthorizedError();
  }

  if (!response.ok) {
    throw new Error(`请求 ${path} 失败：HTTP ${response.status}`);
  }

  return response.json() as Promise<T>;
}

export async function login(
  credentials: LoginRequestDto,
  signal?: AbortSignal,
): Promise<LoginResponseDto> {
  const response = await fetch("/api/v1/auth/login", {
    method: "POST",
    headers: {
      Accept: "application/json",
      "Content-Type": "application/json",
    },
    body: JSON.stringify(credentials),
    signal,
  });

  if (response.status === 401) {
    let message = "用户名或密码错误";
    try {
      const payload = (await response.json()) as { error?: string };
      if (payload.error) message = payload.error;
    } catch {
      // Fallback to default message if error body is not JSON.
    }
    throw new Error(message);
  }

  if (!response.ok) {
    throw new Error(`登录失败：HTTP ${response.status}`);
  }

  const data = (await response.json()) as LoginResponseDto;
  if (!data.token) {
    throw new Error("服务器未返回有效的登录令牌");
  }
  return data;
}

export async function logout(token: string) {
  try {
    await fetch("/api/v1/auth/logout", {
      method: "POST",
      headers: {
        Authorization: `Bearer ${token}`,
      },
    });
  } catch {
    // Best-effort server-side revocation; client always clears its in-memory token.
  }
}

export async function fetchSnapshot(token: string, signal?: AbortSignal) {
  const snapshot = await getJson<ObservationSnapshotDto>("/api/v1/snapshot", token, signal);
  if (snapshot.schemaVersion !== OBSERVATION_SCHEMA_VERSION) {
    throw new Error(`不支持的观测接口版本：${snapshot.schemaVersion}`);
  }
  return snapshot;
}

export function fetchLogs(token: string, after: number, signal?: AbortSignal) {
  return getJson<LogBatchDto>(`/api/v1/logs?after=${after}&limit=600`, token, signal);
}
