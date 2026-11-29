# PortalPair 放门请求封装与子弹光束

## Context

当前鼠标放门虽已能工作，但 `PortalPair` 仍直接读取 `PlayerControlManager` 的鼠标状态，并自行推导发射起点，输入方与门户系统耦合。用户希望先完成职责迁移：玩家侧只提交 A/B、线段起点和鼠标目标点，`PortalPair` 统一负责射线、放门及后续效果；先验证并提交这一阶段，再实现子弹光束。不制作 PortalPair 预制体。

## 输入坐标提供者核对

现有 `PlayerControlManager.MouseWorldPosition`（第 36～46 行）已经结合当前受控相机，将鼠标屏幕坐标转换为世界平面坐标；底层统一走现有 `ScreenToWorldPoint()`（第 213～220 行），也覆盖相机镜像状态。因此本方案**不新增坐标转换逻辑，也不新增数据提供者接口**。

阶段一形成的三参 `TryPlacePortal(side, origin, mouseTarget)` 本身就是与提供者无关的数据边界：当前由 `PlayerControlManager` 提供转换后的 `mouseTarget`；用户以后实现新的数据提供者时，直接向该 API 提供同一组世界坐标即可，不需要修改 PortalPair。

## 阶段一：迁移放门请求并封装 PortalPair

### 玩家侧只发请求

修改 `Assets/Scripts/PlayerControlManager.cs`：

- 增加 `PortalPair portalPair` 引用，表示接收当前玩家放门请求的系统。
- 在现有 `Update()` 完成鼠标采集和玩家解析后，左键 `0` 请求 A、右键 `1` 请求 B；两个独立分支保留同帧放两门的行为，中键不触发。
- 从玩家 `CenterPoint` 取得线段起点，未生成时退回玩家根节点；目标点使用现有 `MouseWorldPosition`。
- 仅向 `portalPair` 发请求，不做射线、门 Transform、开门动画或光束逻辑；请求前确认 `portalPair.player` 与当前玩家一致。

### PortalPair 不再读取鼠标

修改 `Assets/Scripts/PortalPair.cs`：

- 删除 `LateUpdate()` 中的输入处理调用和整个 `HandlePortalPlacementInput()`。
- 将现有 API 直接改为 `TryPlacePortal(CaptureGroupSide side, Vector2 origin, Vector2 mouseTarget)`，不保留无意义的旧签名转发层。
- `origin` 是玩家提供的发射线段起点，`mouseTarget` 只决定方向；其余最近地形命中、掩码、自身过滤、法线朝向、重定位、开洞、动画和捕获逻辑保持现有行为。
- 保留 `player` 场景实例引用，用于地墙掩码、自身过滤及既有传送；保留 `playerControl` 仅用于既有相机传送/镜像，不再作为放门输入来源。
- 不修改 `PlayerController2D`，不实例化玩家，也不把“玩家预制体资产”误当作运行时的玩家实例。

### 接线与测试迁移

- `PlayTestFixtures.cs` 补充 `Control.portalPair = Pair`，与正式场景一致。
- `Level01.unity`、`TeatScene.unity` 将 Main Camera 上新增的 `portalPair` 指向现有 Portal Pair；原 `PortalPair.player/playerControl` 引用保持不变。
- 将 `PortalTeleportTests.cs`、`PortalTerrainCarverTests.cs` 的所有放门调用迁移到三参 API，显式传入起点和鼠标目标点，不加载正式场景。
- 运行放门、传送、地形及完整 PlayMode 回归。既有 `High_Speed_Wall_Push_Brakes_Then_Hands_Off_To_Player` 失败若仍出现，单独记录，不扩展修复无关玩家运动逻辑。

### 阶段一 Git 提交

验证后按仓库 Git 流程检查状态、差异和近期提交风格，将当前尚未提交的放门功能、右键修正、本次职责迁移、测试、场景接线和 README 操作说明作为一个连贯提交提交。建议信息：

`refactor(portal): 封装玩家放门请求与 PortalPair 职责`

不提交 Logs、测试结果或临时文件。此提交完成前不写光束代码。

## 阶段二：PortalPair 内部实现子弹光束

### 自包含的短闪光束

在 `PortalPair.cs` 内实现，不新增预制体、枪械、弹丸或外部场景节点：

- Awake 时在 PortalPair 下保证存在 `Placement Beam A/B` 两个子节点，各有一个常驻 `LineRenderer`，初始禁用。
- 两条线共用一份运行时创建并负责销毁的无光照材质；复用 `CaptureDisplayGroup` 现有 A 蓝/B 红颜色和 `Portal light band` 排序层，必要时仅将这些常量改为 `internal`。
- 在 PortalPair 暴露简单参数：线宽默认约 `0.06`、闪光时长默认约 `0.08` 秒；配置 `positionCount=2`、`useWorldSpace=true`，不需要粒子系统。

### 播放规则

- 只有射线成功命中并完成放门后才播放，失败射线不画新光束。
- 端点严格为请求 `origin` 和实际 `hit.point`，不是鼠标目标点，也不延伸到无限远。
- A 使用蓝色、B 使用红色；同侧重复射击重置端点和寿命，同帧 A/B 的两条线独立存在和计时。
- 在 `Update()` 中推进寿命并淡出，到期禁用；`OnDisable()` 清理显示和计时，材质在 `OnDestroy()` 销毁。
- 光束在开门流程末尾触发，不改变既有门碰撞、地形和捕获顺序。

### 阶段二验证

在现有 `PortalTeleportTests.cs` 添加聚焦用例：

1. A/B 成功放门分别显示蓝/红线，端点等于请求起点和实际命中点，另一侧不会被错误触发。
2. 同帧 A/B 可同时显示并独立计时；同侧重放会更新端点并重新开始寿命。
3. 零方向、未命中不创建新光束。
4. 超过配置时长后自动禁用，停用 PortalPair 时无残留。

再次运行相关及完整 PlayMode；光束阶段结束后报告改动和测试结果，**不自动创建第二个 Git 提交**，除非用户另行要求。

## 关键文件

- `Assets/Scripts/PlayerControlManager.cs`：仅负责鼠标采集、玩家起点计算和请求分发。
- `Assets/Scripts/PortalPair.cs`：放门请求服务及后续光束生命周期。
- `Assets/Scripts/CaptureDisplayGroup.cs`：仅共享现有颜色和排序常量。
- `Assets/Tests/PlayMode/PlayTestFixtures.cs`、`PortalTeleportTests.cs`、`PortalTerrainCarverTests.cs`：请求 API 与光束回归。
- `Assets/Scenes/Level01.unity`、`Assets/Scenes/TeatScene.unity`：现有对象引用接线。
