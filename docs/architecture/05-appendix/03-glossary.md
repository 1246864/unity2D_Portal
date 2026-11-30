---
name: project-glossary
description: 玩家、传送门、放门、成像和相机术语的精确定义与默认值入口。
when_to_use: 阅读源码遇到项目缩写、坐标术语或状态名，需要统一语义时使用。
source: main @ 71bdb0e
---

# 术语表

术语按英文首字母排序。每个定义只回答它在项目里指什么；涉及算法时，应继续读对应源码，而不是把名称相近的 Unity 概念直接套进来。

### ActionSystem（动作系统）
PlayerController2D 内部抽象基类，定义 `Enter / Exit / OnTeleport / Tick`。具体实现是 PlayerActionSystem 与 PhysicsActionSystem。

### Apex（顶点）
跳跃弧线的最高点。顶点速度阈值内使用 `apexGravityMultiplier = 0.5` 降低重力，让顶点更“飘”。

### BackDirection（背面方向）
门开口的反方向，即 `-OpeningDirection`，用于地形开洞纵深。

### CaptureDisplayGroup（捕获显示组）
挂在 Portal A/B 上的单门成像显示组，管理快照相机、输出精灵、遮罩和光带。

### CaptureGroupSide（捕获组侧）
标识门颜色的枚举，取值为 `A` 或 `B`。

### CarveRect（开洞矩形）
PortalTerrainCarver 描述门洞覆盖区域的数据，包含起点、方向、长、宽、前向扩展和顶部边距。

### Center Point（中心碰撞点）
玩家根节点下的运行时子节点，含半径 `0.08` 的 CircleCollider2D，用作薄门连续碰撞参考点和出口安全距离半径。

### Continuous（连续碰撞）
`Rigidbody2D.collisionDetectionMode = Continuous`，用于降低高速穿透风险；门穿越另有 PortalPair 扫掠，不只靠它。

### Coyote Time（土狼时间）
离地后仍允许起跳的宽限时间，默认 `0.1s`。

### Decompose2D（二维分解）
把 Matrix4x4 分解为位置、Z 旋转和正缩放，不扩展剪切或负缩放语义。

### DiscontinuousThisStep（本步瞬移）
PortalMotion 的标记，表示本物理步发生非连续位移；此时不跨 Previous/Current 插值。

### ExitMargin（出口额外安全距离）
玩家中心碰撞点越过出口碰撞箱外表面的额外距离，默认 `0.03`。

### Facing（朝向）
门的左右朝向，枚举为 `PortalFacing.Left / Right`。

### FacingSign（朝向符号）
朝右为 `+1`，朝左为 `-1`，参与开口方向和碰撞偏移计算。

### followPlayerTeleport（相机跟随传送）
CameraController2D 字段，默认 `true`。关闭时跳过传送瞬间的相机位姿、投影镜像和持久输入反转。

### GateThickness（门碰撞箱厚度）
薄门 BoxCollider2D 的厚度，默认 `0.05`。门越薄，越需要扫掠而非离散接触来保证检测。

### Hint（光带）
门位置的静态光带提示，由 SpriteRenderer 和 `PortalHintBeam` Shader 实现，A 蓝、B 红。

### HintBreathFrequency（呼吸频率）
光带呼吸频率，标为 `[NonSerialized]`，避免 Inspector 旧值覆盖代码默认。

### IPortalPlacementSurface（放门表面接口）
定义方块是否允许放门；`PortalPlacementTile : Tile` 实现它，无法解析的 Tilemap 瓦片默认禁止放门。

### InputSpeedLimit（输入速度上限）
默认 `24`，只限制 AD 继续增速，不是总速度硬上限；已有超速仍可减速或反向。

### Interpolate（插值）
`Rigidbody2D.interpolation = Interpolate`，用于平滑物理步之间的视觉位置。

### JumpBuffer（跳跃缓冲）
落地前按跳可保留的预输入时间，默认 `0.12s`。

### LookAhead（前瞻）
相机沿移动方向前推的偏移，由 `lookAheadDistance / lookAheadSpeedReference / lookAheadSmoothTime` 控制。

### Mask（遮罩）
每扇门的上下两个 SpriteMask，把 Portal View 裁成门洞；自定义范围只作用到本门排序层。

### MaskTopOffset / MaskBottomOffset
上下遮罩相对门中心的 Y 偏移，门洞高度由二者差值的绝对值派生。

### MirrorRelative（镜像相对）
CameraTeleportRequest 的字段，同向门传送时为 `true`，驱动相对位姿和向量状态的镜像。

### NonSerialized（非序列化）
`[System.NonSerialized]` 防止 Unity 保存旧值并覆盖代码默认，`hintBreathFrequency` 是实例。

### Opening（开口方向）
门的开口法线，由 `Angle + FacingSign * -90` 推出。

### OutputHalf（输出半屏）
本门 Portal View 使用 partner 相机的哪半张纹理，枚举为 `PortalViewHalf.Left / Right`。

### Partner（搭档门）
与本门交叉输出的另一扇门，对应 `CaptureDisplayGroup.partner`。

### PartnerOutputHalf（搭档输出半屏）
由本门控制 partner 的输出，表示“我的相机哪半张纹理给对方显示”。

### PhysicsActionSystem（物理动作系统）
处理玩家空中、跳跃、动量缓存和淡出，不由输入总控直接驱动内部状态。

### PlayerActionSystem（玩家动作系统）
处理玩家地面、贴墙时的主观控制，与 PhysicsActionSystem 通过外壳交接。

### PlayerVisual（玩家显示节点）
运行时创建的子节点，承载 SpriteRenderer 和传送旋转；物理根节点不跟着旋转。

### PortalFrameState（门姿态快照）
PortalPair 每个 FixedUpdate 采样的位置、角度、朝向、线速度和角速度，同一步消费方共享。

### PortalHeight（门洞高度）
`Mathf.Abs(maskTopOffset - maskBottomOffset)`；Level01 当前为 `4`，旧的 `3` 不再适用。

### PortalMotion（门运动包装）
保存 Previous/Current 两个 PortalFrameState 及重定位标记，供扫掠在命中时刻插值。

### PortalPair（传送门对）
挂在 Portal Pair 父节点上的双门总控 MonoBehaviour，统一传送、放门协调、冷却和快照。

### PPU（Pixels Per Unit）
每世界单位像素数。玩家精灵 PPU 为 `32`，快照输出 PPU 默认 `40`。

### ProbeDistance（探测距离）
连续表面检测中，从表面外侧向墙内发短射线的距离，默认 `0.05`。

### Realign（回正）
玩家穿出传送门后，显示节点旋转回 `0°` 的动画过程。

### RegionSnapshotCamera（区域快照相机）
把专用相机画面提供给精灵的组件。默认每帧手动 `captureCamera.Render()`，相机本身保持 disabled，纹理像素不做 CPU 回读。

### RelativeTransform（相对矩阵）
相机相对玩家显示节点的局部矩阵：`T = Inverse(W0) * C0`。

### RenderTexture
GPU 上的渲染目标。快照画面常驻 GPU，禁止用 ReadPixels 拉回 CPU 再上传。

### SameFacing（同向门）
双门都为 Left 或都为 Right。同向传送需要镜像处理。

### ScanRange（扫描半径）
连续表面检测的整数半径：`1 + (int)PortalHeight`，从命中点向切线两侧扫描。

### Snapshot（快照层）
物理层 `8`，承载门薄碰撞箱和 Portal View；玩家身体 excludeLayers 排除该层。

### SmoothDamp（平滑阻尼）
Unity 提供的带速度平滑函数，相机位置与角度跟随使用它，并需要传送时同步内部速度状态。

### SpriteMask
Unity 2D 遮罩组件，在本项目把 Portal View 裁成门洞形状。

### SurfaceEpsilon（表面 epsilon）
连续表面检测中命中点向墙内微移的距离，默认 `0.001`。

### Tangent（切线）
沿门面的方向，由 `DirectionFromUp(Angle)` 得出。

### TeleportCooldown（传送冷却）
默认 `0.25s`，只限制本次出口门，入口门豁免；从另一门成功进入可取消剩余冷却。

### Tick
双动作系统的每物理步入口，签名为 `Tick(float dt)`，一次物理步只调用当前系统一次。

### VariableJumpTime（可变跳高时间）
长按跳跃维持上升的时间，默认 `0.2s`。

### VectorTransform（向量变换矩阵）
CameraTeleportContext 的矩阵，在传送时统一变换 `_followVelocity` 等向量状态。

### View Center（视觉中心）
即 Portal View Center，传送门画面显示对象的父节点。

### WallSlide（墙滑）
贴墙下滑行为，速度上限随时间从 `wallSlideStartSpeed = 4` 恢复到 `maxFallSpeed = 24`。

### WallJump（墙跳）
贴墙时按跳跃触发，高度 `4.8` 格，低于普通跳的 `6.2` 格。

### WireUp（交叉连线）
CaptureDisplayGroup.Awake 的接线过程，把本组相机输出指向对方显示精灵。

核心定义可在 [PlayerController2D.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/PlayerController2D.cs)、[PortalPair.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/PortalPair.cs)、[PortalPlacementSystem.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/PortalPlacementSystem.cs) 与 [CameraController2D.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/CameraController2D.cs) 中继续定位。

上一篇：[参数索引](02-parameters-index.md) · 返回：[总导航](../README.md)
