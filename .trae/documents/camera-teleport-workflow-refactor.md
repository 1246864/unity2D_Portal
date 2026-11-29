# 摄像机传送全链路梳理、偏差修正与重构

## Context

本次直接基于现有运行时代码做静态推导和最小重构，不新建测试场景、不增加运行时插桩，也不修改用户的 `TeatScene` 配置。目标是让“玩家先完成传送，相机再按传送前记录的玩家相对位姿进行映射”的参数流转具备单一、明确且不可遗漏的入口。

继续遵守已确认规则：

- 传送门只决定玩家的出口位置、出口角度和出口速度；相机不直接叠加门户角度。
- 相机使用传送前的“相机相对玩家 `VisualRoot` 位姿”，在玩家完成出口旋转后映射到新玩家空间。
- 同向门只额外镜像相机相对位置的 X；相机相对旋转保持，投影独立镜像。
- 玩家物理根节点和 `VisualRoot` 不做缩放镜像；同向门且相机跟随传送开启时，只对精灵执行一次 `flipX`。
- `followPlayerTeleport=false` 时，不传送相机、不切换投影和持久输入、不翻转精灵，只对仍按住的设备方向键做临时反转。
- 保留位置跟随速度、角度速度和前晃动量；持续相机行为仍可插拔。

## 一、正确的坐标转换与工作流推导

### 1. 数学符号

| 符号 | 含义 |
|---|---|
| `W0`、`W1` | 玩家 `VisualRoot` 在传送前、后的 `localToWorldMatrix` |
| `R0`、`R1` | 玩家 `VisualRoot` 在传送前、后的世界旋转 |
| `C0` | 主相机传送前的 `localToWorldMatrix` |
| `Q0` | 主相机传送前的世界旋转 |
| `T` | 传送前记录的相机相对矩阵 |
| `p、q、s` | 从 `T` 分解出的玩家局部位置、旋转、缩放 |
| `M` | 仅用于局部 X 分量的反射，`diag(-1,1,1)` |
| `ΔR` | 玩家世界旋转增量，`R1 * Inverse(R0)` |
| `V0、V1` | 主相机传送前、后的 `worldToCameraMatrix`，只随相机 Transform 改变 |
| `K0、K1` | 主相机传送前、后的投影矩阵 |

### 2. 传送前：只记录相对位姿，不移动相机

在 `PortalPair.Teleport` 移动玩家之前记录：

```text
T = Inverse(W0) * C0
T = TRS(p, q, s)
```

这里记录的是完整相对变换，但后续二维分解仍沿用现有 `Decompose2D` 的约束：只提取平移、Z 旋转和正缩放，不扩展剪切或负缩放语义。

### 3. 玩家先完成出口映射

门户角度差只用于玩家：

```text
portalDelta = DeltaAngle(sourceAngle, partnerAngle)
R1 = R0 * RotZ(portalDelta)
```

`PlayerController2D.TeleportWithPortalRotation` 先瞬移物理根节点，再把 `VisualRoot` 设置到出口角；此阶段主相机仍保持 `C0、Q0、V0、K0`，直到相机工作流消费待传送请求。

相机最终世界旋转也可完全由相对位姿推出：

```text
Q1 = R1 * q
   = R1 * Inverse(R0) * Q0
   = ΔR * Q0
```

因此相机不需要、也不允许再额外叠加一次 `portalDelta`，更不能在同向门阶段把 `q` 的 Z 角取反。

### 4. 镜像阶段：反射旧玩家局部位置，再映射到新玩家空间

普通门使用 `pMapped = p`；同向门使用：

```text
pMapped = (-p.x, p.y, p.z)
qMapped = q
sMapped = s
TMapped = TRS(pMapped, qMapped, sMapped)
C1 = W1 * TMapped
```

关键约束：

1. X 反射发生在**旧相机相对玩家的局部坐标**中，不是世界 X、相机局部 X 或门局部 X。
2. 不能直接用完整 `M * T` 替代上述规则，因为那还会反射旋转基向量；当前产品规则只反射位置分量。
3. 反射完成后才左乘新玩家矩阵 `W1`，因此出口玩家旋转会自然作用于已经镜像的相对位置。
4. `VisualRoot` 自身不做负缩放，精灵翻转和投影翻转都不是这一步的替代品。

忽略平移和非均匀缩放时，位置映射的线性部分为：

```text
F(x) 的线性部分 = R1 * M * Inverse(R0)
```

所以现有 `_followVelocity` 的变换顺序是正确的：先乘 `ΔR`，再在新玩家局部空间反射 X：

```text
v1 = R1 * M * Inverse(R1) * ΔR * v0
   = R1 * M * Inverse(R0) * v0
```

### 5. B→A 的既有非零相对角示例

沿用现有定向回归的入口状态：玩家 `-45°`、相机 `0°`、B 为 `45°`、A 为 `0°`，两门均朝右。

```text
q = 0° - (-45°) = +45°
portalDelta = 0° - 45° = -45°
R1 = -45° + (-45°) = -90°
Q1 = R1 + q = -90° + 45° = -45°
```

出口相对角仍为 `Q1 - R1 = +45°`，世界相机角也满足 `Q1 = Q0 + portalDelta = -45°`。相对位置只执行 `(x,y,z)→(-x,y,z)` 后再由 `R1=-90°` 映射。此前把 `q` 额外取反所造成的 90° 偏差不得重新引入。

### 6. 投影与视口是独立链路

同向门且 `followPlayerTeleport=true` 时，`PlayerControlManager` 切换 `mirrorHorizontally`，`ApplyMirror` 先 `ResetProjectionMatrix()`，再在需要镜像时执行 `projection.m00 = -projection.m00`。

- 投影镜像只改变 NDC X，不修改相机 Transform，也不修改 `worldToCameraMatrix`。
- `Camera.rect`、`orthographicSize`、`aspect` 在玩家传送和相机位姿映射中均保持不变。
- 主相机投影镜像不写入 `captureCamera.projectionMatrix`。
- `RegionSnapshotCamera` 仅读取主相机的 `orthographicSize/aspect` 来设置专用捕获相机尺寸；刷新纹理和半屏裁剪不反向修改主相机。

### 7. 动量状态的明确规则

| 状态 | 普通旋转门 | 同向镜像门 | 结论 |
|---|---|---|---|
| `_followVelocity` | 乘 `ΔR` | 先乘 `ΔR`，再在新玩家局部反射 X | 保留现有实现 |
| `_cameraAngleVelocity` | 保持 | 保持 | 当前取反是偏差，应删除 |
| `_lookAhead` | 保持 | 取反 | 保留现有实现 |
| `_lookAheadVelocity` | 保持 | 取反 | 保留现有实现 |

`_cameraAngle` 和 `_cameraAngleVelocity` 描述的是世界 Z 角及其平滑速度；由 `Q1=ΔR*Q0` 可知，二维世界角速度不会因位置反射或投影镜像而变号。投影已经在输出端翻转一次，再取反世界角速度会形成重复补偿。

`_lookAhead` 则是 `Tick()` 中传给 `cameraRotation * new Vector3(offset.x + _lookAhead, offset.y, 0)` 的相机局部水平状态，不是世界 Z 伪向量。现有同向门规则会对前瞻偏移及其平滑速度做一次局部 X 取反，使后续跟随目标与已镜像的相机位置、出口运动方向保持连续；它与投影输出阶段的翻转属于不同层级，本次不把它误判为角度重复补偿。

## 二、从玩家输入到相机工作流的逐节点参数轨迹

以下使用 `r0/h0/a0` 表示传送前主相机的 `rect/orthographicSize/aspect`。N5 与 N6 都是同一帧 `LateUpdate` 的逻辑节点；Unity 组件顺序不会改变最终结果，因为投影切换在 N4 已立即执行，N6 只是幂等重应用。

| 节点 | 玩家状态 | 主相机位置、旋转 | View / 视口 | 投影矩阵 |
|---|---|---|---|---|
| N0 `PlayerControlManager.Update` 读取 A/D、跳跃并提交设备输入 | 尚未传送，保持 `W0/R0` | `C0/Q0` | `V0`；`r0/h0/a0` | `K0` |
| N1 `PlayerController2D.FixedUpdate` 移动并记录 `VelocityBeforePhysics` | 物理速度更新，显示位姿仍未做出口映射 | `C0/Q0` | 不变 | `K0` |
| N2 `CaptureDisplayGroup.OnCollisionEnter2D/OnCollisionStay2D` → `PortalPair.OnGateHit` | 校验中心碰撞点、搭档门和冷却 | `C0/Q0` | 不变 | `K0` |
| N3 `PortalPair.Teleport` 在移动玩家前记录 `T=Inverse(W0)*C0` | 仍是 `W0/R0` | `C0/Q0`，只读取不写入 | 不变 | `K0` |
| N4 计算出口位置、切线偏移、`exitAngle` 和出口速度；调用 `TeleportWithPortalRotation` | 物理根节点到出口，`VisualRoot` 变为 `W1/R1`，刚体速度按门规则恢复 | 仍是 `C0/Q0`，此时尚未消费请求 | 仍是 `V0`；视口不变 | 仍是 `K0` |
| N5 登记一次性相机请求；同向门调用 `ApplySameFacingPortalTeleport` | 玩家已完成出口位姿；请求包含 `W1对应对象、T、sameFacing` | Transform 暂不变；投影开关和精灵按分支处理 | 仍是 `V0`；`r0/h0/a0` 不变 | 同向且跟随时立即变为 `K1`；其他情况保持 `K0` |
| N6 激活 `CameraBehavior2D.LateUpdate` 消费请求，调用 `OnTeleported`，本帧跳过 `Tick` | 玩家不变 | 一次性写入 `C1/Q1`，同步 `_cameraAngle` 并变换动量 | 变为 `V1`；`r0/h0/a0` 仍不变 | 保持 N5 的 `K1/K0` |
| N7 `CameraController2D.LateUpdate` 调用 `ApplyMirror`；无激活行为时由控制器消费请求 | 玩家不变 | 有行为时不再改写；无行为时在此写入 `C1/Q1` | 最终为 `V1`；视口参数不变 | Reset 后按当前开关重建同一最终矩阵，不累积翻转 |
| N8 `PortalPair.LateUpdate` 强制双门 `CaptureNow` 和半屏裁剪 | 玩家不变 | 主相机 `C1/Q1` 不变 | 主相机 `V1/r0/h0/a0` 不变；只更新捕获相机和纹理 | 主相机 `K1/K0` 不变，不向捕获相机复制镜像 |
| N9 下一帧恢复 `CameraFollow2D.Tick` | 玩家可能开始回正 | 从 `C1/Q1` 和已变换动量继续平滑，不再次瞬移或硬对齐 | 随正常跟随逐帧更新 View；视口配置不变 | 按持久镜像状态保持不变 |

### 关闭相机跟随传送的并行分支

`followPlayerTeleport=false` 时，N5 不生成相机请求，N6/N7 没有相机位姿消费，因此全程保持 `C0/Q0/V0/K0`；`rect/orthographicSize/aspect` 同样不变。玩家仍按门户规则传送，同向门只切换仍按住方向键的临时输入反转，触发键全部松开后恢复。

## 三、静态排查确认的偏差

### 偏差 1：一次传送被拆成两个可分离的 pending 操作

`CameraController2D` 当前用 `_pendingVisual/_pendingRelative/_pendingTeleport/_pendingMirrorRelative` 分散保存状态，并要求调用方先 `TeleportRelative`、再 `MirrorPendingCameraRelative`。这会产生以下问题：

- 漏掉第二次调用就会把同向门按普通门处理。
- 重复调用没有清晰的单次请求语义。
- `MirrorPendingCameraRelative` 在没有 pending 请求时会直接围绕当前玩家移动相机，使“登记请求”和“立即改相机”两种语义混在同一 API 中。

### 偏差 2：世界角度速度被重复镜像

`CameraFollow2D.OnTeleported` 当前在同向门分支执行 `_cameraAngleVelocity = -_cameraAngleVelocity`，与 `Q1=ΔR*Q0` 的世界旋转映射不一致。相对角已经保持、投影也已镜像，角速度不应再取反。

### 偏差 3：相对矩阵的来源相机与实际被移动相机可能不一致

`PortalPair` 当前从 `source.capture.sourceCamera/Camera.main` 记录相对矩阵，但 `ResolvePlayerControl` 可能返回另一台相机上的总控；当来源相机为空但仍解析到总控时，还会把 `Matrix4x4.identity` 当成有效相对位姿提交，造成相机贴到玩家原点的伪映射。记录矩阵必须直接使用实际执行传送的 `PlayerControlManager` 所在 `Camera`，实际受控相机也为空时才跳过相机请求，而不是伪造单位矩阵。

### 已复核为正确、不得改回的逻辑

- 同向门只反射相对位置 X，保持 `q`，不得再次引入 90° 角度偏差。
- `_followVelocity` 的“先旋转、后在新玩家局部反射 X”与位置映射一致。
- `_lookAhead/_lookAheadVelocity` 是同向门下的局部水平状态，保留现有一次取反。
- 主相机 `rect/orthographicSize/aspect` 和捕获相机链路不需要新增传送写入。
- 传送帧跳过普通 `Tick`、下一帧恢复平滑跟随的执行方式保持不变。

## 四、实施方案

### 1. `Assets/Scripts/CameraController2D.cs`：合并为不可变的一次性请求

- 用私有只读 `CameraTeleportRequest` 保存 `PlayerVisual`、`RelativeTransform`、`MirrorRelative`，以可空结构体替代四组分散 pending 字段。
- 将入口改为 `TeleportRelative(Transform playerVisual, Matrix4x4 relativeTransform, bool mirrorRelative)`，要求每个调用点显式给出是否镜像，不再依赖后续补调用。
- `followPlayerTeleport=false` 或 `playerVisual==null` 时仍清空请求并返回。
- `TryApplyPendingTeleport` 从同一个请求读取全部参数，沿用当前已验证的 `Decompose2D`、位置 X 反射、相对旋转保持和 `CameraTeleportContext` 构造。
- 删除 `MirrorPendingCameraRelative`，包括无 pending 时直接移动相机的分支。
- `ClearPendingTeleport` 只负责把可空请求置空。

### 2. `Assets/Scripts/PortalPair.cs`：统一实际相机来源并一次传全参数

- 保留 `sourceCamera/Camera.main` 作为解析 `PlayerControlManager` 的线索。
- 解析总控后，使用 `control.GetComponent<Camera>()` 作为真正记录 `cameraRelative` 的相机，保证“记录来源”和“稍后执行 `SetPositionAndRotation` 的目标”是同一台相机。
- 只有实际受控相机存在时才在玩家移动前计算相对矩阵、移动后登记请求；不再以单位矩阵发起相机传送。
- 调用 `control.TeleportRelative(playerVisual, cameraRelative, sameFacing)`，在同一条语句中传递镜像规则。
- `ApplySameFacingPortalTeleport` 仍只在 `sameFacing && control!=null` 时调用，玩家移动、速度、冷却和捕获刷新顺序不变。

### 3. `Assets/Scripts/PlayerControlManager.cs`：总控只处理同向门的开关与精灵

- 从 `ApplySameFacingPortalTeleport` 删除 `playerVisual` 解析和 `MirrorPendingCameraRelative` 调用。
- `followPlayerTeleport=true` 时继续执行 `ToggleMirrorAndInput()` 与一次 `MirrorSpriteHorizontally()`。
- `followPlayerTeleport=false` 分支继续只调用 `ToggleHeldInputInversion()`，不改变其他状态。

### 4. `Assets/Scripts/CameraFollow2D.cs`：修正世界角速度，保留其他动量规则

- 删除镜像分支中的 `_cameraAngleVelocity = -_cameraAngleVelocity`。
- 保留 `_followVelocity` 现有旋转/镜像公式以及 `_lookAhead/_lookAheadVelocity` 的取反。
- 更新注释，明确“世界 Z 角速度保持”和“相机局部水平前瞻镜像”是两类不同状态，避免后续再次混用规则。
- `_cameraAngle` 同步、`_wasRealigning`、`_initialized` 和传送帧跳过 `Tick` 的逻辑不变。

### 5. `Assets/Scripts/CameraBehavior2D.cs`：收紧上下文语义说明

- 保留 `CameraTeleportContext` 的现有字段和可插拔行为流程。
- 补充注释：`PlayerDeltaRotation` 是世界旋转增量，`MirrorRelative` 只表示相机相对位置 X 的镜像，不代表 `VisualRoot` 缩放镜像或相对角取反。

### 6. 明确不修改的文件和场景

- `CaptureDisplayGroup.cs` 只负责碰撞转发、显示和裁剪，本次不改。
- `RegionSnapshotCamera.cs` 不写主相机 Transform、视口或投影，本次不改。
- `PlayerController2D.cs` 的玩家出口位置、旋转、速度、精灵 API 和临时输入规则不改。
- 不修改任何 `.unity`、 prefab 或 Inspector 配置。

## 五、现有测试的最小更新

只编辑现有 `Assets/Tests/PlayMode/PlayerControllerPlayTests.cs` 和复用现有 `PortalTeleportTests.cs`，不新增测试环境：

1. `Camera_Teleport_Preserves_And_Rotates_Momentum`：显式传入 `mirrorRelative:false`，预期仍为位置速度 `(1,0,0)→(0,1,0)`、角速度 `12`、前瞻 `0.75`、前瞻速度 `-3`。
2. `Camera_Mirrored_Teleport_Transforms_Momentum`：改为一次 `TeleportRelative(..., true)`，删除 `MirrorPendingCameraRelative`；预期位置速度仍为 `(0,-1,0)`，角速度修正为 `12`，前瞻和前瞻速度仍为 `-0.75/3`。
3. `Camera_SameFacing_Teleport_Mirrors_Relative_Pose`：改为一次 `TeleportRelative(..., true)`，继续断言相对位置 `(-x,y,z)` 和相对角 `30°`。
4. `SameFacing_Teleport_Flips_Sprite_Without_Mirroring_Player_Space`：保留精灵与 `VisualRoot` 断言，并记录调用前后相机位置、旋转，断言没有 pending 请求时 `ApplySameFacingPortalTeleport` 不再直接移动相机。
5. 复用 `PortalTeleportTests.SameFacing_BToA_Camera_Preserves_Relative_Pose_With_Projection_Mirror`，无需改场景或新增诊断 fixture，验证完整 B→A 链路和下一帧无二次瞬移。

## 六、验证步骤

1. 执行 `dotnet build "unity2D_Portal.sln" --no-restore`，要求 Runtime、Editor、PlayTests 编译无错误。
2. 使用现有 Unity `D:\UnityEditor\2022.3.61f1c1\Editor\Unity.exe` 批处理方式运行 `PlayerControllerPlayTests`，以及定向测试 `PortalTeleportTests.SameFacing_BToA_Camera_Preserves_Relative_Pose_With_Projection_Mirror`；沿用 `Start-Process -Wait -PassThru`，不添加 `-quit`。
3. 重点核对：非零相对角保持、相对位置只在旧玩家局部反射 X、世界角速度不再取反、前晃动量按既定规则变换、无 pending 的同向门调用不移动相机。
4. 检查最终差异，确认没有场景修改、临时插桩、额外测试文件或生成版工程配置残留。

## Assumptions & Decisions

- 继续采用现有二维 `Decompose2D` 的正缩放、无剪切假设，不在本次扩展通用三维反射矩阵。
- 投影镜像与位置镜像是两个独立且都必须保留的阶段；不能用其中一个替代另一个。
- 本次以静态数学推导和现有定向回归为验证手段，不增加逐帧日志或搭建额外调试环境。
- 除上述三个确定偏差及对应测试外，不重写正常跟随、回正、门户显示或捕获逻辑。
