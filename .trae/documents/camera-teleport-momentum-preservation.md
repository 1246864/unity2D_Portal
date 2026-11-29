# 相机传送动量保留与镜像变换

## Context

当前 `CameraFollow2D.OnTeleported` 会清空位置平滑速度、角度速度和前晃动量，导致相机相对传送后出现短暂的运动断裂；回正阶段还会在下一帧再次清空前晃状态。本次修改保留相机已经产生的运动趋势，并让镜像传送使用与相机位置镜像一致的玩家局部坐标规则。

## 实施方案

### 1. 传递完整的相机传送事件

修改 `Assets/Scripts/CameraBehavior2D.cs` 与 `Assets/Scripts/CameraController2D.cs`：

- 增加轻量只读 `CameraTeleportContext`，包含新玩家显示节点、世界旋转增量和是否执行位置镜像。
- `TryApplyPendingTeleport` 在覆盖相机旧旋转前保存旧旋转，并用 `newRotation * Quaternion.Inverse(oldRotation)` 计算世界旋转增量。
- `CameraBehavior2D.LateUpdate` 将完整上下文传给 `OnTeleported`；传送帧仍跳过普通 `Tick()`，不改变现有执行顺序。
- 无激活行为时仍由控制器消费位姿传送，不要求行为处理动量。

### 2. 保留并变换跟随动量

修改 `Assets/Scripts/CameraFollow2D.cs`：

- 删除 `OnTeleported` 中对 `_followVelocity`、`_cameraAngleVelocity`、`_lookAhead`、`_lookAheadVelocity` 的直接清零。
- 位置速度先乘以传送旋转增量；若发生镜像，再用新 `PlayerVisual` 的 `InverseTransformVector/TransformVector` 对局部 X 分量取反，与控制器的位置镜像坐标系及缩放规则一致。
- 普通旋转传送保留角度速度、前瞻偏移和前瞻速度。
- 镜像传送将角度速度、前瞻偏移和前瞻速度取反：二维角度速度是 Z 轴伪向量，前瞻则是水平局部分量。
- 保留传送后的 `_cameraAngle` 同步和 `_wasRealigning` 设置，避免下一帧回正逻辑再次硬对齐角度。
- 回正期间不再立即清空前晃：启用前瞻时改为使用现有 `lookAheadSmoothTime` 平滑衰减到零；显式关闭 `useLookAhead` 时仍立即清空。`SnapToTarget` 的硬对齐清零语义保持不变。

### 3. 保持传送门调用链不变

`PortalPair.cs` 已在传送前记录相机相对矩阵，并在玩家传送后登记相机传送、为同向门登记位置镜像，因此无需修改 `PortalPair.cs` 或 `PlayerControlManager.cs`。

### 4. 定向回归验证

在现有 `Assets/Tests/PlayMode/PlayerControllerPlayTests.cs` 中补充测试，不新增测试文件：

- 纯旋转 90°：世界位置速度随旋转变化，角度速度和前晃动量保持。
- 旋转 90° 后镜像：位置速度按“先旋转、后在新玩家局部空间反射 X”得到预期结果，角度速度和前晃动量取反。
- 测试通过现有公开传送 API 驱动，并仅断言传送事件消费后的内部状态，避免后续普通跟随帧改变结果。

## 验证

1. 编译 Runtime、Editor、PlayTests 三个程序集，确保无警告、无错误。
2. 运行相关 PlayMode 定向测试；若当前 Unity 批处理环境仍无法执行，则明确记录未运行项。
3. 检查最终差异、空白错误及生成版 `.csproj`，确保没有临时编译配置残留。
