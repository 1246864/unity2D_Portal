---
name: unity2d-portal-architecture
description: unity2D_Portal 当前架构的总入口，帮助 AI 按任务定位模块、源码、算法和硬约束。
version: 4cb6c0e9ae712d21e7219577b825b232e75a9179
when_to_use: 第一次阅读项目、准备修改功能或需要确认当前代码基线时使用。
source: main @ 71bdb0e
---

# unity2D_Portal 架构书

这是一份给 AI 读的项目说明书，不是开发日志，也不是面向新手的教程。它直接说明当前代码怎么分层、各模块负责什么、关键算法为什么这样写，以及修改时不能破坏哪些约定。已经过时的方案讨论不在这里展开，过程记录仍以 `.trae/documents/` 为准。

## 当前基线

```yaml
branch: main
head: 71bdb0e
commit_count: 106
working_tree: clean
unity: 2022.3.61f1c1
render_pipeline: URP 14.0.12
tests: 39 个 PlayMode 用例
```

当前 HEAD 的提交是 `fix(portal): 避免门碰撞截断玩家动量`。最近的主线工作集中在子弹和放门体验，随后修正了传送冷却、动量保留和按墙面角度放门的问题。

## 怎么读

不需要从第一篇顺序读到最后一篇。第一次接触项目时，先读 [项目愿景](01-overview/01-vision.md)、[技术栈](01-overview/02-tech-stack.md)、[场景拓扑](01-overview/03-scene-topology.md)，再读 [分层架构](02-architecture/01-layering.md) 和 [数据流](02-architecture/02-data-flow.md)。读完这五篇就能建立足够的全局上下文。

准备改玩家时，从 [玩家系统](03-modules/01-player/README.md) 进入。外壳负责协调，双动作系统负责运动求解，总控负责设备输入和跨系统协调。修改后必须对照 [硬约束](05-appendix/01-constraints.md)。

准备改传送门时，从 [传送门系统](03-modules/02-portal/README.md) 进入。先理解 PortalPair，再看扫掠传送、成像仲裁和快照相机。传送问题通常横跨玩家、相机和 PortalPair，不要只盯着某一个脚本。

准备改放门时，读 [放门流程与朝向](03-modules/03-placement/01-flow-and-facing.md) 和 [连续表面检测](03-modules/03-placement/02-continuous-surface.md)。准备改子弹时，读 [对象池](03-modules/04-projectile/01-pool.md) 和 [视觉与粒子](03-modules/04-projectile/02-visual-particles.md)。放门结果和子弹视觉是两条独立路径，这一点不能混淆。

准备改相机时，从 [相机系统](03-modules/05-camera/README.md) 进入。跟随算法和传送矩阵分开阅读；同向门镜像尤其需要先理解坐标系，再改代码。

准备改地形时，读 [地形开洞](03-modules/06-terrain/01-carver.md) 和 [瓦片轮廓](03-modules/06-terrain/02-outline.md)。准备考据设计原因时，读 [提交时间线](04-evolution/01-timeline.md) 和 [里程碑](04-evolution/02-milestones.md)。需要查字段默认值或术语时，直接进入 [参数索引](05-appendix/02-parameters-index.md) 和 [术语表](05-appendix/03-glossary.md)。

## 六个模块

[玩家](03-modules/01-player/README.md) 的核心是 PlayerController2D。它把平台跳跃手感拆成玩家动作与物理动作两套系统，同时把物理根节点和显示节点分开。

[传送门](03-modules/02-portal/README.md) 的核心是 PortalPair。它统一处理扫掠穿越、出口动量、独立冷却、门姿态快照和双门成像刷新。

[放门](03-modules/03-placement/README.md) 的核心是 PortalPlacementSystem。它负责瓦片资格、连续表面、实际可放区间、门中心钳制和朝向决策。

[子弹](03-modules/04-projectile/README.md) 的核心是 PortalProjectileSystem。A/B 门共用对象池，子弹负责视觉表现，不负责延迟提交放门结果。

[相机](03-modules/05-camera/README.md) 的核心是 CameraFollow2D 与 CameraController2D。它们处理平滑跟随、传送后的相对位姿恢复，以及同向门的画面镜像。

[地形](03-modules/06-terrain/README.md) 的核心是 PortalTerrainCarver。门落下后只对附近瓦片做增量开洞，补墙碰撞体会按重叠保护切换。

## 文档事实来源

代码行为以 `main @ 71bdb0e` 为准。字段默认值来自声明处，场景里的 Inspector 覆盖值仍以 `.unity` 文件为准。文中的源码链接用于定位真实实现；为了讲清调用顺序而写的伪代码会明确标注，不应当成可直接复制运行的源码。

修改代码行为时，要同步修改对应模块文档。新增硬约束时，要同步修改附录。新增重大功能时，要补充演进记录。不要为了“文档好看”加入 ASCII 图、大表格或重复清单；优先保留可搜索的字段名、方法名、公式、数值和源码链接。

下一篇：[项目愿景与核心玩法](01-overview/01-vision.md)
