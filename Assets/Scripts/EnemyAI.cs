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
    [Tooltip("玩家举着盾时优先用这招（踢腿、盾击这类能破防的招）")]
    public bool preferVsBlock = false;
    [Tooltip("这一套打完后可以直接接哪几套（写招式名字），不用等冷却、也没有 End Lag 破绽。\n" +
             "比如连招打完玩家翻滚躲远了，就接冲刺劈砍追上去。只会挑距离合适的那几套")]
    public string[] followUps = new string[0];
    [Tooltip("打完后接上 Follow Ups 的机率（0~1）。Boss 第二阶段机率 ×1.5")]
    [Range(0f, 1f)] public float followUpChance = 0f;
    public AttackData[] hits =
    {
        new AttackData { name = "Slash", damage = 20f, windup = 0.5f, active = 0.15f, recovery = 0.6f, lunge = 0.6f,
                         swingStart = new Vector3(10f, 70f, 0f), swingEnd = new Vector3(10f, -70f, 0f) },
    };
}

public enum EnemyState { Idle, Chase, Attack, Stagger, Return, Evade }

/// <summary>被背刺的过程：被抓住 → 倒地 → 爬起来</summary>
public enum DownPhase { None, Held, Down, GettingUp, Broken, Recovering }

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
    [Tooltip("玩家比这个还近（米）就往后退（弓箭手用，0 = 不退）")]
    public float retreatDistance = 0f;
    public float gravity = -20f;
    [Tooltip("自己走路时不会走下悬崖/桥边（被打飞、被踢还是会掉下去）")]
    public bool avoidLedges = true;
    [Tooltip("前面比脚下低多少米就算悬崖")]
    public float ledgeDropHeight = 1.2f;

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
    [Tooltip("连招接连招（招式的 Follow Ups）：最多连续接几次，接完一定会停下来给破绽")]
    public int maxFollowUps = 2;
    [Tooltip("最后一刀收招到几成（0~1）时可以接下一套。越小越连贯、越难打")]
    [Range(0f, 1f)] public float followUpAt = 0.4f;
    [Tooltip("冲刺劈砍（招式的 Dash Distance）跑过来时每秒最多转多少度。越大越难往侧面躲开")]
    public float dashTurnSpeed = 200f;
    [Tooltip("打中玩家时把玩家击退的速度")]
    public float knockback = 5f;
    [Tooltip("飞扑（招式的 Windup Lunge）：抬手的前百分之多少是蹲下蓄力，原地对准玩家；之后跳起来，落点就定了（这时往旁边翻滚能躲开）")]
    [Range(0f, 0.8f)] public float leapTakeoff = 0.3f;
    [Tooltip("飞扑起跳时预判玩家往哪走（0 = 不预判，跳向玩家现在的位置；1 = 完全按玩家现在的速度预判）。往后退躲不开，往旁边翻滚才躲得开")]
    [Range(0f, 1f)] public float leapPredict = 0.8f;
    [Tooltip("玩家往远处走时，飞扑最多比 Windup Lunge 多跳多远（米）")]
    public float leapExtraReach = 1.5f;
    [Tooltip("打中玩家时玩家的反应有多大（伤害 × 这个数 = 这一下的分量，只影响玩家的受击动作，不影响伤害）。\n" +
             "Boss、大块头调大：同样的伤害，被它打中会踉跄后退、甚至被打倒")]
    public float hitImpact = 1f;
    public EnemyAttackPattern[] patterns = { new EnemyAttackPattern() };

    [Header("被背刺后倒地")]
    [Tooltip("背刺刺中后，从倒下到完全爬起来一共多久（秒）。运行 Setup Enemy Animation 会按动作长度自动设置")]
    public float knockdownTime = 2.6f;
    [Tooltip("其中爬起来的动作占多久（秒）")]
    public float getUpTime = 1.0f;
    [Tooltip("爬起来之后多久之内不能再被背刺（秒）")]
    public float backstabImmunity = 2f;

    [Header("变招")]
    [Tooltip("每一刀抬手时，有多大机率在最高处停一下再砍（骗提前翻滚）。0 = 不会")]
    [Range(0f, 1f)] public float randomDelayChance = 0f;
    [Tooltip("随机停顿的时间范围（秒）")]
    public Vector2 randomDelay = new Vector2(0.25f, 0.5f);

    [Header("闪避（玩家在身边出招时往后跳开）")]
    [Tooltip("玩家在身边出招时，往后跳开的机率（0~1）。0 = 从不闪避")]
    [Range(0f, 1f)] public float evadeChance = 0f;
    [Tooltip("玩家离多近出招才会闪（米）")]
    public float evadeRange = 3f;
    public float evadeSpeed = 6.5f;
    public float evadeDuration = 0.35f;
    [Tooltip("闪避一次之后多久之内不会再闪（秒）")]
    public float evadeCooldown = 3f;
    [Tooltip("闪开之后马上反击的机率（趁玩家收招砍过来）")]
    [Range(0f, 1f)] public float evadeCounterChance = 0.6f;

    [Header("惩罚喝药")]
    [Tooltip("玩家在附近喝药时，马上冲过去打断（不等出招冷却）")]
    public bool punishHealing = true;
    [Tooltip("玩家离多近喝药会被惩罚（米）")]
    public float healPunishRange = 10f;

    [Header("主角被打倒在地上时")]
    [Tooltip("主角倒在地上：不等出招冷却，跑过去追打（弓箭手不会跑过去）。\n" +
             "这一套连招把主角打倒、打飞出去了：后面几刀不砍空气，马上收刀追过去（Boss 除外）。\n" +
             "主角爬起来那一下还没打到：就贴在旁边等，一站起来马上出招")]
    public bool punishDowned = true;
    [Tooltip("打倒主角后收刀用多久（占这一刀收招时间的比例），然后马上追过去")]
    [Range(0f, 1f)] public float downedRecoveryShare = 0.4f;
    [Tooltip("会处决躺在地上的主角：走到身边，把剑举过头顶停一下，再狠狠劈下去。\n" +
             "弓箭手、Boss 不会。同一时间只有一个敌人处决。主角在剑劈下来之前按翻滚可以滚开")]
    public bool executeDowned = true;
    [Tooltip("处决的伤害（还会乘上 Damage Multiplier）")]
    public float executeDamage = 40f;
    [Tooltip("处决时站在躺着的主角身体侧边多远（米，大块头自动乘体型）")]
    public float executeRange = 0.9f;
    [Tooltip("处决用哪个动作（动画状态名）。Heavy = 双手举过头顶往下劈")]
    public string executeAnim = "Heavy";
    [Tooltip("剑举到最高处停多久再劈下去（秒）：给主角翻滚躲开的机会")]
    public float executeHold = 0.35f;
    [Tooltip("处决动作里剑举到最高处是第几秒（在这里停住）。Heavy 动作是 0.48 秒")]
    public float executeRaiseTime = 0.48f;
    [Tooltip("处决动作里剑劈到最低是第几秒（这时才算砍中）。Heavy 动作是 0.8 秒")]
    public float executeStrikeTime = 0.8f;

    [Header("举盾（盾兵用，由 EnemyShield 控制什么时候举）")]
    [Tooltip("盾能挡住正前方多大角度内的攻击（度）")]
    public float guardAngle = 140f;
    [Tooltip("盾的耐久：挡住的伤害累计到这么多就被打破防（重攻击算 1.5 倍）")]
    public float guardPoise = 70f;
    [Tooltip("盾的耐久每秒恢复多少（停止挨打 1 秒后开始恢复）")]
    public float guardRecoverRate = 25f;
    [Tooltip("举盾走路的速度是平时的几倍")]
    public float guardMoveScale = 0.75f;
    [Tooltip("挡住攻击后，用哪一招反击（招式名字）。留空 = 不反击")]
    public string guardCounterPattern = "";
    [Tooltip("挡住攻击后多久反击（秒）")]
    public float guardCounterDelay = 0.2f;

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

    [Header("崩架势（正面处决）")]
    [Tooltip("短时间挨太多伤害（上面的 Knockdown Damage）时：\n勾上 = 崩架势，踉跄着跪下，这时站在它面前按轻攻击可以处决；\n不勾 = 被打飞倒地（以前的效果）")]
    public bool breakInsteadOfKnockdown = true;
    [Tooltip("能不能被处决（崩架势、盾被踢破的时候）")]
    public bool canBeRiposted = true;
    [Tooltip("崩架势一共多久（秒），包括最后站起来的那段。这段时间里都可以处决")]
    public float brokenDuration = 3f;
    [Tooltip("最后站起来要多久（秒）。Setup Enemy Animation 会按动作长度自动设置")]
    public float brokenRecoverTime = 0.9f;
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
    /// <summary>
    /// 额外的出招条件（弓箭手用：射箭的招要能看到玩家、中间没有墙才会用）。
    /// 返回 false = 这一招现在不能用。null = 没有额外条件
    /// </summary>
    public Func<EnemyAttackPattern, bool> PatternFilter;
    /// <summary>正在出的这一下（没在出招时是 null）</summary>
    public AttackData CurrentAttack => State == EnemyState.Attack && pattern != null && pattern.hits != null && hitIndex < pattern.hits.Length ? CurrentHit : null;
    /// <summary>这一下的当前阶段已经过了多久（秒，已经乘过出招速度）</summary>
    public float PhaseTime => phaseTimer;
    /// <summary>每一刀开始抬手时触发（动画脚本用来播放对应的攻击动作）</summary>
    public event Action<AttackData> HitStarted;
    /// <summary>每一刀真正砍下来（开始出伤害）时触发（Boss 用来放冲击波）</summary>
    public event Action<AttackData> ActiveStarted;
    /// <summary>一整套招式正常出完（没被打断）时触发（狂战士用来数狂暴时砍了几套）</summary>
    public event Action<EnemyAttackPattern> PatternFinished;

    /// <summary>第二阶段（会用 phase2Only 的招式）</summary>
    public bool Enraged { get; set; }
    /// <summary>沉睡中（Boss 战开始前躺在地上，什么都不做）</summary>
    public bool Dormant { get; private set; }
    /// <summary>延迟攻击：刀举在最高处停住的那一段（动画脚本用来放慢动作）</summary>
    public bool IsHoldingWindup { get; private set; }
    /// <summary>冲刺劈砍：正在跑着冲向玩家（还没开始抬手），播放跑步动画</summary>
    public bool IsDashing => dashing && State == EnemyState.Attack;

    /// <summary>现在能不能被背刺：正在出招时不行，但收招的破绽可以</summary>
    public bool CanBeBackstabbed => canBeBackstabbed && !Dormant && Down == DownPhase.None && Time.time >= backstabImmuneUntil
        && (State != EnemyState.Attack || phase == AttackPhase.Recovery);

    /// <summary>现在能不能被处决：崩架势跪着（或者正在站起来）的时候</summary>
    public bool CanBeRiposted => canBeRiposted && !Dormant && health != null && health.IsAlive && !health.Invulnerable
        && (Down == DownPhase.Broken || Down == DownPhase.Recovering);

    /// <summary>被背刺的哪个阶段（动画脚本用来播放倒地、爬起）</summary>
    public DownPhase Down { get; private set; }

    /// <summary>跑步速度（动画脚本用来算跑步动画的播放速度）</summary>
    public float RunSpeed => moveSpeed * Mathf.Max(1f, runSpeedMultiplier);

    /// <summary>正在举盾防御（盾兵，由 EnemyShield 设置）。被踢中、盾的耐久打光会破防</summary>
    public bool IsGuarding { get; set; }
    /// <summary>破防次数（盾兵、动画脚本可以用来播放破防动作）</summary>
    public int GuardBreakCount { get; private set; }
    /// <summary>用盾挡住攻击的次数（动画脚本用来播放盾被打中的动作）</summary>
    public int BlockCount { get; private set; }
    /// <summary>盾还剩多少耐久（0~1）</summary>
    public float GuardMeter => guardPoise > 0f ? Mathf.Clamp01(1f - guardDamage / guardPoise) : 1f;

    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

    CharacterController cc;
    EnemyHealth health;
    PlayerStats player;
    Vector3 playerVelocity, lastPlayerPosition; // 玩家的移动速度（飞扑预判落点用）
    bool hasLastPlayerPosition;
    bool leapLocked;          // 飞扑已经起跳、落点定了
    float holdUntil;          // 站着不动到什么时候（Boss 登场演出）
    Vector3 leapDirection, leapVelocity;
    PlayerController playerController;
    PlayerCombat playerCombat;
    PlayerBlock playerBlock;
    Transform playerHips; // 主角躺在地上时身体在哪（处决对准这里，不是脚底）
    Vector3 homePosition;
    Quaternion homeRotation;
    float verticalVelocity;

    // 处决倒地的主角
    EnemyAttackPattern executePattern;
    static EnemyAI executor; // 正在处决的那个敌人（同一时间只有一个）
    // 被主角处决：剑插在身体里
    float impaledAt;
    Vector3 corpseSlide; // 被一脚踢死以后，尸体沿地面滑出去的速度

    // 攻击
    EnemyAttackPattern pattern;
    EnemyAttackPattern lastPattern;
    int hitIndex;
    AttackPhase phase;
    float phaseTimer;
    bool hitLanded;
    float attackCooldown;
    float holdTimer;
    float currentHold;           // 这一刀要在最高处停多久（招式表写的，或者随机变招）
    bool endsHere;               // 这一刀打完就收手（连招最后一刀，或者随机提前收手）
    bool knockedPlayerDown;      // 这一套里已经把主角打倒了：后面的连招不打了，追过去
    bool dashing;                // 冲刺劈砍：正在跑过去（跑到够近了才开始抬手）
    float dashTravelled, dashTimer;
    bool followUpTried;
    int followUpCount;           // 这一串已经接了几次

    // 闪避
    float evadeTimer;
    float evadeReadyAt;
    Vector3 evadeDirection;

    // 举盾
    float guardDamage;
    float lastBlockTime;
    EnemyAttackPattern queuedPattern; // 挡住攻击后排队的反击
    float queuedAt, queuedUntil;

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
        if (playerCombat != null) playerCombat.AttackStarted += OnPlayerAttackStarted; // 被关掉又打开时重新订阅
    }

    void OnDisable()
    {
        health.Damaged -= OnDamaged;
        health.Died -= OnDied;
        health.Respawned -= OnRespawned;
        if (playerCombat != null) playerCombat.AttackStarted -= OnPlayerAttackStarted;
    }

    void Update()
    {
        if (!health.IsAlive) { UpdateCorpseSlide(); return; }
        if (player == null) FindPlayer();
        TrackPlayerVelocity();

        attackCooldown -= Time.deltaTime;
        if (Time.time - lastHitTime > poiseResetTime) poiseDamage = 0f;
        // 盾的耐久：一秒没挨打就慢慢恢复
        if (guardDamage > 0f && Time.time - lastBlockTime > 1f)
            guardDamage = Mathf.Max(0f, guardDamage - guardRecoverRate * Time.deltaTime);

        Vector3 horizontal = Vector3.zero;
        if (Time.time < holdUntil) horizontal = Vector3.zero; // 登场演出：站着不动、不出招
        else switch (State)
        {
            case EnemyState.Idle: horizontal = UpdateIdle(); break;
            case EnemyState.Chase: horizontal = UpdateChase(); break;
            case EnemyState.Attack: horizontal = UpdateAttack(); break;
            case EnemyState.Stagger: horizontal = UpdateStagger(); break;
            case EnemyState.Return: horizontal = UpdateReturn(); break;
            case EnemyState.Evade: horizontal = UpdateEvade(); break;
        }

        // 自己走不会走下悬崖；击飞的推力是后面才加的，所以还是能把它打下去
        if (avoidLedges && cc.isGrounded) horizontal = StopAtLedge(horizontal);
        horizontal += UpdatePush();

        if (cc.isGrounded && verticalVelocity < 0f) verticalVelocity = -2f;
        verticalVelocity += gravity * Time.deltaTime;
        cc.Move((horizontal + Vector3.up * verticalVelocity) * Time.deltaTime);

        UpdateWeaponPose();
    }

    /// <summary>往前走的那个方向脚下没地了，就停住</summary>
    Vector3 StopAtLedge(Vector3 velocity)
    {
        Vector3 flat = new Vector3(velocity.x, 0f, velocity.z);
        float speed = flat.magnitude;
        if (speed < 0.01f) return velocity;
        Vector3 direction = flat / speed;
        float radius = cc.radius * Mathf.Max(transform.lossyScale.x, transform.lossyScale.z);
        Vector3 probe = transform.position + direction * (radius + 0.25f + speed * Time.deltaTime) + Vector3.up * 0.5f;
        if (Physics.Raycast(probe, Vector3.down, 0.5f + ledgeDropHeight, ~0, QueryTriggerInteraction.Ignore))
            return velocity;
        return Vector3.zero;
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

        float angle = Vector3.Angle(transform.forward, toPlayer);
        bool facingPlayer = angle <= attackFacingAngle;

        // 挡住攻击后的反击：不等冷却
        if (queuedPattern != null && Time.time >= queuedAt)
        {
            if (Time.time > queuedUntil) queuedPattern = null;
            else if (angle <= attackFacingAngle * 1.5f && InRange(queuedPattern, distance))
            {
                var counter = queuedPattern;
                queuedPattern = null;
                StartPattern(counter);
                return Vector3.zero;
            }
        }

        // 主角被打倒在地上：跑过去追打（剑士还会处决）
        bool playerDown = punishDowned && retreatDistance <= 0f && playerController != null && playerController.IsKnockedDown
            && distance <= healPunishRange;
        bool downed = playerDown && !playerController.IsGettingUp;
        if (playerDown)
        {
            // 打不到的时候（刚摔下去还在倒、爬起来的最后一段）：先跑过去贴在旁边，等能打了再动手
            attackCooldown = Mathf.Min(attackCooldown, 0f);
            if (!playerController.IsDownVulnerable)
                return distance > stopDistance ? toPlayer.normalized * RunSpeed : Vector3.zero;
            if (downed && CanExecuteDowned())
            {
                // 先走到身体侧边（不是脚边），再面向身体劈下去
                float size = Mathf.Max(1f, transform.lossyScale.y);
                Vector3 toBody = FlatTo(DownedBodyPosition());
                Vector3 toSpot = FlatTo(ExecuteSpot());
                if (toSpot.magnitude > 0.3f * size && toBody.magnitude > executeRange * size * 1.15f)
                {
                    Face(toSpot, 20f, getUpTurnSpeed);
                    return toSpot.normalized * (toSpot.magnitude > 2f ? RunSpeed : moveSpeed * 1.2f);
                }
                Face(toBody, 20f, getUpTurnSpeed);
                if (Vector3.Angle(transform.forward, toBody) <= 25f) { StartExecute(); return Vector3.zero; }
                return Vector3.zero;
            }
        }

        // 玩家在附近喝药：不等冷却马上出招；近战的还会跑过去打断（弓箭手站着射）
        bool punishing = punishHealing && distance <= healPunishRange && playerController != null && playerController.IsDrinking;
        if (punishing) attackCooldown = Mathf.Min(attackCooldown, 0f);
        bool rush = (punishing || playerDown) && retreatDistance <= 0f;

        if (attackCooldown <= 0f && facingPlayer && TryPickPattern(distance, out EnemyAttackPattern next))
        {
            StartPattern(next);
            return Vector3.zero;
        }

        float speedScale = IsGuarding ? guardMoveScale : 1f; // 举着盾走得慢

        // 弓箭手：玩家贴太近就往后退（不会退下悬崖，见 StopAtLedge）
        if (retreatDistance > 0f && distance < retreatDistance)
            return -toPlayer.normalized * moveSpeed * 0.8f;

        if (distance > stopDistance)
            return toPlayer.normalized * (rush || distance > runDistance ? RunSpeed : moveSpeed * speedScale);

        // 贴近玩家但还在冷却：左右游走，时不时换方向
        if (Time.time >= strafeSwitchTime)
        {
            strafeDirection = Random.value < 0.5f ? -1f : 1f;
            strafeSwitchTime = Time.time + Random.Range(1f, 2f);
        }
        return transform.right * strafeDirection * moveSpeed * 0.5f * speedScale;
    }

    /// <summary>往后（斜后方）跳开，一直面朝玩家</summary>
    Vector3 UpdateEvade()
    {
        evadeTimer += Time.deltaTime;
        if (PlayerAlive()) Face(FlatTo(player.transform.position), turnSpeed);
        float t = evadeTimer / Mathf.Max(0.05f, evadeDuration);
        if (t >= 1f)
        {
            State = PlayerAlive() ? EnemyState.Chase : EnemyState.Return;
            // 趁玩家还在收招，马上砍回去
            if (Random.value < evadeCounterChance) attackCooldown = Mathf.Min(attackCooldown, 0.05f);
            return Vector3.zero;
        }
        return evadeDirection * evadeSpeed * Mathf.Lerp(1f, 0.35f, t); // 起跳快，落地慢
    }

    /// <summary>玩家出招了：离得近就有机会往后跳开</summary>
    void OnPlayerAttackStarted(AttackData attack)
    {
        if (evadeChance <= 0f || State != EnemyState.Chase || Dormant || !health.IsAlive || !PlayerAlive()) return;
        if (Time.time < evadeReadyAt || IsGuarding) return; // 举着盾的直接用盾挡
        Vector3 toPlayer = FlatTo(player.transform.position);
        if (toPlayer.magnitude > evadeRange * transform.lossyScale.y) return;
        if (Random.value > evadeChance)
        {
            evadeReadyAt = Time.time + 0.5f; // 这次没闪，连招的下一刀还有机会
            return;
        }
        evadeReadyAt = Time.time + evadeCooldown;
        // 往后跳，随机偏左或偏右一点
        Vector3 back = toPlayer.sqrMagnitude > 0.0001f ? -toPlayer.normalized : -transform.forward;
        evadeDirection = Quaternion.Euler(0f, Random.Range(-40f, 40f), 0f) * back;
        evadeTimer = 0f;
        State = EnemyState.Evade;
        GameFeel.Play(Sfx.Footstep, transform.position, 0.8f, 0.9f);
    }

    void FindPlayer()
    {
        player = FindAnyObjectByType<PlayerStats>();
        if (player == null) return;
        playerController = player.GetComponent<PlayerController>();
        playerBlock = player.GetComponent<PlayerBlock>();
        var playerAnimator = player.GetComponentInChildren<Animator>();
        playerHips = playerAnimator != null && playerAnimator.isHuman ? playerAnimator.GetBoneTransform(HumanBodyBones.Hips) : null;
        if (playerCombat != null) playerCombat.AttackStarted -= OnPlayerAttackStarted;
        playerCombat = player.GetComponent<PlayerCombat>();
        if (playerCombat != null) playerCombat.AttackStarted += OnPlayerAttackStarted;
    }

    Vector3 UpdateAttack()
    {
        if (dashing) return UpdateDash(CurrentHit);
        float speed = Mathf.Max(0.1f, actionSpeed);
        phaseTimer += Time.deltaTime * speed;
        AttackData hit = CurrentHit;
        Vector3 velocity = Vector3.zero;

        // 延迟攻击：刀举到最高处（抬手 85%）先停住一会儿，再砍下来
        IsHoldingWindup = false;
        float holdPoint = IsExecuting ? Mathf.Min(executeRaiseTime, hit.windup) : hit.windup * 0.85f; // 处决：停在剑举到最高的那一刻
        if (phase == AttackPhase.Windup && currentHold > 0f && holdTimer < currentHold && phaseTimer >= holdPoint)
        {
            holdTimer += Time.deltaTime;
            phaseTimer = holdPoint;
            IsHoldingWindup = true;
            if (PlayerAlive()) Face(FlatTo(AimPoint()), windupTurnSpeed); // 停住时还会慢慢对准玩家
            return Vector3.zero;
        }

        switch (phase)
        {
            case AttackPhase.Windup:
                // 抬手时慢慢转向玩家：转得慢，所以往侧面翻滚能躲开（飞扑起跳后朝着定好的落点）
                if (leapLocked) Face(leapDirection, 12f);
                else if (PlayerAlive()) Face(FlatTo(AimPoint()), windupTurnSpeed);
                SetWeaponTint(true);
                // 飞扑这类突进招：抬手时往玩家现在的位置冲，冲多远看玩家离多远，刚好落在能劈中的地方
                if (hit.windupLunge > 0f) velocity = LeapVelocity(hit);
                if (phaseTimer >= hit.windup)
                {
                    NextPhase(AttackPhase.Active, hit.windup);
                    ActiveStarted?.Invoke(hit);
                    // 出刀的风声：大块头的声音更低沉（射箭的声音由 EnemyArcher 放）
                    float scale = transform.lossyScale.y;
                    bool bigSwing = scale > 1.2f || hit.damage >= 40f;
                    if (!hit.projectile && hit.damage > 0f) GameFeel.Swing(transform.position + Vector3.up * scale, bigSwing, 1f / Mathf.Max(0.7f, scale));
                    // 大块头 / Boss 的重招：再叠一层压低了的刀刃破风声（“嗡——”的一下，听得出刀很重）
                    if (!hit.projectile && bigSwing) GameFeel.Play(Sfx.SwingBig, transform.position + Vector3.up * scale, 0.85f, Mathf.Clamp(0.85f / scale, 0.6f, 0.85f));
                }
                break;

            case AttackPhase.Active:
                SetWeaponTint(false);
                velocity = transform.forward * (hit.lunge / Mathf.Max(0.01f, hit.active)) * speed;
                if (!hit.projectile && hit.damage > 0f) CheckHitPlayer(hit); // 伤害 0 = 不打人的动作（怒吼）
                if (phaseTimer >= hit.active) NextPhase(AttackPhase.Recovery, hit.active);
                break;

            case AttackPhase.Recovery:
                // 这一套把主角打倒了（被打飞出去，后面几刀够不着）：收刀，马上追过去补刀
                if (knockedPlayerDown && punishDowned && retreatDistance <= 0f && !IsExecuting && GetComponent<BossFight>() == null
                    && phaseTimer >= hit.recovery * downedRecoveryShare)
                {
                    EndPattern();
                    attackCooldown = 0f;
                    break;
                }
                // 整套打完：收招到一半，看要不要直接接下一套（玩家躲远了就冲过去追）
                if (endsHere && !followUpTried && phaseTimer >= hit.recovery * followUpAt)
                {
                    followUpTried = true;
                    if (TryFollowUp(out EnemyAttackPattern follow))
                    {
                        SetWeaponTint(false);
                        PatternFinished?.Invoke(pattern);
                        followUpCount++;
                        StartPattern(follow, true);
                        return Vector3.zero;
                    }
                }
                // 整套的最后一刀（或者随机提前收手）：收招后再加一段破绽（站着不动、不转身）
                float recovery = hit.recovery + (endsHere ? Mathf.Max(0f, pattern.endLag) : 0f);
                if (phaseTimer >= recovery)
                {
                    if (!endsHere)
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
        // 崩架势跪着，剩下的时间够站起来了 → 开始站
        if (Down == DownPhase.Broken && staggerTimer <= brokenRecoverTime) Down = DownPhase.Recovering;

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

        // 玩家缩在盾后面：大多数时候用能破防的招（踢腿、盾击）
        bool vsBlock = playerBlock != null && playerBlock.IsBlocking && Random.value < 0.7f;
        if (vsBlock)
        {
            int n = 0;
            foreach (var p in patterns)
            {
                if (!p.preferVsBlock || (p.phase2Only && !Enraged) || !InRange(p, distance)) continue;
                if (PatternFilter != null && !PatternFilter(p)) continue;
                n++;
                if (Random.Range(0, n) == 0) picked = p;
            }
            if (picked != null) return true;
        }

        int count = 0;
        EnemyAttackPattern fallback = null;
        foreach (var p in patterns)
        {
            if (p.phase2Only && !Enraged) continue;
            if (!InRange(p, distance)) continue;
            if (PatternFilter != null && !PatternFilter(p)) continue;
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
        if (first.dashDistance > 0f) max += first.dashDistance;     // 冲刺劈砍：先跑过去
        return distance >= p.minRange * scale && distance <= max;
    }

    // ---------- 冲刺劈砍 ----------

    /// <summary>冲到离玩家多近就开始抬手（突进招抬手时还会继续往前冲，所以可以早一点停）</summary>
    float DashStopDistance(AttackData hit) => hit.windupLunge > 0f ? LeapReach(hit) * 0.7f : reach * 0.8f + hit.lunge;

    /// <summary>跑着冲向玩家，转身有上限（看准时机往侧面翻滚能躲开）；够近了、跑够远了、或者被挡住了就开始抬手</summary>
    Vector3 UpdateDash(AttackData hit)
    {
        if (!PlayerAlive()) { EndDash(hit); return Vector3.zero; }
        Vector3 toPlayer = FlatTo(player.transform.position);
        Face(toPlayer, turnSpeed * 3f, dashTurnSpeed);
        float speed = hit.dashSpeed * Mathf.Max(0.1f, actionSpeed);
        dashTravelled += speed * Time.deltaTime;
        dashTimer += Time.deltaTime;
        bool close = toPlayer.magnitude <= DashStopDistance(hit);
        bool tooLong = dashTravelled >= hit.dashDistance || dashTimer > hit.dashDistance / Mathf.Max(1f, hit.dashSpeed) + 0.6f;
        if (close || tooLong) EndDash(hit);
        return transform.forward * speed;
    }

    void EndDash(AttackData hit)
    {
        dashing = false;
        HitStarted?.Invoke(hit); // 跑完了才开始播出招动作
    }

    /// <summary>整套打完后接下一套：从招式的 Follow Ups 里挑一个距离合适的</summary>
    bool TryFollowUp(out EnemyAttackPattern next)
    {
        next = null;
        if (pattern.followUps == null || pattern.followUps.Length == 0 || followUpCount >= maxFollowUps || !PlayerAlive()) return false;
        float chance = pattern.followUpChance * (Enraged ? 1.5f : 1f);
        if (Random.value >= chance) return false;
        Vector3 toPlayer = FlatTo(player.transform.position);
        float distance = toPlayer.magnitude;
        float angle = Vector3.Angle(transform.forward, toPlayer);
        int count = 0;
        foreach (string followName in pattern.followUps)
            foreach (var p in patterns)
            {
                if (p == null || p.name != followName || p.hits == null || p.hits.Length == 0) continue;
                if (p.phase2Only && !Enraged) continue;
                if (PatternFilter != null && !PatternFilter(p)) continue;
                if (!InRange(p, distance)) continue;
                // 玩家绕到身后了：只有冲刺招（跑的时候会转过去）能接
                if (angle > attackFacingAngle * 2f && p.hits[0].dashDistance <= 0f) continue;
                count++;
                if (Random.Range(0, count) == 0) next = p;
            }
        return next != null;
    }

    /// <summary>突进招最远能打到多远：抬手时冲的距离 + 出招时踏的步 + 刀的判定长度</summary>
    float LeapReach(AttackData hit) => hit.windupLunge + hit.lunge + reach + 0.2f;

    /// <summary>
    /// 突进招（飞扑）抬手时的速度：
    ///   1. 前 Leap Takeoff 这段是蹲下蓄力：原地不动，慢慢对准玩家
    ///   2. 起跳的那一刻定落点：按玩家现在的走向预判他落刀时在哪，算出要跳多远（最多 Windup Lunge + Leap Extra Reach），
    ///      然后在剩下的抬手时间里匀速飞过去，刚好在刀落下时落在能劈中的地方。
    /// 往后退躲不开（预判到了），起跳后往旁边翻滚才躲得开。
    /// </summary>
    Vector3 LeapVelocity(AttackData hit)
    {
        if (leapLocked) return leapVelocity;
        if (!PlayerAlive()) return Vector3.zero;
        if (phaseTimer < hit.windup * leapTakeoff) return Vector3.zero;

        float speed = Mathf.Max(0.1f, actionSpeed);
        float timeLeft = Mathf.Max(0.05f, (hit.windup - phaseTimer) / speed);
        // 预判：落刀时（抬手结束 + 出刀的一半）玩家走到哪了
        Vector3 offset = Vector3.ClampMagnitude(playerVelocity * (timeLeft + hit.active * 0.5f / speed) * leapPredict, leapExtraReach + 1.5f);
        Vector3 to = FlatTo(player.transform.position + offset);
        float landDistance = reach * 0.6f; // 落在离玩家这么远的地方，玩家刚好在刀的判定中间
        float maxTravel = hit.windupLunge + Mathf.Min(leapExtraReach, Mathf.Max(0f, Vector3.Dot(offset, to.normalized)));
        float travel = Mathf.Clamp(to.magnitude - landDistance - hit.lunge, 0f, maxTravel); // 出招时还会再踏一步
        leapDirection = to.sqrMagnitude > 0.01f ? to.normalized : transform.forward;
        leapVelocity = leapDirection * (travel / timeLeft);
        leapLocked = true;
        return leapVelocity;
    }

    /// <summary>算玩家的移动速度（平滑过的，只算水平方向）</summary>
    void TrackPlayerVelocity()
    {
        if (player == null || Time.deltaTime <= 0f) return;
        Vector3 position = player.transform.position;
        if (hasLastPlayerPosition)
        {
            Vector3 v = (position - lastPlayerPosition) / Time.deltaTime;
            v.y = 0f;
            if (v.sqrMagnitude > 15f * 15f) v = Vector3.zero; // 传送（复活、坐篝火）不算
            playerVelocity = Vector3.Lerp(playerVelocity, v, 1f - Mathf.Exp(-10f * Time.deltaTime));
        }
        lastPlayerPosition = position;
        hasLastPlayerPosition = true;
    }

    void StartPattern(EnemyAttackPattern next, bool followUp = false)
    {
        if (!followUp) followUpCount = 0;
        pattern = next;
        lastPattern = next;
        hitIndex = 0;
        knockedPlayerDown = false;
        State = EnemyState.Attack;
        StartHit();
    }

    void StartHit()
    {
        phase = AttackPhase.Windup;
        phaseTimer = 0f;
        leapLocked = false;
        holdTimer = 0f;
        hitLanded = false;
        followUpTried = false;
        AttackData hit = CurrentHit;

        // 变招 1：随机在最高处停一下（不是每次都一样的节奏）。突进招、射箭、跳起来砍的不停
        currentHold = hit.windupHold;
        if (currentHold <= 0f && randomDelayChance > 0f && !hit.projectile && hit.windupLunge <= 0f && !hit.airborne && Random.value < randomDelayChance)
            currentHold = Random.Range(randomDelay.x, randomDelay.y);

        // 变招 2：连招打到一半随机收手（下一刀的 Combo End Chance）
        endsHere = hitIndex + 1 >= pattern.hits.Length;
        if (!endsHere)
        {
            float stop = pattern.hits[hitIndex + 1].comboEndChance;
            if (stop > 0f && Random.value < stop) endsHere = true;
        }

        // 冲刺劈砍：玩家还离得远，先跑过去（跑完才开始抬手、播出招动作）
        dashTravelled = 0f;
        dashTimer = 0f;
        dashing = hit.dashDistance > 0f && PlayerAlive() && FlatTo(player.transform.position).magnitude > DashStopDistance(hit);
        if (!dashing) HitStarted?.Invoke(hit);
    }

    void NextPhase(AttackPhase next, float previousDuration)
    {
        phase = next;
        phaseTimer -= previousDuration;
    }

    void EndPattern()
    {
        ReleaseExecutor();
        SetWeaponTint(false);
        phase = AttackPhase.None;
        attackCooldown = Random.Range(minAttackCooldown, maxAttackCooldown);
        State = EnemyState.Chase;
        PatternFinished?.Invoke(pattern);
    }

    /// <summary>至少过 seconds 秒才会出下一招（狂战士狂暴结束后喘气用）</summary>
    public void DelayNextAttack(float seconds)
    {
        attackCooldown = Mathf.Max(attackCooldown, seconds);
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
        if (IsExecuting) { CheckExecuteHit(hit); return; }
        GetHitBox(out Vector3 center, out Vector3 halfExtents);
        foreach (var col in Physics.OverlapBox(center, halfExtents, transform.rotation, ~0, QueryTriggerInteraction.Ignore))
        {
            var target = col.GetComponentInParent<PlayerStats>();
            if (target == null) continue;
            // 玩家在翻滚（无敌帧）时 TakeDamage 会返回 false，这一刀还可以在后面的帧打中
            // 破防招（踢腿、盾击）：玩家举着盾也会被打破防，击退也更远
            float push = knockback * (hit.guardBreak ? 1.5f : 1f);
            float damage = hit.damage * damageMultiplier;
            if (target.TakeDamage(damage, transform.forward * push, hit.guardBreak, damage * hitImpact))
            {
                hitLanded = true;
                if (playerController != null && playerController.IsKnockedDown) knockedPlayerDown = true;
            }
            return;
        }
    }

    // ---------- 事件 ----------

    void OnDamaged(float amount)
    {
        lastHitTime = Time.time;
        if (State == EnemyState.Idle || State == EnemyState.Return) State = EnemyState.Chase; // 被偷袭也会反击

        // 剑插在身体里：挂在剑上不动，等主角一脚踢开（KickOffSword）
        if (Down == DownPhase.Held && IsImpaled) return;
        // 被抓住的时候挨的这一下就是背刺：倒地，躺一会儿再爬起来
        if (Down == DownPhase.Held)
        {
            Down = DownPhase.Down;
            staggerTimer = Mathf.Max(staggerTimer, knockdownTime);
            attackCooldown = Mathf.Max(attackCooldown, 0.8f);
            return;
        }
        if (Down != DownPhase.None) return; // 倒在地上被补刀：不会再被打出硬直，照样掉血

        // 短时间内挨了太多伤害：崩架势（可以处决），或者直接打倒
        if (RegisterKnockdownDamage(amount))
        {
            if (breakInsteadOfKnockdown && canBeRiposted)
            {
                EnterBroken(brokenDuration);
                return;
            }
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
            // 盾被踢开：门户大开，可以处决
            if (canBeRiposted) EnterBroken(Mathf.Max(guardBreakDuration, brokenDuration));
            else Stagger(guardBreakDuration);
            return;
        }
        AddPoiseDamage(extraPoiseDamage);
    }

    // ---------- 举盾（盾兵） ----------

    /// <summary>从 attackerPosition 打过来的攻击，盾挡不挡得住（举着盾、在正面、没在出招或硬直）</summary>
    public bool CanBlockFrom(Vector3 attackerPosition)
    {
        if (!IsGuarding || !health.IsAlive || Dormant || Down != DownPhase.None) return false;
        if (State == EnemyState.Attack || State == EnemyState.Stagger) return false;
        Vector3 toAttacker = FlatTo(attackerPosition);
        if (toAttacker.sqrMagnitude < 0.0001f) return true;
        return Vector3.Angle(transform.forward, toAttacker) <= guardAngle * 0.5f;
    }

    /// <summary>
    /// 用盾挡住了一下（不掉血）。挡住的伤害累计起来，超过盾的耐久就破防。
    /// 返回 true = 这一下把盾打破了
    /// </summary>
    public bool BlockHit(float damage)
    {
        if (!health.IsAlive) return false;
        BlockCount++;
        lastBlockTime = Time.time;
        guardDamage += damage;
        if (guardDamage >= guardPoise)
        {
            guardDamage = 0f;
            IsGuarding = false;
            GuardBreakCount++;
            Stagger(guardBreakDuration);
            return true;
        }
        Push(flinchPush * 0.6f, 0f, 0.05f); // 被砍得往后滑一点
        if (!string.IsNullOrEmpty(guardCounterPattern)) QueuePattern(guardCounterPattern, guardCounterDelay, 1.2f);
        return false;
    }

    /// <summary>过 delay 秒后（只要距离、角度合适）不等冷却直接出这一招；超过 window 秒还没出就算了</summary>
    public void QueuePattern(string patternName, float delay, float window)
    {
        if (patterns == null) return;
        foreach (var p in patterns)
        {
            if (p == null || p.name != patternName) continue;
            queuedPattern = p;
            queuedAt = Time.time + delay;
            queuedUntil = queuedAt + window;
            return;
        }
    }

    void Stagger(float duration, bool resetPoise = true)
    {
        ReleaseExecutor();
        if (resetPoise) poiseDamage = 0f;
        IsHoldingWindup = false;
        queuedPattern = null; // 被打断了就不反击了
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
        holdUntil = 0f;
        Dormant = true;
        Down = DownPhase.Down;
        SetWeaponTint(false);
        phase = AttackPhase.None;
        IsHoldingWindup = false;
        poiseDamage = 0f;
        State = EnemyState.Stagger;
        staggerTimer = float.MaxValue;
    }

    /// <summary>直接站起来（不播爬起来的动作），seconds 秒内站着不动、不出招（Boss 登场演出用，ReleaseHold 提前结束）</summary>
    public void StandStill(float seconds)
    {
        Dormant = false;
        Down = DownPhase.None;
        phase = AttackPhase.None;
        IsHoldingWindup = false;
        SetWeaponTint(false);
        State = EnemyState.Idle;
        holdUntil = Time.time + seconds;
        attackCooldown = Mathf.Max(attackCooldown, 1f);
    }

    /// <summary>结束 StandStill，开始战斗</summary>
    public void ReleaseHold()
    {
        holdUntil = 0f;
        attackCooldown = Mathf.Max(attackCooldown, 1f); // 站着的时候冷却也在走，放开后别马上出普通招
        if (State == EnemyState.Idle) State = EnemyState.Chase;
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

    /// <summary>
    /// 崩架势：踉跄着跪下，duration 秒后站起来。这段时间里站在它面前按轻攻击可以处决（见 PlayerCombat）。
    /// 跪着时挨打照样掉血，但不会再被打出别的硬直
    /// </summary>
    public void EnterBroken(float duration)
    {
        if (!health.IsAlive || Dormant) return;
        Down = DownPhase.Broken;
        SetWeaponTint(false);
        phase = AttackPhase.None;
        IsHoldingWindup = false;
        queuedPattern = null;
        poiseDamage = 0f;
        recentDamage.Clear();
        State = EnemyState.Stagger;
        StaggerCount++;
        staggerTimer = Mathf.Max(duration, brokenRecoverTime + 0.5f);
        attackCooldown = Mathf.Max(attackCooldown, 1f);
        if (player != null)
        {
            Vector3 toPlayer = FlatTo(player.transform.position);
            if (toPlayer.sqrMagnitude > 0.0001f) transform.rotation = Quaternion.LookRotation(toPlayer); // 面朝玩家跪下，方便正面处决
        }
        BrokenCount++;
        float scale = transform.lossyScale.y;
        GameFeel.Play(Sfx.GuardBreak, transform.position + Vector3.up * scale, 1f, scale > 1.2f ? 0.7f : 0.9f);
        GameFeel.Shake(0.35f);
    }

    /// <summary>崩架势的次数（动画、特效用）</summary>
    public int BrokenCount { get; private set; }

    /// <summary>被背刺：整段动作期间都动不了</summary>
    public void BeginCriticalHold(float duration)
    {
        ReleaseExecutor();
        IsImpaled = false;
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
        ReleaseExecutor();
        kickKilled = Time.time - KickedOffAt < 0.05f; // 就是这一脚（踢开时扣的血）打死的
        IsImpaled = false;
        ClearPush();
        ClearGuard();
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
        holdUntil = 0f;
        ReleaseExecutor();
        IsImpaled = false;
        kickKilled = false;
        KickedOffAt = -100f;
        corpseSlide = Vector3.zero;
        // 复活时回到出生点
        cc.enabled = false;
        transform.SetPositionAndRotation(homePosition, homeRotation);
        cc.enabled = true;
        verticalVelocity = 0f;
        poiseDamage = 0f;
        ClearPush();
        ClearGuard();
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

    void ClearGuard()
    {
        IsGuarding = false;
        guardDamage = 0f;
        queuedPattern = null;
        evadeReadyAt = 0f;
    }

    // ---------- 小工具 ----------

    bool PlayerAlive() => player != null && !player.IsDead;

    // ---------- 处决倒地的主角 ----------

    /// <summary>正在处决倒地的主角（动画脚本用来让身体往下弯）</summary>
    public bool IsExecuting => State == EnemyState.Attack && pattern != null && pattern == executePattern;

    /// <summary>处决时身体往下弯多少（0~1）：举剑时一点点，劈下去时最大，收招时慢慢直起来</summary>
    public float ExecuteLean
    {
        get
        {
            if (!IsExecuting) return 0f;
            AttackData hit = CurrentHit;
            switch (phase)
            {
                case AttackPhase.Windup:
                    // 举剑时只弯一点点；从最高处往下劈的那一段越弯越低，劈到底时最大
                    float raise = Mathf.Min(executeRaiseTime, hit.windup);
                    if (phaseTimer <= raise) return 0.15f * Mathf.Clamp01(phaseTimer / Mathf.Max(0.01f, raise));
                    return Mathf.Lerp(0.15f, 1f, Mathf.SmoothStep(0f, 1f, (phaseTimer - raise) / Mathf.Max(0.01f, hit.windup - raise)));
                case AttackPhase.Active: return 1f;
                case AttackPhase.Recovery: return 1f - Mathf.SmoothStep(0f, 1f, phaseTimer / Mathf.Max(0.01f, hit.recovery * 0.7f));
            }
            return 0f;
        }
    }

    bool CanExecuteDowned()
    {
        if (!executeDowned || retreatDistance > 0f) return false;
        if (GetComponent<BossFight>() != null || GetComponent<EnemyArcher>() != null) return false;
        return executor == null || executor == this || !executor.IsExecuting;
    }

    /// <summary>主角躺在地上时身体（屁股）的位置；没有骨骼就用脚底</summary>
    Vector3 DownedBodyPosition()
    {
        if (playerHips != null) return playerHips.position;
        return player != null ? player.transform.position : transform.position;
    }

    /// <summary>处决时站的地方：躺着的身体侧边（靠自己这一边）</summary>
    Vector3 ExecuteSpot()
    {
        Vector3 body = DownedBodyPosition();
        Vector3 along = body - player.transform.position; // 脚 → 屁股：身体躺的方向
        along.y = 0f;
        if (along.sqrMagnitude < 0.01f) along = -player.transform.forward;
        Vector3 side = Vector3.Cross(Vector3.up, along.normalized);
        if (Vector3.Dot(transform.position - body, side) < 0f) side = -side;
        Vector3 spot = body + side * executeRange * Mathf.Max(1f, transform.lossyScale.y);
        spot.y = transform.position.y;
        return spot;
    }

    /// <summary>出招时对准哪里：处决时对准躺着的身体，平时对准主角</summary>
    Vector3 AimPoint() => IsExecuting ? DownedBodyPosition() : player.transform.position;

    void StartExecute()
    {
        if (executePattern == null)
        {
            executePattern = new EnemyAttackPattern
            {
                name = "Execute",
                endLag = 0.5f,
                hits = new[]
                {
                    new AttackData
                    {
                        name = "Execute", animState = executeAnim, damage = executeDamage, staminaCost = 0f,
                        windup = executeStrikeTime, windupHold = executeHold, active = 0.15f, recovery = 0.8f, lunge = 0.1f, hitstop = 0.15f,
                        swingStart = new Vector3(-80f, 0f, 0f), swingEnd = new Vector3(70f, 0f, 0f),
                    },
                },
            };
        }
        executePattern.hits[0].damage = executeDamage;
        executePattern.hits[0].windupHold = executeHold;
        executePattern.hits[0].windup = executeStrikeTime;
        executor = this;
        // 主角在剑劈下来之前不会自己爬起来（按翻滚还是能滚开）
        if (playerController != null) playerController.ExtendLying(executeStrikeTime + executeHold + 0.3f);
        StartPattern(executePattern);
    }

    /// <summary>处决的那一刀：看剑劈到的地方离躺着的身体够不够近（主角站着时的判定框够不着地上）</summary>
    void CheckExecuteHit(AttackData hit)
    {
        if (!PlayerAlive() || playerController == null) return;
        Vector3 toBody = FlatTo(DownedBodyPosition());
        float reachHere = (reach + 0.6f) * Mathf.Max(1f, transform.lossyScale.y);
        if (toBody.magnitude > reachHere || Vector3.Angle(transform.forward, toBody) > 60f) return;
        float damage = hit.damage * damageMultiplier;
        if (player.TakeDamage(damage, transform.forward * 0.5f, false, damage * hitImpact * 1.6f))
        {
            hitLanded = true;
            GameFeel.Shake(0.9f);
        }
    }

    void ReleaseExecutor()
    {
        if (executor == this) executor = null;
    }

    // ---------- 被主角处决：捅进去 → 挂在剑上 → 被踢开 ----------

    /// <summary>剑插在身体里，挂在剑上不动</summary>
    public bool IsImpaled { get; private set; }
    /// <summary>剑插进去多久了（秒）</summary>
    public float ImpaledTime => Time.time - impaledAt;

    /// <summary>剑是从哪边捅进来的（从敌人指向主角，水平方向）：挂在剑上时身体往这边弯（正面 = 弯腰趴在剑上，背后 = 往后仰）</summary>
    public Vector3 ImpalerDirection { get; private set; }
    /// <summary>上一次被一脚踢下剑的时间</summary>
    public float KickedOffAt { get; private set; } = -100f;
    /// <summary>刚被踢下剑、被这一脚踢死：往外倒在地上再散架（EnemyAnimator、BoneScatter 用）</summary>
    public bool DiedFromKick => health != null && !health.IsAlive && Time.time - KickedOffAt < 5f && kickKilled;
    bool kickKilled;

    /// <summary>主角的剑捅进来了（在扣血之前调用：这一下不会把它打倒）。impaler = 主角的位置</summary>
    public void BeginImpale(Vector3 impaler)
    {
        IsImpaled = true;
        impaledAt = Time.time;
        Vector3 toImpaler = impaler - transform.position;
        toImpaler.y = 0f;
        ImpalerDirection = toImpaler.sqrMagnitude > 0.0001f ? toImpaler.normalized : -transform.forward;
        StaggerCount++; // 重新播一次受击动作：被捅中的那一下
    }

    float slideOffTime; // 被踢中后顺着剑滑出去的时间：这段时间里先慢后快

    /// <summary>
    /// 主角一脚把它从剑上踢开：往后倒地、往后滑出去。死了的话尸体也会滑出去。
    /// slideOff = 先顺着剑慢慢滑出去多久（秒），剑抽出来以后才被踢飞
    /// </summary>
    public void KickOffSword(float speed, float lift, float slideOff = 0f)
    {
        slideOffTime = Mathf.Max(0f, slideOff);
        IsImpaled = false;
        KickedOffAt = Time.time;
        if (Down == DownPhase.Held)
        {
            Down = DownPhase.Down;
            staggerTimer = Mathf.Max(staggerTimer, knockdownTime);
            attackCooldown = Mathf.Max(attackCooldown, 0.8f);
        }
        Push(speed, lift, slideOffTime * 0.6f); // 活下来的（血厚的）：剑抽出一大半再飞出去
        Vector3 away = player != null ? -FlatTo(player.transform.position) : -transform.forward;
        away = away.sqrMagnitude > 0.0001f ? away.normalized : -transform.forward;
        corpseSlide = away * speed / Mathf.Max(1f, transform.lossyScale.y);
    }

    /// <summary>被踢死以后：尸体沿地面往后滑一小段（碰到墙就停）</summary>
    void UpdateCorpseSlide()
    {
        if (corpseSlide.sqrMagnitude < 0.01f) { corpseSlide = Vector3.zero; return; }
        // 刚踢中：先顺着剑慢慢滑出去（剑一点点抽出来），之后才是被踢飞的速度、慢慢停下
        float sinceKick = Time.time - KickedOffAt;
        float ease = slideOffTime > 0f ? Mathf.Lerp(0.15f, 1f, Mathf.SmoothStep(0f, 1f, sinceKick / slideOffTime)) : 1f;
        Vector3 step = corpseSlide * ease * Time.deltaTime;
        float radius = cc != null ? cc.radius * transform.lossyScale.x : 0.3f;
        if (Physics.Raycast(transform.position + Vector3.up * 0.6f, step.normalized, radius + step.magnitude, ~0, QueryTriggerInteraction.Ignore))
        {
            corpseSlide = Vector3.zero;
            return;
        }
        transform.position += step;
        corpseSlide *= Mathf.Exp(-5f * Time.deltaTime);
    }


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
