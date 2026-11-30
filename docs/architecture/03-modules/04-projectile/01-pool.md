---
name: portal-projectile-pool
description: PortalProjectileSystem 的 A/B 共用对象池、预热、发射、活动实例记录和完整归还生命周期。
when_to_use: 修改子弹预制体、池容量、发射速度、颜色下发、实例复用或组件清理时使用。
source: Assets/Scripts/PortalProjectileSystem.cs @ 71bdb0e
---

# 对象池 PortalProjectileSystem

PortalProjectileSystem 只管理视觉实例，不拥有放门结果。它使用一个池服务 A/B 两种颜色，避免拆池后重复预热和容量翻倍；复用安全依靠每次 Launch 完整设置颜色与运动状态，以及归还时清掉旧轨迹、粒子和回调。

源码：[PortalProjectileSystem.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/PortalProjectileSystem.cs)

```csharp
[DisallowMultipleComponent]
public sealed class PortalProjectileSystem : MonoBehaviour

public PortalProjectile projectilePrefab = null; // 留空只跳过视觉，不影响放门
public float projectileSpeed = 95f;              // 世界单位/秒，最小有效值 0.01
public int prewarmCount = 8;                     // 允许 0，表示不预热
public int maxIdleCapacity = 64;                 // 闲置保留上限，活动实例不受限

readonly List<PortalProjectile> _activeProjectiles = new();
ObjectPool<PortalProjectile> _pool;              // A/B 唯一共用池
```

组件与 PortalPair 同挂在 Portal Pair 节点。Awake 调用 EnsurePool；预制体为空时直接返回，因此没有子弹资源不会让放门调用报错或改变布尔返回值。

## 池配置与预热

`defaultCapacity` 只是 Unity 池内部初始容量，真正的实例预热由后面的 Get、Release 两轮循环完成。默认情况下先取得 8 个实例，再全部归还，池里便留下 8 个闲置对象；预热数会被钳制到 `0..maxIdle`。

```csharp
void EnsurePool()
{
    if (_pool != null || projectilePrefab == null) return;
    int maxIdle = Mathf.Max(1, maxIdleCapacity);
    _pool = new ObjectPool<PortalProjectile>(
        CreateProjectile,                                  // 需要新实例时创建
        projectile => projectile.gameObject.SetActive(true), // Get 时激活
        ReleaseToPool,                                     // Release 时重置并停用
        DestroyProjectile,                                 // 池满或 Clear 时销毁
        collectionCheck: true,                             // 开发期检查重复归还
        defaultCapacity: Mathf.Max(1, prewarmCount),
        maxSize: maxIdle);

    int count = Mathf.Clamp(prewarmCount, 0, maxIdle);
    var prewarmed = new PortalProjectile[count];
    for (int i = 0; i < count; i++) prewarmed[i] = _pool.Get();
    for (int i = 0; i < count; i++) _pool.Release(prewarmed[i]);
}
```

CreateProjectile 把预制体实例化为本组件子节点，调用 `Configure(ReleaseProjectile)` 登记完成回调，然后先 SetActive(false) 再交给池。对象之后被 Get 时才激活，Launch 会重新初始化它。

64 是闲置内存上限，不是射速或活动数量限制。活动子弹很多时池仍可继续创建；它们归还后，超过闲置上限的实例才由 DestroyProjectile 销毁。预热 8 给同帧双色、同侧连射和飞行中再次射击留出余量，但不要把这个经验容量写成逻辑限制。

## 每次 Launch 都完整覆盖状态

系统停用、预制体为空或池仍无法建立时，Launch 静默返回。正常路径先 Get 并加入活动列表，再下发速度、A/B 颜色和单次到达参数；不会根据池里上一次是什么颜色做任何分支。

```csharp
public void Launch(CaptureGroupSide side, Vector2 origin, Vector2 endPoint,
    bool emitImpactOnArrival, Action impact = null)
{
    if (!isActiveAndEnabled || projectilePrefab == null) return;
    EnsurePool();
    if (_pool == null) return;
    PortalProjectile projectile = _pool.Get();
    _activeProjectiles.Add(projectile);
    projectile.speed = Mathf.Max(0.01f, projectileSpeed); // 默认 95
    Color color = side == CaptureGroupSide.A
        ? CaptureDisplayGroup.HintBlue  // A 蓝，与门光带一致
        : CaptureDisplayGroup.HintRed;  // B 红，与门光带一致
    projectile.Launch(origin, endPoint, color, emitImpactOnArrival, impact);
}
```

`origin` 通常来自玩家 Center Point，`endPoint` 是射线命中点或未命中时计算的最大射程点。`emitImpactOnArrival` 只由射线是否命中决定；`impact` 用于异色门命中的到达闪光等视觉回调，不参与放门提交。

A/B 共用池的硬约束是“同池、每次覆盖、归还清理”。同帧红蓝、同侧连射、跨色复用都必须互不污染，不能为了少维护一个字段而保留上次的 `_impact`、拖尾采样或粒子。

## 活动记录与归还

单个实例完成全部视觉寿命后，通过 Configure 登记的回调回到 ReleaseProjectile。只有它仍在 `_activeProjectiles` 中才会继续归还；Remove 失败直接返回，避免外部重复完成造成二次 Release。

```csharp
void ReleaseProjectile(PortalProjectile projectile)
{
    if (projectile == null || _pool == null) return;
    if (!_activeProjectiles.Remove(projectile)) return;
    _pool.Release(projectile); // 池满时由 ObjectPool 调 DestroyProjectile
}

static void ReleaseToPool(PortalProjectile projectile)
{
    projectile.ResetForPool();               // 清回调、曲线和三套粒子
    projectile.gameObject.SetActive(false);  // 最后进入闲置状态
}
```

OnDisable 调用 ReleaseAllProjectiles，把活动列表复制成数组后逐个归还，再清空列表，避免遍历中被回调修改。它只清理当前活动视觉，不恢复旧射击。OnDestroy 再做一次全部归还，随后 `_pool.Clear()` 销毁闲置实例并把 `_pool` 置空。

```csharp
void Awake() => EnsurePool();
void OnDisable() => ReleaseAllProjectiles();
void OnDestroy()
{
    ReleaseAllProjectiles();
    if (_pool == null) return;
    _pool.Clear();
    _pool = null;
}

public int ActiveProjectileCount => _activeProjectiles.Count;
public int IdleProjectileCount => _pool != null ? _pool.CountInactive : 0;
```

## 与放门返回值的边界

PortalPair 当帧独立完成放置尝试，再调用这里的 Launch；未命中也会调用 Launch，只是不播放撞墙粒子。这里的任何提前 return 都不能回写 `placed`，放门失败也不能成为跳过已成立射击视觉的理由。

源码：[PortalPair.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/PortalPair.cs)

上一篇：[子弹系统导航](README.md) · 下一篇：[视觉与粒子](02-visual-particles.md)
