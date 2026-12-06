using UnityEngine;

/// <summary>
/// 把敌人 AI 的状态（走、跑、游走、出招、硬直、死亡）翻译成人物动画。
/// 和玩家一样只负责“看起来”：移动和伤害判定还是 EnemyAI 控制，动画不会让敌人自己移动。
/// 用菜单 Tools → Soul-like → Setup Enemy Animation 自动配置。
/// </summary>
[DefaultExecutionOrder(50)] // 在 EnemyAI 之后执行，拿到这一帧最新的状态
[RequireComponent(typeof(EnemyAI))]
public class EnemyAnimator : MonoBehaviour
{
    [Tooltip("模型上的 Animator")]
    public Animator animator;

    [Header("移动动画")]
    [Tooltip("走路动画本身的速度（按标准人体大小，米/秒）")]
    public float walkAnimSpeed = 1.2f;
    [Tooltip("跑步动画本身的速度（按标准人体大小，米/秒）")]
    public float runAnimSpeed = 3.9f;
    [Tooltip("低于这个速度（米/秒）播放走路动画，再快就慢慢过渡到跑步")]
    public float walkSpeedLimit = 1.8f;
    [Tooltip("动画最多加速 / 减速到几倍（超过的部分脚会有点滑）")]
    public float maxPlaybackSpeed = 1.6f;
    [Tooltip("移动动画切换的平滑时间（秒）")]
    public float moveDamp = 0.12f;

    [Header("动作")]
    [Tooltip("攻击动作的播放速度倍率（大块头可以慢一点）。改了以后要重新运行 Setup Enemy Animation，伤害时机才会对上")]
    public float attackAnimSpeed = 1f;
    public float actionFade = 0.1f;
    public float returnFade = 0.25f;

    [Header("动画状态名字（和 Animator Controller 里一致）")]
    public string locomotionState = "Locomotion";
    public string hitState = "Hit";
    public string deathState = "Death";
    [Tooltip("被背刺后倒下")]
    public string knockdownState = "Knockdown";
    [Tooltip("倒地后爬起来")]
    public string getUpState = "GetUp";
    [Tooltip("倒地动作从哪里开始播（0~1）。死亡动作前面有一段站着摇晃，跳过它，一挨打身体就往后倒。Setup Enemy Animation 会自动算")]
    [Range(0f, 0.95f)]
    public float knockdownStartTime = 0.38f;

    [Header("举盾（盾兵）")]
    [Tooltip("举盾 / 放下盾的过渡时间（秒）")]
    public float guardBlendTime = 0.15f;
    [Tooltip("上半身举盾层的名字（Setup Enemy Animation 会建好）")]
    public string guardLayer = "Guard";
    [Tooltip("盾被砍中时播放的动作（举盾层里的状态名）")]
    public string guardHitState = "BlockHit";

    enum Mode { Locomotion, Attack, Hit, Dead }

    static readonly int MoveX = Animator.StringToHash("MoveX");
    static readonly int MoveZ = Animator.StringToHash("MoveZ");
    static readonly int LocoSpeed = Animator.StringToHash("LocoSpeed");
    static readonly int ActionSpeed = Animator.StringToHash("ActionSpeed");

    EnemyAI ai;
    EnemyHealth health;
    CharacterController characterController;
    Mode mode;
    int lastStaggerCount;
    DownPhase lastDown;

    void Awake()
    {
        ai = GetComponent<EnemyAI>();
        health = GetComponent<EnemyHealth>();
        characterController = GetComponent<CharacterController>();
        if (animator == null) animator = GetComponentInChildren<Animator>();
        if (animator != null) animator.applyRootMotion = false; // 位置由 EnemyAI 控制
    }

    void OnEnable() => ai.HitStarted += OnHitStarted;
    void OnDisable() => ai.HitStarted -= OnHitStarted;

    void OnHitStarted(AttackData hit)
    {
        if (animator == null || string.IsNullOrEmpty(hit.animState)) return;
        mode = Mode.Attack;
        Play(hit.animState, actionFade);
    }

    float frozenUntil;

    /// <summary>被砍中时动作停顿一下（和主角的停顿同时，砍中的手感更重）</summary>
    public void Freeze(float duration)
    {
        frozenUntil = Mathf.Max(frozenUntil, Time.time + duration);
    }

    void Update()
    {
        if (animator == null) return;
        // 砍中时停顿；延迟攻击时刀举在最高处几乎不动
        animator.speed = Time.time < frozenUntil ? 0f : ai.IsHoldingWindup && ai.State == EnemyState.Attack ? 0.04f : 1f;
        animator.SetFloat(ActionSpeed, attackAnimSpeed * Mathf.Max(0.1f, ai.actionSpeed));
        UpdateLocomotionParameters();
        UpdateMode();
        UpdateGuard();
    }

    int guardLayerIndex = -2; // -2 = 还没找，-1 = 没有这一层
    float guardWeight;
    int lastBlockCount;

    /// <summary>上半身举盾：举盾时把举盾层慢慢调到 1，盾被砍中时播放挡格动作</summary>
    void UpdateGuard()
    {
        if (guardLayerIndex == -2) guardLayerIndex = animator.GetLayerIndex(guardLayer);
        if (guardLayerIndex < 0) return;

        bool guarding = ai.IsGuarding && health != null && health.IsAlive;
        float target = guarding ? 1f : 0f;
        float step = Time.deltaTime / Mathf.Max(0.01f, guardBlendTime);
        guardWeight = Mathf.MoveTowards(guardWeight, target, step);
        animator.SetLayerWeight(guardLayerIndex, guardWeight);

        if (ai.BlockCount != lastBlockCount)
        {
            lastBlockCount = ai.BlockCount;
            int hash = Animator.StringToHash(guardHitState);
            if (animator.HasState(guardLayerIndex, hash)) animator.CrossFadeInFixedTime(hash, 0.05f, guardLayerIndex, 0f);
        }
    }

    void UpdateLocomotionParameters()
    {
        Vector3 velocity = characterController != null && characterController.enabled ? characterController.velocity : Vector3.zero;
        velocity.y = 0f;
        float speed = velocity.magnitude;

        // 动画的速度是按标准人体算的，模型越大，同一个动作一步迈得越远
        float bodyScale = Mathf.Max(0.1f, animator.humanScale * animator.transform.lossyScale.y);
        float walk = Mathf.Max(0.1f, walkSpeedLimit);
        float run = Mathf.Max(walk + 0.1f, ai.RunSpeed);
        float animSpeed = speed <= walk
            ? speed / walk * walkAnimSpeed
            : Mathf.Lerp(walkAnimSpeed, runAnimSpeed, (speed - walk) / (run - walk));

        // 换算成敌人自己的方向：x = 往右，z = 往前（在玩家身边左右游走时播放侧移动画）
        Vector3 local = speed > 0.01f ? transform.InverseTransformDirection(velocity) / speed * animSpeed : Vector3.zero;
        float dt = Time.deltaTime;
        animator.SetFloat(MoveX, local.x, moveDamp, dt);
        animator.SetFloat(MoveZ, local.z, moveDamp, dt);

        float playback = animSpeed > 0.1f ? speed / (animSpeed * bodyScale) : 1f;
        animator.SetFloat(LocoSpeed, Mathf.Clamp(playback, 1f / maxPlaybackSpeed, maxPlaybackSpeed));
    }

    void UpdateMode()
    {
        bool dead = health != null && !health.IsAlive;

        // 复活：直接回到站立
        if (mode == Mode.Dead && !dead)
        {
            animator.Play(locomotionState, 0, 0f);
            mode = Mode.Locomotion;
            lastStaggerCount = ai.StaggerCount;
            lastDown = ai.Down;
            return;
        }
        if (dead)
        {
            if (mode != Mode.Dead) Play(deathState, 0.1f);
            mode = Mode.Dead;
            return;
        }

        // 被背刺：倒地 → 爬起（被抓住的那一下还是播放受击动作）
        DownPhase down = ai.Down;
        if (down != lastDown)
        {
            if (down == DownPhase.Down) PlayFrom(knockdownState, 0.08f, knockdownStartTime);
            else if (down == DownPhase.GettingUp) PlayFromEnd(getUpState, 0.15f);
            lastDown = down;
        }
        if (down == DownPhase.Down || down == DownPhase.GettingUp)
        {
            mode = Mode.Hit;
            lastStaggerCount = ai.StaggerCount;
            return;
        }

        // 每次被打出硬直都重新播放受击动作
        bool newStagger = ai.StaggerCount != lastStaggerCount;
        lastStaggerCount = ai.StaggerCount;
        if (ai.State == EnemyState.Stagger)
        {
            if (newStagger || mode != Mode.Hit) Play(hitState, 0.05f);
            mode = Mode.Hit;
            return;
        }

        // 攻击动作在 OnHitStarted 里播放
        if (ai.State == EnemyState.Attack) return;

        if (mode != Mode.Locomotion)
        {
            animator.CrossFadeInFixedTime(locomotionState, returnFade, 0);
            mode = Mode.Locomotion;
        }
    }

    /// <summary>
    /// 播放爬起来的动作。没有专门的爬起动作时，Setup Enemy Animation 会把倒地动作设成倒着播
    /// （同时把参数 GetUpReversed 设成 1），倒着播要从动作的结尾开始
    /// </summary>
    void PlayFromEnd(string state, float fade)
    {
        int hash = Animator.StringToHash(state);
        if (!animator.HasState(0, hash)) return;
        bool reversed = HasParameter(GetUpReversedId) && animator.GetFloat(GetUpReversedId) > 0.5f;
        animator.CrossFade(hash, fade, 0, reversed ? 1f : 0f);
    }

    bool HasParameter(int hash)
    {
        foreach (var p in animator.parameters)
            if (p.nameHash == hash) return true;
        return false;
    }

    static readonly int GetUpReversedId = Animator.StringToHash("GetUpReversed");

    /// <summary>从动作的某个位置（0~1）开始播</summary>
    void PlayFrom(string state, float fade, float normalizedStart)
    {
        int hash = Animator.StringToHash(state);
        if (!animator.HasState(0, hash)) return;
        animator.CrossFade(hash, fade, 0, Mathf.Clamp01(normalizedStart));
    }

    /// <summary>播放一个动作，就算正在播这个动作也从头播（比如连续两次同样的攻击）</summary>
    void Play(string state, float fade)
    {
        int hash = Animator.StringToHash(state);
        if (!animator.HasState(0, hash)) return;
        var current = animator.GetCurrentAnimatorStateInfo(0);
        if (current.shortNameHash == hash && !animator.IsInTransition(0))
            animator.Play(hash, 0, 0f);
        else
            animator.CrossFadeInFixedTime(hash, fade, 0, 0f);
    }
}
