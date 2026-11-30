---
name: parameter-index
description: 按类检索核心参数字段、代码默认值、视觉常量和 Level01 场景覆盖值。
when_to_use: 修改手感或门参数、比较 Inspector 覆盖值、定位字段声明时使用。
source: Assets/Scripts 与 Level01.unity @ 71bdb0e
---

# 参数索引

这份索引用来查字段名和默认值，不重复解释完整算法。代码默认值不等于场景实际值：Unity 会优先使用已序列化的 Inspector 数据。下列声明省略了 Inspector 特性，但原稿收录的开放参数都已中文化；精确行为仍应点入源码确认。

## PlayerController2D

玩家外壳集中保存移动、跳跃、接触和回正配置，避免两套动作系统各自持有不同手感参数。源码：[PlayerController2D.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/PlayerController2D.cs)。

```csharp
// 水平移动与空中权限
float moveSpeed = 9f;
float groundAcceleration = 100f;
float groundDeceleration = 100f;
float airAcceleration = 65f;
float physicsHorizontalDeceleration = 12f;
float inputSpeedLimit = 24f;             // 只限制 AD 继续增速
float airControlFullTime = 0.3f;
float jumpAirControlEndTime = 0.8f;
bool invertHorizontalInput = false;

// 跳跃与重力
float jumpHeight = 6.2f;
float playerHeight = 1.5f;
float coyoteTime = 0.1f;
float jumpBufferTime = 0.12f;
float variableJumpTime = 0.2f;
float riseGravityMultiplier = 0.85f;
float jumpHorizontalBoost = 4f;
float apexVelocityThreshold = 8.5f;
float apexGravityMultiplier = 0.5f;
float maxFallSpeed = 24f;

// 墙面
float wallCheckDistance = 0.12f;
float wallJumpHeight = 4.8f;
float wallSlideStartSpeed = 4f;
float wallSlideTime = 1.2f;
float highSpeedWallBrakeAcceleration = 380f;
float wallJumpForceTime = 0.24f;

// 地墙检测与接触纠正
LayerMask groundMask = 1 << 6;
LayerMask portalContactMask = 1 << 8;
float groundCheckDistance = 0.15f;
float maxStepUpHeight = 0.2f;             // 允许 0~0.2
float headCorrectionMaxDistance = 0.24f;  // 允许 0~0.36

// 重生、中心点和显示回正
float fallLimitY = -12f;
float centerPointRadius = 0.08f;
Transform visualRoot = null;               // 留空时自动创建
float portalRealignSpeed = 80f;
AnimationCurve portalRealignCurve = AnimationCurve.EaseInOut(0, 0, 1, 1);
float portalRealignFallSpeedForMaxBoost = 12f;
float portalRealignMaxFallSpeedMultiplier = 3f;
float portalRealignGroundedSpeedMultiplier = 6f;
float highSpeedContactRetentionTime = 0.1f;
float wallSlideReleaseFadeTime = 0.3f;
```

## PlayerControlManager 与相机

总控持有玩家和门对引用、同色冷却；相机控制器持有投影镜像与跟随传送开关。持续跟随的参数则归 CameraFollow2D。

```csharp
// PlayerControlManager
PlayerController2D player = null;
PortalPair portalPair = null;
float sameColorShotCooldown = 0.5f;

// CameraController2D，PlayerControlManager 的基类
bool mirrorHorizontally = false;
bool followPlayerTeleport = true;

// CameraFollow2D
Transform target = null;
Vector2 offset = new Vector2(0f, 1.2f);
float smoothTime = 0.12f;
float rotationSmoothTime = 0.15f;
float realignRotationSmoothTime = 0.25f;
bool useLookAhead = true;
float lookAheadDistance = 1.5f;
float lookAheadSpeedReference = 7f;
float lookAheadSmoothTime = 0.4f;
```

源码：[PlayerControlManager.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/PlayerControlManager.cs)、[CameraController2D.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/CameraController2D.cs)、[CameraFollow2D.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/CameraFollow2D.cs)。

## PortalPair

PortalPair 是门级参数的唯一配置中心。显示组从这里接收尺寸，不在每扇门重复维护一套默认。

```csharp
// 玩家与传送
Transform player = null;
float playerEyeOffset = 0.4f;
PlayerControlManager playerControl = null;
float teleportCooldown = 0.25f;
bool preserveVelocity = true;

// 碰撞箱与出口
float gateThickness = 0.05f;
float gateContactOffset = 0.04f;
float exitMargin = 0.03f;

// 门洞和捕获画面
float maskTopOffset = 1.5f;
float maskBottomOffset = -1.5f;
bool useDynamicSize = false;
Vector2 cameraSizeMultiplier = new Vector2(1.2f, 2f);
float captureWidth = 50f;
float captureHeight = 50f;

// 透明仲裁
float approachNormalWeight = 1f;
float approachTangentWeight = 1f;
float approachBackPenalty = 10f;

// 射击与放门
float placementSurfaceOffset = 0.1f;
float placementModeAngleN = 30f;
float placementMissDistanceFallback = 50f;

// 异色命中条纹噪音闪光
float oppositeHitFlashDuration = 0.18f;
float oppositeHitFlashStrength = 0.16f;
float oppositeHitFlashBrightness = 0.12f;
float oppositeHitNoiseScale = 7f;
float oppositeHitNoiseSpeed = 1.8f;
float oppositeHitStripeScale = 28f;
float oppositeHitStripeSpeed = 4f;

// 地形开洞
bool carveTerrain = true;
float carveWidth = 0.5f;
float carveFrontMargin = 0.1f;
float carveTopMargin = 0.12f;
```

源码：[PortalPair.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/PortalPair.cs)。

## CaptureDisplayGroup

```csharp
CaptureGroupSide side = CaptureGroupSide.A;
CaptureDisplayGroup partner = null;
RegionSnapshotCamera capture = null;
SpriteRenderer output = null;
Transform viewCenter = null;
GameObject viewObject = null;
float centerGapPixels = 1f;
float otherViewFadeDistance = 3f;

SpriteRenderer hintRenderer = null;
ParticleSystem hintParticles = null;
float hintBeamLength = 0.45f;
float hintExtraHeight = 0.3f;
float hintCoreWidth = 0.18f;
float hintFlowSpeed = 2.5f;
float hintEndWidth = 0.12f;
float hintAlpha = 0.5f;
[System.NonSerialized] float hintBreathFrequency = 0.5f;
float hintNoiseStrength = 0.05f;
float hintNoiseScale = 7f;
float hintNoiseSpeed = 0.9f;
float hintBackOffset = 0.1f;
float openDuration = 0.6f; // 字段属于 CaptureDisplayGroup，不是 PortalPair
```

源码：[CaptureDisplayGroup.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/CaptureDisplayGroup.cs)。

## RegionSnapshotCamera

```csharp
float captureInterval = 0f;  // 0 表示每个 LateUpdate 捕获
float pixelsPerUnit = 40f;   // 输出 PPU
int maxTextureSize = 2048;   // 当前声明确认为 2048；原稿“系统限制”已过时
```

相机保持 disabled，由 Capture 手动 `Render`；Portal View 直接采 RenderTexture。源码：[RegionSnapshotCamera.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/RegionSnapshotCamera.cs)。

## 子弹系统与视觉常量

```csharp
// PortalProjectileSystem
PortalProjectile projectilePrefab = null;
float projectileSpeed = 95f;
int prewarmCount = 8;
int maxIdleCapacity = 64;

// PortalProjectile
float sineWidth = 0.02f;
float secondSineWidth = 0.05f;
float waveVisibleStartDistance = 1f;
float waveFullColorDistance = 3f; // 1~3 单位完成透明到目标提亮色的渐变
```

原稿把短寿命悬浮粒子颜色记为“固定白色”；当前 `PortalProjectile.Launch` 会按目标门颜色计算提亮色并设置 `trailParticles`，所以固定白色仅是历史方案。详见 [PortalProjectileSystem.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/PortalProjectileSystem.cs) 与 [PortalProjectile.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/PortalProjectile.cs)。

## PortalTerrainCarver

开洞参数由 PortalPair 下发，不在 TerrainCarver 另建一套业务默认。需要查 `carveTerrain`、`carveWidth`、`carveFrontMargin`、`carveTopMargin` 时回到 PortalPair 声明。

## Level01 当前覆盖值

下面这些值来自主场景，不是修改 C# 默认值就能覆盖的。`openDuration` 的字段归属和代码默认已按当前源码修正。

```csharp
// PortalPair
bool useDynamicSize = true;                        // 默认 false
Vector2 cameraSizeMultiplier = new Vector2(1.2f, 2.2f); // 默认 (1.2, 2)
float captureWidth = 50f;
float captureHeight = 35f;                         // 默认 50；静态备用为 50 × 35
float carveWidth = 0.8f;                           // 默认 0.5
float maskTopOffset = 2f;                          // 默认 1.5
float maskBottomOffset = -2f;                      // 默认 -1.5，PortalHeight = 4

// CaptureDisplayGroup
float openDuration = 0.6f; // 场景记录 0.6；当前代码默认也为 0.6
```

改参数前先决定是修改新实例的代码默认，还是修改 Level01 的序列化值；需要代码强制统一时才使用 `[NonSerialized]`，不要把它当成普通调参手段。

上一篇：[硬约束清单](01-constraints.md) · 下一篇：[术语表](03-glossary.md)
