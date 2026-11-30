---
name: milestones-recent-fixes
description: 九个功能里程碑、最近五个关键提交、当前风险与历史测试基线。
when_to_use: 评估功能成熟度、理解近期 bug 修复或安排视觉与工程验收时使用。
source: main @ 71bdb0e；测试记录日期 2026-11-20
---

# 里程碑与近期修缮

里程碑回答“能力何时成型”，近期提交回答“当前边界为什么这样处理”。它们不能替代源码：早期方案可能已回退，只有 `main @ 71bdb0e` 的实现和明确保留的契约才能作为当前行为。

## 九个能力里程碑

```yaml
M1 地形系统成型: Tilemap 地图；10 个 Tile（普通、深灰、4 方向斜坡 × 2 色）；1px 描边
M2 双门成像: 两台独立相机实时渲染、双门交叉输出、半屏裁剪
M3 遮罩与朝向: SpriteMask 上下遮罩、Facing 属性、遮罩朝向玩家眼睛
M4 旋转传送门: 任意角度旋转、玩家显示与物理分离、地形动态开洞
M5 相机镜像: 同向门镜像、投影矩阵 m00 翻转、输入反转持久化
M6 业务集中: 传送规则归入 PortalPair；PlayerControlManager 统一输入与相机总控
M7 自由移动门: 相对运动扫掠、补墙碰撞体、高速撞墙动量缓存
M8 门枪系统: experiment/portal-gun-placement 分支完成射线放门、对象池、双正弦拖尾、撞墙粒子、连续表面、同色冷却、异色闪光和预制体
M9 手感与边界修缮: 墙面角度朝向、入口门冷却豁免、门碰撞不再截断动量
```

## `71bdb0e`：避免门碰撞截断玩家动量

问题是玩家高速下落穿门后，出口速度会立即被截到 `maxFallSpeed`，表现为动量突然丢失。旧实现由传送门直接修改 `Rigidbody2D.velocity`，而玩家又可能落在出口碰撞箱内；冷却期间的物理解算随即清除出口速度。

修复把玩家中心碰撞点放到出口外表面之外，安全距离的核心表达是 `gateThickness/2 + centerPointRadius + exitMargin`；当前实现还考虑 `gateContactOffset`。PortalPair 不再直接操作刚体速度，而是调用 `PlayerController2D.SetPortalExitVelocity` 提交映射后的运动状态。高速下落动量不能在单步内截断到终端速度，只能通过额外阻尼逐渐回落。

影响文件是 [PortalPair.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/PortalPair.cs) 与 [PlayerController2D.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/PlayerController2D.cs)。

## `4072f30`：按入口门豁免传送冷却

旧版把冷却同时作用于双门，玩家从 A 传到 B 后立即从 B 返回 A 时会被错误拦截。修复后，冷却只限制本次出口门，入口门保持豁免。

`_cooldownEntry` 记录冷却关系中的豁免门，扫掠只跳过应受限的另一门。冷却期间若从另一门成功进入，会取消剩余冷却且不重新计时。改动集中在 PortalPair；字段命名有历史痕迹，判断时应以当前扫掠逻辑和测试语义为准。

## `60d21ec`：按墙面角度优化放门朝向

旧版只区分竖直墙和水平面，斜墙上朝向过于粗糙。修复引入双模式：偏竖直墙按命中法线 X 符号选边，地面或天花板按玩家相对方位与双门互斥选边。

```csharp
float placementModeAngleN = 30f; // 两种摆放模式的墙面切线角划分阈值
```

影响 [PortalPlacementSystem.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/PortalPlacementSystem.cs) 和 PortalPair。

## `02ecee5`：纳入过程设计文档

这次提交把 `18` 份过程性设计文档纳入 `.trae/documents/`，其中玩家相关 `7` 份、相机相关 `3` 份、传送门相关 `7` 份、其他 `1` 份。它们用于保留设计决策的历史依据；过程方案若与当前代码不同，只能作为历史权衡阅读。

## `9c1708c`：保留门枪分支拓扑

`Merge branch 'experiment/portal-gun-placement'` 把功能分支合入 main，禁用 fast-forward，完整保留 `12` 个原始提交。这样保留了门枪功能的开发脉络，不能用后续线性化改写这段历史。

## 当前已知风险

### 遮罩像素未验证

测试只校验遮罩节点、排序和高度，不校验像素。曾出现 Portal View 以整块着色画面叠加、未裁成门洞的现象，因此视觉验收仍需单独确认实际画面。

### 静态光带不跟随运行时尺寸

改变 `PortalHeight` 不会重设静态光带的 scale 或粒子 shape。运行时调整门洞高度时，视觉提示可能与门洞不同步。

### Portal view 排序层未使用

`Portal view` 仍是预留排序层，Portal View 实际位于 Portal A/B 层。它目前主要是语义不清晰的低优先级问题。

### 每帧捕获有开销

两台 Portal Camera 默认每帧执行 `Render` 并做半屏裁剪，性能敏感场景需要关注。原稿还记录了 `captureCamera.enabled=true` 时 URP 可能自动再渲染一次的风险；当前 RegionSnapshotCamera 会保持相机 disabled，只在 Capture 中手动 Render，旧的双重调度描述不能冒充当前行为。

### PortalHintBeam 可能被构建剥离

Shader 仅由运行时 `Shader.Find` 引用，没有材质资产持有，Player 构建可能剥离它。发布前加入 `Graphics Settings → Always Included Shaders` 可缓解。

### carveTerrain 运行时开关有边界情形

从 `false` 改回 `true` 时，如果 PortalTerrainCarver 已存在且宽度未变，原基线记录 PortalPair.Update 不会重新启用组件。这是运行时切换开关的特定风险，不代表编辑态初始配置失效。

### ProjectBuilder 已落后

旧工具仍使用主相机 `5.625`、旧位置、`PortalHeight = 3`、`openDuration = 0.3` 等参数，禁止运行 Rebuild。当前场景只能手动维护，不能用旧工具一键覆盖。

## 测试基线

```yaml
用例总数: 39
通过: 38
失败: 0
跳过: 1  # 无图形环境下跳过真实快照图像检查
最近验证日期: 2026-11-20
```

这是已有记录，本次文档重写没有运行测试。

## 后续可能方向

可以考虑增加遮罩像素验证、按隔帧或降分辨率优化捕获、把 PortalHintBeam 加入 Always Included Shaders、让 ProjectBuilder 跟进当前场景、启用 Portal view 排序层，以及让静态光带跟随 PortalHeight。它们只是基于现状的合理推断，不代表已经规划或承诺的工作。

上一篇：[提交时间线](01-timeline.md) · 下一篇：[硬约束清单](../05-appendix/01-constraints.md)
