# 玩家与物理双动作系统封装

## Context

当前 `PlayerController2D` 把水平移动、垂直移动、传送门超速保护和墙滑混在同一流程中，导致玩家控制与物理动量的边界不清晰。用户明确指出这是两个不同的动作系统，需要抽象封装，而不是继续增加条件分支。

本次在同一 `PlayerController2D.cs` 内建立两个内聚动作系统：玩家动作系统负责地面和普通低速墙滑；物理动作系统负责空中、跳跃弧线、原生重力和高速贴墙制动。外层控制器只提供共享输入、接触、跳跃请求、传送及系统切换。保留 6.2 格满跳、4.8 格墙跳、可变跳高、跳跃缓冲、土狼时间和低速墙滑，不新增运行脚本。

## 核心抽象

### 外层 `PlayerController2D`

只负责：

- 共享输入、跳跃缓冲、土狼时间、墙跳方向锁。
- 地面与地形墙探测，统一使用 `groundMask & ~portalContactMask`；门层默认第 8 层。
- 生成普通跳/墙跳请求，选择当前动作系统并执行切换。
- 重生、传送、视觉回正和公开测试状态。
- 每个 `FixedUpdate` 只调用一次当前系统的 `Tick(dt)`。

在同一文件内添加轻量私有抽象基类和两个实现：

- `ActionSystem`：持有外层控制器引用，提供 `Enter / Tick / Exit / OnTeleport`。
- `PlayerActionSystem`：封装玩家直接运动。
- `PhysicsActionSystem`：封装物理惯性运动。

嵌套系统通过外层引用读取共享配置和接触数据，不再引入庞大的上下文对象。任意时刻只有一个系统能执行运动 Tick；`Enter/Exit` 只整理内部状态，不写速度。外层仅在起跳请求、位置瞬移和重生这些明确入口调用对应系统的专用方法或直接写刚体。

## 两个动作系统

### 1. `PlayerActionSystem`

负责：

- 地面水平加速、减速和斜坡运动。
- 低速真实地形墙上的玩家水平控制。
- 普通墙滑：持续朝墙输入时，从 `wallSlideStartSpeed`（4）逐渐恢复到 `maxFallSpeed`（24）。
- 用连续墙滑锁存避免墙滑速度恢复后再次超过 4 时切回物理系统；松开推墙或失去墙接触才解除锁存。

`IsWallSliding` 由该系统提供。地面或低速墙接触时，`AirControlAuthority` 为 1。

### 2. `PhysicsActionSystem`

负责：

- 空中方向力：`输入 × airAcceleration × 当前权限`，跳跃在 0.3–0.8 秒衰减，普通离地 0.3 秒后归零。
- 空中松键不主动刹车，同向超速不主动衰减，不再区分速度是否来自传送门。
- 起跳初速度、长按维持、可变跳高及上升阶段重力/顶点修正。
- 下落完全使用 `Physics2D.gravity × Rigidbody2D.gravityScale`，不做脚本下落倍率、终端速度或高速恢复 Clamp。
- 高速贴墙但不推墙：保持完整物理运动，垂直速度不因墙接触降低。
- 高速贴墙且持续推墙：通过向上力制动。新增 `highSpeedWallBrakeAcceleration`，默认约 380；当前有效重力 160 时净减速约 220。
- 降到 `wallSlideStartSpeed` 附近后，由外层切换到玩家系统，而不是自己同时执行普通墙滑。

空中计时、跳跃推进方向和剩余时间均封装在物理系统内。只有真实系统切换的 `Enter` 才重置空中计时，传送不会调用 `Enter`。

## 每帧顺序与切换条件

固定顺序：

1. 更新共享计时与输入锁。
2. 探测地墙接触并排除门层。
3. 跳跃请求优先：普通跳/墙跳切换到物理系统，由物理系统执行 `StartJump`。
4. 无跳跃时解析动作系统切换。
5. 只执行当前系统的 `Tick(dt)`。
6. 重生检查并记录 `VelocityBeforePhysics`。

切换规则：

- **任意系统 → Physics**：起跳；玩家系统失去地墙支撑；非连续墙滑状态在墙上重新加速到高速。
- **Physics → Player**：落地立即切换；没有上升跳跃驱动且墙接触速度已降到低速时切换。
- **高速墙接触保持 Physics**：即使正在推墙，也等制动到低速后才交还玩家系统。
- **上升擦墙保持 Physics**：避免打断可变跳高和上升弧线。
- **仅传送门接触不切换**：碰撞回调不直接改变系统，统一在 FixedUpdate 根据真实地墙接触处理。

只使用现有 `wallSlideStartSpeed` 作为交接阈值，配合连续墙滑锁存防抖，不新增另一套迟滞参数。

## 传送门边界

- `SetPortalExitVelocity()` 仅写刚体速度和 `VelocityBeforePhysics`，不切系统、不重置空中计时、不设置动量保护标记。
- `TeleportCore()` 清除旧位置失效的接触和墙滑锁存，但保持当前动作系统及其空中权限进度。
- `TeleportWithPortalRotation()` 保存并恢复物理系统的剩余长按跳跃和推进方向。
- 普通 `Teleport()`/重生使用独立的生命周期重置入口；不能与门传送混用。
- `PortalPair` 继续只负责扫掠、速度映射、出口安全偏移和调用动作系统外部 API，预计无需修改。

## 清理与配置

- 删除 `_portalHorizontalDirection`、传送门超速保护、`airDeceleration`、`overSpeedDeceleration`。
- 删除 `fallGravityMultiplier`、`fallOverspeedDeceleration` 和全局 `ClampFallSpeed()`。
- `maxFallSpeed` 保留序列化名称，但只用于普通玩家墙滑。
- 原 `ApplyHorizontalMovement()` / `ApplyVerticalMotion()` 的运动写入职责迁入两个动作系统，不再并列执行。
- 更新 `PlayerController2DEditor` 和 `Player.prefab` 的失效字段、说明及新增配置；不修改场景、相机或地形切割。

## 回归测试

### `PlayerControllerPlayTests`

- 保留 6.2 满跳、可变短跳、缓冲、土狼时间、4.8 墙跳及方向锁。
- 将空中松键刹车改为空中松键保持动量，验证方向力衰减。
- 验证自由下落严格符合原生重力，可超过旧 24 终端速度；高速自由下落不会自动恢复。
- 验证落地立即进入玩家系统并刹车，低速碰墙进入玩家墙滑。
- 新增高速墙完整链路：不推墙不减速；持续推墙明显减速；低速后切玩家系统；交接期间不会执行两个系统。
- 验证连续墙滑速度恢复后不回跳物理系统，松推墙后重新高速推墙才再次制动。

### `PortalTeleportTests`

- 保留真实下落穿门后的水平动量、长按跳跃、任意角度映射和出口安全偏移测试。
- 断言入口/出口门接触不触墙、不墙滑、不强制切换动作系统，物理系统的空中权限进度连续。
- 新增即使 `groundMask` 包含门层，门也不会被地墙探测接管的回归测试。

## 验证

1. 编译 `Platformer.Runtime`、`Platformer.Editor`、`Platformer.PlayTests`。
2. 运行玩家与传送门专项 PlayMode 测试，确认关键链路通过。
3. 运行完整 PlayMode 回归并报告准确结果；既有相机和地形切割失败单独列出，不顺带修改。
4. 检查 `git diff --check`、最终改动范围和场景状态，不提交 Git。
