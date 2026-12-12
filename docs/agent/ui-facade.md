# UI 门面与宿主指南

## 入口与边界

UI 宿主通过四个入口访问联机核心与游戏运行时：

- `MultiplayerCore`：联机模块根，负责创建与销毁整张对象图。
- `IMultiplayerClient`：客户端联机业务门面。
- `IMultiplayerServer`：内嵌服务端门面（仅需要内嵌服的宿主使用）。
- `IGameManager`：暴露场景状态（`IsInGame`）与游戏对象引用（`Player`、`PlayerPrefab`、`Cursor`），每次需要时现读 `_core?.GameManager`，不跨加载周期缓存。

约束：

- UI 不直接依赖内部服务（如 `IPlayerService`、`IPlayerManager`、`IChatService`、`IEventBus`），也不订阅底层 EventBus；需要通知 UI 的状态变化由门面以 `Action` / `Action<T>` 事件转发。
- 新增联机业务能力扩展到 `IMultiplayerClient` / `IMultiplayerServer`，新增游戏引用扩展到 `IGameManager`；门面属性直接透传读取底层服务，不另行缓存。

## `MultiplayerCore` 生命周期

`MultiplayerCore` 只有已加载与已销毁两种状态，启用与停用对应整个实例的创建与销毁。

- **加载**：`MultiplayerCore.Initialize(configure)` 创建 `DontDestroyOnLoad` 的 `_core` GameObject、构建 Autofac 容器并激活 Unity 适配层与 `IStartable` 模块，成功后赋值 `MultiplayerCore.Current` 并返回实例。任一步失败立即销毁 `_core`、释放容器，将异常存入 `MultiplayerCore.LastInitializeException` 并返回 `null`。
- **销毁**：`Dispose()` 按以下顺序执行：
  1. 将 `_container`、`Current` 置 `null`，三个门面属性立刻返回 `null`（判据为 `_container`，因 `MonoBehaviour` 在 `Destroy` 后托管引用仍非 null 且接口 `== null` 不走 Unity 假 null）。
  2. 调用标注 `[MethodImpl(MethodImplOptions.NoInlining)]` 的 `TearDown`（隔离 Unity ECall，见 `docs/agent/game-runtime.md`）：先 `_core.SetActive(false)` 阻断本帧 `Update` / `Poll` 继续收包建实例。
  3. 依次 `Disconnect()` → `Stop()` → `PlayerManager.Dispose()`（退订、清理远端实例并销毁场景 `Player` 上的 `LocalPlayer`）。
  4. `Object.Destroy(_core)` 一并带走 `GameManager`、`MultiplayerClient`、`MultiplayerServer` 及各同步器（`GameManager.OnDestroy` 退订 `SceneManager.sceneLoaded` 并销毁 `PlayerPrefab`）。
  5. `container.Dispose()` 释放 `ClientService`、`ServerService` 及底层 `NetManager`。
- **日志 Target 所有权**：宿主创建的 NLog `Target`（Desktop 的 `BepInExTarget`、Android 的 `MgcLogTarget`）以 `ExternallyOwned()` 注册进容器，不随容器释放，防止二次 `Initialize` 按名复用已销毁的 Target 导致日志静默。
- **局内重新加载**：在 `Mian` 内重新 `Initialize` 时，新建的 `GameManager.Start` 检测到 `IsInGame && Player == null` 会补做资源获取、重建 `PlayerPrefab` 并补发 `GameStartedEvent`。
- **UI 绑定生命周期**：UI 不进 Autofac 容器，各组件通过成对的 `Bind` / `Unbind` 接入与解绑门面；宿主在调用 `Dispose()` 之前先完成 `Unbind()`。

## 门面事件

`MultiplayerClient` 将下层 `IClientEventBus` 事件裁剪后以 `Action` / `Action<T>` 转发给 UI：

| 门面事件 | 转发自 | 说明 |
| --- | --- | --- |
| `Connected` | `Core.Event.ServerConnectedEvent` | 触发时 `IsConnected` 已为 `true` |
| `Disconnected(reason)` | `Core.Event.ServerDisconnectedEvent` | 主动断开、连接失败与掉线统一走此事件 |
| `ChatMessageReceived(message)` | `Client.Events.ChatMessageEvent` | 附带消息本体，可增量处理也可重读 `ChatMessages` |
| `PlayerListUpdated` | `Client.Events.PlayerListUpdatedEvent` | 无参数，触发后重读 `Players` |
| `RoomListUpdated` | `Client.Events.RoomListUpdatedEvent` | 无参数，触发后重读 `Rooms` |
| `CurrentRoomChanged` | `Client.Events.CurrentRoomChangedEvent` | 涵盖换房、属性变更与房主继任 |
| `RoomOperationCompleted(result)` | `Client.Events.RoomOperationCompletedEvent` | 房间命令回执 |
| `ChatHistoryReset` | `Client.Events.ChatHistoryResetEvent` | 通知清空聊天显示并重读 `ChatMessages` |

## 房间接口

房间查询与命令全部位于 `IMultiplayerClient`：`Rooms`、`CurrentRoom`、`IsRoomOperationPending`，以及 `RefreshRooms` / `CreateRoom` / `JoinRoom` / `LeaveRoom` / `UpdateRoom`；`IMultiplayerServer` 不承载房主操作。

- 首份权威房间快照到达前 `CurrentRoom` 为 `null`（`IsConnected` 仅反映传输连接）。
- 密码修改支持 `RoomPasswordChange`（`Keep` / `Set` / `Remove`），`RoomInfo` 只暴露 `HasPassword`。
- 房间 ID 仅作为命令参数使用，游戏内 UI 不向玩家展示。

## `PlayerView` 与传送

`GOILauncher.Multiplayer.Unity.Player.PlayerView` 仅持有 `Id` 以及 `IPlayerService`、`IPlayerManager` 引用，所有属性现读不缓存，可在列表行中跨帧复用。

- 客户端派生显示值放在 `PlayerView`，操作命令放在门面，不污染协议模型 `PlayerInfo`。
- `Distance` 为 `null` 表示当前无远端实例（未入关卡、旁观中、实例池满、首包未到或本地玩家自身）；`CanTeleport` 在旁观期间返回 `false`，`CanSpectate` / `IsSpectatingTarget` 读透 `ISpectatorService`。
- 传送链路：`IMultiplayerClient.TeleportTo(playerId)` → `MultiplayerClient` → `LocalPlayer.TeleportTo(Transform)`。
- 旁观链路：`IMultiplayerClient` 暴露 `IsSpectating`、`SpectatingPlayerId`、`SpectateStateChanged`、`StartSpectating(playerId)`、`StopSpectating()`、`SwitchSpectateTarget(direction)`，由 `SpectatorManager`（纯 C# 状态机）与 `SpectatorController`（冻结/恢复本地 `LocalPlayer` 与跨平台相机接管）承接。Desktop 与 Android 均在屏幕底部居中展示 `SpectatorHudOverlay`。

## 宿主实现

### Desktop（`src/Desktop`，BepInEx + FluentUGUI）

- `Plugin` 唯一持有 `MultiplayerCore`；启动时按配置决定是否自动 `Load()`，加载失败或卸载时通过 `SyncLoadedState()` 回写开关状态。**Unity 6 + BepInEx 5 约束**：默认 BepInEx 5 入口在 `Application..cctor` 期间执行 `Plugin.Awake()`，此时引擎 `Start()` 队列尚未就绪，调用 `AddComponent` 添加任何带 `Start()` 的 `MonoBehaviour`（如 `GameManager`、UGUI 组件）会触发原生崩溃；因此 `Plugin` 自身不得定义 `Start()`，且首次自动 `Load()` 通过 `_pendingInitialLoad` 延后到首帧 `Update()` 执行（不在 `Awake()` 提前覆写 `Enabled` 配置）。
- 界面基于仓库内 `FluentUGUI`（`UiRoot` + `Signal<T>` / `ReactiveList<T>`），由三组浮层组成：主浮窗 `MultiplayerOverlay`（F2 开关，不受联机是否加载限制）、聊天 HUD `ChatHudOverlay`（随联机加载显隐）、玩家列表 `PlayerListOverlay`（按住 Tab 展示，10 Hz 原地更新行内距离信号，按住 Tab + Space 解锁鼠标点击传送）。
- `Plugin.ApplyCursorState` 统一管理解锁系统光标（在 `LateUpdate` 兜底）与屏蔽游戏 `Cursor` 刚体；输入框聚焦或模态弹窗打开/同帧关闭时拦截游戏快捷键，Esc 通过 Harmony Prefix 拦截 `SettingsManager.ToggleMenu`。
- 配置由宿主层的 `Desktop/Config/MultiplayerSettings`（BepInEx `ConfigFile` 的 `Multiplayer` 节）独立管理，核心层不感知。设置页仅负责常规项（联机开关、隐藏服务端页签、界面主题），客户端页与服务端页的输入自动保存；端口校验、默认值与具体配置项以代码为准。

### Android（`src/Android`，MGC Modpack + FluentUGUI）

- `MultiplayerMod`（继承 `MGC.ModSystem.ModBase`，`HotReload => true`）唯一持有 `MultiplayerCore`，向 MGC 动作面板注册联机入口，并提供使用 MGC 原生 `UIControls` 的 `ModSettingsView`。
- 联机浮窗 `MultiplayerPanel` 与聊天 HUD `ChatHudOverlay` 基于 `FluentUGUI`，实时将 MGC `ThemeManager` 主题色板映射为 `UiTheme` 支持热切换；`ChatHudOverlay` 禁用 `GraphicRaycaster`（`AddGraphicRaycaster = false`）以保证触控穿透。
- **切场景接管 `MultiplayerCore`**：MGC 的 `ModManager` 不是 `DontDestroyOnLoad`，切场景时旧实例只触发 `UnregisterEvents()` 而不触发 `OnUnload()`，新场景会重建新的 `MultiplayerMod`。因此：
  - `MultiplayerPanel` 与 `ChatHudOverlay` 创建 `UiRoot` 时均设 `DontDestroyOnLoad = false`；
  - `UnregisterEvents()` 只销毁并解绑旧场景的 UI，不销毁常驻的 `MultiplayerCore`；
  - 新实例在 `OnLoad()` 中优先检查并接管存活的 `MultiplayerCore.Current`，仅当用户卸载 Mod 触发 `OnUnload()` 时才 `Dispose()` 核心实例；
  - 初始化失败时读取 `MultiplayerCore.LastInitializeException` 在 `ModSettingsView` 与 Toast 中展示错误摘要与堆栈。
- 配置由宿主层的 `Android/Config/MultiplayerSettings`（MGC `ConfigService`）管理，连接页与服务端页的输入自动保存，端口校验与归一化规则与 Desktop 一致；具体配置项与页面结构以代码为准。
