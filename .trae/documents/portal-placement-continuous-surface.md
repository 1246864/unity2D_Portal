# Tilemap 连续表面放门与偏移原理

## 1. 目标与适用范围

传送门枪首先沿瞄准方向找到最近的有效命中点。若命中的是 `Tilemap`，系统不再直接把门中心放在该点，而是检查命中面附近是否存在一段能容纳整扇门的连续表面：

- 命中短墙、单格斜边或其他不足门高的表面时，放置失败。
- 命中连续表面的边角时，门中心沿表面切线移入可容纳区域，朝向仍使用原始命中法线。
- 门中心再沿法线向外偏移 `placementSurfaceOffset`，避免门体贴入墙面。
- 自动偏移只改变门的位置，不改变子弹终点；子弹仍飞向原始 `hit.point`。

该逻辑位于 `Assets/Scripts/PortalPlacementSystem.cs`。普通非 Tilemap 碰撞体不做连续表面搜索，仍按自身放门资格直接放置。

## 2. 坐标与基本量

对归一化命中法线 `n`、命中点 `H`，定义法线逆时针旋转 90° 所得切线：

```text
t = (-n.y, n.x)
```

所有表面端点都投影到切线轴上：

```text
projection(P) = dot(P, t)
hitProjection = projection(H)
```

连续表面在切线轴上的有效区间为 `[minProjection, maxProjection]`，门高为 `Hportal = owner.PortalHeight`。门沿该切线放置，因此需要满足的是表面在切线方向上的实际长度，而不是命中格子的数量。

扫描半径严格采用需求中的整数规则：

```text
scanRange = 1 + (int)Hportal
```

命中格两侧分别最多扫描 `scanRange` 格。`cellStride` 根据 Tilemap 布局、格子尺寸及切线在 Tilemap 局部空间中的方向计算；斜面上的采样距离因此不会简单等同于世界坐标中的 1。

## 3. 命中格与采样射线

### 3.1 解析命中格

射线命中点位于碰撞表面，直接使用 `WorldToCell(hit.point)` 可能落到墙外空格。系统先向砖块内部移动 `SurfaceEpsilon = 0.001`：

```text
insidePoint = H - n * SurfaceEpsilon
```

若该位置仍无法取到格子，则沿 `+t`、`-t` 各微调一次，处理命中点恰好落在格子边角的情况。命中格本身必须存在且允许目标侧放门，否则立即失败。

### 3.2 向两侧逐格探测

对每一侧的第 `offset` 步，采样点为：

```text
samplePoint = H + t * (direction * offset * cellStride)
direction ∈ {-1, +1}
```

从表面外侧向墙内发射一条短射线：

```text
origin    = samplePoint + n * ProbeDistance
direction = -n
distance  = 2 * ProbeDistance
ProbeDistance = 0.05
```

射线使用与射击相同的 `ContactFilter2D`，并从结果中排除玩家自身。取最近命中后，只有同时满足以下条件才接受该格：

1. 最近命中属于原来的 Tilemap；若其他碰撞体挡在更前面，则该处被视为被覆盖。
2. `dot(nearest.normal.normalized, n) >= 0.999`，即表面方向与原始命中面一致。
3. `abs(dot(nearest.point - H, n)) <= SurfaceEpsilon`，即表面仍处在同一平面，没有沿法线错台。
4. 新格与上一有效格相邻；允许上下左右或对角相邻，不允许跨空格。
5. 格子存在且 `IPortalPlacementSurface.CanPlacePortal(side)` 允许放门；未实现接口的普通 Tile 保持兼容，视为允许。

任意条件失败都会中断当前方向的扫描，但另一侧已经得到的有效区间仍然保留。系统不会跳过无效格后继续拼接更远的表面。

## 4. 为什么使用“实际交集长度”

只统计格子数会误判斜面：一格斜边的实际长度由碰撞形状及命中线位置决定，既不等于 1，也不能用“格子数 × 格子尺寸”代替。即使法线相同，短斜边也可能无法容纳整扇门。

因此，系统对命中线：

```text
L(s) = H + t * s
```

与每个有效格子的四条世界空间边求交，并把交点投影到 `t` 上。每格贡献一个 `[cellMin, cellMax]`，连续扫描期间不断扩大总区间：

```text
minProjection = min(minProjection, cellMin)
maxProjection = max(maxProjection, cellMax)
```

当格子边与命中线重合时，直接采用该边的两个端点；否则通过二维叉积求线段交点，并丢弃不落在格子边上的结果。这样得到的是连续命中线穿过有效格子的实际区间，而非格子包围盒的估计长度。

## 5. 长度校验与门中心偏移

扫描结束后先计算：

```text
surfaceLength = maxProjection - minProjection
```

若 `surfaceLength < Hportal`，放置失败，门的 Transform、动画和地形状态均不改变。

长度足够时，门中心在切线轴上的投影为：

```text
halfHeight = Hportal / 2
centerProjection = Clamp(
    hitProjection,
    minProjection + halfHeight,
    maxProjection - halfHeight)
```

再将其换回世界坐标。`Clamp` 只沿切线修正位置，不改变法线坐标：

```text
surfacePosition = H + t * (centerProjection - hitProjection)
```

这会产生三种结果：

- 命中点附近已有足够空间：`centerProjection == hitProjection`，表面位置不变。
- 命中连续面边缘：门中心向区间内部移动半个门高所缺的距离。
- 连续面总长度不足：在计算位置前直接失败。

最后应用可配置的离墙距离：

```text
surfaceOffset = max(0, placementSurfaceOffset)
portalPosition.xy = surfacePosition + n * surfaceOffset
portalPosition.z  = 原门的世界 Z
```

默认 `placementSurfaceOffset = 0.1`。该偏移在切线定位之后执行，因此不参与连续表面的长度计算。

## 6. 双模式朝向、失败语义与后续流程

### 6.1 计算顺序

先完成连续表面切线修正和 `placementSurfaceOffset` 离墙偏移，得到最终 `portalPosition`，然后才判断摆放模式并计算 `Facing`、门角度。模式二的玩家相对方位必须以这个最终门中心为基准，不能使用原始命中点。

原始命中法线 `n` 不会因位置偏移而改变，也不会把斜面吸附成竖墙。为避免与法线 `n` 混淆，以下将 `PortalPair.placementModeAngleN` 记为 `N`；该参数在 Inspector 中显示为“摆放模式角度阈值 n”，默认 `30°`，范围 `0~90°`。

墙面切线角为：

```text
t = (-n.y, n.x)
wallAngle = Repeat(Atan2(t.y, t.x) * Rad2Deg, 360°)
```

### 6.2 模式一：偏竖直墙面

当 `wallAngle` 位于 `[N, 180-N]` 或 `[180+N, 360-N]` 时使用模式一，沿用原有选边规则：

```text
Facing = n.x < 0 ? Left : Right
```

该规则保证门的局部 `+Y` 朝高处。

### 6.3 模式二：地面、天花板及其他偏水平表面

其余角度使用模式二。先计算最终门中心指向玩家的向量及其切线投影：

```text
toPlayer = player.position - portalPosition
playerProjection = dot(toPlayer, t)
```

在开口保持朝向 `n` 的前提下，`Facing = Right` 对应局部 `+Y = t`，`Facing = Left` 对应局部 `+Y = -t`。因此：

- `playerProjection > SurfaceEpsilon`：选择 `Left`，让局部 `+Y` 背离玩家。
- `playerProjection < -SurfaceEpsilon`：选择 `Right`，同样让局部 `+Y` 背离玩家。
- 投影接近零时保留模式一的默认选边；此时两种选边与玩家方向都近似垂直。

换句话说，模式二让门的局部 `-Y`（门的地面侧）朝向玩家。

若另一扇门已激活且也属于模式二，则强制：

```text
newFacing = other.Facing == Left ? Right : Left
```

双门 `Facing` 互斥优先于玩家方位选边。另一门的模式通过其 `OpeningDirection` 还原墙面切线后按同一区间判断，不直接读取 `transform.eulerAngles.z`，避免不同 `Facing` 造成模式误判。

### 6.4 保持开口朝墙外

两种模式最终都使用同一角度公式：

```text
normalAngle = Atan2(n.y, n.x)
targetAngle = Facing == Left ? normalAngle - 180° : normalAngle
```

`Right` 的本地开口为 `+X`，`Left` 的本地开口为 `-X`，所以成功放置后始终有 `OpeningDirection ≈ n`、`BackDirection ≈ -n`。模式二互斥只改变门沿墙面的正反方向，不会把开口转入墙内。

只有全部校验成功后才依次执行：写 Facing/Transform、通知门发生重定位、启用地形开洞、播放目标门开门动画、请求捕获刷新。任一前置校验失败都不会留下半更新状态。

`PortalPair.TryPlacePortal` 的返回值只表示放门是否成功。有效命中即使因短墙或遮挡而放门失败，子弹仍使用原始 `hit.point` 发射并产生撞墙表现；未命中则只走子弹 miss 流程。

## 7. 普通碰撞体差异

非 Tilemap 表面不搜索相邻格，也不计算可容纳长度：

- 碰撞体实现 `IPortalPlacementSurface` 时，由接口决定目标侧能否放门。
- 未实现接口的普通碰撞体保持默认可放置。
- 法线朝向、离墙偏移、重定位通知、动画和捕获刷新流程与 Tilemap 一致。

## 8. 回归测试

`Assets/Tests/PlayMode/PortalTeleportTests.cs` 中的聚焦用例覆盖：

- `Placement_Tile_Wall_Requires_Full_Height_And_Offsets_From_Corner`：3 格短墙无法容纳高 4 的门；扩展到 4 格后，从底角命中会把门向上偏移，门中心离墙 0.1，子弹终点仍是原始命中点。
- `Placement_Tile_Slope_Scans_Tangent_And_Offsets_On_Same_Normal`：单格斜边因实际长度不足而失败；连续斜面满足长度后沿切线偏移，并保持原始斜面法线。
- `Placement_Tile_Permission_Controls_Placement_And_Preserves_Failure_Workflow`：格子资格拒绝时不放门，但不阻断子弹及命中表现。
- `Placement_Aligns_Opening_With_Wall_Ground_Ceiling_And_Slope`：开口法线与离墙距离断言仍适用；其中按单一 `normal.x` 规则推导 Facing 的旧预期，需要在专项验收时按双模式规则更新。

后续验收还需覆盖：模式一两个角度区间及边界、模式二两侧玩家位置、最终偏移后的玩家方位、双模式二门的 Facing 互斥，以及互斥后开口仍与命中法线一致。

本次朝向改动已通过 `Platformer.Runtime` 编译，0 警告、0 错误；尚未运行 PlayMode。

`Assets/Tests/PlayMode/PortalTerrainCarverTests.cs` 中的 `Placement_Restores_Old_Carve_And_Carves_New_Surface` 同时验证：偏移后的门重新定位时，旧门洞恢复、新门洞按最终位置切割。
