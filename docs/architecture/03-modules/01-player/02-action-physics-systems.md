---
name: player-action-physics-systems
description: 玩家双动作系统的独占 Tick、横向与墙滑公式、空中权限、高速接触缓存和接触纠正算法。
when_to_use: 修改地面或空中移动、墙滑、动量保留、台阶爬升、倒角纠偏或动作系统交接时使用。
source: Assets/Scripts/PlayerController2D.cs @ 71bdb0e
---

# 双动作模块 PlayerActionSystem / PhysicsActionSystem

这两个私有嵌套类共享外壳的参数和接触状态，但从不同时求解运动。这样拆不是为了增加状态机层次，而是让“主观地面与推墙控制”和“空中、跳跃与动量保留”各自内聚，同时避免交接时丢掉缓存。

源码：[PlayerController2D.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/PlayerController2D.cs)

## 独占运动与固定交接

外壳统一拥有配置、输入、地墙探测、缓存、计时和切换决定。动作系统只在 `Tick` 中求解，`Enter`、`Exit`、`OnTeleport` 只整理自己的状态；传送和重生可以由外层公开入口写位置或速度，但它们不是第三套并行运动系统。

```csharp
abstract class ActionSystem
{
    protected readonly PlayerController2D Owner;
    protected Rigidbody2D Body => Owner._rb;
    public virtual void Enter() { }
    public virtual void Exit() { }
    public virtual void OnTeleport() { }
    public abstract void Tick(float dt);
}

void SwitchActionSystem(ActionSystem next)
{
    if (_activeActions == next) return;
    _activeActions.Exit();  // 先完整退出旧系统
    _activeActions = next;  // 再替换唯一引用
    _activeActions.Enter(); // 最后进入新系统
}
```

Player 的 Enter、Exit、OnTeleport 都重置墙滑；Physics 的 Enter 重置空中与跳跃状态，OnTeleport 只取消墙监测暂停。起跳由外壳仲裁，切到 Physics 后可额外调用 `StartJump` 设置初速度，但本物理步仍只有当前系统的一次 Tick。

```csharp
// FixedUpdate 的顺序表达
TickTimers(dt);
ProbeContacts();
TickContactTimers(dt);
if (!TryConsumeBufferedJump()) ResolveActionSystem(); // 起跳优先于交接
_activeActions.Tick(dt);
RespawnIfFallen();
VelocityBeforePhysics = _rb.velocity; // 保存给碰撞回调和下一步撞墙锁存
```

## Player 的地面、斜坡与墙滑

Player 先求本步 `vx`。在足够平坦的地面成功找到台阶时，它直接应用接触纠正、写入 `(vx, 0)`、重置墙滑并返回。普通地面斜坡把 X 转成贴坡 Y，平地 Y 归零；离地时才继续判断主观推墙和墙滑。

```csharp
float vx = Owner.CalculatePlayerHorizontalSpeed(currentVelocity.x, input, dt);
if (Owner.IsGrounded && Owner._groundNormal.y >= 0.9f &&
    Owner.TryFindStepUp(vx, dt, out Vector2 stepRoot))
{
    Owner.ApplyContactCorrection(stepRoot); // 同时抬高根节点并前进
    Body.velocity = new Vector2(vx, 0f);
    ResetWallSlide();
    return;
}
float slopeRise = -Owner._groundNormal.x /
                  Mathf.Max(0.0001f, Owner._groundNormal.y);
vy = vx * slopeRise; // 仅用于 normal.y > 0.3 且 |normal.x| > 0.02 的地面斜坡
```

墙滑要求离地、有墙、`velocity.y <= 0`，并且输入朝墙且乘积大于 `0.01`。初始 cap 为 `wallSlideStartSpeed = 4`，在 `wallSlideTime = 1.2s` 内线性恢复到 `maxFallSpeed = 24`；时间为 0 时直接使用最终上限。

```csharp
bool pushing = !Owner.IsGrounded && Owner._wallDirection != 0 &&
               Body.velocity.y <= 0f && input * Owner._wallDirection > 0.01f;
float remaining = duration > 0f ? Mathf.Clamp01(_wallSlideTimer / duration) : 0f;
float cap = Mathf.Lerp(Owner.maxFallSpeed, Owner.wallSlideStartSpeed, remaining);
```

## 共享横向公式与 24 的真实含义

地面与空中都先得到候选值，再经过 `LimitHorizontalInputAcceleration`。空中无输入或无权限时保留当前 X；同向已经超过目标跑速时也不主动刹回跑速。普通空中分支随后施加水平阻尼，撞墙缓存和离墙单次恢复不经过这项阻尼。

```csharp
float CalculatePlayerHorizontalSpeed(float currentX, float input, float dt)
{
    float target = input * moveSpeed; // moveSpeed = 9
    float rate = Mathf.Abs(input) > 0.01f ? groundAcceleration : groundDeceleration;
    float candidate = Mathf.MoveTowards(currentX, target, rate * dt); // 加/减速度均为 100
    return LimitHorizontalInputAcceleration(currentX, candidate);
}

float CalculateAirHorizontalSpeed(float currentX, float input, float authority, float dt)
{
    if (Mathf.Abs(input) <= 0.01f || authority <= 0f) return currentX;
    float target = input * moveSpeed;
    if (currentX * input > 0f && Mathf.Abs(currentX) > Mathf.Abs(target)) return currentX;
    float candidate = Mathf.MoveTowards(currentX, target, airAcceleration * authority * dt); // 65
    return LimitHorizontalInputAcceleration(currentX, candidate);
}

float LimitHorizontalInputAcceleration(float currentX, float candidateX)
{
    bool reject = Mathf.Abs(candidateX) > inputSpeedLimit && // inputSpeedLimit = 24
                  Mathf.Abs(candidateX) > Mathf.Abs(currentX);
    return reject ? currentX : candidateX; // 已有超速仍可减速或反向
}

float ApplyPhysicsHorizontalDeceleration(float currentX, float dt)
    => Mathf.MoveTowards(currentX, 0f, physicsHorizontalDeceleration * dt); // 默认 12
```

这个限制只拒绝 AD 在 24 以上继续增大 `|X|`，不限制 Y、跳跃助推、传送速度或外部物理动量，也不是对刚体总速度的 Clamp。

## 空中权限与墙滑 Y

跳跃离地后，`airControlFullTime = 0.3s` 内权限完整，到 `jumpAirControlEndTime = 0.8s` 线性降为零。非跳跃直接坠落只有前 0.3 秒完整权限，之后立即归零；回到 Player 的地面控制时，对外权限恢复为 1。

```csharp
if (_airborneTime <= Owner.airControlFullTime) return 1f;
if (!_jumpAirControl) return 0f;
float endTime = Mathf.Max(Owner.airControlFullTime, Owner.jumpAirControlEndTime);
if (endTime <= Owner.airControlFullTime) return 0f;
return 1f - Mathf.InverseLerp(Owner.airControlFullTime, endTime, _airborneTime);
```

普通墙滑和同墙松键淡出共用下面的 Y 修正。末尾补回 `gravityStep`，是在给 Unity 随后的原生重力积分预留空间，不能删掉，也不能让两条路径各写一套公式。

```csharp
float gravityStep = Mathf.Abs(Physics2D.gravity.y * Body.gravityScale) * dt;
float desiredY = Mathf.MoveTowards(currentY, -cap, gravityStep);
return desiredY + gravityStep;
```

只有从有效 Player 墙滑退出、仍是同一面墙、输入回到中性且仍在下降时，外层才在 Player Exit 前保存 cap 并启动 `wallSlideReleaseFadeTime = 0.3s` 淡出。落地、离墙、换墙、任何方向输入或转为上升都会清除它；反向输入和上升退出不会新建淡出，X 不做额外插值。

```csharp
float weight = Mathf.Clamp01(_wallSlideFadeRemaining / wallSlideReleaseFadeTime);
float brakedY = CalculateWallSlideVerticalVelocity(currentY, _wallSlideFadeCap, dt);
float nextY = Mathf.Lerp(currentY, brakedY, weight);
```

## 高速落地与撞墙缓存

新地面接触时，若当前是 Physics 且落地瞬间 `|velocity.x| > inputSpeedLimit`，就设置 `_delayLandingHandoff`。这里是严格大于 24。`groundContactTime < highSpeedContactRetentionTime` 时继续保持 Physics，到 `0.1s` 后才可切回 Player；保留期只按 `physicsHorizontalDeceleration` 衰减 X，不改 Y，也不施加额外力。普通速度落地立即恢复 Player。接地会优先清掉墙面 X 缓存和墙滑淡出。

撞墙缓存读取的是物理步开始记录的 `VelocityBeforePhysics.x`，因为碰撞解算可能已经清零当前 X。只有新探测到墙、没有现存缓存或待恢复动量、保留时间大于 0，并且撞墙前速度确实朝墙且超过 24，才锁存 X。

```csharp
float approachX = VelocityBeforePhysics.x;
bool newHighSpeedWall = !_hasWallMomentumCache && !_hasPendingWallMomentum &&
    _wallDirection != 0 && _wallDirection != _previousWallDirection &&
    highSpeedContactRetentionTime > 0f &&
    approachX * _wallDirection > inputSpeedLimit; // 朝墙且严格大于 24
```

即使撞墙前是 Player，新高速撞墙也先切 Physics。缓存有效时当前 X 被强制为 0，普通空中输入不改写 X，也不套用普通墙滑 Y cap。只有仍朝该墙输入且 `velocity.y < -wallSlideStartSpeed`（默认低于 -4）时，才施加向上的 `highSpeedWallBrakeAcceleration = 380` 力；不推墙不会制动，缓存存在时主观推墙也不能抢回 Player。

真正离开同一面墙时，本物理步生成一次性待恢复标记，Physics 把锁存的撞墙前 X 单次赋值回刚体并保留当前 Y，不叠加也不重复恢复。换墙只清缓存、不恢复旧 X；同墙到期后清缓存，若仍朝墙输入可在同一步切 Player；落地、跳跃或传送按各自清理规则提前清除缓存。

## 接触探测与两类位置纠正

地面 BoxCast 使用身体完整宽度，只接受 `normal.y > 0.3` 的向上表面；Physics 正在跳跃时忽略旧地面接触。墙面 BoxCast 使用 Bounds 的 70% 宽高和 `wallCheckDistance = 0.12`，先右后左；法线明确时要求 `|normal.x| > 0.5`。两者都使用 `groundMask & ~portalContactMask`，所以门碰撞不能触发接地、墙滑、交接或高速缓存。

低台阶只在平地移动中尝试，`maxStepUpHeight = 0.2`。实现先探测迎面竖直障碍，再向下找同一碰撞体的平坦顶面，随后检查头顶爬升路径和目标完整身体空间。成功目标是本步前进位置加 `stepHeight + SupportClearance` 的抬高，修正后速度为 `(vx, 0)`；失败不动位置。它不提供二段跳、持续吸附或额外向上速度，也不经过 `TeleportCore`，因此不改变 `PositionRevision`、跳跃进度或动作系统。

上升倒角纠正使用平底圆头身体的 16 段头顶圆弧所对应的 CircleCast，只接受带明显横向分量的斜向下表面，平天花板不会触发。每次横向增量 `HeadCorrectionIncrement = 0.02`，逐步选最小安全偏移，最大 `headCorrectionMaxDistance = 0.24`；候选位置在修正前和本步上升后都必须有完整身体空间。

```csharp
const int HeadArcSegments = 16;              // 圆头碰撞体用 16 段近似
const float HeadCorrectionIncrement = 0.02f; // 每次尝试横移 0.02
float headCorrectionMaxDistance = 0.24f;     // 最大累计横移 0.24
float maxStepUpHeight = 0.2f;                // 低台阶高度上限
```

上一篇：[玩家外壳](01-controller-shell.md) · 下一篇：[玩家总控](03-control-manager.md)
