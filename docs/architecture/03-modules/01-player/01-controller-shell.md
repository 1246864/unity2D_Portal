---
name: player-controller-shell
description: PlayerController2D 的职责、物理结构、参数、FixedUpdate 顺序和对外契约。
when_to_use: 修改玩家输入、跳跃仲裁、动作系统切换、传送入口或显示节点时使用。
source: Assets/Scripts/PlayerController2D.cs @ 71bdb0e
---

# 玩家外壳 PlayerController2D

PlayerController2D 是玩家系统唯一的协调者。它保存参数和跨系统状态，决定什么时候起跳、什么时候切换动作系统，也负责传送和重生。具体怎么移动由 PlayerActionSystem 与 PhysicsActionSystem 求解，所以它不是把所有公式都塞在一起的上帝类。

源码：[PlayerController2D.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/PlayerController2D.cs)

## 物理与显示为什么分开

物理根节点始终不旋转，刚体使用 Dynamic、Continuous 和 Interpolate。根节点上的 PolygonCollider2D 是平底圆头形状，平底让角色站在边缘时不会滑落，圆头让角色顶到天花板倒角时可以横向纠偏。不要把它拆成多个参与物理解算的身体碰撞体，否则传送和坠落判定会变复杂。

```csharp
const float BodyHalfWidth = 0.36f;
const float BodyBottomY = -0.75f;
const float BodyTopY = 0.75f;
const float HeadCenterY = BodyTopY - BodyHalfWidth;
const int HeadArcSegments = 16; // 头顶圆弧用 16 段近似
```

运行时还会创建 Center Point。它带一个半径为 `0.08` 的 CircleCollider2D，给薄门扫掠检测提供玩家中心，也给出口安全距离提供半径。它不参与普通物理解算。

Player Visual 同样在运行时创建。它复制根节点的 SpriteRenderer 属性，随后禁用根节点渲染，避免画两份。只有 Visual 参与传送旋转和 flipX；物理根节点不能跟着门旋转。

## 参数就是手感配置

下面按实际字段名汇总默认值。Inspector 中使用中文名，场景覆盖值可能不同。

```csharp
// 水平移动
float moveSpeed = 9f;                    // 水平目标速度
float groundAcceleration = 100f;
float groundDeceleration = 100f;
float airAcceleration = 65f;             // 还要乘剩余空中权限
float physicsHorizontalDeceleration = 12f; // 0 表示关闭
float inputSpeedLimit = 24f;             // AD 增速上限，不是总速度硬上限

// 离地后的空中权限
float airControlFullTime = 0.3f;         // 这段时间内权限完整
float jumpAirControlEndTime = 0.8f;      // 跳跃离地到这里权限归零

// 跳跃与重力
float jumpHeight = 6.2f;
float playerHeight = 1.5f;
float coyoteTime = 0.1f;
float jumpBufferTime = 0.12f;
float variableJumpTime = 0.2f;
float riseGravityMultiplier = 0.85f;
float jumpHorizontalBoost = 4f;
float apexVelocityThreshold = 8.5f;
float apexGravityMultiplier = 0.5f;
float maxFallSpeed = 24f;

// 墙面
float wallCheckDistance = 0.12f;
float wallJumpHeight = 4.8f;
float wallSlideStartSpeed = 4f;
float wallSlideTime = 1.2f;
float highSpeedWallBrakeAcceleration = 380f;
float wallJumpForceTime = 0.24f;

// 接触检测与纠正
LayerMask groundMask = 1 << 6;
LayerMask portalContactMask = 1 << 8;    // 探测时要排除
float groundCheckDistance = 0.15f;
float maxStepUpHeight = 0.2f;            // 允许范围 0 到 0.2
float headCorrectionMaxDistance = 0.24f; // 允许范围 0 到 0.36

// 重生、传送与显示
float fallLimitY = -12f;
float centerPointRadius = 0.08f;
Transform visualRoot = null;              // 留空则自动创建
float portalRealignSpeed = 80f;
AnimationCurve portalRealignCurve = AnimationCurve.EaseInOut(...);
float portalRealignFallSpeedForMaxBoost = 12f;
float portalRealignMaxFallSpeedMultiplier = 3f;
float portalRealignGroundedSpeedMultiplier = 6f;

// 接触缓存与输入
float highSpeedContactRetentionTime = 0.1f;
float wallSlideReleaseFadeTime = 0.3f;
bool invertHorizontalInput = false;       // 持久反转水平输入
```

空中权限、墙滑和头顶纠偏的公式放在 [双动作模块](02-action-physics-systems.md)，本篇只说明外壳拥有这些配置。

## 生命周期顺序

Awake 先缓存刚体、碰撞体和出生点，再创建两套动作系统。初始系统必须是 PlayerActionSystem，并完成一次 Enter。之后创建 Visual、设置连续碰撞、创建 Center Point。

Update 不写物理。它只推进 `AdvancePortalRealign`，修改 `visualRoot.localRotation`，并在有水平输入时更新 flipX。

下面是 FixedUpdate 的顺序表达，重点是调用关系，不是可直接运行的源码：

```csharp
void FixedUpdate()
{
    TickTimers(dt);          // 土狼、跳跃缓冲、墙跳方向锁
    ProbeContacts();         // 排除门层，探地面和左右墙
    TickContactTimers(dt);   // 地面时间、高速落地、撞墙缓存、松键淡出

    if (!TryConsumeBufferedJump())
        ResolveActionSystem(); // 跳跃优先，避免起跳前错误交接

    _activeActions.Tick(dt);   // 整个物理步只调用一次
    RespawnIfFallen();
    VelocityBeforePhysics = _rb.velocity; // 留给扫掠传送和撞墙锁存
}
```

物理动作系统激活时，ProbeContacts 会先刷新跳跃相位。接触检测使用 `groundMask & ~portalContactMask`；地面 BoxCast 写入 IsGrounded、土狼计时和地面法线，随后先右后左探测墙面。地面交接会清掉墙缓存和淡出，所以它必须先于本步运动求解。高速落地保留期只衰减 X，不改 Y，也不改变交接时机。

## 对外契约

```csharp
// PlayerControlManager 每帧提交设备输入；internal 表示只允许程序内部协作
internal void SubmitDeviceInput(float horizontal, bool jumpDown, bool jumpUp);
internal void ClearDeviceInput();

// PortalPair 使用完整重载；简化重载默认保留速度与剩余跳跃驱动
public float TeleportWithPortalRotation(Vector2 position, float exitAngle);
public float TeleportWithPortalRotation(Vector2 position, float exitAngle,
    Vector2 variableJumpDirection, bool preserveJumpProgress);
public void SetPortalExitVelocity(Vector2 velocity);
public void MirrorSpriteHorizontally();

// 其他模块读取，但不能绕过所有者直接改内部状态
public bool IsGrounded { get; }
public bool IsRealigning { get; }
public Transform VisualRoot { get; }
public Collider2D CenterPoint { get; }
public Vector2 VelocityBeforePhysics { get; }
public Vector2 VariableJumpDirection { get; }
public float CurrentRotationAngle { get; }
public bool IsHorizontalInputInverted { get; }
internal int PositionRevision { get; } // 显式瞬移或重生时递增
```

TeleportCore 清旧接触和位置状态，但不重置当前动作系统与空中权限进度。SetPortalExitVelocity 只接收已经映射好的出口速度，不再决定动作系统；PortalPair 不能绕过它直接写刚体。

刚体、碰撞体、原始输入、跳跃缓冲、土狼时间、方向锁和地墙接触都归外壳所有。普通墙滑状态归 PlayerActionSystem，跳跃相位和空中时间归 PhysicsActionSystem。撞墙缓存放在外层，是因为撞墙和缓存结束可能发生在不同动作系统里；如果两边各存一份，交接时就会出现不一致。

双动作系统比一个大枚举状态机更适合这里：地面与墙贴逻辑、空中与跳跃逻辑各自内聚，切换固定走“旧 Exit → 替换引用 → 新 Enter”，不会留下半切换状态。FixedUpdate 的顺序也属于契约，不能为了局部方便随意交换。

上一篇：[玩家系统导航](README.md) · 下一篇：[双动作模块](02-action-physics-systems.md)
