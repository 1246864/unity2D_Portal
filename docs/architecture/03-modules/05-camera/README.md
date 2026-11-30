---
name: camera-system
description: 相机行为的插拔方式、跟随与传送分工、投影镜像边界及文档入口。
when_to_use: 准备修改主相机、跟随行为、玩家传送联动或画面镜像时，先在这里确定职责归属。
source: Assets/Scripts/CameraBehavior2D.cs、CameraController2D.cs、CameraFollow2D.cs @ 71bdb0e
---

# 相机系统

相机系统把持续运动和一次性传送拆开。CameraFollow2D 每帧负责平滑跟随、移动前瞻和相对角回正；CameraController2D 持有受控相机、登记不可变传送请求并管理投影镜像；CameraBehavior2D 则提供可插拔入口。这样增加分镜、固定镜头或过场行为时，不需要把传送分支塞进每一种行为。

源码：[CameraBehavior2D.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/CameraBehavior2D.cs)、[CameraController2D.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/CameraController2D.cs)、[CameraFollow2D.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/CameraFollow2D.cs)。

## 类与所有权

```csharp
abstract class CameraBehavior2D : MonoBehaviour
{
    // 挂在 Camera 上；Awake 向同对象的 Owner 登记自己
    public virtual Transform Target => null; // 非跟随行为可以没有目标
    protected abstract void Tick();           // 激活行为的常规帧更新
    protected virtual void OnTeleported(CameraTeleportContext context) { }
    public virtual void SnapToTarget() { }
}

class CameraFollow2D : CameraBehavior2D
{
    // 位置 SmoothDamp + 速度前瞻 + 玩家显示空间中的相对角平滑
}

abstract class CameraController2D : MonoBehaviour
{
    CameraBehavior2D activeBehavior;       // 留空时自动取同对象第一个行为
    public bool followPlayerTeleport = true;
    public bool mirrorHorizontally = false;
    CameraTeleportRequest? _pendingTeleport; // 私有、不可变、一次只保留一份
}

class PlayerControlManager : CameraController2D
{
    // 玩家总控另外协调设备输入、精灵 flipX 和同向门镜像
    // CameraFollow2D 不直接处理设备输入
}
```

ControlledCamera 来自同对象 RequireComponent 的 Camera。ActiveBehavior 只是当前行为引用，不代表允许多个行为同时 Tick；非激活行为在自己的 LateUpdate 中会直接退出。控制器没有可执行行为时仍会消费位姿请求，但常规跟随自然不会发生。

## 一帧里的分工

玩家在 FixedUpdate 中完成门映射后，PortalPair 才登记相机请求。请求包含 PlayerVisual、传送前测得的 RelativeTransform 和 MirrorRelative，不需要后续再补一个镜像调用。激活行为在 LateUpdate 先尝试消费它：成功就调用 OnTeleported 并跳过本帧 Tick，失败才继续常规跟随。

```csharp
// 逻辑顺序表达，不是可直接运行的源码
PortalPair.TeleportAt();                    // 先记录 T，再移动并旋转玩家
PlayerControlManager.TeleportRelative(...); // 一次性登记完整请求
CameraBehavior2D.LateUpdate();              // 消费请求或执行 Tick，二选一
CameraController2D.LateUpdate();            // 无行为时兜底消费；按当前开关重建投影
PortalPair.LateUpdate();                    // 需要时强制双门捕获并重做半屏裁剪
```

LateUpdate 消费的意义是等玩家出口位姿已经稳定，而不是让相机在 FixedUpdate 中追赶一个尚未完成的玩家变换。followPlayerTeleport=false 或 PlayerVisual 为空时，登记入口会清掉旧请求；实际受控相机缺失时也不提交单位矩阵伪装成有效相对位姿。

## 跟随为什么使用相对角

跟随角定义为相机世界角减玩家显示角。玩家转过多少，就先从这个相对角里扣掉多少，使相机本帧的世界朝向不因玩家回正而被直接拖走；随后再把相对角平滑到零。下一次传送因此拿到的是连续的相机状态，而不是被世界目标角反复污染的中间结果。

具体字段、前瞻速度映射、Tick 和 SnapToTarget 见 [行为抽象与跟随](01-behavior-and-follow.md)。需要修改手感时先读这篇，不要从传送矩阵反推普通跟随参数。

## 传送与镜像为什么必须一起读

相机位姿、速度状态、投影和捕获是四条相连但不同的链路。T 描述旧玩家显示空间中的相机，同向门只在那个旧局部系里反射相对位置 X，并同步处理相对旋转；投影镜像只翻 NDC X；RegionSnapshotCamera 只读取主相机尺寸。把任何一层当成另一层的替代品，都会在连续传送或任意初始角度下出错。

完整矩阵、速度推导、数值例和 LateUpdate 节点见 [传送与镜像](02-teleport-and-mirror.md)。修改这些代码时，还要对照 [玩家总控](../01-player/03-control-manager.md) 与 [传送门系统](../02-portal/README.md)，因为 PortalPair 决定何时登记，PlayerControlManager 决定输入和精灵是否一起镜像。

## 修改边界

主相机 projectionMatrix 只能由 CameraController2D 重置和修改，其他代码不得直接写，捕获相机也不得继承这份投影镜像。Camera.rect、orthographicSize 和 aspect 不属于相对位姿映射；VisualRoot 的负缩放同样不能替代位置反射或投影反射。

相机文档描述的是 `main @ 71bdb0e` 的声明默认值。场景 Inspector 覆盖值仍以 `.unity` 为准；改源码行为时应同步更新对应子篇，而不是在这里堆叠新的流程记录。

上一篇：[子弹视觉与粒子](../04-projectile/02-visual-particles.md) · 下一篇：[行为抽象与跟随](01-behavior-and-follow.md)
