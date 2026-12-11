using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 梯子。这个物体放在梯子底部、贴着墙面，蓝色箭头（forward）指向墙里。
///   底下按 E（手柄 A / ×）：上梯子；平台边上按 E：从上面下梯子
///   梯子上：W / S（左摇杆）上下爬，往下爬时按住空格（手柄 B / ○）快速滑下去，按 E 松手掉下去
///   爬到顶会自动翻上平台，爬到底自动下来
/// 爬梯子时不能攻击、翻滚、喝药、举盾；被打中会从梯子上掉下来。
/// 梯子的外观（两根竖杆 + 横档）由菜单 Tools → Soul-like → Rebuild Ladder Visuals 按高度生成。
/// </summary>
public class Ladder : MonoBehaviour
{
    [Tooltip("梯子多高（米）：从这个物体的位置往上算，到平台的表面")]
    public float height = 3f;
    [Tooltip("爬的时候角色中心离墙多远（米）")]
    public float standOffset = 0.5f;
    [Tooltip("翻上平台后往里走多远（米）")]
    public float topExitDistance = 0.8f;
    [Tooltip("离上下梯子的位置多近可以互动（米）")]
    public float interactRange = 1f;

    [Header("速度（米/秒）")]
    public float climbSpeed = 1f;
    [Tooltip("往下爬时按住空格滑下去的速度")]
    public float slideSpeed = 5f;
    [Tooltip("上下梯子、翻上平台时移动的速度")]
    public float mountSpeed = 2.5f;
    [Tooltip("脚离顶还差多少米时开始翻上平台（头已经露出去了）。测到了翻上去的动作时，按动作自动算，这个值不用")]
    public float climbOverDepth = 1.2f;
    [Tooltip("翻上平台用几秒（Setup Player Animation 会按这个时间调整翻上去的动作速度）")]
    public float climbOverTime = DefaultClimbOverTime;

    [Header("捷径梯子")]
    [Tooltip("一开始是收起来的（平放在平台上），只能从平台上按 E 把它踢下去；放下后一直放着（死了、休息都不会收回去）")]
    public bool startsRaised = false;
    [Tooltip("梯子倒下去用多久（秒）")]
    public float dropDuration = 0.7f;

    /// <summary>翻上平台默认用的时间（秒），动画设置工具也用这个值</summary>
    public const float DefaultClimbOverTime = 1.6f;

    /// <summary>梯子是不是放下来了（能爬）</summary>
    public bool IsLowered { get; private set; } = true;

    Transform visual;
    Vector3 visualHinge;   // 梯子倒下时绕着转的那个点（平台边上，梯子的顶端）
    float dropProgress = 1f;
    bool kickLocked;

    /// <summary>玩家正在用的梯子（同一时间只有一个）</summary>
    public static Ladder Active { get; private set; }

    enum State { None, Entering, Climbing, Leaving }

    State state;
    float climbY;                 // 脚离梯子底部多高
    readonly Queue<Vector3> path = new Queue<Vector3>();
    float pathSpeed;
    float rungDistance;

    // 照着翻上去的动作移动（往上、往前的节奏和动作一样）
    bool followClip;
    Vector3 leaveStart;
    float leaveUp;
    float leaveTime;
    int stateFrame;

    PlayerStats player;
    PlayerController controller;
    CharacterController playerCC;
    PlayerCombat combat;
    PlayerAnimator playerAnimator;
    PlayerHUD hud;

    Vector3 Forward
    {
        get
        {
            Vector3 f = transform.forward;
            f.y = 0f;
            return f.sqrMagnitude > 0.0001f ? f.normalized : Vector3.forward;
        }
    }

    float TopY => transform.position.y + height;

    /// <summary>爬到 y 高度（脚离底部多高）时角色站的位置</summary>
    Vector3 ClimbPoint(float y) => transform.position - Forward * standOffset + Vector3.up * y;

    /// <summary>平台上，从上面下梯子的位置 / 翻上去以后站的位置</summary>
    Vector3 TopStand => transform.position + Vector3.up * height + Forward * topExitDistance;

    /// <summary>脚离顶还差多少米时翻上去：按翻上去的动作实际升高多少算，没测到就用 climbOverDepth</summary>
    float OverDepth
    {
        get
        {
            float depth = playerAnimator != null && playerAnimator.HasClimbTopMotion
                ? Mathf.Clamp(playerAnimator.ClimbTopRiseMeters, 0.6f, 2.5f)
                : climbOverDepth;
            return Mathf.Min(depth, height);
        }
    }

    void Awake()
    {
        visual = transform.Find("Visual");
        // 铰链在梯子顶端、梯子离墙的那一层，稍微高出平台一点（平放时不会陷进地面）
        visualHinge = new Vector3(0f, height + 0.16f, -0.12f);
        if (startsRaised)
        {
            IsLowered = false;
            dropProgress = 0f;
            ApplyDropPose();
        }
    }

    void Update()
    {
        if (player == null)
        {
            player = FindAnyObjectByType<PlayerStats>();
            if (player == null) return;
            controller = player.GetComponent<PlayerController>();
            playerCC = player.GetComponent<CharacterController>();
            combat = player.GetComponent<PlayerCombat>();
            playerAnimator = player.GetComponent<PlayerAnimator>();
        }
        if (hud == null) hud = FindAnyObjectByType<PlayerHUD>();

        // 收起来的梯子：只能从上面踢下去
        if (!IsLowered)
        {
            CheckKickDown();
            return;
        }
        if (dropProgress < 1f)
        {
            UpdateDrop();
            return;
        }

        if (state == State.None)
        {
            if (Active == null) CheckMount();
            return;
        }

        // 死了、被打中：从梯子上掉下来
        if (player.IsDead || (controller != null && controller.IsStunned))
        {
            Release();
            return;
        }

        if (state == State.Climbing) UpdateClimbing();
        else if (state == State.Entering && descendFromTop) UpdateDescendFromTop();
        else if (state == State.Leaving && followClip) UpdateClimbOver();
        else UpdatePath();
    }

    // ===================== 捷径：把梯子踢下去 =====================

    void CheckKickDown()
    {
        if (player.IsDead || InputBlocker.Blocked || controller == null || playerCC == null) return;
        if (controller.ControlLocked || controller.IsRolling || controller.IsStunned || controller.IsDrinking) return;
        if (combat != null && combat.IsAttacking) return;

        Vector3 feet = player.transform.position;
        bool atBottom = FlatDistance(feet, ClimbPoint(0f)) <= interactRange + 0.5f && Mathf.Abs(feet.y - transform.position.y) < 0.6f;
        bool atTop = FlatDistance(feet, TopStand) <= interactRange + 0.5f && Mathf.Abs(feet.y - TopY) < 0.6f;
        if (atBottom)
        {
            if (hud != null) hud.ShowPrompt("The ladder has been pulled up");
            return;
        }
        if (!atTop || !playerCC.isGrounded) return;

        if (hud != null) hud.ShowPrompt("[E] Kick the ladder down");
        if (!InteractPressed()) return;

        IsLowered = true;
        dropProgress = -0.4f; // 负数 = 等脚踢到梯子再开始倒
        // 面朝平台边踢一脚（踢的时候不能动，动作由这里播放）
        player.transform.rotation = Quaternion.LookRotation(-Forward);
        controller.ControlLocked = true;
        kickLocked = true;
        if (playerAnimator != null) playerAnimator.PlayAction("Kick", 0.1f);
        GameFeel.Play(Sfx.Kick, TopStand + Vector3.up, 0.9f);
        SaveSystem.RequestSave();
    }

    /// <summary>读档：梯子以前踢下来过，直接放好</summary>
    public void LowerInstantly()
    {
        if (IsLowered && dropProgress >= 1f) return;
        IsLowered = true;
        dropProgress = 1f;
        ApplyDropPose();
    }

    /// <summary>梯子绕着平台边倒下去，越倒越快，最后砸在墙上</summary>
    void UpdateDrop()
    {
        dropProgress = Mathf.Min(1f, dropProgress + Time.deltaTime / Mathf.Max(0.05f, dropDuration));
        ApplyDropPose();
        if (dropProgress >= 1f)
        {
            if (kickLocked && controller != null) controller.ControlLocked = false;
            kickLocked = false;
            GameFeel.Play(Sfx.DoorOpen, transform.position + Vector3.up * height * 0.5f, 1f, 1.3f);
            GameFeel.Shake(0.3f);
            if (hud != null) hud.ShowBanner("SHORTCUT OPENED", 2f);
        }
    }

    /// <summary>dropProgress = 0：平放在平台上；1：竖着挂在墙上（正常的梯子）</summary>
    void ApplyDropPose()
    {
        if (visual == null) return;
        float p = Mathf.Clamp01(dropProgress);
        float t = p * p; // 先慢后快，像倒下去
        Quaternion rotation = Quaternion.Euler(Mathf.Lerp(-90f, 0f, t), 0f, 0f);
        visual.localRotation = rotation;
        visual.localPosition = visualHinge - rotation * visualHinge;
    }

    // ===================== 上梯子 =====================

    void CheckMount()
    {
        if (player.IsDead || InputBlocker.Blocked || controller == null || playerCC == null) return;
        if (controller.ControlLocked || controller.IsRolling || controller.IsStunned || controller.IsDrinking) return;
        if (combat != null && combat.IsAttacking) return;
        if (!playerCC.isGrounded) return;

        Vector3 feet = player.transform.position;
        bool atBottom = FlatDistance(feet, ClimbPoint(0f)) <= interactRange && Mathf.Abs(feet.y - transform.position.y) < 0.6f;
        bool atTop = FlatDistance(feet, TopStand) <= interactRange && Mathf.Abs(feet.y - TopY) < 0.6f;
        if (!atBottom && !atTop) return;

        if (hud != null) hud.ShowPrompt(atBottom ? "[E] Climb ladder" : "[E] Climb down");
        if (!InteractPressed()) return;

        Quaternion facingBefore = player.transform.rotation; // Grab 会直接转向墙，从上面下时要从原来的朝向慢慢转过去
        Grab();
        path.Clear();
        pathSpeed = mountSpeed;
        if (atBottom)
        {
            climbY = 0.05f;
            path.Enqueue(ClimbPoint(climbY));
            SetClimbAnimation(climbSpeed); // 手脚按正常爬的速度动（按移动速度算会快 4 倍，像蟑螂一样）
        }
        else
        {
            climbY = Mathf.Max(0.05f, height - OverDepth);
            if (playerAnimator != null && playerAnimator.HasClimbTopMotion && playerAnimator.PlayActionAt("ClimbToTop", 0.25f, 0.999f))
            {
                // 有翻上平台的动作：先转身、走到平台边上，再把“翻上来”的动作倒着播，照着动作一步步退下梯子
                descendFromTop = true;
                descendTime = 0f;
                descendTurnFrom = facingBefore;
                descendStart = player.transform.position;
                state = State.Entering;
                player.transform.rotation = descendTurnFrom; // Grab 已经转过去了，先转回来，慢慢转
                return;
            }
            // 没有那个动作：先退到平台边外面，再往下降到梯子上
            path.Enqueue(ClimbPoint(height + 0.05f));
            path.Enqueue(ClimbPoint(climbY));
            SetClimbAnimation(-climbSpeed);
        }
        state = State.Entering;
    }

    void Grab()
    {
        Active = this;
        stateFrame = Time.frameCount;
        controller.IsClimbing = true;
        controller.ControlLocked = true; // 不能攻击、翻滚、喝药、举盾；动画由这里播放
        if (combat != null) combat.Cancel();
        player.transform.rotation = Quaternion.LookRotation(Forward);
        if (playerAnimator != null) playerAnimator.PlayAction("ClimbLadder", 0.15f);
    }

    // ===================== 爬 =====================

    void UpdateClimbing()
    {
        float input = ReadClimbInput();
        bool slide = input < 0f && SlideHeld();
        float speed = slide ? slideSpeed : climbSpeed;
        climbY += input * speed * Time.deltaTime;
        // 每爬一格横档响一下
        rungDistance += Mathf.Abs(input * speed * Time.deltaTime);
        if (rungDistance >= 0.45f)
        {
            rungDistance = 0f;
            // 抓水管的声音（滑下去时轻一点、快一点）
            GameFeel.Play(Sfx.Ladder, player.transform.position + Vector3.up * 1.2f, slide ? 0.25f : 0.45f, slide ? 1.15f : Random.Range(0.94f, 1.06f));
        }
        SetClimbAnimation(slide ? 0f : input * speed); // 滑下去时手脚不动（抓着梯子滑），不然会按 5 米/秒 疯狂倒着爬

        if (hud != null) hud.ShowPrompt("[W/S] Climb    [Space] Slide down    [E] Let go");

        // 松手：直接掉下去（高的话会摔伤）
        if (Time.frameCount != stateFrame && InteractPressed())
        {
            Release();
            return;
        }

        // 爬到底：下来
        if (climbY <= 0f && input < 0f)
        {
            climbY = 0f;
            MoveTo(ClimbPoint(0f));
            Release();
            return;
        }

        // 爬到顶：翻上平台
        float topClimbY = Mathf.Max(0f, height - OverDepth);
        if (climbY >= topClimbY && input > 0f)
        {
            climbY = topClimbY;
            path.Clear();
            state = State.Leaving;
            if (playerAnimator != null && playerAnimator.HasClimbTopMotion && playerAnimator.PlayAction("ClimbToTop", 0.1f))
            {
                // 照着动作的节奏：动作里身体往上的时候往上，往前的时候往前，刚好落在平台上
                followClip = true;
                leaveStart = player.transform.position;
                leaveUp = TopY + 0.05f - leaveStart.y;
                leaveTime = 0f;
                GameFeel.Play(Sfx.Ladder, player.transform.position + Vector3.up * 1.5f, 0.4f, 0.95f);
                return;
            }
            followClip = false;
            path.Enqueue(ClimbPoint(height + 0.05f));
            path.Enqueue(TopStand + Vector3.up * 0.05f);
            // 翻上去这一段（先往上、再往前）刚好用 climbOverTime 秒，和动作对上
            float length = (height + 0.05f - climbY) + (standOffset + topExitDistance);
            pathSpeed = length / Mathf.Max(0.2f, climbOverTime);
            if (playerAnimator == null || !playerAnimator.PlayAction("ClimbToTop", 0.1f)) SetClimbAnimation(mountSpeed);
            return;
        }

        climbY = Mathf.Clamp(climbY, 0f, topClimbY);
        MoveTo(ClimbPoint(climbY));
        player.transform.rotation = Quaternion.LookRotation(Forward);
    }

    // ===================== 翻上平台（照着动作走） =====================

    void UpdateClimbOver()
    {
        leaveTime += Time.deltaTime;
        float t = Mathf.Clamp01(leaveTime / playerAnimator.climbTopDuration);
        float forwardDistance = standOffset + topExitDistance;
        Vector3 position = leaveStart
            + Vector3.up * (leaveUp * playerAnimator.climbTopUp.Evaluate(t))
            + Forward * (forwardDistance * playerAnimator.climbTopForward.Evaluate(t));
        SetPosition(position);
        player.transform.rotation = Quaternion.LookRotation(Forward);
        if (t >= 1f) Release();
    }

    // ===================== 从平台上下梯子（翻上来的动作倒着播） =====================

    bool descendFromTop;
    float descendTime;
    Quaternion descendTurnFrom;
    Vector3 descendStart;
    const float DescendTurnTime = 0.3f;

    void UpdateDescendFromTop()
    {
        descendTime += Time.deltaTime;
        float forwardDistance = standOffset + topExitDistance;
        Vector3 onLadder = ClimbPoint(climbY);                                 // 倒着播完后在梯子上的位置
        float up = TopY + 0.05f - onLadder.y;
        Vector3 onTop = onLadder + Vector3.up * up + Forward * forwardDistance; // 倒着播开始时站在平台上的位置

        // 1) 转身（背对平台边），同时走到正好的位置
        if (descendTime < DescendTurnTime)
        {
            float a = Mathf.SmoothStep(0f, 1f, descendTime / DescendTurnTime);
            player.transform.rotation = Quaternion.Slerp(descendTurnFrom, Quaternion.LookRotation(Forward), a);
            SetPosition(Vector3.Lerp(descendStart, onTop, a));
            return; // 动作这时正从站着淡入“翻上来”的最后一帧（也是站着），不用管
        }

        // 2) “翻上平台”倒着播：动作和位置都从结尾往开头走
        float duration = playerAnimator.climbTopDuration * 0.85f; // 下去比上来稍快一点
        float t = 1f - Mathf.Clamp01((descendTime - DescendTurnTime) / Mathf.Max(0.2f, duration));
        player.transform.rotation = Quaternion.LookRotation(Forward);
        playerAnimator.ScrubAction("ClimbToTop", t);
        SetPosition(onLadder
            + Vector3.up * (up * playerAnimator.climbTopUp.Evaluate(t))
            + Forward * (forwardDistance * playerAnimator.climbTopForward.Evaluate(t)));
        if (t > 0f) return;

        // 到梯子上了：开始正常爬
        descendFromTop = false;
        state = State.Climbing;
        stateFrame = Time.frameCount;
        GameFeel.Play(Sfx.Ladder, player.transform.position + Vector3.up * 1.2f, 0.45f, 0.95f);
        playerAnimator.PlayAction("ClimbLadder", 0.15f);
        SetClimbAnimation(0f);
    }

    // ===================== 上下梯子、翻上平台时的自动移动 =====================

    void UpdatePath()
    {
        if (path.Count > 0)
        {
            // 直接摆位置，不走物理碰撞（不然会被地面、平台边缘卡住，人停在原地）
            Vector3 target = path.Peek();
            Vector3 next = Vector3.MoveTowards(player.transform.position, target, pathSpeed * Time.deltaTime);
            SetPosition(next);
            if ((target - next).sqrMagnitude < 0.000001f) path.Dequeue();
            return;
        }

        if (state == State.Entering)
        {
            state = State.Climbing;
            stateFrame = Time.frameCount;
            if (playerAnimator != null) playerAnimator.PlayAction("ClimbLadder", 0.1f);
            SetClimbAnimation(0f);
        }
        else
        {
            Release(); // 翻上平台了
        }
    }

    void MoveTo(Vector3 target) => SetPosition(target);

    /// <summary>在梯子上时位置完全由梯子决定，不受碰撞影响</summary>
    void SetPosition(Vector3 target)
    {
        player.transform.position = target;
        Physics.SyncTransforms(); // 让角色的碰撞体马上跟过来（敌人的攻击判定、松手后的下落都靠它）
    }

    void Release()
    {
        state = State.None;
        followClip = false;
        descendFromTop = false;
        path.Clear();
        if (Active == this) Active = null;
        SetClimbAnimation(0f);
        if (controller != null)
        {
            controller.IsClimbing = false;
            controller.ControlLocked = false;
        }
    }

    void OnDisable()
    {
        if (state != State.None) Release();
    }

    // ===================== 小工具 =====================

    void SetClimbAnimation(float speed)
    {
        if (playerAnimator != null) playerAnimator.SetClimbSpeed(speed);
    }

    static float FlatDistance(Vector3 a, Vector3 b)
    {
        a.y = 0f;
        b.y = 0f;
        return Vector3.Distance(a, b);
    }

    static float ReadClimbInput()
    {
        if (InputBlocker.Blocked) return 0f;
        float input = 0f;
        var keyboard = Keyboard.current;
        if (keyboard != null)
        {
            if (keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed) input += 1f;
            if (keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed) input -= 1f;
        }
        var gamepad = Gamepad.current;
        if (gamepad != null)
        {
            float y = gamepad.leftStick.ReadValue().y;
            if (Mathf.Abs(y) > 0.3f) input += y;
        }
        return Mathf.Clamp(input, -1f, 1f);
    }

    static bool SlideHeld()
    {
        var keyboard = Keyboard.current;
        var gamepad = Gamepad.current;
        return (keyboard != null && keyboard.spaceKey.isPressed)
            || (gamepad != null && gamepad.buttonEast.isPressed);
    }

    static bool InteractPressed()
    {
        var keyboard = Keyboard.current;
        var gamepad = Gamepad.current;
        return (keyboard != null && keyboard.eKey.wasPressedThisFrame)
            || (gamepad != null && gamepad.buttonSouth.wasPressedThisFrame);
    }

    void OnDrawGizmos()
    {
        // 黄色 = 梯子，绿色 = 上下梯子的位置
        Gizmos.color = new Color(1f, 0.85f, 0.2f, 0.9f);
        Vector3 bottom = transform.position, top = bottom + Vector3.up * height;
        Gizmos.DrawLine(bottom, top);
        Gizmos.DrawLine(bottom, bottom + Forward * 0.5f);
        Gizmos.color = new Color(0.3f, 1f, 0.3f, 0.8f);
        Gizmos.DrawWireSphere(ClimbPoint(0f) + Vector3.up * 0.05f, 0.25f);
        Gizmos.DrawWireSphere(TopStand + Vector3.up * 0.05f, 0.25f);
    }
}
