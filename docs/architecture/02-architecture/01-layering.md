---
name: architecture-layering
description: 设备、总控、领域、子系统和表现五层的职责、允许调用与模块所有权。
when_to_use: 新增功能、移动职责、审查跨模块依赖或判断字段应放在哪里时使用。
source: Assets/Scripts @ 71bdb0e
---

# 分层架构

项目用五层限制依赖方向，目的不是把简单功能拆散，而是避免输入、玩家、门和相机互相改内部状态。上层把意图交给下层，下层通过明确的门面回传结果；表现层只显示已经算好的状态，不另存一套业务真相。

## 五层各管什么

```csharp
// L0 设备层：Unity 提供的原始能力
Input.GetKey(...); Input.mousePosition;
Physics2D.Raycast(...); Physics2D.BoxCast(...); Physics2D.Overlap...;
Tilemap.GetTile(...);

// L1 总控层：原始输入与跨系统操作的唯一门面
class PlayerControlManager : CameraController2D { }
// 独占设备输入、注册激活相机行为、处理复合镜像、维护 A/B 同色冷却。

// L2 领域层：业务状态与规则的唯一权威
class PlayerController2D : MonoBehaviour { }
class PortalPair : MonoBehaviour { }

// L3 子系统层：被领域层或总控层委托的具体算法
PlayerActionSystem / PhysicsActionSystem;
PortalPlacementSystem;
PortalProjectileSystem / PortalProjectile;
PortalTerrainCarver;
CaptureDisplayGroup / RegionSnapshotCamera;
CameraBehavior2D / CameraFollow2D;

// L4 表现层：不持有业务状态，可换皮而不改规则
SpriteRenderer / ParticleSystem / SpriteMask / Shader;
```

L0 的原始输入不向 L1 之外的代码开放，但物理查询和瓦片数据由对应领域算法使用。L1 把“一次输入扇出给多个消费者”的工作集中起来，避免同一个按键在不同模块里得到不同解释。

## 总控与领域边界

[PlayerControlManager.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/PlayerControlManager.cs) 继承 [CameraController2D.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/CameraController2D.cs)。它读取设备、决定激活的 `CameraBehavior2D`，并在同向门传送时一次协调相机镜像、输入反转和精灵翻转。

[PlayerController2D.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/PlayerController2D.cs) 负责玩家空中、贴墙和传送状态；[PortalPair.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/PortalPair.cs) 负责门是否激活、姿态快照、传送和冷却。二者不直接读取设备输入，不直接操作 Sprite 颜色。

“领域层不直接调相机 API”要按门面理解：PortalPair 可以登记 `CameraController2D.TeleportRelative` 请求，也可以通过 `PlayerControlManager.ApplySameFacingPortalTeleport` 请求复合操作，但不能改写相机的内部跟随字段或投影状态。

## 子系统委托关系

```csharp
// PlayerController2D
_playerActions.Tick(dt);   // PlayerActionSystem：地面移动、贴墙、墙滑
_physicsActions.Tick(dt);  // PhysicsActionSystem：空中、跳跃、动量缓存

// PortalPair
_placementSystem.TryPlace(...); // 连续表面与朝向决策
_projectileSystem.Launch(...);  // 对象池与子弹视觉
_terrainCarver.RefreshNow();    // 地形开洞
// CaptureDisplayGroup × 2：单门成像显示；RegionSnapshotCamera：捕获

// CameraController2D
activeBehavior.OnTeleported(context); // CameraFollow2D 等行为实现
```

`PlayerActionSystem`、`PhysicsActionSystem` 和 `PortalPlacementSystem` 是纯 C# 内部算法；`CaptureDisplayGroup`、`RegionSnapshotCamera`、`PortalProjectileSystem`、`PortalTerrainCarver` 等仍是 MonoBehaviour，不能笼统地把所有子系统当成无 Unity 生命周期的普通类。

子系统之间禁止越过所有者直接调用。例如 `PortalProjectile` 不直接调 `CaptureDisplayGroup`，`CaptureDisplayGroup` 不直接修改 PortalPair 字段；跨模块结果应由 PortalPair 或 PlayerControlManager 中转。

## 允许的调用形状

```csharp
// L1 → L2
player.SubmitDeviceInput(horizontal, jumpDown, jumpUp);
portalPair.TryPlacePortal(side, origin, target);

// L2 → L3
_activeActions.Tick(dt);
_placementSystem.TryPlace(side, hit, filter);

// L2 → L1，仅限公开门面
playerControl.ApplySameFacingPortalTeleport(controller);
cameraController.TeleportRelative(playerVisual, relative, mirror);

// L3 → L4：提交精灵、粒子、遮罩和材质参数，不回写业务状态。
```

禁止 PlayerController2D 或 PortalPlacementSystem 读取原始输入，禁止 CaptureDisplayGroup 直接改 PortalPair 字段，也禁止 PortalProjectile 绕过 PortalPair 操作另一子系统。

## 修改时的所有权判断

涉及输入的代码只能进入 PlayerControlManager；涉及相机状态只能通过 CameraController2D 或 CameraBehavior2D 的 API。新增玩家跨系统状态应放在 PlayerController2D，内部动作模块通过 `Owner` 使用外壳状态，而不是两边各存一份。

门的 Transform 只能由 PortalPair 或其委托的 PortalPlacementSystem 按流程修改，随后必须调用 `NotifyPortalRelocated` 让运动快照按瞬移处理。新增门级参数集中在 PortalPair，不能在 CaptureDisplayGroup 重复维护同名真相。

## 收益与代价

单一输入入口解决状态不一致，`CameraTeleportRequest` 解耦玩家和相机，`PortalFrameState` 保证同一步门姿态一致，透明仲裁集中在 PortalPair 避免双门跳变。纯 C# 动作与放门算法也能独立实例化，便于测试。

代价是文件增多，一个职责需要跨文件阅读；即便加特效，也可能穿过总控、领域和表现几层。修改前必须先确认所有权，不能用“直接拿到引用改一下”绕过这些边界。

上一篇：[场景拓扑与执行顺序](../01-overview/03-scene-topology.md) · 下一篇：[数据流](02-data-flow.md)
