# 开发文档 — 2D 平台跳跃 / 传送门

> 当前开发版：PlayMode 自包含测试夹具
> 最近验证：39 个用例，38 通过 / 0 失败 / 1 跳过（2026-11-20，`-nographics`；真实快照图像检查跳过）
> 项目总览见 **[../PROJECT.md](../PROJECT.md)**，快速开始见 **[../README.md](../README.md)**。

---

## 1. 环境与程序集

| 项目 | 值 |
|---|---|
| Unity | 2022.3.61f1c1 |
| 渲染 | URP 14.0.12（2D Renderer） |
| 输入 | 旧版 Input Manager |
| 色彩空间 | Linear |
| 物理 | Physics2D，重力 `(0, -40)` |
| 测试 | Unity Test Framework 1.1.33，PlayMode |

三个程序集：

| asmdef | 内容 |
|---|---|
| `Platformer.Runtime` | `Assets/Scripts` 下的全部运行时脚本 |
| `Platformer.Editor` | `ProjectBuilder.cs`、`PlayerController2DEditor.cs` |
| `Platformer.PlayTests` | `Assets/Tests/PlayMode`，引用 Runtime |

---

## 2. 当前架构

```text
Input
  └─ PlayerController2D（物理根节点 + Player Visual 显示节点）
       ├─ Rigidbody2D / CapsuleCollider2D / Center Point
       └─ Player Visual（只负责旋转和显示）

PortalPair（总控）
  ├─ BoxCollider2D × 2（门内薄碰撞箱，Snapshot 层）
  ├─ PortalTerrainCarver（运行时补，地形开洞）
  ├─ CaptureDisplayGroup A/B（画面、遮罩、静态光带、碰撞转发）
  └─ CameraFollow2D（主相机）

CaptureDisplayGroup
  ├─ RegionSnapshotCamera → RenderTexture → Texture2D → Sprite
  ├─ Portal View（SpriteRenderer，Snapshot 层）
  ├─ SpriteMask 上下两块
  └─ Portal Hint / Portal Hint Particles（场景静态对象）

TilemapOutline
  └─ 读取 Terrain，运行时生成 Outline Tilemap
```

捕获矩形由 **`PortalPair` 统一配置**：`useDynamicSize` 关闭时使用固定 `captureWidth` / `captureHeight`（默认 50×50）；开启时宽度 = 主相机宽度 × `cameraSizeMultiplier.x`、高度 = 主相机高度 × `cameraSizeMultiplier.y`（默认 `(1.2, 2)`）。`PortalPair.PushViewSettingsToGroups()` 每帧把值下发给 A/B 两个 `RegionSnapshotCamera`，后者的尺寸字段在 Inspector 中隐藏。50×50 在 40 PPU 下对应 2000×2000 纹理。

---

## 3. 关键实现

### 3.1 地形

- 1 个 `Grid` + 1 个 `Terrain` Tilemap，全部 1×1 瓦片。
- `TilemapCollider2D`（Used By Composite）+ `CompositeCollider2D` 合并成一个碰撞体。
- 斜坡瓦片使用精确三角物理形状（由导入脚本写入 Sprite 物理轮廓）。
- 物理材质：Terrain / Player 分开；Terrain friction 0.6。

### 3.2 描边

`TilemapOutline` 在 `OnEnable/Start` 运行时生成独立 `Outline` Tilemap：

- 实心格：四邻域为空或异色 → 该侧 1px 内描边；
- 深灰格邻接普通地形：只在深灰侧画交界线；
- 斜坡格：铺对应方向的斜线；
- 空格不画外圈；
- 生成的 Tile/Sprite/Texture 都带 `HideFlags.DontSave`；
- 退出 Play 时销毁，不写入场景。

### 3.3 玩家显示/物理分离

`PlayerController2D.Awake`：

1. 缓存 Rigidbody2D、CapsuleCollider2D、SpriteRenderer；
2. 创建/解析 `Player Visual` 子节点；
3. 把根节点 SpriteRenderer 的 sprite/color/material/sortingLayer/sortingOrder/flip/maskInteraction 复制到显示节点；
4. 禁用根节点渲染；
5. 创建 `Center Point`（CircleCollider2D，0.08）；
6. 设置 Continuous 碰撞检测。

传送只改变 `PlayerVisual.localRotation`，不改变物理根节点和胶囊。

### 3.4 开口方向

```csharp
Vector3 local = Quaternion.Euler(0f, 0f, FacingSign * -90f) * Vector3.up;
Vector3 world = transform.TransformDirection(local);
OpeningDirection = world.normalized;
BackDirection = -OpeningDirection;
```

用途：

- 背面隐藏；
- 地形开洞；
- 出口位置；
- 速度变换；
- Gizmo。

### 3.5 出口位置/速度

```text
front = gateThickness/2 + centerPointRadius + exitMargin

tangentOffset = dot(playerPos - sourcePos, source.up)

target = partnerPos
       + partner.OpeningDirection * front
       + partner.up * tangentOffset
```

```text
normalSpeed  = dot(velocity, source.OpeningDirection)
tangentSpeed = dot(velocity, source.up)

outVelocity  = partner.OpeningDirection * (-normalSpeed)
             + partner.up * tangentSpeed
```

- 不再使用世界 Y 来保留高度；
- 速度先分解到入口门坐标系，再映射到出口门坐标系；
- 速度来源是 `PlayerController2D.VelocityBeforePhysics`。

### 3.6 开门动画

`CaptureDisplayGroup`：

- `PlayOpenAnimation()`：`_openProgress=0`，遮罩立即回到关闭位置；
- `AdvanceOpenAnimation()`：按 `openDuration` 和 `openCurve` 推进到 1；
- `StopOpenAnimation()`：立即结束动画并保持完全打开；
- `PortalPair.OnGateHit` 先停止所有门动画，再让发起门重播。

### 3.7 相机

当前实现（`83e95e7` 之后）：

- 位置：`target.position + rotation(offset + lookAhead)`，SmoothDamp；
- 角度：跟随 `PlayerVisual.eulerAngles.z`，SmoothDampAngle；
- 普通状态 `rotationSmoothTime`，回正期间 `realignRotationSmoothTime`；
- 传送时记录：

```text
cameraRelative = playerVisual.worldToLocalMatrix * camera.localToWorldMatrix
```

- LateUpdate：

```text
world = newPlayerVisual.localToWorldMatrix * cameraRelative
```

- `Decompose2D` 提取位置/Z 旋转/缩放；
- 连续传送不会累计相机偏移；
- 回正第一帧不做硬对齐（`_wasRealigning` 防止重复对齐）。

> 旧版“只在玩家显示空间维护 `_localOffset`”的方案已废弃。

### 3.8 地形开洞

`PortalTerrainCarver` 由 `PortalPair` 在运行时自动补上：

1. 收集所有激活门的矩形：
   - 起点 = 门中心；
   - 方向 = `BackDirection`；
   - 长度 = `carveWidth`；
   - 高度 = `PortalHeight`；
   - 向门面方向扩展 `carveFrontMargin`。
2. 对每个被覆盖的 Tilemap 格子：
   - 读取 Tile Sprite 的物理轮廓；
   - 与所有矩形做布尔差（左侧/右侧/上条/下条四块裁剪）；
   - 如果面积有变化：`Tile.ColliderType = None`；
   - 剩余碎片生成运行时 `PolygonCollider2D` 子物体（Ground 层）。
3. `ProcessTilemapChanges()` → `CompositeCollider2D.GenerateGeometry()` → `Physics2D.SyncTransforms()`。
4. 门停用/移动/场景卸载时：
   - 销毁残余碰撞；
   - 恢复原 ColliderType；
   - 重建碰撞体。

不调用 `Sprite.OverridePhysicsShape`，不调用 `Tilemap.RefreshAllTiles()`。

### 3.9 光带/粒子

- `Portal Hint` / `Portal Hint Particles` 是场景静态对象，运行时不再创建/移动/缩放；
- `CaptureDisplayGroup` 只负责：
  - 赋 Sprite（若为空）；
  - 创建 `PortalHintBeam` 材质并设置参数；
  - 设置粒子颜色、发射率、生命周期、模拟空间、方向；
- 排序层统一 `Portal light band`；
- `hintRenderer` / `hintParticles` 在 Inspector 中必须赋值，否则运行时会警告。

### 3.10 中文 Inspector

`PlayerController2DEditor` 只影响 Inspector 显示：

- 中文标签/说明；
- 分组：水平移动、跳跃、地面检测、重生、传送门碰撞点、显示、传送门旋转、回正动态加速；
- 不改变字段名，兼容序列化和测试。

### 3.11 输出半屏控制

`CaptureDisplayGroup` 提供：

```csharp
public PortalViewHalf OutputHalf { get; set; }          // 本门显示 partner 相机的哪半
public PortalViewHalf PartnerOutputHalf { get; set; }   // 控制 partner 门使用我的相机的哪半
public void SetOutputHalf(PortalViewHalf half);         // 只改自己
public void SetPartnerOutputHalf(PortalViewHalf half);  // 只改 partner
public void SetPartnerCameraHalf(PortalViewHalf half);  // 同义，只改 partner
```

`ApplyHalfCrop()` 使用 `_fullSprite` 缓存完整捕获纹理；切换半屏时会强制重建，避免以已经裁过的半屏为源。默认 A 右半、B 左半。本门 `OutputHalf` / `SetOutputHalf` 使用 `preserveX: false`，按新半屏自动对齐 Portal View 的 X；partner 控制 API 在对方还没有半屏时先正常对齐，对方已有半屏时才使用 `preserveX: true`，只替换纹理、不修改对方 Portal View 的 X。首次裁切/尺寸变化/正常刷新仍会重新计算半屏 X 偏移。

---

## 4. 生命周期/帧顺序

```text
Awake
  PlayerController2D → EnsureVisualRoot / Center Point
  PortalPair → CacheGroups / EnsureGates / EnsureTerrainCarver / PushPlayer / PushViewSettings
  CaptureDisplayGroup → ResolveViewRig / ResolvePartner / WireUp / EnsureHint

Start
  RegionSnapshotCamera → 分配 RT / Sprite / 启用 Portal Camera / Capture
  CaptureDisplayGroup → 记录 Portal View 初始位置 / 排除 Snapshot 层

Update
  PlayerController2D：输入 / 回正
  CaptureDisplayGroup：颜色 / 可见性
  PortalPair：玩家切换 / 冷却 / 尺寸下发 / carve 参数同步

LateUpdate
  RegionSnapshotCamera：Capture
  CaptureDisplayGroup：动画 → 半屏裁剪 → 遮罩 → 光带参数
  PortalPair：门洞高度 / 强制刷新
  CameraFollow2D：位置/角度跟随
  PortalTerrainCarver：门移动/旋转时重新开洞
```

固定物理步扫掠：

```text
PortalPair.FixedUpdate
  → 扫掠玩家位移与双门检测区域
  → 选择最早命中的非冷却入口门
  → StopAllOpenAnimations
  → source.PlayOpenAnimation
  → TeleportAt
```

双门通过 `excludeLayers` 将玩家层加入黑名单，玩家身体同时排除门层；玩家不与门做物理解算。冷却只限制本次出口门，冷却期间从另一门成功进入会取消剩余冷却。

---

## 5. 测试

### 5.1 运行方式

```powershell
Unity.exe -batchmode -nographics -projectPath <项目> `
  -runTests -testPlatform PlayMode `
  -testResults Logs\TestResults.xml `
  -logFile Logs\playtests.log
```

当前 39 个用例：

| 文件 | 用例 | 覆盖 |
|---|---:|---|
| `PlayerControllerPlayTests.cs` | 16 | 角色物理、输入、相机跟随/镜像/传送 |
| `LevelTilemapTests.cs` | 5 | 临时地形站立/斜坡、描边、Portal View、快照 |
| `PortalTeleportTests.cs` | 15 | 门状态、传送、速度、相对位姿、透明度 |
| `PortalTerrainCarverTests.cs` | 3 | 开洞/恢复、方向、移动跟随 |

最近结果（2026-11-20）：**38 passed / 0 failed / 1 skipped**。跳过项为 `Snapshot_Camera_Captures_Own_View`，原因是命令行使用 `-nographics`，无法验证真实渲染图像；其余用例不依赖图形设备。

### 5.2 自包含夹具

`PlayTestFixtures.cs` 提供测试程序集内部共享的三类工厂：

- `PortalTestRig.Create(bool withTerrain = false)`：在未激活根节点下装配玩家、主相机、`PlayerControlManager`、`CameraFollow2D`、`PortalPair` 和双门，可选创建地形，完成后统一激活；输出 Sprite/Texture 由夹具持有，使半屏结构用例可在无图形环境运行。
- `TilemapTestRig`：创建 Grid、Tilemap、静态 Rigidbody2D、TilemapCollider2D 和实体多边形模式的 CompositeCollider2D，并提供实心/斜坡 Tile、矩形填充和资源清理。
- `PlayTestFixtures.CreatePlayer`：创建最小胶囊玩家，显式设置重力、碰撞和 Ground 层，不加载玩家 Prefab。

夹具生成的地形使用 32×32 纹理。`Sprite.OverridePhysicsShape` 的轮廓按纹理矩形左下角为原点、以像素为单位，实心瓦片范围为 `(0,0)..(32,32)`；修改 Tilemap 后显式执行 `ProcessTilemapChanges()`、`GenerateGeometry()` 和必要的 `Physics2D.SyncTransforms()`。

### 5.3 编写约束

- 不加载 `Level01` / `TeatScene`，不使用 `SceneManager` 切换正式关卡。
- 不通过 `Camera.main`、`GameObject.Find`、`FindObjectOfType` 或正式节点路径获取被测对象；从当前用例的 rig 取引用。
- 断言坐标由本用例生成的地形、门位置、碰撞尺寸计算，不引用正式地图坐标、瓦片数量或对象命名。
- 每个用例只声明需要的最小环境；地形开洞用例先停用 rig，完成瓦片和门位置配置后再激活，避免组件在半成品环境上执行。
- `UnityTearDown` 统一销毁根节点、Sprite、Texture、Tile 和物理材质，避免跨用例污染。
- 真实图像验证必须在有图形设备的环境单独运行；不能用结构断言冒充像素验证。

---

## 6. 已知问题

1. **ProjectBuilder 落后**
   仍生成旧版场景（5.625 相机、旧门位置、PortalHeight 3、无静态光带/粒子、无 carve 参数、无新排序层）。不要运行 Rebuild。

2. **遮罩裁剪异常**
   运行时截图中 Portal View 曾以整块着色画面叠加，未被 SpriteMask 裁成门洞；测试只校验遮罩节点/排序，不校验像素。

3. **静态光带不跟随运行时尺寸**
   `PortalHeight` 改变不会重设静态光带 scale 或粒子 shape；`hintBackOffset` 只影响 `HintLinePosition` 属性。

4. **`Portal view` 层未使用**
   TagManager 已加入，但 Portal View 仍使用 Portal A/B。

5. **开洞是运行时碰撞**
   残余 PolygonCollider2D 未使用 TerrainPhysicsMaterial，且不是烘焙资产。

6. **每帧捕获开销**
   两个 Portal Camera 每帧 Render + ReadPixels；`captureCamera.enabled=true` 可能让 URP 再自动渲染一次。

7. **Shader 构建剥离风险**
   `PortalHintBeam` 只通过 `Shader.Find` 使用，没有材质资产引用；Player 构建可能丢失。

8. **`carveTerrain` 开关**
   `false → true` 时，如果 carver 已存在且宽度未变，不会自动重新启用。

---

## 7. 维护约定

- 不要运行 `Platformer > Rebuild Level + Prefabs`；
- 不要随意移动场景中的 `Portal Hint` / `Portal Hint Particles`，它们的位置/缩放是最终视觉参数；
- 改门洞高度时同步检查：
  - 静态光带 scale.y = `PortalHeight + hintExtraHeight`；
  - 粒子 shape；
  - 测试期望；
- 改传送/开洞/相机后运行完整 PlayMode；
- 改排序层时同时检查：
  - Portal View 的排序层；
  - SpriteMask 的 front/back 排序层；
  - 静态光带的 `Portal light band` 层；
- 新增场景/资源时保留 `.meta`，避免 GUID 漂移。
