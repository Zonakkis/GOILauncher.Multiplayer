# 仓库说明

## 构建与测试

所有构建和测试统一通过 `scripts\build.ps1` 执行，不直接调用 `dotnet build` 或 `dotnet test`。

- 全量构建：`.\scripts\build.ps1 -Configuration Debug -SkipRestore`
- 构建并测试：`.\scripts\build.ps1 -Configuration Debug -SkipRestore -RunTests`
- 单项目构建测试：`.\scripts\build.ps1 -Project DedicatedServer -Configuration Debug -SkipRestore -RunTests`
- 切换 Unity 游戏 DLL 目标：`.\scripts\build.ps1 -Project Unity -GameTarget Windows -Configuration Debug -SkipRestore`

参数说明：

- `-Project`：指定 `src\` 下的项目名（`Core`、`Client`、`Server`、`Unity`、`FluentUGUI`、`Desktop`、`Android`、`DedicatedServer`），仅构建该项目及其依赖闭包；省略时构建整个解决方案。其中 `Server` 是可复用服务端库，`DedicatedServer` 是独立可执行服务端。
- `-GameTarget`：`Windows` 或 `Android`，向 MSBuild 传入 `-p:GameTarget=<value>` 以选用对应平台的游戏引用包（`GettingOverIt.GameLibs` / `GettingOverIt.GameLibs.Android`）；省略时采用各 `.csproj` 默认值。
- `-RunTests`：省略 `-Project` 时运行全部测试项目；指定 `-Project` 时，按 `ProjectReference` 传递引用图运行相关测试项目。测试项目发现规则为 `src\` 或 `tests\` 下名称以 `.Test` 或 `.Tests` 结尾的目录。无匹配测试项目、缺少结果文件或执行测试数为 0 都会导致构建失败。如提示缺少包，去掉 `-SkipRestore` 重跑。
- `-SkipWebUI`：构建 `DedicatedServer` 时默认会同时构建 React 前端到 `src\DedicatedServer\wwwroot`，其他目标默认跳过；传入此参数可对 `DedicatedServer` 也跳过前端构建。

## 文档索引

改动对应区域前先查阅以下参考文档：

| 领域 | 文档 |
| --- | --- |
| 核心领域术语与概念关系 | `CONTEXT.md` |
| Unity 场景流转、Player 层级、物理、皮肤、出罐、光标 | `docs/agent/game-runtime.md` |
| 姿态、皮肤、出罐同步协议与名单归属 | `docs/agent/state-synchronization.md` |
| 房间规则、成员代次、作用域包与保序 | `docs/agent/room-system.md` |
| UI 门面（`IMultiplayerClient`、`IMultiplayerServer`、`IGameManager`、`MultiplayerCore`）与 `Desktop` / `Android` 宿主 | `docs/agent/ui-facade.md` |
| 独立服务端 `DedicatedServer`、观测服务、`/api/v1` 与 React Web UI | `docs/agent/dedicated-server.md` |

## 开发约定

- UI 宿主（`Desktop`、`Android`）通过 `IMultiplayerClient` 与 `IMultiplayerServer` 访问联机业务，通过 `IGameManager` 读取场景状态与游戏对象引用，`MultiplayerCore` 负责 DI 容器生命周期。新增业务能力扩展现有门面，新增游戏引用扩展 `IGameManager`。
- `docs/agent/game-runtime.md` 中的 Unity 对象路径和大小写以游戏运行时实际名称为准。
