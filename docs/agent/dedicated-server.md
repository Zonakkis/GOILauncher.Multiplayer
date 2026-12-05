# DedicatedServer & Observation Reference

本文记录独立服务端进程 `DedicatedServer` 的观测架构、HTTP 契约、认证模型与 React Web UI 构建方式。`DedicatedServer` 是组合根，承载游戏 UDP 服务端、Poll 循环、日志、HTTP API 及同源静态前端；核心联机业务仍在可复用的 `Server` 库中。

## Enabling Observation

Unity 内嵌服务端不注册观测服务，也不开启诊断级网络统计。`DedicatedServer` 通过 `WithServer(enableDiagnostics: true)` 显式启用：

- 开启 LiteNetLib `NetManager.EnableStatistics = true`。
- `NetworkServerListener` 不吞掉 `OnNetworkError`（记 `Warn` 日志且不输出客户端 IP，并发布 `NetworkErrorEvent`），在 `OnNetworkLatencyUpdate` 发布 `NetworkLatencyUpdatedEvent`。
- `ClientConnectedEvent` 携带传输层 `RemoteEndPoint` 仅供 `ObservationService` 内部按 endpoint 归属网络错误，绝不进入快照、HTTP DTO 或日志；无法匹配到活连接的错误计入全局 `UnattributedNetworkErrors`。

## ObservationService & Threading Contract

- `ObservationService` 是纯只读观测门面，不提供任何玩家/房间干预接口，也不修改权威业务状态。
- 写入仅发生在服务端 Poll 线程：订阅服务端事件、在内部锁下维护展示副本，宿主每轮 `Poll()` 后调用 `MarkPoll()` 推进存活计数（poll 次数、最大 poll 间隔），并以 150ms 节流刷新目录、名单与流量缓存。
- 流量采样均在 Poll 线程执行：
  - 每连接流量通过 `INetworkServer.SamplePeerTraffic()` 采样（`ConnectedPeerList` 是 LiteNetLib 内部共享缓存，必须当轮复制、不可跨线程持有）；
  - 服务器总流量通过 `INetworkServer.SampleServerTraffic()` 读取 `NetManager.Statistics`（本次启动以来的累计值，不是速率）。
- 跨线程读取的唯一入口是 `Snapshot`（只读不可变快照），HTTP 线程绝不接触 `PlayerService` / `RoomService` 的活字典。
- 服务端不维护或提供聊天记录副本。

## Process Configuration & Lifecycle

| 环境变量 | 默认值 | 含义 |
| --- | --- | --- |
| `GOI_SERVER_PORT` | `9027` | 游戏 UDP 服务端端口 |
| `GOI_WEB_PORT` | `9028` | HTTP API 与 Web UI 端口 |
| `GOI_WEB_USERNAME` | `goi` | Web UI 登录用户名 |
| `GOI_WEB_PASSWORD` | `goi` | Web UI 登录密码 |

- 启动时先注册日志环形缓冲 `WebLogTarget.Register()` 再启动 Web 与游戏服务端，保证启动期日志可见。
- 进程同时响应 `Console.CancelKeyPress` 与 `PosixSignal.SIGTERM`（容器 `docker stop`），退出时先以 1 秒超时停止 HTTP，再调用 `serverService.Stop()` 清理服务端状态。

## HTTP API (`/api/v1`) & Auth

所有 `/api/v1` 响应均带 `Cache-Control: no-store`。

- `POST /api/v1/auth/login`：校验用户名与密码，颁发进程内随机 Bearer Token（失败返回 `401`）。
- `POST /api/v1/auth/logout`：注销当前 Bearer Token，返回 `204`。
- `GET /api/v1/snapshot`（需 `Authorization: Bearer <token>`）：返回当前观测快照 DTO（状态、全局累计流量、房间与连接，**不含聊天记录和客户端 IP**）。
- `GET /api/v1/logs?after={seq}&limit={count}`（需认证，默认 `limit=300`）：按序号增量拉取环形日志（返回 `rows`、`nextSeq`、`reset`）。

DTO 契约与 `ServerObservationSnapshot` 分离：平台序列化为字符串，时间统一输出 UTC ISO 8601，`maxPlayers = 0` 输出为 `null`。展示格式、时区切换（前端下拉框默认 `UTC+8`）、告警阈值和排序均属于前端职责，不进入观测服务。

## React Web UI

- 源码位于 `src/DedicatedServer/React`，Vite 构建产物输出到 `src/DedicatedServer/wwwroot`。
- 前端仅在内存中保存 Bearer Token（不落盘），每次新打开或刷新页面均需重新登录。
- 开发阶段可单独启动 Vite 并将 `/api` 代理到 ASP.NET Core；生产构建与容器不运行 Node，由同一 ASP.NET Core 进程同源托管 API 与静态文件。
- 通过 `scripts\build.ps1 -Project DedicatedServer` 构建时会自动构建前端；传入 `-SkipWebUI` 可跳过。
