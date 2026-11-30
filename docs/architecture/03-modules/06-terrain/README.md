---
name: terrain-system
description: 地形碰撞开洞与运行时瓦片描边的职责边界、更新入口和文档导航。
when_to_use: 准备修改门后地形碰撞、玩家进出补墙、Tilemap 外观或描边生成时使用。
source: Assets/Scripts/PortalTerrainCarver.cs、TilemapOutline.cs、PortalPair.cs @ 71bdb0e
---

# 地形系统

地形系统有两条互不替代的路径。PortalTerrainCarver 只改碰撞：门激活后，从门中轴沿背向切掉局部地形，再用运行时 PolygonCollider2D 补回残余形状。TilemapOutline 只改外观：它读取 Terrain 的瓦片和邻居，在运行时生成一个 Outline 兄弟 Tilemap。开洞不会删除视觉 Tile，描边也不会提供地形碰撞。

源码：[PortalTerrainCarver.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/PortalTerrainCarver.cs)、[TilemapOutline.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/TilemapOutline.cs)、[PortalPair.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/PortalPair.cs)。

## 组件从哪里来

PortalTerrainCarver 带 RequireComponent(PortalPair)，由 PortalPair 在 carveTerrain=true 时按需 AddComponent 到 Portal Pair 节点，并把双门当前激活状态登记进去。它不是必须预先摆进场景的资产。CaptureDisplayGroup 在自身 OnEnable/OnDisable 时经 PortalPair.SetPortalTerrainState 报告门状态；Carver 的 SetPortal 立即 Refresh，有门登记时 LateUpdate 继续检查几何变化。

```csharp
public bool carveTerrain = true;       // PortalPair 的总开关
public float carveWidth = 0.5f;        // 沿门背向的开洞纵深
public float carveFrontMargin = 0.1f;  // 向门面额外扩展，便于身体贴近
public float carveTopMargin = 0.12f;   // 顶边向下缩进，保留站立支撑条
public float PortalHeight => Mathf.Abs(maskTopOffset - maskBottomOffset);
```

PortalPair 每次同步都会下发这三个尺寸。carveTerrain=false 时禁用 Carver，OnDisable 恢复原始逐格 ColliderType、销毁残余和补墙并重建碰撞；重新启用时先清掉上一轮运行时碰撞，再按当前门状态重切。

## 为什么使用局部增量

门洞不是按整格删除。Carver 读取每格 Sprite 的物理形状，把它与有方向的矩形做布尔差，因此一格可以只剩半格或更小碎片。视觉不变，被实际切到的格子设为 Tile.ColliderType.None，剩余区域由复用的 PolygonCollider2D 补回。

```csharp
// Refresh 的核心顺序表达
List<CarveRect> rects = CollectCarveRects(_rectBuffer);
bool geometryChanged = !SameRects(rects, _lastRects);
SyncBackfills(rects, geometryChanged); // 玩家进出时仍可只切 enabled
if (!geometryChanged) return;           // 几何没变就不做布尔裁剪
CollectAffectedCells(rects, _affectedCells);
ApplyCarve(rects, _affectedCells);      // 内部合并旧、新候选格
```

候选格来自新旧门洞的局部 AABB，不遍历整张 Tilemap。持续被切的格子复用残余对象；完全切空时对象禁用但保留，仍能复用。只有格子不再受影响、原始碰撞无效或面积没有实际变化时才恢复。禁止用 Sprite.OverridePhysicsShape 或 Tilemap.RefreshAllTiles 代替这套逐格流程。

## 为什么还需要补墙

门后地形已经被切掉，但玩家在门后时又需要墙面支撑。每个激活门因此另有一个与开洞区域等大的 BoxCollider2D。玩家在正面区域时关闭补墙，让玩家能进入；玩家绕到门后且不与补墙重叠时才启用。启用前使用玩家身体 AABB 做保守 Overlap 判断，没有可用身体碰撞体时才退回门局部矩形判断。

这条开关路径不重新执行布尔裁剪。玩家仍与补墙区域重叠时绝不能立即 enabled=true，否则会把玩家弹开或卡住；下一帧继续检查，直到安全为止。

## 顶部支撑条与层

carveTopMargin 默认 0.12，开洞顶边向下缩进这段距离，避免门后地面被完全裁掉而使玩家无法站立。补墙尺寸也使用 height-topMargin，所以它与真实洞形一致。残余和补墙对象都取 terrain.gameObject.layer 及 terrainCollider.sharedMaterial；主场景地形使用 Ground(6)，玩家按普通 Ground 规则碰撞。

矩形定义、候选格合并、布尔差、恢复顺序和已知边界见 [地形开洞](01-carver.md)。修改门后碰撞或支撑条时应读这篇，而不是去改视觉 Tile 或 Outline。

## 描边的真实职责与更新时机

TilemapOutline 挂在 Terrain 上，RequireComponent(Tilemap)。OnEnable 创建或复用 Grid 下的 Outline 节点并 Build；Build 清空旧 Outline 后遍历 Terrain.cellBounds，按四邻域、颜色和斜坡名称放置纯视觉 Tile。OnDisable 销毁 Outline 与自有运行时资源，所有生成对象使用 HideFlags.DontSave，不写入场景。

它没有 Update，也不会因为 Carver 改碰撞而自动重建。地形视觉瓦片、颜色或线宽真正变化后，需要显式调用公共 Build；这也是它比旧全屏 shader 更可控的原因。具体掩码、异色单侧规则、排序和资产统计见 [瓦片描边](02-outline.md)。

## 对外协作入口

Carver 的公共入口服务于门状态登记、立即刷新和重叠门查询，不要求调用方理解残余多边形。Outline 则只暴露 Build 作为主动重建入口。两套 API 都不能被合并成“重刷整个地形”，否则会把碰撞增量和视觉派生混成一次昂贵的全图操作。

```csharp
// PortalTerrainCarver：由 PortalPair 或放置规则调用
public int CarvedCellCount { get; } // 当前记录的实际裁剪格数
public void SetPortal(CaptureDisplayGroup group, bool open);
public void RefreshNow();
public bool IsCellCarvedByOtherPortal(
    Tilemap map, Vector3Int cell, CaptureGroupSide side);

// TilemapOutline：视觉 Terrain 或描边参数改变后显式调用
public void Build(); // 清空 Outline 并按当前 cellBounds 重建
```

如果问题是玩家穿不过门后墙面，先查 IsPlayerBehind、补墙 enabled 和重叠保护；如果问题是某格碰撞残留，再查 _lastAffectedCells、originalColliderType 与 RebuildColliders。若只是边缘颜色不对，应查 TilemapOutline 的 Dark/Slope 名称分类和 mask，而不是修改 Carver。

门移动时允许局部重切，玩家进出正面区域时只允许补墙开关变化，地形视觉没有变化时则不需要 Build。这三个更新条件就是修改地形模块时最重要的性能与职责边界。

上一篇：[相机传送与镜像](../05-camera/02-teleport-and-mirror.md) · 下一篇：[地形开洞](01-carver.md)
