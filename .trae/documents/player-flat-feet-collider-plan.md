# 玩家平底单碰撞体改造计划

## Context

`TeatScene` 的玩家实例在原胶囊上额外叠加了 `BoxCollider2D`。门层过滤和地形 backfill 重叠判断只处理原胶囊，新增 Box 因此仍会撞击门体，却不被允许触发传送；其默认材质也与玩家零摩擦材质不一致。目标是用一个一致的平底身体碰撞体恢复传送、接地和 backfill 行为，稳定站在平台边缘，并把玩家实例的非位置参数同步到预制体。

## 实施方案

### 1. 统一为根节点单个平底碰撞体

- 修改 `Assets/Scripts/PlayerController2D.cs`：将组件约束、`_col` 和 `Awake` 获取类型从 `CapsuleCollider2D` 改为 `BoxCollider2D`，相关 Inspector 文案统一称为“身体碰撞体”。
- 保留现有 `_col.bounds` 地墙探测与动作系统边界。地面 BoxCast 宽度由 85% 改为完整身体宽度，并用向上的命中法线排除侧墙接触，确保仅剩少量脚底支撑时仍判定接地；墙面探测及跳跃、动量、最大坠落速度逻辑不改。
- 修改 `Assets/Scripts/PortalPair.cs`：`_ignoredPlayerBody` 改为 `Collider2D`，继续对根节点唯一身体碰撞体设置/恢复门层 `excludeLayers`。`OnGateHit` 仍只接受子节点 `Center Point`，不改变传送入口合约。
- 修改 `Assets/Scripts/PortalTerrainCarver.cs`：`playerCapsule` 改为通用 `playerBody`，沿用现有 `Bounds.Intersects` 保守重叠检查和完整启用/清理生命周期，不重写开洞算法。

### 2. 同步预制体并清理场景实例

- 修改 `Assets/Prefabs/Player.prefab`：保留原组件 fileID `3252380885924860862`，将原胶囊替换为 `BoxCollider2D`，尺寸保持 `0.72 × 1.5`、偏移为零、`m_EdgeRadius=0`，沿用原零摩擦材质及全部刚体设置。正值圆角会重新引入底角滑落，因此不添加新碰撞参数。
- 将 `TeatScene` 玩家实例的非 Transform 覆盖同步到资产：`maxFallSpeed=100`、`portalRealignGroundedSpeedMultiplier=1`、SpriteRenderer 排序层 `5 / -1096555287`。保留场景中的这些覆盖和现有 PortalPair 修改；场景位置 `(5.45, 2.67, 0)` 不写入预制体。
- 修改 `Assets/Scenes/TeatScene.unity`：清空玩家 PrefabInstance 的 `m_AddedComponents`，仅删除新增 Box `1141527318` 及其 stripped GameObject `1141527313`。原组件 fileID 保持不变，因此不新增 RemovedComponents，也不影响 `Level01` 的实例覆盖。

### 3. 更新创建入口、测试与现有说明

- 将 `Assets/Tests/PlayMode/PlayTestFixtures.cs`、`PlayerControllerPlayTests.cs`、`LevelTilemapTests.cs` 和 `Assets/Editor/ProjectBuilder.cs` 的玩家碰撞体创建/读取改为同尺寸 Box；禁止执行落后的 ProjectBuilder Rebuild。
- 在玩家 PlayMode 测试中增加窄边缘支撑回归：根节点只有一个身体 Box，平底接触平台边缘时持续接地且位置稳定。复用现有真实穿门和 `Backfill_Toggles_Without_Recarving` 测试验证门层过滤及重叠延迟启用。
- 最小更新 `.trae/documents/player-controller-architecture.md`、`player-controller-modules.md` 及 `contact-momentum-handoff.md` 中已经失效的胶囊组件/探测描述，保留此前最大坠落速度文档和代码修改。

## 验证

1. 检查玩家预制体与两个场景 YAML：组件 fileID 可解析，TeatScene 不再包含新增 Box 对象或 AddedComponents，用户参数和场景 Transform 未被覆盖。
2. 搜索运行脚本、测试和构建入口，确认没有遗留的玩家 `CapsuleCollider2D` 类型依赖；执行 `git diff --check` 并审查最终差异。
3. 运行玩家、传送门、地形 backfill、Tilemap 相关 PlayMode 测试，覆盖边缘接地、跳跃/墙滑、真实穿门和 backfill；若本环境无法启动 Unity，明确报告未运行，不声明通过。
