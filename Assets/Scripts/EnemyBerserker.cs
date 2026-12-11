using UnityEngine;

/// <summary>
/// 狂战士骷髅：平时比较脆（每一下都会被打出受击），但每隔一段时间会怒吼一声进入狂暴：
///   怒吼   站着吼（招式表里叫 Roar 的那一招，伤害 0），吼的时候就已经打不断了
///   狂暴   身上冒红光，跑得快、出招快、伤害高，打它不会受击、不会被打倒；
///          只用招式表里标了“第二阶段”（Phase 2 Only）的招：四五连砍、跳劈
///   喘气   狂暴砍完 rageAttacks 套（或者时间到了），停下来喘气，走得慢、一段时间不出招，又变回一碰就受击
/// 打法：看到它吼就拉开距离，等它砍完、开始喘气再冲上去打。
///
/// 只负责“什么时候吼、狂暴时改哪些数值”，出招、受击还是 EnemyAI 管。
/// 由 Tools → Soul-like → Apply Combat Update 自动加到名字以 Berserker 开头的敌人身上。
/// </summary>
[DefaultExecutionOrder(10)] // EnemyAI 之后、EnemyAnimator 之前
[RequireComponent(typeof(EnemyAI))]
public class EnemyBerserker : MonoBehaviour
{
    [Header("怒吼")]
    [Tooltip("怒吼是招式表里的哪一招（招式名字）")]
    public string roarPattern = "Roar";
    [Tooltip("吼的声音。骷髅默认用骨头版；活物敌人可以改成 BossRoar")]
    public Sfx roarSound = Sfx.BoneRoar;
    [Tooltip("玩家离多近（米）才会吼")]
    public float roarRange = 7f;
    [Tooltip("发现玩家后多久第一次吼（秒）")]
    public float firstRoarDelay = 0.6f;
    [Tooltip("狂暴结束后多久才能再吼（秒，从喘完气开始算）")]
    public float rageCooldown = 10f;

    [Header("狂暴")]
    [Tooltip("狂暴时砍几套就累了")]
    public int rageAttacks = 2;
    [Tooltip("狂暴最多多久（秒）：一直砍不到玩家也会累")]
    public float rageDuration = 9f;
    [Tooltip("狂暴时出招速度倍率")]
    public float rageActionSpeed = 1.2f;
    [Tooltip("狂暴时伤害倍率")]
    public float rageDamage = 1.2f;
    [Tooltip("狂暴时移动速度倍率")]
    public float rageMoveSpeed = 1.35f;
    [Tooltip("狂暴时两套招之间的间隔（秒）")]
    public Vector2 rageAttackCooldown = new Vector2(0.15f, 0.4f);

    [Header("喘气（狂暴结束后的破绽）")]
    [Tooltip("喘多久（秒），这段时间不出招")]
    public float exhaustDuration = 2.8f;
    [Tooltip("喘气时走路速度倍率")]
    public float exhaustMoveScale = 0.45f;

    [Header("红光")]
    public Color glowColor = new Color(1f, 0.22f, 0.08f);
    public float glowIntensity = 6f;
    [Tooltip("平时也有一点暗红光，跟普通剑士分得出来")]
    public float idleGlow = 0.7f;
    public float glowRange = 4.5f;

    enum Mode { Calm, Roaring, Rage, Exhausted }

    EnemyAI ai;
    EnemyHealth health;
    PlayerStats player;
    Light glow;
    Mode mode;
    float modeUntil;      // 狂暴 / 喘气到什么时候结束
    float nextRoarAt = -1f; // -1 = 还没发现玩家
    int ragePatterns;

    // 平时的数值（狂暴、喘气完要改回来）
    HitReaction baseHitReaction;
    float basePoise, baseKnockdown, baseActionSpeed, baseDamage, baseMoveSpeed, baseRunDistance;
    float baseMinCooldown, baseMaxCooldown, baseEvade, baseRandomDelay;
    bool baseCanBackstab;

    /// <summary>正在狂暴（包括吼的时候）</summary>
    public bool IsRaging => mode == Mode.Roaring || mode == Mode.Rage;
    /// <summary>狂暴完在喘气</summary>
    public bool IsExhausted => mode == Mode.Exhausted;

    void Awake()
    {
        ai = GetComponent<EnemyAI>();
        health = GetComponent<EnemyHealth>();
        SaveBase();
        CreateGlow();
    }

    void OnEnable()
    {
        ai.PatternFilter = Filter;
        ai.HitStarted += OnHitStarted;
        ai.ActiveStarted += OnActiveStarted;
        ai.PatternFinished += OnPatternFinished;
        health.Died += ResetRage;
        health.Respawned += ResetRage;
    }

    void OnDisable()
    {
        if (ai.PatternFilter == Filter) ai.PatternFilter = null;
        ai.HitStarted -= OnHitStarted;
        ai.ActiveStarted -= OnActiveStarted;
        ai.PatternFinished -= OnPatternFinished;
        health.Died -= ResetRage;
        health.Respawned -= ResetRage;
    }

    void SaveBase()
    {
        baseHitReaction = ai.hitReaction;
        basePoise = ai.poise;
        baseKnockdown = ai.knockdownDamage;
        baseActionSpeed = ai.actionSpeed;
        baseDamage = ai.damageMultiplier;
        baseMoveSpeed = ai.moveSpeed;
        baseRunDistance = ai.runDistance;
        baseMinCooldown = ai.minAttackCooldown;
        baseMaxCooldown = ai.maxAttackCooldown;
        baseEvade = ai.evadeChance;
        baseRandomDelay = ai.randomDelayChance;
        baseCanBackstab = ai.canBeBackstabbed;
    }

    void RestoreBase()
    {
        ai.hitReaction = baseHitReaction;
        ai.poise = basePoise;
        ai.knockdownDamage = baseKnockdown;
        ai.actionSpeed = baseActionSpeed;
        ai.damageMultiplier = baseDamage;
        ai.moveSpeed = baseMoveSpeed;
        ai.runDistance = baseRunDistance;
        ai.minAttackCooldown = baseMinCooldown;
        ai.maxAttackCooldown = baseMaxCooldown;
        ai.evadeChance = baseEvade;
        ai.randomDelayChance = baseRandomDelay;
        ai.canBeBackstabbed = baseCanBackstab;
        ai.Enraged = false;
    }

    /// <summary>平时只用普通招；狂暴时只用狂暴招（Phase 2 Only）。怒吼不会被随机挑到，只由这里排队</summary>
    bool Filter(EnemyAttackPattern p)
    {
        if (p.name == roarPattern) return false;
        return mode == Mode.Rage ? p.phase2Only : !p.phase2Only;
    }

    void Update()
    {
        if (!health.IsAlive) return;
        if (player == null) player = FindAnyObjectByType<PlayerStats>();
        UpdateGlow();

        switch (mode)
        {
            case Mode.Calm:
                if (ai.Dormant || ai.Down != DownPhase.None) return;
                if (ai.State == EnemyState.Idle || ai.State == EnemyState.Return) return;
                if (nextRoarAt < 0f) nextRoarAt = Time.time + firstRoarDelay; // 刚发现玩家
                if (Time.time >= nextRoarAt && ai.State == EnemyState.Chase && PlayerWithin(roarRange))
                    ai.QueuePattern(roarPattern, 0f, 0.5f); // 下一帧对准玩家就吼（不等出招冷却）
                break;

            case Mode.Roaring:
                // 吼到一半被背刺、破防：没吼成，过一会儿再吼
                if (ai.State != EnemyState.Attack)
                {
                    mode = Mode.Calm;
                    RestoreBase();
                    nextRoarAt = Time.time + 3f;
                }
                break;

            case Mode.Rage:
                // 被背刺（倒地）也会打断狂暴
                bool done = ragePatterns >= rageAttacks || ai.Down != DownPhase.None
                            || (Time.time >= modeUntil && ai.State != EnemyState.Attack);
                if (done) StartExhaust();
                break;

            case Mode.Exhausted:
                if (Time.time >= modeUntil)
                {
                    mode = Mode.Calm;
                    RestoreBase();
                    nextRoarAt = Time.time + rageCooldown;
                }
                break;
        }
    }

    bool PlayerWithin(float range)
    {
        if (player == null || player.IsDead) return false;
        Vector3 d = player.transform.position - transform.position;
        d.y = 0f;
        return d.magnitude <= range * transform.lossyScale.y;
    }

    void OnHitStarted(AttackData hit)
    {
        if (mode != Mode.Calm || hit == null || hit.name != roarPattern) return; // 怒吼那一刀的名字也叫 Roar
        // 开始吼：这时候就有霸体了，砍它打不断
        mode = Mode.Roaring;
        ai.hitReaction = HitReaction.PoiseOnly;
        ai.poise = 99999f;
        ai.knockdownDamage = 0f;
        ai.evadeChance = 0f;
    }

    /// <summary>吼出声的那一刻：进入狂暴</summary>
    void OnActiveStarted(AttackData hit)
    {
        if (mode != Mode.Roaring) return;
        mode = Mode.Rage;
        modeUntil = Time.time + rageDuration;
        ragePatterns = 0;
        ai.Enraged = true;
        ai.actionSpeed = baseActionSpeed * rageActionSpeed;
        ai.damageMultiplier = baseDamage * rageDamage;
        ai.moveSpeed = baseMoveSpeed * rageMoveSpeed;
        ai.runDistance = 0f; // 一直跑着追
        ai.minAttackCooldown = rageAttackCooldown.x;
        ai.maxAttackCooldown = rageAttackCooldown.y;
        ai.randomDelayChance = 0f;
        GameFeel.Play(roarSound, transform.position + Vector3.up * 1.6f, 0.9f, 1.35f);
        GameFeel.Shake(0.25f);
    }

    void OnPatternFinished(EnemyAttackPattern pattern)
    {
        if (mode == Mode.Rage && pattern != null && pattern.name != roarPattern) ragePatterns++;
    }

    /// <summary>砍完了：停下来喘气。变回一碰就受击，一段时间不出招</summary>
    void StartExhaust()
    {
        mode = Mode.Exhausted;
        modeUntil = Time.time + exhaustDuration;
        RestoreBase();
        ai.hitReaction = HitReaction.Always;
        ai.moveSpeed = baseMoveSpeed * exhaustMoveScale;
        ai.runDistance = 1000f; // 不跑
        ai.evadeChance = 0f;
        ai.DelayNextAttack(exhaustDuration);
    }

    void ResetRage()
    {
        mode = Mode.Calm;
        nextRoarAt = -1f;
        ragePatterns = 0;
        RestoreBase();
        if (glow != null) { glow.intensity = 0f; glow.enabled = false; }
    }

    // ---------- 红光 ----------

    void CreateGlow()
    {
        var go = new GameObject("RageGlow");
        go.transform.SetParent(transform, false);
        go.transform.localPosition = new Vector3(0f, 1.5f, 0.3f);
        glow = go.AddComponent<Light>();
        glow.type = LightType.Point;
        glow.color = glowColor;
        glow.range = glowRange * transform.lossyScale.y;
        glow.intensity = 0f;
        glow.shadows = LightShadows.None;
        glow.enabled = false;
    }

    void UpdateGlow()
    {
        if (glow == null) return;
        float target = idleGlow;
        if (mode == Mode.Rage) target = glowIntensity * (0.85f + 0.15f * Mathf.Sin(Time.time * 18f)); // 一跳一跳的
        else if (mode == Mode.Roaring) target = glowIntensity * 0.5f;
        float speed = mode == Mode.Exhausted || mode == Mode.Calm ? 3f : 12f; // 亮得快、灭得慢
        glow.intensity = Mathf.MoveTowards(glow.intensity, target, glowIntensity * speed * Time.deltaTime);
        glow.enabled = glow.intensity > 0.01f;
    }
}
