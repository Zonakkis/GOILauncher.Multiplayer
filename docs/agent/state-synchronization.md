# State Synchronization Reference

本文记录玩家姿态、皮肤、出罐动画的同步协议与名单单一数据源约定。房间作用域与成员代次规则见 `docs/agent/room-system.md`，Unity 侧对象层级与实机表现见 `docs/agent/game-runtime.md`。

## Baseline & Iteration Policy

- 当前 `PlayerState` 同步三个对象的世界位置与世界旋转，作为视觉效果与带宽之间的已验证起始基线，而非不可变更的终稿：
  - `PlayerState.PlayerPosition` / `PlayerRotation` → `Player` 根对象
  - `PlayerState.SliderPosition` / `SliderRotation` → `Player/Hub/Slider`
  - `PlayerState.HandlePosition` / `HandleRotation` → `Player/Hub/Slider/Handle`（注意：`Player/handle` 是另一独立对象）
- 采样与发送频率为 60 Hz、不可靠投递（Unreliable）。状态采集与应用应保持便于实验，避免把当前对象集合固化到无关模块。

## PlayerState Synchronization

```text
Mian LateUpdate (60 Hz)
  -> LocalPlayer 采集 PlayerState
  -> ClientPlayerStateSync 递增并附加客户端 uint Sequence
  -> C2SPlayerStatePacket (Unreliable，含当前 MembershipId)
  -> Server PlayerStateRelay 校验 PacketSender、当前成员代次与 IsInGame，写入 sender.Id
  -> S2CPlayerStatePacket (Unreliable，含 RoomPacketScope) 转发给同房其他 IsInGame 成员
  -> 客户端先校验当前房间双方成员代次，再按 PlayerId 丢弃过期 Sequence
  -> PlayerStateReceivedEvent
  -> RemotePlayer 首次直接定位，后续在约 1 个 60 Hz 周期内插值
```

- **身份与代次**：`C2SPlayerStatePacket` 不携带玩家 ID，服务端始终以 `PacketSender.Id` 为准；上行带当前成员代次，下行带 `RoomPacketScope`，不匹配时不写序号、不发事件。
- **序号规则**：使用应用层 `uint` 环回比较，不使用跨玩家共享的 LiteNetLib `Sequenced` 通道。出站序号由持久化 `ClientPlayerStateSync` 持有，跨换房、重开和场景切换连续递增，仅断线归零；入站按玩家记录最后序号，本地换房、该玩家离房或断线时清理。
- **解耦与隔离**：
  - `PlayerService` 只管身份与 `IsInGame`，`PlayerManager` 只管 Unity 实例生命周期；纯 C# 同步 Module 实现 `Autofac.IStartable`，容器 `Build()` 时自动激活。
  - 客户端与服务端各自持有独立 `NetPacketProcessor`（`IClientPacketDispatcher` / `IServerPacketDispatcher`）与独立事件总线（`IClientEventBus` / `IServerEventBus`，Unity 游戏事件在客户端总线），宿主同时跑客户端与内嵌服务端时互不串包、互不串事件；未订阅包记 `Warn` 并丢弃。
  - 包回调签名使用 Core 自有的 `PacketSender`（仅含 `int Id`），不暴露 LiteNetLib `NetPeer`。
  - 远端实例尚未创建时收到的状态可直接丢弃；实例创建后会继续接收 60 Hz 后续状态。

### 线上格式只写一遍

- 每个模型的线上格式只定义在自身的 `Serialize` / `Deserialize` 中，读侧统一 `reader.Get<T>()`，不再另写 `NetDataReaderExtensions.GetXxx`。
- `Put<T>` / `Get<T>` 约束 `INetSerializable`，`UnityVector3` / `UnityQuaternion` 等 struct 不装箱，60 Hz 链路无额外分配。
- `PlayerState` 固定 3×3 + 3×2 = 15 个 float（60 字节），`PlayerStatePacketTests` 直接断言该字节数以防止读写不对称。

## Skin Synchronization

皮肤同步独立于 `PlayerState`，按槽位（`byte Slot`，当前 `SkinConstants.Slots` 含 `PotSlot = 0`、`BodySlot = 1`）独立宣告、缓存、下发。通道总数 `ChannelsCount = 2`：

- **自身上传清单、PNG 数据、皮肤请求、PNG/Unavailable 响应** → `NetworkChannels.Skin`（ReliableOrdered）；
- **下行清单（`S2CSkinManifestPacket`）** → Default 通道（ReliableOrdered），与房间/名单通知保序，避免清单先于成员名单到达而被丢弃。

```text
GameStartedEvent / GameRestartedEvent 后一帧
  -> LocalSkinReader 按槽位读对应 Renderer 的 sharedMaterial（贴图 + 罐子金度）
  -> ClientSkinSync.Announce(Slot, SkinState, PNG 字节)
  -> C2SSkinManifestPacket + C2SSkinDataPacket
  -> Server SkinRelay 校验发送者、已知槽位、哈希与载荷
  -> PNG 可供请求后，S2CSkinManifestPacket 发给当前同房其他成员（含未入关卡者）
  -> 收端缺少该哈希字节 -> C2SSkinRequestPacket
  -> S2CSkinDataPacket（命中）/ S2CSkinUnavailablePacket（缺失）
  -> PlayerSkinReceivedEvent
  -> SkinSynchronizer 解码贴图并写入远端实例对应槽位的 material
```

- **一局只读一次**：`SkinSynchronizer` 在游戏开始/重开后 `yield return null` 延迟一帧采集，无轮询、无手动刷新；游戏中途换皮肤需重开关卡生效。
- **清单与载荷顺序**：服务端仅接收匹配当前已宣告哈希的字节；自定义清单只在 PNG 校验就绪后才向下广播。未知槽位（不在 `SkinConstants.IsKnownSlot` 中）服务端直接丢弃并记警告。
- **原版外观也是显式状态**：未装自定义皮肤时哈希为空（`Pot` 的 `Goldness` 仍照常传输），收端用内嵌原版基线或 Android Substance 重烘渲染；从自定义皮肤切回原版同样必须发清单。
- **服务端缓存策略**：按 `(playerId, slot)` 内存缓存，不跨玩家去重、不落盘、不做 LRU；目的在于上传只需一次即可下发给现有及后续入房成员。换皮肤覆盖旧份，断线清理，换房保留上传者缓存并在入房后双向补发清单。
- **请求必有回音**：合法同房请求缺少字节时服务端回复 `S2CSkinUnavailablePacket`，收端退回原版且**不重试**（金度仍生效）。跨房或过期 scope 请求直接丢弃，不披露缓存。
- **双端载荷校验（`SkinPayloadValidator`）**：限制 `MaxPayloadBytes`（4 MB）与 `MaxTextureSize`（4096），且必须在 `LoadImage` 之前从 PNG `IHDR` 校验尺寸以拦住解压炸弹。
- **两级缓存与裁剪**：`ClientSkinSync` 按哈希存 PNG 字节，`SkinSynchronizer` 按哈希存昂贵的解码 `Texture2D`，每次应用后按 `IsHashReferenced` 清理无引用贴图。
- **换房 vs 断线**：换房清远端清单/字节/贴图，保留本地皮肤与本连接上传记录；断线额外清空本地上传记录，重连后重新上传。

## Opening Synchronization

出罐是一局一次的可靠状态宣告，走 Default 通道的 ReliableOrdered（与名单/房间通知保序），不进入 60 Hz `PlayerState`。字段为 `OpeningState.RemainingSeconds`（单个 float）。

```text
GameStartedEvent / GameRestartedEvent 后一帧
  -> LocalOpeningReader 读取本地 PoseControl 实际进度
  -> ClientOpeningSync.Announce(OpeningState)
  -> C2SOpeningStatePacket（MembershipId + State）
  -> OpeningRelay 校验身份、IsInGame、当前成员代次及有效秒数
  -> 同房其他成员收到 S2COpeningStatePacket（RoomPacketScope + PlayerId + State）
  -> ClientOpeningSync 缓存倒计时并发布 PlayerOpeningReceivedEvent
  -> OpeningSynchronizer / RemotePlayer.ApplyOpening 续播剩余部分
```

- **载荷合法性**：负数、`NaN`、`Infinity` 两端均在写缓存前拒绝；`0` 表示合法的已出罐状态，不是无数据。
- **无时钟同步、无延迟补偿**：不传跨机器时间戳，收端以本地单调时钟（`OpeningCountdown`）维护倒计时，取出时现算剩余值；归零后仍返回 `0` 防止迟到成员重播。
- **生命周期边界**：
  - 未连接时也可采集本地倒计时，房间就绪后发送已递减值；
  - 换房保留本地倒计时、清旧房远端缓存并按新代次宣告；
  - 断线清远端缓存，保留本地倒计时以支持同场景重连；退出或重开关卡显式清理本地样本；
  - 服务端按连接缓存并在入房时以新 scope 双向补发，离关卡/断线/停服时清理；
  - 收端即使尚无远端实例也保留倒计时，`RemotePlayerInstanceCreatedEvent` 触发时补应用；未知状态先应用已出罐基线，归还实例池时取消待应用协程并复原已出罐状态；
  - 不跟踪采样后的暂停、变速或手动再触发。

## Player Roster Ownership

- **单一权威来源**：客户端名单归 `Client/Services/IPlayerService`，服务端名单归 `Server/Services/IPlayerService`；两者均仅暴露只读枚举与 `TryGetPlayer`，其他模块只读不存副本。
- `PlayerManager` 仅维护“谁有 Unity 实例”，身份/名称/`IsInGame` 一律现读；`PlayerInfo` 是双端共享协议模型，禁止往里加距离等客户端派生值（派生值归 `PlayerView`）。
- **先写状态再发事件**：`PlayerService` 保证订阅者在事件回调中读到的已是最新值，不依赖 EventBus 订阅顺序：
  - `LocalPlayerReadyEvent`：本地身份确立（区别于传输层 `ServerHandshakeEvent`）；
  - `RoomMembershipChangedEvent`：当前房间与完整名单已安装，各模块先清旧房（仅真实换房/入房触发）；
  - `PlayerRosterReceivedEvent`：旧房清理后按 `S2CPlayerListPacket` 完整名单创建远端实例（已有成员不再逐个发 `PlayerJoinedEvent`）；
  - `PlayerListUpdatedEvent`：仅通知 UI 名单结构有变，不驱动实例生命周期。
- 远端实例创建的唯一入口是 `PlayerManager.EnsureRemoteInstance`（名单快照、中途加入、中途进游戏均走此路径）。
- 距离由 `RemotePlayer.DistanceToLocalPlayer` 单点定义，头顶标签与玩家列表共用。

## Validation Workflow

- 仅靠代码与层级无法保证游戏内最终观感（姿态、抖动、错位、出罐/金罐跨平台表现）。
- 实现完成后由维护者在真实游戏中实测；在无实机问题证据前，不因臆测而推翻当前基线，收到具体实机现象后再结合层级与采样逻辑迭代。
