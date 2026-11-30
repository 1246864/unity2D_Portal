---
name: portal-projectile-visual-particles
description: PortalProjectile 的双正弦拖尾、三类粒子、提前撞墙点、到达回调和池化完成条件。
when_to_use: 修改子弹飞行视觉、线宽与相位、粒子颜色和寿命、撞墙提前量或异色命中闪光时机时使用。
source: Assets/Scripts/PortalProjectile.cs @ 71bdb0e
---

# 子弹视觉与粒子 PortalProjectile

PortalProjectile 是纯粹的池化视觉实例。它不绘制单独弹体，也不决定何时放门；头部沿起点到提前撞墙点做匀速直线运动，双正弦线和世界空间粒子负责留下能量轨迹。

源码：[PortalProjectile.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/PortalProjectile.cs)

## 双正弦线不是两条实时跟随的曲线

头部每前进 `wavePointSpacing` 就记录一个包含中心、法向、路径距离和出生时间的采样。两条线共享这个历史队列，但分别按自己的点寿命过滤，所以采样点会依次到期，形成随头部移动的拖尾，而不是每帧重建一条从头到尾的固定曲线。

```csharp
public float waveAmplitude = 0.08f;       // 摆动幅度，不是 LineRenderer 线宽
public float waveWavelength = 0.6f;
public float sinePhaseOffset = 0f;        // 角度，计算时转弧度
public float secondSinePhaseOffset = 90f;
public float sineScrollSpeed = 6f;        // 第一条相位向前滚动
public float secondSineScrollSpeed = -6f; // 第二条反向滚动
public float sinePointLifetime = 0.1f;
public float secondSinePointLifetime = 0.2f;
public float sineWidth = 0.02f;           // 第一条线宽
public float secondSineWidth = 0.05f;     // 第二条线宽
public float wavePointSpacing = 0.12f;
public int waveMaxPoints = 512;
```

相位每帧分别累加滚动速度乘 dt。对每个尚未到期且已经过起始显示距离的采样，使用它在发射路径上的固定距离求正弦；头部继续飞时，旧采样中心不会被改写。

```csharp
_sineScrollPhase += sineScrollSpeed * dt;
_secondSineScrollPhase += secondSineScrollSpeed * dt;
float waveNumber = 2f * Mathf.PI / Mathf.Max(0.01f, waveWavelength);
Vector2 normal = new Vector2(-direction.y, direction.x);
Vector3 point = sample.Center + sample.Normal * (waveAmplitude * Mathf.Sin(
    sample.Distance * waveNumber + phaseOffset + scrollPhase)); // 两条线各用自己的相位
```

队列保留到两条线中较长的寿命，并受最大点数限制。单条线当前可见点少于 2 时清空该线；线宽同时写给 startWidth 和 endWidth。A/B 目标色先按 `waveColorBrighten = 0.35` 向白色提亮，线内颜色不变，透明度随路径距离增加。

```csharp
public float waveVisibleStartDistance = 1f; // 此处透明
public float waveFullColorDistance = 3f;    // 此处达到完整不透明
float alpha = Mathf.Clamp01((distance - waveVisibleStartDistance) /
    (waveFullColorDistance - waveVisibleStartDistance));
```

这些数值是类声明默认值。预制体 Inspector 可以覆盖，例如当前 PortalProjectile 预制体就把两条线宽配置为 `0.05` 与 `0.02`，所以调整实际效果时必须同时看实例覆盖值。

## 三层粒子的分工与参数

短寿命粒子沿飞行距离持续播撒，采用世界空间、无重力定向锥形，并在寿命末段淡出。长寿命残留同样按距离播撒，但采用球形的随机方向、更长寿命和随机重力。撞墙粒子只在到达时爆发一次，数量更多，带重力、世界 2D 碰撞和随年龄衰减的反弹。

```csharp
public float trailLifetime = 0.14f;
public float trailSize = 0.035f;
public float trailRateOverDistance = 160f;
public float trailSpeed = 2.6f;
public float trailConeAngle = 14f;
public float trailStartDistance = 3f; // 飞出此距离后才开启短粒子发射

public float residualLifetime = 1.2f;
public float residualSize = 0.05f;
public float residualRateOverDistance = 4f;
public float residualSpeed = 0.35f;
public float residualGravityMin = 0.01f;
public float residualGravityMax = 0.06f;

public float impactLifetime = 0.75f;
public float impactSpeed = 3.5f;
public float impactSize = 0.13f;
public float impactGravity = 1.2f;
public int impactCount = 36;
public float impactConeAngle = 30f;
```

既有架构约束把短寿命悬浮粒子定义为固定白色，不跟随红蓝目标色；长寿命残留与撞墙粒子使用目标色。需要特别注意，当前 `71bdb0e` 实现并未完全满足这条“白色短寿命粒子”约束：Launch 会把短粒子 `startColor` 设置为按 `trailColorBrighten = 0.35` 提亮后的目标色，而淡出模块的 Gradient 本身才是白色。这里保留设计要求，同时明确代码现状，修改颜色时不能把两者混为一谈。

长寿命残留直接接收 Launch 的目标色。短粒子另按 `trailVisibleStartDistance = 1` 到 `trailFullColorDistance = 3` 对存活粒子的 startColor 做距离透明渐变；到达后停止新发射，但已存在的粒子继续完成寿命。

## 撞墙点必须提前，不到墙内爆炸

Launch 不直接飞向线段终点，而是沿射击反方向提前 `impactPreDistance`。默认类值为 `0.1`，同时钳制到整段长度，零长度射击会在 Launch 内立即 Arrive。

```csharp
Vector2 direction = (endPoint - origin).normalized;
float preDistance = Mathf.Min(impactPreDistance, (endPoint - origin).magnitude);
_impactPoint = endPoint - direction * preDistance; // 禁止把爆点贴进墙里
transform.position = Vector3.MoveTowards(transform.position, _impactPoint,
    Mathf.Max(0.01f, speed) * Time.deltaTime);      // speed 由系统下发，默认 95
```

撞墙粒子在 `_impactPoint` 播放，旋转锥形使其沿原射击方向朝墙喷射。碰撞使用 World、Collision2D 和 `impactCollisionMask = (1 << 6) | (1 << 8)`，也就是地形与门检测层。提前量让粒子有可见空间，避免出生在碰撞体内部而立刻被挡住。

反弹不是每次碰撞手动改速度，而是 ParticleSystem collision 的 bounce 曲线：按粒子归一化年龄，从首次系数衰减到后续系数。

```csharp
public float impactBounceFirst = 1f;       // 刚出生时的反弹系数
public float impactBounceRest = 0.05f;     // 衰减后的反弹系数
public float impactBounceDecayTime = 0.15f; // 占粒子寿命的归一化时间
// bounce Curve：0 -> decay 时，从 1 降到 rest / first，之后保持
```

## 到达回调、异色闪光和完成归还

Arrive 只执行一次。它停止短粒子和残留的新发射；只有 `emitImpactOnArrival` 为 true 且 impactParticles 非空时，才把撞墙粒子移到当前位置、对准射击方向、Play，并紧接着执行 `_impact`。异色门的 `PlayOppositeHitFlash` 正是在这里触发，所以不会在射线检测当帧提前闪光。

```csharp
if (_emitImpactOnArrival && impactParticles != null)
{
    impactParticles.Play(true); // 先开始撞墙粒子
    _impact?.Invoke();          // 同一到达时刻执行异色命中闪光等回调
}
```

到达并不等于立即归还。Update 仍继续更新双正弦线和短粒子颜色，直到三套粒子都不再存活，Complete 才通过系统登记的回调归还一次。ResetForPool 会清 `_impact`、完成标记、全部粒子和曲线采样，保证跨色复用不残留旧状态。

放门逻辑始终在 PortalPair.TryPlacePortal 中当帧完成。未命中仍有飞向射程终点、但不发撞墙粒子的视觉；命中后放门失败仍发射；预制体或粒子视觉缺失不改变放门返回值。子弹抵达和 `_impact` 只负责表现，不能成为延迟提交门结果的触发器。

上一篇：[对象池](01-pool.md) · 下一篇：[相机系统](../05-camera/README.md)
