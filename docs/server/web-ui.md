# Web 监控面板与 API

独立服务端内置了一个开箱即用的只读观测系统，包含由 ASP.NET Core 同源托管的 **React Web 监控面板** 和 **`/api/v1`** JSON 接口，方便服主实时掌握在线人数、房间状态、网络质量与服务端日志。

::: info 只读观测设计
监控面板与 `/api/v1` 接口均为**只读观测**，不会修改游戏业务状态，也不会记录或展示玩家聊天内容。监控面板在独立线程读取不可变快照，即使页面未打开或前端异常，也不会影响游戏主循环。
:::

## 访问 Web 监控面板

独立服务端启动后，在浏览器中打开：

```text
http://<服务器地址>:9028/
```

（端口号取决于环境变量 `GOI_WEB_PORT`，默认 `9028`。）

### 登录与会话机制

- 使用环境变量 `GOI_WEB_USERNAME` 与 `GOI_WEB_PASSWORD` 配置的凭据登录（默认值均为 `goi`，公网部署务必修改）。
- 登录成功后颁发的 Bearer Token **仅保存在浏览器内存中**（不写入 `localStorage` 或 Cookie），刷新页面或新开标签页需要重新登录；点击退出登录会立即注销服务端会话。

### 面板提供哪些信息？

- **服务健康状态**：运行状态、启动时间、运行时长、监听的游戏 UDP 端口、Poll 总次数、最大 Poll 间隔（用于排查宿主机卡顿）与未归属网络错误计数。
- **全局网络流量**：本次启动以来的累计收发包数、累计收发字节数、丢包数与丢包率。
- **房间列表**：查看大厅及所有自定义房间的名称、是否加密、当前人数、人数上限与房主信息，并可按房间筛选连接。
- **在线连接明细**：查看每位在线玩家的 ID、名称、平台（Windows / Android）、握手状态、当前状态（`NotInGame` / `Playing` / `Spectating`）、所在房间、延迟（ms）、连接级流量统计与网络错误数。
- **实时运行日志**：按序增量拉取服务端内存环形缓冲中的日志（包含启动期日志），支持搜索筛选以及**时区切换**（默认 `UTC+8`）。

::: tip HTTPS 建议
独立服务端默认以 HTTP 监听 `GOI_WEB_PORT`。如果需要从公网访问 Web 监控面板，建议前置 Nginx / Caddy 等反向代理并配置 HTTPS，避免账号密码和 Bearer Token 在公网明文传输。
:::

---

## HTTP API（`/api/v1`）参考

如果你想将服务器状态接入自己的监控脚本、机器人或外部仪表盘，可以直接调用内置的 `/api/v1` 接口。所有 `/api/v1` 响应均附带 `Cache-Control: no-store`。

### 端点总览

| 方法与路径 | 需要认证 | 说明 |
| --- | --- | --- |
| `POST /api/v1/auth/login` | 否 | 校验用户名和密码，返回 Bearer Token |
| `POST /api/v1/auth/logout` | 否（带 Token 则注销） | 注销当前 Bearer Token，返回 `204 No Content` |
| `GET /api/v1/snapshot` | 是 | 获取当前完整观测快照（服务状态、全局流量、房间与连接列表） |
| `GET /api/v1/logs` | 是 | 增量拉取服务端环形日志 |

### 1. 登录获取 Token

**请求**：

```http
POST /api/v1/auth/login
Content-Type: application/json

{
  "username": "admin",
  "password": "your-password"
}
```

**成功响应（`200 OK`）**：

```json
{
  "token": "<bearer-token>"
}
```

账号或密码错误时返回 `401 Unauthorized`。

### 2. 获取观测快照

在请求头中携带 `Authorization: Bearer <token>`：

```bash
curl -H "Authorization: Bearer <token>" \
  http://localhost:9028/api/v1/snapshot
```

**响应结构说明**：

| 字段 | 说明 |
| --- | --- |
| `schemaVersion` | 快照契约版本号 |
| `generatedAt` | 快照生成时间（UTC ISO 8601） |
| `server` | 运行状态、启动时间、`uptimeSeconds`、`pollCount`、`maxPollGapMs`、`unattributedNetworkErrors`、`gamePort` |
| `traffic` | 服务端本次启动以来的累计流量（`packetsSent`、`packetsReceived`、`bytesSent`、`bytesReceived`、`packetLoss`、`packetLossPercent`） |
| `rooms` | 房间数组（`id`、`name`、`isLobby`、`hasPassword`、`playerCount`、`maxPlayers`（无上限时为 `null`）、`ownerPlayerId`、`ownerName`） |
| `connections` | 在线连接数组（`playerId`、`name`、`platform`、`hasHandshaked`、`isInGame`、`status`、`roomId`、`latencyMs`、`traffic`、`networkErrorCount`） |

### 3. 增量拉取日志

```bash
curl -H "Authorization: Bearer <token>" \
  "http://localhost:9028/api/v1/logs?after=0&limit=300"
```

**查询参数**：

- `after`（可选，默认 `0`）：上次拉取返回的 `nextSeq`，仅返回序号大于该值的增量日志。
- `limit`（可选，默认 `300`）：单次最多返回的日志条数。

**响应字段**：

- `rows`：日志条目数组，每条包含 `seq`、`timestamp`（UTC ISO 8601）、`time`、`level`、`logger`、`message`。
- `nextSeq`：下次轮询传入 `after` 的最新序号。
- `reset`：布尔值。当客户端传入的 `after` 已被环形缓冲覆盖（或服务端重启导致序号重置）时为 `true`，客户端应清空本地缓存并以本次结果重新对齐。

### 4. 退出登录

```bash
curl -X POST -H "Authorization: Bearer <token>" \
  http://localhost:9028/api/v1/auth/logout
```

返回 `204 No Content`。
