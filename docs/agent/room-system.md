# Room System Reference

本文记录房间系统的领域规则、模块归属、入房流程、防晚到包机制与安全边界。UI 门面与宿主呈现见 `docs/agent/ui-facade.md`。

## Domain Rules

- 每名已握手的连接始终属于一个 Room；新连接默认进入 ID `0` 的**大厅（Lobby）**。大厅正常联机游玩，但无房主、无密码、人数不限，不可编辑或删除。
- 普通房间具有递增且本次运行不复用的 ID、名称、可选密码、人数上限和房主；名称允许重复，所有操作按 ID 寻址；停服后仅剩空大厅。
- 创建房间成功后创建者自动入房并成为房主。离开普通房间回到大厅，也可直接加入其他房间；加入当前所在房间是无操作（不重验密码、不清空聊天）。
- 房主离房或断线时，由房内最早加入的剩余成员接任（离房后再进排到队尾）；普通房间人数归零立即删除。
- 房主可编辑名称、密码与人数上限；目前无踢人、主动转让或手动解散接口。密码编辑区分 `Keep` / `Set` / `Remove`，现有成员无需重验。
- `MaxPlayers = 0` 表示不限；正数上限不能低于当前房间人数（含房主及未入关卡成员），允许上限为 `1`。
- 房间名称 Trim 后非空且最长 64 字符；设置新密码要求非空、最长 128 字符、不 Trim、区分大小写（常量集中在 `RoomConstants`）。
- 房间仅存内存，不落盘；服务端不向客户端回放聊天历史，也不为控制台保留聊天副本。成功入房时客户端清空旧聊天并追加一条本地服务器类型提示“已进入{房间名}”（含初次大厅、建房、换房与回大厅）；属性更新、房主继任、失败操作及重复加入当前房间均不清空聊天或重复提示。
- 房间准入人数上限与远端实例池渲染上限（8 个）相互独立。

## Ownership & Public API

- **服务端**：`PlayerService` 拥有全服身份与 `IsInGame`；`RoomService` 唯一维护成员关系、房主继任顺序与房间目录，并负责玩家名单通知。两者通过写入完成后发布的服务器事件衔接，无循环依赖。
- **客户端**：`RoomService` 拥有房间目录与当前房间；`PlayerService` 唯一拥有当前房间名单与成员代次。`PlayerInfo` 仅含身份与场景状态，入房快照用 `RoomMemberInfo` 携带成员代次。
- **门面暴露**：UI 仅通过 `IMultiplayerClient` 的 `Rooms`、`CurrentRoom`、`IsRoomOperationPending` 及房间命令访问。`RoomInfo` 为公开元数据，不含密码、盐或哈希。
- **门面事件语义**：
  - `RoomListUpdated`：提示重读目录；
  - `CurrentRoomChanged`：涵盖换房、属性修改与房主继任，**不可**单凭它判断发生了换房；
  - `ChatHistoryReset`：独立通知清空聊天显示；
  - `RoomOperationCompleted`：回传操作结果。

## Connection & Room-Entry Flow

1. 传输连接建立，服务端分配玩家 ID；客户端上报身份与当前场景状态。
2. 服务端登记玩家，房间服务将其加入大厅，下发含自身在内的 `S2CPlayerListPacket` 快照及全服公开目录。
3. 客户端先安装当前房间与完整名单，再按顺序发布事件：
   - `RoomMembershipChangedEvent`：各模块清理旧房间资源；聊天服务清空记录后读取新房间名追加本地入房提示；
   - `PlayerRosterReceivedEvent`：按新名单创建远端实例；
   - `PlayerListUpdatedEvent` 与目录/当前房间门面通知：UI 重读最新状态。
4. **业务就绪判据是首份房间快照**，而非 socket 的 `IsConnected` 或 `LocalPlayerReadyEvent`。首份快照到达前不发送姿态/皮肤，也不允许发起房间操作。

房间请求携带 `RequestId` 和当前成员代次，客户端同时只允许一个在途请求，收到匹配 `RequestId` 与操作类型的回执才解除等待。服务端先完成存在性、密码、容量、权限与输入校验，再变更旧成员关系（失败不影响原房）；成功后先发新快照与目录，再发成功回执。

**停服清理**：`NetManager.Stop` 会清空待处理连接事件，不可依赖逐个 `ClientDisconnectedEvent` 释放服务端状态。`NetworkServer.Stop` 统一发布服务端 `ServerStoppedEvent`，由玩家、房间、皮肤、出罐服务各自清空（重复 Stop 不重复发布）。

## Room-Scoped Traffic & Late Packets

- 全服广播：仅公开房间目录。同房广播：玩家名单、进出关卡、聊天、姿态、皮肤、出罐。
- 每次入房分配非零递增 `ulong` 成员代次。C2S 聊天/姿态/出罐包携带发送者代次，身份仍以 `PacketSender.Id` 为准。
- S2C 房间业务包携带 `RoomPacketScope`（接收者代次 + 涉及玩家代次），收端在写名单、序号、皮肤或出罐缓存前必须校验；因此 A → B → A 后的旧房晚到包、以及另一玩家离房再进前的旧包均会被安全丢弃。
- 皮肤请求同样校验 `RoomPacketScope` 及双方当前同房；跨房或过期请求静默丢弃（不披露存在性），合法请求缺字节时回复 `S2CSkinUnavailablePacket`。
- `IsInGame` 与本地已上传皮肤是连接级事实，随玩家换房保留；服务端只向当前同房成员公布或下发。

## Skin Ordering Across Rooms

- 下行皮肤清单与房间/名单通知共享 Default 通道（ReliableOrdered），确保名单先于清单。
- 自身上传清单与 PNG、皮肤请求与响应走独立 `Skin` 通道（ReliableOrdered）；自定义清单仅在匹配 PNG 校验就绪后下发。
- 入房后服务端双向补发双方缓存清单；客户端换房清空远端皮肤缓存但保留本地皮肤与本连接上传记录，断线时额外清空上传记录。

## Compatibility & Security Boundary

- 连接标识固定为 `RoomConstants.ConnectionKey`（`GOILauncher.Rooms.v1`），不兼容旧客户端在握手阶段拒绝，无双协议模式。
- 房间密码仅在服务端内存中保存（独立随机盐 PBKDF2 校验值），不进入公开模型、日志或配置。当前 LiteNetLib 连接未加密，密码仅作为准入控制，不承诺传输机密性。

## Verification

自动化测试覆盖规则、同房转发筛选、晚到包拦截、换房缓存、序列化、双角色容器、真实 UDP 回环、旧协议拒绝及停服清理，通过 `scripts\build.ps1 -Configuration Debug -SkipRestore -RunTests` 执行。
