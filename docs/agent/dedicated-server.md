# DedicatedServer 与观测服务参考

`DedicatedServer` 是独立服务端组合根，托管游戏 UDP 服务端、Poll 循环、日志、HTTP API 与同源静态前端；核心联机业务仍在可复用的 `Server` 库中。

## 启用观测

Unity 内嵌服务端不注册观测服务，也不开启诊断级网络统计。`DedicatedServer` 通过 `WithServer(enableDiagnostics: true)` 开启：

- 启用 LiteNetLib 的 `NetManager.EnableStatistics = true`。
- `NetworkServerListener` 在 `OnNetworkError` 中记录 `Warn` 日志（不输出客户端 IP）并发布 `NetworkErrorEvent`，在 `OnNetworkLatencyUpdate` 中发布 `NetworkLatencyUpdatedEvent`。
- `ClientConnectedEvent` 携带传输层 `RemoteEndPoint`，仅用于 `ObservationService` 按 endpoint 归属网络错误，不进入快照、HTTP DTO 或日志；无法匹配到活连接的错误计入全局 `UnattributedNetworkErrors`。

## ObservationService 与线程模型

- `ObservationService` 是只读观测门面，不修改权威业务状态，也不保存聊天记录。
- 写入仅发生在服务端 Poll 线程：订阅服务端事件并在内部锁下维护展示副本；宿主每轮 `Poll()` 后调用 `MarkPoll()` 更新存活计数（poll 次数、最大 poll 间隔），并以 150 ms 节流刷新目录、名单与流量缓存。
- 流量采样均在 Poll 线程执行：
  - 每连接流量通过 `INetworkServer.SamplePeerTraffic()` 采样（`ConnectedPeerList` 是 LiteNetLib 内部共享缓存，需在当轮复制、不可跨线程持有）；
  - 服务器总流量通过 `INetworkServer.SampleServerTraffic()` 读取 `NetManager.Statistics`（本次启动以来的累计值，非速率）。
- HTTP 线程只通过不可变 `Snapshot` 读取数据，不直接访问 `PlayerService` / `RoomService` 的内部字典。

## 环境变量与进程生命周期

| 环境变量 | 默认值 | 含义 |
| --- | --- | --- |
| `GOI_SERVER_PORT` | `9027` | 游戏 UDP 服务端端口 |
| `GOI_WEB_PORT` | `9028` | HTTP API 与 Web UI 端口 |
| `GOI_WEB_USERNAME` | `goi` | Web UI 登录用户名 |
| `GOI_WEB_PASSWORD` | `goi` | Web UI 登录密码 |

- 启动时先调用 `WebLogTarget.Register()` 注册日志环形缓冲，再启动 Web 与游戏服务端，保证启动期日志可见。
- 进程同时响应 `Console.CancelKeyPress` 与 `PosixSignal.SIGTERM`（容器 `docker stop`）；退出时先以 1 秒超时停止 HTTP，再调用 `serverService.Stop()` 清理服务端状态。

## HTTP API（`/api/v1`）与认证

所有 `/api/v1` 响应均带 `Cache-Control: no-store`。

- `POST /api/v1/auth/login`：校验用户名与密码，颁发进程内随机 Bearer Token（失败返回 `401`）。
- `POST /api/v1/auth/logout`：注销当前 Bearer Token，返回 `204`。
- `GET /api/v1/snapshot`（需 `Authorization: Bearer <token>`）：返回当前观测快照 DTO（状态、全局累计流量、房间与连接）。
- `GET /api/v1/logs?after={seq}&limit={count}`（需认证，默认 `limit=300`）：按序号增量拉取环形日志（返回 `rows`、`nextSeq`、`reset`）。

HTTP DTO 与内部 `ServerObservationSnapshot` 分离：平台序列化为字符串，时间统一输出 UTC ISO 8601，`maxPlayers = 0` 输出为 `null`。展示格式、时区切换（前端默认 `UTC+8`）、告警阈值和排序由前端处理。

## React Web UI

- 源码位于 `src/DedicatedServer/React`，Vite 构建产物输出到 `src/DedicatedServer/wwwroot`。
- Bearer Token 仅保存在前端内存中，刷新或新开页面需重新登录。
- 开发期可单独启动 Vite 并将 `/api` 代理到 ASP.NET Core；生产环境与容器不运行 Node，由 ASP.NET Core 同源托管 API 与静态文件。构建开关见 `AGENTS.md`。
