# PortalPair 协调放门系统与池化子弹系统改造计划

## Context

当前 `PortalPair` 在成功放门后创建一条瞬时 `LineRenderer` 光束，且 miss 没有视觉。本次要替换为圆形高速子弹：A/B 共用对象池并显示蓝/红色，沿途留下无重力悬浮小粒子，撞墙时爆发更多、更大且受重力的粒子。

最新职责约束是：**门和子弹是两个独立系统，PortalPair 在射击链路中只负责射线检测、结果分流和同帧调度。** hit 时同时发起放门系统和子弹系统，二者结果互不依赖；miss 时只发起子弹系统；零方向等无效请求两者都不发起。`TryPlacePortal` 的布尔返回值只表示门是否成功生成。

保留现有同步射线和即时放门玩法，不等待子弹抵达才开门；不制作 PortalPair 预制体，不新增输入坐标接口，不自动提交 Git。

## 1. 职责拆分

### PortalPair：射击协调者

修改 `Assets/Scripts/PortalPair.cs`，保留其原有传送、门连接、地形和捕获职责。本次射击链路只负责：

1. 校验 Pair 可用、side 为 A/B、玩家/控制器存在、方向非零和层掩码有效。
2. 沿用现有无限距离 Physics2D 射线、Trigger/自身/门过滤和最近命中选择；不能用 miss 视觉长度截断 gameplay 射线。
3. hit 时计算实际命中点；miss 时计算最大视觉射程终点。
4. 按规则同帧调用两个独立系统，不让任一系统的失败或缺失阻塞另一个系统。

### PortalPlacementSystem：放门系统

新增 `Assets/Scripts/PortalPlacementSystem.cs`，实现为普通 `sealed class`，不新增场景组件或 Update 生命周期。

* 由 PortalPair 在 Awake 构造并持有，入口接收 side 和 `RaycastHit2D`，返回门是否成功生成。
* 从 PortalPair 移入法线校验、Facing/旋转计算、目标门 Transform 更新和开门流程；不迁移传送、门碰撞、运动跟踪等其余逻辑。
* PortalPair 增加少量内部入口：`GetGroup(side)` 复用已缓存的 `_groupA/_groupB`，`RequestCaptureRefresh()` 设置原有 `_forceCapture`。
* 成功时保持原顺序：设置 Facing/Transform → 现有 public `NotifyPortalRelocated` → 现有 public `SetPortalTerrainState` → `PlayOpenAnimation` → `RequestCaptureRefresh`。
* Group 缺失、法线无效等只返回 `false`，不直接影响子弹系统。

### PortalProjectileSystem：子弹与池系统

新增 `Assets/Scripts/PortalProjectileSystem.cs`，作为挂在 **Portal Pair 同一 GameObject** 上的独立组件，拥有：

* 圆形子弹预制体引用、速度、预热数量和最大闲置容量。
* 一个 `UnityEngine.Pool.ObjectPool<PortalProjectile>` 和活动实例列表，A/B 不拆池。
* `Launch(side, origin, endPoint, emitImpactOnArrival)` 与 `ReleaseAllProjectiles()`。
* 池创建、预热、Get/Launch、自然完成回收、Release 清理和销毁。预热需先 Get 多个不同实例再统一 Release；最大容量只限制闲置保留数，池空可继续扩容。
* 每次 Launch 完整覆盖颜色与状态，保证同帧 A/B、同侧连射和跨色复用互不污染。
* 自身 `OnDisable/OnDestroy` 清理活动与闲置实例。PortalPair 的 `OnDisable` 也调用一次 `ReleaseAllProjectiles()`，因为仅禁用 Pair 组件不会自动禁用同对象上的子弹组件。

PortalPair 在 Awake 用 `GetComponent<PortalProjectileSystem>()` 解析，不直接持有池、预制体或粒子状态；组件缺失/禁用只跳过视觉，不改变放门返回值。

## 2. 圆形子弹预制体和粒子生命周期

新增：

* `Assets/Scripts/PortalProjectile.cs`
* `Assets/Prefabs/PortalProjectile.prefab`
* `Assets/Art/Placeholders/portal_projectile_circle.png` 及 Sprite 导入设置

预制体结构为根节点 `PortalProjectile + SpriteRenderer`，以及 `Trail`、`Impact` 两个子粒子系统。主体使用 64×64 透明白圆 Sprite；不添加 Rigidbody2D、Collider2D 或粒子碰撞，避免参与 gameplay 射线与碰撞。

`PortalProjectile` 负责单个视觉实例：

* `Launch(origin, endPoint, color, emitImpactOnArrival)` 重置上一轮主体、颜色、粒子和完成状态。
* 用 `Vector3.MoveTowards` 按速度飞向预计算终点，不做第二次物理检测。
* 飞行时显示圆形主体并启用 Trail。Trail 使用 World 空间、`rateOverDistance`、零初速、零重力、小尺寸和短寿命，残留粒子不跟随子弹。
* 抵达后隐藏主体并停止 Trail 新发射，但保留已发射粒子。
* 仅 hit 子弹播放 Impact。Impact 使用 World 空间、非循环 burst、更大尺寸、更高初速、更多数量和正重力，形成明显下坠的墙面爆发。
* miss 子弹到达最大射程后不播放 Impact，只让 Trail 自然消散。
* 等 Trail 与 Impact 全部结束后，通过一次性回调通知 ProjectileSystem 回收；抵达帧不立即停用根对象，自身 `OnDisable` 不自行归还池。
* 复用 `CaptureDisplayGroup.HintBlue/HintRed`、`PortalLightBandLayer` 和现有粒子材质模式；将 `CaptureDisplayGroup.ParticleMaterial` 改为 `internal` 共享，不为每发创建材质。

## 3. TryPlacePortal 调度规则

公开签名保持 `TryPlacePortal(CaptureGroupSide side, Vector2 origin, Vector2 mouseTarget)`：

* **无效请求**：Pair 停用、side 非 A/B、玩家/控制器缺失、零方向或层掩码为 0；两个系统都不调用，返回 `false`。
* **有效 hit**：同帧先调用 `PortalPlacementSystem.TryPlace` 得到 `placed`，随后无论 `placed` 真假都调用 `PortalProjectileSystem.Launch(..., nearest.point, true)`，最后返回 `placed`。放门失败不能提前 return，子弹系统失败也不能改写 `placed`。
* **有效 miss**：计算 miss 终点，只调用 `PortalProjectileSystem.Launch(..., missEnd, false)`，不调用放门系统，返回 `false`。
* 放门成功仍在调用当帧完成，不等子弹撞击。

miss 距离由协调者计算，不新增输入提供者接口：

* 优先使用 `playerControl` 同对象 Camera，再回退 `Camera.main`，最后使用 PortalPair 上序列化的备用距离。
* “屏幕两倍长”定义为**当前相机可视区域对角线的 2 倍**。正交相机根据 `orthographicSize` 与 `aspect` 计算，每次 miss 重新读取以支持相机参数变化。
* 相机不可用或数值无效时采用备用距离。

`PlayerControlManager` 的鼠标世界坐标转换和左 A/右 B 输入代码保持不变。

## 4. 删除旧光束与场景/测试接线

* 删除 PortalPair 当前未提交的 `placementBeamWidth/Duration`、LineRenderer 字段与材质，以及 `EnsurePlacementBeams`、`PlayPlacementBeam`、`AdvancePlacementBeams`、`ResetPlacementBeams` 等全部旧光束代码；不保留兼容路径。Pair 的 Update/OnDestroy 不再驱动光束或子弹运动。
* 在 `Assets/Scenes/Level01.unity`、`Assets/Scenes/TeatScene.unity` 的现有 Portal Pair GameObject 上添加 `PortalProjectileSystem`，把 `PortalProjectile.prefab` 配在该组件上；不创建 PortalPair 预制体。
* 修改 `Assets/Tests/PlayMode/PlayTestFixtures.cs`：为 `PortalTestRig.Create` 增加可选子弹视觉参数，在同对象添加 ProjectileSystem，并在 Root 激活前创建非激活运行时子弹模板注入预制体引用，使 Awake、预热和池路径可测试；不使用 AssetDatabase，不给无关测试增加粒子开销。
* 保留 CaptureDisplayGroup 已有 Hint 粒子和此前开放的颜色常量，仅额外开放共享粒子材质。

## 5. 自动化测试

替换 `Assets/Tests/PlayMode/PortalTeleportTests.cs` 中两个旧 LineRenderer 测试，保留所有原有射线、门位置、朝向、动画、传送和地形回归，并覆盖：

1. **hit 同帧发起两个系统**：调用返回时门已更新且对应颜色子弹已存在，终点为实际命中点。
2. **放门失败不阻塞子弹**：目标 Group 缺失时返回 `false`，子弹仍命中墙面并产生 Impact。
3. **子弹系统不阻塞放门**：ProjectileSystem 缺失或禁用时，有效 hit 仍立即放门并返回 `true`。
4. **miss 只发起子弹系统**：返回 `false`，门保持不动；子弹终点为受控相机两倍可视对角线，抵达后没有 Impact。零方向则两个系统都无效果。
5. **池化与颜色**：同帧 A/B、同侧连射及 hit+miss 混合使用不同实例；自然回收后跨色、hit→miss→hit 复用无旧粒子或状态残留。
6. **运动与粒子**：子弹逐帧移动且不越过终点；Trail 为 World、零重力、按距离发射；Impact 只在抵达后爆发，数量更多、尺寸更大且正重力。
7. **回收与清理**：粒子结束后才回收；飞行和撞击收尾阶段禁用 Pair 都立即清理，重新启用不恢复旧视觉。
8. **射线规则不变**：远处真实命中不被 miss 参数截断，原有最近地形和表面朝向测试继续通过。

测试等待使用带最大帧数的轮询，不用固定时间猜测回收时刻。

## 6. 验证

1. 先运行放门/子弹相关 PlayMode 测试，处理编译、池重入和粒子生命周期问题。
2. 再运行完整 PlayMode 回归；已知 `High_Speed_Wall_Push_Brakes_Then_Hands_Off_To_Player` 是本次改动前已有失败，不扩展修复。
3. 执行 `git diff --check`、`git status --short --branch` 和差异检查，确认改动仅限两个系统、协调者、资源及必要接线。
4. 人工在 Level01 检查圆形主体、高速连射、蓝红换色、悬浮轨迹、撞墙粒子下坠及 miss 飞屏效果；自动化只验证结构、参数、运动和生命周期。
5. 不创建额外 Git 提交、不推送远端。
