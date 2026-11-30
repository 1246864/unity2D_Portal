---
name: tech-stack-runtime
description: Unity、URP、输入、Physics2D、坐标单位、测试基线和工程目录的事实索引。
when_to_use: 配置开发环境、修改底层依赖、编写测试或定位工程资产时使用。
source: main @ 71bdb0e
---

# 技术栈与运行环境

项目只依赖 Unity 原生能力和 URP，没有外部插件、NuGet 包、Addressables 或新 Input System。这样做让原型可以在固定引擎版本里直接打开，也让测试能够自行搭建全部运行对象；代价是输入、捕获和对象池等基础设施都由项目自己维护。

## 引擎与渲染

```yaml
Unity: 2022.3.61f1c1  # LTS，中文版
render_pipeline: URP 14.0.12
renderer: 2D Renderer
color_space: Linear
global_light: Light2D (Global)
hint_shader: Hidden/Platformer/PortalHintBeam  # 加法混合，运行时 Shader.Find
```

`PortalHintBeam` 只被运行时 `Shader.Find` 引用，没有材质资产持有，Player 构建可能把它剥离。发布前必须把它加入 `Graphics Settings → Always Included Shaders`。着色器见 [PortalHintBeam.shader](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Shaders/PortalHintBeam.shader)。

## 输入只有一个读取者

旧版 Input Manager 提供设备输入。水平移动直接读取 `KeyCode.A` 和 `KeyCode.D`，不使用 `Input.GetAxis("Horizontal")`；跳跃读取 `KeyCode.Space`。鼠标左键编号 `0` 放 A 门，右键编号 `1` 放 B 门。

```csharp
Vector3 mouseWorld = playerControl.MouseWorldPosition; // 投影到世界平面 Z = 0
```

所有原始设备输入只能由 [PlayerControlManager.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/PlayerControlManager.cs) 读取。其他模块通过它暴露的 API 获取语义化输入，不能各自读取键盘或鼠标。

## 物理与身体结构

```yaml
engine: Physics2D
gravity: [0, -40]
terrain_colliders: TilemapCollider2D + CompositeCollider2D
terrain_material: TerrainPhysicsMaterial
terrain_friction: 0.6
player_body: PolygonCollider2D  # 平底圆头
player_center: CircleCollider2D，半径 0.08
player_rigidbody: Dynamic / Continuous / Interpolate
portal_gate: 极薄 BoxCollider2D，位于 Snapshot 层
```

玩家身体不能用胶囊，也不能再添加独立矩形碰撞箱，否则会破坏边缘站立、台阶和传送判定。玩家身体的 `excludeLayers` 排除 Snapshot；薄门碰撞箱留给扫掠与粒子碰撞，不参与玩家实体碰撞响应。

玩家实现见 [PlayerController2D.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/PlayerController2D.cs)，门碰撞过滤见 [PortalPair.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/PortalPair.cs)。

## 单位与坐标

```csharp
const float WorldUnitsPerTile = 1f;
const float SpritePPU = 32f;
const float PlayerHeight = 1.5f;
const float JumpHeight = 6.2f;
const float WallJumpHeight = 4.8f;
// Z = 0 是游戏平面，主相机位于 Z = -10。
```

## 测试基线

测试使用 Unity Test Framework `1.1.33` 的 PlayMode 模式。基线共 `39` 个用例，记录为 `38` 通过、`0` 失败、`1` 跳过；`-nographics` 环境会跳过真实快照图像检查。本次只改文档，没有重新验证这组结果。

夹具必须完全自包含，自行创建玩家、相机、双门和 Tilemap。禁止加载正式场景或 Prefab，禁止使用 `AssetDatabase`，避免测试结果被当前场景手工配置污染。

```yaml
PlayerControllerPlayTests.cs: { 用例: 16, 覆盖: 玩家物理、输入、相机跟随/镜像/传送 }
LevelTilemapTests.cs: { 用例: 5, 覆盖: 地形站立、描边、Portal View 偏移、斜坡、快照 }
PortalTeleportTests.cs: { 用例: 15, 覆盖: 门状态、传送、速度、相对位姿、淡出、光带 }
PortalTerrainCarverTests.cs: { 用例: 3, 覆盖: 开洞/恢复、开口方向、门移动跟随 }
共享夹具: PlayTestFixtures.cs
```

## 工程结构

```yaml
Assets/Art/Placeholders: 占位贴图
Assets/Editor: ProjectBuilder（勿用）、PlayerController2DEditor（中文 Inspector）
Assets/Palettes: TerrainPalette.prefab
Assets/Prefabs: Player.prefab、Portal Pair 预制体
Assets/Scenes: Level01.unity 主场景与实验场景
Assets/Scripts: 14 个核心 C# 脚本
Assets/Settings: URP、Renderer2D、物理材质
Assets/Shaders: PortalHintBeam.shader
Assets/Tests/PlayMode: 4 个测试类与 PlayTestFixtures.cs
Assets/Tiles: 10 个 Tile 资产
docs/DEVELOPMENT.md: 旧开发细节
docs/architecture: 当前架构书
.trae/documents: 18 份过程性设计方案
Tools: generate_placeholders.py
根目录资料: PROJECT.md、README.md、Preview.png、Preview_Gameplay.png
```

`PROJECT.md`、根目录 `README.md` 和 `docs/DEVELOPMENT.md` 的部分描述已偏旧。行为以 `main @ 71bdb0e` 源码为准，场景 Inspector 覆盖值以 `.unity` 文件为准。

上一篇：[项目愿景与核心玩法](01-vision.md) · 下一篇：[场景拓扑与执行顺序](03-scene-topology.md)
