# 状态同步参考

房间作用域与成员代次规则见 `docs/agent/room-system.md`，Unity 侧对象层级与实机行为见 `docs/agent/game-runtime.md`。

## 玩家姿态同步（`PlayerState`）

同步缸人 5 个物理自由度，采样和发送频率为 60 Hz，使用 `Unreliable` 投递：

- `PlayerState.PlayerX` / `PlayerY` / `PlayerRotation` → `Player` 根对象的 2D 世界位置（`Z = 0`）与 Z 轴旋转
- `PlayerState.HammerAngle` → `Player/Hub/Slider` 的 Z 轴世界旋转
- `PlayerState.HammerExtension` → `Player/Hub/Slider/Handle` 沿 `SliderJoint2D` 导轨轴线的标量位移

收端 `RemotePlayer` 读取自身 prefab 关节锚点与 `Handle` 初始 `localRotation`（恒为 `(0, 90, 180)`）运动学重建 `Hub`（世界旋转锁 `0°`、保留原有 Z 供 `PoseControl` 样条景深使用）、`Slider` 与 `Handle`。

```text
Mian LateUpdate (60 Hz)
  -> LocalPlayer 采集 PlayerState
  -> ClientPlayerStateSync 递增并附加客户端 uint Sequence
  -> C2SPlayerStatePacket (Unreliable，含当前 MembershipId)
  -> Server PlayerStateRelay 校验 PacketSender、当前成员代次与发送者为 Playing，写入 sender.Id
  -> S2CPlayerStatePacket (Unreliable，含 RoomPacketScope) 转发给同房其他 IsInGame（Playing / Spectating）成员
  -> 客户端先校验当前房间双方成员代次，再按 PlayerId 丢弃过期 Sequence
  -> PlayerStateReceivedEvent
  -> RemotePlayer 首次直接定位，后续在约 1 个 60 Hz 周期内插值
```

- **身份与代次**：`C2SPlayerStatePacket` 不携带玩家 ID，服务端以 `PacketSender.Id` 为准；上行带当前成员代次（`VarULong`），下行带 `RoomPacketScope`（两个 `VarULong`）与 `VarUInt` 编码的 `PlayerId`，校验不通过时不写序号、不发事件。
- **序号**：采用应用层 16 位 `ushort` 环回比较（60 Hz 下约 18.2 分钟回绕一次，`SequenceNumber.IsNewer` 半程判新），不使用跨玩家共享的 LiteNetLib `Sequenced` 通道。出站序号由 `ClientPlayerStateSync` 持有，跨换房、重开和场景切换连续递增，仅断线归零；入站按玩家记录最后序号，本地换房、该玩家离房或断线时清理。
- **静止降频与防突发**：`PlayerStateSynchronizer` 通过 `PlayerStateSendThrottle` 在姿态变化超出死区（位置 `1 mm`、角度 `0.05°`、伸缩 `1 mm`）时按 60 Hz 满速发送；静止时降频为 `0.25s`（4 Hz）保活；卡顿掉帧后钳制累计间隔避免突发补发；换房、断线、退出关卡或进入旁观时重置节流状态。
- **模块与通道隔离**：
  - `PlayerService` 管身份与 `IsInGame`，`PlayerManager` 管 Unity 实例生命周期；纯 C# 同步模块实现 `Autofac.IStartable`，容器 `Build()` 时自动激活。
  - 客户端与服务端各自持有独立的 `PacketDispatcher`（`IClientPacketDispatcher` / `IServerPacketDispatcher`，按 1 字节 `PacketType` 枚举定长数组分发）与事件总线（`IClientEventBus` / `IServerEventBus`，Unity 游戏事件在客户端总线），同进程双角色运行互不串包；未订阅、畸形或截断包记 `Warn` 后丢弃。
  - 包回调签名使用 Core 自有的 `PacketSender`（仅含 `int Id`），不暴露 LiteNetLib `NetPeer`。
  - 远端实例创建前收到的状态包直接丢弃，实例就绪后由后续状态包继续驱动。

### 序列化

- 全协议包头统一为 1 字节 `PacketType` 枚举（替代 8 字节类型名 FNV-1a 哈希），`INetworkClient` / `INetworkServer` 提供泛型 `Send<TPacket>` 重载并复用线程局部 `NetDataWriter` 直接写入 `NetPeer.Send(writer, ...)`，消除热路径 struct 装箱与临时数组分配。
- 全协议 `MembershipId` 与 `RoomPacketScope` 统一使用 LEB128 `VarULong` 编码；`PlayerState` 固定 14 字节（`PlayerX` / `PlayerY` 各 `float32`、`PlayerRotation` / `HammerAngle` 各 `ushort` 量化至 `[0, 360°)`、`HammerExtension` 用 `short` 量化至 `[-4, +4] m`），由 `PlayerStatePacketTests` 断言校验。

## 皮肤同步

皮肤同步按槽位（`byte Slot`，当前 `SkinConstants.Slots` 包含 `PotSlot = 0`、`BodySlot = 1`）独立宣告、缓存与下发。网络通道共 2 条（`ChannelsCount = 2`）：

- `NetworkChannels.Skin`（ReliableOrdered）：上传清单、PNG 字节、皮肤请求、PNG / Unavailable 响应。
- Default 通道（ReliableOrdered）：下行清单 `S2CSkinManifestPacket`，与房间/名单通知保序，确保成员名单先于清单到达。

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

- **采集时机**：`SkinSynchronizer` 在游戏开始/重开后 `yield return null` 延迟一帧采集一次，无轮询；局内换皮肤需重开关卡生效。
- **原版与自定义状态**：未装自定义皮肤时哈希为空（`Pot` 的 `Goldness` 照常传输），收端用内嵌原版底图或 Android Substance 重烘渲染；从自定义切回原版同样发送空哈希清单。
- **清单与载荷顺序**：服务端仅接收匹配当前已宣告哈希的字节，自定义清单在 PNG 校验就绪后才向下广播；未知槽位（不在 `SkinConstants.IsKnownSlot` 中）记 `Warn` 并丢弃。
- **服务端缓存与补发**：按 `(playerId, slot)` 内存缓存，不跨玩家去重、不落盘、无 LRU。换皮肤覆盖旧份，断线清理；换房保留上传者缓存，入房后与同房成员双向补发清单。
- **请求响应与载荷校验**：合法同房请求缺少字节时服务端回复 `S2CSkinUnavailablePacket`，收端回退原版贴图（保留金度）且不再重试；跨房或过期 scope 请求直接丢弃。双端 `SkinPayloadValidator` 限制 `MaxPayloadBytes`（4 MB）与 `MaxTextureSize`（4096），并在 `LoadImage` 之前从 PNG `IHDR` 校验尺寸。
- **客户端缓存与清理**：`ClientSkinSync` 按哈希存 PNG 字节，`SkinSynchronizer` 按哈希存解码后的 `Texture2D`，每次应用后按 `IsHashReferenced` 清理无引用贴图。换房清理远端清单、字节与贴图，保留本地皮肤与本连接上传记录；断线额外清空上传记录，重连后重新上传。

## 出罐同步（`Opening`）

出罐是一局一次的可靠状态宣告，走 Default 通道（ReliableOrdered），与名单/房间通知保序。载荷为 `OpeningState.RemainingSeconds`（单个 `float`）。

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

- **校验与倒计时**：两端在写缓存前拒绝负数、`NaN`、`Infinity`；`0` 表示已出罐状态。不做时钟同步和延迟补偿，收端以本地单调时钟（`OpeningCountdown`）维护倒计时，读取时现算剩余值，归零后保持返回 `0`。
- **缓存生命周期**：
  - 未连接时也可采集本地倒计时，首份房间快照就绪后发送已递减值。
  - 换房保留本地倒计时、清旧房远端缓存并按新代次宣告；断线清远端缓存但保留本地倒计时以支持同场景重连；退出或重开关卡时清理本地样本。
  - 服务端按连接缓存，入房时以新 scope 双向补发，离关卡、断线或停服时清理。
  - 收端在远端实例创建前也会暂存倒计时，`RemotePlayerInstanceCreatedEvent` 触发时补应用；未知状态默认按已出罐处理；归还实例池时取消待应用协程并复原已出罐状态。

## 玩家名单归属

- 客户端名单归 `Client/Services/IPlayerService`，服务端名单归 `Server/Services/IPlayerService`，均只对外暴露只读枚举与 `TryGetPlayer`。
- 玩家状态采用三态枚举 `PlayerStatus`（`NotInGame` / `Playing` / `Spectating`），通过 `C2SPlayerStatusUpdatePacket` / `S2CPlayerStatusUpdatePacket` 同步；仅 `Playing` 玩家产生姿态/出罐并拥有远端实例，`Playing` 与 `Spectating` 均接收同房姿态包。旁观目标 ID 仅客户端本地维护，不上报服务端。
- `PlayerManager` 仅维护 Unity 实例映射，身份、名称与 `Status` 现读 `IPlayerService`；`PlayerInfo` 仅含双端共享协议字段，客户端派生显示值归 `PlayerView`。
- `PlayerService` 总是先更新内部状态再发事件，订阅者不依赖注册顺序：
  - `LocalPlayerReadyEvent`：本地身份确立（区别于传输层 `ServerHandshakeEvent`）；
  - `RoomMembershipChangedEvent`：真实入房/换房且当前房间与完整名单已安装后触发，各模块先清旧房资源；
  - `PlayerRosterReceivedEvent`：旧房清理后按 `S2CPlayerListPacket` 完整名单创建远端实例（名单快照中的已有成员不逐个触发 `PlayerJoinedEvent`）；
  - `PlayerListUpdatedEvent`：仅通知 UI 名单变化，不驱动实例生命周期。
- 远端实例创建统一经由 `PlayerManager.EnsureRemoteInstance`（名单快照、中途加入、中途进游戏共用）。
- 距离统一由 `RemotePlayer.DistanceToLocalPlayer` 定义，头顶标签与玩家列表共用。
