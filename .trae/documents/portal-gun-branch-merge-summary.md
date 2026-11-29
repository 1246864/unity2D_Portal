# 传送枪分支完整说明与合并评审

## 1. 文档目的

本文汇总 `experiment/portal-gun-placement` 相对 `main` 的全部提交、最终传送枪能力、射击与放门规则、子弹和门面特效、地形裁剪、预制体与场景接入、测试结果及合并前检查项。

本文用于合并评审和后续维护，不表示已经执行合并或推送。

## 2. 分支基线与当前状态

| 项目 | 当前值 |
|---|---|
| 当前分支 | `experiment/portal-gun-placement` |
| 目标分支 | `main` |
| 分叉基线 | `8619899cf879c9dcff2d576b9617abbb0a734e50` |
| 基线提交 | `fix(portal): 统一门后判断避免高速穿门碰撞` |
| 基线时间 | 2026-11-26 20:59:23 +08:00 |
| 当前 HEAD | `6f92b86 refactor(portal): 集中管理异色命中闪光参数` |
| 分支独立提交数 | 12 |
| 相对 main | 0 behind / 12 ahead |
| 工作区 | 核对时干净 |
| 总体差异 | 44 个文件，约 30233 行新增、23657 行删除 |

`main` 自分叉后没有额外前进，因此核对时具备 fast-forward 合并条件。大量增删行来自 `PortalPair.prefab` 新增以及两个正式场景改为引用预制体后的 YAML 序列化替换，不能按行数理解为同等规模的手写逻辑改动。

## 3. 全部分支提交

以下按时间从旧到新列出 `main..HEAD` 的全部 12 个提交。

| 序号 | 提交 | 日期 | 主题与贡献 |
|---|---|---|---|
| 1 | `fba2b1a` | 2026-11-27 | `feat(portal): 支持实验性鼠标射线放门`。建立鼠标瞄准、射线命中、门位置和朝向设置的基础链路。 |
| 2 | `305e927` | 2026-11-27 | `fix(portal): 修正右键放置红门映射`。明确左键 A 蓝门、右键 B 红门。 |
| 3 | `ceb06c0` | 2026-11-27 | `refactor(portal): 封装玩家放门请求与 PortalPair 职责`。玩家输入只负责发出请求，PortalPair 统一协调放门。 |
| 4 | `1b46028` | 2026-11-28 | `feat(portal): 拆分放门与池化子弹粒子系统`。新增独立放门系统、子弹系统、对象池和纯粒子子弹预制体；放门结果与子弹视觉解耦。 |
| 5 | `1a2ec31` | 2026-11-28 | `feat(portal): 为子弹添加双正弦曲线并完善粒子颜色控制`。加入双曲线路径、短粒子颜色与距离渐变、撞墙反弹衰减和中文子弹 Inspector。 |
| 6 | `66b17d2` | 2026-11-29 | `feat(portal): 按瓦片资格拦截深灰地形放门`。建立 Tile 级 A/B 放门资格，深灰砖及深灰斜坡拒绝放门，但保留子弹命中表现。 |
| 7 | `d653b7c` | 2026-11-29 | `feat(portal): 支持连续表面检测与放门偏移`。短面长度校验、命中面两侧延申、斜面实际长度、边角切线修正和离墙偏移。 |
| 8 | `432752d` | 2026-11-29 | `feat(portal): 为同色发射添加独立冷却`。A/B 各自记录上次射击时间，限制同色高频连射且不互相阻塞。 |
| 9 | `1c3b696` | 2026-11-29 | `feat(editor): 中文化 Inspector 参数字段`。增加通用中文显示名 Drawer，并整理玩家、门对和子弹参数显示。 |
| 10 | `e61417b` | 2026-11-29 | `feat(portal): 完善门体射击规则与撞墙闪光`。完成同色/异色门命中规则、关门前预检、另一门洞过滤、裁剪来源记录、条纹闪光及子弹撞墙回调。 |
| 11 | `3762c41` | 2026-11-29 | `feat(portal): 封装门系统预制体并接入两个场景`。新增完整 PortalPair 预制体，将 Level01 与 TeatScene 的门系统替换为统一预制体结构。 |
| 12 | `6f92b86` | 2026-11-29 | `refactor(portal): 集中管理异色命中闪光参数`。闪光配置从 A/B Group 移至 PortalPair 根组件，保留预制体中的手动调参结果。 |

## 4. 最终系统结构

```text
PlayerControlManager
  └─ 鼠标输入、A/B 请求、同色独立冷却
       └─ PortalPair（射击与门对总协调）
            ├─ PortalPlacementSystem：资格、连续面、位置与朝向
            ├─ PortalProjectileSystem：共享对象池与发射
            │    └─ PortalProjectile：飞行、轨迹、撞墙、粒子、回调
            ├─ PortalTerrainCarver：门洞裁剪、残余碰撞、恢复与来源
            ├─ CaptureDisplayGroup A/B：输出精灵、动画、提示光带与闪光
            └─ Gate / Capture / Teleport：既有传送与捕获流程配合
```

### 4.1 核心职责

| 模块 | 文件 | 最终职责 |
|---|---|---|
| 玩家输入 | `PlayerControlManager.cs` | 获取鼠标世界坐标和玩家射击起点，分派 A/B 请求，执行同色冷却。 |
| 射击协调 | `PortalPair.cs` | 首次射线、门体颜色识别、同色关门前决策、恢复后二次射线、子弹终点与撞墙回调绑定。 |
| 放门 | `PortalPlacementSystem.cs` | 普通表面资格、Tilemap 连续面预检、实际长度、切线偏移、法线旋转和最终状态提交。 |
| Tile 资格 | `PortalPlacementTile.cs` | 通过 `IPortalPlacementSurface.CanPlacePortal(side)` 控制各 Tile 对 A/B 的资格。 |
| 子弹池 | `PortalProjectileSystem.cs` | 统一预制体、速度、预热、闲置容量、发射、归还和禁用清理。 |
| 单颗子弹 | `PortalProjectile.cs` | 飞行、双正弦曲线、三组粒子、抵达爆开、撞墙回调、完成归还和池化重置。 |
| 地形裁剪 | `PortalTerrainCarver.cs` | 从原始 Tile 物理形状中扣除门洞，维护残余多边形和补墙，记录 A/B 实际裁剪来源并恢复。 |
| 门面表现 | `CaptureDisplayGroup.cs`、`PortalView.shader` | 开门遮罩、连接渐变、捕获画面、单门噪音、提示光带、异色命中条纹与亮度闪光。 |

## 5. 输入与射击时序

### 5.1 操作

- 鼠标位置决定瞄准方向。
- 鼠标左键发射 A 子弹并尝试放置蓝门 A。
- 鼠标右键发射 B 子弹并尝试放置红门 B。
- 射击起点优先使用玩家 `CenterPoint`，没有时使用玩家 Transform。

### 5.2 同色冷却

`sameColorShotCooldown` 在玩家输入入口、调用 PortalPair 之前执行：

- A、B 各有一份 `_lastPortalShotTime`。
- 同一种颜色距上次发射不足冷却时间时，整次请求被过滤，不创建射线、不关闭旧门、不生成子弹。
- A 冷却不会阻止 B，B 冷却也不会阻止 A。
- 参数为 0 时关闭限制。
- 脚本默认值为 0.5 秒；当前 Level01 为 0.5 秒，TeatScene 为 0.2 秒。

### 5.3 放门与子弹的关系

门的位置和状态在 `TryPlacePortal` 调用当帧确定，不等待子弹飞行。子弹是独立的视觉和特效链路：

- 放门失败不会撤销有效命中的子弹和撞墙粒子。
- 子弹系统缺失只影响视觉，不改变放门结果。
- 子弹终点始终来自第一次碰撞 `originalHit.point`，不使用二次射线点，也不使用自动偏移后的门中心。
- 唯一的延迟视觉逻辑是异色门闪光：它刻意等子弹抵达并播放撞墙粒子后才回调门面。

## 6. 最终命中与门状态规则

首次查询同时考虑地形和当前 PortalPair 的 A/B 门碰撞体，忽略 Trigger、玩家自身、非本 Pair 的 Snapshot 门层碰撞体，并取最近命中。

| 首次命中情况 | 旧门处理 | 后续检测 | 子弹与特效 |
|---|---|---|---|
| 无效请求或空气 miss | 不关闭任何门 | 不放门、不二次射线 | 子弹飞向 miss 终点，无撞墙爆发。 |
| 灰砖或资格拒绝表面 | 旧同色门保持原状 | 不放门 | 子弹仍在原命中点爆开。 |
| A 子弹直接命中 B 门 | 不关闭 A 或 B | 按灰砖失败，不重放 | B 不立即闪；子弹到 B 门面爆开时回调 B 闪光。 |
| B 子弹直接命中 A 门 | 不关闭 A 或 B | 按灰砖失败，不重放 | 子弹到 A 门面爆开时回调 A 闪光。 |
| 普通可放置非 Tilemap 表面 | 通过资格后关闭同色旧门 | 恢复后二次射线并尝试放门 | 子弹仍使用首次命中点。 |
| Tilemap 白砖或白斜坡 | 先做不修改状态的连续面预检 | 依据预检结果决定是否关门 | 放门成败均不阻塞命中子弹。 |
| 同色门直接命中 | 关闭该同色门并恢复地形 | 在恢复后的地形上二次射线 | 成功则重开，失败则保持关闭；子弹停在旧门面。 |

### 6.1 Tilemap 关门前预检

这是短墙保护旧门的关键规则：

1. 命中 Tilemap 后，先沿表面切线向两侧延申并计算实际连续长度。
2. 延申过程中若遇到同色门或同色门洞生成碰撞，立即决定关闭该同色门并恢复地形，再进入二次检测。
3. 未遇到同色门且连续长度足够时，才关闭旧同色门并进行二次检测。
4. 未遇到同色门且长度不足时，直接放置失败；旧门的位置、激活状态和动画保持不变。
5. 一旦因“长度足够”或“延申遇到同色门”进入关闭流程，后续二次检测失败不会回滚旧门。

延申检查还使用现有门碰撞体的切线覆盖范围，避免从墙面出发的短探测射线漏掉位于墙面外侧的门。

## 7. 连续表面、偏移与法线

### 7.1 扫描坐标

对归一化命中法线 `n`，切线为：

```text
t = (-n.y, n.x)
scanRange = 1 + (int)PortalHeight
```

命中格两侧分别最多扫描 `scanRange` 格，不接受跨空格的断续拼接。

### 7.2 有效格条件

命中格和每个延申格都必须满足：

- 属于原 Tilemap，且前面没有其他碰撞体遮挡。
- 表面法线与原始法线一致：`dot(normal, originalNormal) >= 0.999`。
- 与原始命中面处于同一平面。
- 与上一有效格相邻。
- Tile 存在且允许目标 A/B 侧放门。
- 没有被另一颜色传送门实际裁剪。

另一门洞的裁剪位按真实面积差记录，不使用 broadphase 近似；A/B 门洞重叠时也能分别记录来源。

### 7.3 实际长度与门中心

系统计算命中线 `H + t*s` 与每个有效格子世界边界的实际交集，而不是用格子数估算斜面长度。

```text
surfaceLength = maxProjection - minProjection
halfHeight = PortalHeight / 2
centerProjection = Clamp(
    hitProjection,
    minProjection + halfHeight,
    maxProjection - halfHeight)
surfacePosition = H + t * (centerProjection - hitProjection)
portalPosition.xy = surfacePosition + n * max(0, placementSurfaceOffset)
```

结果：

- 实际长度小于门高时失败。
- 命中连续面边角时，门中心沿切线 Clamp 到可容纳区间。
- 原始命中法线决定朝向，不把斜面吸附成竖墙。
- 当前 `placementSurfaceOffset = 0.1`，门中心离墙 0.1。
- 子弹终点不受切线或离墙偏移影响。

## 8. 地形裁剪与门洞恢复

`PortalTerrainCarver` 对 Tile 的原始 Sprite 物理形状执行矩形布尔差：

- 门洞覆盖区域被切除，剩余部分生成残余 `PolygonCollider2D`。
- 原 Tile Collider 类型在裁剪记录中保存，关闭门时恢复。
- Tilemap 与 Composite 在流程内同步重建，二次射线前执行 `Physics2D.SyncTransforms()`。
- 补墙和残余碰撞可映射回 A/B 来源，供射击颜色判断。
- 每个格子记录真实 A/B 裁剪位；另一个门的裁剪格不能计入连续放门长度。
- 同色门重放期间，另一扇激活门仍保持自己的门洞，不因暂时断开连接而把旧洞误判成完整墙面。
- 成功重放后恢复新门洞；停用或对象池/组件清理不会遗留旧碰撞。

## 9. 子弹视觉与全部粒子特效

### 9.1 纯粒子预制体

`PortalProjectile.prefab` 不包含实体弹体 SpriteRenderer、Rigidbody2D 或 Collider2D。gameplay 命中由 PortalPair 射线决定，子弹只负责视觉。

三组粒子均使用 World 模拟空间：

| 粒子 | 作用 | 主要表现 |
|---|---|---|
| Trail | 短寿命定向小粒子 | 按距离连续发射、对齐射击方向、起始距离控制、颜色提亮和距离透明渐变。 |
| Residual | 长寿命残留粒子 | 低密度随机方向漂移、独立重力和生命周期，抵达后停止新发射但保留已有粒子。 |
| Impact | 撞墙大粒子 | 抵达提前爆点后 burst，带方向锥角、重力、2D 碰撞和反弹衰减。 |

### 9.2 双正弦路径曲线

运行时创建两条 LineRenderer：

- 两条线均按路径距离计算正弦偏移。
- 各自具有初始相位、滚动速度、点寿命、线宽和颜色渐变。
- 当前默认反向滚动，形成交叠的细曲线轨迹。
- 头部按距离补采样点，尾部按点寿命自然消失。
- 抵达后不再产生新点，余点自然消散。
- 归还对象池时清空顶点、采样队列和相位，避免跨颜色污染。

### 9.3 撞墙运动与反弹

- 飞行终点为 `impactPoint = endPoint - direction * impactPreDistance`。
- 只有有效 hit 才播放 Impact，空气 miss 不播放。
- Impact 使用原生 ParticleSystem 2D 世界碰撞，不额外创建 gameplay 碰撞体。
- 首次碰撞反弹较强，随后按粒子年龄衰减到较低系数。
- 三组粒子全部结束后才归还池，不会在抵达帧提前清除残留。

### 9.4 对象池

- A/B 共用一个池，每次发射完整覆盖颜色与状态。
- 支持同色多颗并发、红蓝并发和跨色复用。
- 当前预制体配置：`projectileSpeed=95`、`prewarmCount=8`、`maxIdleCapacity=64`。
- `ResetForPool` 清空粒子、曲线、飞行状态和旧撞墙回调。
- OnDisable/OnDestroy 统一清理活动子弹，OnDestroy 清空池。

### 9.5 当前子弹预制体主要调参值

| 分组 | 当前序列化值 |
|---|---|
| 短粒子 | 生命周期 0.03、尺寸 0.1、距离发射率 20、速度 10、锥角 20。 |
| 短粒子颜色 | 起始发射距离 1、提亮 0.703、透明起点 1、满色距离 3。 |
| 长粒子 | 生命周期 2、尺寸 0.03、距离发射率 3、速度 0.8、重力范围 0.3～0.4。 |
| 撞墙粒子 | 生命周期 1、速度 15、尺寸 0.08、重力 5、数量 36、锥角 60、提前距离 0.3。 |
| 撞墙反弹 | 首次 0.44、后续 0.077、衰减时间占比 0.464。 |
| 曲线 | 振幅 0.1、波长 1、滚动速度 +10/-10、采样间距 0.05、最大点数 512。 |
| 曲线颜色 | 可见起点 2、满色距离 5、提亮 0.315、线宽 0.05/0.02。 |

## 10. 门面特效与异色撞墙闪光

### 10.1 既有门面表现的配合

`CaptureDisplayGroup` 继续负责：

- 开门时上下遮罩展开及明暗变化。
- 单门程序纹理与双门捕获画面的连接渐变。
- A/B 门颜色和半屏输出。
- 静态提示光带、噪音、流光和提示粒子。
- 玩家接近时输出透明度和正背面显隐。

本分支新增放门、子弹与这些既有表现的协调，而不是重写全部捕获和传送系统。

### 10.2 异色闪光触发时序

```text
射线确认异色门直接命中
  → 保存目标门 PlayOppositeHitFlash 回调，不立即执行
  → PortalProjectileSystem 发射子弹并携带回调
  → 子弹飞行期间门面不闪
  → PortalProjectile.Arrive 播放 impactParticles
  → 执行目标门闪光回调
  → 条纹/亮度按 FlashDuration 衰减到零
```

仅第一次射线直接命中异色门碰撞体时登记回调；延申扫描、同色门、灰砖和空气不触发。回调具有抵达守卫且回收时清空，避免重复触发或池化复用误闪旧门。

### 10.3 PortalPair 统一参数

所有闪光参数集中在 PortalPair 的“异色命中闪光”分组，A/B 不再各自保存配置。

当前 `PortalPair.prefab` 值：

| 参数 | 当前值 | 含义 |
|---|---:|---|
| 闪光时长 | 0.3 秒 | 撞墙回调后闪光持续时间。 |
| 条纹混合强度 | 0 | 当前关闭原画面与条纹色的混合。 |
| 闪光亮度 | 1 | 当前保留明显的门颜色亮色叠加。 |
| 噪音缩放 | 7 | 闪光噪音缩放。 |
| 噪音速度 | 1.8 | 噪音流动速度。 |
| 条纹密度 | 5 | 当前亮度条纹的纵向密度。 |
| 条纹速度 | 4 | 条纹纵向流动速度。 |

代码默认值与预制体手动调参值可以不同，正式场景效果以 PortalPair 预制体为准。

## 11. 预制体、场景与 Editor

### 11.1 统一预制体

- `PortalPair.prefab`：包含 A/B CaptureDisplayGroup、Portal View、遮罩、提示光带、粒子、捕获相机、门碰撞和 PortalPair/ProjectileSystem 等完整结构。
- `PortalProjectile.prefab`：包含子弹脚本及 Trail、Residual、Impact 三组粒子。
- Level01 和 TeatScene 均已接入统一门系统预制体，减少场景间字段漂移。

### 11.2 中文 Inspector

- `InspectorNameDrawer` 提供通用中文显示名。
- `PortalProjectileEditor` 分组绘制子弹全部序列化参数。
- 玩家输入、PortalPair、ProjectileSystem 等关键字段均使用中文 Inspector 名称和 Tooltip。
- 调参应优先修改对应预制体或明确的场景覆盖，不要新增同义影子字段。

## 12. 变更文件范围

### 新增核心文件

- `Assets/Scripts/PortalPlacementSystem.cs`
- `Assets/Scripts/PortalPlacementTile.cs`
- `Assets/Scripts/PortalProjectile.cs`
- `Assets/Scripts/PortalProjectileSystem.cs`
- `Assets/Editor/InspectorNameDrawer.cs`
- `Assets/Editor/PortalProjectileEditor.cs`
- `Assets/Prefabs/PortalPair.prefab`
- `Assets/Prefabs/PortalProjectile.prefab`

### 主要修改文件

- 玩家与输入：`PlayerControlManager.cs`、`PlayerController2D.cs`。
- 门系统：`PortalPair.cs`、`CaptureDisplayGroup.cs`、`PortalTerrainCarver.cs`。
- 捕获与相机配合：`RegionSnapshotCamera.cs`、`CameraController2D.cs`、`CameraFollow2D.cs`。
- 渲染：`Assets/Shaders/PortalView.shader`、`TilemapOutline.cs`。
- Editor：`PlayerController2DEditor.cs`、`ProjectBuilder.cs`。
- 场景：`Level01.unity`、`TeatScene.unity`。
- 测试：`PortalTeleportTests.cs`、`PortalTerrainCarverTests.cs`、`PlayTestFixtures.cs`。
- Tile：普通/深灰地形与八种斜坡资源均补充放门资格序列化配置。
- `README.md` 已加入鼠标瞄准、左键蓝门和右键红门说明。

## 13. 测试与验证现状

### 13.1 已覆盖的回归

PlayMode 已覆盖：

- 左右键颜色映射、法线朝向、最近命中、Trigger/玩家/外部门层过滤。
- 放门和子弹同帧独立执行，失败不阻塞撞墙粒子。
- miss 射程、无撞墙爆发、池化并发、跨色复用和禁用清理。
- 灰砖资格、短墙、墙角偏移、连续斜面、离墙距离和子弹原终点。
- 同色冷却、同色门恢复重放、异色门拒绝、短白砖保留旧门。
- 延申遇同色门时先关闭恢复、另一门洞保留、A/B 重叠裁剪来源。
- 异色门双向闪光、飞行期间不闪、撞墙粒子出现时回调、闪光结束归零。
- 开门动画重播、目标门独立移动、旧地形恢复和新地形裁剪。

### 13.2 最后完整 PlayMode 结果

在撞墙回调版本（`e61417b` 对应内容）执行完整套件：

- 总数：105。
- 通过：104。
- 失败：1。
- 唯一失败：`High_Speed_Wall_Push_Brakes_Then_Hands_Off_To_Player`。
- 该失败是既有玩家高速制动语义问题，不属于传送枪放门、子弹或门面闪光回归。

传送门聚焦夹具曾取得 42/42 全部通过。

### 13.3 当前 HEAD 的验证边界

- 当前 `6f92b86` 的 Runtime、Editor 和测试程序集均已编译通过，0 警告、0 错误。
- `PortalView.shader` 已在 Unity 中成功导入，无着色器编译错误。
- 最后的预制体封装提交 `3762c41` 和参数集中提交 `6f92b86` 之后，没有再次运行完整 PlayMode；当时按用户要求只做编译。
- 因此合并前必须在两个正式场景重新运行完整测试和基础手动冒烟，不能只依赖之前的 104/105。

### 13.4 格式检查

`git diff --check main...HEAD` 会报告 Unity 自动序列化 YAML 中的空值尾随空格，例如 `m_Name: `、`m_EditorClassIdentifier: `、`.meta` 空字段。这些主要来自预制体和场景序列化，不是 C# 逻辑格式错误。本次相关 C# 改动的局部 `git diff --check` 已通过。

## 14. 合并前检查清单

1. 在隔离 Unity 工程重新运行完整 PlayMode，确认没有新增失败。
2. 分别打开 Level01 与 TeatScene，检查 PortalPair 预制体引用、PlayerControlManager 的 Pair/Player 绑定和子弹预制体引用。
3. 手动验证左键蓝门、右键红门、同色冷却、灰砖拒绝、短墙保留旧门、墙角偏移和连续斜面。
4. 验证同色门先恢复再重放、异色门不改变门状态、另一门洞过滤。
5. 验证异色子弹飞行期间不闪，撞墙爆开时目标门闪光，当前预制体参数表现为预期。
6. 检查对象池快速复用、Pair 禁用和场景切换后无残留子弹、回调、门洞或材质状态。
7. 对既有玩家制动失败作出明确合并决策：保留为已知非本分支问题，或在独立分支修复；不要在传送枪合并中夹带玩家物理重做。
8. 确认工作区干净、main 仍未前进，再执行合并。

若核对时仍保持 0 behind / 12 ahead，可使用 fast-forward 方式：

```bash
git switch main
git merge --ff-only experiment/portal-gun-placement
```

以上命令仅为后续操作说明，本次文档整理没有执行。

## 15. 合并后维护约束

- 保持放门结果与子弹视觉解耦；只有明确要求延迟的特效才能使用撞墙回调。
- 不要在子弹上恢复 gameplay Collider 或 Rigidbody。
- 不要用视觉 miss 射程截断 gameplay 射线。
- 不要绕过 Tile 资格、连续长度、另一门洞过滤或关门前预检。
- 不要因自动偏移改变原始命中法线或子弹终点。
- 异色直接命中不能关闭门；短白砖长度不足且未遇同色门时不能误关旧门。
- 回调必须随池化重置清理，不能在归还后残留目标门引用。
- 闪光参数只在 PortalPair 根组件维护，不要在 CaptureDisplayGroup 恢复第二份配置。
- 正式场景调参以预制体为准，场景覆盖必须明确记录。
- 玩家制动问题与传送枪逻辑保持独立处理。
