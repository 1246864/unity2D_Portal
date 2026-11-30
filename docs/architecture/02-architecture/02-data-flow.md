---
name: architecture-data-flow
description: 移动、放门、传送三条主链路，以及门姿态和相机请求的数据结构与同步点。
when_to_use: 追踪输入到物理或渲染的传播、修改传送契约、排查同帧状态不一致时使用。
source: Assets/Scripts @ 71bdb0e
---

# 数据流

这个项目的数据流按“设备输入由总控解释、领域层计算规则、子系统完成算法、表现层显示结果”组织。需要同帧一致的数据不重复读取场景，而是做成快照；需要跨生命周期执行的数据不拆成多个 pending 字段，而是封装成一次性请求。

主入口分别位于 [PlayerControlManager.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/PlayerControlManager.cs)、[PlayerController2D.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/PlayerController2D.cs) 和 [PortalPair.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/PortalPair.cs)。

## 移动与跳跃

```csharp
void Update()
{
    // PlayerControlManager 独占设备输入，并处理持久/按住两种水平反转。
    player.SubmitDeviceInput(horizontal, jumpDown, jumpUp);
}

void FixedUpdate()
{
    TickTimersAndProbeContacts();
    ResolveActionSystem();       // PlayerActionSystem 或 PhysicsActionSystem
    _activeActions.Tick(dt);     // 整个物理步只 Tick 一次
    body.velocity = new Vector2(vx, vy);
}
```

输入在 Update 采集，物理在 FixedUpdate 应用，两个时钟不能混用。横向速度由输入和动作系统决定，纵向速度由重力与跳跃决定；二者完全解耦，外部动量不会被输入速度上限顺便截断。

## 放门

```csharp
void DispatchPortalPlacementInput()
{
    if (!MouseButtonPressed(0)) return;
    if (!TryBeginPortalShot(A)) return; // A/B 同色冷却独立
    portalPair.TryPlacePortal(A, origin, target);
}

void TryPlacePortal(...)
{
    RaycastHit2D hit = Raycast(...);
    _placementSystem.TryPlace(side, hit, filter);
    // TryFitContinuousSurface → 决定 Facing/Rotation → 设置 Transform
    // → NotifyPortalRelocated → 开门动画与捕获刷新
    _projectileSystem.Launch(...); // 可选视觉，不决定业务结果
}
```

放门逻辑在调用当帧完成，不等待子弹抵达。子弹只负责飞行、拖尾和命中表现；即使预制体为空，也不应改变放门结果。

## 传送

```csharp
void PortalPair.FixedUpdate()
{
    SampleMotion(_motionA, dt);
    SampleMotion(_motionB, dt);
    TrySweepingPortals(controller, previousPlayer, currentPlayer);
    // 玩家位移线段与门框求交，选择最早命中的门。
}

void TeleportAt(...)
{
    ResolveExitPositionVelocityAndAngle();
    controller.TeleportWithPortalRotation(...); // 先完成玩家位姿映射
    controller.SetPortalExitVelocity(velocity); // 由玩家外壳接收出口运动
    cameraController.TeleportRelative(...);      // 只登记一次请求
    RequestDoubleCaptureAndHalfCrop();           // 当帧强制双门重拍
    SetExitCooldown();
}

void CameraController2D.LateUpdate()
{
    TryApplyPendingTeleport(out context);
    // Decompose2D 相对矩阵；同向门镜像；应用相机位姿。
    activeBehavior.OnTeleported(context); // 映射跟随速度、前瞻和角速度
}
```

相机请求必须到 LateUpdate 才消费，保证玩家先完成位姿映射，普通跟随不会反过来覆盖传送。传送当帧强制双门重拍并重新半屏裁剪，避免旧画面残留。

## 门姿态快照 PortalFrameState

```csharp
struct PortalFrameState
{
    Vector2 Position;        // 门中心世界坐标
    float Angle;             // 物理根节点 Z 旋转
    float FacingSign;        // +1 右，-1 左
    Vector2 LinearVelocity;  // 线速度
    float AngularVelocity;   // 角速度，度/秒

    Vector2 Right   => DirectionFromUp(Angle - 90);
    Vector2 Tangent => DirectionFromUp(Angle);
    Vector2 Opening => DirectionFromUp(Angle + FacingSign * -90);

    static PortalFrameState Lerp(from, to, t);
    Vector2 PointVelocity(Vector2 point); // 线速度加旋转造成的接触点速度
}
```

PortalPair 每个 FixedUpdate 用 `SampleMotion` 为 A/B 各采样一次。扫掠检测、动量传递、相机传送和地形开洞消费同一步快照，不能各自直读 Transform 得到不同姿态。

```csharp
sealed class PortalMotion
{
    CaptureDisplayGroup Group;
    Rigidbody2D Body;
    PortalFrameState Previous;
    PortalFrameState Current;
    bool HasPrevious;
    bool RelocationPending;       // 刚发生重定位
    bool DiscontinuousThisStep;   // 本步按瞬移处理，不跨旧位置插值
}
```

Previous 与 Current 配对，用来插值扫掠命中时刻的门姿态；`DiscontinuousThisStep` 防止把放门瞬移误当成一段连续运动。

## 相机请求与上下文

```csharp
readonly struct CameraTeleportRequest
{
    Transform PlayerVisual;       // 玩家显示节点是参照系
    Matrix4x4 RelativeTransform;  // 相机相对 PlayerVisual 的矩阵
    bool MirrorRelative;          // 同向门是否镜像
}

struct CameraTeleportContext
{
    Transform PlayerVisual;
    Matrix4x4 VectorTransform;    // 位置速度等向量的线性映射
    bool MirrorRelative;
}
```

`CameraTeleportRequest` 不可变、单次登记、LateUpdate 消费。不能先写 `pendingAngle`，再写 `pendingPosition` 和 `pendingMirror`，也不能在没有请求时直接改相机状态。

`TryApplyPendingTeleport` 生成 `CameraTeleportContext`，再交给 `CameraBehavior2D.OnTeleported`。CameraFollow2D 用 `VectorTransform` 变换跟随速度，同时按同一镜像规则处理前瞻和相对角速度。实现见 [CameraController2D.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/CameraController2D.cs) 与 [CameraFollow2D.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/CameraFollow2D.cs)。

## 同步点与不变式

```yaml
Awake: PortalPair 同步玩家 excludeLayers、门碰撞箱和 View 配置
门 OnEnable: CaptureDisplayGroup 登记地形、同步连接并处理开门状态
放门当帧: PortalPlacementSystem 设置位置/朝向，PortalPair 失效快照并协调开洞与捕获
传送当帧: PortalPair 映射玩家、登记相机请求、请求双门重拍并设置冷却
传送 LateUpdate: CameraController2D 应用相机位姿，CameraFollow2D 同步速度、前瞻和角度状态
门移动或旋转: PortalPair 更新快照，PortalTerrainCarver 按需重切
```

正常依赖保持“总控到领域到子系统到表现”；反向结果通过门面或回调传递。CaptureDisplayGroup 通过 PortalPair 提供的接口报告碰撞，不直接改对方内部字段。凡同帧必须一致的数据走快照，凡一次完成的跨阶段操作走不可变请求。

上一篇：[分层架构](01-layering.md) · 下一篇：[横切关注点](03-cross-cutting.md)
