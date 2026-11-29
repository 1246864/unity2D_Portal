# 玩家圆头、低台阶与安全纠偏计划

## Context

当前玩家使用单个平底 `BoxCollider2D`，解决了窄平台边缘站立问题，但直角头顶会被天花板倒角卡住。用户进一步要求：

* 头顶圆润，上升碰到倒角时自动横向纠正少量偏移，随后贴墙继续上升。
* 地面水平移动遇到脚底以上不超过 `0.2` 世界单位的突起时自动爬升。
* 两类纠正都必须先检测目标身体空间和后续净空；空间不足时不纠正，更不能穿墙或穿天花板。
* 保留精灵与物理分离：只有 `visualRoot` 随传送门旋转，根节点、刚体和身体碰撞体始终保持世界轴对齐。

继续采用**单个根身体碰撞体**，不恢复曾干扰传送门与地形回填的第二个根碰撞体。

## 1. 平底圆头身体

### `Assets/Scripts/PlayerController2D.cs`

* 将组件契约从 `BoxCollider2D` 改为 `PolygonCollider2D`；探测仍通过通用 `Collider2D.bounds`，现有全宽地面 BoxCast、向上法线过滤、墙探针和动作系统交接保持不变。
* 提供一个供 Prefab 构建入口和测试夹具复用的静态形状配置方法，生成单路径凸多边形：
  * 总宽 `0.72`、总高 `1.5`，底边 `y=-0.75`、顶边 `y=0.75`。
  * 头顶为半径 `0.36`、圆心 `(0,0.39)` 的半圆，采用 16 段圆弧；底边只保留两个底角，确保脚底完全平直。
  * 圆心、半径和身体尺寸使用同一组常量，供空间查询复用；不读取仅用于显示辅助线的 `playerHeight`。
* `Awake` 不重建路径、不覆盖材质或用户序列化参数。

### `Assets/Prefabs/Player.prefab`

* 将现有 Box 一对一替换为 `PolygonCollider2D`，保留组件 fileID、零摩擦材质、刚体和全部用户参数。
* 序列化上述单路径形状；根节点不能有第二个身体 Collider。
* 新增并序列化：`maxStepUpHeight: 0.2`、`headCorrectionMaxDistance: 0.24`。
* 不改 `TeatScene.unity` 或 `Level01.unity` 的玩家位置与现有覆盖，两个场景直接继承 Prefab 形状。

## 2. 共用安全空间查询

在 `PlayerController2D` 内增加私有查询，不创建查询用物理碰撞体：

* 下身用轴对齐 `OverlapBox`：中心为候选根位置加 `(0,-0.18)`，尺寸 `0.72 × 1.14`。
* 头顶用 `OverlapCircle`：圆心为候选根位置加 `(0,0.39)`，半径 `0.36`。完整圆与下身 Box 的并集正好对应平底圆头，且比 16 段多边形略保守。
* 所有查询使用 `groundMask & ~portalContactMask`、零查询角度、非 Trigger；以 `_rb.position` 为当前位置，避免插值 Transform 偏差。
* 使用约 `0.005` 的内部 Skin，避免把纯接触当成穿透；多命中 Cast 复用小型结果数组。
* 任何纠正只写 `_rb.position` 和根 `transform.position`，随后 `Physics2D.SyncTransforms()`；不得调用 `TeleportCore`、增加 `PositionRevision` 或重置动作系统。

## 3. 地面低台阶自动爬升

仅在 `PlayerActionSystem.Tick` 中、现有速度写回之前处理；起跳帧由 Physics 接管，不执行爬阶。

触发条件：当前接地、地面接近水平、本步水平速度非零、`maxStepUpHeight > 0`。斜坡继续使用原有坡面运动，不与爬阶叠加。

查询顺序：

1. 从脚底上方 Skin 处向实际运动方向做短距离障碍 Cast，只接受朝向玩家的侧面，不把地面或坡面当成台阶。
2. 按本步 `vx * dt` 得到候选 X，在候选脚底前缘从 `脚底 + maxStepUpHeight + Skin` 向下射线；顶面必须与侧壁属于同一 Collider、接近水平，且局部高度大于 Skin、不超过 `0.2`。
3. 不使用 Collider 总 Bounds 计算台阶高度，避免 Composite 地形把整片墙体误判为低台阶；零距离、零法线和从高墙内部开始的查询均拒绝。
4. 用圆头 CircleCast 检查爬升路径的头顶净空，再对 `(候选X, 根Y + 台阶高度 + Skin)` 检查完整身体空间。第二堵墙、窄槽或天花板导致任一检查失败时，不执行爬升。
5. 全部通过后，由 Player 动作系统一次性应用本步水平位移和台阶高度，速度写为 `(vx,0)`，保持接地控制，不产生跳跃、吸附计时或新的运动系统。

## 4. 上升倒角横向纠偏

在 `PhysicsActionSystem.Tick` 完成现有水平输入、跳跃推进、重力和下落限制后，仅当最终 `velocity.y > 0` 时执行预测：

1. 以圆头做向上 `CircleCast`，距离覆盖本步预计上升位移加 Skin，确保在碰撞清零 Y 速度之前处理；只取最近阻挡，不越过平顶寻找更远斜面。
2. 仅接受 `normal.y < -0.1` 且 `abs(normal.x) > 0.1` 的倒角法线。平天花板不横向纠正，竖墙不冒充头顶倒角，初始重叠的零法线不纠正。
3. 沿 `normal.x` 的逃逸方向按 `0.02` 增量搜索最小偏移，最大为 `headCorrectionMaxDistance`（默认 `0.24`）。每个候选必须依次满足：
   * 当前高度的完整身体空间有效，避免下身进入侧墙。
   * 加上本步预计 Y 位移后的完整身体空间仍有效，避免纠正后立刻穿天花板。
   * 对原障碍的继续向上 Cast 表明已绕开向下阻挡；仅剩竖直接触面时允许贴墙上升。路径上出现其他阻挡则拒绝。
4. 所有候选失败则不纠正，让原碰撞正常顶停。成功时只应用最小横向偏移，保留本步最终 Y 速度；不增加二段跳、持续锁输入或强制向上速度。
5. 保留现有跳跃上升期间的墙面监测暂停，纠偏后由零摩擦物理接触继续沿墙上升。

## 5. 创建入口、Inspector 与文档

* `Assets/Editor/ProjectBuilder.cs`：旧 `BuildPlayerPrefab` 同步创建 Polygon 并调用统一形状方法；不执行 Rebuild。
* `Assets/Tests/PlayMode/PlayTestFixtures.cs`：夹具创建相同单碰撞体形状，保留零摩擦、连续碰撞和冻结旋转。
* `Assets/Editor/PlayerController2DEditor.cs`：更新身体碰撞体说明，增加“最大低台阶高度”和“头顶最大纠偏距离”中文字段；BoxCast 探针术语不变。
* `.trae/documents/player-controller-architecture.md`、`.trae/documents/player-controller-modules.md`：补充圆头形状、空间查询、两类纠正的调用顺序和“只旋转精灵”的既有契约。
* `PortalPair.cs`、`PortalTerrainCarver.cs` 无需改动：根 `Collider2D` 门层过滤、Center Point 传送触发和 Bounds 回填检查继续复用。

## 6. 验证

### 新增/调整 PlayMode 回归

在 `PlayerControllerPlayTests` 中：

* 将窄平台测试改为验证 Polygon 单路径、直接相邻的水平底边及 `0.72 × 1.5` Bounds；保留 `0.04` 边缘支撑和位置稳定断言。
* 左右参数化验证 `0.10`、`0.20` 台阶可不按跳自动通过；`0.20` 以上高墙不爬升、不穿墙。
* 验证台阶顶面合法但爬升后头顶不足、或目标侧身空间不足时拒绝纠正。
* 左右 45° 倒角验证零水平输入起跳也能自动产生不超过上限的 X 修正，Y 速度未被碰撞清零，随后继续净上升。
* 验证平天花板不产生 X 纠正；倒角横向候选或后续净空被挡住时保持原碰撞结果。
* 扩展现有传送旋转测试：显示子节点按原规则旋转，根旋转和刚体角度始终为零，身体 Bounds 与本地点路径不随门改变。

`LevelTilemapTests` 只同步身体类型及站立高度计算；其余地面、墙体、门用 BoxCollider2D 不得批量替换。

### 执行检查

1. `dotnet build Platformer.Runtime.csproj --no-restore` 与 `Platformer.Editor.csproj --no-restore`。
2. 在临时项目副本运行新增测试及 `PlayerControllerPlayTests`、`PortalTeleportTests`、`PortalTerrainCarverTests`、`LevelTilemapTests`；避免占用当前已打开的正式 Unity 工程。
3. 保留上一轮既有失败基线：2 项相机镜像、1 项高速推墙、1 项门顶支撑条补墙在胶囊对照中也失败，不把它们误报为本次回归，也不顺带修改无关逻辑。
4. 检查最终差异与 `git diff --check`；不执行 ProjectBuilder Rebuild，不提交 Git。未实际进行的手动场景试玩不作通过声明。
