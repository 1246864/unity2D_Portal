# 传送门子弹粒子系统模块说明

## 1. 文档范围

本文描述当前传送门射击链路的职责拆分：`PortalPair` 只做射线检测与同帧调度，放门与子弹是两个互不阻塞的独立系统；子弹本身不绘制实体弹体，由纯粒子预制体承担飞行轨迹、残留粒子和撞墙爆发表现。

核对来源：

- `Assets/Scripts/PortalPair.cs`
- `Assets/Scripts/PortalPlacementSystem.cs`
- `Assets/Scripts/PortalProjectileSystem.cs`
- `Assets/Scripts/PortalProjectile.cs`
- `Assets/Scripts/CaptureDisplayGroup.cs`
- `Assets/Editor/PortalProjectileEditor.cs`
- `Assets/Prefabs/PortalProjectile.prefab`
- `Assets/Scenes/Level01.unity`、`Assets/Scenes/TeatScene.unity`
- `Assets/Tests/PlayMode/PortalTeleportTests.cs`、`Assets/Tests/PlayMode/PlayTestFixtures.cs`

玩家控制器、地墙接触与动量规则不在本文范围内，见 [player-controller-modules.md](./player-controller-modules.md)。

## 2. 模块总览

| 模块 | 位置 | 核心职责 |
|---|---|---|
| `PortalPair`（射击协调者） | `Assets/Scripts/PortalPair.cs` | 校验请求、执行无限距离地形射线、计算命中点或未命中终点、同帧分别调用放门与子弹系统 |
| `PortalPlacementSystem` | `Assets/Scripts/PortalPlacementSystem.cs` | 把一次有效命中转换为门的位置、朝向、开门动画与画面刷新；普通类，无独立组件与生命周期 |
| `PortalProjectileSystem` | `Assets/Scripts/PortalProjectileSystem.cs` | 挂在 Portal Pair 同一 GameObject 上，持有预制体引用、发射速度和唯一对象池，统一发射与清理 |
| `PortalProjectile` | `Assets/Scripts/PortalProjectile.cs` | 单个池化视觉实例的飞行、三组粒子配置、双正弦路径曲线、抵达爆发与完成回调 |
| `PortalProjectile.prefab` | `Assets/Prefabs/PortalProjectile.prefab` | 根节点脚本 + `Trail` / `Impact` / `Residual` 三个子粒子系统；无 Rigidbody2D、Collider2D 和 SpriteRenderer；两条路径曲线 LineRenderer 由代码在运行时创建 |
| `PortalProjectileEditor` | `Assets/Editor/PortalProjectileEditor.cs` | 预制体脚本的中文 Inspector，分组绘制全部序列化参数 |

**门和子弹不是绑定关系。** 放门在调用当帧完成，不等待子弹抵达；子弹是否产生撞墙粒子只取决于射线是否命中，与门是否成功生成无关。

## 3. 射击调度规则

公开入口保持 `PortalPair.TryPlacePortal(CaptureGroupSide side, Vector2 origin, Vector2 mouseTarget)`，返回值**只表示门是否成功生成**。

| 请求类型 | 放门系统 | 子弹系统 | 返回值 |
|---|---|---|---|
| Pair 停用、side 非 A/B、玩家或控制器缺失、零方向、层掩码为 0 | 不调用 | 不调用 | `false` |
| 有效命中（hit） | 同帧调用 `TryPlace` | 无论放门成败都 `Launch(..., nearest.point, true)` | `placed` |
| 有效未命中（miss） | 不调用 | `Launch(..., missEnd, false)`，抵达后无撞墙爆发 | `false` |

子弹组件缺失或禁用时只跳过视觉，不改变放门结果；目标 Group 缺失导致放门失败时，子弹仍照常飞行并在命中点爆发。

### 3.1 射线规则

- 层掩码为 `controller.groundMask & ~controller.portalContactMask`，无限距离，不命中 Trigger。
- 从命中集合中剔除玩家自身刚体与子节点后取最近命中；**不能用 miss 视觉射程截断 gameplay 射线**。

### 3.2 miss 射程

`ResolveMissDistance` 每次 miss 重新计算“当前相机可视区域对角线的 2 倍”：

```text
distance = 4 * sqrt(halfHeight² + halfWidth²)
halfWidth = halfHeight * |aspect|
```

正交相机取 `orthographicSize`；透视相机按射击原点深度与 `fieldOfView` 推算。相机优先取 `playerControl` 同对象 Camera，再回退 `Camera.main`；相机不可用或数值无效时使用 `placementMissDistanceFallback`（默认 50）。

## 4. PortalPlacementSystem

`Awake` 中由 PortalPair 构造，`TryPlace(side, RaycastHit2D, ContactFilter2D)` 流程：

1. 通过 `owner.GetGroup(side)` 取已缓存 Group，缺失返回 `false`。
2. 校验并归一化命中法线，零法线返回 `false`。
3. 命中 Tilemap 时，从命中格沿法线旋转 90° 的切线方向向两侧逐格扫描，验证表面同法线、同平面、相邻、未被遮挡且具有放门资格；按命中线与格子边界的实际交集计算连续长度，不足 `PortalHeight` 则失败，足够时将门中心 Clamp 到可容纳区间。普通非 Tilemap 碰撞体不做连续表面搜索，只校验自身放门资格。
4. 最终位置为“切线修正后的表面点 + 原始法线 × `max(0, placementSurfaceOffset)`”，并保留门原 Z；默认离墙距离为 0.1。子弹终点仍使用原始 `hit.point`，不跟随门偏移。
5. 位置偏移全部完成后，按墙面切线角和 `PortalPair.placementModeAngleN`（默认 30°）选择摆放模式：`[N,180-N]`、`[180+N,360-N]` 为模式一，沿用 `normal.x` 选边并保证局部 +Y 朝上；其余为模式二，根据最终门中心与玩家的相对方位让局部 -Y 朝向玩家。若另一扇已激活门也为模式二，则新门与其 Facing 互斥，且互斥优先于玩家方位。另一门通过 `OpeningDirection` 还原墙面角，不直接使用 Transform 的 Z 角。
6. 根据最终 Facing 与原始命中法线计算目标旋转，始终保证 `OpeningDirection` 朝墙外；随后依次执行写 Facing/Transform → `NotifyPortalRelocated` → `SetPortalTerrainState(group, true)` → `PlayOpenAnimation` → `RequestCaptureRefresh`，返回 `true`。详细公式见 [portal-placement-continuous-surface.md](./portal-placement-continuous-surface.md)。

连续区间的扫描、中断条件、实际长度计算和偏移公式见 [portal-placement-continuous-surface.md](./portal-placement-continuous-surface.md)。传送、门碰撞箱、运动跟踪和地形开洞仍归 PortalPair 原有逻辑，本系统只负责“放门”这一段。

## 5. PortalProjectileSystem：共享对象池

- 一个 `UnityEngine.Pool.ObjectPool<PortalProjectile>` 服务 A/B 两侧，**不按颜色拆池**；每次 Launch 完整覆盖速度与三组粒子颜色，同帧红蓝、同侧连射和跨色复用互不污染。
- 颜色取自 `CaptureDisplayGroup.HintBlue / HintRed`。
- `Awake` 预热：先 Get 出 `prewarmCount` 个不同实例再统一 Release；`maxIdleCapacity` 只限制闲置保留数，活动子弹不受限制，池空可继续扩容。
- 实例由 `Instantiate(prefab, transform)` 创建并立即停用；归还时 `ResetForPool()` 清空粒子后停用。
- 粒子全部结束后由 `PortalProjectile` 一次性回调归还；`OnDisable` / `OnDestroy` 调用 `ReleaseAllProjectiles()` 立即清理活动实例，`OnDestroy` 额外 Clear 池。PortalPair 的 `OnDisable` 也转发一次清理，因为仅禁用 Pair 组件不会禁用同对象上的子弹组件。

公开状态：`ActiveProjectileCount`、`IdleProjectileCount`。

## 6. PortalProjectile：单实例生命周期

### 6.1 Launch

- 清空三组粒子，写入 `_startPoint` / `_endPoint`。
- 计算提前爆发点：`_impactPoint = endPoint - direction * min(impactPreDistance, 线段长度)`；极短射击自动钳制，不会反向飞出起点。
- 根节点移到起点，Trail 旋转对齐射击方向，设置三组粒子颜色并播放 Trail 与 Residual。
- Trail 颜色为 `Color.Lerp(目标色, 白, trailColorBrighten)`；曲线颜色同理但使用独立的 `waveColorBrighten`。
- Trail 初始关闭发射模块，飞行满 `trailStartDistance` 后才由 `UpdateTrailEmission` 打开发射；`trailStartDistance = 0` 时立即发射，短于该距离的射击整段不播撒短粒子。
- 清空曲线采样队列并归零两条线的滚动相位，确保跨色复用无残留。

### 6.2 Update / Arrive / Complete

- 飞行用 `Vector3.MoveTowards` 朝 `_impactPoint` 移动，速度取 `max(0.01, speed)`；不做第二次物理检测。
- 每帧更新双正弦曲线与短粒子距离透明渐变。
- 抵达提前点后 `Arrive()`：根节点停在 **`_impactPoint`**（不是贴墙终点），Trail 与 Residual 仅停止新发射，已发射粒子继续存活。
- 仅 `emitImpactOnArrival == true` 时播放 Impact：Impact 移到提前点、按射击方向旋转锥形发射口后爆发；miss 子弹没有 Impact。
- 三组粒子全部结束后 `Complete()` 回调归还池，抵达帧不立即停用根对象；`ResetForPool()` 只重置状态并清空粒子。

## 7. 三组粒子配置

三组均为 World 模拟空间、`playOnAwake = false`、共享 `CaptureDisplayGroup.ParticleMaterial` 与 `Portal light band` 排序层；排序 order：Residual 10、Trail 11、Impact 12。颜色淡出统一由 `ConfigureFade` 提供。

| 粒子 | 发射方式 | 形状与方向 | 重力 | 其他 |
|---|---|---|---|---|
| Trail（短寿命小粒子） | `rateOverDistance` 连续发射，避免逐帧 burst 造成路径断层 | Cone，角度 `trailConeAngle`，对齐射击方向，初速 `trailSpeed` 形成定向散射 | 0 | 短寿命、小尺寸，maxParticles 2048 |
| Residual（长寿命残留） | `rateOverDistance`，密度远低于 Trail | Sphere，随机方向漂移，初速 `residualSpeed` | 每颗粒子在 `[residualGravityMin, residualGravityMax]` 随机 | 长寿命，maxParticles 768 |
| Impact（撞墙大粒子） | 非循环，0 秒 burst，数量 `impactCount` | Cone，角度 `impactConeAngle`，抵达时对齐射击方向朝墙爆发 | `impactGravity` | maxParticles 128 |

### 7.1 Impact 碰撞

使用粒子系统原生 **2D 世界碰撞**，不创建独立 Collider2D：

- `collision.mode = Collision2D`，`collidesWith = impactCollisionMask`，默认 `Ground(6) | Snapshot(8)`，即地图地形与已启用的传送门检测碰撞箱。
- `dampen = 0`、`lifetimeLoss = 0`、`radiusScale = 1`。
- 只有已启用的门碰撞箱才参与碰撞；门未连接时碰撞箱本身禁用。

### 7.2 首次高弹、后续低弹

`collision.bounce` 使用 **Curve 模式**而非固定值，按粒子年龄归一化求值后乘 multiplier：

```text
multiplier = impactBounceFirst
curve(0)        = 1
curve(decay)    = impactBounceRest / impactBounceFirst
curve(1)        = impactBounceRest / impactBounceFirst
```

撞墙粒子在墙边出生，第一次碰撞立即享受 `impactBounceFirst`；存活时间经过 `impactBounceDecayTime` 比例后降到 `impactBounceRest` 并保持。`impactBounceFirst = 0` 时退化为常量 0；`impactBounceRest` 会被钳制到不超过首次系数。

### 7.3 Trail 颜色与距离透明渐变

- 短粒子颜色与透明渐变使用**独立参数**：`trailColorBrighten`、`trailVisibleStartDistance`、`trailFullColorDistance`，与曲线参数互不影响。
- `UpdateTrailColorGradient` 按粒子在路径上的投影距离设置每颗粒子的 `startColor` alpha：`trailVisibleStartDistance` 处透明，`trailFullColorDistance` 处满色；`colorOverLifetime` 仍叠加寿命末段淡出。
- 缓冲区按 `particleCount` 自动扩容。当 `trailStartDistance >= trailFullColorDistance` 时粒子出生即满色，跳过逐粒子遍历（当前预制体为 `1 < 3`，会执行遍历）。

### 7.4 路径双正弦细曲线

`Awake` 用 `CreateWaveLine` 在子弹对象下创建 `Sine Wave` 与 `Second Sine Wave` 两个 LineRenderer：世界空间、共享粒子材质、`Portal light band` 排序层、`widthCurve` 为常量，宽度分别取 `sineWidth` / `secondSineWidth`。

- **采样点队列**：头部每前进 `wavePointSpacing` 入队一个采样点（中心、法线、路径距离、出生时间）；低帧率时按间距补点，每帧最多补 `waveMaxPoints` 个。
- **每线独立点寿命**：`sinePointLifetime` / `secondSinePointLifetime` 是每条线唯一的消失参数——点产生超过该时间即从该线移除，尾部按生成顺序消失；队列本身保留到两条线中较长的寿命。抵达后不再产生新点，余点自然消失。**没有整体定时淡出参数。**
- **两条都是正弦**：偏移 = `waveAmplitude * sin(距离 * 2π / waveWavelength + 初始相位 + 滚动相位)`；两条线各有独立初始相位（角度）与滚动速度，预制体默认 `+10 / -10` 反向滚动。
- **距离透明渐变**：距起点 `waveVisibleStartDistance` 内的点不绘制，至 `waveFullColorDistance` alpha 线性达到满色。用 `colorGradient` 少量关键帧精确表达拐点（采样点等距，gradient 时间与路径距离成线性关系）。
- **提亮**：曲线颜色 = `Color.Lerp(目标色, 白, waveColorBrighten)`，比粒子更亮。
- 归还池时 `ClearWaveLines` 清空两条线顶点与采样队列。

## 8. Editor 与 Prefab

### 8.1 中文 Inspector

`PortalProjectileEditor` 是 `PortalProjectile` 的 `CustomEditor`，通过 `serializedObject.Update()` / `ApplyModifiedProperties()` 与 `PropertyField` 绘制真实序列化字段，分组与标签全部为中文；缺字段时跳过，不伪造替代属性。`PortalProjectileSystem` 与 `PortalPair` 的射击参数字段使用 `[InspectorName]` 提供中文显示名。

### 8.2 PortalProjectile.prefab 当前序列化值

以下为预制体当前固化值（含 Inspector 手动调整），未列字段使用脚本默认值：

| 分组 | 字段与值 |
|---|---|
| 飞行 | `speed=95`（运行时由系统的 `projectileSpeed` 覆盖） |
| 短寿命粒子 | `trailLifetime=0.03`，`trailSize=0.1`，`trailRateOverDistance=20`，`trailSpeed=10`，`trailConeAngle=20` |
| 短粒子颜色与渐变 | `trailStartDistance=1`，`trailColorBrighten=0.703`，`trailVisibleStartDistance=1`，`trailFullColorDistance=3` |
| 长寿命粒子 | `residualLifetime=2`，`residualSize=0.03`，`residualRateOverDistance=3`，`residualSpeed=0.8`，`residualGravityMin=0.3`，`residualGravityMax=0.4` |
| 撞墙粒子 | `impactLifetime=1`，`impactSpeed=15`，`impactSize=0.08`，`impactGravity=5`，`impactCount=36`，`impactConeAngle=60`，`impactPreDistance=0.3` |
| 撞墙反弹 | `impactBounceFirst=0.44`，`impactBounceRest=0.077`，`impactBounceDecayTime=0.464` |
| 碰撞层 | `impactCollisionMask=320`（第 6 层 Ground + 第 8 层 Snapshot） |
| 双正弦曲线 | `waveAmplitude=0.1`，`waveWavelength=1`，`sinePhaseOffset=0`，`secondSinePhaseOffset=0`，`sineScrollSpeed=10`，`secondSineScrollSpeed=-10` |
| 曲线点寿命 | `sinePointLifetime=0.05`，`secondSinePointLifetime=0.1` |
| 曲线颜色与宽度 | `waveVisibleStartDistance=2`，`waveFullColorDistance=5`，`waveColorBrighten=0.315`，`sineWidth=0.05`，`secondSineWidth=0.02` |
| 曲线采样 | `wavePointSpacing=0.05`，`waveMaxPoints=512` |

两个正式场景的 Portal Pair 均已挂 `PortalProjectileSystem` 并引用该预制体，场景序列化 `projectileSpeed=95`。脚本默认值与预制体值可能不同，**调整手感以预制体 Inspector 为准**。

## 9. 使用与维护注意事项

1. **不要在子弹上恢复实体弹体或物理组件。** 预制体不含 SpriteRenderer、Rigidbody2D、Collider2D，粒子碰撞只用于视觉，不参与 gameplay 射线与碰撞。
2. **两系统保持独立。** hit 时放门失败不能提前 return 跳过子弹；子弹组件缺失也不能改写放门返回值。
3. **爆炸位置统一用 `_impactPoint`。** Arrive 不得把根节点写回 `_endPoint`，否则撞墙粒子会重新贴墙。
4. **Trail 保持按距离连续发射。** 不要改成每帧手动 burst，那会在高速下产生路径断层。
5. **反弹衰减用 bounce 曲线实现。** 不要为单颗粒子单独创建材质或碰撞体；`dampen` 保持 0，否则会叠加额外能量损失。
6. **回收只走完成回调或统一清理。** 抵达帧不能立即 SetActive(false)，否则残留粒子被提前清空。
7. **配置改动要同步多处。** 字段与范围特性、`PortalProjectileEditor` 中文标签、预制体默认值和本文档；不要新增同义影子参数。短粒子与曲线的提亮/渐变参数已按系统各自独立，不要再合并回共用参数。
8. **层配置与控制器保持一致。** `impactCollisionMask` 默认覆盖 Ground 与 Snapshot；调整层划分时同步检查玩家 `groundMask` / `portalContactMask` 与门碰撞箱层。
9. **曲线点寿命是每线唯一消失机制。** 不要再引入整体淡出计时；距离透明渐变只改 alpha，不要改成振幅渐变。

## 10. 测试源码现状

PlayMode 回归在临时 Unity 工程执行，覆盖放门/子弹同帧调度、放门失败不阻塞子弹、子弹系统不阻塞放门、miss 射程与无撞墙爆发、池化红蓝复用、粒子运动与生命周期、禁用清理及原有射线/传送回归。本次另覆盖 Tilemap 短墙长度不足失败、墙角命中后的切线偏移、连续斜面的实际长度与法线保持、门体离墙 0.1，以及门偏移后子弹仍使用原始命中点。

`High_Speed_Wall_Push_Brakes_Then_Hands_Off_To_Player` 仍是既有失败：该用例断言的“纵向降到墙滑初速后自动交接”语义已过时，与本次子弹改动无关，详见 [player-controller-modules.md](./player-controller-modules.md) 第 13 节；不要在本次范围内扩展修复。

具体通过数量以当次实际测试输出为准。
