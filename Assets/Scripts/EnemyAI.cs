using System;
using UnityEngine;
using Random = UnityEngine.Random;

/// <summary>一套攻击（可以是单刀，也可以是连招）</summary>
[Serializable]
public class EnemyAttackPattern
{
    public string name = "Slash";
    [Tooltip("离玩家至少多远才会用这招（米）。飞扑这类突进招设大一点")]
    public float minRange = 0f;
    [Tooltip("离玩家最多多远会用这招（米）。0 = 用 AI 的 Attack Range。\n" +
             "突进招（第一刀有 Windup Lunge）不看这个，自动按“冲过去 + 判定长度能不能够到玩家”来算")]
    public float maxRange = 0f;
    [Tooltip("整套出完后的额外破绽（秒）：站着不动、不转身，可以反击或背刺")]
    public float endLag = 0.6f;
    [Tooltip("Boss 用：只有进入第二阶段（血量降到一半）以后才会用这招")]
    public bool phase2Only = false;
    public AttackData[] hits =
    {
        new AttackData { name = "Slash", damage = 20f, windup = 0.5f, active = 0.15f, recovery = 0.6f, lunge = 0.6f,
                         swingStart = new Vector3(10f, 70f, 0f), swingEnd = new Vector3(10f, -70f, 0f) },
    };
}

public enum EnemyState { Idle, Chase, Attack, Stagger, Return }

/// <summary>被背刺的过程：被抓住 → 倒地 → 爬起来</summary>
public enum DownPhase { None, Held, Down, GettingUp }

/// <summary>挨打时会不会播放受击动作、被打断</summary>
public enum HitReaction
{
    /// <summary>每一下都会被打出受击硬直（就算正在出招也会被打断）</summary>
    Always,
    /// <summary>走路、站着时挨打会受击；出招时有霸体，只有韧性被打穿才会被打断</summary>
    NotWhileAttacking,
    /// <summary>只有韧性被打穿才会硬直（Boss）</summary>
    PoiseOnly,
}

/// <summary>
/// 简单的敌人 AI（状态机）：
///   Idle   待机，看到玩家就开始追
///   Chase  追玩家；够近并且冷却好了就出招，冷却中会在玩家身边左右游走
///   Attack 出招：抬手（剑变橙色预警）→ 出伤害 → 收招
///   Stagger 被打出硬直，什么都做不了
///   Return 玩家跑远了或死了，走回出生点
/// 不会绕路（没有寻路），遇到墙会被挡住。
/// </summary>
[RequireComponent(typeof(CharacterController))]
[RequireComponent(typeof(EnemyHealth))]
public class EnemyAI : MonoBehaviour
{
    [Header("武器")]
    public Transform weaponPivot;
    [Tooltip("抬手时变色预警的那个模型（剑）")]
    public Renderer weaponRenderer;
    public Vector3 idlePose = new Vector3(70f, 0f, 0f);
    public Color telegraphColor = new Color(1f, 0.45f, 0.1f);

    [Header("感知")]
    [Tooltip("多远能看见玩家")]
    public float detectRange = 12f;
    [Tooltip("视野角度（度）：只看得见正前方这个扇形里的玩家，背后看不见")]
    [Range(10f, 360f)] public float viewAngle = 120f;
    [Tooltip("玩家冲刺时（脚步声大），多远之内就算在背后也会被听见")]
    public float hearingRange = 6f;
    [Tooltip("贴得这么近（米）就算在背后也会察觉。设成 0 就可以随便偷偷摸到背后")]
    public float senseRange = 0f;
    [Tooltip("玩家跑出这个距离就放弃追击")]
    public float loseRange = 22f;
    public float eyeHeight = 1.6f;
    public LayerMask sightMask = ~0;

    [Header("移动")]
    [Tooltip("走路速度：靠近玩家、绕着玩家游走、回家时用")]
    public float moveSpeed = 3.5f;
    [Tooltip("离玩家比这个远（米）就跑起来追")]
    public float runDistance = 4f;
    [Tooltip("跑步速度是走路速度的几倍")]
    public float runSpeedMultiplier = 1.6f;
    public float turnSpeed = 8f;
    [Tooltip("抬手时转向的速度，越小越容易被侧面翻滚躲开")]
    public float windupTurnSpeed = 3f;
    [Tooltip("最快每秒转多少度。越小越容易绕到背后背刺")]
    public float maxTurnSpeed = 180f;
    [Tooltip("被背刺爬起来后，短时间内转向玩家的速度（度/秒），不受上面的限制")]
    public float getUpTurnSpeed = 540f;
    [Tooltip("离玩家多近就不再往前走")]
    public float stopDistance = 1.6f;
    public float gravity = -20f;

    [Header("攻击")]
    [Tooltip("离玩家多近才会出招")]
    public float attackRange = 2.2f;
    [Tooltip("要大致面朝玩家（误差小于这个角度）才会出招，不会背对着玩家空挥")]
    public float attackFacingAngle = 35f;
    [Tooltip("命中判定的长度")]
    public float reach = 1.8f;
    [Tooltip("命中判定的宽度")]
    public float width = 1.6f;
    public float minAttackCooldown = 1.2f;
    public float maxAttackCooldown = 2.4f;
    [Tooltip("打中玩家时把玩家击退的速度")]
    public float knockback = 5f;
    public EnemyAttackPattern[] patterns = { new EnemyAttackPattern() };

    [Header("被背刺后倒地")]
    [Tooltip("背刺刺中后，从倒下到完全爬起来一共多久（秒）。运行 Setup Enemy Animation 会按动作长度自动设置")]
    public float knockdownTime = 2.6f;
    [Tooltip("其中爬起来的动作占多久（秒）")]
    public float getUpTime = 1.0f;
    [Tooltip("爬起来之后多久之内不能再被背刺（秒）")]
    public float backstabImmunity = 2f;

    [Header("破防（被踢中）")]
    [Tooltip("举盾时被踢中，破防硬直多久（秒）")]
    public float guardBreakDuration = 1.5f;

    [Header("Boss 用")]
    [Tooltip("能不能被背刺（大部分 Boss 不能）")]
    public bool canBeBackstabbed = true;
    [Tooltip("出招速度倍率：1 = 正常，1.2 = 快 20%（Boss 第二阶段会调高）")]
    public float actionSpeed = 1f;
    [Tooltip("伤害倍率（Boss 第二阶段会调高）")]
    public float damageMultiplier = 1f;

    [Header("硬直")]
    [Tooltip("韧性：短时间内受到这么多伤害就会硬直（打断出招）")]
    public float poise = 35f;
    [Tooltip("韧性被打穿后硬直多久（秒）")]
    public float staggerDuration = 0.6f;
    [Tooltip("多久没挨打，累积的伤害就清零")]
    public float poiseResetTime = 2f;

    [Header("受击反应")]
    [Tooltip("Always = 每一下都受击；NotWhileAttacking = 出招时有霸体；PoiseOnly = 只有韧性被打穿才硬直")]
    public HitReaction hitReaction = HitReaction.Always;
    [Tooltip("普通受击的硬直时间（秒）")]
    public float flinchDuration = 0.45f;
    [Tooltip("受击一次之后，多久之内不会再被普通攻击打出受击（秒）。0 = 每一下都受击；大块头设大一点，不会被一直压着打")]
    public float flinchCooldown = 0f;

    [Header("被打倒")]
    [Tooltip("在 knockdownWindow 秒之内受到这么多伤害就会倒地（0 = 不会被打倒）")]
    public float knockdownDamage = 65f;
    [Tooltip("统计伤害的时间窗口（秒）")]
    public float knockdownWindow = 3f;
    [Tooltip("爬起来之后多久之内不会再被打倒（秒）")]
    public float knockdownImmunity = 3f;
    [Tooltip("被打倒时往后飞的速度（米/秒）")]
    public float knockdownLaunch = 8f;
    [Tooltip("被打倒时往上弹的速度（米/秒），越大飞得越高、越久")]
    public float knockdownLift = 3.2f;
    [Tooltip("普通受击时往后退的速度（米/秒）")]
    public float flinchPush = 2f;
    [Tooltip("在地上滑行时的减速（越大停得越快）")]
    public float pushFriction = 7f;

    public EnemyState State { get; private set; }
    /// <summary>出招的哪一段（抬手 / 出伤害 / 收招）</summary>
    public AttackPhase Phase => phase;
    /// <summary>被打出硬直（或被背刺）的次数，动画脚本用来判断要不要重新播放受击动作</summary>
    public int StaggerCount { get; private set; }
    /// <summary>被打倒的次数（不算背刺）</summary>
    public int KnockdownCount { get; private set; }
    /// <summary>倒地值：最近 knockdownWindow 秒受到的伤害占 knockdownDamage 的比例（0~1）</summary>
    public float KnockdownMeter
    {
        get
        {
            if (knockdownDamage <= 0f) return 0f;
            PruneRecentDamage();
            return Mathf.Clamp01(RecentDamage() / knockdownDamage);
        }
    }
    /// <summary>每一刀开始抬手时触发（动画脚本用来播放对应的攻击动作）</summary>
    public event Action<AttackData> HitStarted;
    /// <summary>每一刀真正砍下来（开始出伤害）时触发（Boss 用来放冲击波）</summary>
    public event Action<AttackData> ActiveStarted;

    /// <summary>第二阶段（会用 phase2Only 的招式）</summary>
    public bool Enraged { get; set; }
    /// <summary>沉睡中（Boss 战开始前躺在地上，什么都不做）</summary>
    public bool Dormant { get; private set; }
    /// <summary>延迟攻击：刀举在最高处停住的那一段（动画脚本用来放慢动作）</summary>
    public bool IsHoldingWindup { get; private set; }

    /// <summary>现在能不能被背刺：正在出招时不行，但收招的破绽可以</summary>
    public bool CanBeBackstabbed => canBeBackstabbed && !Dormant && Down == DownPhase.None && Time.time >= backstabImmuneUntil
        && (State != EnemyState.Attack || phase == AttackPhase.Recovery);

    /// <summary>被背刺的哪个阶段（动画脚本用来播放倒地、爬起）</summary>
    public DownPhase Down { get; private set; }

    /// <summary>跑步速度（动画脚本用来算跑步动画的播放速度）</summary>
    public float RunSpeed => moveSpeed * Mathf.Max(1f, runSpeedMultiplier);

    /// <summary>正在举盾防御（以后的盾兵用）。被踢中会破防</summary>
    public bool IsGuarding { get; set; }
    /// <summary>破防次数（以后的盾兵、动画脚本可以用来播放破防动作）</summary>
    public int GuardBreakCount { get; private set; }

    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

    CharacterController cc;
    EnemyHealth health;
    PlayerStats player;
    PlayerController playerController;
    Vector3 homePosition;
    Quaternion homeRotation;
    float verticalVelocity;

    // 攻击
    EnemyAttackPattern pattern;
    EnemyAttackPattern lastPattern;
    int hitIndex;
    AttackPhase phase;
    float phaseTimer;
    bool hitLanded;
    float attackCooldown;
    float holdTimer;

    // 游走 / 硬直
    float strafeDirection = 1f;
    float strafeSwitchTime;
    float staggerTimer;
    float poiseDamage;
    float lastHitTime;
    Vector3 pushVelocity;        // 被打退 / 打飞的水平速度
    Vector3 pendingPush;         // 等顿帧结束再飞出去
    float pendingLift;
    float pendingPushTime = -1f;
    bool airborne;
    float flinchImmuneUntil;
    float knockdownImmuneUntil;
    readonly System.Collections.Generic.List<Vector2> recentDamage = new System.Collections.Generic.List<Vector2>(); // x = 时间，y = 伤害
    float backstabImmuneUntil;
    float quickTurnUntil;

    MaterialPropertyBlock propertyBlock;
    bool weaponTinted;

    AttackData CurrentHit => pattern.hits[hitIndex];

    void Awake()
    {
        cc = GetComponent<CharacterController>();
        health = GetComponent<EnemyHealth>();
        propertyBlock = new MaterialPropertyBlock();
        homePosition = transform.position;
        homeRotation = transform.rotation;
    }

    void OnEnable()
    {
        health.Damaged += OnDamaged;
        health.Died += OnDied;
        health.Respawned += OnRespawned;
    }

    void OnDisable()
    {
        health.Damaged -= OnDamaged;
        health.Died -= OnDied;
        health.Respawned -= OnRespawned;
    }

    void Update()
    {
        if (!health.IsAlive) return;
        if (player == null) player = FindAnyObjectByType<PlayerStats>();

        attackCooldown -= Time.deltaTime;
        if (Time.time - lastHitTime > poiseResetTime) poiseDamage = 0f;

        Vector3 horizontal = Vector3.zero;
        switch (State)
        {
            case EnemyState.Idle: horizontal = UpdateIdle(); break;
            case EnemyState.Chase: horizontal = UpdateChase(); break;
            case EnemyState.Attack: horizontal = UpdateAttack(); break;
            case EnemyState.Stagger: horizontal = UpdateStagger(); break;
            case EnemyState.Return: horizontal = UpdateReturn(); break;
        }

        horizontal += UpdatePush();

        if (cc.isGrounded && verticalVelocity < 0f) verticalVelocity = -2f;
        verticalVelocity += gravity * Time.deltaTime;
        cc.Move((horizontal + Vector3.up * verticalVelocity) * Time.deltaTime);

        UpdateWeaponPose();
    }

    // ---------- 各个状态 ----------

    Vector3 UpdateIdle()
    {
        if (PlayerAlive() && CanSeePlayer()) State = EnemyState.Chase;
        return Vector3.zero;
    }

    Vector3 UpdateChase()
    {
        if (!PlayerAlive()) { State = EnemyState.Return; return Vector3.zero; }

        Vector3 toPlayer = FlatTo(player.transform.position);
        float distance = toPlayer.magnitude;
        if (distance > loseRange) { State = EnemyState.Return; return Vector3.zero; }

        // 刚爬起来：很快转向玩家；平时：转身有速度上限（可以绕背）
        if (Time.time < quickTurnUntil) Face(toPlayer, 20f, getUpTurnSpeed);
        else Face(toPlayer, turnSpeed);

        bool facingPlayer = Vector3.Angle(transform.forward, toPlayer) <= attackFacingAngle;
        if (attackCooldown <= 0f && facingPlayer && TryPickPattern(distance, out EnemyAttackPattern next))
        {
            StartPattern(next);
            return Vector3.zero;
        }

        if (distance > stopDistance)
            return toPlayer.normalized * (distance > runDistance ? RunSpeed : moveSpeed);

        // 贴近玩家但还在冷却：左右游走，时不时换方向
        if (Time.time >= strafeSwitchTime)
        {
            strafeDirection = Random.value < 0.5f ? -1f : 1f;
            strafeSwitchTime = Time.time + Random.Range(1f, 2f);
        }
        return transform.right * strafeDirection * moveSpeed * 0.5f;
    }

    Vector3 UpdateAttack()
    {
        float speed = Mathf.Max(0.1f, actionSpeed);
        phaseTimer += Time.deltaTime * speed;
        AttackData hit = CurrentHit;
        Vector3 velocity = Vector3.zero;

        // 延迟攻击：刀举到最高处（抬手 85%）先停住一会儿，再砍下来
        IsHoldingWindup = false;
        if (phase == AttackPhase.Windup && hit.windupHold > 0f && holdTimer < hit.windupHold && phaseTimer >= hit.windup * 0.85f)
        {
            holdTimer += Time.deltaTime;
            phaseTimer = hit.windup * 0.85f;
            IsHoldingWindup = true;
            if (PlayerAlive()) Face(FlatTo(player.transform.position), windupTurnSpeed); // 停住时还会慢慢对准玩家
            return Vector3.zero;
        }

        switch (phase)
        {
            case AttackPhase.Windup:
                // 抬手时慢慢转向玩家：转得慢，所以往侧面翻滚能躲开
                if (PlayerAlive()) Face(FlatTo(player.transform.position), windupTurnSpeed);
                SetWeaponTint(true);
                // 飞扑这类突进招：抬手时往玩家现在的位置冲，冲多远看玩家离多远，刚好落在能劈中的地方
                if (hit.windupLunge > 0f) velocity = LeapVelocity(hit);
                if (phaseTimer >= hit.windup)
                {
                    NextPhase(AttackPhase.Active, hit.windup);
                    ActiveStarted?.Invoke(hit);
                    // 出刀的风声：大块头的声音更低沉
                    float scale = transform.lossyScale.y;
                    GameFeel.Swing(transform.position + Vector3.up * scale, scale > 1.2f || hit.damage >= 40f, 1f / Mathf.Max(0.7f, scale));
                }
                break;

            case AttackPhase.Active:
                SetWeaponTint(false);
                velocity = transform.forward * (hit.lunge / Mathf.Max(0.01f, hit.active)) * speed;
                CheckHitPlayer(hit);
                if (phaseTimer >= hit.active) NextPhase(AttackPhase.Recovery, hit.active);
                break;

            case AttackPhase.Recovery:
                // 整套的最后一刀：收招后再加一段破绽（站着不动、不转身）
                bool lastHit = hitIndex + 1 >= pattern.hits.Length;
                float recovery = hit.recovery + (lastHit ? Mathf.Max(0f, pattern.endLag) : 0f);
                if (phaseTimer >= recovery)
                {
                    if (!lastHit)
                    {
                        hitIndex++;
                        StartHit(); // 连招的下一刀
                    }
                    else
                    {
                        EndPattern();
                    }
                }
                break;
        }
        return velocity;
    }

    Vector3 UpdateStagger()
    {
        if (Dormant) return Vector3.zero; // 沉睡：一直躺着，等 WakeUp
        staggerTimer -= Time.deltaTime;

        // 倒在地上，剩下的时间够爬起来了 → 开始爬
        if (Down == DownPhase.Down && staggerTimer <= getUpTime) Down = DownPhase.GettingUp;

        if (staggerTimer <= 0f)
        {
            if (Down != DownPhase.None)
            {
                // 刚从背刺 / 倒地里恢复：一段时间内不能再被背刺、打倒（不然可以一直压在地上打）
                Down = DownPhase.None;
                backstabImmuneUntil = Time.time + backstabImmunity;
                knockdownImmuneUntil = Time.time + knockdownImmunity;
                recentDamage.Clear();
                quickTurnUntil = Time.time + 0.8f; // 爬起来马上转身找玩家
            }
            State = PlayerAlive() ? EnemyState.Chase : EnemyState.Return;
        }
        return Vector3.zero;
    }

    Vector3 UpdateReturn()
    {
        if (PlayerAlive() && CanSeePlayer())
        {
            State = EnemyState.Chase;
            return Vector3.zero;
        }

        Vector3 toHome = FlatTo(homePosition);
        if (toHome.magnitude < 0.3f)
        {
            transform.rotation = Quaternion.Slerp(transform.rotation, homeRotation, turnSpeed * Time.deltaTime);
            State = EnemyState.Idle;
            return Vector3.zero;
        }
        Face(toHome, turnSpeed);
        return toHome.normalized * moveSpeed;
    }

    // ---------- 攻击 ----------

    /// <summary>
    /// 挑一套攻击：只挑距离合适的；有好几套可选时，不连续用同一套（招式不会太单调）
    /// </summary>
    bool TryPickPattern(float distance, out EnemyAttackPattern picked)
    {
        picked = null;
        if (patterns == null || patterns.Length == 0) return false;

        int count = 0;
        EnemyAttackPattern fallback = null;
        foreach (var p in patterns)
        {
            if (p.phase2Only && !Enraged) continue;
            if (!InRange(p, distance)) continue;
            fallback = p;
            if (p == lastPattern) continue;
            count++;
            if (Random.Range(0, count) == 0) picked = p; // 在能用的招里随机挑一个，每个机会一样
        }
        if (picked == null) picked = fallback; // 只有上次那一套能用
        return picked != null;
    }

    bool InRange(EnemyAttackPattern p, float distance)
    {
        if (p == null || p.hits == null || p.hits.Length == 0) return false;
        float scale = transform.lossyScale.y;
        AttackData first = p.hits[0];
        float max = first.windupLunge > 0f ? LeapReach(first)        // 突进招：够得着才用
            : p.maxRange > 0f ? p.maxRange * scale : attackRange;
        return distance >= p.minRange * scale && distance <= max;
    }

    /// <summary>突进招最远能打到多远：抬手时冲的距离 + 出招时踏的步 + 刀的判定长度</summary>
    float LeapReach(AttackData hit) => hit.windupLunge + hit.lunge + reach + 0.2f;

    /// <summary>
    /// 突进招抬手时的速度：把“还要冲多远才够得着”平均分到剩下的抬手时间里。
    /// 玩家近就冲得少，玩家跑开了就追着冲，最快不超过 Windup Lunge 设的距离；已经够得着就不再往前。
    /// </summary>
    Vector3 LeapVelocity(AttackData hit)
    {
        if (!PlayerAlive()) return Vector3.zero;
        float landDistance = reach * 0.6f; // 落在离玩家这么远的地方，玩家刚好在刀的判定中间
        float need = FlatTo(player.transform.position).magnitude - landDistance - hit.lunge; // 出招时还会再踏一步
        if (need <= 0f) return Vector3.zero;
        float speed = Mathf.Max(0.1f, actionSpeed);
        float timeLeft = Mathf.Max(0.05f, (hit.windup - phaseTimer) / speed);
        float maxSpeed = hit.windupLunge / Mathf.Max(0.01f, hit.windup) * speed;
        return transform.forward * Mathf.Min(need / timeLeft, maxSpeed);
    }

    void StartPattern(EnemyAttackPattern next)
    {
        pattern = next;
        lastPattern = next;
        hitIndex = 0;
        State = EnemyState.Attack;
        StartHit();
    }

    void StartHit()
    {
        phase = AttackPhase.Windup;
        phaseTimer = 0f;
        holdTimer = 0f;
        hitLanded = false;
        HitStarted?.Invoke(CurrentHit);
    }

    void NextPhase(AttackPhase next, float previousDuration)
    {
        phase = next;
        phaseTimer -= previousDuration;
    }

    void EndPattern()
    {
        SetWeaponTint(false);
        phase = AttackPhase.None;
        attackCooldown = Random.Range(minAttackCooldown, maxAttackCooldown);
        State = EnemyState.Chase;
    }

    void GetHitBox(out Vector3 center, out Vector3 halfExtents)
    {
        float scale = transform.lossyScale.y;
        center = transform.position + Vector3.up * scale + transform.forward * (reach * 0.5f + 0.2f);
        halfExtents = new Vector3(width * 0.5f, 0.9f * scale, reach * 0.5f);
    }

    void CheckHitPlayer(AttackData hit)
    {
        if (hitLanded) return;
        GetHitBox(out Vector3 center, out Vector3 halfExtents);
        foreach (var col in Physics.OverlapBox(center, halfExtents, transform.rotation, ~0, QueryTriggerInteraction.Ignore))
        {
            var target = col.GetComponentInParent<PlayerStats>();
            if (target == null) continue;
            // 玩家在翻滚（无敌帧）时 TakeDamage 会返回 false，这一刀还可以在后面的帧打中
            if (target.TakeDamage(hit.damage * damageMultiplier, transform.forward * knockback))
                hitLanded = true;
            return;
        }
    }

    // ---------- 事件 ----------

    void OnDamaged(float amount)
    {
        lastHitTime = Time.time;
        if (State == EnemyState.Idle || State == EnemyState.Return) State = EnemyState.Chase; // 被偷袭也会反击

        // 被抓住的时候挨的这一下就是背刺：倒地，躺一会儿再爬起来
        if (Down == DownPhase.Held)
        {
            Down = DownPhase.Down;
            staggerTimer = Mathf.Max(staggerTimer, knockdownTime);
            attackCooldown = Mathf.Max(attackCooldown, 0.8f);
            return;
        }
        if (Down != DownPhase.None) return; // 倒在地上被补刀：不会再被打出硬直，照样掉血

        // 短时间内挨了太多伤害：直接打倒
        if (RegisterKnockdownDamage(amount))
        {
            ForceKnockdown();
            if (player != null)
            {
                Vector3 toPlayer = FlatTo(player.transform.position);
                if (toPlayer.sqrMagnitude > 0.0001f) transform.rotation = Quaternion.LookRotation(toPlayer); // 面朝玩家，往后倒
            }
            Push(knockdownLaunch, knockdownLift);
            KnockdownCount++;
            GameFeel.EnemyKnockedDown(this);
            return;
        }

        int before = StaggerCount;
        AddPoiseDamage(amount);
        if (StaggerCount != before) return; // 韧性被打穿，已经是大硬直了

        // 普通受击：播放受击动作，打断走路（Always 的敌人连出招也会被打断）
        if (ShouldFlinch())
        {
            flinchImmuneUntil = Time.time + flinchCooldown;
            Stagger(flinchDuration, false);
            Push(flinchPush, 0f);
        }
    }

    /// <summary>
    /// 被打退 / 打飞：方向是从玩家指向敌人。等 delay 秒（砍中的顿帧）之后才飞出去，打击感更重。
    /// 大块头（缩放大）飞得近一点
    /// </summary>
    public void Push(float speed, float lift, float delay = 0.07f)
    {
        if (speed <= 0f && lift <= 0f) return;
        Vector3 away = player != null ? -FlatTo(player.transform.position) : -transform.forward;
        away.y = 0f;
        away = away.sqrMagnitude > 0.0001f ? away.normalized : -transform.forward;
        float weight = Mathf.Max(1f, transform.lossyScale.y);
        pendingPush = away * speed / weight;
        pendingLift = lift / Mathf.Sqrt(weight);
        pendingPushTime = Time.time + delay;
    }

    /// <summary>正在被打飞（还在空中）</summary>
    public bool IsAirborne => airborne;

    Vector3 UpdatePush()
    {
        if (pendingPushTime >= 0f && Time.time >= pendingPushTime)
        {
            pushVelocity = pendingPush;
            if (pendingLift > 0f)
            {
                verticalVelocity = pendingLift;
                airborne = true;
            }
            pendingPushTime = -1f;
        }
        if (airborne && cc.isGrounded && verticalVelocity <= 0f) airborne = false;

        // 在空中几乎不减速，落地后在地上滑一小段停下
        float friction = airborne ? 0.3f : pushFriction;
        pushVelocity *= Mathf.Exp(-friction * Time.deltaTime);
        if (pushVelocity.sqrMagnitude < 0.01f) pushVelocity = Vector3.zero;
        return pushVelocity;
    }

    void ClearPush()
    {
        pushVelocity = Vector3.zero;
        pendingPushTime = -1f;
        airborne = false;
    }

    bool ShouldFlinch()
    {
        if (Time.time < flinchImmuneUntil || flinchDuration <= 0f) return false;
        switch (hitReaction)
        {
            case HitReaction.Always: return true;
            case HitReaction.NotWhileAttacking: return State != EnemyState.Attack;
            default: return false;
        }
    }

    /// <summary>记下这一下的伤害，返回 true = 这一段时间累积的伤害够把它打倒了</summary>
    bool RegisterKnockdownDamage(float amount)
    {
        if (knockdownDamage <= 0f || Time.time < knockdownImmuneUntil) return false;
        PruneRecentDamage();
        recentDamage.Add(new Vector2(Time.time, amount));
        if (RecentDamage() < knockdownDamage) return false;
        recentDamage.Clear();
        return true;
    }

    void PruneRecentDamage()
    {
        float oldest = Time.time - knockdownWindow;
        recentDamage.RemoveAll(hit => hit.x < oldest);
    }

    float RecentDamage()
    {
        float sum = 0f;
        foreach (var hit in recentDamage) sum += hit.y;
        return sum;
    }

    /// <summary>累积韧性伤害，超过韧性就硬直</summary>
    public void AddPoiseDamage(float amount)
    {
        if (!health.IsAlive || Down != DownPhase.None) return;
        lastHitTime = Time.time;
        poiseDamage += amount;
        if (poiseDamage >= poise) Stagger(staggerDuration);
    }

    /// <summary>
    /// 被踢中（破防招式）：举着盾就直接破防，硬直很久；没举盾就是一次额外的韧性伤害
    /// （踢一下就能打断普通剑士的出招，但打不动巨汉）
    /// </summary>
    public void ReceiveGuardBreak(float extraPoiseDamage)
    {
        if (!health.IsAlive || Down != DownPhase.None) return;
        if (State == EnemyState.Idle || State == EnemyState.Return) State = EnemyState.Chase;
        if (IsGuarding)
        {
            IsGuarding = false;
            GuardBreakCount++;
            Stagger(guardBreakDuration);
            return;
        }
        AddPoiseDamage(extraPoiseDamage);
    }

    void Stagger(float duration, bool resetPoise = true)
    {
        if (resetPoise) poiseDamage = 0f;
        IsHoldingWindup = false;
        SetWeaponTint(false);
        phase = AttackPhase.None;
        // 已经在硬直（比如正在被背刺）就不要把时间缩短
        staggerTimer = State == EnemyState.Stagger ? Mathf.Max(staggerTimer, duration) : duration;
        State = EnemyState.Stagger;
        StaggerCount++;
        attackCooldown = Mathf.Max(attackCooldown, 0.5f); // 硬直结束后不会立刻出招
    }

    // ---------- Boss 用 ----------

    /// <summary>沉睡：倒在地上一动不动，直到 WakeUp（Boss 战开始前）</summary>
    public void SetDormant()
    {
        Dormant = true;
        Down = DownPhase.Down;
        SetWeaponTint(false);
        phase = AttackPhase.None;
        IsHoldingWindup = false;
        poiseDamage = 0f;
        State = EnemyState.Stagger;
        staggerTimer = float.MaxValue;
    }

    /// <summary>醒过来：播放爬起来的动作，然后开始战斗</summary>
    public void WakeUp()
    {
        if (!Dormant) return;
        Dormant = false;
        staggerTimer = getUpTime;
        attackCooldown = Mathf.Max(attackCooldown, 1f);
    }

    /// <summary>倒下再爬起来（Boss 换阶段：骨头散架又重新拼起来）</summary>
    public void ForceKnockdown()
    {
        Down = DownPhase.Down;
        SetWeaponTint(false);
        phase = AttackPhase.None;
        IsHoldingWindup = false;
        poiseDamage = 0f;
        State = EnemyState.Stagger;
        StaggerCount++;
        staggerTimer = knockdownTime;
        attackCooldown = Mathf.Max(attackCooldown, 1f);
    }

    /// <summary>被背刺：整段动作期间都动不了</summary>
    public void BeginCriticalHold(float duration)
    {
        Down = DownPhase.Held;
        SetWeaponTint(false);
        phase = AttackPhase.None;
        poiseDamage = 0f;
        State = EnemyState.Stagger;
        StaggerCount++;
        staggerTimer = Mathf.Max(staggerTimer, duration);
        attackCooldown = Mathf.Max(attackCooldown, 0.8f);
    }

    void OnDied()
    {
        ClearPush();
        recentDamage.Clear();
        Dormant = false;
        IsHoldingWindup = false;
        Down = DownPhase.None;
        SetWeaponTint(false);
        phase = AttackPhase.None;
        State = EnemyState.Idle;
    }

    void OnRespawned()
    {
        // 复活时回到出生点
        cc.enabled = false;
        transform.SetPositionAndRotation(homePosition, homeRotation);
        cc.enabled = true;
        verticalVelocity = 0f;
        poiseDamage = 0f;
        ClearPush();
        recentDamage.Clear();
        flinchImmuneUntil = 0f;
        knockdownImmuneUntil = 0f;
        attackCooldown = 0f;
        SetWeaponTint(false);
        phase = AttackPhase.None;
        State = EnemyState.Idle;
        Down = DownPhase.None;
        Dormant = false;
        IsHoldingWindup = false;
        backstabImmuneUntil = 0f;
    }

    // ---------- 小工具 ----------

    bool PlayerAlive() => player != null && !player.IsDead;


    /// <summary>
    /// 能不能发现玩家（待机、回家时用；一旦开始追就会一直盯着，直到玩家跑远）：
    /// - 眼睛：在视野扇形里、距离够近、中间没有墙挡着
    /// - 耳朵：玩家在附近冲刺（就算在背后、隔着墙也听得见）
    /// </summary>
    bool CanSeePlayer()
    {
        Vector3 flat = FlatTo(player.transform.position);
        float distance = flat.magnitude;

        if (distance <= senseRange) return true;

        if (playerController == null) playerController = player.GetComponent<PlayerController>();
        if (playerController != null && playerController.IsSprinting && distance <= hearingRange) return true;

        if (distance > detectRange) return false;
        if (Vector3.Angle(transform.forward, flat) > viewAngle * 0.5f) return false; // 在视野外（比如背后）

        Vector3 eye = transform.position + Vector3.up * eyeHeight;
        Vector3 chest = player.transform.position + Vector3.up * 1.2f;
        Vector3 toPlayer = chest - eye;
        if (Physics.Raycast(eye, toPlayer.normalized, out RaycastHit hit, toPlayer.magnitude, sightMask, QueryTriggerInteraction.Ignore))
            return hit.transform.GetComponentInParent<PlayerStats>() != null;
        return true;
    }

    Vector3 FlatTo(Vector3 point)
    {
        Vector3 v = point - transform.position;
        v.y = 0f;
        return v;
    }

    void Face(Vector3 direction, float speed, float maxDegreesPerSecond = -1f)
    {
        if (direction.sqrMagnitude < 0.001f) return;
        if (maxDegreesPerSecond < 0f) maxDegreesPerSecond = maxTurnSpeed;
        Quaternion smooth = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(direction), speed * Time.deltaTime);
        // 再限制一下最快转多快：绕着敌人跑、翻滚到背后时，它转不过来
        transform.rotation = Quaternion.RotateTowards(transform.rotation, smooth, maxDegreesPerSecond * Time.deltaTime);
    }

    void SetWeaponTint(bool on)
    {
        if (weaponRenderer == null || weaponTinted == on) return;
        weaponTinted = on;
        if (on)
        {
            propertyBlock.SetColor(BaseColorId, telegraphColor);
            weaponRenderer.SetPropertyBlock(propertyBlock);
        }
        else
        {
            weaponRenderer.SetPropertyBlock(null);
        }
    }

    void UpdateWeaponPose()
    {
        if (weaponPivot == null) return;
        Quaternion idle = Quaternion.Euler(idlePose);

        if (State == EnemyState.Stagger)
        {
            // 硬直：剑垂下去
            weaponPivot.localRotation = Quaternion.Slerp(weaponPivot.localRotation, Quaternion.Euler(100f, 30f, 0f), 1f - Mathf.Exp(-20f * Time.deltaTime));
            return;
        }
        if (State != EnemyState.Attack || phase == AttackPhase.None)
        {
            weaponPivot.localRotation = Quaternion.Slerp(weaponPivot.localRotation, idle, 1f - Mathf.Exp(-10f * Time.deltaTime));
            return;
        }

        AttackData hit = CurrentHit;
        Quaternion start = Quaternion.Euler(hit.swingStart);
        Quaternion end = Quaternion.Euler(hit.swingEnd);
        switch (phase)
        {
            case AttackPhase.Windup:
                weaponPivot.localRotation = Quaternion.Slerp(idle, start, Mathf.Clamp01(phaseTimer / hit.windup));
                break;
            case AttackPhase.Active:
                weaponPivot.localRotation = Quaternion.Slerp(start, end, Mathf.Clamp01(phaseTimer / hit.active));
                break;
            case AttackPhase.Recovery:
                weaponPivot.localRotation = Quaternion.Slerp(end, idle, Mathf.Clamp01(phaseTimer / hit.recovery));
                break;
        }
    }

    void OnDrawGizmosSelected()
    {
        // 黄色扇形 = 视野，蓝色圆圈 = 冲刺会被听见的范围
        Gizmos.color = new Color(1f, 1f, 0f, 0.6f);
        Vector3 origin = transform.position + Vector3.up * 0.1f;
        float half = viewAngle * 0.5f;
        Vector3 previous = origin + Quaternion.Euler(0f, -half, 0f) * transform.forward * detectRange;
        Gizmos.DrawLine(origin, previous);
        for (int i = 1; i <= 24; i++)
        {
            Vector3 next = origin + Quaternion.Euler(0f, Mathf.Lerp(-half, half, i / 24f), 0f) * transform.forward * detectRange;
            Gizmos.DrawLine(previous, next);
            previous = next;
        }
        Gizmos.DrawLine(origin, previous);
        Gizmos.color = new Color(0.3f, 0.6f, 1f, 0.5f);
        Gizmos.DrawWireSphere(transform.position, hearingRange);
        GetHitBox(out Vector3 center, out Vector3 halfExtents);
        Gizmos.color = new Color(1f, 0f, 0f, 0.5f);
        Gizmos.matrix = Matrix4x4.TRS(center, transform.rotation, Vector3.one);
        Gizmos.DrawWireCube(Vector3.zero, halfExtents * 2f);
    }
}
