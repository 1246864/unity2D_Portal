# 玩家与相机总控重构计划

## Context

当前输入读取、输入反转、相机投影镜像和相机传送分散在 `PlayerController2D`、`PlayerCameraMirror`、`PortalPair` 中。`PortalPair` 还直接调用 `CameraFollow2D` 和修改裸相机 Transform，存在多套控制入口。

目标是把现有镜像组件升级为唯一总控：直接采集 WASD、空格和鼠标，将键盘输入转换成玩家移动/跳跃；统一管理独立或联动的输入反转与相机镜像；为传送门提供相机 API，并保证镜像前后鼠标屏幕坐标与世界坐标的转换一致。玩家物理执行和相机跟随规则仍由原组件负责。

## 推荐方案

### 1. 原位升级现有组件

将 `PlayerCameraMirror` 重命名为 `PlayerControlManager`，同步重命名 `.cs` 与 `.meta`，保留原 GUID，避免破坏 Level01 和现有场景中的组件引用。不新增并行控制器，不引入新输入系统包。

### 2. 总控独占原始设备输入

`PlayerControlManager.Update` 每帧统一采集：

- WASD：水平值为 D - A，同时按下抵消。
- 空格：`GetKeyDown` 转为 `JumpPressed()`，`GetKeyUp` 转为 `JumpReleased()`。
- 鼠标：屏幕位置、位移、滚轮，以及左右中键的 held/down/up 状态。

删除 `PlayerController2D.Update` 中的 `Input.GetAxisRaw`、`Input.GetButtonDown`、`Input.GetButtonUp`，使总控成为运行时唯一的硬件输入读取点。`PlayerController2D` 继续负责加速度、跳跃缓冲、刚体速度和精灵朝向。

玩家侧增加内部设备输入提交入口：设备输入与程序输入共用同一水平输入处理，确保只反转一次。现有 `SetMoveInput` 继续表示外部程序接管，优先于总控设备输入；`ClearManualInput` 清除接管并立即归零，下一帧由总控恢复设备控制。总控禁用时清除未接管的设备移动并按跳跃松开处理，避免持续移动或延迟起跳。

### 3. 总控公开控制 API

- 程序输入：`SetMoveInput(float)`、`ClearManualInput()`、`JumpPressed()`、`JumpReleased()`。
- 独立状态：`SetInputInverted(bool)` 只控制输入；`SetCameraMirrored(bool)` 只控制投影。
- 联动状态：`SetMirrorAndInput(bool)` 同时设置两者；`ToggleMirrorAndInput()` 供传送门切换；保留 `IsMirrored`。
- 相机管理：`TeleportRelative(Transform, Matrix4x4)`、`MirrorPendingCameraPosition(Transform)`、`SnapCameraToTarget()`。

沿用输入基线、换玩家恢复、禁用恢复投影和输入的规则。总控只提交输入和转发执行命令，不复制移动、跳跃或跟随算法。

### 4. 鼠标状态与镜像世界坐标

开放每帧只读鼠标快照：`MousePosition`、`MouseDelta`、`MouseScrollDelta`，以及 `MouseButtonHeld/Pressed/Released(int)`。本期不新增鼠标玩法。

总控同时提供 `ScreenToWorldPoint(...)` 和 `MouseWorldPosition`，作为后续点击、拖拽、Physics2D 检测的唯一坐标转换入口。世界坐标在调用时根据当前相机投影计算，不能沿用上一切换前缓存，也不能在镜像后无条件再翻一次屏幕 X。

用已知世界点执行 `WorldToScreenPoint → 总控 ScreenToWorldPoint` 往返验证，分别覆盖正常/镜像、屏幕中心/左右区域，确认转换与当前投影一致，避免漏补偿或双重补偿。原始鼠标位移仍明确表示屏幕空间，不与世界位移混用。

### 5. 收拢相机传送与传送门调用

把 `PortalPair` 中无 `CameraFollow2D` 时的矩阵分解、裸相机变换和位置镜像回退移入总控。存在 `CameraFollow2D` 时只调用其现有 API，待传送变换仍由 `CameraFollow2D.LateUpdate` 应用，跟随、前瞻和平滑规则不移动。

`PortalPair.cameraMirror` 改为 `PlayerControlManager playerControl`，用 `[FormerlySerializedAs("cameraMirror")]` 保留 Inspector 数据。优先使用显式引用和同一台跟随相机上的总控，避免分别全局查找而控制不同相机。

保持原传送顺序：计算出口与相对矩阵 → 玩家物理传送和速度变换 → 总控登记相机相对传送 → 同向时先联动反转，再登记相机位置镜像 → 下一相机 LateUpdate 应用。`PortalPair` 继续负责碰撞、出口、速度、冷却、动画和捕获刷新，不再直接调用 `CameraFollow2D` 或修改相机 Transform。

## 关键文件

- `Assets/Scripts/PlayerCameraMirror.cs` → `Assets/Scripts/PlayerControlManager.cs`
- `Assets/Scripts/PlayerController2D.cs`
- `Assets/Scripts/PortalPair.cs`
- `Assets/Scripts/CameraFollow2D.cs`：复用现有跟随与待传送 API，原则上无需修改。
- `Assets/Tests/PlayMode/PlayerControllerPlayTests.cs`
- `Assets/Tests/PlayMode/PortalTeleportTests.cs`

## 验证

1. 保留并更新现有移动、跳跃、镜像奇偶性、禁用恢复、换玩家基线和传送测试。
2. 验证程序移动优先于设备输入、传 0 仍保持接管、清除后恢复设备控制、禁用总控清除设备移动。
3. 验证独立输入反转不影响投影、独立相机镜像不影响输入、联动 API 同步两者。
4. 验证正常和镜像状态下世界点与屏幕点往返一致，覆盖中心及左右位置；镜像切换后立即可用，不需等待下一帧。
5. 验证相机待传送与待镜像只应用一次，随后恢复正常跟随；回归同向/异向和连续传送。
6. 运行完整 Unity PlayMode 测试，并手动验收 WASD 对按抵消、空格可变跳高、鼠标状态采集和镜像下鼠标世界检测。
7. 不修改或提交当前独立的 `GraphicsSettings.asset`、`TeatScene.unity` 及其 `.meta` 改动。
