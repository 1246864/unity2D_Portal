---
name: portal-system
description: 传送门模块的职责边界、协作关系、生命周期和四篇专题文档入口。
when_to_use: 准备修改传送、门画面、捕获相机，或需要判断问题应落到哪个类时使用。
source: Assets/Scripts/PortalPair.cs、CaptureDisplayGroup.cs、RegionSnapshotCamera.cs、PortalTerrainCarver.cs @ 71bdb0e
---

# 传送门系统导航

传送门不是一个会自动完成所有事情的 prefab，而是一组由 PortalPair 统一调度的组件。PortalPair 管游戏规则和时序，CaptureDisplayGroup 管单门画面，RegionSnapshotCamera 管 GPU 捕获，PortalTerrainCarver 管门洞地形。这样拆分的目的，是让传送算法、显示算法和地形修改可以分别定位，又不会在每一扇门里各跑一套互相打架的逻辑。

核心源码分别见 [PortalPair.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/PortalPair.cs)、[CaptureDisplayGroup.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/CaptureDisplayGroup.cs)、[RegionSnapshotCamera.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/RegionSnapshotCamera.cs) 和 [PortalTerrainCarver.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/PortalTerrainCarver.cs)。

## 谁拥有哪份状态

```csharp
PortalPair pair;                 // 唯一总控，持有双门、薄碰撞箱和跨门状态
CaptureDisplayGroup groupA;      // A 门视觉、遮罩、半屏和动画
CaptureDisplayGroup groupB;      // B 门视觉、遮罩、半屏和动画
RegionSnapshotCamera captureA;   // A 侧专用相机的显式捕获
RegionSnapshotCamera captureB;   // 输出经交叉连线显示在对方门上
PortalTerrainCarver carver;      // 双门共用的局部地形开洞与恢复

PortalPlacementSystem placement; // 纯 C# 放门算法，由 pair 当帧调用
PortalProjectileSystem shots;    // 独立子弹视觉，不承担延迟放门
CameraController2D camera;       // 通过玩家总控接收真实相对位姿
```

放门和子弹虽由 PortalPair 协调，却不属于“等子弹撞到墙才放门”的异步链路。射线先给出结果，放门在调用当帧完成；子弹只沿预定终点飞行并播放表现。修改这条链路时，要同时读 [放门系统](../03-placement/README.md) 和子弹模块，不能把一个系统的返回值绑到另一个系统的到达事件上。

## 单快照与单一写入者

每个物理步先采样双门姿态，再由扫掠、出口映射和动量计算读取同一份状态。玩家身体与中心点通过层过滤排除门碰撞，正常玩家传送不靠 OnCollisionEnter2D 猜测高速交点。碰撞箱仍保留给粒子等其他层使用，但它不是玩家物理解算的一堵墙。

```csharp
PortalFrameState Previous;       // 上一物理步门姿态
PortalFrameState Current;        // 当前物理步门姿态
Vector2 previousPlayer;          // 上一物理步玩家刚体位置
Vector2 currentPlayer;           // 当前物理步玩家刚体位置

// 同一物理步只选择最早命中的有效入口，并由 PortalPair 执行一次 TeleportAt。
// 出口速度只能经 PlayerController2D.SetPortalExitVelocity 提交。
// 快照像素常驻 RenderTexture，不用 ReadPixels 回读 CPU。
```

冷却也不是一个让双门都不能进入的全局开关。`_cooldownEntry` 记录上次入口门并让它豁免，另一扇即上次出口门受到限制；从豁免门再次成功进入时会取消剩余冷却，而不是重新计时。

## 总控的帧顺序

```csharp
void FixedUpdate()
{
    SampleMotion(A); SampleMotion(B); // 采样并识别显式或超阈值瞬移
    SyncGateBody(A); SyncGateBody(B); // 同步运动学门刚体
    Physics2D.SyncTransforms();       // 仅姿态变化时同步
    RefreshTerrainIfNeeded();         // 先于本步玩家扫掠
    TrySweepingPortals();             // 玩家和双门已连接时才执行
}

void Update()
{
    SyncPortalLinkState();            // 统一门、捕获和地形激活状态
    TickCooldown();                   // 归零时清空 _cooldownEntry
    PushViewSettingsToGroups();       // 捕获尺寸只在 PortalPair 配置
    SyncTerrainCarver();              // 幂等同步开关与参数
}

void LateUpdate()
{
    UpdateGateSizes();                // 厚度和 PortalHeight 写入薄碰撞箱
    UpdateViewTransparency();         // 每对门最多一个透明目标
    RefreshCapturesIfForced();        // 传送或放门请求的双门重拍
}
```

## 怎么进入专题

改 PortalPair 字段、运动快照、生命周期或跨系统 API，先读 [PortalPair 总控](01-portal-pair.md)。改高速穿越、出口安全距离、速度或冷却，读 [扫掠、动量与冷却](02-sweep-teleport.md)。改交叉输出、半屏、朝向组合或透明仲裁，读 [成像显示与透明仲裁](03-capture-display.md)。改捕获尺寸、RenderTexture 生命周期或渲染调度，读 [快照相机](04-snapshot-camera.md)。

传送问题往往同时牵涉玩家、实际受控相机和 PortalPair。不要用伪造的单位矩阵替代缺失相机，不要在玩家外壳之外另写一套出口速度逻辑，也不要为了修复漏检而把薄门加厚成参与玩家碰撞的墙。

上一篇：[玩家总控](../01-player/03-control-manager.md) · 下一篇：[PortalPair 总控](01-portal-pair.md)
