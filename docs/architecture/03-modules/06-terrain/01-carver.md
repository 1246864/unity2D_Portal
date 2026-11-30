---
name: portal-terrain-carver
description: PortalTerrainCarver 的门洞矩形、局部增量布尔差、残余碰撞复用、补墙重叠保护和恢复顺序。
when_to_use: 修改门后地形开洞、门移动重切、补墙碰撞、顶部支撑条或地形碰撞重建时使用。
source: Assets/Scripts/PortalTerrainCarver.cs、PortalPair.cs @ 71bdb0e
---

# 地形开洞 PortalTerrainCarver

PortalTerrainCarver 沿门背向切掉地形碰撞，而不是删除视觉瓦片。它把每格 Sprite 物理形状与门洞矩形做布尔差，从 TilemapCollider2D 移除实际受影响的格子，再用运行时 PolygonCollider2D 补回剩余碎片。另一个补墙 BoxCollider2D 负责玩家进出时的临时支撑，避免靠反复恢复和重切地形来实现开关。

源码：[PortalTerrainCarver.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/PortalTerrainCarver.cs)、[PortalPair.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/PortalPair.cs)。组件由 PortalPair 按需添加到 Portal Pair；门激活状态经 SetPortalTerrainState 和 SetPortal 登记。

## 参数与有方向的开洞矩形

```csharp
public Tilemap terrain;                  // 留空则优先找名为 Terrain 的对象
public TilemapCollider2D terrainCollider;
public CompositeCollider2D composite;
[Min(0.01f)] public float carveWidth = 0.5f;
[Min(0f)] public float carveFrontMargin = 0.1f;
[Min(0f)] public float carveTopMargin = 0.12f; // 必须保留的默认顶部支撑条

Vector2 axis = group.BackDirection.normalized; // 门中心指向门后
Vector2 perp = new Vector2(-axis.y, axis.x);
if (Vector2.Dot(perp, group.transform.up) < 0f) perp = -perp; // 始终指向门上方
float height = Mathf.Max(0.01f, group.PortalHeight);
float topMargin = Mathf.Clamp(carveTopMargin, 0f, height - 0.01f);
```

CarveRect.origin 是门中轴，axis 是背向单位向量。局部 x 从 -frontMargin 延伸到 length，局部 y 从 -height/2 到 height/2-topMargin；前向扩展让身体贴到门面，0.12 顶部边距则保留一条地形碰撞供玩家站立，避免门后地面完全失去支撑。

```csharp
Vector2 ToLocal(Vector2 world, Vector2 origin, Vector2 axis, Vector2 perp)
{
    Vector2 d = world - origin;
    return new Vector2(Vector2.Dot(d, axis), Vector2.Dot(d, perp));
}
Vector2 ToWorld(Vector2 local) => origin + axis * local.x + perp * local.y;
```

CollectCarveRects 每次重新读取位置、BackDirection 和 PortalHeight，所以门激活、移动、旋转或尺寸变化都会反映到矩形。字典结果按 origin 和 axis 排序，避免遍历顺序不稳定造成假几何变化；SameRects 对方向使用 0.0000001 的平方差阈值，对标量使用 0.0001 容差。

## 刷新时机与执行顺序

OnEnable 先 RestoreCells、清 _lastRects，再 Refresh，保证重启用后按当前门状态重建。SetPortal 开关登记或移除门并立即 Refresh；LateUpdate 只在 _openPortals.Count>0 时 Refresh；RefreshNow 是显式入口。场景卸载或对象未处于有效已加载场景时不再查对象。

```csharp
void Refresh() // 执行关系表达，省略场景与地形判空
{
    ResolveTerrain();
    List<CarveRect> rects = CollectCarveRects(_rectBuffer);
    bool geometryChanged = !SameRects(rects, _lastRects);
    SyncBackfills(rects, geometryChanged); // 每帧处理补墙开关
    if (!geometryChanged) return;           // 玩家进出不会触发重切

    _lastRects.Clear(); _lastRects.AddRange(rects);
    CollectAffectedCells(rects, _affectedCells); // 新世界 AABB broadphase
    ApplyCarve(rects, _affectedCells);
    _lastAffectedCells.Clear();
    _lastAffectedCells.UnionWith(_affectedCells); // 留给下一次合并旧范围
}
```

CollectAffectedCells 把矩形四角转成格子范围，向外扩一格覆盖边界和浮点误差，再钳制到 terrain.cellBounds。它只遍历这些局部候选格，不遍历整张 Tilemap。

## ApplyCarve 的局部增量算法

候选集是 _lastAffectedCells 与当前 affectedCells 的并集，因此门移走后旧格也能恢复。每格始终从原始 Sprite 物理形状计算；没有原始碰撞、不是带 Sprite 的 Tile、没有有效形状或面积没变时，已有裁剪会被恢复，否则不改 Tilemap。

```csharp
void ApplyCarve(List<CarveRect> rects, HashSet<Vector3Int> affected)
{
    _candidateCells.UnionWith(_lastAffectedCells);
    _candidateCells.UnionWith(affected); // 旧洞 ∪ 新洞
    foreach (Vector3Int cell in _candidateCells)
    {
        // 原形状依次减去所有 rects，允许 A/B 门洞重叠
        // 面积差 > 0.0001 才算实际裁剪，并记录 carveSides 的 A/B 位掩码
        // 实际变化：SetColliderType(cell, None)，UpdateResidualCollider(...)
        // 无变化或离开新洞：RestoreCarvedCell(...)
    }
    if (tilemapChanged) RebuildColliders();
    else if (residualChanged) Physics2D.SyncTransforms();
}
```

残余对象的位置使用格子中心，路径点逆变换到该对象局部。对象层取 terrain.gameObject.layer，材质复用 terrainCollider.sharedMaterial；主地形为 Ground(6)。持续被切时复用 PolygonCollider2D，剩余路径为空就只禁用并保留对象，之后同格重新出现碎片可直接复用。格子彻底恢复时才销毁残余并还原 originalColliderType。

IsCellCarvedByOtherPortal 可查询某格是否被另一侧门实际切过；GetPortalColliderSides 则识别补墙或残余碰撞的 A/B 来源。这两个查询依赖 carveSides 的完整记录，所以重叠门洞也要逐门比较面积。

## 矩形布尔差与物理形状

SubtractRect 在门洞局部系把矩形外区域拆成四块互不相交的多边形：front 左侧、length 右侧、两者之间 bottom 以下的窄条、两者之间 top 以上的窄条。每块经半平面裁剪后再转回世界坐标，因此能切出半格或四分之一格，不需要与 Tilemap 网格对齐。

```csharp
float bottom = -rect.height * 0.5f;
float top = -bottom - rect.topMargin;
float front = -rect.frontMargin;
// 保留 x<=front、x>=length，以及 front<=x<=length 内 y<=bottom 或 y>=top 的区域
// 少于 3 点或 |SignedArea|<=0.000001 的退化片不输出
```

Sprite 物理形状按 Sprite.bounds.size 缩放并加格子中心，结果缓存于 _spriteShapes。Sprite 没有物理轮廓时，Grid 碰撞按以中心为基准、边长 1 的整格处理，Sprite 碰撞视为无碰撞。不得调用 Sprite.OverridePhysicsShape，也不得用 RefreshAllTiles 覆盖逐格 ColliderType。

## 补墙碰撞体与重叠保护

补墙对象挂在 Carver 下，带 Kinematic、重力 0、无插值的 Rigidbody2D 和非 Trigger BoxCollider2D，创建时 enabled=false。几何与开洞完全一致，层和材质同样继承地形。

```csharp
Vector2 center = rect.ToWorld(new Vector2(
    (rect.length - rect.frontMargin) * 0.5f, -rect.topMargin * 0.5f));
backfill.size = new Vector2(
    rect.length + rect.frontMargin, rect.height - rect.topMargin);
bool enable = rect.portal.IsPlayerBehind && !overlapsPlayer;
backfill.enabled = enable; // 玩家在正面时开放，绕到门后且安全时才补墙
```

overlapsPlayer 优先使用 backfill.bounds.Intersects(playerBody.bounds)，宁可稍晚启用也不能在玩家身上生成实体碰撞。没有可用身体碰撞体时才用玩家位置是否落在门局部开洞矩形内判断。仍在重叠区就延迟到下一帧再查；玩家引用为空时补墙启用。这个过程只切 enabled，不重做地形布尔差。

## 恢复、重建与限制

门停用、门移出旧格、组件 OnDisable、OnDestroy 或场景卸载都会进入恢复。RestoreCells 还原每格原 ColliderType、销毁残余并清记录，RestoreAll 还销毁补墙；有效已加载场景中再 RebuildColliders。

```csharp
terrainCollider.ProcessTilemapChanges(); // 批量提交逐格修改
composite?.GenerateGeometry();           // 有 Composite 时显式重建
Physics2D.SyncTransforms();              // 同步残余和补墙的物理变换
```

禁止每帧全图遍历、反复恢复重切整图或无意义销毁创建残余对象。残余 PolygonCollider2D 是运行时对象而非烘焙资产，若改成静态或烘焙碰撞必须同步改造。当前 PortalPair.SyncTerrainCarver 在组件被禁用后会重新启用并同步门状态，不沿用旧稿“从 false 改回 true 可能无法恢复”的限制。

上一篇：[地形系统](README.md) · 下一篇：[瓦片描边](02-outline.md)
