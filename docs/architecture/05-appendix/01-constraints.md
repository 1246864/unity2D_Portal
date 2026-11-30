---
name: hard-constraints
description: 修改输入、玩家、传送门、相机、工程和测试前必须核对的 73 条契约与历史教训。
when_to_use: 设计改动、实现功能或审查是否破坏既有行为时逐条检索。
source: main @ 71bdb0e；原稿汇总项目 memory、.trae/documents 与源码注释
---

# 硬约束清单

这些条款保护的是跨模块契约，不是编码偏好。修改前可按编号检索；新增约束时应同步更新。少数条款记录了已被后续实现替代的过程方案，下文明确标为“历史”，不得据此改写当前架构。

## 输入与总控

原始输入和复合镜像必须有单一口径，否则玩家、门和相机会各自保存一份互相冲突的状态。

```csharp
// 01 玩家输入、摄像机管理和输入反转统一封装到 PlayerControlManager；
//    其他模块只调用公开 API，不直接操作设备输入或摄像机内部状态。
// 02 传送门逻辑由 PortalPair 统一管理；输入反转、相机镜像等只经 PlayerControlManager，
//    不直接改玩家或相机内部状态。
// 03 PortalPair 不得分散调用镜像、输入和精灵操作；同向门必须一次调用
//    ApplySameFacingPortalTeleport 完成复合协调。
```

实现入口见 [PlayerControlManager.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/PlayerControlManager.cs) 和 [PortalPair.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/PortalPair.cs)。

## 玩家系统

双动作系统把主观控制和物理惯性分开。外壳持有跨系统状态，才能避免交接时速度、接触缓存和输入权限被重置。

```csharp
// 04 保留 PlayerActionSystem 与 PhysicsActionSystem 两个独立模块；
//    外壳统一协调接触状态和 Exit → 替换引用 → Enter，禁止破坏边界。
// 05 横向与纵向速度完全解耦。inputSpeedLimit 只限制 AD 继续增速；
//    外部超速横向动量不硬截断，只允许减速或反向，且不影响 Y。
// 06 普通跳高固定 6.2 格，墙跳固定 4.8 格。禁止 Dash 和持续抓墙；
//    保留墙滑并逐渐恢复正常下落。墙跳不限同墙次数，用较低高度和离墙方向锁抑制无限上爬。
// 07 跳跃离地 0~0.3 秒方向权限完整，0.3~0.8 秒线性降至 0，之后无方向控制；
//    非跳跃直接坠落 0.3 秒后完全失去方向控制；落地立即恢复完整控制。
// 08 高速横向/斜向撞墙缓存撞墙前 X 速度，贴墙保留 0.1 秒；
//    期间离墙只恢复一次缓存 X，到期清除。
// 09 无高速缓存时，上升或下降按住朝墙方向立即切到玩家控制；
//    下降按 Space 触发墙跳，上升按跳不得触发墙跳缓冲。
// 10 控制模式贴墙时松开按键立即切回物理系统；墙滑 Y 制动在 0.3 秒淡出，
//    X 不做额外插值。
// 11 跳跃触发的上升期间暂停蹭墙检测，让角色沿墙上滑；
//    到顶点或接触传送门后立即恢复监测。
// 12 门对门传送碰撞瞬间不得切到玩家控制系统，不得重置空中权限或触发墙滑。
// 13 身体只用 edgeRadius = 0 的平底圆头 PolygonCollider2D；
//    禁止胶囊或额外独立矩形箱，平直脚底用于防止边缘滑落。
// 14 重生只清跳跃缓冲、土狼时间和接触缓存，不清持续水平输入；
//    修改时需注意重生后的输入一致性。
// 15 头顶圆弧碰到天花板倒角时自动横向纠偏，以蹭墙方式继续上升；
//    平天花板不得擅自触发横移。
// 16 镜像传送只翻 SpriteRenderer.flipX，不改玩家旋转、缩放或物理空间。
```

细节见 [PlayerController2D.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/PlayerController2D.cs)。

## 传送门、放门与子弹

门可自由移动，所以 Transform、碰撞、动量和开洞必须围绕同一物理步快照协作。子弹是表现系统，不得反向决定门是否成功放置。

```csharp
// 17 门支持任意位置、任意角度自由移动。所有系统读取 PortalPair 每物理步的唯一快照；
//    禁止各自直读造成姿态不一致，任何重定位必须 NotifyPortalRelocated。
// 18 移动门采用局部增量开洞并复用残余碰撞体；
//    禁止每帧遍历整张 Tilemap 或反复销毁、创建碰撞体。
// 19 自由移动门必须有相对运动扫掠，不能只靠 OnCollisionEnter2D，避免高速漏检。
// 20 速度传递必须包含门自身线速度和角速度，出口按接触点的实际门速度计算。
// 21 快照常驻 GPU，Portal View 直接采 RenderTexture；
//    禁止 ReadPixels/Texture2D.Apply 形成 GPU → CPU → GPU 往返。
// 22 未打通的噪音纹理与已打通捕获画面必须共用对半裁剪，避免越界显示。
// 23 玩家中心必须落在出口外表面安全距离之外。PortalPair 不直接操作刚体速度，
//    当前通过 PlayerController2D.SetPortalExitVelocity 提交出口运动。
// 24 高速下落动量禁止单步截到 maxFallSpeed，只能通过额外阻尼逐渐回落。
// 25 背面地形裁剪至少保留 0.12 单位顶部支撑条，避免门后地面完全失去站立碰撞。
// 26 使用常驻门洞加可开关补墙碰撞体。只在激活、移动、旋转或尺寸变化时裁剪；
//    玩家进出正面只切补墙 enabled，禁止反复恢复并重切整张 Tilemap。
// 27 补墙启用必须有重叠保护；玩家仍在区域内时等待离开后再启用，避免弹开或卡住。
// 28 高速穿门统一门后判断，避免从背面高速通过时发生碰撞或错误传送。
```

早期条款 29 曾要求把门枪、光束和生成全部写进 PortalPair，这是历史集中式方案。当前 PortalPair 仍统一协调服务并只接收发射起点与鼠标目标、不读鼠标，但具体放门和子弹已委托 `PortalPlacementSystem`、`PortalProjectileSystem`；不得借条款 29 把子系统重新合并。无需额外枪械、弹道或准星视觉。

```csharp
// 30 子弹使用圆形预制体，由 PortalPair 协调、PortalProjectileSystem 管理对象池；
//    同一池支持多次射击和红蓝门。
// 31 子弹视觉与放门逻辑解耦；放门当帧完成，不等待子弹抵达。
// 32 对象池默认预热 8 个实例，最大保留 64 个闲置实例。
// 33 子弹有独立短寿命拖尾、长寿命随机残留和撞墙粒子；
//    支持双正弦轨迹及距离相关的颜色、透明渐变。
// 34 双正弦采样点各有生命周期，按生成顺序到期移除，形成跟随头部的拖尾。
// 35 两条正弦曲线宽度固定 0.02、0.05，相位反向滚动；
//    颜色在 1~3 单位距离从透明渐变到目标提亮色。
// 36（历史）早期要求短寿命悬浮粒子固定白色；当前 PortalProjectile.Launch
//    会按目标色的提亮色设置 trailParticles，不得再把固定白色当成现行行为。
// 37 撞墙粒子与地图、门检测箱碰撞；锥形定向发射沿射击方向朝墙，
//    支持首次高弹性、后续低弹性的衰减。
// 38 撞墙爆炸在距离线段终点固定距离处提前触发，禁止贴墙爆炸。
// 39 沿途播撒悬浮小粒子，击墙后生成更多带重力的大粒子。
// 40 用 IPortalPlacementSurface 定义表面资格。普通碰撞体与 Tilemap 都可接入；
//    未实现接口的普通表面默认允许，无法解析的 Tilemap 瓦片默认禁止。
// 41 门自动离墙悬浮 0.1 世界单位；参数开放 Inspector 并有中文说明。
// 42 以命中点为中心，沿法线 +90° 的切线向两侧各搜集 1 + (int)PortalHeight 格，
//    斜坡同规则。连续可放、法线一致、相邻且无遮挡的长度必须 >= PortalHeight；
//    通过后沿切线偏移门中心，保留原法线和 0.1 离墙距离；
//    子弹终点与撞墙粒子仍用原始命中点。
// 43 连续表面检测排除被另一门地形裁剪的格子，只累计未裁剪且可放的格子。
// 44 异色门直接命中按灰砖处理：放置失败，不关闭或移动门，只保留命中表现。
// 45 同色重放先预检连续表面：延伸遇到同色门就关闭它并恢复地形；
//    未遇到且长度足够则关闭旧门；长度不足直接失败且旧门不变。
// 46 异色闪光由子弹撞墙回调触发，在撞墙粒子播放瞬间执行；
//    禁止射线检测当帧立即闪光。
// 47 每扇门的异色闪光时长、条纹强度、亮度、噪音缩放/速度、条纹密度/速度，
//    全部由 PortalPair 集中开放到 Inspector，不在 CaptureDisplayGroup 另存配置。
// 48 同色冷却归 PlayerControlManager，A/B 独立缓存并中文化；
//    有效射击无论命中、未命中或放置失败都计时，无效方向不占冷却，0 表示关闭。
```

相关实现见 [PortalPlacementSystem.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/PortalPlacementSystem.cs)、[PortalProjectileSystem.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/PortalProjectileSystem.cs) 和 [PortalTerrainCarver.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/PortalTerrainCarver.cs)。

## 透明仲裁

```csharp
// 49 同一对门最多一扇应用透明效果。判定不能只看纯距离，必须结合朝向、切向偏移、
//    背面惩罚和双门接近评分动态调整衰减阈值，避免双门同时接近时透明跳变。
```

## 相机系统

相机传送保存的是“相机相对玩家”的位姿，而不是另算一个出口世界角。这样连续传送和玩家回正才能共享同一套相对状态。

```csharp
// 50 跟随抽象为可插拔 CameraBehavior2D，支持分镜、固定镜头等扩展。
// 51 相机镜像状态与持续跟随逻辑隔离，允许安全重构普通跟随代码。
// 52 followPlayerTeleport 默认 true；关闭时跳过传送瞬间的相机位姿、投影镜像和持久输入反转。
// 53 传送参数封装为不可变 CameraTeleportRequest，一次传相对矩阵与镜像规则；
//    禁止分散 pending 参数，也禁止无请求时直接改相机状态。
// 54 PortalPair 必须使用实际受控相机的相对矩阵，禁止用单位矩阵伪造缺失相机位姿。
// 55（历史）曾要求镜像后 _cameraAngleVelocity 保持不变；当前字段与规则见 60，
//    不得继续按旧称或旧行为实现。
// 56 镜像位置在旧玩家局部系只反射相对位置 X；禁止改用世界 X、相机局部 X 或门局部 X。
// 57 相机不单独计算门出口角，只保留相对玩家位姿，待玩家到出口后映射到新世界矩阵。
// 58 同向门不另加出口角补偿；按请求处理相对旋转镜像，局部 X 位置与投影水平翻转独立，
//    不得重复补偿。
// 59 请求延迟到 LateUpdate 消费，确保玩家位姿先完成，普通跟随不覆盖传送结果。
// 60 同向门相对角取反，并同步取反当前 _relativeAngleVelocity，避免连续传送角度偏差。
// 61 镜像统一在旧玩家局部系反射相对位置、旋转、相对角速度和前瞻；
//    跟随速度用统一 VectorTransform，禁止第二次局部翻转。
// 62 回正基于相机与玩家相对角；玩家每帧回正先同步相对角再平滑，禁止直接追世界角。
// 63 连续传送禁止回正首帧硬对齐相机角或清零角速度，必须保留映射后的运动状态。
```

当前实现见 [CameraController2D.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/CameraController2D.cs) 和 [CameraFollow2D.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/CameraFollow2D.cs)。

## 工程、编辑器与测试

```csharp
// 64 核心可调参数开放 Inspector，所有开放字段用 InspectorNameAttribute 加中文标题，
//    由自定义 Drawer 渲染；禁止拿 Tooltip 当字段翻译。
// 65 ProjectBuilder 已落后，禁止执行 Rebuild，避免旧参数覆盖主场景。
// 66 光带呼吸频率需同步修改 Shader 默认值和 C#；C# 字段用 NonSerialized 防旧值覆盖。
// 67 测试由共享夹具自建玩家、相机、门和 Tilemap；
//    禁止固定场景、全局对象查找或 AssetDatabase 资源依赖。
// 68 功能分支合入 main 必须保留分支拓扑的合并提交；
//    禁止 fast-forward 改写历史，原始提交应完整保留。
```

测试夹具位于 [PlayTestFixtures.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Tests/PlayMode/PlayTestFixtures.cs)。条款 68 是历史合并契约，本次文档任务没有执行任何 git 写操作。

## 历史教训

```csharp
// 69 只改 C# 默认值不会覆盖已存在组件的 Inspector 序列化旧值；
//    需要代码统一控制的字段应 NonSerialized，或显式同步场景值。
// 70 门朝向切换使用全量打表的四分支直接赋值，禁止拆成易残留状态的多层抽象。
// 71 半屏切换每次重新计算 X 偏移，禁止沿用旧偏移，否则动态换向视觉异常。
// 72 出口动量丢失的根因是玩家落在出口碰撞箱内，冷却期物理解算清速度；
//    必须放到出口外安全距离。
// 73 Unity 2022.3 原生 InspectorNameAttribute 只支持枚举值；
//    普通字段中文标题必须依赖自定义 InspectorNameDrawer。
```

上一篇：[里程碑与近期修缮](../04-evolution/02-milestones.md) · 下一篇：[参数索引](02-parameters-index.md)
