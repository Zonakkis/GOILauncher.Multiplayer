# 独立服务端部署

`DedicatedServer` 是基于 **.NET 10** 的跨平台独立服务端，无需安装游戏本体，同时内置了同源托管的 **React Web 监控面板**（生产环境无需运行 Node.js）。

## 端口与环境变量

独立服务端通过环境变量进行配置，开箱即带默认值：

| 环境变量 | 默认值 | 协议/方向 | 说明 |
| --- | --- | --- | --- |
| `GOI_SERVER_PORT` | `9027` | UDP | 游戏客户端联机端口 |
| `GOI_WEB_PORT` | `9028` | TCP | Web 监控面板与 `/api/v1` HTTP 端口 |
| `GOI_WEB_USERNAME` | `goi` | — | Web 监控面板登录用户名 |
| `GOI_WEB_PASSWORD` | `goi` | — | Web 监控面板登录密码 |

::: danger 公网部署务必修改默认密码
Web 监控面板的默认用户名和密码均为 `goi`。将服务暴露到公网前，请务必通过 `GOI_WEB_USERNAME` 和 `GOI_WEB_PASSWORD` 修改凭据，或仅将 `9028/tcp` 绑定到本机并通过反向代理 / 内网访问。
:::

## 方式一：Docker 部署（推荐）

仓库根目录已提供多阶段构建的 `Dockerfile`（自动构建 React 前端与 .NET 10 服务端）。

### 1. 构建镜像

```bash
git clone https://github.com/Zonakkis/GOILauncher.Multiplayer.git
cd GOILauncher.Multiplayer
docker build -t goi-multiplayer-server .
```

### 2. 运行容器

```bash
docker run -d \
  --name goi-server \
  --restart unless-stopped \
  -p 9027:9027/udp \
  -p 9028:9028/tcp \
  -e GOI_SERVER_PORT=9027 \
  -e GOI_WEB_PORT=9028 \
  -e GOI_WEB_USERNAME=admin \
  -e GOI_WEB_PASSWORD=请替换为强密码 \
  goi-multiplayer-server
```

::: tip Docker Compose 示例
如果你习惯使用 `docker compose`，可以创建一个 `compose.yml`：

```yaml
services:
  goi-server:
    build: .
    container_name: goi-server
    restart: unless-stopped
    ports:
      - "9027:9027/udp"
      - "9028:9028/tcp"
    environment:
      GOI_SERVER_PORT: "9027"
      GOI_WEB_PORT: "9028"
      GOI_WEB_USERNAME: "admin"
      GOI_WEB_PASSWORD: "请替换为强密码"
```

然后执行 `docker compose up -d --build` 启动。
:::

## 方式二：直接运行发布程序

如果你不使用 Docker，也可以直接在安装了 **.NET 10 ASP.NET Core Runtime**（`Microsoft.AspNetCore.App 10.0`）的 Windows / Linux / macOS 机器上运行发布产物：

::: warning 注意运行时版本
独立服务端内置了 ASP.NET Core Web 服务，必须安装 **ASP.NET Core Runtime 10.0**（而不仅仅是基础 .NET Runtime），否则启动时会提示找不到兼容的框架版本。
:::

### Linux / macOS

```bash
export GOI_SERVER_PORT=9027
export GOI_WEB_PORT=9028
export GOI_WEB_USERNAME=admin
export GOI_WEB_PASSWORD="请替换为强密码"

dotnet GOILauncher.Multiplayer.DedicatedServer.dll
```

### Windows（PowerShell）

```powershell
$env:GOI_SERVER_PORT = "9027"
$env:GOI_WEB_PORT = "9028"
$env:GOI_WEB_USERNAME = "admin"
$env:GOI_WEB_PASSWORD = "请替换为强密码"

dotnet GOILauncher.Multiplayer.DedicatedServer.dll
```

启动成功后，终端会输出 Web 监控面板的访问地址（默认 `http://localhost:9028/`）。

## 防火墙与网络检查清单

部署到云服务器后，请确认以下项目：

1. **云厂商安全组 / 系统防火墙** 已放行 **`9027/udp`**（若自定义了 `GOI_SERVER_PORT`，请放行对应 UDP 端口）。
2. 如需远程访问监控面板，放行 **`9028/tcp`**（或通过 Nginx / Caddy 反向代理并启用 HTTPS，避免登录凭据明文传输）。
3. 服务端数据（房间、玩家名单、皮肤缓存、运行日志）均为纯内存存储，**不依赖数据库**，重启容器或进程后会自动回到干净状态。

## 优雅停止

独立服务端同时监听 `Ctrl+C`（`SIGINT`）和容器停止信号 `SIGTERM`（`docker stop`）。收到退出信号后，服务会先给 Web 请求最多 1 秒收尾，再有序停止游戏 UDP 服务端并释放资源。
