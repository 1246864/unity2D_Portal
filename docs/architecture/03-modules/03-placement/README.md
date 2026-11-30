---
name: portal-placement-system
description: 放门模块的职责、表面资格、当帧调度、双模式朝向和连续表面专题入口。
when_to_use: 修改射击落门、瓦片资格、放门失败语义、门朝向或连续表面定位时使用。
source: Assets/Scripts/PortalPlacementSystem.cs、PortalPlacementTile.cs、PortalPair.cs @ 71bdb0e
---

# 放门系统导航

放门的目标不是把门中心机械地贴到射线命中点，而是在能容纳整扇门的连续表面上求一个合法中心，再让门的世界开口与命中法线一致。位置修正、朝向决策、旧门关闭和视觉表现各有明确顺序；任何一步长度不足或资格不符，都不能留下门已经移动一半的状态。

核心源码是 [PortalPlacementSystem.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/PortalPlacementSystem.cs) 与 [PortalPlacementTile.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/PortalPlacementTile.cs)。射击射线和子弹协调位于 [PortalPair.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/PortalPair.cs)。

## 算法与资格声明分开

```csharp
sealed class PortalPlacementSystem       // 纯 C#，由 PortalPair.Awake 创建
{
    const float SurfaceEpsilon = 0.001f; // 入墙取格、同平面和几何容差
    const float ProbeDistance = 0.05f;   // 表面短射线的外伸距离
    readonly RaycastHit2D[] _probeHits = new RaycastHit2D[16];
}

public interface IPortalPlacementSurface
{
    bool CanPlacePortal(CaptureGroupSide side); // 表面对指定 A/B 侧是否有资格
}

public sealed class PortalPlacementTile : Tile, IPortalPlacementSurface
{
    bool allowPortalPlacement = true;     // 资产字段，当前实现不区分 A/B 答案
}
```

普通碰撞体可以直接挂 IPortalPlacementSurface 实现；没有接口且不属于 Tilemap 的普通表面默认允许。Tilemap 则按格子取 Tile，实现接口时调用 CanPlacePortal(side)，未迁移的普通非空 Tile 也兼容为可放，空格和不可放瓦片拒绝。格子若已被另一门开洞，即使资产本身允许也不能放。

## 射击结果与子弹视觉相互独立

```csharp
bool PortalPair.TryPlacePortal(side, origin, mouseTarget)
{
    // 先用射线确定 originalHit，放门逻辑在调用当帧同步完成。
    // 同色重放先预检再关旧门，随后排除门层重射线并调用 TryPlace。
    // 异色门不能进入放门分支，只准备到达时的闪光回调。
    // originalHit 存在：无论 placed 真假，都向 originalHit.point 发射视觉。
    // 未命中：向相机可视范围推导的终点发射；无法推导时用 50 世界单位后备距离。
    return placed; // 只表示门是否成功生成，不表示子弹是否飞行或命中
}
```

因此不要给 TryPlacePortal 加“等待子弹到达”的异步等待，也不要因子弹 prefab 或对象池缺失而把放门结果改成失败。反过来说，放门失败也不会撤销已经合法发起的子弹。异色闪光是另一件事：它由子弹到达终点、播放撞墙粒子的分支触发，而不是射线命中当帧触发。

## 连续面不是格子计数

```csharp
int scanRange = 1 + (int)owner.PortalHeight; // 命中格两侧各自的最大扫描格数
float cellStride = CalculateCellStride(tilemap, tangent); // 由局部切线和 cellSize 求世界步长
Vector2 samplePoint = hit.point + tangent * (direction * offset * cellStride);
Vector2 probeOrigin = samplePoint + normal * 0.05f;
// 从 probeOrigin 沿 -normal 射 0.1，取排除玩家与 foreign gate 后的最近命中。
```

每个被接受的格子必须属于同一 Tilemap，法线点积至少 0.999，命中点相对原命中面的法向距离不超过 0.001，与上一有效格相邻，并且本身有放门资格且未被另一门开洞。失败会中断当前方向，不能跳过无效格拼接更远的墙。

最终长度不是“格子数乘格宽”，而是命中直线与每个有效格四条世界空间边求交后得到的实际投影区间。总长达到 PortalHeight 才把门中心 Clamp 到合法范围；切线居中完成后，才加 `Max(0, placementSurfaceOffset)` 的法向离墙距离并保留原门世界 Z。

## 朝向和失败语义属于主流程

```csharp
float placementModeAngleN = 30f; // 双模式阈值，运行时 Clamp 到 0~90°
// 模式一处理偏竖直墙，按命中法线 X 符号选 Facing。
// 模式二处理地面/天花板，先按玩家相对最终门中心的切线位置选边。
// 若另一门激活且也是模式二，再用双门互斥覆盖玩家方位结果。
// 两种模式最后都通过旋转保证世界 OpeningDirection 等于命中法线。
```

TryPlace 的 group 缺失、零法线、资格失败或连续面长度不足都直接返回 false，不改 Transform、动画或地形。同色重放多一层 CheckSurfaceBeforeClosing：只有预检通过或确认需要关闭同色旧门时，PortalPair 才关闭旧门；普通长度不足不会先毁掉旧门。异色命中不关闭或移动任何门。

修改主流程、预检和角度分支时读 [放门主流程与朝向](01-flow-and-facing.md)。修改取格、短射线、五项过滤、实际交集或 Clamp 时读 [连续表面检测](02-continuous-surface.md)。两篇必须一起核对：位置修正完成后才能决定朝向，连续面算法本身不负责关旧门或发射子弹。

上一篇：[快照相机](../02-portal/04-snapshot-camera.md) · 下一篇：[放门主流程与朝向](01-flow-and-facing.md)
