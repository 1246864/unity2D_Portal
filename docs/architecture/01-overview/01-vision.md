---
name: project-vision-core-gameplay
description: unity2D_Portal 的玩法定位、设计目标、操作规则、非目标与当前完成度。
when_to_use: 第一次接触项目，或判断一个需求是否符合项目边界时使用。
source: main @ 71bdb0e
---

# 项目愿景与核心玩法

unity2D_Portal 是一个 2D 横版平台跳跃加双门传送门的 Unity 原型。它把《Portal》的双门互通、跨门动量映射和实时成像放进平台跳跃，再用《蔚蓝》式输入宽容保证跑跳手感。项目从旧工程 `unity2Dcsm` 全量迁移，保留完整 git 历史和 `.meta` GUID。

这里的目标不是堆玩法，而是让“跳不过去”变成“可以用门解决”。因此传送必须是真实空间映射，画面必须来自另一门的实时捕获，门还必须能被推动和旋转；与此同时，玩家控制要足够宽容，不能让严格输入窗口掩盖空间谜题本身。

## 设计目标

```yaml
真实传送门: 双门实时渲染对方场景，不用静态贴图伪装
任意角度: 任意表面、任意角度放置与旋转
动量守恒: 按入口和出口坐标系映射速度，并计入门自身运动
自由移动: 运行时可推动、旋转门，扫掠检测避免漏检
手感优先: 跳跃缓冲、土狼时间、可变跳高、墙跳、空中控制衰减
可配置: 核心参数开放到 Inspector，字段显示中文
```

## 基础循环与操作

玩家先跑跳，再在墙面或地面射出 A 蓝门、B 红门；穿门后按出口坐标系抛出，继续跑跳，用双门跨越单靠跳跃无法通过的地形。放门结果在请求当帧决定，子弹飞行只是视觉反馈，不是延迟生效的弹道业务。

```csharp
KeyCode.A / KeyCode.D;  // 左右移动
KeyCode.Space;          // 跳跃；长按维持，贴墙时可墙跳
int mouseButtonA = 0;   // 鼠标左键放 A 门，蓝色
int mouseButtonB = 1;   // 鼠标右键放 B 门，红色
```

## 放门规则

同色重放时先尝试沿连续表面延伸。遇到同色旧门就关闭并重放；未遇到同色旧门且长度足够，也关闭旧门；长度不足则失败并保留旧门。

异色子弹直接命中另一扇门时，不关闭、不移动任何门，按灰砖逻辑放置失败，只保留子弹命中表现和目标门的条纹噪音闪光。A/B 同色发射冷却独立计时，由 `PlayerControlManager` 控制，默认 `0.5s`，设为 `0` 关闭限制。

深灰瓦片默认不可放门，普通表面由 `IPortalPlacementSurface` 决定资格。门洞必须落在长度不小于门洞高度的连续可放置表面上；连续性、法线、相邻关系或遮挡条件不满足时，放置失败。

相关实现见 [PlayerControlManager.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/PlayerControlManager.cs)、[PortalPair.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/PortalPair.cs) 和 [PortalPlacementSystem.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/PortalPlacementSystem.cs)。

## 明确不做

项目不加入冲刺，因为跑跳手感向《蔚蓝》对齐时明确排除了 Dash。只允许贴墙下滑和墙滑逐渐恢复正常下落，不做持续抓墙。它始终是单机 2D 原型，不做 3D 化和联网。

`ProjectBuilder` 已落后于当前场景，禁止用它执行 Rebuild 或一键重建；场景由手动维护，避免旧参数覆盖现有内容。

## 视觉与反馈

```yaml
地形: 超浅灰 "#E0E0E0"
深灰瓦片: 不可放门；原稿未记录精确色值
门颜色: A 蓝、B 红
像素密度: 1 格 = 1 世界单位，PPU = 32
UI: 无独立 UI 系统，反馈来自世界内光带、粒子和门画面闪光
镜头: 正交相机，平滑跟随、前瞻、镜像与回正
```

## 当前完成度

```yaml
核心机制: 完整可用
PlayMode测试: 39 个；38 通过、0 失败、1 跳过
跳过条件: -nographics 下跳过真实快照图像检查
场景: 主场景 Level01，另有 1 个实验场景
文档: 本架构书、PROJECT.md、README.md、18 份 .trae/documents 过程方案
```

测试数字是基线记录，不代表本次文档重写重新运行过测试。近期修缮留下的视觉、性能和工程风险见下一阶段的里程碑文档。

上一篇：[总导航](../README.md) · 下一篇：[技术栈与运行环境](02-tech-stack.md)
