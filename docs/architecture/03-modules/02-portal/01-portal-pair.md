---
name: portal-pair-controller
description: PortalPair 的参数、门运动快照、运行时状态、Unity 生命周期和跨系统 API。
when_to_use: 修改双门协调、放门调度、门碰撞箱、透明仲裁或传送入口时使用。
source: Assets/Scripts/PortalPair.cs @ 71bdb0e
---

# PortalPair 总控

PortalPair 挂在一对 Portal A、Portal B 的父节点上，是传送门规则的唯一协调者。它自己参与 Unity 生命周期并持有场景引用；连续表面求解这类不需要独立生命周期的逻辑则放进纯 C# 子系统。不要把同样的冷却、透明选择或捕获刷新分别复制到两扇门里，否则双门状态会失去唯一仲裁者。

源码：[PortalPair.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/PortalPair.cs)。

```csharp
[DefaultExecutionOrder(-100)] // Awake 先准备引用；FixedUpdate 也先于默认玩家外壳
public class PortalPair : MonoBehaviour { }
```

## 配置集中在门对上

以下是声明处默认值，场景 Inspector 覆盖值仍以 `.unity` 为准。`PortalHeight` 不是第三个独立配置，它始终由上下遮罩距离派生，避免门洞、薄碰撞箱和放门长度各说各话。

```csharp
Transform player = null;                 // 传送、遮罩和透明评分共同参照
float playerEyeOffset = 0.4f;            // 玩家中心到眼睛的世界高度
PlayerControlManager playerControl = null; // 留空时从跟随相机或场景解析

float teleportCooldown = 0.25f;          // 秒；0 表示不建立冷却
bool preserveVelocity = true;            // 同时决定是否保留剩余跳跃驱动
float gateThickness = 0.05f;             // 薄碰撞箱法向厚度，最小 0.001
float gateContactOffset = 0.04f;         // 碰撞箱向开口反方向后移
float exitMargin = 0.03f;                // 中心点越过出口外表面的额外边距

float maskTopOffset = 1.5f;              // 上遮罩本地 Y 偏移
float maskBottomOffset = -1.5f;          // 下遮罩本地 Y 偏移
float PortalHeight => Mathf.Abs(maskTopOffset - maskBottomOffset);

bool useDynamicSize = false;             // false 用固定捕获尺寸
Vector2 cameraSizeMultiplier = new Vector2(1.2f, 2f); // 主相机宽、高倍率
float captureWidth = 50f;                // 静态世界宽度
float captureHeight = 50f;               // 静态世界高度

float approachNormalWeight = 1f;         // 开口法向评分权重，运行时取非负
float approachTangentWeight = 1f;        // 门面切向评分权重，运行时取非负
float approachBackPenalty = 10f;         // 背面固定惩罚，运行时取非负

float placementSurfaceOffset = 0.1f;     // 放门后沿法线离墙距离
float placementModeAngleN = 30f;         // 双模式角度阈值，限制在 0~90°
float placementMissDistanceFallback = 50f; // 无法从相机求射程时的未命中距离

float oppositeHitFlashDuration = 0.18f;  // 异色命中闪光时长
float oppositeHitFlashStrength = 0.16f;  // 条纹最大混合强度
float oppositeHitFlashBrightness = 0.12f; // 门颜色叠加亮度
float oppositeHitNoiseScale = 7f;        // 噪音缩放
float oppositeHitNoiseSpeed = 1.8f;      // 噪音速度
float oppositeHitStripeScale = 28f;      // 条纹密度
float oppositeHitStripeSpeed = 4f;       // 条纹速度

bool carveTerrain = true;                // 是否启用局部地形开洞
float carveWidth = 0.5f;                 // 沿开口反方向的开洞纵深
float carveFrontMargin = 0.1f;           // 向开口方向的额外扩展
float carveTopMargin = 0.12f;            // 顶边下缩，保留支撑条
```

## 门运动快照

PortalFrameState 把一个物理步内需要共享的位姿和速度放在一起。角度来自门根节点的世界 Z 旋转，FacingSign 朝左为 -1、朝右为 +1。Right、Tangent 和 Opening 都从同一角度推导，扫掠与动量计算因此不会各用一套坐标轴。

```csharp
struct PortalFrameState
{
    public Vector2 Position;        // 门根节点世界位置
    public float Angle;             // 世界 Z 欧拉角，单位为度
    public float FacingSign;        // Left=-1，Right=+1
    public Vector2 LinearVelocity;  // 本物理步位移除以 fixedDeltaTime
    public float AngularVelocity;   // DeltaAngle 除以 fixedDeltaTime，度/秒

    public Vector2 Right => DirectionFromUp(Angle - 90f);
    public Vector2 Tangent => DirectionFromUp(Angle);
    public Vector2 Opening => DirectionFromUp(Angle + FacingSign * -90f);

    static Vector2 DirectionFromUp(float angle)
    {
        float rad = angle * Mathf.Deg2Rad;
        return new Vector2(-Mathf.Sin(rad), Mathf.Cos(rad));
    }

    public static PortalFrameState Lerp(PortalFrameState from,
        PortalFrameState to, float t)
    {
        return new PortalFrameState
        {
            Position = Vector2.LerpUnclamped(from.Position, to.Position, t),
            Angle = Mathf.LerpAngle(from.Angle, to.Angle, t), // 走最短角路径
            FacingSign = t < 0.5f ? from.FacingSign : to.FacingSign,
            LinearVelocity = Vector2.LerpUnclamped(from.LinearVelocity, to.LinearVelocity, t),
            AngularVelocity = Mathf.LerpUnclamped(from.AngularVelocity, to.AngularVelocity, t)
        };
    }

    public Vector2 PointVelocity(Vector2 point)
    {
        Vector2 r = point - Position;
        float w = AngularVelocity * Mathf.Deg2Rad; // 转成弧度/秒
        return LinearVelocity + new Vector2(-w * r.y, w * r.x); // v + ω×r
    }
}
```

PortalMotion 是快照的所有权包装。显式重定位通过 `NotifyPortalRelocated` 标记，未走通知的大幅 Transform 改写也有位移阈值兜底；命中插值的细节放在下一篇。

```csharp
sealed class PortalMotion
{
    public CaptureDisplayGroup Group;       // 对应门显示组
    public Rigidbody2D Body;                // Kinematic 门碰撞刚体
    public PortalFrameState Previous;       // 上一物理步
    public PortalFrameState Current;        // 当前物理步
    public bool HasPrevious;                // 是否已有可比较的基线
    public bool RelocationPending;          // 显式瞬移等待下一步消费
    public bool DiscontinuousThisStep;      // 本步禁止连接旧新位置扫掠
}

float relocationDistance = Mathf.Max(8f, Group.PortalHeight * 4f);
// 位移超过该值也视为瞬移；瞬移帧速度清零，只检查当前门洞。
```

## 运行时状态与连接语义

```csharp
float _cooldown;                         // 剩余秒数
CaptureDisplayGroup _cooldownEntry;      // 上次入口门，冷却判断中豁免它
bool _forceCapture;                      // LateUpdate 双门重拍请求
CaptureDisplayGroup _automaticViewSource; // 自动透明仲裁的上一帧基准门
Vector2 _previousPlayerPosition;         // 玩家扫掠线段起点
int _observedPlayerRevision;             // 区分连续位移与重生/瞬移
bool _hasPlayerBaseline;                 // 无基线时只记录，不扫掠

bool IsLinked => IsPortalActive(A) && IsPortalActive(B);
// 只有双门 GameObject 与组件都有效时才开启门碰撞箱和持续捕获。
```

SelectedPortal 非空时透明仲裁服从手动选择；ClearSelectedPortal 恢复自动评分。连接建立会先重拍再播放连接渐显，连接断开则回到单门程序纹理。单门 OnEnable/OnDisable 通过 PortalPair 登记地形和重算连接，不自行决定整对门是否可用。

## 生命周期就是协作契约

```csharp
void Awake()
{
    CacheGroups(); EnsureGates(); EnsureTerrainCarver();
    PushPlayerToGroups(); PushViewSettingsToGroups();
    IgnorePlayerBodyCollision();          // 玩家与门用层黑名单隔离
    _placementSystem = new PortalPlacementSystem(this);
    _projectileSystem = GetComponent<PortalProjectileSystem>();
}

void Start()
{
    // 重复缓存与下发，确保双门 Awake 已完成。
    ApplyFacingStates(A, B);
    SyncPortalLinkState(); UpdateViewTransparency(true);
}

void FixedUpdate()
{
    SampleMotion(A); SampleMotion(B);
    SyncGateBody(A); SyncGateBody(B);      // 有变化再 SyncTransforms
    RefreshTerrainIfEnabled();
    EstablishPlayerBaselineOrSweep();      // PositionRevision 跳变只重建基线
}

void Update()
{
    SyncPortalLinkState(); RebindChangedPlayer(); TickCooldown();
    PushViewSettingsToGroups(); SyncTerrainCarver();
}

void LateUpdate()
{
    UpdateGateSizes(); UpdateViewTransparency();
    if (_forceCapture) RefreshCaptures();  // 两台相机重拍后重做半屏
}
```

EnsureGate 创建非 Trigger 的 BoxCollider2D 与 Kinematic Rigidbody2D，碰撞箱尺寸为 `(gateThickness, PortalHeight)`，本地 X 偏移为 `-FacingSign * gateContactOffset`。门对象放入 Snapshot 层 8，玩家层写入双门 `excludeLayers`；玩家身体也排除 Snapshot 层。这里不用 `Physics2D.IgnoreCollision`，因为门碰撞箱禁用再启用会重置那种成对忽略。

## 对外入口不要绕错层

```csharp
bool TryPlacePortal(CaptureGroupSide side, Vector2 origin, Vector2 mouseTarget);
// 当帧完成射线与放门，独立发射子弹；返回值只表示放门是否成功。

void NotifyPortalRelocated(CaptureDisplayGroup portal);
// 只标记 RelocationPending，下一步不会把瞬移前后连成扫掠走廊。

void NotifyPortalsRelocated();             // 同时标记双门瞬移
void RequestCaptureRefresh();              // 只置 _forceCapture，LateUpdate 执行
void RefreshCaptures();                    // 双门 CaptureNow，再分别 ApplyHalfCrop
void SetPortalTerrainState(CaptureDisplayGroup group, bool open);
void SelectPortal(CaptureDisplayGroup portal); // 仅接受本门对的 A/B
void ClearSelectedPortal();
CaptureDisplayGroup SelectedPortal { get; }
Vector3 PlayerEye { get; }
bool IsTeleportCoolingDown { get; }
bool IsLinked { get; }
```

放门系统还会通过 `GetGroup`、`IsCellCarvedByOtherPortal`、`IsForeignGate`、`GetPortalSurfaceSides` 和 `GetPortalSurfaceSidesAtPoint` 查询门对状态。它们是用来集中解释“哪个碰撞体属于哪扇门、哪格被另一门开洞”的，不应由放门算法自行猜场景层级。

透明评分集中在 PortalPair，是因为只有同时看到双门评分，才能让 source 始终不透明，并用 partnerScore 缩短 target 的实际衰减距离，消除自动交换时的视觉跳变。具体公式见下一篇之后的成像专题。

上一篇：[传送门系统导航](README.md) · 下一篇：[扫掠、动量与冷却](02-sweep-teleport.md)
