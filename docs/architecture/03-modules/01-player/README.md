---
name: player-system
description: 玩家系统的模块边界、阅读入口，以及运动、输入、相机和传送之间的核心契约。
when_to_use: 准备修改玩家移动、跳跃、设备输入、传送表现或定位玩家相关源码时使用。
source: main @ 71bdb0e
---

# 玩家系统

玩家系统把“怎么动”“谁来输入”和“传送时显示成什么样”分开处理。修改时不要只找一个移动脚本改到底：运动求解在双动作系统里，原始设备输入在总控里，外壳则保存共享状态并安排两者的调用顺序。

## 三个协作角色

`PlayerController2D` 是唯一的玩家协调者和对外门面。它持有刚体、身体碰撞体、输入、跳跃缓冲、地墙接触、动量缓存和动作系统引用，也负责传送、重生与显示节点回正。具体每步怎么写速度，由它内部的 `PlayerActionSystem` 和 `PhysicsActionSystem` 完成。

源码：[PlayerController2D.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/PlayerController2D.cs)

`PlayerActionSystem` 负责地面移动、斜坡速度转换、低台阶爬升和主观推墙后的墙滑。`PhysicsActionSystem` 负责空中与跳跃、空中权限衰减、高速地墙接触的动量保留、松键墙滑淡出以及上升倒角纠偏。两套系统都是外壳里的私有嵌套类，不能单独挂到 GameObject 上。

`PlayerControlManager` 独占键盘和鼠标采集，同时继承 `CameraController2D`。它把 A/D/Space 提交给玩家，把鼠标左右键分发给放门流程，并集中协调同向门传送时的相机镜像、输入反转和精灵翻转。A/B 同色发射冷却也在这里计时。

源码：[PlayerControlManager.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/PlayerControlManager.cs)

## 按任务进入子文档

要改组件结构、参数、FixedUpdate 顺序、跳跃仲裁或对外 API，先读 [玩家外壳](01-controller-shell.md)。要改横向速度、空中控制、墙滑、台阶、倒角或高速接触缓存，读 [双动作模块](02-action-physics-systems.md)。要改设备输入、鼠标世界坐标、发射冷却或镜像协调，读 [玩家总控](03-control-manager.md)。

这些文档描述的是声明处默认值和代码行为。场景或预制体的 Inspector 覆盖值可能不同，调手感时应同时检查实际实例。

## 不能拆散的运动契约

同一物理步只有一个 `_activeActions` 写常规运动。切换固定为旧 `Exit()`、替换引用、新 `Enter()`，起跳由外壳优先仲裁；两个动作系统不能并行 Tick，也不能各自探测地墙或私自决定交接。

横向 X 与纵向 Y 分开求解。`inputSpeedLimit = 24` 只阻止 AD 在 24 之上继续增加 `|X|`，不是刚体总速度硬上限，所以跳跃助推、传送速度和外部物理动量不能被它随手 Clamp。高速落地与撞墙缓存共用 `0.1s` 保留时间，但两套状态机不能混成普通墙滑。

```csharp
// 每步的归属关系，顺序不可随意交换
ProbeContacts();             // 外壳统一探测地面与真实地形墙
TickContactTimers(dt);       // 更新落地、高速撞墙与淡出状态
ResolveActionSystem();       // 未被起跳消费时，决定唯一的动作系统
_activeActions.Tick(dt);     // 当前步只执行一次常规运动求解
```

手感参数也按这套边界读取，而不是由输入总控复制一份。修改默认值前先确认它影响的是输入宽容、运动求解还是接触保留。

```csharp
float coyoteTime = 0.1f;              // 离地后仍可普通跳
float jumpBufferTime = 0.12f;         // 跳跃预输入保留
float variableJumpTime = 0.2f;        // 长按维持上升
float airControlFullTime = 0.3f;      // 完整空中权限
float jumpAirControlEndTime = 0.8f;   // 跳跃权限归零
float highSpeedContactRetentionTime = 0.1f;
float wallSlideReleaseFadeTime = 0.3f;
float maxStepUpHeight = 0.2f;
```

## 对外状态由外壳统一提供

其他模块可以读取状态和调用公开入口，但不能绕过外壳直接改两套动作系统的内部字段。撞墙缓存放在外壳而非某一个动作系统里，就是为了跨交接保持一致。

```csharp
bool grounded = controller.IsGrounded;
bool physicsActive = controller.IsPhysicsActionActive;
float authority = controller.AirControlAuthority;
Collider2D center = controller.CenterPoint;          // 薄门扫掠与出口安全距离
Vector2 beforePhysics = controller.VelocityBeforePhysics;
Transform visual = controller.VisualRoot;            // 只旋转显示，不旋转物理根

controller.SetHorizontalInputInverted(inverted);     // 持久输入反转
controller.SetPortalExitVelocity(exitVelocity);      // 只接收映射后的出口速度
controller.MirrorSpriteHorizontally();               // 只翻转精灵 flipX
```

传送和重生可以在常规 Tick 外写位置与速度，但不是另一套并行运动系统。接触纠正则是不经过传送核心的小范围位置修正，两者不能混用 `PositionRevision` 的语义。

## 输入与显示的边界

原始 `Input.GetKey`、`Input.GetMouseButton`、鼠标位置和滚轮读取集中在 `PlayerControlManager`。外壳只接收已经采集好的输入；程序接管移动时，设备提交不会覆盖外部命令。持久输入反转通过总控写入外壳，临时反转只服务于当前仍按住的设备方向。

物理根节点始终不旋转，传送门旋转和 flipX 只作用于 Player Visual。`PortalPair` 决定出口位姿与速度，但不直接分散操作相机、输入和精灵；同向门的复合镜像统一交给总控的 `ApplySameFacingPortalTeleport`。

## 与其他模块的关系

`PlayerController2D` 依赖 Unity Physics2D 和地形接触层，向 `PortalPair` 提供 Center Point、物理步前速度、传送入口及显示根节点。`PlayerControlManager` 依赖玩家、`PortalPair` 和相机基类；`PortalPair` 在同向传送时反向调用总控完成镜像协调。放门结果与子弹视觉独立，不应把发射冷却或子弹抵达当成玩家运动状态。

上一篇：[横切关注点](../../02-architecture/03-cross-cutting.md) · 下一篇：[玩家外壳](01-controller-shell.md)
