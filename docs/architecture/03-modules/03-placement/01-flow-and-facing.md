---
name: portal-placement-flow-facing
description: PortalPair 射击调度、PortalPlacementSystem.TryPlace 顺序、同色预检和双模式朝向公式。
when_to_use: 修改放门调用链、失败回滚、同色或异色命中、离墙偏移或 placementModeAngleN 时使用。
source: Assets/Scripts/PortalPair.cs、PortalPlacementSystem.cs、PortalProjectile.cs @ 71bdb0e
---

# 放门主流程与朝向决策

PortalPlacementSystem 把一次已经确认可尝试的射线命中变成门的位置、旋转、Facing 和开门表现。它是 sealed 纯 C# 类，不挂 GameObject，也没有自己的 Update；PortalPair 在 Awake 中保存一个实例并传入 owner。这样既能复用同一套表面算法，又不会让放门逻辑脱离门对生命周期自行运行。

源码：[PortalPlacementSystem.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/PortalPlacementSystem.cs) 与 [PortalPair.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/PortalPair.cs)。

```csharp
sealed class PortalPlacementSystem
{
    const float SurfaceEpsilon = 0.001f; // 零法线之外的平面与几何容差
    const float ProbeDistance = 0.05f;   // 连续表面短射线参数
    readonly PortalPair _owner;          // 唯一门对状态来源
    readonly RaycastHit2D[] _probeHits = new RaycastHit2D[16];
}
```

## PortalPair 负责射击调度，不是 Placement 自己发射

TryPlacePortal 先排除无效 side、无玩家或控制器、零长度方向和空层掩码。有效地形层为 `groundMask & ~portalContactMask`，射击层再追加 GateLayer 8。最近命中查询会排除玩家自身及子对象和 foreign gate，避免视觉子弹或放门被无关碰撞体截走。

```csharp
bool PortalPair.TryPlacePortal(side, origin, mouseTarget)
{
    if (!TryFindNearestPlacementHit(origin, direction, shotFilter, out originalHit))
    {
        Launch(side, origin, ResolveMissEnd(), emitImpactOnArrival: false);
        return false;                       // 未命中仍有视觉，但不产生撞墙粒子
    }

    Action oppositeHitFlash = ResolveOppositeHitFlash(side, originalHit.collider);
    bool placed = false;
    if (CanAttemptPlacementFromHit(side, originalHit))
    {
        bool ready = CheckSurfaceBeforeClosing(side, originalHit, shotFilter,
            out bool hitSamePortal);
        if (ready || hitSamePortal)
        {
            ClosePortalForPlacement(side); // 只有预检通过或确认同色旧门才关闭
            Physics2D.SyncTransforms();
            if (ReRaycastWithTerrainOnly(out placementHit) &&
                CanAttemptPlacementFromHit(side, placementHit))
                placed = TryPlace(side, placementHit, terrainFilter);
        }
    }

    Launch(side, origin, originalHit.point, true, oppositeHitFlash);
    return placed;                          // 不等待子弹，子弹缺失也不改这个值
}
```

CanAttemptPlacementFromHit 会拒绝目标侧之外的另一色门，并要求 CanPlaceOnSurface。异色命中因此不进入关旧门或 TryPlace，只把对应门的 PlayOppositeHitFlash 留作回调。回调只在子弹 Arrive 中进入撞墙粒子播放分支后执行，不能在射线检测当帧抢先播放。

## TryPlace 的写入顺序

```csharp
public bool TryPlace(CaptureGroupSide side, RaycastHit2D hit, ContactFilter2D filter)
{
    CaptureDisplayGroup group = _owner.GetGroup(side);
    if (group == null) return false;
    if (hit.normal.sqrMagnitude <= 0.00000001f) return false;
    Vector2 normal = hit.normal.normalized;
    Vector2 surfacePosition = hit.point;

    Tilemap tilemap = hit.collider?.GetComponentInParent<Tilemap>();
    if (tilemap != null)
    {
        if (!TryFitContinuousSurface(side, hit, filter, tilemap, normal,
                ref surfacePosition, out _)) return false; // 此时尚未改门状态
    }
    else if (!CanPlaceOnSurface(side, hit)) return false;

    float offset = Mathf.Max(0f, _owner.placementSurfaceOffset); // 默认 0.1
    Vector3 targetPosition = surfacePosition + normal * offset;
    targetPosition.z = group.transform.position.z;              // 保留原门世界 Z

    PortalFacing nextFacing = DecideFacingAfterPosition(normal, targetPosition);
    Quaternion targetRotation = RotationWhoseOpeningEquals(normal, nextFacing);

    group.Facing = nextFacing;                 // 先更新全部朝向视觉状态
    group.transform.SetPositionAndRotation(targetPosition, targetRotation);
    _owner.NotifyPortalRelocated(group);       // 标记下一步按瞬移处理
    if (!group.gameObject.activeSelf)
        group.gameObject.SetActive(true);      // OnEnable 登记地形、同步连接并开门
    else
    {
        _owner.SetPortalTerrainState(group, true);
        group.PlayOpenAnimation();             // 已激活门显式重播
    }
    _owner.RequestCaptureRefresh();            // LateUpdate 双门重拍
    return true;
}
```

所有可能失败的表面计算都发生在 Facing、Transform、Notify 和动画之前。位置修正完成后才决定朝向，是因为模式二需要以最终门中心计算玩家相对方位；提前用原始命中点会在 Clamp 后得到不同答案。SetActive(true) 必须保留 OnEnable 的统一登记路径，不能另写一套只播动画的激活逻辑。

## 30° 双模式划分

切线固定取 `(-normal.y,normal.x)`，wallAngle 是这条切线的世界角度并用 Repeat 归到 0~360°。默认 `placementModeAngleN=30°`，运行时还会 Clamp 到 0~90°。

```csharp
bool IsModeOne(Vector2 normal)
{
    Vector2 tangent = new Vector2(-normal.y, normal.x);
    float wallAngle = Mathf.Repeat(
        Mathf.Atan2(tangent.y, tangent.x) * Mathf.Rad2Deg, 360f);
    float n = Mathf.Clamp(_owner.placementModeAngleN, 0f, 90f); // 默认 30°
    return (wallAngle >= n && wallAngle <= 180f - n) ||
           (wallAngle >= 180f + n && wallAngle <= 360f - n);
    // n=30：模式一为 [30,150] 与 [210,330]，其余按地面/天花板模式二。
}

PortalFacing nextFacing = normal.x < 0f
    ? PortalFacing.Left : PortalFacing.Right;
// 模式一按法线 X 符号选边，让门的本地 +Y 朝墙面高处。
```

模式二先用玩家在最终门中心切线两侧的投影决定朝向。投影落在 `[-SurfaceEpsilon,+SurfaceEpsilon]` 的死区时保留由 normal.x 得到的初值。

```csharp
Vector2 toPlayer = (Vector2)_owner.player.position - (Vector2)targetPosition;
float playerProjection = Vector2.Dot(toPlayer, tangent);
if (playerProjection > SurfaceEpsilon) nextFacing = PortalFacing.Left;
else if (playerProjection < -SurfaceEpsilon) nextFacing = PortalFacing.Right;

CaptureDisplayGroup other = _owner.GetGroup(Other(side));
if (other != null && other.gameObject.activeInHierarchy &&
    !IsModeOne(other.OpeningDirection))
{
    nextFacing = other.Facing == PortalFacing.Left
        ? PortalFacing.Right : PortalFacing.Left; // 双模式二互斥覆盖玩家方位
}
```

双门互斥只覆盖“另一门激活且也是模式二”的情况，避免同向门镜像规则破坏地面/天花板成像。模式一门不参与这个覆盖。

## Facing 最后变成世界开口等于法线的旋转

```csharp
float normalAngle = Mathf.Atan2(normal.y, normal.x) * Mathf.Rad2Deg;
float targetAngle = nextFacing == PortalFacing.Left
    ? normalAngle - 180f                       // Left 的本地开口为 -X
    : normalAngle;                             // Right 的本地开口为 +X
Quaternion targetRotation = Quaternion.Euler(
    0f, 0f, Mathf.DeltaAngle(0f, targetAngle));
// 两种分支的世界 OpeningDirection 都等于 normalized hit.normal。
```

## 同色重放必须先预检再关旧门

CheckSurfaceBeforeClosing 与 TryPlace 共用 TryFitContinuousSurface，但职责不同。它先取 Tilemap，非 Tilemap 直接 ready=true。只有 Tilemap 路径才继续检查目标侧门表面：命中本侧门时 ready=false 且 `hitSamePortal=true`；其他 Tilemap 命中先归一化法线并尝试完整连续面。两种结果都能让 PortalPair 明确决定是否关闭旧门。

```csharp
bool ready = CheckSurfaceBeforeClosing(side, hit, filter, out bool hitSamePortal);
// ready=true、hitSamePortal=false：表面可放，可以关闭旧门后重射线。
// ready=false、hitSamePortal=true：旧门自身或延伸遇同色门，可关闭并恢复其地形。
// ready=false、hitSamePortal=false：法线、资格或长度失败，旧门保持原样。
```

TryFit 的延伸扫描遇到同色门也会给出 hitSamePortal=true，遇到异色门则只是普通失败。异色子弹命中另一色门时不关闭或移动任何门，仅保留子弹到达后的撞墙表现和条纹噪音闪光。纯 C# 分离的价值正在这里：两种入口共享几何答案，但是否先关旧门的副作用由 PortalPair 明确控制。

上一篇：[放门系统导航](README.md) · 下一篇：[连续表面检测](02-continuous-surface.md)
