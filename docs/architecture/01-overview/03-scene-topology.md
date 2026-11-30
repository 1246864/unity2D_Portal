---
name: scene-topology-execution-order
description: Level01 的对象组成、场景覆盖值、排序层、物理层和 Unity 生命周期调用顺序。
when_to_use: 修改场景接线、渲染层次、初始化顺序、放门或传送时序时使用。
source: Level01.unity 与 Assets/Scripts @ 71bdb0e
---

# 场景拓扑与执行顺序

Level01 把玩家、地形、双门和主相机放在同一场景里，运行时再补齐中心碰撞点、玩家显示节点和地形开洞组件。拓扑看似是普通父子节点，真正重要的是所有权：输入挂在主相机总控上，传送归 PortalPair，门的画面归各自 CaptureDisplayGroup。

场景事实来自 [Level01.unity](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scenes/Level01.unity)，生命周期实现见 [PortalPair.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/PortalPair.cs)、[CaptureDisplayGroup.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/CaptureDisplayGroup.cs) 和 [RegionSnapshotCamera.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/RegionSnapshotCamera.cs)。

## 场景对象与组件

```yaml
Main Camera:
  components: Camera（正交 8）、CameraFollow2D、URP CameraData、AudioListener、PlayerControlManager
Global Light 2D: Light2D（Global）
Level/Grid:
  grid: 1×1
  Terrain:
    components: Tilemap（233 格）、TilemapRenderer（order 0）、TilemapOutline
    physics: Rigidbody2D（Static）、CompositeCollider2D、TilemapCollider2D
    layer: Ground（6）
  Outline: 运行时生成；Tilemap，Default/order 1
Player:
  source: Player 预制体实例
  position: [-9, 0.75]
  components: Rigidbody2D（Dynamic/Continuous/Interpolate）、PolygonCollider2D、PlayerController2D
  layer: Player（7）
  Center Point: 运行时 CircleCollider2D，r = 0.08
  Player Visual: 运行时 SpriteRenderer，负责传送旋转
Portal Pair:
  world: [3, 3]
  components: PortalPair、PortalProjectileSystem、PortalTerrainCarver（运行时）
  Portal A: CaptureDisplayGroup(A)，facing Left
  Portal B: CaptureDisplayGroup(B)，facing Right，旋转 45°
```

A/B 各自具有相同成像结构。Portal Camera 是正交相机，`local z=-10`，正交尺寸由 PortalPair 下发；Portal Capture 挂 RegionSnapshotCamera。Portal Mask 下有 `View Mask Top` 与 `View Mask Bottom`，二者 `scale=(1,-1)`，各带 SpriteMask。

`Portal View Center` 的 `local z=-10`，其下 Portal View 是 SpriteRenderer，位于物理层 `8`，使用本门 Portal A/B 排序层、`order 20`、`VisibleOutsideMask`。静态 Portal Hint 使用 `Portal light band/order 0`，静态 Portal Hint Particles 使用同层 `order 1`。

## 场景覆盖值

```csharp
// 地形 bounds：x = -16..23，y = -4..11，共 233 格。
float mainOrthographicSize = 8f;
Vector3 mainCameraStart = new Vector3(-9f, 1.95f, -10f);
Vector2 portalAPosition = new Vector2(5.78f, 2.04f); // Left / 0°
Vector2 portalBPosition = new Vector2(10.68f, 3.68f); // Right / 45°

float maskTopOffset = 2f;
float maskBottomOffset = -2f;
float PortalHeight = 4f;          // 1.5 + 1.5 = 3 是旧值
float openDuration = 0.6f;        // CaptureDisplayGroup 的开门动画
bool useDynamicSize = true;
Vector2 cameraSizeMultiplier = new Vector2(1.2f, 2.2f);
Vector2 fallbackCaptureSize = new Vector2(50f, 35f);

bool carveTerrain = true;
float carveWidth = 0.8f;
float carveFrontMargin = 0.1f;
float carveTopMargin = 0.12f;
```

`PROJECT.md` 中的 PortalHeight、相机初始位置等可能是历史快照，实际值以 `.unity` 和 Inspector 为准。

## 排序层与遮罩隔离

```yaml
Default: { uniqueID: 0, 用途: 地形、描边、默认对象 }
Portal light band: { uniqueID: 3700759211, 用途: Portal Hint 光带与粒子 }
Portal view: { uniqueID: 4127090001, 用途: 预留，当前未使用 }
Portal A: { uniqueID: 916715397, 用途: A 的 Portal View 与遮罩自定义范围 }
Portal B: { uniqueID: 513430870, 用途: B 的 Portal View 与遮罩自定义范围 }
Player: { uniqueID: 3198412009, 用途: 玩家显示节点 }
```

每扇门的 `SpriteMask.customRange` 指向自己的 Portal A/B 层，因此遮罩只裁本门画面，不会误裁另一门。

## 物理层隔离

```csharp
const int Ground = 6;   // 地形与残余开洞碰撞
const int Player = 7;
const int Snapshot = 8; // 门薄碰撞箱、Portal View

_playerBody.excludeLayers |= 1 << Snapshot; // 玩家与门不做实体物理解算
// PortalPair.FixedUpdate 用扫掠检测穿门，不依赖 OnCollisionEnter2D。
// Portal Camera.cullingMask 排除 Snapshot，主相机仍渲染 Snapshot。
```

## 初始化顺序

下面是顺序契约，不是可独立运行的源码：

```csharp
void Awake()
{
    // PlayerController2D
    CacheBodyAndSprite();
    CreateActionSystemsAndEnterInitialState();
    CreateOrResolveVisualAndDisableRootRenderer();
    ConfigureContinuousCollision();
    CreateCenterPoint();

    // PortalPair，DefaultExecutionOrder = -100，先于普通组件
    CacheGroups(); EnsureGates(); EnsureTerrainCarver();
    PushPlayerToGroups(); PushViewSettingsToGroups();
    ExcludeSnapshotFromPlayerBody();

    // CaptureDisplayGroup
    ResolvePartner(); WireUp(); ResolveViewRig(); EnsureHint();

    // PlayerControlManager 继承 CameraController2D
    RegisterActiveCameraBehavior();
    InitializeInputBaseline();
}

void Start()
{
    // RegionSnapshotCamera：Texture2D/Sprite 只提供网格，像素常驻 RenderTexture。
    EnsureResources();
    captureCamera.enabled = false; // 禁止 URP 自动渲染，后续只手动 Render
    Capture();

    // CaptureDisplayGroup
    RememberInitialViewLocalPosition();
    ExcludeOutputLayerFromCapture();

    // CameraFollow2D
    InitializeRelativeAngle();
}
```

## 每帧与物理步顺序

```csharp
void Update()
{
    PlayerControlManagerCaptureMouseAndKeyboard();
    DispatchPortalPlacementInput(); // 内部进入 PortalPair.TryPlacePortal
    SubmitDeviceInputToPlayer();
    AdvancePlayerVisualRealign();
}

void FixedUpdate()
{
    PlayerTickTimersContactsSystemSelectionAndActions();
    PortalPairSampleMotionAandB();
    SyncGateBodiesAndRefreshTerrainCarver();
    TrySweepingPortals();
    TeleportAtEarliestHitIfAny();
}

void LateUpdate()
{
    RegionSnapshotCameraCapture();
    CaptureDisplayGroupOpenAnimationHalfCropMaskAndHint();
    PortalPairSyncPortalHeightAndForcedRefresh();
    CameraControllerTryApplyPendingTeleport();
    ActiveCameraBehaviorOnTeleported();
    CameraFollow2DPositionRotationAndTeleportMatrix();
    PortalTerrainCarverRecarveWhenPortalMovedOrRotated();
}
```

相机传送请求必须延迟到 LateUpdate 消费，保证玩家已经完成位姿映射，再更新相机；否则普通跟随会覆盖传送结果。

## 两条完整调用链

```csharp
// 左键放 A 门
MouseButtonPressed(0);
TryBeginPortalShot(A);                       // 同色冷却
PortalPair.TryPlacePortal(A, origin, target);
RaycastHit();
PortalPlacementSystem.TryPlace(A, hit, filter);
TryFitContinuousSurface();
ResolveFacingAndRotation();
group.transform.SetPositionAndRotation(...);
NotifyPortalRelocated();
PlayOpenAnimation();
RequestCaptureRefresh();
PortalProjectileSystem.Launch(...);          // 仅视觉，不延迟放门

// 玩家穿过 A 门
PortalPair.TrySweepingPortals();
SegmentIntersectsGate();
TeleportAt();                                // 计算出口位置、角度、速度
PlayerController2D.TeleportWithPortalRotation(...);
CameraController2D.TeleportRelative(...);    // 只登记请求
RequestDoubleCaptureAndHalfCrop();
SetExitCooldown();
// LateUpdate：分解相对矩阵，同向门做镜像，应用相机位姿，
// 再由 CameraFollow2D.OnTeleported 映射跟随速度、前瞻与角速度。
```

上一篇：[技术栈与运行环境](02-tech-stack.md) · 下一篇：[分层架构](../02-architecture/01-layering.md)
