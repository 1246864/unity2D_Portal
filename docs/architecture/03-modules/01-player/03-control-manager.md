---
name: player-control-manager
description: PlayerControlManager 的设备输入独占、放门分发、同色冷却、输入反转和同向门相机镜像协调。
when_to_use: 修改键鼠输入、玩家切换、鼠标放门、发射冷却、投影镜像或同向门传送表现时使用。
source: Assets/Scripts/PlayerControlManager.cs @ 71bdb0e
---

# 玩家总控 PlayerControlManager

PlayerControlManager 是设备输入与主相机控制的门面。它不把移动公式搬进自己，也不替 PortalPair 判断能否放门；它负责采集当帧输入、找到目标玩家、分发射击，并在同向门传送时把相机、输入和精灵的镜像操作一次协调完。

源码：[PlayerControlManager.cs](file:///d:/HuaweiMoveData/Users/jiang/Desktop/编程文件/DeepSeekHarness/unity2D_Portal/Assets/Scripts/PlayerControlManager.cs)

```csharp
[ExecuteAlways]                  // 编辑模式也响应 OnValidate
[DisallowMultipleComponent]
[RequireComponent(typeof(Camera))]
public class PlayerControlManager : CameraController2D

public PlayerController2D player = null; // 留空时按相机目标和场景解析
public PortalPair portalPair = null;     // 其 player 必须与目标玩家一致
public float sameColorShotCooldown = 0.5f; // A/B 独立计时，0 表示不限制
```

## 原始输入只能在这里采集

A/D、Space、鼠标位置、滚轮和鼠标按键的 `Input` 读取都集中在这个类。其他模块应使用这里或玩家外壳提供的输入接口，不要各自再读一次设备状态。程序接管期间，`SubmitDeviceInput` 不会覆盖外部移动命令；总控也保留 `SetMoveInput`、`ClearManualInput`、`JumpPressed`、`JumpReleased` 作为程序输入转发入口。

Update 只在运行模式执行。它先捕获鼠标和 A/D 按住状态，再更新临时反转、解析玩家、分发鼠标放门，最后只计算一次水平值并提交 Space 的按下与松开边沿。

```csharp
void Update()
{
    if (!Application.isPlaying) return;
    CaptureMouse();
    bool leftHeld = Input.GetKey(KeyCode.A);
    bool rightHeld = Input.GetKey(KeyCode.D);
    UpdateHeldInputInversion(leftHeld, rightHeld);
    PlayerController2D target = FindPlayer();
    if (target == null) return;
    DispatchPortalPlacementInput(target);

    float horizontal = 0f;
    if (leftHeld) horizontal -= 1f;
    if (rightHeld) horizontal += 1f;
    if (_heldInputInverted) horizontal = -horizontal; // 这里只应用临时反转
    target.SubmitDeviceInput(horizontal,
        Input.GetKeyDown(KeyCode.Space), Input.GetKeyUp(KeyCode.Space));
}
```

持久反转不在这里重复乘一次，而是通过 `SetPlayerInputInverted` 写入玩家的 `invertHorizontalInput`，由外壳接收输入时处理。鼠标状态每次先更新，因此放门分发使用的是当前帧的位置和按键边沿。

```csharp
public Vector3 MousePosition { get; private set; }
public Vector2 MouseDelta { get; private set; }
public Vector2 MouseScrollDelta { get; private set; }
// 屏幕 Z 使用相机世界 Z 的绝对值，把鼠标投到 Z = 0 的游戏平面
screenPosition.z = camera != null ? Mathf.Abs(camera.transform.position.z) : 0f;
return ScreenToWorldPoint(screenPosition);
```

`MouseButtonHeld`、`MouseButtonPressed`、`MouseButtonReleased` 分别读取长度为 3 的缓存，编号 0、1、2 对应左、右、中键；越界返回 false。`ScreenToWorldPoint` 使用当前受控相机的投影，因此镜像画面下的鼠标世界坐标也由同一入口保证一致。

## 放门分发与同色冷却

左键请求 A，右键请求 B。只有 `portalPair` 非空且 `portalPair.player == target.transform` 时才分发；起点优先取玩家的 Center Point，缺失时退回根节点位置，终点使用当前 `MouseWorldPosition`。

```csharp
if (placeA && TryBeginPortalShot(CaptureGroupSide.A))
    portalPair.TryPlacePortal(CaptureGroupSide.A, origin, mouseTarget);
if (placeB && TryBeginPortalShot(CaptureGroupSide.B))
    portalPair.TryPlacePortal(CaptureGroupSide.B, origin, mouseTarget);

float now = Time.time;
if (now - lastShotTime < Mathf.Max(0f, sameColorShotCooldown)) return false;
// 通过冷却后，在调用 TryPlacePortal 前写入该色自己的 lastShotTime
```

A 使用 `_lastPortalShotTimeA`，B 使用 `_lastPortalShotTimeB`，两者初值都是 `float.NegativeInfinity`，所以同帧红蓝可以分别发射。默认 `0.5s` 是同色最小间隔，不是跨色冷却。冷却是否消耗只看这次请求能否通过同色计时，不以最终放门成功为条件；零方向、未命中或放置失败也不会退还已经写入的时间。

## 持久反转与临时反转

持久反转保存到玩家，直到主动切换；临时反转只改变当前仍按住的 A/D 方向。后者用于相机不跟随传送的场景，避免投影、精灵和持久输入被一起改动。

```csharp
public void SetInputInverted(bool inverted);  // 只改持久输入，不动相机
public void SetMirrorAndInput(bool mirrored); // 同时设置投影镜像和持久输入
public void ToggleMirrorAndInput();            // 以 !mirrorHorizontally 切换两者

if (_heldInputInverted) ClearHeldInputInversion(); // 已临时反转时先清除
else if (leftHeld || rightHeld)
{
    _heldInputInverted = true;
    _heldInputLeft = leftHeld;   // 记录触发时按住的键
    _heldInputRight = rightHeld;
}
```

启用临时反转后，只要触发时按住的键至少有一个仍按住就保留；这些触发键全部松开才清除。解析到不同玩家时也会清除临时反转，并先恢复旧玩家的输入基线，再保存新玩家基线。OnDisable 清设备输入、清临时反转并恢复基线，同时清掉上一帧鼠标位置和 MouseDelta。

## 同向门传送的复合镜像

`PortalPair` 只负责判定同向门以及出口位姿、速度，镜像细节统一调用这里的 `ApplySameFacingPortalTeleport`。这样不会出现只镜像相机却漏掉输入或精灵的半完成状态。

```csharp
public void ApplySameFacingPortalTeleport(PlayerController2D controller)
{
    if (controller == null) return;
    if (followPlayerTeleport)
    {
        ToggleMirrorAndInput();                // 投影镜像 + 持久输入一起反转
        controller.MirrorSpriteHorizontally(); // 只翻转显示精灵 flipX
        return;
    }
    ToggleHeldInputInversion(); // 投影、精灵和持久输入均保持不变
}
```

`followPlayerTeleport = true` 时，相机相对位姿传送仍由相机基类按既有流程处理，本方法额外完成同向门所需的投影与输入切换；`false` 时只处理仍按住的设备方向。不要把后两者分散写回 PortalPair。

## 玩家解析、基线与相机继承

FindPlayer 依次使用显式配置的 `player`、已缓存的 `_player`、激活相机行为 Target 上的玩家组件，最后才 `FindObjectOfType<PlayerController2D>()`。OnEnable 以 `mirrorHorizontally` 初始化持久输入；运行模式的 OnValidate 也做同样同步，因此 Inspector 改镜像会立即反映到输入。

```csharp
protected override void OnValidate()
{
    base.OnValidate();
    if (Application.isPlaying)
    {
        _inputInverted = mirrorHorizontally;
        SetPlayerInputInverted(_inputInverted); // 保存基线并设置目标玩家
    }
}
```

继承自 CameraController2D 的能力包括 `ControlledCamera`、`ActiveBehavior`、`mirrorHorizontally`、`followPlayerTeleport`、`SetCameraMirrored`、`TeleportRelative` 和供 LateUpdate 消费的 `TryApplyPendingTeleport`。修改这些字段的传送语义时，还要对照 [相机行为与跟随](../05-camera/01-behavior-and-follow.md)，不能只看本类。

上一篇：[双动作模块](02-action-physics-systems.md) · 下一篇：[传送门系统](../02-portal/README.md)
