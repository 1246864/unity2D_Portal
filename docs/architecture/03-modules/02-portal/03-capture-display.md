---
name: portal-capture-display
description: CaptureDisplayGroup 的交叉输出、半屏 UV、朝向与动画、单目标透明仲裁及静态提示表现。
when_to_use: 修改 Portal View、半屏选择、门朝向显示、透明度、开门动画或异色命中闪光时使用。
source: Assets/Scripts/CaptureDisplayGroup.cs、PortalPair.cs、PortalProjectile.cs @ 71bdb0e
---

# 成像显示与透明仲裁

CaptureDisplayGroup 是单扇门的显示组，但它不是独立做全部决策的控制器。它负责找到自己的 View 结构、接收交叉捕获画面、选择半屏、更新遮罩与材质；双门选谁透明、什么时候强拍、什么时候同步连接，则由 PortalPair 统一决定。这个边界能避免 A、B 各自算出相互矛盾的视觉状态。

源码：[CaptureDisplayGroup.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/CaptureDisplayGroup.cs)、[PortalPair.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/PortalPair.cs) 和 [PortalProjectile.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/PortalProjectile.cs)。

## 类型、朝向与关键配置

```csharp
public enum CaptureGroupSide { A, B }       // A 门或 B 门
public enum PortalFacing { Left, Right }    // 本地开口分别为 -X、+X
public enum PortalViewHalf { Left, Right }  // Portal View 保留捕获图的哪一半

CaptureGroupSide side = CaptureGroupSide.A;
CaptureDisplayGroup partner;               // 从兄弟节点解析另一侧
RegionSnapshotCamera capture;              // 本组相机，输出到 partner.output
SpriteRenderer output;                     // 本门画面，实际接收 partner.capture
Transform viewCenter;                      // 优先作为 ViewAnchor
GameObject viewObject;                     // output 所在对象
Transform maskTop, maskBottom;             // 上下门洞遮罩

float centerGapPixels = 1f;                // 两半中线各让出的像素，范围 0~16
float otherViewFadeDistance = 3f;          // 作为 source 时传给 target 的最大衰减分
PortalFacing facing = PortalFacing.Right;  // 序列化初值，经 Facing setter 换向
float openDuration = 0.6f;                 // 遮罩开门动画属于各 CaptureDisplayGroup
AnimationCurve openCurve = AnimationCurve.EaseInOut(0, 0, 1, 1);
float connectionRevealDuration = 0.5f;     // 单门纹理到双门捕获的独立渐变
```

FacingSign 在 Left 时为 -1、Right 时为 +1。OpeningDirection 每次都把本地 up 按 `FacingSign * -90°` 旋转，再经门 Transform 转到世界空间并归一化，所以运行时换向和斜门旋转会自动生效，不存在一份容易过期的开口向量缓存。

## 自动解析与交叉连线

Awake 和 Start 都会调用 ResolveViewRig，Start 的再次解析兼容运行时创建或改名。查找名称是 `Portal View Center`、`Portal View`、`Portal Mask`、`View Mask Top`、`View Mask Bottom`；找不到时会退回已有引用或父节点，并给出警告。Inspector 的“重新查找 Portal View 结构”菜单也走同一入口。

```csharp
void Awake()
{
    ResolveViewRig(); EnsureViewMaterial(); CacheOutputBaseX();
    ResolvePartner(); WireUp();
    CachePlayer(); CacheViewAnchors(); EnsureHint();
}

public void WireUp()
{
    if (capture == null || output == null) return;
    if (partner == null || partner.capture == null || partner.output == null)
    {
        capture.output = output;            // 单门也保留网格，显示关闭程序纹理
        return;
    }
    capture.output = partner.output;        // 本组相机画到对方门上
    partner.capture.output = output;        // 对方相机画到本门上
}
```

Start 会从本门 captureCamera.cullingMask 排除 output 所在的 Snapshot 层，避免把 Portal View 再拍进捕获图。主相机不排除 Snapshot 层，所以玩家仍能看到最终画面。交叉的是“捕获来源与输出目标”，不是把两台相机或两个 SpriteRenderer 的所属组交换掉。

## 半屏优先改 UV，不搬像素

完整捕获 Sprite 缓存在 `_fullSprite`，反复换半屏时不会拿已裁剪结果再次裁剪。对项目内 RegionSnapshotCamera，输出仍保留全尺寸网格，Shader 用 `_CaptureUvTransform` 和 `_CaptureUvClip` 只显示一半；外部手动指定 Sprite 时才走创建半屏 Sprite 的兼容路径。

```csharp
bool rightHalf = OutputHalf == PortalViewHalf.Right;
float halfPixels = full.rect.width * 0.5f;
float gapPixels = Mathf.Clamp(centerGapPixels, 0f, halfPixels * 0.5f);
// 默认 centerGapPixels=1，避免两半共用像素列被拼成亮线。

float gapUv = gapPixels / full.rect.width;
float edgeUv = 0.25f + gapUv * 0.5f;
Vector4 uvTransform = new Vector4(1f, 1f, rightHalf ? edgeUv : -edgeUv, 0f);
Vector4 uvClip = new Vector4(edgeUv, 0f, 0.75f - gapUv * 0.5f, 1f);
source.SetOutputCapture(source.CapturedTexture, uvTransform, uvClip);
// RenderTexture 直接交给输出 MaterialPropertyBlock，不创建 CPU 像素副本。

float gapWorld = gapPixels / full.pixelsPerUnit;
float offset = (full.bounds.size.x * 0.25f + gapWorld * 0.5f)
    * (rightHalf ? 1f : -1f);
output.transform.localPosition = _viewBaseLocalPosition + new Vector3(offset, 0, 0);
// 只叠加 X，保留初始 Y/Z；零尺寸 Sprite 不参与摆位。
```

兼容路径的半屏 Rect 宽为 `halfPixels-gapPixels`，右半起点再前进 `halfPixels+gapPixels`。正常 GPU 路径与兼容路径使用同一套世界 X 对齐规则。

OutputHalf 的默认值为 A 右半、B 左半。直接设置本门 OutputHalf 或调用 SetOutputHalf，会强制重建并重新对齐 X；SetPartnerOutputHalf 和它的语义别名 SetPartnerCameraHalf 修改的是 partner 输出，内部走 SetOutputHalfPreservingX。后者在首次裁剪时仍需对齐，已有裁剪后只换纹理、不动对方 X；partner 尚未解析时会缓存待应用半屏。

## 朝向组合、遮罩和画面生命周期

`ApplyFacingStates(A,B)` 根据左右朝向的四种组合，一次性设置双门遮罩缩放、viewCenter 缩放、output.flipX/flipY 和各自 OutputHalf。传送显示镜像依赖这些组合整体一致，不能只改某扇门的 flipX 就当作完成换向。

```csharp
void Update()
{
    CachePlayer(); CacheViewAnchors();
    UpdateViewColor();                 // RGB 冷暖与 alpha 合成
    output.enabled = !IsPlayerBehind;  // 玩家位于开口后方时隐藏本门输出
}

void LateUpdate()
{
    AdvanceOpenAnimation();            // 遮罩偏移 0 到完整门洞
    AdvanceConnectionTransition();     // 单门纹理与双门捕获之间渐变
    AdvanceOppositeHitFlash();         // 异色闪光线性衰减
    ApplyHalfCrop(); UpdateMasks(); UpdateHint();
    ApplyViewMaterialProperties();
}
```

PlayOpenAnimation 总是从 `_openProgress=0` 开始，openDuration 为 0 时立即全开。UpdateMasks 按进度应用 PortalPair 的 maskTopOffset/maskBottomOffset，再让两块遮罩朝向玩家眼睛。连接渐显与遮罩开门是两条独立时间线；传送时 CompleteConnectionReveal 会立即结束渐显，StopOpenAnimation 则把遮罩停在全开位置。

## 透明只能有一个目标

双门同时靠近时，各自独立衰减会在 source 交换处跳变。PortalPair 因此先给两门算朝向感知评分，再选较低分门为 source；source 永远 alpha=1，只有另一扇 target 接收透明度。

```csharp
Vector2 delta = PlayerEye - portal.ViewAnchor.position;
float normal = Dot(delta, portal.OpeningDirection); // 正数在开口正面
float tangent = Dot(delta, portal.transform.up);    // 沿门面方向的偏移

float backPenalty = Mathf.Max(0f, approachBackPenalty);
float normalWeight = Mathf.Max(0f, approachNormalWeight);
float tangentWeight = Mathf.Max(0f, approachTangentWeight);
float normalCost = normal >= 0f ? normal : backPenalty + Mathf.Abs(normal);
float score = normalCost * normalWeight + Mathf.Abs(tangent) * tangentWeight;
// 默认 normalWeight=1、tangentWeight=1、backPenalty=10。
```

自动模式平时选较低分门，只有 `Mathf.Approximately(scoreA,scoreB)` 且已有历史 source 时才保持上一帧，避免中线无意义翻转；手动 SelectedPortal 优先。真正的 alpha 由双门评分共同决定，而不是只看玩家到 source 的纯距离。

```csharp
float maxFade = source.otherViewFadeDistance; // 默认 3
float effectiveFade = Mathf.Min(maxFade, partnerScore);
// score 各组成项均非负；这与源码再对 partnerScore 做 Max(0,...) 等价。
float targetAlpha = maxFade <= 0f ? 1f
    : effectiveFade <= 0.0001f ? 1f          // 同时防止除零
    : Mathf.Clamp01(sourceScore / effectiveFade);
source.SetViewAlpha(1f);
target.SetViewAlpha(targetAlpha);
```

当 target 评分已经小于 maxFade，source 接近交换点时 sourceScore 趋近 partnerScore，targetAlpha 因而在交换前恢复为 1。交换瞬间双门都不透明，不会闪跳。另一门在范围外时退化为固定 maxFade；玩家缺失或双门未连接时双门都恢复 1。RGB 冷暖仍按玩家到本门视觉中心本地 Y 轴的距离计算，`_openProgress` 只在最后乘一次 RGB，不乘 alpha。

## 静态光带、粒子与异色闪光

光带和粒子是场景静态引用，EnsureHint 不 new GameObject。材质参数只由这些字段驱动，呼吸频率标为 NonSerialized，避免场景旧值覆盖代码默认值。

```csharp
float hintBeamLength = 0.45f;       // 光带沿开口方向的长度
float hintExtraHeight = 0.3f;       // 比门洞多出的高度
float hintCoreWidth = 0.18f;        // 核心宽度占长度比例
float hintFlowSpeed = 2.5f;         // 流光速度
float hintEndWidth = 0.12f;         // 端部高亮宽度
float hintAlpha = 0.5f;             // 整体透明度
[System.NonSerialized] float hintBreathFrequency = 0.5f;
float hintNoiseStrength = 0.05f;    // 噪音强度
float hintNoiseScale = 7f;          // 噪音缩放
float hintNoiseSpeed = 0.9f;        // 噪音滚动速度
float hintBackOffset = 0.1f;        // 向门背面的偏移

float hintParticleSpeed = 1.8f;     // 实际 X 速度再乘 FacingSign*0.25
float hintParticleRate = 45f;       // 实际发射率再乘 0.25
float hintParticleLifetime = 1f;    // 实际寿命再乘 1.5
float hintParticleHeightInset = 0.1f; // 发射区域相对门洞的内缩
```

A 蓝、B 红，光带使用 `Hidden/Platformer/PortalHintBeam` 加法表现，排序层统一为 `Portal light band`；光带 order 0、粒子 order 1。粒子的位置、缩放和相对层级仍由场景决定。运行时只用 Shader.Find 获取的 Shader 在 Player 构建中有被剥离的风险，需要加入 Always Included Shaders。

异色命中不会当射线检测帧立即闪光。PortalPair 把目标门的 PlayOppositeHitFlash 作为子弹 impact 回调，子弹到达终点并进入撞墙粒子播放分支时才调用。闪光七个参数全部由 PortalPair 下发，显示组只维护进度，不另存一套配置。

上一篇：[扫掠、动量与冷却](02-sweep-teleport.md) · 下一篇：[快照相机](04-snapshot-camera.md)
