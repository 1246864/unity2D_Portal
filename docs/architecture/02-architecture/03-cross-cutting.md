---
name: cross-cutting-contracts
description: 快照、镜像、冷却、排除层、生命周期、中文 Inspector 与序列化的跨模块规则。
when_to_use: 改动会同时影响玩家、门、相机或渲染，或需要排查状态覆盖时使用。
source: Assets/Scripts 与 Assets/Editor @ 71bdb0e
---

# 横切关注点

横切关注点是没法只交给一个模块的规则。本项目最关键的是门姿态快照、同向门镜像、三类冷却、物理排除层、对象生命周期、参数中文化和 Unity 序列化。它们共同保证“同一帧看到同一世界”，而不是让各模块各算一份。

## 快照是门姿态的唯一真相

门能被推动和旋转，若各模块分别读取 `transform.position`、`transform.rotation`，同一物理步可能出现不一致。PortalPair 因此每个 FixedUpdate 采样一次 `PortalFrameState`，扫掠、动量、相机和开洞都消费这份快照；`Previous` 与 `Current` 用来插值命中时刻。

```csharp
// PortalPair.cs 中的所有权约定
SampleMotion(_motionA, dt);
SampleMotion(_motionB, dt);
// 改门 Transform 后必须立即通知；否则下一步会把瞬移扫成连续运动。
portalPair.NotifyPortalRelocated(group);
```

禁止绕过 PortalPair 改门姿态，也禁止把 FixedUpdate 之外另采的姿态混入本步业务计算。结构定义见 [PortalPair.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/PortalPair.cs#L184-L249)。

## 同向门镜像是一项复合操作

同向门传送需要同时处理玩家精灵 `flipX`、相机投影 `m00`、持久或按住输入反转、相机相对位置、相对旋转、跟随速度、前瞻和相对角速度。PortalPair 只判断同向并调用 `PlayerControlManager.ApplySameFacingPortalTeleport`，不能自己分散修改这些内部状态。

玩家只翻 `SpriteRenderer.flipX`，不改物理根节点的旋转或缩放。相机由 `CameraController2D.TryApplyPendingTeleport` 统一映射：

```csharp
if (mirrorRelative)
{
    relativePosition.x = -relativePosition.x; // 在旧玩家局部系反射相对 X
    relativeRotation = Quaternion.Inverse(relativeRotation);
}
Matrix4x4 mirror = Matrix4x4.Scale(new Vector3(-1, 1, 1));
Matrix4x4 vectorTransform =
    Matrix4x4.Rotate(playerVisual.rotation) * mirror *
    Matrix4x4.Rotate(Quaternion.Inverse(previousPlayerRotation));
```

镜像位置是在旧玩家局部坐标系里反射相对位置 X，不是直接翻世界 X、相机局部 X 或门局部 X。位置和相对旋转在同一个旧玩家局部系处理完，才左乘新玩家世界矩阵。跟随位置速度只用上述矩阵变换一次；当前 CameraFollow2D 在同向镜像时单独取反 `_relativeAngleVelocity`，前瞻偏移及其速度也取反，不能再做第二次局部翻转。早期文档里的 `_cameraAngleVelocity` 是旧称。

玩家回正使用 `_relativeAngle`，先扣除玩家本帧角度增量再平滑回零，不能直接追踪世界角。连续传送时不能在回正首帧硬对齐角度或清零角速度。实现见 [CameraController2D.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/CameraController2D.cs) 和 [CameraFollow2D.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/CameraFollow2D.cs)。

## 三类冷却不能混为一谈

```yaml
同色发射冷却: { 所有者: PlayerControlManager, 默认: 0.5s, 作用: A/B 各自限制发射间隔 }
传送冷却: { 所有者: PortalPair.teleportCooldown, 默认: 0.25s, 作用: 限制本次出口门，入口门豁免 }
撞墙动量缓存: { 所有者: PlayerController2D.highSpeedContactRetentionTime, 默认: 0.1s, 作用: 撞墙后暂存横向动量 }
```

`4072f30` 修复了旧版双门同时受冷却限制的问题。现在冷却只限制本次出口门，另一门仍可进入；冷却期间从另一门成功进入会取消剩余冷却，且不重新计时。`_cooldownEntry` 用来识别豁免门，不要把这个字段名误解成“被禁止的出口”。

同色发射冷却仅由有效射击触发，不论命中、未命中或放置失败；无效方向等未形成射击的请求不占冷却。对应参数设为 `0` 时关闭限制。

## 排除层与出口安全距离

玩家与门若做实体碰撞，门会挡住穿越，碰撞响应还可能清掉出口速度。因此双方加入层黑名单，穿门完全由 PortalPair.FixedUpdate 扫掠检测完成，不依赖 `OnCollisionEnter2D`。

```csharp
_playerBody.excludeLayers |= 1 << SnapshotLayer;
_gateCollider.excludeLayers |= 1 << PlayerLayer;

float safeExitOffset = Mathf.Max(0f,
    -gateContactOffset + gateThickness * 0.5f + centerPointRadius + exitMargin);
// 若目标点的 Opening 分量不足，就把玩家推到出口外表面之外。
// 原稿简式：front = gateThickness/2 + centerPointRadius + exitMargin。
```

这样玩家不会落在出口碰撞箱内，冷却期间也不会因一次实体接触丢失整份刚体速度。

## 生命周期都有明确所有者

门由“未激活、放门、开门动画、运行、关闭”组成生命周期；同色重放或手动关闭会触发相应收尾。每次重定位都必须失效快照，并按需重切地形，不能留下上一位姿。

```csharp
// 子弹由 PortalProjectileSystem 所有
_pool.Get();
projectile.Launch(...);       // 飞行，命中或到期结束
ReleaseToPool(projectile);    // 超过 maxIdle 的闲置实例由池销毁

// 相机请求由 CameraController2D 所有
_pendingTeleport = request;   // FixedUpdate 登记
TryApplyPendingTeleport(...); // LateUpdate 消费并清除
// 玩家或相机失效时也直接清除，不保留到错误帧。
```

## 中文 Inspector 不是 Tooltip

Unity 2022.3 原生 `InspectorNameAttribute` 只支持枚举值，普通字段的中文名由自定义 `InspectorNameDrawer` 渲染。Tooltip 只是悬停提示，不能拿来代替字段标题。

```csharp
[InspectorName("玩家水平目标速度")]
[Tooltip("方向输入的横向目标速度……")]
[Min(0f)] public float moveSpeed = 9f;
```

所有开放到 Inspector 的参数都必须添加中文 `InspectorName`。实现位于 [PlayerController2DEditor.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Editor/PlayerController2DEditor.cs)。

## 序列化会保留旧值

Unity 已序列化组件会继续使用 Inspector 中的旧值，只改 C# 默认值不一定会影响现有场景。需要由代码统一控制的参数应标记 `[NonSerialized]`，并同步修改着色器默认值：

```csharp
[System.NonSerialized]
[InspectorName("光带呼吸频率")]
public float hintBreathFrequency = 0.5f;
```

`CaptureDisplayGroup.hintBreathFrequency` 就是这一规则的实例。完整不可破坏条款见附录硬约束；本篇解释原因，不替代那里的逐项契约。

上一篇：[数据流](02-data-flow.md) · 下一篇：[玩家系统导航](../03-modules/01-player/README.md)
