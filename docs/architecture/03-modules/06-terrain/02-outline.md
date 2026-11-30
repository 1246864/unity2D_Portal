---
name: tilemap-outline
description: TilemapOutline 的纯视觉职责、Build 时机、四邻域掩码、异色单侧描边、斜坡贴图和运行时资源生命周期。
when_to_use: 修改地形描边颜色、线宽、邻接规则、斜坡边缘、排序层或运行时 Tilemap 生成时使用。
source: Assets/Scripts/TilemapOutline.cs、Assets/Palettes/TerrainPalette.prefab @ 71bdb0e
---

# 瓦片描边 TilemapOutline

TilemapOutline 挂在 Terrain Tilemap 上，运行时在同一父节点 Grid 下创建或复用名为 Outline 的兄弟 Tilemap。它只生成视觉描边，不修改 Terrain 的颜色、瓦片内描边或碰撞，也不负责 PortalTerrainCarver 的局部开洞。生成 Tile 的 colliderType 固定为 None，Outline 不需要 TilemapCollider2D。

这套瓦片方案替代旧版按深度和法线计算的全屏描边 shader，避免每像素开销、复杂斜坡边缘以及与 URP 2D Renderer 的兼容问题。描边是从 Terrain 完全推导的派生数据，所以不写场景，避免增大场景文件和产生过期副本。

源码：[TilemapOutline.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/TilemapOutline.cs)、[TerrainPalette.prefab](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Palettes/TerrainPalette.prefab)。

## 参数、排序与生成资源

```csharp
public Color outlineColor = new Color(0.70f, 0.79f, 0.92f, 1f);
public string sortingLayerName = "Default";
public int sortingOrder = 1;             // 地形 order 0，描边在其上
[Range(1, 4)] public int lineWidth = 1;  // 默认单像素内描边
const int TextureSize = 32;
const int PixelsPerUnit = 32;

// 运行时创建 Grid/Outline，并设置 TilemapRenderer 排序
outlineTile.colliderType = Tile.ColliderType.None;
outlineGameObject.hideFlags = HideFlags.DontSave; // Outline 节点不保存
// 自建 Tile、Texture、Sprite 也分别设置 HideFlags.DontSave
```

Outline 节点的 HideFlags.DontSave 与运行时 Sprite、Texture、Tile 的 DontSave 共同保证不写场景。纹理使用 RGBA32、FilterMode.Bilinear、WrapMode.Clamp；边缘 Tile 有 16 种四方向 mask 组合，斜坡 Tile 有 4 个方向入口。它们都由组件创建并登记到 _owned，不能误当成场景资产。

## 真正的更新时机

Awake 只缓存 Terrain。OnEnable 再取 Terrain、EnsureOutlineLayer 并 Build；OnDisable 销毁 Outline 节点和全部自有资源；OnDestroy 再兜底销毁自有资源。组件没有 Update 或 LateUpdate，也不会监听 Tilemap 改动或 PortalTerrainCarver。

```csharp
void OnEnable()
{
    _terrain = GetComponent<Tilemap>();
    EnsureOutlineLayer();
    Build(); // 初始生成
}

public void Build()
{
    // 颜色或 lineWidth 与上次不同：先 DestroyOwned，再重建贴图和 Tile
    EnsureOutlineLayer();
    EnsureTiles();
    _outline.ClearAllTiles(); // 全量清空本描边层，不是全图碰撞重建
    // 随后遍历 _terrain.cellBounds 并逐格设置 Outline Tile
}
```

因此“仅生成一次”指通常的 OnEnable 路径，不代表永远无法刷新。修改地形视觉瓦片后应显式调用公共 Build；修改 outlineColor 或 lineWidth 后也通过 Build 重建。PortalTerrainCarver 只改碰撞、不改视觉瓦片，所以开洞本身不会要求描边自动更新。

## 实心格的四邻域规则

Build 遍历 Terrain.cellBounds 的所有 x/y，空格直接跳过。非斜坡实心格按上、右、下、左检查四邻域，mask 位依次为 1、2、4、8。邻格为空时在该侧画内描边；只有当前格是深灰且邻格不是深灰时，才额外画异色交界线。

```csharp
static readonly Vector3Int[] Directions =
{
    Vector3Int.up, Vector3Int.right, Vector3Int.down, Vector3Int.left
};
bool dark = IsDark(cell); // Tile 名包含 Dark，忽略大小写
int mask = 0;
for (int d = 0; d < 4; d++)
{
    Vector3Int neighbor = cell + Directions[d];
    if (!_terrain.HasTile(neighbor)) mask |= 1 << d;       // 空格：该侧内描边
    else if (dark && IsDark(neighbor) != dark) mask |= 1 << d; // 仅深灰侧画异色线
}
if (mask != 0) _outline.SetTile(cell, _edgeTiles[mask]);
```

普通地形邻深灰时不在普通侧画线，深灰邻普通时只在深灰侧画线；同色邻接不画。当前实现只处理非空格，空格不会生成外圈，避免 32px 贴图在 2 倍屏幕缩放下变成双倍粗线。CreateEdgeSprite 根据 mask 在贴图对应内侧填充 lineWidth 像素。

## 斜坡规则

IsSlope 同样按 Tile 名是否包含 Slope 判断。斜坡格不枚举四邻域，而是直接放置对应斜线 Tile 并 continue。两种对角贴图按方向复用，dark 只影响分类，不改变斜线几何映射。

```csharp
// diagonalA：y=x；diagonalB：y=31-x
_slopeTiles[0] = CreateTile(diagonalA); // UpRight，默认分支
_slopeTiles[1] = CreateTile(diagonalB); // UpLeft
_slopeTiles[2] = CreateTile(diagonalB); // DownRight
_slopeTiles[3] = CreateTile(diagonalA); // DownLeft
// CreateSlopeSprite 从 (x,y) 向 lineWidth 个像素偏移，并钳制到 0..31
```

这种按名称分类的约定意味着新增 Tile 时必须保留 Dark、Slope 和方向关键词；否则它会落入普通地形或默认 UpRight，不能悄悄改成分类枚举而漏掉资产同步。

## 调色板、场景统计与物理材质

TerrainPalette.prefab 含 10 个 Tile 资产。普通和深灰地形各一个，斜坡为四方向乘普通/深灰两色，共八个；深灰地形不可放门，斜坡使用精确三角物理形状。这些 Terrain 资产与运行时生成的描边 Tile 是两组不同对象。

```csharp
string[] palette =
{
    "TerrainTile", "DarkTerrainTile",
    "SlopeUpRight", "SlopeUpLeft", "SlopeDownRight", "SlopeDownLeft",
    "SlopeUpRightDark", "SlopeUpLeftDark", "SlopeDownRightDark", "SlopeDownLeftDark"
};

const int TerrainCells = 162;      // 主场景普通地形
const int DarkTerrainCells = 66;   // 主场景深灰地形
const int SlopeUpRightCells = 2;
const int SlopeUpLeftCells = 3;
const int TotalCells = 233;        // 上述基线统计总和
```

TerrainPhysicsMaterial 的 friction=0.6、bounciness=0。TilemapOutline 不消费这份物理材质；补墙和残余碰撞对材质的继承属于 PortalTerrainCarver，不要把视觉描边参数和物理参数混为一组。

瓦片描边的优势是生成开销集中在 Build、斜坡和异色交界可精确指定、与 URP 完全兼容。代价是视觉 Terrain 改动需要明确重建；运行时生成和 DontSave 则保证场景里的 Terrain 始终是唯一事实来源。

上一篇：[地形开洞](01-carver.md) · 下一篇：[提交时间线](../../04-evolution/01-timeline.md)
