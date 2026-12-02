# State Synchronization Context

本文记录状态同步方案的来源、已验证基线和当前实验状态，避免把旧版经验误认为新版的最终设计。

## Project Generations

- `master` 分支是旧版实现。
- 当前重写分支是新一代版本，属于全面重写，不要求沿用旧版架构。
- 新版可以复用旧版经过实际测试的结论，但必须重新验证实现效果和传输性能。

## Legacy Baseline

旧版经过测试后，选择同步以下对象的世界位置和世界旋转，作为视觉效果与传输性能之间的最佳折中：

- `Player` 根对象
- `Player/Hub/Slider`
- `Player/Hub/Slider/Handle`

旧版实现以 60 Hz 采样，并通过不可靠投递发送状态。旧版 `RemotePlayer` 包含位置线性插值和旋转球面插值代码，但 `SetNextMove` 同时会立即应用收到的状态，因此插值是否实际参与了已观察到的效果仍需单独确认。

## New Version Status

- 当前 `PlayerState` 延续了旧版 `Move` 的六组字段，仅作为已验证的起始基线。
- 这些字段不表示新版只需要同步三个对象，也不表示同步对象集合已经定稿。
- 新版完成首个端到端同步实现后，还会继续测试其他对象集合、采样方式和传输方案。
- 状态采集和应用应保持便于实验，避免把旧版对象集合固化到无关模块中。

## Confirmed Field Mappings

- `PlayerState.PlayerPosition` 和 `PlayerState.PlayerRotation` 对应 `Player` 根对象。
- `PlayerState.SliderPosition` 和 `PlayerState.SliderRotation` 对应 `Player/Hub/Slider`。
- `PlayerState.HandlePosition` 和 `PlayerState.HandleRotation` 对应 `Player/Hub/Slider/Handle`。
- `Player/handle` 是另一个独立对象，不是 `PlayerState.Handle*` 所指的对象。

## Current Rewrite Implementation

当前新版首个端到端实现采用独立的状态同步 Module，旧版基线中的对象集合和 60 Hz 不可靠投递仍然只是可调整的实验起点。

```text
Mian LateUpdate
  -> LocalPlayer 采集 PlayerState
  -> ClientPlayerStateSync 添加客户端 uint Sequence
  -> C2SPlayerStatePacket (Unreliable)
  -> Server PlayerStateRelay 校验 PacketSender、当前成员代次与 IsInGame，并写入 sender.Id
  -> S2CPlayerStatePacket (Unreliable) 带双方成员代次，转发给同房其他 IsInGame 玩家
  -> 客户端先校验当前房间双方成员代次，再按 PlayerId 丢弃过期 Sequence
  -> PlayerStateReceivedEvent
  -> RemotePlayer 首次定位、后续插值
```

- `C2SPlayerStatePacket` 不携带玩家 ID；服务端始终以 `PacketSender.Id` 为发送者身份。它携带当前成员代次，旧房间上行包不会被转发到新房间。
- `S2CPlayerStatePacket` 携带服务端写入的 `PlayerId`、原样 `Sequence` / `PlayerState`，以及接收者和发送者的 `RoomPacketScope`。scope 不匹配时不写序号、不发布状态事件。
- 序号使用应用层 `uint` 环回比较；LiteNetLib 的不可靠投递不使用跨玩家共享的 `Sequenced` 通道。
- 客户端出站序号存在于持久化的 `ClientPlayerStateSync`，跨越换房、`Mian` 重开和奖励/主界面切换，仅在断开连接时重置。
- 客户端按玩家保存最后序号；本地换房、玩家离开或断开时清理该记录，使重新进入的玩家可以从任意序号开始。
- `PlayerService` 仍只负责玩家身份和 `IsInGame`；`PlayerManager` 仍只负责 Unity 实例生命周期。同步 Module 实现 `Autofac.IStartable`，在容器 `Build()` 时自动激活，组合根不再逐个 `Resolve` 具体类型。
- 客户端与服务端各自拥有独立的 `NetPacketProcessor`（`IClientPacketDispatcher` / `IServerPacketDispatcher`）。宿主同时跑两个角色时，服务端 socket 收到的 S2C 包不会触发本地客户端回调，反之亦然；未订阅的包在 `PacketDispatcher.Dispatch` 内记 `Warn` 日志后丢弃。
- 包回调签名使用 Core 自己的 `PacketSender`（仅含 `int Id`）而非 LiteNetLib 的 `NetPeer`，服务端始终以 `PacketSender.Id` 为发送者身份。
- `Client` 与 `Server` 已拆分为独立的 `IClientEventBus` / `IServerEventBus` 单例，Unity 场景事件在客户端总线。内嵌服务端与本地客户端不再依赖类型名巧合隔离；测试覆盖相同事件类型在两个总线间不会互传。
- 当前 `PlayerStateRelay` 通过服务端 `IRoomService` 筛选同房成员，再按 `IsInGame` 过滤；Unity 采样对象和 `PlayerState` 本体不感知房间。详细生命周期及协议见 `room-system.md`，房间交互设置仍未实现。
- 远端实例尚未创建时收到的状态可以丢弃；服务端按约 60 Hz 发送，实例创建后会继续收到后续状态。

### 线上格式只写一遍

- **每个模型的线上格式只存在于它自己的 `Serialize` / `Deserialize`。** 读一律 `reader.Get<T>()`，不再给模型另配 `NetDataReaderExtensions.GetXxx`。
- `NetDataWriter.Put<T>` 和 `NetDataReader.Get<T>` 都对 `INetSerializable` 泛型约束，`UnityVector3` / `UnityQuaternion` 这些 struct 走它们不装箱，60 Hz 这条路上没有额外分配。
- 整个 `PlayerState` 因此是 3×3 + 3×2 = 15 个 float、60 字节。`PlayerStatePacketTests` 有一条直接断言这个字节数——读写两边再不对称，会先炸在那里，而不是变成 reader 深处一个 `ArgumentOutOfRangeException`。

## Skin Synchronization

皮肤和 `PlayerState` 是两条不同的链：PNG 必须可靠送达，使用独立 `NetworkChannels.Skin` 通道；`ChannelsCount = 2`，两端一致。自身上传清单先于 PNG，都在 Skin 的 ReliableOrdered；下行清单改走 Default 的 ReliableOrdered，与房间/名单通知排在同一队列，避免先到的清单被当作未知成员丢弃。请求、PNG 与 Unavailable 响应仍走 Skin。

同步的是**机制**而不是某个皮肤 Mod：所有皮肤 Mod 最终都把 `Pot/Mesh` 那个 MeshRenderer 的 `mainTexture` 换成一张自己加载的 `Texture2D`，本
模块读的就是那张贴图本身，不读任何 Mod 的配置、目录或 `PlayerPrefs`（见 `docs/agent/game-runtime.md` 的 Pot Skin）。

```text
收到游戏开始 / 重开事件后一帧
  -> LocalSkinReader 读 Pot/Mesh 的 sharedMaterial（贴图 + _Goldness）
  -> ClientSkinSync.Announce(SkinState, PNG 字节)
  -> C2SSkinManifestPacket + C2SSkinDataPacket
  -> Server SkinRelay 校验发送者、槽位、哈希、载荷
  -> PNG 可供请求后，S2CSkinManifestPacket 发给当前同房其他成员（含未进入关卡者）
  -> 收端没有这个哈希的字节 -> C2SSkinRequestPacket
  -> S2CSkinDataPacket（有）/ S2CSkinUnavailablePacket（没有）
  -> PlayerSkinReceivedEvent
  -> SkinSynchronizer 解码贴图，写远端实例的 material
```

- **一局只读一次，读完不再看。** 当前 `SkinSynchronizer` 在 `GameStartedEvent` / `GameRestartedEvent` 后通过 `yield return null` 等待一帧再读取，以避开场景刚加载时的处理顺序。没有轮询，也没有手动刷新：**游戏中途换皮肤不会同步，玩家要重开关卡**。重开关卡是皮肤变更的生效入口。
- **清单和字节是分开的两个包，顺序是协议规定的。** 服务端只接受当前已宣告哈希的字节，否则它存下来的字节没有任何东西能证明属于哪张皮肤。上
传不等别人来要：一张贴图迟早每个人都要。
- **原版贴图不是"没有皮肤"，是一个正常的状态。** 没装皮肤时插件用内嵌的 `src/Unity/Resources/VanillaPot.png`，清单里哈希为空但 `Goldness`
照常传。金罐和黑罐是同一张贴图、`_Goldness` 0↔1 的差别，所以只需要一张内嵌图。从自定义皮肤换回原版也必须发清单，收端才知道该换回去。
- **哈希是内容标识，不是跨玩家去重。** 服务端缓存的粒度是每人一份（`Dictionary<int, SkinBlob>`），换皮肤时旧那份直接扔掉，玩家断开时连清单
一起忘掉。它存在的理由是让上传只发生一次：一份贴图要发给房间里每个人、还要发给之后进来的人，按人头重传等于把上传方的上行带宽乘以人数。不落
盘、不做 LRU。
- **每次入房补发双方清单。** 房间快照/成员加入通知先发送，再发布服务器 `PlayerRoomEnteredEvent`，向新成员补发当前同房已有成员清单，向已有成员补发新成员的缓存清单；自定义清单等 PNG 可用才发。上传缓存按连接保留，换房不需要再读或重新上传同一张贴图。
- **合法的同房皮肤请求必须有回音，缺字节返回 `S2CSkinUnavailablePacket`。** 跨房请求或成员代次已过期的请求直接丢弃，不披露皮肤缓存。 客户端收到"没有"就退回原版且**不重试**——请求要是可以没有回音，那名玩家会永远停在原版上，
而不是"暂时"停在那里。金度在退回时仍然生效，它从来不依赖贴图。
- **两端各自校验载荷**（`SkinPayloadValidator`）：服务端转发的是别的客户端上传的字节，服务端本身也可能是别人的。`MaxPayloadBytes`（4 MB）
只是给服务端缓存定天花板；真正拦压缩炸弹的是 `MaxTextureSize`（4096），而且必须在 `LoadImage` 之前从 PNG 的 IHDR 里读出尺寸判掉——解码完再
查已经晚了，一张 4096² 的 RGBA32 是 64 MB。
- **两级缓存、两条 prune 规则，都按"现在还有人穿吗"判。** `ClientSkinSync` 按哈希存字节，`SkinSynchronizer` 按哈希存解码后的 `Texture2D`；
后者贵得多，所以它每次贴完贴图就问一次 `IsHashReferenced` 再扫。代价是那张要是又被换回来得重新下一次——上传侧的 A→B→A 会重传，正是为了让这
条路走得通。
- **换房清空远端一切，本地状态留着；断线还清空本地上传记录。** 重连可能是另一台服务器，或者同一台重启过，它那份缓存不算数了；本地皮肤没变，所以只需要在 `RoomMembershipChangedEvent` 时按原样再宣告一次。本地那次读取也可能发生在连上之前（先进游戏再连服务器），走的是同一条补发路径。
- **`byte Slot` 目前有 `PotSlot`（罐子）和 `BodySlot`（身体 Diogenes）两个。** 收发两端按 `(playerId, slot)` 独立宣告、缓存、下发；服务端收到 `SkinConstants.IsKnownSlot` 之外的槽位会丢掉并警告——转发出去也没人渲染得了。已知槽位列在 `SkinConstants.Slots`，加部件往那里加一个即可（Unity 侧的 mesh 路径见 `game-runtime.md` 的 Body Skin 一节）。

## Opening Synchronization（新版本约定）

出罐是一局一次的可靠状态宣告，不进入 60 Hz 的 `PlayerState`，也不走皮肤 PNG 链路。业务名称统一为 `Opening`，剩余秒数字段为 `OpeningState.RemainingSeconds`。

```text
GameStartedEvent / GameRestartedEvent 后一帧
  -> LocalOpeningReader 读取本地 PoseControl 的实际动画进度
  -> ClientOpeningSync.Announce(OpeningState)
  -> C2SOpeningStatePacket（当前 MembershipId + State）
  -> OpeningRelay 验证身份、在游戏中、当前成员代次及有效秒数
  -> 同房其他成员收到 S2COpeningStatePacket（RoomPacketScope + PlayerId + State）
  -> ClientOpeningSync 先缓存，再发布 PlayerOpeningReceivedEvent
  -> OpeningSynchronizer / RemotePlayer.ApplyOpening 续播剩余部分
```

- 状态只序列化一个 float；模型的格式仅定义在自己的 `Serialize` / `Deserialize` 中。负数、NaN、Infinity 是非法载荷，两端在写缓存之前拒绝；0 是正常的已结束状态，不是无数据。
- 两个方向都使用 Default 通道的 ReliableOrdered，与名单和房间通知保持有序。服务端身份来自 `PacketSender.Id`，不相信上行玩家 ID；下行按当前双方成员代次校验，跨房和过期 scope 不应用。
- **不做传输延迟补偿，不传跨机器时间戳，不引入时钟同步或逐帧动画状态。** 每次收到状态，以接收者自己的本地计时开始倒计时。
- 缓存维护的是倒计时，不是不变的“还剩几秒”。`OpeningCountdown` 只扣除该进程内缓存经过的时间；纯 C# 层用单调时钟，取出时生成当前快照。到期仍返回已知的 0，防止迟到成员重播旧动画。
- 本地没连接也可以采集；房间就绪后发送已递减的剩余值。换房保留本地倒计时、清理旧房远端缓存，并按新成员代次宣告。断线清远端，但保留本地这局的倒计时供同场景重连；退出/重开关卡显式清理本地样本，重开的一帧后覆盖成新样本。
- 服务端缓存按连接中的玩家保存；入房时补发双方当前状态，生成新的 room scope。退出游戏、断开连接或服务器停止时清理相应缓存。缓存存在不代表允许跨房请求或广播。
- 收端没有实例也保留倒计时；`RemotePlayerInstanceCreatedEvent` 是补应用入口。未知状态先应用已出罐基线，收到后覆盖；归还实例池时取消待应用任务并恢复已出罐状态。
- 不跟踪采样之后的暂停、变速或再次手动触发动画。实际动画资源、两倍换算的测量证据与播放适配验收项见 `game-runtime.md` 的 Opening 一节。

## Player Roster Ownership

远端实例的创建时机取决于名单，所以名单的归属规则和同步方案绑定在一起。

- 客户端名单的唯一权威来源是 `Client/Services/IPlayerService`：只暴露 `IEnumerable<PlayerInfo> Players` 和 `TryGetPlayer`，其它模块只读取，不保存副本。
- 服务端名单的唯一权威来源是 `Server/Services/IPlayerService`：同样只暴露 `IEnumerable<PlayerInfo> Players` 和 `TryGetPlayer`；字典写入只由 `PlayerService` 在握手、状态更新、断线和停服流程中执行。
- `PlayerManager` 只保存"哪个玩家当前有 Unity 实例"，身份、名字和 `IsInGame` 一律现读；`MultiplayerClient` 不再持有名单。
- `PlayerInfo` 是协议模型（`S2CPlayerListPacket` 逐字段序列化，服务端也在用），不要往里加距离这类只有客户端算得出来的派生值。
- `PlayerService` 一律先写自己的状态、再发布事件，订阅者在处理器里读 `IPlayerService` 一定读到新值。不要依赖 `EventBus` 的订阅顺序来保证这一点。
  - `LocalPlayerReadyEvent`：本地身份确立（`ServerHandshakeEvent` 是传输层事件，发布时 `PlayerService` 还没更新）。
  - `RoomMembershipChangedEvent`：当前房间和完整名单已安装，各模块先清理旧房间；仅真实入房触发，不因改名、改密码或继任触发。
  - `PlayerRosterReceivedEvent`：每次成功入房（含初次大厅）在旧房间清理后发布；从 `S2CPlayerListPacket` 的完整名单补齐远端实例。已有成员不会再逐个产生 `PlayerJoinedEvent`。
  - `PlayerListUpdatedEvent`：只是给 UI 的"有变化"信号，不携带名单，也不驱动实例增删。用它驱动生命周期会让同一次变化走两条路径。
- 远端实例出现的唯一入口是 `PlayerManager.EnsureRemoteInstance`；名单快照、中途加入、中途进入游戏都走这一条。
- UI 通过 `IMultiplayerClient.Players` 读名单，拿到的是 `PlayerView`：只记 `Id` 和两个权威来源（`IPlayerService` / `IPlayerManager`），每次读属性都回去取，不保存副本。距离由 `RemotePlayer.DistanceToLocalPlayer` 单点定义，头顶标签和玩家列表共用。UI 的业务与游戏引用访问边界见 `docs/agent/ui-facade.md`。
- 玩家列表 UI 分两种刷新节奏：名单变化时增删行（事件驱动），距离按帧节流刷新已有行的文本（可见时拉取）。距离每帧都在变，沿用"清空重建全部行"会在按住 Tab 期间每帧 `Destroy` + `Instantiate` + 重建布局。

## Server Observation (host console)

独立宿主 `DedicatedServer` 提供一个只读观测视图，并与具体呈现层解耦。Unity 内嵌服务端不注册该观测服务，也不开启仅供诊断使用的网络统计；DedicatedServer 通过 `WithServer(enableDiagnostics: true)` 显式启用。

- `DedicatedServer` 是独立服务端进程的组合根，负责游戏 UDP 服务端、Poll 循环、日志、HTTP API 与同源托管的 React 静态资源。`Server` 仍是可复用的业务实现。
- 端口分别由 `GOI_SERVER_PORT` 和 `GOI_WEB_PORT` 配置，默认值分别为 `9027` 和 `9028`；Web UI 登录凭据由 `GOI_WEB_USERNAME` 和 `GOI_WEB_PASSWORD` 配置，默认均为 `goi`。
- HTTP 契约位于 `/api/v1`。`POST /api/v1/auth/login` 校验凭据并颁发进程内随机 Bearer Token，`POST /api/v1/auth/logout` 注销该 Token；`GET /api/v1/snapshot` 与 `GET /api/v1/logs?after={seq}&limit={count}` 均需携带有效 `Authorization: Bearer <token>`（未认证返回 401）。`snapshot` 返回原始状态、LiteNetLib 全局累计流量、房间和连接（不包含聊天记录和客户端 IP）。React 面板仅在内存中持有 Token（不持久化），每次访问或刷新都要求重新登录。
- HTTP DTO 与 `ServerObservationSnapshot` 分离，平台输出字符串，时间统一输出 UTC ISO 8601，`maxPlayers = 0` 输出为 `null`。展示格式、时区切换（前端下拉框默认 `UTC+8`）、告警阈值和排序属于前端，不进入观测服务。
- React 源码位于 `src/DedicatedServer/React`，由 Vite 构建到 `src/DedicatedServer/wwwroot`。开发时可单独启动 Vite 并代理 `/api` 到 ASP.NET；生产构建和容器中不启动 Node，最终仍由同一个 ASP.NET Core 进程提供 API、首页与静态资源。

- 采集补齐：DedicatedServer 的 `NetManager` 开 `EnableStatistics = true`；`NetworkServerListener` 不再吞掉 `OnNetworkError`（改为 `Warn` 日志 + 发布 `NetworkErrorEvent`，日志不打印客户端 IP），并在 `OnNetworkLatencyUpdate` 发布 `NetworkLatencyUpdatedEvent`；`ClientConnectedEvent` 携带传输层的 `RemoteEndPoint` 仅供 `ObservationService` 内部按 endpoint 归属网络错误，不进入快照、HTTP DTO 或日志。
- `ObservationService` 是门面：订阅现有服务端事件、在自己的锁下维护展示副本，宿主每轮 `Poll` 后调 `MarkPoll()` 推进存活计数（poll 次数、最大 poll 间隔）并按 150ms 节流刷新目录/名单/流量缓存。每连接流量按 `INetworkServer.SamplePeerTraffic()` 在 Poll 线程拉取（`ConnectedPeerList` 是 LiteNetLib 内部共享缓存，只能当轮复制、不可跨线程持有）；服务器总流量按 `INetworkServer.SampleServerTraffic()` 读取 `NetManager.Statistics`，统计范围是当前这次服务器启动以来的累计值，不是速率。
- 线程契约：所有写入（事件回调 + `MarkPoll`）都在服务端 Poll 线程；`Snapshot` 是唯一跨线程入口，只读不可变快照，不触碰 `PlayerService`/`RoomService` 的活字典。渲染线程因此不会在换房中途枚举到被改写的 `Dictionary`。
- 网络错误按 endpoint 归属到连接；匹配不到活连接的计入全局 `UnattributedNetworkErrors`。
- 该门面纯观测，不提供任何对玩家操作的干预入口，也不改变上面任何同步/房间链路的权威写入。

## Validation Workflow

- 仅凭对象层级和代码无法确认最终视觉效果是否正确。
- 状态同步实现完成后，由项目维护者在游戏内测试对象姿态、抖动、错位和传输效果。
- 在没有游戏内问题证据时，不因推测其他对象可能需要同步而阻塞基线方案。
- 收到具体游戏内现象后，再结合对象层级、状态采样和应用逻辑定位并迭代方案。
