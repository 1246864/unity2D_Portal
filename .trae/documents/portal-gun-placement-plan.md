# 传送门枪：鼠标射线放门

> 本文保留初版实现方案。后续版本已为 Tilemap 增加连续表面长度校验、沿切线自动偏移和门体离墙偏移；第 2、3 节中“严格采用首个命中点”“不额外偏移”等描述仅表示当时方案。当前算法见 [portal-placement-continuous-surface.md](./portal-placement-continuous-surface.md)，模块流程见 [portal-projectile-modules.md](./portal-projectile-modules.md) 第 4 节。

## Context

当前项目已有可自由移动/旋转的双门、显式重定位通知、地形开洞恢复、交叉捕获和开门动画，但门的位置仍主要由场景预设或代码直接修改。此次增加“传送门枪”玩法：不绘制枪和弹道，玩家以当前鼠标方向瞄准；左键放置蓝门 A，右键放置红门 B；对应门移动到射线路径上的第一个墙面/地面，并从头播放自己的开门动画。

## 实现方案

### 1. 在 PortalPair 接入鼠标放门

修改 `Assets/Scripts/PortalPair.cs`，不新增运行时脚本：

- 在 `LateUpdate()` 开头调用放门输入处理，确保先经过 `PlayerControlManager.Update()` 的本帧鼠标采集。
- 通过现有 `playerControl.MouseButtonPressed(0)` / `MouseButtonPressed(2)` 分别触发 `CaptureGroupSide.A` / `B`；两个分支独立，允许同帧分别更新两门。
- 使用现有 `MouseWorldPosition`，不旋转玩家物理根节点，不复用已承担传送镜像职责的 `flipX`。
- 增加公开领域 API：`bool TryPlacePortal(CaptureGroupSide side, Vector2 mouseWorldPosition)`，供实际输入和 PlayMode 测试共同调用。

### 2. 射线只检测第一个有效地形表面

- 起点使用玩家 `CenterPoint` 的世界位置，尚未生成时退回玩家根节点。
- 方向为 `mouseWorldPosition - origin`；鼠标只决定方向，不限制射程，因此鼠标位于墙前近距离时仍能命中更远的墙。
- 方向接近零、没有命中或命中法线无效时返回 `false`，门姿态、动画和地形均不变。
- LayerMask 复用玩家的 `groundMask & ~portalContactMask`，不检测 Trigger，也不让 Snapshot(8) 门碰撞体成为落点。
- 使用预分配的 `RaycastHit2D[]` 和 `ContactFilter2D`，遍历结果选择最近有效命中；防御性跳过玩家自身碰撞体。
- 不增加额外地形吸附、可容纳整扇门的空间搜索或表面尺寸校验，严格采用首个命中点。

### 3. 按表面法线摆放任意角度的门

设归一化命中法线为 `normal`，法线角为 `α = Atan2(normal.y, normal.x)`：

- `normal.x < 0` 时使用 `PortalFacing.Left`，根节点 Z 角为 `α - 180°`。
- 其他情况使用 `PortalFacing.Right`，根节点 Z 角为 `α`。
- 通过 `group.Facing` 属性修改朝向，让现有 `ApplyFacingStates()` 统一维护 A/B 的半屏、View 缩放及翻转，不直接改这些视觉字段。
- 使用 `SetPositionAndRotation()` 将门根节点放到 `hit.point`，保留门原来的世界 Z；墙面、地面、天花板和斜坡共用此规则。
- 结果必须满足 `OpeningDirection ≈ hit.normal`、`BackDirection ≈ -hit.normal`。门中心不额外沿法线偏移，避免门与表面之间留下未切割的薄碰撞条。

### 4. 复用现有重定位、开洞、动画和捕获流程

每次成功放置严格按以下顺序执行：

1. 计算目标位置、Facing 和旋转。
2. 设置 `group.Facing`，再设置门根节点位置与旋转。
3. 调用 `NotifyPortalRelocated(group)`，让下一物理步把此次变化视为瞬移，避免旧、新位置之间形成假的扫掠通道；不直接写门的 Rigidbody2D。
4. 调用 `SetPortalTerrainState(group, true)`，复用当前门洞登记和局部刷新；不通过禁用/启用门对象实现重放，避免额外恢复和重切。
5. 只对被放置的门调用 `PlayOpenAnimation()`；该方法自身会清零进度并立即复位遮罩，另一扇门的动画不受影响。
6. 设置 `_forceCapture = true`，由本帧现有 `LateUpdate()` 路径在两门姿态都更新后统一刷新捕获与半屏成像。

### 5. 场景与说明

- 在 `Level01.unity` 和 `TeatScene.unity` 将现有 Main Camera 上的 `PlayerControlManager` 显式接到 `PortalPair.playerControl`，避免依赖运行时全局查找。
- 不修改玩家 Prefab，不新增枪、准星、弹道、LineRenderer 或新 Portal Prefab。
- 仅在 `README.md` 操作表补充“鼠标瞄准、左键蓝门 A、右键红门 B”，不顺带改写过时的其他项目说明。

## 关键文件

- `Assets/Scripts/PortalPair.cs`：鼠标输入适配、射线检测、法线朝向换算和放门编排。
- `Assets/Scripts/CaptureDisplayGroup.cs`：只复用现有 `Facing`、`OpeningDirection`、`PlayOpenAnimation`，原则上无需修改。
- `Assets/Scripts/PortalTerrainCarver.cs`：只复用现有旧洞恢复和新洞切割，原则上无需修改。
- `Assets/Tests/PlayMode/PortalTeleportTests.cs`：放门核心回归用例。
- `Assets/Tests/PlayMode/PortalTerrainCarverTests.cs`：通过新入口验证地形恢复与重切。
- `Assets/Scenes/Level01.unity`、`Assets/Scenes/TeatScene.unity`：补全现有管理器引用。
- `README.md`：补充操作说明。

## 验证

新增聚焦的 PlayMode 覆盖，不依赖真实鼠标或正式场景：

1. A/B 分别放置时只移动目标门，并且只增加目标门的 `OpenAnimationCount`；重复放同一门也会重新从关闭状态播放。
2. 同方向存在两块地形时选择最近命中；鼠标距离不限制射程；Trigger、门层和玩家自身不作为落点。
3. 零方向和无命中时返回 `false`，原门姿态、动画次数不变。
4. 墙面、地面及旋转斜坡放置后，门位置等于命中点，Z 保持不变，`OpeningDirection` 与命中法线一致。
5. 通过新入口重定位后，下一物理步不产生旧位置到新位置的假扫掠传送。
6. 带地形夹具中重复放门后，旧门洞恢复、新门洞正确切割，另一门状态不受干扰。

完成后运行完整 PlayMode 套件，确认新增用例及现有角色、传送、相机、地形用例均通过；无图形环境只允许既有真实快照图像检查按原规则跳过。最后在 Unity 中试玩两个场景，确认左/右键、任意表面朝向、开门动画和双门画面刷新符合预期。
