# 传送门射击重检测与地形裁剪过滤计划

## Context

当前射击只检测地形，无法识别命中门体；同色重放直接覆盖 Transform，旧门洞也参与首次射线和连续面扫描。因此需要统一处理以下规则：

* A 子弹不能放到 B 门，B 子弹不能放到 A 门；异色门按灰砖失败，保留子弹命中表现，不改变任一门状态。
* 原始命中空气或灰砖时不关闭同色旧门。
* 原始命中白砖、白斜坡、其他可放置表面或同色门时，先关闭同色旧门并同步恢复其地形，再在恢复后的真实地形上重新射线和尝试放门。
* 二次检测失败不回滚，旧同色门保持关闭。
* 连续表面扫描的命中格和两侧延申格，只要实际受另一颜色门洞裁剪，就不能计入可放置长度。
* 子弹视觉仍飞向第一次碰撞的 `originalHit.point`，不使用二次射线点或自动偏移后的门中心。

## 实现步骤

### 1. 重组 PortalPair 的射击命中流程

修改 `Assets/Scripts/PortalPair.cs` 的 `TryPlacePortal`：

1. 保留纯地形 `layerMask = groundMask & ~portalContactMask`，首次射击额外包含 `GateLayer`，使已连接门体的 `_gateA/_gateB` 能被命中。
2. 抽取现有的“最近命中且排除玩家”逻辑，供首次和二次射线复用；保存第一次命中的值副本。
3. 通过 `_gateA/_gateB` 以及 `PortalTerrainCarver` 的补墙/残余碰撞查询得到命中表面的 A/B 来源位：
   * 含异色来源：立即按灰砖失败，不关门、不重射线。
   * 非门体表面：先复用 `PortalPlacementSystem.CanPlaceOnSurface` 做基本资格预检；灰砖直接失败且不关闭同色旧门。
4. 对可放置表面或同色门执行同色重放：停用目标 `CaptureDisplayGroup`，依靠现有 `OnDisable → SetPortalTerrainState(false) → NotifyPortalStateChanged` 同步移除该门裁剪并重建 Tilemap/Composite；随后 `Physics2D.SyncTransforms()`。
5. 用相同起点、方向和纯地形 filter 做第二次最近命中查询。二次为空气、灰砖、异色生成碰撞或连续面不足时返回失败，目标门保持停用。
6. 无论二次结果如何，只要第一次有命中，子弹仍以第一次 `originalHit.point` 为终点并播放撞墙表现；首次空气继续走原 miss 路径且不关门。

同时让地形登记按“门是否激活”而不是 `IsLinked` 决定：关闭 A 时 B 虽暂时不能传送，但 B 的真实门洞仍保留，供二次射线与连续扫描正确排除。

### 2. 让放门系统支持“先关后开”并过滤其他门洞

修改 `Assets/Scripts/PortalPlacementSystem.cs`：

* 将基本表面资格检查暴露为程序集内复用入口，供首次/二次射击预检，不改变灰砖 Tile 规则。
* `TryPlace` 先完成全部资格、连续长度、法线、旋转和位置计算，再提交状态。
* 目标组当前停用时，先写 Facing/Transform 和 `NotifyPortalRelocated`，最后重新激活 GameObject；让现有 `OnEnable` 统一完成地形登记、连接同步及一次开门动画，避免在旧位置瞬时开洞或重复播放动画。仍在活动状态的兼容路径保持现有提交行为。
* 在 `TryFitContinuousSurface` 的初始格和 `TryProbeSurface` 解析出的每个延申格上调用 `PortalPair/PortalTerrainCarver` 查询；存在另一颜色实际裁剪位就拒绝该格并中断该方向扫描。

### 3. 扩展现有裁剪状态，不新增碰撞箱系统

修改 `Assets/Scripts/PortalTerrainCarver.cs`：

* 在 `CarvedCell` 增加 A/B 实际裁剪来源位掩码。
* `ApplyCarve` 除现有最终残余形状外，分别检查每个 `CarveRect` 相对原始 Sprite 物理形状是否真实减少面积，记录来源；不能用 `_affectedCells` broadphase 代替，也不能只记录顺序上第一个生效门洞，确保双门重叠时两位都正确。
* 提供程序集内查询：
  * 指定 Tilemap/Cell 是否被请求颜色的另一门实际裁剪。
  * 指定 Collider 是否为某颜色门洞的补墙或残余碰撞，供射击识别单门状态下的生成碰撞。
* 沿用现有 `RestoreCarvedCell`、`RebuildColliders`、`DestroyBackfill`，不维护第二套地形几何。

## 关键文件

* `Assets/Scripts/PortalPair.cs`
* `Assets/Scripts/PortalPlacementSystem.cs`
* `Assets/Scripts/PortalTerrainCarver.cs`
* `Assets/Tests/PlayMode/PortalTeleportTests.cs`
* `Assets/Tests/PlayMode/PortalTerrainCarverTests.cs`

## 验证

1. `dotnet build Platformer.PlayTests.csproj --no-restore`，要求 0 编译错误。
2. 在隔离临时 Unity 工程执行 PlayMode，不占用当前编辑器。
3. 新增聚焦回归：
   * A→B、B→A：按灰砖失败，门位置/激活/裁剪不变，子弹停在原门面。
   * 同色门→还原后白面：旧洞先恢复，再按新检测重放；还原后灰砖/空气/短面则保持关闭。
   * 白砖和白斜坡：同色旧门先关再重放；首次灰砖和空气不关旧门。
   * 连续扫描：左右延申、部分裁剪、斜面及双门重叠；异色实际裁剪格必排除，仅 broadphase 接触不误排除。
   * 目标门暂时关闭时，另一门洞仍保留；失败后无旧洞残留或重复开门动画。
   * 子弹始终使用首次命中点，既有放门偏移、法线、冷却及对象池行为不回归。
4. 最后运行完整 PlayMode 套件，区分本次回归与既有失败。
