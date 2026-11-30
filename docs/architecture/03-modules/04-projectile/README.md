---
name: projectile-system
description: 子弹系统的模块边界、共享对象池、视觉组成，以及放门结果与子弹视觉的解耦契约。
when_to_use: 修改射击视觉、对象池、红蓝颜色、撞墙粒子或放门与子弹的调用关系时使用。
source: main @ 71bdb0e
---

# 子弹系统

子弹系统负责把一次射击表现得清楚，不负责等子弹撞上墙以后再决定放不放门。真正的射线检测、表面检查和门生成已经在 `PortalPair.TryPlacePortal` 的调用当帧完成；飞行、拖尾、残留和撞墙粒子是随后独立播放的视觉路径。

## 两个类的分工

`PortalProjectileSystem` 挂在 Portal Pair 节点上，管理预制体、红蓝发射请求和 A/B 共用池。它决定每次 Launch 的颜色与速度，记录活动实例，并在实例完成或组件停用时归还对象池。

源码：[PortalProjectileSystem.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/PortalProjectileSystem.cs)

`PortalProjectile` 是单个池化实例。它沿直线匀速移动到提前计算的撞墙点，维护两条世界空间正弦 LineRenderer，播撒短寿命悬浮粒子与长寿命随机残留粒子，并在允许时播放撞墙粒子和执行到达回调。它不绘制额外弹体，也不提交放门结果。

源码：[PortalProjectile.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/PortalProjectile.cs)

## 放门与视觉必须解耦

`PortalPair.TryPlacePortal` 的返回值只表示门是否成功生成。有效射击未命中时也会向最大射程终点发一颗无撞墙粒子的子弹并返回 false；有命中时，无论本次放置是否成功，都会在放置尝试后独立 Launch。预制体缺失、系统停用或子弹飞行失败都不会改写已经得到的 `placed`。

```csharp
// PortalPair.TryPlacePortal 的顺序表达
bool placed = false;
// 当帧完成命中检测、表面检查与 TryPlace，不等待子弹抵达
_projectileSystem?.Launch(side, origin, originalHit.point, true, oppositeHitFlash);
return placed; // 返回值只来自放门逻辑，与视觉是否可用无关
```

这意味着“放门失败不能跳过子弹”和“子弹缺失不能改变放门返回值”是双向约束。无效颜色、空玩家、零方向等在进入射击流程前就被拒绝的提前返回，不属于一次已经成立的视觉射击。

源码：[PortalPair.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/PortalPair.cs)

## 一次 Launch 携带完整的单次视觉状态

系统层接收的是射击语义，实例层接收的是已经解析好的颜色和终点。两层签名不要混用；尤其是 `endPoint` 为真实射线终点，实例内部还会计算提前的 `ImpactPoint`。

```csharp
// PortalProjectileSystem：决定 A/B 颜色并下发速度
void Launch(CaptureGroupSide side, Vector2 origin, Vector2 endPoint,
    bool emitImpactOnArrival, Action impact = null);

// PortalProjectile：重置旧视觉后开始本次独立飞行
void Launch(Vector2 origin, Vector2 endPoint, Color color,
    bool emitImpactOnArrival, Action impact = null);

public Vector2 StartPoint { get; }
public Vector2 EndPoint { get; }    // 原始线段终点
public Vector2 ImpactPoint { get; } // 提前后的实际飞行与撞墙粒子位置
public bool IsFlying { get; }
public bool HasArrived { get; }
```

到达只停止新发射并触发允许的撞墙表现，不会立刻隐藏对象。三套粒子都结束寿命后，实例才通知系统归还；OnDisable 则可以立即归还全部活动视觉。这些生命周期都不回写门是否存在。

## 共用池和核心参数

A 蓝与 B 红共用同一个 `ObjectPool<PortalProjectile>`，不按颜色拆成两份。颜色在每次 Launch 时完整覆盖，归还时清理轨迹、粒子和回调，因此同帧红蓝、同侧连射和跨色复用不能互相污染。

```csharp
public float projectileSpeed = 95f; // 世界单位/秒，Launch 时下发给实例
public int prewarmCount = 8;        // Awake 预热 8 个闲置实例
public int maxIdleCapacity = 64;    // 只限制闲置保留数，不限制活动子弹数

public int ActiveProjectileCount { get; } // 当前仍在活动的实例
public int IdleProjectileCount { get; }   // 池中尚未取用的闲置实例
```

默认预热 8 个，是因为同帧可能红蓝各发一颗，同色 `0.5s` 冷却期间仍可能有前次视觉在飞，预留实例可以避免频繁 Instantiate。闲置池最多保留 64 个，超出部分才销毁；它不是一次射击或全场活动视觉的数量上限。

## 视觉由线和三层粒子组成

两条正弦线共用采样历史，但拥有相反方向的相位滚动、各自点寿命和各自线宽。类声明中的线宽分别为 `0.02` 与 `0.05`，不要把线宽和 `waveAmplitude` 的摆动幅度混为一谈。

粒子分为短寿命悬浮粒子、长寿命随机残留粒子和撞墙重力大粒子。既有设计要求短寿命悬浮粒子固定白色，后两者跟随目标色；撞墙粒子采用定向锥形、地图与门碰撞、随粒子年龄衰减的弹性，并在线段终点前提前触发。当前基线对短粒子出生色的实现与“固定白色”存在差异，视觉篇明确标出，修改前不要忽略。

异色门命中闪光通过 `impact` 回调延迟到撞墙粒子播放的同一刻，而不是玩家按下鼠标、射线刚命中的当帧。它属于到达表现，不会反过来参与当帧放门决策。

要改池容量、创建归还和颜色下发，读 [对象池](01-pool.md)；要改双正弦公式、粒子参数、生命周期或撞墙回调，读 [视觉与粒子](02-visual-particles.md)。

上一篇：[连续表面检测](../03-placement/02-continuous-surface.md) · 下一篇：[对象池](01-pool.md)
