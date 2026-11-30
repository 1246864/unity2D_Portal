---
name: portal-continuous-surface
description: Tilemap 连续表面取格、五项过滤、逐格扫描、命中线与格子四边求交及门中心 Clamp。
when_to_use: 修改放门长度、斜面或角落定位、扫描范围、相邻规则、短射线或表面资格时使用。
source: Assets/Scripts/PortalPlacementSystem.cs @ 71bdb0e
---

# 连续表面检测

直接把门中心放在命中点，会让门在角落伸出半扇，在斜面上把长度算错，或跨过空格拼出一段看似够长、实际不存在的墙。TryFitContinuousSurface 因此先找“同一平面且能容纳整扇门”的连续命中线区间，再只沿切线修正门中心。它不负责旋转门、关闭旧门或加最终离墙偏移，这些都由主流程按顺序处理。

源码：[PortalPlacementSystem.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/PortalPlacementSystem.cs)。相关几何背景保存在 [portal-placement-continuous-surface.md](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/.trae/documents/portal-placement-continuous-surface.md)。

## 先可靠地找到命中格

```csharp
const float SurfaceEpsilon = 0.001f;      // 穿入墙内与同平面判断共用的世界容差
const float ProbeDistance = 0.05f;        // 短射线外伸距离
Vector2 tangent = new Vector2(-normal.y, normal.x);
Vector2 insidePoint = hit.point - normal * SurfaceEpsilon;
Vector3Int hitCell = tilemap.WorldToCell(insidePoint);
// 命中点正好在碰撞表面，直接 WorldToCell(hit.point) 可能取到墙外空格。

if (tilemap.GetTile(hitCell) == null)
{
    // 沿 -tangent、+tangent 各尝试 2*SurfaceEpsilon，处理格子边角命中。
    // 找到第一个非空相邻格就采用；仍为空则保留原 cell，随后资格校验拒绝。
}

bool canPlace = CanPlaceTile(side, tilemap.GetTile(hitCell))
    && !_owner.IsCellCarvedByOtherPortal(tilemap, hitCell, side);
if (!canPlace) return false;              // 空格、不可放瓦片或另一门已开洞都失败
```

CanPlaceTile 对实现 IPortalPlacementSurface 的 Tile 调用 CanPlacePortal(side)，对未迁移的普通非空 Tile 保持兼容。另一门开洞检查不能省，否则视觉上已经裁掉的方块会重新被当作可放支撑面。

## 扫描范围和世界步长

```csharp
int scanRange = 1 + (int)_owner.PortalHeight;
// 命中格两侧分别最多扫 scanRange 格；PortalHeight=4 时每侧 5 格。

Vector3 localTangent = tilemap.transform.InverseTransformDirection(tangent);
Vector3 cellSize = tilemap.layoutGrid.cellSize;
float cellsPerUnitX = Abs(cellSize.x) > 0.000001f
    ? Abs(localTangent.x / cellSize.x) : 0f;
float cellsPerUnitY = Abs(cellSize.y) > 0.000001f
    ? Abs(localTangent.y / cellSize.y) : 0f;
float dominantCellsPerUnit = Max(cellsPerUnitX, cellsPerUnitY);
float cellStride = dominantCellsPerUnit > 0.000001f
    ? 1f / dominantCellsPerUnit : 0f; // 无法解析主轴时安全返回 0
if (cellStride <= 0.000001f) return false;

Vector2 samplePoint = hit.point
    + tangent * (direction * offset * cellStride); // direction=-1 或 +1
```

步长由 Tilemap 局部切线方向和布局格尺寸求出，不是固定世界单位 1。斜面、旋转 Tilemap 或非方形格都必须走这个转换。每侧从 offset=1 开始，上一有效格 first 为命中格；一侧中断不影响另一侧已经累计的区间。

## 短射线只寻找同一面墙

```csharp
Vector2 origin = samplePoint + normal * ProbeDistance; // 表面外侧 0.05
int count = Physics2D.Raycast(
    origin, -normal, filter, _probeHits, ProbeDistance * 2f); // 向墙内射 0.1
// 使用调用方 filter：预检传 shotFilter，正式放门传 terrainFilter。
// 两者都排除玩家刚体、玩家子对象和 foreign gate。
// 在剩余候选中取 distance 最小的 nearest，而不是数组里的第一个。
```

门表面还有点位预检。`GetPortalSurfaceSidesAtPoint(samplePoint,normal)` 发现异色侧就失败，发现同色侧则设置 `hitSamePortal=true` 并整体返回 false；最近命中若属于本侧门表面，也走同色结果。foreign gate 指 Snapshot 层中不属于当前门对 A/B 薄箱的其他门碰撞体。

最近命中与解析出的 cell 必须共同通过五项过滤，才被接受并累计实际区间。

```csharp
bool AcceptProbe(RaycastHit2D nearest, Tilemap tilemap,
    Vector2 originalPoint, Vector2 normal, Vector3Int cell,
    CaptureGroupSide side)
{
    if (nearest.collider.GetComponentInParent<Tilemap>() != tilemap)
        return false; // 同 Tilemap：不能接到另一套相邻地形
    if (Vector2.Dot(nearest.normal.normalized, normal) < 0.999f)
        return false; // 法线一致：近似同向阈值固定为 0.999
    if (Mathf.Abs(Vector2.Dot(nearest.point - originalPoint, normal))
            > SurfaceEpsilon)
        return false; // 同平面：相对原命中面的法向差至多 0.001
    if (!AreAdjacent(previousCell, cell))
        return false; // 相邻：与上一有效格上下左右或对角相邻，不跨空格
    return CanPlaceTile(side, tilemap.GetTile(cell))
        && !_owner.IsCellCarvedByOtherPortal(tilemap, cell, side);
    // 有资格：格子非空且允许目标侧，并未被另一门开洞。
}

static bool AreAdjacent(Vector3Int a, Vector3Int b)
{
    int dx = Mathf.Abs(a.x - b.x), dy = Mathf.Abs(a.y - b.y);
    return dx <= 1 && dy <= 1 && dx + dy > 0; // 对角也算相邻，自身不算新格
}
```

实际代码把前三项放在 TryProbeSurface 内，把 AreAdjacent 放在扫描循环内，但接受语义就是上述五项全部满足。任一项失败都会 break 当前方向；不能跳过无效格后继续拼更远的表面。同色门是例外，它要立刻把 hitSamePortal 传回同色重放流程，而不是只中断一侧继续放门。

## 长度来自命中线与格子四边的真实交集

格子数只能回答“扫过几格”，不能回答“这段命中线实际有多长”。斜边、非方形格和擦边命中都会让格子数估算失真。当前算法为命中格和每个有效延伸格分别求区间，再扩大总区间。

```csharp
// 命中线 L(s)=hit.point+tangent*s；格子的四条世界空间边依次参与。
Vector2 origin = tilemap.CellToWorld(cell);
Vector2 cellX = tilemap.CellToWorld(cell + Vector3Int.right) - origin;
Vector2 cellY = tilemap.CellToWorld(cell + Vector3Int.up) - origin;
// 四边为 origin→origin+cellX→origin+cellX+cellY→origin+cellY→origin。

float denominator = Cross(tangent, edgeEnd - edgeStart);
if (Mathf.Abs(denominator) <= 0.000001f)
{
    // 仅当格子边与命中线共线时，直接采用该边两个端点的切线投影。
}
else
{
    // 用二维 Cross 求 lineDistance 与 edgeRatio；交点必须落在格子边上。
    // projection=Dot(linePoint,tangent)+lineDistance，再更新 cellMin/cellMax。
}

minProjection = Mathf.Min(minProjection, cellMin);
maxProjection = Mathf.Max(maxProjection, cellMax);
// 只有 minProjection<=maxProjection 的有效格区间才累计。
```

共线判断还使用 SurfaceEpsilon，交点落在格子边上的判断同样保留这个容差。这样累计的是连续命中线穿过有效格子的实际投影范围，不是格子包围盒长度，也不是 `有效格数 × cellSize`。

## 先验长度，再 Clamp 中心，最后才离墙

```csharp
float portalHeight = _owner.PortalHeight;
float surfaceLength = maxProjection - minProjection;
if (surfaceLength < portalHeight) return false; // 不改 Transform、动画或地形

float halfHeight = portalHeight * 0.5f;
float hitProjection = Vector2.Dot(hit.point, tangent);
float centerProjection = Mathf.Clamp(
    hitProjection,
    minProjection + halfHeight,
    maxProjection - halfHeight); // 门两端都必须留在有效区间内

surfacePosition = hit.point
    + tangent * (centerProjection - hitProjection); // 只沿切线移动，不改法线坐标

// 返回 TryPlace 后才执行：
float surfaceOffset = Mathf.Max(0f, _owner.placementSurfaceOffset); // 默认 0.1
Vector3 portalPosition = surfacePosition + normal * surfaceOffset;
portalPosition.z = group.transform.position.z;
```

命中点附近空间足够时 Clamp 不改变中心；靠近连续面边缘时，中心只向内部移动缺少的距离；总长不足时不会用反向 Clamp 造出位置。离墙偏移在切线定位之后，不参与表面长度计算。朝向也必须等这个最终 targetPosition 求出后再决定，否则模式二的玩家方位会使用错误中心。

## 扫描副作用必须保持局部

普通探测失败只中断当前方向，另一侧和已经累计的区间保留；但同门命中要立刻整体返回并设置 hitSamePortal，异色门命中则失败且不能移动任何旧门。TryFitContinuousSurface 成功时只写回 surfacePosition，主流程仍要完成位置、朝向、旋转、Notify、OnEnable 或地形与开门处理、RequestCaptureRefresh，才算一次成功放门。

上一篇：[放门主流程与朝向](01-flow-and-facing.md) · 下一篇：[子弹系统导航](../04-projectile/README.md)
