---
name: camera-behavior-and-follow
description: CameraBehavior2D 的插拔契约、CameraController2D 的帧更新，以及 CameraFollow2D 的跟随、前瞻和相对角算法。
when_to_use: 修改相机行为注册、跟随手感、前瞻、回正、SnapToTarget 或主相机投影开关时使用。
source: Assets/Scripts/CameraBehavior2D.cs、CameraController2D.cs、CameraFollow2D.cs @ 71bdb0e
---

# 行为抽象与跟随

跟随只是相机的一种行为。CameraBehavior2D 把常规 Tick 与一次性 OnTeleported 分开，CameraController2D 管激活行为和受控 Camera，CameraFollow2D 只处理持续运动及自身平滑状态。传送矩阵本身放到 [传送与镜像](02-teleport-and-mirror.md)，本篇聚焦普通帧如何运行。

源码：[CameraBehavior2D.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/CameraBehavior2D.cs)、[CameraController2D.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/CameraController2D.cs)、[CameraFollow2D.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/CameraFollow2D.cs)。

## 行为接口与控制器的执行顺序

行为 Awake 缓存同对象 Camera 和 Owner，并向 Owner 登记。控制器的 ResolveBehavior 在 activeBehavior 为空时选择同对象第一个行为；SetActiveBehavior 或 RegisterBehavior 都会 Attach，确保行为看到的 Owner 与 ControlledCamera 属于同一台相机。

```csharp
public abstract class CameraBehavior2D : MonoBehaviour
{
    public CameraController2D Owner { get; private set; }
    protected Camera ControlledCamera { get; private set; }
    public virtual Transform Target => null;
    protected abstract void Tick();
    protected virtual void OnTeleported(CameraTeleportContext context) { }
    public virtual void SnapToTarget() { }
}

protected virtual void LateUpdate() // CameraBehavior2D 的调度契约
{
    if (Owner != null && Owner.ActiveBehavior != this) return;
    if (Owner != null && Owner.TryApplyPendingTeleport(out var context))
    {
        OnTeleported(context); // 传送帧不叠加一次普通 Tick
        return;
    }
    Tick();
}
```

控制器在自己的 LateUpdate 中做两件事：activeBehavior 为空或禁用时兜底消费请求，然后 ApplyMirror。OnEnable 和 OnValidate 也会应用镜像，OnDisable 则恢复原投影。相机跟随必须继续经过这个行为接口，不能把跟随算法直接写回 PlayerControlManager。

```csharp
CameraBehavior2D activeBehavior = null;   // 自动解析同对象第一个行为
public bool followPlayerTeleport = true;  // 是否保持玩家与相机的相对位姿
public bool mirrorHorizontally = false;   // 只控制画面投影，不直接改输入
protected Camera ControlledCamera { get; } // 同对象 RequireComponent 的 Camera
```

## 投影镜像与相机 Transform 隔离

ApplyMirror 每次都先 ResetProjectionMatrix，避免在已经镜像的矩阵上重复取反。只有 mirrorHorizontally=true 时才翻转 m00。

```csharp
ControlledCamera.ResetProjectionMatrix();
if (mirrorHorizontally)
{
    Matrix4x4 projection = ControlledCamera.projectionMatrix;
    projection.m00 = -projection.m00; // 翻转 NDC X
    ControlledCamera.projectionMatrix = projection;
}
```

这个操作不改 transform，也不改 worldToCameraMatrix。主相机 projectionMatrix 不得在 CameraController2D 之外直接修改，更不能写入 captureCamera.projectionMatrix。它与 VisualRoot 的精灵 flipX、负缩放以及输入反转都是不同层级。

## 跟随参数与平滑状态

下面默认值来自字段声明，场景覆盖值仍以 Inspector 为准。

```csharp
public Transform target = null;
public Vector2 offset = new Vector2(0f, 1.2f); // 相对跟随目标的局部偏移
public float smoothTime = 0.12f;
[Min(0f)] public float rotationSmoothTime = 0.15f;        // 0 表示硬锁定
[Min(0f)] public float realignRotationSmoothTime = 0.25f;
public bool useLookAhead = true;
public float lookAheadDistance = 1.5f;
public float lookAheadSpeedReference = 7f;
public float lookAheadSmoothTime = 0.4f;

Transform _visual;                // 优先使用玩家 VisualRoot，否则退回 target
Vector3 _followVelocity;          // 位置 SmoothDamp 的惯性
float _lookAhead, _lookAheadVelocity;
float _relativeAngle;             // r = 相机世界角 c - 玩家显示角 p
float _relativeAngleVelocity;     // 相对角速度，不是世界角速度
float _previousPlayerAngle;
bool _initialized;
```

GetVisual 从 target 上找 PlayerController2D，存在 VisualRoot 就使用显示节点，否则使用 target。Tick 发现显示节点替换后会重新 Initialize；target 或最终 _visual 为空时不执行跟随。

## Tick 的前瞻与角度

回正表示玩家刚经过传送，旧运动方向不再适合继续制造新前瞻。此时已有 _lookAhead 仍带惯性，但目标是零；useLookAhead=false 则同时清零偏移和速度。普通状态按玩家显示节点的水平轴取局部速度，而不是直接看世界 X 速度。

```csharp
float localSpeed = Vector2.Dot(rb.velocity, _visual.right);
float speed01 = Mathf.Clamp(
    localSpeed / Mathf.Max(0.01f, lookAheadSpeedReference), -1f, 1f);
float desiredLookAhead = speed01 * lookAheadDistance;
_lookAhead = Mathf.SmoothDamp(
    _lookAhead, desiredLookAhead,
    ref _lookAheadVelocity, lookAheadSmoothTime);
// realigning && useLookAhead 时，desiredLookAhead 固定为 0f
```

相对角先补偿玩家本帧转角，再向零平滑。这样玩家显示从非零角回正时，相机不会因为直接追踪不断变化的世界目标角而失去连续状态，也不会污染下一次传送使用的相对矩阵。

```csharp
float p = Mathf.DeltaAngle(0f, _visual.eulerAngles.z);
float dp = Mathf.DeltaAngle(_previousPlayerAngle, p);
_relativeAngle = Mathf.DeltaAngle(0f, _relativeAngle - dp); // r -= Δp
_previousPlayerAngle = p;
float time = realigning ? realignRotationSmoothTime : rotationSmoothTime;
_relativeAngle = time > 0.0001f
    ? Mathf.SmoothDampAngle(_relativeAngle, 0f, ref _relativeAngleVelocity, time)
    : 0f; // 硬锁定时 _relativeAngleVelocity 也清零
```

## 最终位置与 SnapToTarget

位置和角度分别平滑，Z 始终保留相机当前值。offset.x 与前瞻相加后随相机角一起旋转，因此前瞻是相机局部水平状态。

```csharp
float cameraAngle = Mathf.DeltaAngle(0f, p + _relativeAngle);
Quaternion cameraRotation = Quaternion.Euler(0f, 0f, cameraAngle);
Vector3 rotatedOffset = cameraRotation * new Vector3(
    offset.x + _lookAhead, offset.y, 0f);
Vector3 desired = new Vector3(
    target.position.x + rotatedOffset.x,
    target.position.y + rotatedOffset.y,
    transform.position.z);
// smoothTime > 0.0001f 用 Vector3.SmoothDamp；否则直接写 desired 并清 _followVelocity
transform.rotation = cameraRotation;
```

SmoothDamp 保存速度，传送时可以映射 _followVelocity 并延续惯性；Lerp 没有这份状态，不能提供同样的连续传送语义。SnapToTarget 用于场景初始化或重生：它清零相对角及其速度、位置速度、前瞻及其速度，再按玩家当前角和原始 offset 立即设置位置与旋转，不做平滑。

上一篇：[相机系统](README.md) · 下一篇：[传送与镜像](02-teleport-and-mirror.md)
