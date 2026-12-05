# GOI Multiplayer

本上下文描述 Getting Over It 联机功能中的核心游戏概念，供所有实现和讨论使用统一语言。

## Language

**Player**:
游戏中代表一名参与者的完整玩家实体。
_Avoid_: Avatar、Instance（这两个词只用于描述具体表现或运行时实例）

**Hammer Handle（锤柄）**:
玩家锤子的可见柄部。
_Avoid_: Handle（会与运行时控制节点混淆）

**Pot（罐子）**:
玩家所在的那个罐子，玩家在游戏中最主要的可见部分。
_Avoid_: Barrel、Cauldron

**Skin（皮肤）**:
**Player** 可同步部位的外观（目前涵盖 **Pot** 和人物身体 Diogenes）。每个部位由一张贴图构成，**Pot** 额外包含一个金度值——玩家换皮肤指的是换贴图；金罐不是另一张皮肤，只是 **Pot** 的金度不同。未安装自定义皮肤时使用原版外观。
_Avoid_: Texture、Material（这两个词只用于描述 Unity 运行时实现）

**Room**:
一组共同游玩的玩家及其可配置多人规则的归属范围。
_Avoid_: Server、Scene

**Opening（出罐）**:
玩家从罐内起身的开场动画过程。它是玩家的视觉表现，不等同于创建玩家实例、连接服务器或加入房间。
_Avoid_: Spawn、Respawn（容易与玩家生命周期混淆）；WakeUp（只用于具体动画资源名称）

**Server**:
承载联机连接与多个 **Room** 的服务端，不等同于任意一个房间。

**Lobby（大厅）**:
服务器的默认 **Room**，不是游戏的主菜单或某个 **Scene**。

**Room Owner（房主）**:
拥有房间属性编辑权限的房间成员，不等同于服务端宿主。

## Relationships

- 一个 **Server** 承载多个 **Room**，包括一个 **Lobby**
- 已加入服务器的参与者属于一个 **Room**；房间成员关系与是否处于游戏场景独立
- 普通 **Room** 的 **Room Owner** 是该房间的一名成员；**Lobby** 没有房主
- 一名处于游戏场景中的参与者由一个 **Player** 表现
- 一个 **Player** 包含一个 **Hammer Handle**、一个 **Pot** 和人物身体
- 一个 **Player** 的可同步部位各有独立的 **Skin**，其他玩家看到的应当是这些 **Skin**

## Example dialogue

> **Dev:** “同步 **Player** 时，是否需要同步它的全部子对象？”
> **Domain expert:** “不需要，只同步会影响其他玩家所见状态的部分。”

## Flagged ambiguities

- `Player` 既可能指玩家实体，也可能指 Unity 中名为 `Player` 的根对象；讨论领域规则时指玩家实体，讨论对象层级时明确称为 `Player` 根对象。
- “handle” 可能指锤柄或名为 `Handle` 的运行时节点；领域讨论使用 **Hammer Handle**，对象层级讨论使用完整路径。
- “皮肤” 可能指玩家选中的那张图片，也可能指部位最终呈现的外观；**Skin** 指后者，对 **Pot** 而言还包含金度，所以“没有自定义皮肤”不等于“外观相同”。
- “大厅”只指默认房间，不用于表示“未在游戏中”；房间规则与运行时流程见 `docs/agent/room-system.md`。
