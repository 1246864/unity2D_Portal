---
name: camera-teleport-and-mirror
description: 相机相对传送请求、LateUpdate 消费、同向门局部镜像、速度映射、投影边界与连续传送状态。
when_to_use: 修改 PortalPair 相机登记、CameraController2D 传送矩阵、同向门镜像或 CameraFollow2D.OnTeleported 时使用。
source: Assets/Scripts/CameraController2D.cs、CameraBehavior2D.cs、CameraFollow2D.cs、PortalPair.cs @ 71bdb0e
---

# 相机传送与镜像

一次传送只登记一份完整请求，玩家先完成出口映射，相机再在 LateUpdate 恢复相对位姿。普通旋转与同向镜像必须分开推导：前者保留相对旋转，后者反射旧玩家局部位置 X 并逆转相对旋转。投影镜像则只负责最终画面的 handedness，不能代替 Transform 映射。

源码：[CameraController2D.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/CameraController2D.cs)、[CameraBehavior2D.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/CameraBehavior2D.cs)、[CameraFollow2D.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/CameraFollow2D.cs)、[PortalPair.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/PortalPair.cs)、[PlayerControlManager.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/PlayerControlManager.cs)。

## 不可变请求与登记

```csharp
readonly struct CameraTeleportRequest
{
    public Transform PlayerVisual { get; }      // 旧、新位姿都参照这个显示节点
    public Matrix4x4 RelativeTransform { get; } // 传送前测得的相机相对矩阵
    public bool MirrorRelative { get; }         // 是否走同向门局部镜像
}

readonly struct CameraTeleportContext
{
    public Transform PlayerVisual { get; }
    public Matrix4x4 VectorTransform { get; }   // 平滑速度使用的世界线性映射
    public bool MirrorRelative { get; }
}
```

TeleportRelative 一次收全三个参数，旧版后续 MirrorPendingCameraRelative 已不存在。followPlayerTeleport=false 或 playerVisual=null 时必须 ClearPendingTeleport，不能留下上一轮请求。Pending 在消费后同样清空。

```csharp
public void TeleportRelative(Transform visual, Matrix4x4 relative, bool mirror)
{
    if (!followPlayerTeleport || visual == null)
    {
        ClearPendingTeleport();
        return;
    }
    _pendingTeleport = new CameraTeleportRequest(visual, relative, mirror);
}
```

## 记录 T 与 LateUpdate 消费

PortalPair.TeleportAt 在移动玩家之前，用实际执行传送的 PlayerControlManager 所在 Camera 记录矩阵；来源和后续移动目标必须是同一台。controlledCamera 为空就不调用 TeleportRelative，代码里的 identity 只是条件表达式的占位，绝不允许作为有效请求提交。

```csharp
Matrix4x4 T = W0.inverse * C0; // W0/C0：传送前玩家显示与受控相机的世界矩阵
T = Matrix4x4.TRS(p, q, s);    // 分解出旧玩家局部位置、旋转和缩放
// 随后玩家先瞬移并设置 VisualRoot 出口角，再登记 T 与 sameFacing
```

激活行为在 LateUpdate 调 TryApplyPendingTeleport；没有激活行为时控制器兜底。若请求存在但跟随已关闭、PlayerVisual 已空或 ControlledCamera 已空，也清请求并返回 false。Decompose2D 取平移列、三个基向量长度，并用 Atan2(m10,m00) 得到二维 Z 旋转。

```csharp
void Consume(CameraTeleportRequest request) // 执行关系表达，省略判空样板
{
    Decompose2D(request.RelativeTransform, out var p, out var q, out var s);
    Quaternion R0 = ControlledCamera.transform.rotation * Quaternion.Inverse(q);

    if (request.MirrorRelative)
    {
        p.x = -p.x;                    // 只反射旧玩家局部相对位置的 X
        q = Quaternion.Inverse(q);     // 旋转也在同一个旧玩家局部系处理
    }

    Matrix4x4 C1 = request.PlayerVisual.localToWorldMatrix * Matrix4x4.TRS(p, q, s);
    Decompose2D(C1, out var position, out var rotation, out var scale);
    ControlledCamera.transform.SetPositionAndRotation(position, rotation);
    ControlledCamera.transform.localScale = scale;
    // 最后生成 VectorTransform，清 Pending，再调用行为 OnTeleported
}
```

## 普通旋转门的角度推导

记 W1/R1 为玩家传送后的世界矩阵和旋转，Q0/Q1 为相机传送前后的世界旋转，ΔR=R1·Inverse(R0)。门户角差只先用于玩家；相机从已记录的 T 恢复，不能再额外叠加一次 portalDelta。

```csharp
float portalDelta = Mathf.DeltaAngle(sourceAngle, partnerAngle);
Quaternion R1 = R0 * Quaternion.Euler(0f, 0f, portalDelta); // 普通旋转门玩家出口
Quaternion q = Quaternion.Inverse(R0) * Q0;
Quaternion Q1 = R1 * q;                 // = R1 * Inverse(R0) * Q0
Q1 = ΔR * Q0;                           // 不得写成 Q1 = ΔR * RotZ(portalDelta) * Q0
```

原稿的 B→A 非零相对角数值例用于核对普通旋转门：入口玩家为 -45°、相机为 0°，B 为 45°、A 为 0°，两门均朝右。这个例子只验证 ΔR 旋转链，不能同时当作 sameFacing=true 的出口角公式。

```csharp
float qDeg = 0f - (-45f);          // +45°，旧相机相对玩家的角
float portalDelta = 0f - 45f;      // -45°
float R1Deg = -45f + portalDelta;  // -90°
float Q1Deg = R1Deg + qDeg;        // -45°，也等于 Q0 + portalDelta
float exitRelative = Q1Deg - R1Deg; // 仍为 +45°
```

## 同向镜像的位置、旋转与速度

同向门使用 M=diag(-1,1,1) 仅反射旧玩家局部相对位置 X。不能把完整 M·T 当作替代，因为那还会反射旋转基向量；这里的位置和旋转必须在同一旧玩家局部坐标系处理，再左乘 W1。VisualRoot 不做负缩放，精灵翻转和投影翻转都不是这一步的替代品。

```csharp
Vector3 pMapped = new Vector3(-p.x, p.y, p.z);
Quaternion qMapped = Quaternion.Inverse(q); // 二维镜像后的正向相对旋转
Vector3 sMapped = s;
Matrix4x4 TMapped = Matrix4x4.TRS(pMapped, qMapped, sMapped);
Matrix4x4 C1 = W1 * TMapped; // 出口玩家旋转自然作用于已镜像的位置
```

忽略平移和非均匀缩放，位置映射的线性部分为 R1·M·Inverse(R0)。等价地说，_followVelocity 先随 ΔR 旋转，再在新玩家局部反射 X；OnTeleported 直接使用控制器算好的同一个 VectorTransform，不能按新相机局部 X 二次翻转。

```csharp
Matrix4x4 F = R1 * M * R0.inverse; // 普通门 M=I，同向门 M=diag(-1,1,1)
Vector3 v1 = R1 * M * R1.inverse * ΔR * v0;
// 因为 ΔR = R1 * Inverse(R0)，所以 v1 = R1 * M * Inverse(R0) * v0
_followVelocity = context.VectorTransform.MultiplyVector(_followVelocity);
```

## 角速度与前瞻状态

同向镜像后相对角满足 r'=-r，因此当前实现的 _relativeAngleVelocity 要取反，随后从映射后的相机与玩家角恢复 _relativeAngle。原稿所称世界角速度 _cameraAngleVelocity 不取反；当前类已没有该字段，也不能把它重新引入后在同向门翻号。世界旋转 Q1=ΔR·Q0 不会因投影输出翻转而额外改变角速度符号。

```csharp
if (context.MirrorRelative)
{
    _relativeAngleVelocity = -_relativeAngleVelocity; // r'=-r，所以 ṙ'=-ṙ
    _lookAhead = -_lookAhead;                         // 相机局部水平偏移取反
    _lookAheadVelocity = -_lookAheadVelocity;         // 其平滑速度同步取反
}
```

_lookAhead 是传给 cameraRotation·(offset.x+_lookAhead,offset.y,0) 的相机局部状态，不是世界 Z 伪向量。它取反是为了让跟随目标、镜像位置和出口运动连续，与投影输出层的翻转不冲突。连续传送时禁止在回正首帧硬对齐或清零角速度；完成上述速度映射后，OnTeleported 再从结果恢复 _visual、_relativeAngle、_previousPlayerAngle 和 _initialized，保留映射后的运动状态。

## 投影、视口和九节点数据流

同向门且 followPlayerTeleport=true 时，PlayerControlManager 切换 mirrorHorizontally 与持久输入反转，并做一次精灵 flipX。ApplyMirror 先 ResetProjectionMatrix，再按需翻转 projection.m00；Camera.rect、orthographicSize、aspect 不因玩家传送或位姿映射改变。主相机镜像不写入 captureCamera，RegionSnapshotCamera 只读取主相机 orthographicSize/aspect 计算捕获尺寸，刷新纹理与半屏裁剪不会反写主相机。

```csharp
// N0 PlayerControlManager.Update：W0/R0、C0/Q0、K0
// N1 PlayerController2D.FixedUpdate：更新物理速度，相机仍 C0/Q0
// N2 PortalPair.FixedUpdate/TrySweepingPortals：选择入口门
// N3 PortalPair.TeleportAt：只读实际受控相机并记录 T
// N4 TeleportWithPortalRotation：玩家到 W1/R1，相机仍 C0/Q0
// N5 TeleportRelative + ApplySameFacingPortalTeleport：登记；同向门投影立即 K1
// N6 CameraBehavior2D.LateUpdate：消费请求，一次写入 C1/Q1，再 OnTeleported
// N7 CameraController2D.LateUpdate：不再改位姿，Reset 后按当前开关重建投影
// N8 PortalPair.LateUpdate/CaptureNow：需要时刷新双门纹理与半屏画面
// N9 下一帧 CameraFollow2D.Tick：从 C1/Q1 继续平滑，玩家可能开始回正
```

这些编号描述数据依赖，不是额外的 Script Execution Order 配置。关闭 followPlayerTeleport 时不生成相机请求，也没有相机位姿消费，C0/Q0、平滑状态和 K0 保持不变；玩家仍按门规则传送，同向门只切换仍按住方向键的临时输入反转。

旧版分散的 _pendingVisual/_pendingRelative/_pendingTeleport/_pendingMirrorRelative 容易漏掉第二次镜像调用，MirrorPendingCameraRelative 甚至可能在没有 Pending 时围绕当前玩家移动相机；当前不可变请求消除了这条歧义。旧版世界角速度重复取反和来源相机不一致也被删除，尤其不能用单位矩阵制造“相机贴到玩家原点”的伪映射。

上一篇：[行为抽象与跟随](01-behavior-and-follow.md) · 下一篇：[地形系统](../06-terrain/README.md)
