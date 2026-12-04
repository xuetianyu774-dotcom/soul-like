using UnityEngine;

/// <summary>
/// 把玩家的状态（走路、翻滚、攻击、受击、喝药、死亡）翻译成人物动画。
/// 只负责“看起来”：移动、伤害判定还是由原来的脚本控制，动画不会让角色自己移动。
/// 用菜单 Tools → Soul-like → Setup Player Animation 自动配置。
/// </summary>
[DefaultExecutionOrder(50)] // 在移动和攻击脚本之后执行，拿到这一帧最新的状态
[RequireComponent(typeof(PlayerController))]
public class PlayerAnimator : MonoBehaviour
{
    [Tooltip("人物模型上的 Animator")]
    public Animator animator;

    [Header("移动动画")]
    [Tooltip("走路动画本身的速度（米/秒）。不按冲刺时播放走路动画")]
    public float walkAnimSpeed = 1.4f;
    [Tooltip("跑步动画本身的速度（米/秒）。按住冲刺时播放跑步动画")]
    public float runAnimSpeed = 3.9f;
    [Tooltip("爬梯子动画本身每秒往上爬多少米（Setup Player Animation 会自动测）")]
    public float climbAnimSpeed = 1f;

    [Header("翻上平台（Setup Player Animation 从动作里测出来，不用手动改）")]
    [Tooltip("翻上去的动作里身体一共升高多少（人形动画单位，乘以 humanScale 才是米）。0 = 没测到，用梯子自己的设置")]
    public float climbTopRise = 0f;
    [Tooltip("翻上去的动作播完要几秒")]
    public float climbTopDuration = 0f;
    [Tooltip("动作进行到哪（0~1）时身体升高了多少（0~1）")]
    public AnimationCurve climbTopUp;
    [Tooltip("动作进行到哪（0~1）时身体往前走了多少（0~1）")]
    public AnimationCurve climbTopForward;

    /// <summary>翻上平台的动作测到了：梯子按动作的节奏移动人物，手脚和实际位置对得上</summary>
    public bool HasClimbTopMotion => climbTopRise > 0.3f && climbTopDuration > 0.2f && climbTopUp != null && climbTopUp.length > 1
        && climbTopForward != null && climbTopForward.length > 1 && animator != null;

    /// <summary>翻上去的动作升高多少米（按这个角色的大小）</summary>
    public float ClimbTopRiseMeters => animator != null
        ? climbTopRise * Mathf.Max(0.01f, animator.humanScale) * animator.transform.lossyScale.y
        : climbTopRise;
    [Tooltip("动画最多加速 / 减速到几倍（超过的部分脚会有点滑）")]
    public float maxPlaybackSpeed = 1.6f;
    [Tooltip("移动动画切换的平滑时间（秒）")]
    public float moveDamp = 0.1f;

    [Header("过渡时间（秒）")]
    public float actionFade = 0.08f;
    public float returnFade = 0.2f;

    [Header("动画状态名字（和 Animator Controller 里一致）")]
    public string locomotionState = "Locomotion";
    public string rollState = "Roll";
    public string hitState = "Hit";
    public string deathState = "Death";
    public string drinkState = "Drink";
    public string blockState = "BlockIdle";
    public string blockHitState = "BlockHit";
    public string emptyState = "Empty";
    [Tooltip("上半身动画层（喝药、举盾）的序号")]
    public int upperBodyLayer = 1;

    enum Mode { Locomotion, Attack, Roll, Hit, Dead, Scripted }
    enum Upper { Empty, Drink, Block }

    static readonly int MoveX = Animator.StringToHash("MoveX");
    static readonly int MoveZ = Animator.StringToHash("MoveZ");
    static readonly int LocoSpeed = Animator.StringToHash("LocoSpeed");
    static readonly int ClimbSpeedId = Animator.StringToHash("ClimbSpeed");
    int hasClimbSpeed = -1; // -1 = 还没查过

    PlayerController controller;
    CharacterController characterController;
    PlayerCombat combat;
    PlayerHealing healing;
    PlayerStats stats;
    PlayerLockOn lockOn;
    PlayerBlock block;
    Mode mode;
    Upper upper;
    int lastHitCount;
    int lastBlockedCount;

    void Awake()
    {
        controller = GetComponent<PlayerController>();
        characterController = GetComponent<CharacterController>();
        combat = GetComponent<PlayerCombat>();
        healing = GetComponent<PlayerHealing>();
        stats = GetComponent<PlayerStats>();
        lockOn = GetComponent<PlayerLockOn>();
        block = GetComponent<PlayerBlock>();
        if (animator == null) animator = GetComponentInChildren<Animator>();
        if (animator != null) animator.applyRootMotion = false; // 位置由代码控制
    }

    void OnEnable()
    {
        if (combat != null) combat.AttackStarted += OnAttackStarted;
    }

    void OnDisable()
    {
        if (combat != null) combat.AttackStarted -= OnAttackStarted;
    }

    void OnAttackStarted(AttackData attack)
    {
        if (animator == null || string.IsNullOrEmpty(attack.animState)) return;
        mode = Mode.Attack;
        Play(attack.animState, 0, actionFade);
    }

    void Update()
    {
        if (animator == null) return;

        // 打中敌人时的停顿：动画也冻住，打击感更强
        animator.speed = combat != null && combat.InHitstop ? 0f : 1f;

        UpdateLocomotionParameters();
        UpdateMode();
        UpdateUpperBody();
    }

    void UpdateLocomotionParameters()
    {
        Vector3 velocity = characterController != null ? characterController.velocity : Vector3.zero;
        velocity.y = 0f;
        float speed = velocity.magnitude;

        // 把游戏里的速度换算成“动画速度”：
        // 正常走 = 走路动画，按住冲刺 = 跑步动画，中间平滑过渡。
        // 这样在 Inspector 里随便改走路 / 冲刺速度，姿势都不会乱。
        bool locked = lockOn != null && lockOn.IsLocked;
        float walk = Mathf.Max(0.1f, locked ? controller.lockedWalkSpeed : controller.walkSpeed);
        float sprint = Mathf.Max(walk + 0.1f, controller.sprintSpeed);
        // 比走路动画本身还慢（喝药时慢慢走、摇杆推一半）：按真实速度在站立和走路之间混合，脚步和移动完全对上；
        // 以前按“占走路速度的几成”来算，喝药 1.2 米/秒只播三成走路动画，脚只迈半步，看起来像在平移
        float walkPose = Mathf.Min(walk, walkAnimSpeed);
        float animSpeed = speed <= walkPose ? speed
            : speed <= walk ? walkAnimSpeed
            : Mathf.Lerp(walkPose, runAnimSpeed, (speed - walk) / (sprint - walk));

        // 换算成角色自己的方向：x = 往右，z = 往前（锁定时左右走会播放侧移动画）
        Vector3 local = speed > 0.01f ? transform.InverseTransformDirection(velocity) / speed * animSpeed : Vector3.zero;
        float dt = Time.deltaTime;
        animator.SetFloat(MoveX, local.x, moveDamp, dt);
        animator.SetFloat(MoveZ, local.z, moveDamp, dt);

        // 实际速度和动画速度不一样时，动画加快 / 放慢，让脚步对得上
        float playback = animSpeed > 0.1f ? speed / animSpeed : 1f;
        animator.SetFloat(LocoSpeed, Mathf.Clamp(playback, 1f / maxPlaybackSpeed, maxPlaybackSpeed));
    }

    void UpdateMode()
    {
        bool dead = stats != null && stats.IsDead;

        Mode wanted;
        if (dead) wanted = Mode.Dead;
        else if (controller.IsStunned) wanted = Mode.Hit;
        else if (controller.ControlLocked) wanted = Mode.Scripted; // 篝火互动：动作由 Bonfire 调用 PlayAction 播放
        else if (controller.IsRolling) wanted = Mode.Roll;
        else if (combat != null && combat.IsAttacking) wanted = Mode.Attack;
        else wanted = Mode.Locomotion;

        // 复活：直接回到站立，不要从倒地姿势慢慢爬起来
        if (mode == Mode.Dead && !dead)
        {
            animator.Play(locomotionState, 0, 0f);
            if (upperBodyLayer < animator.layerCount) animator.Play(emptyState, upperBodyLayer, 0f);
            upper = Upper.Empty;
            mode = Mode.Locomotion;
            lastHitCount = controller.HitCount;
            return;
        }

        // 每被打中一次都重新播放受击动作（连续被打也会一下一下地晃）
        bool newHit = controller.HitCount != lastHitCount;
        lastHitCount = controller.HitCount;

        if (wanted == Mode.Dead && mode != Mode.Dead) Play(deathState, 0, 0.15f);
        else if (wanted == Mode.Hit && (newHit || mode != Mode.Hit)) Play(hitState, 0, 0.05f, true);
        else if (wanted == Mode.Roll && mode != Mode.Roll) Play(rollState, 0, 0.05f, true);
        else if (wanted == Mode.Locomotion && mode != Mode.Locomotion)
            animator.CrossFadeInFixedTime(locomotionState, returnFade, 0);

        mode = wanted;
    }

    /// <summary>喝药、举盾只用上半身，腿还是正常走路</summary>
    void UpdateUpperBody()
    {
        if (upperBodyLayer >= animator.layerCount) return;

        Upper wanted = Upper.Empty;
        if (healing != null && healing.IsDrinking) wanted = Upper.Drink;
        else if (block != null && block.IsBlocking) wanted = Upper.Block;

        // 盾挡住攻击：播放被震一下的动作，播完会自动回到举盾姿势
        if (block != null && block.BlockedCount != lastBlockedCount)
        {
            lastBlockedCount = block.BlockedCount;
            if (wanted == Upper.Block)
            {
                CrossFadeUpper(blockHitState, 0.05f);
                upper = Upper.Block;
                return;
            }
        }

        if (wanted == upper) return;
        upper = wanted;
        switch (wanted)
        {
            case Upper.Drink: CrossFadeUpper(drinkState, 0.15f); break;
            case Upper.Block: CrossFadeUpper(blockState, 0.12f); break;
            default: CrossFadeUpper(emptyState, 0.25f); break;
        }
    }

    void CrossFadeUpper(string state, float fade)
    {
        int hash = Animator.StringToHash(state);
        // 旧的动画状态机里可能还没有这个动作（需要重新运行 Setup Player Animation）
        if (!animator.HasState(upperBodyLayer, hash)) return;
        animator.CrossFadeInFixedTime(hash, fade, upperBodyLayer, 0f);
    }

    /// <summary>
    /// 给别的脚本用：播放一个动作（比如篝火的点火、坐下、站起）。
    /// 动画状态机里没有这个动作时返回 false。
    /// </summary>
    public bool PlayAction(string state, float fade = 0.2f)
    {
        if (animator == null) return false;
        int hash = Animator.StringToHash(state);
        if (!animator.HasState(0, hash)) return false;
        animator.CrossFadeInFixedTime(hash, fade, 0, 0f);
        return true;
    }

    /// <summary>
    /// 爬梯子的速度（米/秒）：正数 = 往上爬，负数 = 往下爬（动作倒着播），0 = 停在梯子上。
    /// 动画状态机里没有 ClimbSpeed 参数（还没重新运行 Setup Player Animation）时什么都不做。
    /// </summary>
    public void SetClimbSpeed(float speed)
    {
        if (animator == null || animator.runtimeAnimatorController == null) return;
        if (hasClimbSpeed < 0)
        {
            hasClimbSpeed = 0;
            foreach (var p in animator.parameters)
                if (p.nameHash == ClimbSpeedId && p.type == AnimatorControllerParameterType.Float) hasClimbSpeed = 1;
        }
        if (hasClimbSpeed == 1) animator.SetFloat(ClimbSpeedId, Mathf.Clamp(speed / Mathf.Max(0.1f, climbAnimSpeed), -4f, 4f));
    }

    /// <summary>播放一个动作。restart = true 时，就算正在播这个动作也从头播。</summary>
    void Play(string state, int layer, float fade, bool restart = true)
    {
        int hash = Animator.StringToHash(state);
        var current = animator.GetCurrentAnimatorStateInfo(layer);
        if (restart && current.shortNameHash == hash && !animator.IsInTransition(layer))
            animator.Play(hash, layer, 0f); // 同一个动作再来一次（比如连续两次重攻击）
        else
            animator.CrossFadeInFixedTime(hash, fade, layer, 0f);
    }
}
