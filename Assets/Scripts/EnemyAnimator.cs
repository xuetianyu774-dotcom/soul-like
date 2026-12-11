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
    [Tooltip("崩架势：踉跄着跪下（播完自动接着跪着喘气）")]
    public string brokenState = "Broken";
    [Tooltip("崩架势后站起来（把跪下的动作倒着播）")]
    public string brokenRecoverState = "BrokenRecover";

    [Header("处决 / 被处决")]
    [Tooltip("处决倒地的主角时，身体往前弯多少度（让剑劈得到地上）")]
    public float executeLeanAngle = 35f;
    [Tooltip("被主角的剑捅进去后，过多久身体就“挂”住不动（秒）：先抖一下，再软在剑上")]
    public float impaleSlumpTime = 0.15f;
    [Tooltip("剑从正面捅进来：身体往前弯多少度（弯腰趴在剑上）")]
    public float impaleLeanAngle = 40f;
    [Tooltip("剑从背后捅进来：身体往后仰多少度（被剑挑起来，靠在主角身上）")]
    public float impaleArchAngle = 32f;
    [Tooltip("挂在剑上时头再往同一边垂下 / 仰起多少度")]
    public float impaleHeadAngle = 25f;
    [Tooltip("挂在剑上时被挑起来多高（米）：脚尖离开地面一点")]
    public float impaleLift = 0.12f;
    [Tooltip("被一脚踢下剑踢死：往外倒在地上用多久（秒），摔到地上才散架")]
    public float kickToppleTime = 0.65f;
    [Tooltip("被一脚踢下剑踢死：倒下去多少度（90 = 平躺在地上）")]
    public float kickToppleAngle = 80f;
    [Tooltip("崩架势跪着时自动把模型抬高，膝盖、脚尖不陷进地里（跪下的动作是别的体型录的，骷髅腿的比例不一样）")]
    public bool keepKneesAboveGround = true;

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
    bool heldWhileBroken;

    void Awake()
    {
        ai = GetComponent<EnemyAI>();
        health = GetComponent<EnemyHealth>();
        characterController = GetComponent<CharacterController>();
        if (animator == null) animator = GetComponentInChildren<Animator>();
        if (animator != null) { animator.applyRootMotion = false; baseCulling = animator.cullingMode; } // 位置由 EnemyAI 控制
    }

    AnimatorCullingMode baseCulling;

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
        animator.speed = Time.time < frozenUntil ? 0f
            : ai.DiedFromKick ? 0.15f // 被踢死、正往外倒：保持挨打的姿势，只慢慢动一点
            : ai.IsImpaled && ai.ImpaledTime > impaleSlumpTime ? 0.05f // 挂在剑上：几乎不动
            : ai.IsHoldingWindup && ai.State == EnemyState.Attack ? 0.04f : 1f;
        // 处决 / 被处决时骨头是在动画上面再掰的：这时动画必须每一帧都重新摆好骨头，
        // 不然（模型不在镜头里、动画偷懒不更新时）掰的角度、抬的高度会一帧一帧叠上去
        bool posing = ai.IsImpaled || ai.DiedFromKick || impaleBlend > 0f || ai.ExecuteLean > 0f;
        animator.cullingMode = posing ? AnimatorCullingMode.AlwaysAnimate : baseCulling;
        animator.SetFloat(ActionSpeed, attackAnimSpeed * Mathf.Max(0.1f, ai.actionSpeed));
        UpdateLocomotionParameters();
        UpdateMode();
        UpdateGuard();
    }

    Vector3 modelBasePosition;
    bool hasModelBase;
    float appliedLift; // 现在抬高了多少（米）
    static readonly HumanBodyBones[] LegBones =
    {
        HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot, HumanBodyBones.LeftToes, HumanBodyBones.RightToes,
        HumanBodyBones.LeftLowerLeg, HumanBodyBones.RightLowerLeg,
    };

    /// <summary>
    /// 崩架势（跪下、跪着、站起来）时：动画算完以后看最低的那根腿骨，陷进地里就把模型往上抬，离开崩架势再慢慢放回去。
    /// 在 LateUpdate 里做，这时骨头已经摆好了这一帧的姿势
    /// </summary>
    static readonly HumanBodyBones[] LeanBones = { HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.UpperChest };
    static readonly float[] LeanShare = { 0.5f, 0.3f, 0.2f };

    /// <summary>处决倒地的主角：剑劈下去时身体往前弯</summary>
    void ApplyExecuteLean()
    {
        if (animator == null || !animator.isHuman) return;
        float angle = executeLeanAngle * ai.ExecuteLean;
        if (angle <= 0.01f) return;
        for (int i = 0; i < LeanBones.Length; i++)
        {
            Transform bone = animator.GetBoneTransform(LeanBones[i]);
            if (bone != null) bone.rotation = Quaternion.AngleAxis(angle * LeanShare[i], transform.right) * bone.rotation;
        }
    }

    float impaleBlend;     // 挂在剑上的姿势有多少（0~1）
    Vector3 impaleToward;  // 身体往哪边弯（指向主角）
    bool impaleFromFront;
    static readonly HumanBodyBones[] HeadBones = { HumanBodyBones.Neck, HumanBodyBones.Head };

    /// <summary>
    /// 被主角的剑捅穿、挂在剑上：身体往主角那边弯（正面捅 = 弯腰趴在剑上，背后捅 = 往后仰），头也垂下 / 仰起，
    /// 整个人被挑起来一点，刚捅进去时抖几下。被一脚踢死：保持这个姿势，以脚底为轴往外倒在地上（倒到地上 BoneScatter 才散架）
    /// </summary>
    void ApplyImpalePose()
    {
        if (animator == null || !animator.isHuman) return;
        bool kicked = ai.DiedFromKick;
        if (ai.IsImpaled)
        {
            impaleToward = ai.ImpalerDirection;
            impaleFromFront = Vector3.Dot(transform.forward, impaleToward) > 0f;
            impaleBlend = Mathf.SmoothStep(0f, 1f, ai.ImpaledTime / 0.25f);
        }
        else if (!kicked) impaleBlend = Mathf.MoveTowards(impaleBlend, 0f, Time.deltaTime / 0.25f);
        if (impaleBlend <= 0.001f && !kicked) return;

        Vector3 axis = Vector3.Cross(Vector3.up, impaleToward); // 绕这根轴转正角度 = 上半身往主角那边倒
        if (axis.sqrMagnitude < 0.0001f) return;
        axis.Normalize();
        float body = (impaleFromFront ? impaleLeanAngle : impaleArchAngle) * impaleBlend;
        if (ai.IsImpaled) body += Mathf.Sin(ai.ImpaledTime * 38f) * 2.5f * Mathf.Exp(-ai.ImpaledTime * 2.5f); // 刚捅进去抖几下

        Transform hips = animator.GetBoneTransform(HumanBodyBones.Hips);
        if (hips != null) hips.position += Vector3.up * impaleLift * transform.lossyScale.y * impaleBlend;
        for (int i = 0; i < LeanBones.Length; i++)
        {
            Transform bone = animator.GetBoneTransform(LeanBones[i]);
            if (bone != null) bone.rotation = Quaternion.AngleAxis(body * LeanShare[i], axis) * bone.rotation;
        }
        foreach (var b in HeadBones)
        {
            Transform bone = animator.GetBoneTransform(b);
            if (bone != null) bone.rotation = Quaternion.AngleAxis(impaleHeadAngle * 0.5f * impaleBlend, axis) * bone.rotation;
        }

        // 被踢死：以脚底为轴，往远离主角的方向倒下去（越倒越快，像真的摔倒）
        if (kicked && hips != null)
        {
            float t = Mathf.Clamp01((Time.time - ai.KickedOffAt) / Mathf.Max(0.05f, kickToppleTime));
            hips.RotateAround(transform.position, -axis, kickToppleAngle * t * t);
        }
    }

    void LateUpdate()
    {
        ApplyExecuteLean();
        ApplyImpalePose();
        if (animator == null || (!keepKneesAboveGround && appliedLift <= 0f)) return;
        Transform model = animator.transform;
        if (model == transform) return; // 动画在根物体上（不会有这种情况），不能动根物体
        if (!hasModelBase) { modelBasePosition = model.localPosition; hasModelBase = true; }

        DownPhase down = ai.Down;
        bool kneeling = keepKneesAboveGround && (down == DownPhase.Broken || down == DownPhase.Recovering || heldWhileBroken);
        float scale = Mathf.Max(0.01f, transform.lossyScale.y);
        float wanted = 0f;
        if (kneeling)
        {
            float lowest = float.MaxValue;
            foreach (var bone in LegBones)
            {
                Transform t = animator.GetBoneTransform(bone);
                if (t != null) lowest = Mathf.Min(lowest, t.position.y);
            }
            // 不抬的时候最低的骨头在哪（骨头的中心离地留 2 厘米，大块头按体型放大）
            if (lowest < float.MaxValue)
                wanted = Mathf.Clamp(0.02f * scale - (lowest - appliedLift - transform.position.y), 0f, 0.5f * scale);
        }
        float before = appliedLift;
        appliedLift = Mathf.MoveTowards(appliedLift, wanted, 1.5f * scale * Time.deltaTime);
        if (Mathf.Approximately(before, appliedLift) && appliedLift <= 0f) return;
        float parentScale = model.parent != null ? Mathf.Max(0.01f, model.parent.lossyScale.y) : 1f;
        model.localPosition = modelBasePosition + Vector3.up * (appliedLift / parentScale);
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

    float scriptedUntil = -1f;

    /// <summary>
    /// 直接播放一个动作（Boss 登场的怒吼）：seconds 秒内不会被切回站立，之后自动回到站立。
    /// 按顺序找第一个存在的动作名，一个都没有就返回 false
    /// </summary>
    public bool PlayScripted(float seconds, params string[] states)
    {
        if (animator == null) return false;
        foreach (var state in states)
        {
            int hash = Animator.StringToHash(state);
            if (!animator.HasState(0, hash)) continue;
            animator.CrossFadeInFixedTime(hash, 0.2f, 0, 0f);
            mode = Mode.Attack;
            scriptedUntil = Time.time + seconds;
            return true;
        }
        return false;
    }

    /// <summary>马上切到站立（不过渡、不播爬起来的动作）：Boss 登场时骨头要拼到站着的姿势上</summary>
    public void SnapToLocomotion()
    {
        if (animator == null) return;
        animator.Play(locomotionState, 0, 0f);
        animator.Update(0f);
        mode = Mode.Locomotion;
        scriptedUntil = -1f;
        lastStaggerCount = ai.StaggerCount;
        lastDown = ai.Down;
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
            if (mode != Mode.Dead && !ai.DiedFromKick) Play(deathState, 0.1f); // 被踢死的不播死亡动作：往外倒（ApplyImpalePose）
            mode = Mode.Dead;
            return;
        }

        // 被背刺：倒地 → 爬起（被抓住的那一下还是播放受击动作）
        DownPhase down = ai.Down;
        if (down != lastDown)
        {
            // 跪着被处决：保持跪着的姿势，挨刀那一下再倒下
            heldWhileBroken = down == DownPhase.Held && (lastDown == DownPhase.Broken || lastDown == DownPhase.Recovering);
            if (down == DownPhase.Down) PlayFrom(knockdownState, 0.08f, knockdownStartTime);
            else if (down == DownPhase.GettingUp) PlayFromEnd(getUpState, 0.15f);
            else if (down == DownPhase.Broken)
            {
                // 动画状态机里还没有崩架势的动作（没重新运行 Setup Enemy Animation）：先用受击动作
                if (!PlayFrom(brokenState, 0.08f, 0f)) Play(hitState, 0.05f);
            }
            else if (down == DownPhase.Recovering) PlayFrom(brokenRecoverState, 0.2f, 1f); // 倒着播：从跪着站起来
            lastDown = down;
        }
        if (down == DownPhase.Down || down == DownPhase.GettingUp || down == DownPhase.Broken || down == DownPhase.Recovering || heldWhileBroken)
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

        // 冲刺劈砍跑过去的那一段：播放跑步动画（跑完开始抬手时 OnHitStarted 会播出招动作）
        if (ai.IsDashing)
        {
            if (mode != Mode.Locomotion) animator.CrossFadeInFixedTime(locomotionState, 0.15f, 0);
            mode = Mode.Locomotion;
            return;
        }

        // 攻击动作在 OnHitStarted 里播放
        if (ai.State == EnemyState.Attack) return;
        if (Time.time < scriptedUntil) return; // 正在播登场怒吼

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

    /// <summary>从动作的某个位置（0~1）开始播。没有这个动作返回 false</summary>
    bool PlayFrom(string state, float fade, float normalizedStart)
    {
        int hash = Animator.StringToHash(state);
        if (!animator.HasState(0, hash)) return false;
        animator.CrossFade(hash, fade, 0, Mathf.Clamp01(normalizedStart));
        return true;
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
