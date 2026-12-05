# UI Facade & Host Guidelines

本文定义联机核心与 UI 宿主（当前包括 `Desktop` 与 `Android`）之间的接口边界、`MultiplayerCore` 生命周期、宿主配置约定与各宿主运行时要点。

## Entry Points & Rules

UI 宿主仅通过四个入口访问联机业务与游戏运行时：

- `MultiplayerCore` — 联机模块根，负责创建与销毁整张对象图；
- `IMultiplayerClient` — 客户端联机业务门面；
- `IMultiplayerServer` — 内嵌服务端联机业务门面（仅需要内嵌服的宿主使用）；
- `IGameManager` — 场景状态（`IsInGame`）与游戏对象引用（`Player`、`PlayerPrefab`、`Cursor`），不提供联机业务。

核心约束：
1. **UI 不直接依赖内部服务**（如 `IPlayerService`、`IPlayerManager`、`IChatService`、`IEventBus`）。
2. **不新开服务根接口**：新增业务能力挂到 `IMultiplayerClient` / `IMultiplayerServer`，新增游戏引用挂到 `IGameManager`。只要门面属性读透（read-through）不缓存，与单一数据源原则完全兼容。
3. **UI 不订阅下层 EventBus**：所有需要通知 UI 的变化由门面以 `Action` / `Action<T>` 事件转发。
4. **`PlayerView` 与各宿主的 `MultiplayerSettings` 不是新的业务根接口**：前者是读透权威来源的只读视图，后者完全归宿主层管理，core 不感知它。

## MultiplayerCore Lifecycle（加载与销毁）

联机模块只有两种状态：**已加载**（对象图活着）或 **已销毁**（为 `null`），**不存在“已加载但停用”的中间态**，因此核心层没有 `IsMultiplayerEnabled` 守卫。

- **加载**：`MultiplayerCore.Initialize(configure)` 创建 `DontDestroyOnLoad` 的 `_core` GameObject、构建 Autofac 容器、解析并激活 Unity 适配层与 `IStartable` 模块，成功后设置静态 `MultiplayerCore.Current` 并返回实例。任一步失败立即回滚（销毁 `_core`、释放容器）、将异常记录在 `MultiplayerCore.LastInitializeException` 并返回 `null`。
- **销毁**：`Dispose()` 按严格顺序执行（改顺序前务必核对）：
  1. 立即将 `_container`、`Current` 置 `null`——此时三个门面属性立刻返回 `null`（判据必须是 `_container`，因为 MonoBehaviour 在 `Destroy` 后托管引用仍非 null 且接口 `== null` 不走 Unity 假 null）。
  2. 调用标注 `[MethodImpl(MethodImplOptions.NoInlining)]` 的 `TearDown`（隔离 Unity ECall 以免纯 .NET 测试 JIT 报错）：先 `_core.SetActive(false)` 阻断本帧 `Update`/`Poll` 继续收包建实例。
  3. 依次 `Disconnect()` → `Stop()` → `PlayerManager.Dispose()`（退订 + 清理远端实例 + 销毁场景 `Player` 上的 `LocalPlayer`）。
  4. `Object.Destroy(_core)` 一次带走 `GameManager`、`MultiplayerClient`、`MultiplayerServer` 及各同步器（`GameManager.OnDestroy` 退订 `SceneManager.sceneLoaded` 并销毁 `PlayerPrefab`）。
  5. `container.Dispose()` 释放 `ClientService` / `ServerService` 与底层 `NetManager`。
- **日志 Target 所有权**：宿主创建的 NLog `Target`（Desktop 的 `BepInExTarget`、Android 的 `MgcLogTarget`）以 `ExternallyOwned()` 注册进容器，不随容器销毁，防止下一轮 `Initialize` 按名复用已销毁的 target 导致日志静默。
- **二次加载自愈**：在 `Mian` 内重新 `Initialize` 时，新建的 `GameManager.Start` 会触发 `if (IsInGame && Player == null)` 补做，重新获取 `Player`、重建 `PlayerPrefab` 并补发 `GameStartedEvent`。
- **UI 不进 Autofac 容器**：UI 与联机模块的生命周期独立（Desktop UI 跨加载/卸载常驻进程；Android UI 随场景重建但复用常驻 Core）。各 UI 组件通过成对的 `Bind(门面)` / `Unbind()` 接入与解绑，宿主必须在调用 `Dispose()` **之前**先完成 `Unbind()`。

## IGameManager

`IGameManager` 仅暴露 `IsInGame`、`Player`、`PlayerPrefab`、`Cursor`。宿主每次需要时现读 `_core?.GameManager`，禁止跨加载周期缓存。桌面端通过 `IGameManager.Cursor` 的 `Rigidbody2D.simulated` 控制输入屏蔽（细节见 `game-runtime.md` 的 Cursor 一节）。

## Facade Events

`MultiplayerClient` 将下层 `IClientEventBus` 事件裁剪并转发给 UI（统一用 `Action` / `Action<T>`）：

| 门面事件 | 转发自 | 说明 |
| --- | --- | --- |
| `Connected` | `Core.Event.ServerConnectedEvent` | 触发时 `IsConnected` 已为 `true` |
| `Disconnected(reason)` | `Core.Event.ServerDisconnectedEvent` | 主动断开/失败/掉线统一走此事件 |
| `ChatMessageReceived(message)` | `Client.Events.ChatMessageEvent` | 带消息本体：既可忽略参数全量重读 `ChatMessages`，也可按 `Type` 增量过滤 |
| `PlayerListUpdated` | `Client.Events.PlayerListUpdatedEvent` | 无参数，触发后重读 `Players` |
| `RoomListUpdated` | `Client.Events.RoomListUpdatedEvent` | 无参数，触发后重读 `Rooms` |
| `CurrentRoomChanged` | `Client.Events.CurrentRoomChangedEvent` | 含换房、属性变化与房主继任 |
| `RoomOperationCompleted(result)` | `Client.Events.RoomOperationCompletedEvent` | 房间命令回执 |
| `ChatHistoryReset` | `Client.Events.ChatHistoryResetEvent` | 通知清空聊天显示并重读 `ChatMessages` |

## Rooms on the Facade

房间能力全部位于 `IMultiplayerClient`：`Rooms`、`CurrentRoom`、`IsRoomOperationPending`，以及 `RefreshRooms` / `CreateRoom` / `JoinRoom` / `LeaveRoom` / `UpdateRoom`。`IMultiplayerServer` 不承载房主操作。

- `CurrentRoom` 在首份权威房间快照到达前为 `null`；`IsConnected` 仅代表传输连接。
- 密码编辑支持 `RoomPasswordChange`（`Keep` / `Set` / `Remove`），`RoomInfo` 只暴露 `HasPassword`。
- 房间 ID 仅用于命令参数，游戏内 UI 不向玩家展示房间 ID。

## PlayerView & Teleport

`GOILauncher.Multiplayer.Unity.Player.PlayerView` 只保存 `Id` 与两个权威引用（`IPlayerService`、`IPlayerManager`），所有属性现读不缓存，可在列表行中跨帧复用。

- **派生显示值放 `PlayerView`，命令放门面**：避免门面随显示列膨胀，也不污染协议模型 `PlayerInfo`。
- `Distance` 为 `null` 表示无远端实例（未入关卡、实例池满、首包未到或本地玩家自身），同时直接作为“能否传送”的判据，无需额外 `CanTeleportTo`。
- 传送链路：`IMultiplayerClient.TeleportTo(playerId)` → `MultiplayerClient` → `LocalPlayer.TeleportTo(Transform)`。纯视图行组件只发出 `TeleportRequested(playerId)`，由持有门面的外层绑定到 `TeleportTo`。

## Host Implementations

### Desktop Host（`src/Desktop`，BepInEx + FluentUGUI）

- **唯一持有 `MultiplayerCore` 的类**：`Plugin`。启动时按 `MultiplayerSettings.Enabled` 决定是否自动 `Load()`；加载失败或卸载时均通过 `SyncLoadedState()` 将实际状态回写 `Enabled`。
- **UI 框架**：使用仓库内声明式 Unity UI 库 `FluentUGUI`（`UiRoot` + `Signal<T>` / `ReactiveList<T>`）。
- **浮层组成**：
  - `MultiplayerOverlay`（F2 开关，不受联机加没加载限制，含左侧导航栏、客户端页 / 服务端页 / 设置页、内嵌模态 `RoomDialogOverlay` 与底部 Toast）；
  - `ChatHudOverlay`（随联机加载显隐）；
  - `PlayerListOverlay`（按住 Tab 展示当前房间、房主与玩家表；距离以 10 Hz 原地更新行信号不重建行对象；按住 **Tab + Space** 解锁鼠标点击传送按钮）。
- **光标与快捷键隔离**：`Plugin.ApplyCursorState` 统一管理解锁系统光标（并在 `LateUpdate` 兜底）与屏蔽游戏 `Cursor` 刚体；触发条件为 `MultiplayerOverlay.IsVisible`、Tab + Space、或聊天激活模式。文本输入框聚焦或模态弹窗打开/刚关闭同帧时拦截游戏快捷键；Esc 经 Harmony Prefix 拦截 `SettingsManager.ToggleMenu` 避免顺带打开游戏设置菜单。
- **配置（`Desktop/Config/MultiplayerSettings`，BepInEx `ConfigFile` 的 `Multiplayer` 节）**：
  - 共 7 项：`Enabled`（bool，默认 `true`，实际加载状态的持久化镜像）、`HideServerPage`（bool，默认 `true`，仅隐藏左侧服务端导航项，不影响内嵌服加载）、`Theme`（`UiThemeMode`：`Light` / `Dark`，默认 `Light`）、`PlayerName`（默认空，允许为空并在连接时拦截）、`ClientHost`（默认 `127.0.0.1`，清空即回默认）、`ClientPort`（默认 `9027`）、`ServerPort`（默认 `9027`）。
  - 后四项为输入框默认值，设置页是唯一写入方，客户端/服务端页临时修改不回写；端口合法范围 `1–65535`，越界设值抛 `ArgumentOutOfRangeException`，配置文件手改越界读回默认值。

### Android Host（`src/Android`，MGC Modpack + FluentUGUI）

- **唯一持有 `MultiplayerCore` 的类**：`MultiplayerMod`（继承 `MGC.ModSystem.ModBase`，`HotReload => true`），通过 MGC 动作面板注册“联机面板”入口与 Mod 设置页 `ModSettingsView`（使用 MGC 原生 `UIControls` 与设置页保持一致）。
- **UI 框架与浮层组成**：独立联机浮窗（`MultiplayerPanel`）与左下角聊天 HUD（`ChatHudOverlay`）使用仓库内 `FluentUGUI` 构建，实时将 MGC `ThemeManager` 主题色板映射为 `UiTheme` 推入主题信号实现热切换；`MultiplayerPanel` 同时绑定 `IMultiplayerClient` 与 `IMultiplayerServer`，包含 6 个左侧导航页签：`连接服务器`、`建立服务器`（受 `HideServerPage` 控制显隐）、`房间列表`、`玩家列表`、`房间聊天`、`设置`（仅含“常规 → 隐藏服务端”开关）。`ChatHudOverlay` 禁用 `GraphicRaycaster`（`AddGraphicRaycaster = false`）以保证触控完全穿透。
- **切场景接管 `MultiplayerCore`（关键约束）**：MGC 的 `ModManager` 不是 `DontDestroyOnLoad`，切场景时旧实例只触发 `UnregisterEvents()` 而不触发 `OnUnload()`，随后新场景会重建新的 `MultiplayerMod` 实例。因此：
  - `MultiplayerPanel` 与 `ChatHudOverlay` 创建 `UiRoot` 时均设 `DontDestroyOnLoad = false`；
  - `UnregisterEvents()` **只销毁并解绑旧场景的 UI**（`_chatHud.Dispose()` / `_panel.Dispose()`），**不销毁常驻的 `MultiplayerCore`**；
  - 新实例的 `OnLoad()` 优先检查并接管存活的 `MultiplayerCore.Current`，保持联机不断线；仅当用户真正关闭 Mod 触发 `OnUnload()` 时才 `Dispose()` 核心实例；
  - 初始化失败时读取 `MultiplayerCore.LastInitializeException` 在 `ModSettingsView` 与 Toast 中展示错误摘要与堆栈。
- **配置（`Android/Config/MultiplayerSettings`，MGC `ConfigService`）**：
  - 共 5 项：`PlayerName`（默认空）、`ClientHost`（默认 `127.0.0.1`）、`ClientPort`（默认 `9027`）、`ServerPort`（默认 `9027`）、`HideServerPage`（bool，默认 `true`，仅隐藏左侧「建立服务器」导航项，不影响内嵌服加载）；连接页与服务端页的输入均自动保存，端口校验与归一化语义与 Desktop 保持一致。
