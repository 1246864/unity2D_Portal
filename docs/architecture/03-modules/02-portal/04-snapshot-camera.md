---
name: region-snapshot-camera
description: RegionSnapshotCamera 的尺寸求解、GPU 常驻纹理、显式渲染时序和资源生命周期。
when_to_use: 修改捕获分辨率、动态视野、捕获频率、RenderTexture 或 Portal Camera 渲染路径时使用。
source: Assets/Scripts/RegionSnapshotCamera.cs、PortalPair.cs、CaptureDisplayGroup.cs @ 71bdb0e
---

# 快照相机 RegionSnapshotCamera

RegionSnapshotCamera 把一台专用正交相机的画面交给 SpriteRenderer，但它不是把屏幕复制成普通 Texture2D。RenderTexture 才是真正的像素来源，Texture2D 和 Sprite 只提供全尺寸网格、枢轴与世界尺寸。输出与捕获区域保持一比一，CaptureDisplayGroup 再通过 UV 选择半屏，因此换半屏不需要把 GPU 图像读回来。

源码：[RegionSnapshotCamera.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/RegionSnapshotCamera.cs)。尺寸所有者和刷新调度见 [PortalPair.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/PortalPair.cs)。

## 参数只有一个配置入口

```csharp
Camera sourceCamera;                       // 动态模式读取主相机；PortalPair 也用它解析总控
Camera captureCamera;                      // 真正渲染的正交相机
SpriteRenderer output;                     // 由 CaptureDisplayGroup 交叉绑定

bool useDynamicSize = false;               // 以下四项由 PortalPair 下发并 HideInInspector
Vector2 cameraSizeMultiplier = new Vector2(1.2f, 2f);
float captureWidth = 50f;
float captureHeight = 50f;

float pixelsPerUnit = 40f;                 // 目标世界像素密度
int maxTextureSize = 2048;                 // 单轴纹理上限，运行时至少按 16 处理
float captureInterval = 0f;                // 0 表示每个 LateUpdate 捕获

// 场景拓扑记录的 Level01 动态覆盖为 useDynamicSize=true、倍率=(1.2,2.2)。
// 声明默认值与场景覆盖必须分开看，不要拿一个覆盖值修改另一处默认配置。
```

PortalPair 在 Awake、Start 和每次 Update 都调用 PushViewSettingsToGroups，把尺寸和非负下限后的倍率发给 A/B。RegionSnapshotCamera 不在 Inspector 暴露重复尺寸字段；修改捕获视野时应改 PortalPair，而不是分别改两台相机。

## 世界尺寸和纹理尺寸分开求

```csharp
if (useDynamicSize && sourceCamera != null)
{
    float cameraHeight = 2f * sourceCamera.orthographicSize;
    float aspect = sourceCamera.aspect > 0f ? sourceCamera.aspect : 16f / 9f;
    float cameraWidth = cameraHeight * aspect;
    worldWidth = cameraWidth * Max(0.01f, cameraSizeMultiplier.x);
    worldHeight = cameraHeight * Max(0.01f, cameraSizeMultiplier.y);
}
else
{
    worldWidth = Max(0.01f, captureWidth);  // 动态模式缺少 sourceCamera 也回退到这里
    worldHeight = Max(0.01f, captureHeight);// 缺引用只警告一次
}

captureCamera.orthographicSize = worldHeight * 0.5f;
captureCamera.aspect = worldWidth / worldHeight;

int desiredWidth = RoundToInt(worldWidth * pixelsPerUnit);
int desiredHeight = RoundToInt(worldHeight * pixelsPerUnit);
float resolutionScale = Min(1f,
    maxTextureSize / (float)desiredWidth,
    maxTextureSize / (float)desiredHeight); // 两轴共用缩放，保持世界宽高比
float actualPixelsPerUnit = pixelsPerUnit * resolutionScale;
```

默认静态 `50×50`、PPU 40 对应目标 `2000×2000`。超过 maxTextureSize 时会警告并按统一比例降低实际 PPU，再把两轴至少限制到 16 像素；不是分别截断宽和高而拉歪画面。尺寸、世界宽高或像素密度变化才重建资源，固定尺寸不会每帧分配新纹理。

## 像素始终常驻 GPU

```csharp
bool EnsureResources()
{
    // 先求世界尺寸、实际 PPU 和受限纹理尺寸。
    _renderTexture = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
    _renderTexture.Create();
    captureCamera.targetTexture = _renderTexture;

    _texture = new Texture2D(width, height, TextureFormat.RGB24, false);
    // 名称 Region Snapshot Geometry：只承载网格，不写捕获像素。
    _sprite = Sprite.Create(_texture, new Rect(0, 0, width, height),
        new Vector2(0.5f, 0.5f), actualPixelsPerUnit);
    output.sprite = _sprite;
    SetOutputCapture(_renderTexture, uvTransform, uvClip); // _MainTex 直接指向 RT
    return true;
}

void Capture()
{
    captureCamera.Render(); // 唯一渲染提交点；没有 ReadPixels/Texture2D.Apply
}
```

禁止用 ReadPixels 把 RenderTexture 拉到 CPU，再用 Texture2D.Apply 推回 GPU。两次同步会破坏每帧双相机捕获的性能，而且当前半屏只需要 UV 参数，不存在必须回读像素的理由。MaterialPropertyBlock 共用 `_MainTex`、`_CaptureUvTransform`、`_CaptureUvClip`，避免为换半屏复制整张纹理。

## 显式渲染，不走 URP 自动双调度

```csharp
void OnEnable()
{
    _renderingAvailable = SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null;
    captureCamera.enabled = false;          // 禁止 URP 自动再渲染一次
    if (_renderTexture != null) captureCamera.targetTexture = _renderTexture;
}

void Start()
{
    if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
    {
        enabled = false; return; // 无头模式避免 Render 永久阻塞
    }
    if (!EnsureResources()) return;
    captureCamera.targetTexture = _renderTexture;
    captureCamera.enabled = false;
    if (_captureActive) Capture();
}

void LateUpdate()
{
    if (!_captureActive) return;
    if (output == null || !output.enabled || !output.gameObject.activeInHierarchy) return;
    if (!EnsureResources()) return;
    if (captureInterval <= 0f) Capture();   // 默认每帧一次
    else TickTimerAndCaptureWhenDue();      // 到间隔后把 timer 重置为 captureInterval
}
```

因此当前实现不存在“enabled=true 导致自动加手动双渲染”的既定路径。持续捕获仍有两台 Portal Camera 的成本，但每次只由 Capture 显式提交一次；输出因门背面逻辑隐藏时，LateUpdate 不做无效渲染。

`CaptureNow()` 也要求 `_captureActive`、组件激活且图形设备可用，并在必要时 EnsureResources。`SetCaptureActive(false)` 只停持续捕获，保留 Sprite 和纹理；重新激活时把计时器清零。PortalPair 只给已连接且激活的门开启捕获。

## 与主相机隔离，与双门刷新协作

动态模式只读 sourceCamera 的 orthographicSize 和 aspect，不写主相机 Transform、视口或投影。同向门可能让主相机投影的 `m00` 取反，但这个镜像不会复制到 captureCamera.projectionMatrix；捕获相机保持普通正交投影。CaptureDisplayGroup 负责从捕获相机 cullingMask 排除输出所在 Snapshot 层，主相机仍渲染该层。

```csharp
void PortalPair.RefreshCaptures()
{
    groupA.capture.CaptureNow();            // 玩家位置或门姿态变化后的新画面
    groupB.capture.CaptureNow();
    groupA.ApplyHalfCrop();                 // 两台相机拍完，再更新双门 UV 与 X
    groupB.ApplyHalfCrop();
}
// 传送与放门只置 _forceCapture，由 PortalPair.LateUpdate 调这里。
```

OnDisable 会让捕获相机保持 disabled 并脱离 targetTexture，但保留纹理以便恢复。OnDestroy 或尺寸重建才释放 RenderTexture、Sprite 和占位 Texture2D；释放前会清掉相机目标，避免留下悬空的渲染目标引用。

上一篇：[成像显示与透明仲裁](03-capture-display.md) · 下一篇：[放门系统导航](../03-placement/README.md)
