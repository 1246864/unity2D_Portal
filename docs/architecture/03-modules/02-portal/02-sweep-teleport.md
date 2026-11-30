---
name: portal-sweep-teleport
description: 玩家与运动门的扫掠求交、命中姿态插值、出口位姿、动量、相机和入口豁免冷却。
when_to_use: 修改高速穿越、移动或旋转门、出口速度、传送位置、相机同步或冷却规则时使用。
source: Assets/Scripts/PortalPair.cs、PlayerController2D.cs @ 71bdb0e
---

# 扫掠检测、动量传递与冷却

高速玩家在一个物理步里可能从薄门一侧直接跨到另一侧，运动门也可能主动扫过静止玩家。离散碰撞回调既无法稳定给出这个交点，也不适合已经用层黑名单隔离的玩家与门。当前方案是在 FixedUpdate 中检查“上一物理步到当前物理步”的玩家刚体线段，同时让门姿态参与同一时间区间，而不是事后拿当前门位置猜一次碰撞。

主实现见 [PortalPair.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/PortalPair.cs)，玩家交接见 [PlayerController2D.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/PlayerController2D.cs)。

## 先建立可信的玩家线段

```csharp
Vector2 previousPlayer = _previousPlayerPosition; // 上一 FixedUpdate 的 rb.position
Vector2 currentPlayer = rb.position;              // 当前 FixedUpdate 的 rb.position
int revision = controller.PositionRevision;       // 重生或显式瞬移会递增

if (!_hasPlayerBaseline || _observedPlayerRevision != revision)
{
    _previousPlayerPosition = currentPlayer;      // 跳变只重建基线
    _observedPlayerRevision = revision;
    _hasPlayerBaseline = true;
    return;                                      // 不把旧新位置扫成一条走廊
}

TrySweepingPortals(controller, previousPlayer, currentPlayer);
// 若本步已传送，末尾记录出口 rb.position 和新的 PositionRevision。
```

线段端点是刚体位置，不是 Center Point 的 Transform 位置；`controller.centerPointRadius` 只作为逻辑中心的半径扩大门检测盒。进入扫掠前，双门必须都激活，玩家刚体和控制器必须存在。VelocityBeforePhysics 提供本步物理解算前锁存的进门速度。

## 门姿态与玩家运动共享时间参数

每步先执行 SampleMotion。连续运动时，Current 的线速度由位置差除以 `fixedDeltaTime`，角速度由 DeltaAngle 除以 `fixedDeltaTime`。门被显式标记重定位，或者单步位移超过 `Max(8, PortalHeight * 4)`，就视为非连续变化：Previous 直接改成 Current，本步速度清零，只检查当前位置是否罩住玩家，不连接瞬移前后的门洞。

```csharp
int steps = Mathf.Clamp(
    Mathf.CeilToInt(Mathf.Abs(DeltaAngle(previous.Angle, current.Angle)) / 10f),
    1, 36); // 旋转细分为每段至多约 10°，最多 36 段

for (int i = 1; i <= steps; i++)
{
    float t = i / (float)steps;
    Vector2 segmentEnd = LerpUnclamped(previousPlayer, currentPlayer, t);
    PortalFrameState endState = PortalFrameState.Lerp(previous, current, t);
    PortalFrameState middle = PortalFrameState.Lerp(startState, endState, 0.5f);

    if (SegmentIntersectsGate(segmentStart, segmentEnd, middle,
            height, radius, out float localTime))
    {
        // crossingTime 映射回本物理步的 0~1，并记录线段上的 crossingPoint。
        // 命中门姿态再按 crossingTime 从 Previous 插值到 Current。
    }
}

hitSourceState.LinearVelocity = motion.Current.LinearVelocity;
hitSourceState.AngularVelocity = motion.Current.AngularVelocity;
// 姿态取命中时刻，速度仍取本步测量值，不能随 crossingTime 缩小。
```

A、B 都参与求交时，只保留 crossingTime 最小的可进入门。命中后先插值入口门姿态，再用出口门的 Current 状态执行一次 TeleportAt。若出口此时已经失效，就不传送。

## 求交实际是扩展薄盒，不只是无限平面

```csharp
Vector2 normal = state.Opening;
Vector2 tangent = state.Tangent;
Vector2 gateCenter = state.Position - normal * gateContactOffset;

Vector2 localStart = new Vector2(
    Dot(start - gateCenter, normal), Dot(start - gateCenter, tangent));
Vector2 localEnd = new Vector2(
    Dot(end - gateCenter, normal), Dot(end - gateCenter, tangent));

Vector2 halfSize = new Vector2(
    Max(0.001f, gateThickness) * 0.5f + radius, // 法向半厚加中心半径
    Max(0.01f, height) * 0.5f + radius);        // 切向半门高加中心半径

bool hit = SegmentIntersectsBox(localStart, localEnd, halfSize, out float t);
// 对两个局部轴分别求 near/far，维护 minimum/maximum；
// minimum<=maximum 时相交，intersectionTime=Clamp01(minimum)。
```

这段实现没有额外的法向符号正面过滤，判定依据就是玩家线段是否进入按中心半径扩展后的门盒。修改时不要把旧版“平面求 t 再看法向符号”的描述当成当前契约，也不要靠增加门厚度来掩盖漏检。

## 出口先做镜像映射，再保证安全间距

```csharp
Vector2 sourceOffset = playerPosition - source.Position;
float xOffset = Dot(sourceOffset, source.Right);
float tangentOffset = Dot(sourceOffset, source.Tangent);

Vector2 target = partner.Position
    - partner.Right * xOffset       // 局部 X 镜像：(x,y) 到 (-x,y)
    + partner.Tangent * tangentOffset;

float front = gateThickness * 0.5f
    + controller.centerPointRadius + exitMargin; // 外表面半厚+中心半径+额外边距
float safeExitOffset = Mathf.Max(0f, front - gateContactOffset);
// 碰撞箱向开口反方向后移，所以还要扣除 gateContactOffset。

float targetNormalOffset = Dot(target - partner.Position, partner.Opening);
if (targetNormalOffset < safeExitOffset)
    target += partner.Opening * (safeExitOffset - targetNormalOffset);
// 只把不足的部分推到出口外表面之外，不覆盖原有切线位置。
```

出口安全距离避免中心点在传送后仍落进出口碰撞区域，随后因接触把刚体速度清掉。门的 Transform 旋转只用于映射；玩家物理根节点仍不旋转，VisualRoot 接收出口角并在之后平滑回正。

```csharp
bool sameFacing = source.Facing == partner.Facing;
float playerRelativeAngle = Mathf.DeltaAngle(
    source.Angle, controller.CurrentRotationAngle);
float exitAngle = Mathf.DeltaAngle(0f, sameFacing
    ? partner.Angle - playerRelativeAngle // 同向镜像要反转相对角
    : partner.Angle + playerRelativeAngle);
```

## 动量必须先转相对速度，再加出口门运动

门会平移或旋转时，直接把玩家世界速度做法线翻转并不够。当前算法先扣除入口门在接触点的 PointVelocity，映射这份相对速度，再叠加出口门在最终 target 处的 PointVelocity。这样静止玩家被运动门扫到，以及从旋转门边缘进入，都使用同一套刚体相对运动规则。

```csharp
Vector2 relativeVelocity = incomingVelocity
    - source.PointVelocity(playerPosition); // 扣除入口门的线速度与 ω×r 贡献

float normalSpeed = Dot(relativeVelocity, source.Opening);
float tangentSpeed = Dot(relativeVelocity, source.Tangent);
Vector2 mappedVelocity = partner.Opening * (-normalSpeed) // 进入变穿出，法向取反
    + partner.Tangent * tangentSpeed;                    // 切向分量保留

Vector2 outVelocity = mappedVelocity
    + partner.PointVelocity(target);        // 加回出口门在最终位置的点速度

Vector2 variableJumpDirection = TransformPortalVector(
    controller.VariableJumpDirection, source, partner);
// 剩余长按跳跃方向与速度使用同一法线取反、切线保留规则。
```

玩家外壳先执行 `TeleportWithPortalRotation(target, exitAngle, variableJumpDirection, preserveVelocity)`，该方法清理旧位置状态并安排回正；`preserveVelocity` 为 true 时再调用 `SetPortalExitVelocity(outVelocity)` 提交速度。PortalPair 不直接写 Rigidbody2D.velocity。关闭 preserveVelocity 也会取消旧跳跃驱动，不留下半份旧运动状态。

## 相机必须来自真实受控相机

```csharp
Camera controlledCamera = control != null ? control.GetComponent<Camera>() : null;
Matrix4x4 cameraRelative = controlledCamera != null
    ? playerVisual.worldToLocalMatrix * controlledCamera.transform.localToWorldMatrix
    : Matrix4x4.identity; // 只是缺省局部值，下面不会拿它提交传送

if (controlledCamera != null)
    control.TeleportRelative(playerVisual, cameraRelative, sameFacing);
if (sameFacing && control != null)
    control.ApplySameFacingPortalTeleport(controller); // 协调相机、输入和精灵镜像
```

矩阵来源与后续 TeleportRelative 的目标必须是同一台实际受控相机。缺失相机时宁可不提交相机传送，也不能用单位矩阵伪造一次已记录的相对位姿。

## 冷却按 _cooldownEntry 豁免入口门

```csharp
bool IsPortalCoolingDown(CaptureDisplayGroup portal)
{
    return _cooldown > 0f && portal != _cooldownEntry;
    // _cooldownEntry 是上次入口；它豁免，另一扇即上次出口被限制。
}

if (_cooldown > 0f && _cooldownEntry == source)
{
    _cooldown = 0f;                 // 从上次入口再次成功进入
    _cooldownEntry = null;          // 取消剩余冷却，不重新计时
}
else
{
    _cooldown = Mathf.Max(0f, teleportCooldown); // 默认 0.25 秒
    _cooldownEntry = _cooldown > 0f ? source : null;
}
```

例如玩家从 A 进入、由 B 出来，记录的是 `_cooldownEntry=A`。A 可以立即再次进入，B 在冷却内被扫掠跳过；若这次确实从 A 成功传到 B，旧冷却被清除。普通 Update 只递减剩余时间，归零时清空入口引用。这个规则防止刚出门的中心点立刻触发回传，又不把双门一起锁死。

## 当帧收尾与延迟刷新

传送前先完成双门连接渐显、停止双门旧开门动画，再只重播本次 source 的开门动画。TeleportAt 末尾记录出口玩家基线，设置 `_forceCapture`，并立即重新仲裁透明度，让出口门当帧恢复正确 alpha。真正的双门 CaptureNow 与 ApplyHalfCrop 在 LateUpdate 一起执行，避免残留传送前画面。

上一篇：[PortalPair 总控](01-portal-pair.md) · 下一篇：[成像显示与透明仲裁](03-capture-display.md)
