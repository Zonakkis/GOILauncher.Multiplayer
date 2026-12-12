# Unity 运行时参考

记录已验证的 Getting Over It Unity 运行时层级、组件行为与平台差异。宿主与 UI 生命周期见 `docs/agent/ui-facade.md`。

## 场景流转

- `Loader`：主界面场景。
- `Mian`：正式游戏场景（原名确为 `Mian`）。
- `Reward Loader` / `Reward Loader Offline`：通关后场景，显示通关时间并提供返回主界面入口。

```text
Loader -> Mian -> Reward Loader / Reward Loader Offline -> Loader
```

仅 `Mian` 视为“在游戏中”，其余场景视为“未在游戏中”。

## Player 对象层级

玩家实体对应的 Unity 根对象名为 `Player`，已确认的直接子物体与锤子链路如下：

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

`Player/handle` 是锤柄（**Hammer Handle**），与 `Player/Hub/Slider/Handle` 是不同对象，引用时需使用完整路径与原始大小写。

### Rigidbody2D 顺序

`Player` 子树共有 6 个 `Rigidbody2D`，`GetComponentsInChildren<Rigidbody2D>()` 返回顺序如下：

| 下标 | 刚体 | 相对 `Player` 根路径 |
| --- | --- | --- |
| 0 | `Player` | （根自身） |
| 1 | `Hub` | `Hub` |
| 2 | `Slider` | `Hub/Slider` |
| 3 | `Handle` | `Hub/Slider/Handle` |
| 4 | `PoleMiddle` | `Hub/Slider/Handle/PoleMiddle` |
| 5 | `Tip` | `Hub/Slider/Handle/PoleMiddle/Tip` |

其余直接子物体（`handle`、`Pot`、`dude`、`PotCollider`）不带刚体。

## PlayerPrefab

远端实例模板 `PlayerPrefab` 由 `GameManager.CreatePlayerPrefab` 克隆场景中的 `Player` 并 `SetActive(false)` 得到，场景里的本地 `Player` 保持不变。克隆上的改动：

- 移除组件：`Saviour`、`Screener`、`MipmapBias`、`PlayerControl`、`PotSounds`、`PlayerSounds`、`HammerCollisions`、所有 `Camera`、所有 `Collider2D`；
- 移除对象：`PotCollider/Sensor`；
- 所有 `Rigidbody2D` 设为 `bodyType = RigidbodyType2D.Kinematic`。

6 个 `Rigidbody2D` 全部保留，因此克隆与本地 `Player` 的 `GetComponentsInChildren<Rigidbody2D>()` 长度和顺序完全一致。`LocalPlayer.TeleportTo` 按下标逐一配对两端刚体，长度不一致会直接跳过传送。

## LocalPlayer 生命周期与 ECall 隔离

每次进入 `Mian` 都会挂载新的 `LocalPlayer`：

- `GameStartedEvent` 和 `GameRestartedEvent` 由 `GameManager.OnSceneLoaded`（以及插件在 `Mian` 中途初始化时 `GameManager.Start` 的补发）触发；游戏内重开伴随场景重载。
- 发布事件前均先调用 `RefreshGameResources()` 刷新 `GameManager.Player`。
- `PlayerManager.OnGameRestartedEvent` 先 `ReleaseLocalPlayer()` 再 `EnsureLocalPlayer()`；同一场景断线重连走 `GetComponent<LocalPlayer>()` 复用。`LocalPlayer` 内部按需缓存的 `Saviour` 和 `Rigidbody2D[]` 在组件存活期内持续有效。

纯 .NET 单元测试进程中没有 Unity 运行时，JIT 编译任何包含 Unity ECall（如 `Object.Destroy`、`GameObject.SetActive`）的方法时会抛出 `SecurityException`（空判无法拦截，单行辅助方法也可能被内联）。因此 `PlayerManager.Dispose()` 和 `MultiplayerCore.Dispose()` 中的 Unity 销毁操作需拆到独立方法（`DestroyLocalPlayer()`、`MultiplayerCore.TearDown`）并标记 `[MethodImpl(MethodImplOptions.NoInlining)]`。

## 传送

`LocalPlayer.TeleportTo(Transform target)` 先暂停物理模拟，按序搬运 6 个 `Rigidbody2D`，再通过本地 `Player` 上的 `Saviour`：

- 将 `Saviour.pc.fakeCursor` 对齐到 `Saviour.hammer` 位置；
- 清零 `Saviour.slider`、`Saviour.hinge`、`Saviour.hubJoint` 的 `JointMotor2D` 马达；

随后恢复物理模拟。不同 Unity 版本的物理开关（`Physics2D.autoSimulation` / `Physics2D.simulationMode`）由 `Unity/Helpers/Physics2DHelper` 条件编译处理。

## 光标与输入屏蔽

- `IGameManager.Cursor` 指向场景中名为 `Cursor` 的 `GameObject`（`GameObject.Find("Cursor")`），挂载有 `Rigidbody2D`。
- UI 占用鼠标时将其 `Rigidbody2D.simulated` 设为 `false`，释放时恢复为 `true`（直接禁用 `PlayerControl` 或 Harmony 跳过 `PlayerControl.FixedUpdate` 在实机上有副作用）。
- Desktop 端通过 Harmony Prefix 拦截 `SettingsManager.ToggleMenu`：联机主浮窗或聊天输入处于打开状态，或本帧刚用 Esc 关闭它们时，阻止同一帧 Esc 顺带打开游戏设置菜单。

## 状态同步与远端可见性

- `LocalPlayer` 挂在 `Player` 根上，采样缸人 5 自由度（`Player` 的 XY 与 Z 旋转、`Hub/Slider` 的 Z 旋转、以及 `Hub/Slider/Handle` 沿 `SliderJoint2D` 导轨轴线的标量伸缩）；`Handle` 相对 `Slider` 的 `localRotation` 恒为 prefab 固定值 `(0, 90, 180)`，由 `RemotePlayer` 直接保留，无需在线上传输四元数。
- `Player.position.z` 恒为 `0`，`Hub / Slider / Handle / Tip` 共用由 `PoseControl.LateUpdate` 按样条深度写入的 `Z`；`RemotePlayer` 重建位姿时只更新 XY 并保留 `Hub` 原有 Z。
- `PlayerStateSynchronizer` 挂在 `MultiplayerCore` 子对象上，在 `LateUpdate` 以 60 Hz 采样并在 `Mian` 且连接有效时发送。
- `RemotePlayer` 首包直接定位，后续在约一个 60 Hz 周期内插值；`LateUpdate` 先更新插值再判定可见性。
- 视野裁剪由静态纯数学方法 `CameraVisibility.IsWithinView` 完成（不调用 `Camera` ECall）：按正交相机视野外扩，左、右、下外扩 `GameConstants.PlayerWidth`，上边外扩 `GameConstants.PlayerHeight`（下边按宽度计算，已有单测覆盖）。
- `RemotePlayer._isRenderersEnabled` 使用 `bool?`（初值 `null`）：克隆实例默认启用 renderer，初值若为 `false`，首次关闭渲染会被误判为状态未变而跳过。

## 出罐动画（Opening）

### 原版机制与实测数据

- 本地 `PlayerControl` 通过 `GetComponentInChildren<PoseControl>()` 获取姿态组件（子路径未写死）。
- Windows Original-1.7、Windows Modpack-2148、Windows Original-1.86 与 Android Original-1.9.2 的 `PlayOpeningAnimation` 均启用 `"Animation"` 层、触发 `"WakeUp"` Trigger，并令 `potAnim` 播放 `"Rattle"`。`WakeUp` 是已实测的 clip 名，具体 state 名在运行时通过 Animator 定位。
- `PoseControl` 在 Windows 上于 `Awake` 初始化、在 Android 上于 `Start` 初始化（会将 `handBlend` 置 `1`）；Android 端若在实例激活当帧写入手部混合，会被随后的 `Start` 覆盖。
- `PoseControl.anim` 在 `LateUpdate` 额外手动调用 `Update(Time.deltaTime)`，推进速度为常规游戏时间的 2 倍（`Animator.speed` 仍为 `1`）；`potAnim` 无此额外推进。实测 `WakeUp` 长度 `13.2167s`、`enabled = true`、`updateMode = Normal`，2.058 游戏秒内推进 4.117002 片段秒（倍率约 2.0005）；`"Animation"` 层索引按名称查询。
- `blendAmt`（层权重）与 `handBlend`（手部权重）均为混合权重，`blendAmt <= 0` 时出罐混合结束。剩余游戏秒数按 `max(0, length * (1 - normalizedTime) / 2)` 计算。

### 远端续播实现

- 远端只做视觉初始化与续播，不调用含输入锁定和 Modpack FastStart 逻辑的原版 `PlayOpeningAnimation`。
- 实例激活前禁用两个 Animator 的动画事件（避免触发 `EnableHammer` 或音效），并将裁剪模式设为 `AlwaysAnimate`。
- 激活后延后一帧再写入进度（避开 Android `PoseControl.Start` 覆盖），等待帧内扣减本地剩余秒数，不做网络延迟补偿。
- 通过 Animator current/next clip 与实际 state 的 `fullPathHash` 定位；人物按 2 倍速换算，罐子 `Rattle` 按 1 倍正常时间定位。
- 归还实例池时取消待应用协程，并分别清理人物与罐子的动画状态。
- 编译动画相关 API 需引用对应目标平台的 `UnityEngine.AnimationModule.dll`。

## 皮肤（Pot 与 Body）

### 罐子皮肤（`Player/Pot/Mesh`）

罐子外观位于 `Player/Pot/Mesh` 的 `MeshRenderer` 材质上，由贴图（`mainTexture`）与金度（`0` 黑罐 ~ `1` 金罐）组成：

- 直接读取材质的 `mainTexture`（`Texture2D`），适配各类替换主贴图的皮肤 Mod，不读任何 Mod 配置或 `PlayerPrefs`。
- 读本地用 `sharedMaterial`（避免触发材质实例化破坏皮肤 Mod 持有的引用），写远端用 `material`（保证各远端实例材质独立）。
- `Object.Instantiate` 不深拷贝 Material，模板和池化复用的实例可能带着本地或上一位玩家的贴图，实例出现时均经 `RemotePlayerInstanceCreatedEvent` 重绘。
- Unity 2017.x 没有 `Texture.isReadable`，对每张贴图试一次 `ImageConversion.EncodeToPNG` 并按对象缓存结果；原版贴图在 CPU 侧不可读，编码失败即为未装自定义皮肤。
- 内嵌原版底图为 `src/Unity/Resources/VanillaPot.png`（带 `_Goldness` shader 的 PC 与 MGC 直接赋给 `_MainTex`；原版 Android 的 `ProceduralMaterial` 走程序化生成，仅非程序化材质兜底）。

### 金度的跨平台处理（`SkinMaterial`）

线上 `SkinState.Goldness` 为平台中立的 `0–1` float。`SkinMaterial` 按材质能力分发：优先检查 `material.HasProperty("_Goldness")`，不存在再走 `#if ANDROID` 的 `ProceduralMaterial` 分支：

- **PC**：普通 `Material`，浮点属性 `_Goldness`（`GameConstants.GoldnessProperty`），通过 `GetFloat` / `SetFloat` 读写，贴图与金度独立可叠加。
- **Android MGC（`MGC.Services.GoldPotFix`）**：`SettingsManager.potMat` 的 C# 类型仍是 `ProceduralMaterial`，但 `GoldPotFix` 开局加载 `potblend.unity3d` 后会原地把它的 shader 改为 `Custom/PotBlend` 并拷贝配套属性（`_MainTex` = `CastIron_Base_Color`、`_MainTexGold`、`_MetalSmoothness`、`_Normal`、`_NormalGold`、`_Metallic`、`_Glossiness`、`_Goldness`）。
  - 判断顺序需先判 `HasProperty("_Goldness")` 再判 `as ProceduralMaterial`，避免误走 Substance 分支。
  - `Custom/PotBlend` 会按 `_Goldness` 把 `_MainTex` 混向 `_MainTexGold`，Android 侧贴自定义皮肤时将 `_Goldness` 置 `0`，避免本地金罐残留或对端传来的 `Goldness` 盖掉自定义贴图。
  - `GoldPotFix.Watch()` 是异步协程，可能晚于首次远端实例化才完成升级：`SkinSynchronizer` 在 Android 侧检测到本地 `potMat` 尚无 `_Goldness` 时启动短观察协程，升级完成后补读本地罐子，并通过 `SkinMaterial.SyncShaderIfUpgraded` 同步远端实例材质再重绘。
  - `LocalSkinReader` 在 Android 侧将 `Custom/PotBlend` 上名为 `CastIron_Base_Color` 的 `_MainTex` 识别为 MGC 内置底图（按原版宣告），避免可读的 bundle 贴图被当成自定义皮肤上传。
- **Android 原版（及缺少 `potblend.unity3d` 的 MGC）**：Substance `ProceduralMaterial`（`CastIron_Gold`，无 `_Goldness` 属性），程序化输入名为 `Goldness`（`GameConstants.GoldnessProceduralInput`，无下划线），通过 `GetProceduralFloat` / `SetProceduralFloat` 与异步 `RebuildTextures()` 生效；金色烘入生成贴图，与自定义皮肤互斥。
  - `RebuildTextures()` 只重写输出贴图（`basecolor` / `normal` / `metallic`）像素，不会把 `generated[0]` 重新绑回 `_MainTex`。若 `_MainTex` 仍指向静态贴图（如 `VanillaPot.png`），金罐不会显示。因此无自定义皮肤时需先把 `_MainTex` 指回 `generated[0]` 再设金度并调用 `RebuildTextures()`；有自定义皮肤时直接替换贴图即可。
  - 远端副本的生成贴图是独立 `(Clone)` 对象，异步重烘不影响本地玩家，也不阻塞主线程。

### 人物身体皮肤（`Player/dude/Body`）

- 路径 `dude/Body` 挂载 `SkinnedMeshRenderer`，复用 `GetComponent<Renderer>()` 与 `.material` / `.sharedMaterial` / `.mainTexture` 读写路径。
- 身体材质在各平台均无金度属性（读返回 `0`，写为空操作），内嵌原版底图为 `src/Unity/Resources/VanillaDiogenes.png`。
- 槽位表与路径映射定义在 `SkinConstants.Slots`（`PotSlot = 0`、`BodySlot = 1`）与 `GameConstants.SkinMeshPath(slot)`，扩展新部位只需补充槽位、路径映射和原版贴图。

## 换房时的运行时行为

- 房间成员资格绑定连接而非场景，退出关卡、通关或重开均不退房、不转移房主。
- 成功换房时客户端先替换名单，经 `RoomMembershipChangedEvent` 清理旧房远端实例与皮肤，再由 `PlayerRosterReceivedEvent` 创建新房远端实例；`PlayerManager` 保留本地 `Player` 及其索引，不移动本地刚体、不重载场景、不重新采集本地皮肤。

## 跨版本兼容与公开化 `Assembly-CSharp.dll`

- **Windows 单包双版本兼容（1.7 / 1.86）**：Windows 侧统一编译为 `netstandard2.0` 并引用 `GettingOverIt.GameLibs 1.7.0-r.1`，同一份插件同时兼容 Windows 1.7（Unity 2019 / `netstandard 2.0`）与 Windows 1.86（Unity 6 / `netstandard 2.1`）。
  - 不要在通吃构建里直接调用 Unity 6 新增 API（如 `Object.GetEntityId`、`Rigidbody2D.linearVelocity`、`FindAnyObjectByType` / `FindObjectsByType`），否则在 1.7 会触发 `MissingMethodException`。
  - `InputField.onEndEdit` 的返回值类型在 1.7 为 `InputField.SubmitEvent`、在 1.86 改为 `InputField.EndEditEvent`，直接调用 getter 会产生 IL 签名不匹配并在 1.86 抛 `MissingMethodException`；`FluentUGUI` 的 `TextInputNode` 通过缓存的 `PropertyInfo` 按共同基类 `UnityEvent<string>` 订阅，不得改回直接调用 `input.onEndEdit`。
- **公开化私有成员**：`GettingOverIt.GameLibs` 与 `GettingOverIt.GameLibs.Android` 均已通过 `BepInEx.AssemblyPublicizer` 公开化 `Assembly-CSharp.dll`，且 `Unity.csproj` 与 `Desktop.csproj` 均开启 `AllowUnsafeBlocks`。
  - 对应平台所有已支持版本中名称与类型一致的私有字段（如 `PlayerControl` 内部字段、`PoseControl.animating`、Android `CameraControl.vel`）直接访问即可，无需反射。
  - 仅存在于特定派生或新版本的字段（如仅 Android MGC 存在的 `CameraControl.Velocity`，或仅 1.86 新增的物理恢复字段）必须保留防御性反射，字段不存在时安全跳过。
