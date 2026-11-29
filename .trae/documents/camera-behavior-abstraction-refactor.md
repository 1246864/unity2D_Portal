# 相机行为抽象与传送控制重构

## Context

当前 `CameraFollow2D` 同时负责常规跟随、传送位姿映射和传送位置镜像，`PlayerControlManager` 又负责投影镜像与输入反转，导致后续增加固定镜头、分镜等行为时需要复制传送逻辑。此次重构要把“持续相机行为”与“相机自身的一次性传送/投影状态”拆开，同时保持现有默认表现。

已确认的规则：

* `followPlayerTeleport` 默认 `true`，完整执行当前相机相对传送工作流。
* 设为 `false` 时，跳过相机位置/旋转/缩放的相对传送、待传送位置镜像和同向门投影镜像；常规行为仍继续执行。
* `false` 下进入同向门时不切换持久输入反转；若触发时正按住 A/D，则设备输入相对当前状态临时反转，触发时按下的方向键全部松开后清除。程序输入不被该设备临时状态修改。

## 推荐结构

### 1. 新增 `CameraController2D` 控制器基类

由现有 `PlayerControlManager` 继承，避免给旧场景增加组件或替换脚本 GUID。

职责：

* 持有当前 `CameraBehavior2D`，提供行为切换 API；未指定时自动绑定同对象的现有跟随行为。
* 提供序列化字段 `followPlayerTeleport = true`。
* 集中管理待传送玩家显示节点、相对矩阵、待位置镜像，以及实际相机 Transform 写入。
* 独立持有 `mirrorHorizontally` 和投影矩阵应用/复位；行为类不接触镜像或输入状态。
* 保留 `SetCameraMirrored`、`TeleportRelative`、`MirrorPendingCameraPosition`、`SnapCameraToTarget` 等入口，并迁移 `Decompose2D`。

### 2. 新增 `CameraBehavior2D` 行为基类

* 模板化 `LateUpdate`：仅当前激活行为执行；先让控制器应用待传送位姿，成功传送后调用行为复位钩子并跳过本帧常规 `Tick`，否则执行 `Tick`。
* 提供 `Target`、传送后复位、`SnapToTarget` 等少量可覆盖接口，不实现固定镜头或分镜。
* 无控制器时允许独立运行，保持现有测试单独创建 `CameraFollow2D` 的用法；禁用 `PlayerControlManager` 后跟随行为仍可运行。

### 3. 收敛现有组件

* `CameraFollow2D` 改为跟随行为，只保留目标、偏移、平滑、旋转、前瞻和回正跟随算法；传送后的角度、速度、前瞻缓存复位移动到行为钩子。
* `PlayerControlManager` 只保留玩家/鼠标输入、持久输入反转及传送门输入协调。玩家目标通过抽象行为的 `Target` 获取，不再依赖具体跟随类 API。
* `PortalPair` 仍判断两门是否同向，但改为调用一个统一的同向门传送 API，不再分别操控投影、输入和待传送位置镜像。

## 同向门精确时序

### `followPlayerTeleport = true`

1. `PortalPair` 在玩家移动前记录相机相对玩家显示节点的矩阵。
2. 玩家完成传送后登记相机相对传送。
3. 同向门执行现有投影镜像、持久输入反转和待传送位置镜像。
4. 激活行为在 `LateUpdate` 应用相对位姿与可选位置镜像，复位自身跟随缓存，并跳过本帧常规跟随。

### `followPlayerTeleport = false`

1. 控制器忽略并清理相机待传送请求，不修改相机位姿，也不登记位置镜像。
2. 同向门不切换投影镜像和持久输入反转。
3. 若当前按住方向键，则切换一次“按住期间临时反转”：再次触发同向门时也可切回；触发键全部松开、切换玩家或停用总控时清除。
4. 当帧继续执行激活行为的常规 `Tick`；当前跟随行为会按既有平滑规则追随新位置，未来的固定镜头/分镜则保持各自行为。

## 文件改动

* 新增 `Assets/Scripts/CameraController2D.cs`：激活行为、相机传送、投影镜像与矩阵分解。
* 新增 `Assets/Scripts/CameraBehavior2D.cs`：行为模板及生命周期钩子。
* 修改 `Assets/Scripts/CameraFollow2D.cs`：迁移为可插拔跟随行为，保留序列化参数名和默认算法。
* 修改 `Assets/Scripts/PlayerControlManager.cs`：继承控制器，保留输入门面，增加同向门协调和按住期间临时反转。
* 修改 `Assets/Scripts/PortalPair.cs`：使用统一同向门 API，保持其他传送、速度与透明逻辑不变。
* 修改 `Assets/Editor/ProjectBuilder.cs`：创建相机时补齐 `PlayerControlManager` 并关联玩家与 `PortalPair.playerControl`；不执行旧场景重建。
* 修改两个现有场景的 `PlayerControlManager` 序列化数据，显式写入 `followPlayerTeleport: 1`；保留原组件、脚本 GUID 和跟随参数。
* 不修改 `RegionSnapshotCamera`，它只读取主相机视野，不属于行为调度。
* 不新增测试文件，不实现未要求的固定镜头或分镜行为。

## 验证

1. 编译检查现有 Runtime、Editor 和 PlayTests 程序集，确认旧 API 调用与序列化引用无缺失。
2. 由现有 PlayMode 验收流程回归：独立跟随、旋转/回正、投影与输入独立性、禁用恢复、玩家切换和传送后相机角度。
3. 手动验收默认分支：同向/异向及连续传送与重构前一致。
4. 手动验收关闭分支：相机无相对瞬移和投影切换；按住 A/D 穿同向门时输入临时反转，全部松开触发键后恢复；未按方向键时之后的新输入保持正常；程序输入不受影响。
5. 检查 `Level01`、`TeatScene` 无 Missing Script，`followPlayerTeleport` 均为 `true`，原跟随参数未丢失。
