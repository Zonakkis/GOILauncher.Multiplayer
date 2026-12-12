<div align="center">

# GOILauncher.Multiplayer

跨平台的 *Getting Over It with Bennett Foddy* 联机 Mod，支持 Windows 与 Android 同服游玩

[![Release](https://img.shields.io/github/v/release/Zonakkis/GOILauncher.Multiplayer?label=Release)](https://github.com/Zonakkis/GOILauncher.Multiplayer/releases)
[![License](https://img.shields.io/github/license/Zonakkis/GOILauncher.Multiplayer?label=License)](LICENSE)
[![Docs](https://img.shields.io/badge/Docs-VitePress-646cff)](https://zonakkis.github.io/GOILauncher.Multiplayer/)
[![Platforms](https://img.shields.io/badge/Platforms-Windows%20%7C%20Android%20%7C%20Docker-0078d4)](https://zonakkis.github.io/GOILauncher.Multiplayer/introduction/introduction)

[在线文档](https://zonakkis.github.io/GOILauncher.Multiplayer/) · [下载安装](https://github.com/Zonakkis/GOILauncher.Multiplayer/releases) · [搭建服务器](https://zonakkis.github.io/GOILauncher.Multiplayer/server/overview) · [反馈问题](https://github.com/Zonakkis/GOILauncher.Multiplayer/issues)

</div>

## 核心特性

- **跨平台同服联机**：提供 Windows（BepInEx 5.x）与 Android（MGC Modpack）双端客户端，来跨平台一起抡锤吧！
- **60 Hz 流畅同步**：60 Hz 同步缸人，并针对静止状态自动降频与乱序防护，兼顾画面流畅度与网络带宽。
- **金罐、皮肤与出罐同步**：自动读取并同步罐子金度、缸人和罐子的自定义皮肤以及开局出罐动画进度，在双端保持一致表现。
- **房间系统与局内聊天**：支持默认大厅与自定义房间（密码保护、人数上限、房主自动继任），并内置轻量不挡视野的聊天 HUD。
- **精准传送与旁观模式**：支持精确传送，以及随时切入、自由切换目标的实时旁观模式。
- **灵活开服与 Web 监控**：既可在游戏内一键启动内嵌服务端，也提供基于 .NET 10 与 Docker 的独立服务端，自带 React Web 实时监控面板与 `/api/v1` 观测接口。

## 快速开始

### 玩家使用

- [Windows（BepInEx）安装教程](https://zonakkis.github.io/GOILauncher.Multiplayer/guide/windows)
- [Android（MGC Modpack）安装教程](https://zonakkis.github.io/GOILauncher.Multiplayer/guide/android)

### 自建独立服务器

仓库内置多阶段 `Dockerfile`，可直接构建并运行自带 Web 监控面板的独立服务端：

```bash
docker build -t goi-multiplayer-server .

docker run -d \
  --name goi-server \
  --restart unless-stopped \
  -p 9027:9027/udp \
  -p 9028:9028/tcp \
  -e GOI_WEB_USERNAME=admin \
  -e GOI_WEB_PASSWORD=请替换为强密码 \
  goi-multiplayer-server
```

启动后游戏客户端连接 `<服务器地址>:9027`（UDP），浏览器访问 `http://<服务器地址>:9028/` 即可打开 Web 监控面板。完整的环境变量、直接运行方式与 `/api/v1` 接口说明见 [独立服务端部署](https://zonakkis.github.io/GOILauncher.Multiplayer/server/dedicated-server) 与 [Web 监控面板与 API](https://zonakkis.github.io/GOILauncher.Multiplayer/server/web-ui)。

## 项目结构

| 目录 | 说明 |
| --- | --- |
| `src/Core` | 协议模型、数据包序列化、LiteNetLib 传输封装与公共工具 |
| `src/Client` | 客户端联机业务与状态/皮肤/出罐同步逻辑 |
| `src/Server` | 可复用的服务端核心库（房间、状态转发与只读观测服务） |
| `src/Unity` | Unity 运行时适配层、玩家实体管理、传送、旁观与 UI 门面 |
| `src/FluentUGUI` | 内置声明式 Unity UGUI 框架（Desktop 与 Android 共用） |
| `src/Desktop` | Windows 端 BepInEx 5.x 插件与桌面联机界面 |
| `src/Android` | Android 端 MGC Modpack 插件与移动端联机界面 |
| `src/DedicatedServer` | .NET 10 独立服务端与同源托管的 React Web 监控前端 |
| `tests/Multiplayer.Tests` | 核心协议、房间系统、服务端观测与 Unity 逻辑单元测试 |
| `docs` | VitePress 在线文档站源码 |

## 从源码构建

项目统一通过 PowerShell 脚本 `scripts/build.ps1` 执行构建与测试（需要 .NET 10 SDK；构建 `DedicatedServer` 的 Web UI 时需要 Node.js 与 pnpm）：

```powershell
# 构建整个解决方案
.\scripts\build.ps1 -Configuration Debug

# 构建并运行全部单元测试（依赖已还原时可加 -SkipRestore 加速）
.\scripts\build.ps1 -Configuration Debug -SkipRestore -RunTests

# 仅构建独立服务端（含 React Web 监控前端）
.\scripts\build.ps1 -Project DedicatedServer -Configuration Release
```

## 鸣谢

特别感谢以下开源项目：

- [Autofac](https://github.com/autofac/Autofac) - 依赖注入库
- [NLog](https://github.com/NLog/NLog) - 兼容性极好的日志库
- [LiteNetLib](https://github.com/RevenantX/LiteNetLib) - 轻量可靠的 UDP 库
- [Oxide.GettingOverItMP](https://github.com/Skippeh/Oxide.GettingOverItMP) - 经典 GOI 联机 MOD，部分功能参考了该项目
- [BepInEx](https://github.com/BepInEx/BepInEx) - 桌面端Mod框架
- [MGC Modpack](https://github.com/aWinHimOP/GettingOverIt-MGCModpack) - 安卓端Mod框架

## 开源协议

本项目基于 [MIT License](LICENSE) 开源。
