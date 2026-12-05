# Game Runtime Reference

本文记录已经确认的 Getting Over It Unity 运行时结构。只记录经过代码、实机验证或领域专家确认的事实，不根据对象名称推测职责。宿主与 UI 生命周期见 `docs/agent/ui-facade.md`。

## Scene Flow

- `Loader`：主界面场景。
- `Mian`：正式游戏场景（名称确为 `Mian`，不是 `Main`）。
- `Reward Loader` / `Reward Loader Offline`：通关后场景，显示通关时间并提供返回主界面入口。

```text
Loader -> Mian -> Reward Loader / Reward Loader Offline -> Loader
```

只有 `Mian` 视为“在游戏中”；其余场景均视为“未在游戏中”。

## Player Object Hierarchy

玩家实体对应的 Unity 根对象名为 `Player`。已确认的直接子物体与锤子链路：

```text
Player
|-- handle                      (Camera, Directional Light, Mesh)
|-- Hub
|   `-- Slider
|       |-- Handle
|       |   |-- PoleMiddle
|       |   |   |-- climbinghammer_remap -> RetopoGroup1 -> Shadow
|       |   |   `-- Tip          (Sparks, Debris, Dust)
|       |   |-- GripCenterRight -> RightTarget -> GhostRightHand (inactive)
|       |   `-- GripCenterLeft  -> LeftTarget  -> GhostLeftHand  (inactive)
|       `-- Ghostpoles (inactive)  八个方向，每个下面若干 inactive 的 ghost handle
|-- Pot                         (Camera, Directional Light, Mesh -> Reflection Probe, PotSplash)
|-- dude                        (Body, Camera, Eyelashes, Directional Light, Eyes,
|                                mixamorig:Hips 整套骨架, leftCenter, rightCenter, LookTarget)
`-- PotCollider
    |-- Sensor (inactive)
    `-- Sides
```

`Player/handle` 是 **Hammer Handle**，与 `Player/Hub/Slider/Handle` 是不同对象，必须使用完整路径和准确大小写区分。

### Rigidbody2D 集合与顺序

`Player` 子树里恰好有 6 个 `Rigidbody2D`，`GetComponentsInChildren<Rigidbody2D>()` 返回顺序已实机确认：

| 下标 | 刚体 | 相对 `Player` 根路径 |
| --- | --- | --- |
| 0 | `Player` | （根自身） |
| 1 | `Hub` | `Hub` |
| 2 | `Slider` | `Hub/Slider` |
| 3 | `Handle` | `Hub/Slider/Handle` |
| 4 | `PoleMiddle` | `Hub/Slider/Handle/PoleMiddle` |
| 5 | `Tip` | `Hub/Slider/Handle/PoleMiddle/Tip` |

其余直接子物体（`handle`、`Pot`、`dude`、`PotCollider`）均不带刚体。

## Player Prefab

远端实例模板 `PlayerPrefab` 由 `GameManager.CreatePlayerPrefab` 克隆场景里的 `Player` 并 `SetActive(false)` 得到。克隆上的改写：

- 移除组件：`Saviour`、`Screener`、`MipmapBias`、`PlayerControl`、`PotSounds`、`PlayerSounds`、`HammerCollisions`、所有 `Camera`、所有 `Collider2D`；
- 移除对象：`PotCollider/Sensor`；
- 所有 `Rigidbody2D` 设为 `isKinematic = true`。

**没有任何 `Rigidbody2D` 被删除。** 因此克隆与本地 `Player` 的 `GetComponentsInChildren<Rigidbody2D>()` 长度和顺序完全一致——`LocalPlayer.TeleportTo` 依赖下标逐个配对两端刚体。若后续改动删减刚体或向本地 `Player` 添加带刚体的子物体，必须同步修改 `TeleportTo` 的配对方式，否则长度检查会让传送静默失效。

上述移除仅作用于克隆，场景中本地 `Player` 始终保留原组件（含 `Saviour`）。

## Local Player Component Lifecycle & ECall Constraints

`LocalPlayer` 组件每次进入 `Mian` 都是新建的：

- `GameStartedEvent` 和 `GameRestartedEvent` 仅由 `GameManager.OnSceneLoaded`（以及插件在 `Mian` 中途初始化时 `GameManager.Start` 的补发）发布，游戏内重开必然伴随场景重载，不存在原地重置。
- 发布前均先执行 `RefreshGameResources()`，确保 `GameManager.Player` 已指向新场景对象。
- `PlayerManager.OnGameRestartedEvent` 先 `ReleaseLocalPlayer()` 再 `EnsureLocalPlayer()` 挂载新 `LocalPlayer`。
- 因此 `LocalPlayer` 内部按需缓存的 Unity 对象（`Saviour`、`Rigidbody2D[]`）无需失效逻辑；同一场景断线重连走 `GetComponent<LocalPlayer>()` 复用分支时缓存仍然有效。

**无 Unity 运行时测试的 ECall 约束**：`PlayerManager.Dispose()` 和 `MultiplayerCore.Dispose()` 中不能出现任何 Unity ECall（如 `Object.Destroy`、`GameObject.SetActive`），**包括会被 JIT 内联进来的单行方法**——在纯 .NET 测试进程中 JIT 编译该方法就会抛 `SecurityException`（空判挡不住）。因此销毁操作必须拆到独立方法（如 `DestroyLocalPlayer()`、`MultiplayerCore.TearDown`）并显式标注 `[MethodImpl(MethodImplOptions.NoInlining)]`。

已知不对称：远端实例生命周期经由 `IPlayerInstancePool` 可在测试中 Mock；本地玩家因 `PlayerBase` 是 `MonoBehaviour` 暂无接口接缝，除非真正需要覆盖本地组件生命周期，否则不要为单条测试抽象 `PlayerBase`。

## Teleport

`LocalPlayer.TeleportTo(Transform target)` 除逐个配对搬运 6 个 `Rigidbody2D` 外，还使用本地 `Player` 上的 `Saviour`：

- 将 `Saviour.pc.fakeCursor` 对齐到 `Saviour.hammer` 位置；
- 清零 `Saviour.slider`、`Saviour.hinge`、`Saviour.hubJoint` 的 `JointMotor2D` 马达。

搬运期间暂停并恢复物理模拟。不同 Unity 版本使用 `Physics2D.autoSimulation` 或 `Physics2D.simulationMode`，统一由 `Unity/Helpers/Physics2DHelper` 条件编译处理。

## Cursor & Input Blocking

- `IGameManager.Cursor` 是场景中名为 `Cursor` 的 `GameObject`（`GameObject.Find("Cursor")`），不是 `UnityEngine.Cursor`。
- `Cursor` 带有 `Rigidbody2D`。实机验证结论：UI 占用鼠标时将其 `simulated` 设为 `false`，释放时恢复 `true` 即可可靠屏蔽与恢复游戏输入。
- 禁用 `PlayerControl` 或 Harmony 跳过 `PlayerControl.FixedUpdate` 均经实机验证存在问题，不再采用。
- Desktop 端额外通过 Harmony Prefix 拦截 `SettingsManager.ToggleMenu`：当联机主浮窗或聊天输入激活，或本帧刚用 Esc 关闭它们时，阻止同一帧 Esc 顺带打开游戏设置菜单。

## State Synchronization & Remote Visibility

- `LocalPlayer` 挂载在 `Player` 根上，采样 `Player`、`Player/Hub/Slider`、`Player/Hub/Slider/Handle` 的世界位置与世界旋转。
- 这三个对象只绕 Z 轴旋转，**世界旋转的 `X`、`Y` 恒为 0**（实机确认）。线上只传 `(z, w)`，收端补 `(0, 0, z, w)`。若未来同步绕 X/Y 轴旋转的对象，必须先修改 `UnityQuaternion` 的序列化（见 `state-synchronization.md`）。
- `PlayerStateSynchronizer` 挂载在 `MultiplayerCore` 子对象上，在 `LateUpdate` 以 60 Hz 采样，仅在 `Mian` 且连接有效时发送。
- `RemotePlayer` 首次收到状态直接定位，后续在约一个 60 Hz 周期内插值；`LateUpdate` 先更新插值再判定可见性。
- **远端可见性裁剪（`CameraVisibility.IsWithinView`）**：纯数学静态函数（不碰 `Camera` ECall，便于单元测试），按正交相机 X/Y 视野外扩一个玩家尺寸判断是否渲染——左、右、下外扩 `GameConstants.PlayerWidth`，上边外扩 `GameConstants.PlayerHeight`（下边用宽度而非高度系沿用原逻辑，测试已锁死）。
- `RemotePlayer._isRenderersEnabled` 必须为 `bool?`（初值 `null`）：克隆出的远端实例 renderer 默认启用，初值若为 `false` 会导致首次关闭渲染被误判为“状态未变”而跳过。
- 插件在 `Mian` 中途初始化时，`GameManager.Start` 会补做资源准备并发布 `GameStartedEvent`。当前阶段远端实例无碰撞、不与本地玩家交互，但不应把“禁止玩家交互”固化为永久领域假设（未来将作为房间设置开放）。

## Opening（出罐动画）

### 原版机制与实机数据

- 本地 `PlayerControl` 通过 `GetComponentInChildren<PoseControl>()` 获取姿态组件；其子路径尚未确认，不写死为 `dude`。
- 三份参考版本（Windows Original-1.7 / Modpack-2148、Android Original-1.9.2）均在 `PlayOpeningAnimation` 中启用 `"Animation"` 层、触发 `"WakeUp"` Trigger，并令 `potAnim` 播放 `"Rattle"`。`WakeUp` 为已实测 clip 名，但不据此假设 state 名。
- Windows 在 `Awake`、Android 在 `Start` 初始化 `PoseControl`（会将 `handBlend` 置 1），远端激活当帧立即写入手部混合会被 Android 的 `Start` 覆盖。
- `PoseControl.anim` 在 `LateUpdate` 额外手动调用 `Update(Time.deltaTime)`，导致其推进速度为常规游戏时间的 **2 倍**（不是修改 `Animator.speed`）；`potAnim` 无此额外推进。实机数据确认：`WakeUp` 长度 `13.2167s`，`enabled = true`、`speed = 1`、`updateMode = Normal`，`"Animation"` 层索引按名称查询不硬编码；实测 2.058 游戏秒内推进 4.117002 片段秒（倍率 ~2.0005）。
- `blendAmt`（层权重）与 `handBlend`（手部权重）均为非倒计时权重；`blendAmt <= 0` 时出罐混合结束。
- 出罐剩余游戏秒数为 `max(0, length * (1 - normalizedTime) / 2)`，不用 `PauseInput(6f)` 替代。

### 远端播放适配与约束

- 远端只做视觉初始化与续播，不调用含输入锁定和观察者 FastStart 的原版 `PlayOpeningAnimation`。
- 激活后延后一帧应用（避开 Android `PoseControl.Start` 覆盖）；等待期间仅扣减本地剩余秒数，不作网络延迟补偿。
- 通过 Animator current/next clip 与实际 state 的 `fullPathHash` 定位，不假定 Trigger 名等于 state 名。
- 远端实例未激活前即禁用两个 Animator 的动画事件（防止触发 `EnableHammer` 或音效），并设为 `AlwaysAnimate`（避免裁剪改变推进速度）；归还实例池时取消待应用协程并独立清理人物与罐子状态。
- 人物按 2 倍换算定位，罐子 `Rattle` 按 1 倍正常游戏时间定位（此映射对 Modpack FastStart 对 `potAnim` 的额外推进需在实机验收中核对）。
- 编译动画相关 API 需对应游戏平台的 `UnityEngine.AnimationModule.dll`，不可跨平台混用。

## Skin（Pot 与 Body）

### Pot Skin（`Player/Pot/Mesh`）

罐子外观位于 `Player/Pot/Mesh` 的 `MeshRenderer` 材质上，包含贴图（`mainTexture`）与金度（`0` 黑罐 ~ `1` 金罐）：

- **依赖机制而非具体 Mod**：不同皮肤 Mod 最终都替换 `mainTexture` 为 `Texture2D`，只读该贴图本身，不读任何 Mod 配置或 `PlayerPrefs`。
- **读本地用 `sharedMaterial`，写远端用 `material`**：读本地不能触发材质实例化以免破坏皮肤 Mod 引用；写远端必须独立材质避免污染其他实例。
- **`Object.Instantiate` 不深拷贝 Material**：`PlayerPrefab` 和池化复用实例可能带着本地或上一位玩家的贴图，出现时必须经 `RemotePlayerInstanceCreatedEvent` 重绘。
- **Unity 2017.x 无 `Texture.isReadable`**：只能对每张贴图试一次 `ImageConversion.EncodeToPNG` 并按对象缓存结果。游戏原版贴图在 CPU 侧不可读，编码失败即为“未装自定义皮肤”的正常分支，缓存结果避免重复报错。
- **内嵌原版基线**：`src/Unity/Resources/VanillaPot.png`（带 `_Goldness` shader 的 PC 与 MGC 直接赋给 `_MainTex`；原版 Android 的 `ProceduralMaterial` 不覆盖 `_MainTex`，仅非程序化材质时兜底）。

#### 金度的平台与运行时差异（集中于 `SkinMaterial`，按材质能力分发）

线上 `SkinState.Goldness` 为平台中立的 `0–1` float，`SkinMaterial` 优先检查 `material.HasProperty("_Goldness")`，不存在再回退到 `#if ANDROID` 的 `ProceduralMaterial`：

- **PC**：普通 `Material`，shader 浮点属性 `_Goldness`（`GameConstants.GoldnessProperty`），通过 `GetFloat`/`SetFloat` 读写；贴图与金度独立可叠加。
- **Android MGC（`MGC.Services.GoldPotFix`）**：`SettingsManager.potMat` 的 C# 类型仍是 `ProceduralMaterial`，但 `GoldPotFix` 在开局加载 `potblend.unity3d` 后**原地改写**了它的 `shader` 为 `Custom/PotBlend` 并拷贝配套属性（`_MainTex` = `CastIron_Base_Color`、`_MainTexGold`、`_MetalSmoothness`、`_Normal`、`_NormalGold`、`_Metallic`、`_Glossiness`、`_Goldness`）。
  - 因此必须先判 `HasProperty("_Goldness")` 再判 `as ProceduralMaterial`，否则会误走 Substance 分支；
  - `Custom/PotBlend` 会按 `_Goldness` 把 `_MainTex` 混向 `_MainTexGold`，Android 侧贴自定义皮肤时必须把 `_Goldness` 置 `0`，避免本地金罐残留或原版 Android 对端传来的 `Goldness` 盖掉自定义皮肤；
  - `GoldPotFix.Watch()` 是异步协程，可能晚于首次远端实例化才完成原地升级：`SkinSynchronizer` 在 Android 侧检测到本地 `potMat` 尚未有 `_Goldness` 时启动短观察协程，升级后补读本地罐子并通过 `SkinMaterial.SyncShaderIfUpgraded` 同步远端实例材质再重绘；
  - `LocalSkinReader` 在 Android 侧将 `Custom/PotBlend` 上名为 `CastIron_Base_Color` 的 `_MainTex` 识别为 MGC 内置底图（按原版宣告），避免 bundle 贴图可读时被误传成自定义皮肤。
- **Android 原版（及缺少 `potblend.unity3d` 的 MGC）**：Substance `ProceduralMaterial`（`CastIron_Gold`，无 `_Goldness` 属性），procedural input 名为 `Goldness`（`GameConstants.GoldnessProceduralInput`，**无下划线**），通过 `GetProceduralFloat`/`SetProceduralFloat` + 异步 `RebuildTextures()` 生效；金色烘入生成贴图，与自定义皮肤互斥。
- **Android Substance 关键陷阱（实机确认）**：`RebuildTextures()` 只重写输出贴图（`basecolor` / `normal` / `metallic`）像素，**不会把 `generated[0]` 重新绑回 `_MainTex`**。若 `_MainTex` 被静态贴图（如 `VanillaPot.png`）占住，金罐永不可见。因此：
  - 无自定义皮肤时，必须先把 `_MainTex` 指回 `generated[0]`，再设金度并调用 `RebuildTextures()`；
  - 有自定义皮肤时，直接压贴图即可，无需设置金度。
- 远端副本的生成贴图是独立 `(Clone)` 对象，重烘不会影响本地玩家。使用异步 `RebuildTextures()`（不阻塞主线程）。

### Body Skin（`Player/dude/Body`）

- 对应路径 `dude/Body`，挂载 `SkinnedMeshRenderer`（同样继承自 `Renderer`，复用 `GetComponent<Renderer>()` 与 `.material`/`.sharedMaterial`/`.mainTexture` 读写路径）。
- 皮肤 Mod 替换机制与罐子一致；**金度为罐子专属**，身体材质两端均无金度属性，读返回 `0`、写为空操作。
- 原版基线为内嵌的 `src/Unity/Resources/VanillaDiogenes.png`。
- 同步按槽位通用化：`SkinConstants.Slots`（`PotSlot = 0`、`BodySlot = 1`）与 `GameConstants.SkinMeshPath(slot)` 映射；新增部件只需扩展槽位表、路径映射并补内嵌原版贴图。

## Room Switch Runtime Behavior

- 房间成员资格绑定连接而非场景；退出关卡、通关、重开均不退房、不转移房主。
- 成功换房时客户端先替换名单，经 `RoomMembershipChangedEvent` 清理远端实例与皮肤，再由 `PlayerRosterReceivedEvent` 创建新房远端实例；`PlayerManager` 保留本地 `Player` 及其索引，不调用完整 `ReleaseGamePlayers`。
- 换房不移动本地刚体、不重载场景、不重新采集本地皮肤。

## Documentation Rules

- 对象名和大小写按 Unity 运行时真实名称记录；不根据名称推断职责。
- 同步对象需注明 Transform 使用世界坐标还是局部坐标。
- 记录影响 Transform、动画、物理或生命周期的组件；无关组件可省略。
