using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>一招攻击的数据，在 Inspector 里可以直接调。</summary>
[Serializable]
public class AttackData
{
    public string name = "Attack";
    [Tooltip("播放哪个动画状态（Animator 里的名字）。留空就用方块挥剑")]
    public string animState = "";
    public float damage = 20f;
    public float staminaCost = 15f;
    [Tooltip("抬手时间（秒）：这段时间还没有伤害")]
    public float windup = 0.15f;
    [Tooltip("出伤害的时间（秒）")]
    public float active = 0.12f;
    [Tooltip("收招时间（秒）：这段时间不能动")]
    public float recovery = 0.3f;
    [Tooltip("出招时往前踏多远（米）")]
    public float lunge = 0.5f;
    [Tooltip("打中时停顿多久（秒），让打击更有分量")]
    public float hitstop = 0.06f;
    [Tooltip("敌人用：抬手时就往前冲多远（米），飞扑这类突进招用")]
    public float windupLunge = 0f;
    [Tooltip("敌人用（冲刺劈砍）：抬手前先跑着冲向玩家，最多冲多远（米）。0 = 不冲。玩家已经够近就不跑，直接出招")]
    public float dashDistance = 0f;
    [Tooltip("敌人用（冲刺劈砍）：冲刺速度（米/秒）")]
    public float dashSpeed = 9f;
    [Tooltip("敌人用（弓箭手）：这一下是射箭，出伤害时放出一支箭，不做近身的命中判定")]
    public bool projectile = false;
    [Tooltip("敌人用（延迟攻击）：举到最高处后停住多久（秒）再砍下来，专门骗玩家提前翻滚")]
    public float windupHold = 0f;
    [Tooltip("敌人用：这一下是跳起来砍的（抬手时人在半空），不会随机停在最高处（不然会停在空中）。Setup Enemy Animation 会自动填")]
    public bool airborne = false;
    [Tooltip("敌人用（连招变化）：连招打到这一下之前，有多大机率收手不打了（0~1）。第一下填了没用")]
    [Range(0f, 1f)] public float comboEndChance = 0f;
    [Tooltip("破防招式（踢腿）：能踢开举着的盾，没举盾时额外造成韧性伤害")]
    public bool guardBreak = false;
    [Tooltip("破防招式额外的韧性伤害（打断敌人出招用）")]
    public float extraPoiseDamage = 0f;
    [Tooltip("挥剑起点角度")]
    public Vector3 swingStart = new Vector3(10f, 70f, 0f);
    [Tooltip("挥剑终点角度")]
    public Vector3 swingEnd = new Vector3(10f, -70f, 0f);
}

public enum AttackPhase { None, Windup, Active, Recovery }

/// <summary>
/// 玩家攻击。
/// 键鼠：左键轻攻击（可以连 3 下），Shift + 左键重攻击，按 W 的同时点左键 = 踢腿。
/// 手柄：RB / R1 轻攻击，RT / R2 重攻击，左摇杆往前推的同时按 RB / R1 = 踢腿。
/// 每一招分三段：抬手 → 出伤害 → 收招。收招后半段可以接下一招或翻滚取消。
/// </summary>
[RequireComponent(typeof(PlayerController))]
public class PlayerCombat : MonoBehaviour
{
    [Header("武器")]
    [Tooltip("挥剑时转动的那个点（肩膀）")]
    public Transform weaponPivot;
    [Tooltip("不攻击时剑的角度")]
    public Vector3 idlePose = new Vector3(70f, 0f, 0f);

    [Header("招式")]
    public AttackData[] lightCombo =
    {
        new AttackData { name = "Light 1", damage = 20f, staminaCost = 15f, windup = 0.15f, active = 0.12f, recovery = 0.3f, lunge = 0.5f, hitstop = 0.06f,
                         swingStart = new Vector3(10f, 70f, 0f), swingEnd = new Vector3(10f, -70f, 0f) },
        new AttackData { name = "Light 2", damage = 20f, staminaCost = 15f, windup = 0.12f, active = 0.12f, recovery = 0.3f, lunge = 0.5f, hitstop = 0.06f,
                         swingStart = new Vector3(20f, -70f, 0f), swingEnd = new Vector3(0f, 70f, 0f) },
        new AttackData { name = "Light 3", damage = 28f, staminaCost = 18f, windup = 0.2f, active = 0.14f, recovery = 0.45f, lunge = 0.9f, hitstop = 0.08f,
                         swingStart = new Vector3(-30f, 80f, 0f), swingEnd = new Vector3(40f, -80f, 0f) },
    };
    public AttackData heavyAttack = new AttackData
    {
        name = "Heavy", damage = 45f, staminaCost = 30f, windup = 0.4f, active = 0.15f, recovery = 0.55f, lunge = 0.8f, hitstop = 0.12f,
        swingStart = new Vector3(-80f, 0f, 0f), swingEnd = new Vector3(60f, 0f, 0f),
    };

    [Header("跳劈（冲刺中按重攻击）")]
    public AttackData jumpAttack = new AttackData
    {
        name = "Jump Attack", damage = 55f, staminaCost = 30f, windup = 0.55f, active = 0.2f, recovery = 0.6f, lunge = 3f, hitstop = 0.12f,
        swingStart = new Vector3(-80f, 0f, 0f), swingEnd = new Vector3(70f, 0f, 0f),
    };

    [Header("踢腿（按 W 的同时按轻攻击）：伤害低，但能破防、打断普通敌人")]
    public AttackData kick = new AttackData
    {
        name = "Kick", damage = 8f, staminaCost = 15f, windup = 0.25f, active = 0.15f, recovery = 0.4f, lunge = 0.4f, hitstop = 0.08f,
        guardBreak = true, extraPoiseDamage = 40f,
        swingStart = new Vector3(70f, 0f, 0f), swingEnd = new Vector3(70f, 0f, 0f),
    };
    [Tooltip("按下 W（或摇杆推前）之后多久之内按攻击算踢腿（秒）。按住 W 一直走再攻击还是普通攻击")]
    public float kickInputWindow = 0.2f;

    [Header("飞刀（键盘 F / 手柄 Y △）：数量有限，篝火休息、死亡后补满")]
    public AttackData throwKnife = new AttackData
    {
        name = "Throw Knife", damage = 20f, staminaCost = 10f, windup = 0.25f, active = 0.05f, recovery = 0.35f, lunge = 0f, hitstop = 0f,
        projectile = true,
    };
    [Tooltip("最多带几把飞刀")]
    public int maxKnives = 10;
    [Tooltip("飞刀的速度（米/秒）")]
    public float knifeSpeed = 32f;
    [Tooltip("飞刀的重力（越大掉得越快）")]
    public float knifeGravity = 3f;
    [Tooltip("没锁定时自动瞄准：正前方这个角度内最近的敌人（度）")]
    public float knifeAutoAimAngle = 25f;
    [Tooltip("自动瞄准最远多远（米）")]
    public float knifeAutoAimRange = 30f;
    public Material knifeBladeMaterial;
    public Material knifeHandleMaterial;
    [Tooltip("扔的时候手里拿刀的位置（Setup Player Animation 会放在扔飞刀那只手上）")]
    public Transform knifeGrip;
    [Tooltip("扔飞刀时先收起来的东西（右手扔时是剑）")]
    public Transform[] hideWhileThrowing;
    [Tooltip("收起 / 拿出剑的速度，越大越快")]
    public float weaponSwapSpeed = 14f;

    [Header("背刺（站在敌人背后按轻攻击）")]
    public AttackData backstab = new AttackData
    {
        name = "Backstab", damage = 120f, staminaCost = 0f, windup = 0.45f, active = 0.1f, recovery = 0.9f, lunge = 0f, hitstop = 0.2f,
        swingStart = new Vector3(0f, 0f, 0f), swingEnd = new Vector3(90f, 0f, 0f),
    };
    [Tooltip("离敌人多近才能背刺（米）")]
    public float backstabRange = 2.5f;
    [Tooltip("敌人背后多大角度内算“背后”（度）")]
    public float backstabAngle = 140f;
    [Tooltip("玩家面朝敌人（或往敌人那边按方向键）的角度误差多大也算（度）")]
    public float backstabFacingAngle = 75f;
    [Tooltip("背刺时把玩家吸到敌人背后多远的地方（米），大块头会自动乘上体型")]
    public float backstabDistance = 0.8f;
    [Tooltip("吸附到敌人背后用多长时间（秒）。0 = 瞬间过去")]
    public float backstabSnapTime = 0.12f;

    [Header("处决（敌人崩架势跪下时，在它面前按轻攻击）")]
    [Tooltip("处决的伤害是背刺的几倍")]
    public float riposteDamageMultiplier = 1.3f;
    [Tooltip("离跪着的敌人多近才能处决（米），大块头会自动乘上体型")]
    public float riposteRange = 2.8f;
    [Tooltip("处决时把玩家吸到敌人面前多远的地方（米），大块头会自动乘上体型")]
    public float riposteDistance = 1f;

    [Header("命中判定（选中角色时场景里会画出红框）")]
    public float reach = 1.8f;
    public float width = 1.6f;
    public LayerMask hitMask = ~0;

    [Header("手感")]
    [Tooltip("收招进行到多少比例后，可以接下一招或翻滚")]
    [Range(0f, 1f)] public float cancelPoint = 0.3f;
    [Tooltip("提前按键能记住多久（秒）")]
    public float inputBufferTime = 0.4f;

    public AttackPhase Phase { get; private set; }
    public bool IsAttacking => Phase != AttackPhase.None;
    /// <summary>现在能不能被翻滚打断（背刺整段都不能打断，和黑魂一样）</summary>
    public bool CanBeCanceled => Phase == AttackPhase.None
        || (Phase == AttackPhase.Recovery && criticalTarget == null && phaseTimer >= current.recovery * cancelPoint);
    /// <summary>出招时往前踏步的速度，由 PlayerController 拿去移动角色</summary>
    public Vector3 LungeVelocity { get; private set; }
    /// <summary>打中敌人后的停顿中（动画也要跟着冻住）</summary>
    public bool InHitstop => hitstopTimer > 0f;
    /// <summary>背刺过程中玩家无敌（和黑魂一样）</summary>
    public bool IsInvulnerable => IsAttacking && criticalTarget != null;
    /// <summary>每出一招触发一次，PlayerAnimator 用它来播放攻击动画</summary>
    public event Action<AttackData> AttackStarted;
    /// <summary>还剩几把飞刀</summary>
    public int Knives { get; private set; }

    /// <summary>补满飞刀（篝火休息、死亡复活时调用）</summary>
    public void RefillKnives() => Knives = maxKnives;

    enum AttackInput { None, Light, Heavy, Kick, Throw }

    Vector3? knifeAimPoint;  // 这一刀往哪里扔（敌人胸口）；null = 往正前方扔
    bool knifeThrown;
    GameObject heldKnife;    // 扔之前拿在手上的那把刀（只是模型）
    Vector3[] hiddenBaseScales;
    float weaponShown = 1f;  // 1 = 剑拿在手上，0 = 收起来了

    PlayerController controller;
    PlayerStats stats;
    PlayerLockOn lockOn;
    CharacterController characterController;
    EnemyHealth criticalTarget; // 正在背刺的敌人
    CharacterController criticalTargetCC; // 背刺时和它之间的碰撞先关掉，才能贴到它背后
    bool riposting;        // 这一下是处决（敌人崩架势跪着），不是背刺
    bool riposteFromFront; // 处决时玩家在敌人前面（吸到正前方）还是后面
    PlayerHUD hud;
    float snapSpeed;
    AttackData current;
    int comboIndex;
    float phaseTimer;
    float hitstopTimer;
    AttackInput buffered;
    float bufferedAt;
    float forwardPressedAt = -10f;
    bool stickWasForward;
    readonly HashSet<EnemyHealth> hitThisSwing = new HashSet<EnemyHealth>();

    void Awake()
    {
        controller = GetComponent<PlayerController>();
        stats = GetComponent<PlayerStats>();
        lockOn = GetComponent<PlayerLockOn>();
        characterController = GetComponent<CharacterController>();
        Knives = maxKnives;

        if (knifeGrip != null)
        {
            heldKnife = ThrowingKnife.BuildHeldVisual(knifeGrip, knifeBladeMaterial, knifeHandleMaterial);
            heldKnife.SetActive(false);
        }
        if (hideWhileThrowing == null) hideWhileThrowing = new Transform[0];
        hiddenBaseScales = new Vector3[hideWhileThrowing.Length];
        for (int i = 0; i < hideWhileThrowing.Length; i++)
            if (hideWhileThrowing[i] != null) hiddenBaseScales[i] = hideWhileThrowing[i].localScale;
    }

    /// <summary>
    /// 扔飞刀时：剑收起来（缩小到看不见），抬手时手上出现一把刀，出手后刀消失（飞出去的是另一把），
    /// 扔完剑再拿出来
    /// </summary>
    void UpdateThrowVisuals()
    {
        bool throwing = IsAttacking && current == throwKnife;
        if (heldKnife != null) heldKnife.SetActive(throwing && Phase == AttackPhase.Windup);

        if (hideWhileThrowing.Length == 0) return;
        float target = throwing ? 0f : 1f;
        if (Mathf.Approximately(weaponShown, target)) return;
        weaponShown = Mathf.MoveTowards(weaponShown, target, weaponSwapSpeed * Time.deltaTime);
        for (int i = 0; i < hideWhileThrowing.Length; i++)
            if (hideWhileThrowing[i] != null) hideWhileThrowing[i].localScale = hiddenBaseScales[i] * weaponShown;
    }

    void Update()
    {
        if (stats != null && stats.IsDead)
        {
            Cancel();
            buffered = AttackInput.None;
            UpdateWeaponPose();
            UpdateThrowVisuals();
            return;
        }
        UpdateThrowVisuals();

        ReadInput();
        ShowRipostePrompt();
        if (buffered != AttackInput.None && Time.time - bufferedAt > inputBufferTime)
            buffered = AttackInput.None;

        // 背刺中：一直贴在敌人正背后（打中停顿时也要贴着）
        if (criticalTarget != null && IsAttacking) HoldBackstabPosition();

        // 打中时的停顿：招式和武器都冻住一小会儿
        if (hitstopTimer > 0f)
        {
            hitstopTimer -= Time.deltaTime;
            LungeVelocity = Vector3.zero;
            return;
        }

        if (!IsAttacking)
        {
            if (buffered != AttackInput.None && !controller.IsRolling && !controller.IsStunned && !controller.IsGuardStunned && !controller.IsDrinking)
                StartAttack(buffered);
        }
        else
        {
            Tick();
        }

        UpdateWeaponPose();
    }

    /// <summary>中断当前攻击（翻滚取消、死亡时用）</summary>
    public void Cancel()
    {
        Phase = AttackPhase.None;
        LungeVelocity = Vector3.zero;
        hitstopTimer = 0f;
        comboIndex = 0;
        EndBackstab();
    }

    void StartAttack(AttackInput input)
    {
        buffered = AttackInput.None;
        if (stats != null && !stats.HasStamina) return; // 没体力就出不了招

        EndBackstab();
        if (input == AttackInput.Throw)
        {
            if (Knives <= 0)
            {
                var hud = FindAnyObjectByType<PlayerHUD>();
                if (hud != null) hud.ShowBanner("NO KNIVES LEFT", 1.2f);
                return;
            }
            Knives--;
            current = throwKnife;
            comboIndex = 0;
            knifeThrown = false;
            knifeAimPoint = FindKnifeTarget();
            if (stats != null) stats.UseStamina(current.staminaCost);
            Phase = AttackPhase.Windup;
            phaseTimer = 0f;
            hitThisSwing.Clear();
            // 转身对准目标（没有目标就按方向键 / 锁定的方向）
            if (knifeAimPoint.HasValue)
            {
                Vector3 face = knifeAimPoint.Value - transform.position;
                face.y = 0f;
                if (face.sqrMagnitude > 0.001f) transform.rotation = Quaternion.LookRotation(face);
            }
            else FaceAttackDirection(1f);
            AttackStarted?.Invoke(current);
            return;
        }
        if (input == AttackInput.Heavy && controller.IsSprinting)
        {
            current = jumpAttack; // 冲刺中重攻击 = 跳劈
            comboIndex = 0;
        }
        else if ((input == AttackInput.Light || input == AttackInput.Kick) && TryFindBackstabTarget(out EnemyHealth target))
        {
            current = backstab; // 在敌人背后：踢腿也算背刺
            comboIndex = 0;
            criticalTarget = target;
            riposting = false;
        }
        else if ((input == AttackInput.Light || input == AttackInput.Kick) && TryFindRiposteTarget(out EnemyHealth broken, out bool inFront))
        {
            current = backstab; // 处决：敌人崩架势跪着，用同一个刺击动作
            comboIndex = 0;
            criticalTarget = broken;
            riposting = true;
            riposteFromFront = inFront;
        }
        else if (input == AttackInput.Kick)
        {
            current = kick;
            comboIndex = 0; // 踢完重新从第一下轻攻击开始
        }
        else if (input == AttackInput.Heavy)
        {
            current = heavyAttack;
            comboIndex = 0;
        }
        else
        {
            current = lightCombo[comboIndex % lightCombo.Length];
            comboIndex++;
        }

        if (stats != null) stats.UseStamina(current.staminaCost);
        Phase = AttackPhase.Windup;
        phaseTimer = 0f;
        hitThisSwing.Clear();
        if (criticalTarget != null) BeginBackstab();
        else FaceAttackDirection(1f);
        AttackStarted?.Invoke(current);
    }

    /// <summary>找一个可以背刺的敌人：离得够近、玩家在它背后、玩家面朝它</summary>
    bool TryFindBackstabTarget(out EnemyHealth best)
    {
        best = null;
        float bestDistance = float.MaxValue;
        foreach (var lockTarget in LockOnTarget.All)
        {
            var enemy = lockTarget.GetComponentInParent<EnemyHealth>();
            if (enemy == null || !enemy.IsAlive) continue;
            var ai = enemy.GetComponent<EnemyAI>();
            if (ai != null && !ai.CanBeBackstabbed) continue;

            Vector3 enemyToPlayer = transform.position - enemy.transform.position;
            enemyToPlayer.y = 0f;
            float distance = enemyToPlayer.magnitude;
            float range = backstabRange * Mathf.Max(1f, enemy.transform.lossyScale.x); // 大块头的背后也大一点
            if (distance > range || distance < 0.01f) continue;

            // 玩家要在敌人背后
            Vector3 enemyForward = enemy.transform.forward;
            enemyForward.y = 0f;
            if (Vector3.Angle(enemyForward, enemyToPlayer) < 180f - backstabAngle * 0.5f) continue;

            // 玩家要面朝敌人（或者正往敌人那边按方向键）
            Vector3 playerToEnemy = -enemyToPlayer;
            Vector3 move = controller.MoveInputDirection;
            bool facing = Vector3.Angle(transform.forward, playerToEnemy) < backstabFacingAngle
                || (move.sqrMagnitude > 0.01f && Vector3.Angle(move, playerToEnemy) < backstabFacingAngle);
            if (!facing) continue;

            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = enemy;
            }
        }
        return best != null;
    }

    /// <summary>身边有崩架势跪着的敌人：屏幕下方提示可以处决</summary>
    void ShowRipostePrompt()
    {
        if (IsAttacking || controller.IsStunned || controller.IsRolling) return;
        if (!TryFindRiposteTarget(out _, out _)) return;
        if (hud == null) hud = FindAnyObjectByType<PlayerHUD>();
        if (hud != null) hud.ShowPrompt("[LMB / RB] Riposte");
    }

    /// <summary>找一个可以处决的敌人：崩架势跪着、离得够近、玩家面朝它。inFront = 玩家在它前面（否则吸到背后刺）</summary>
    bool TryFindRiposteTarget(out EnemyHealth best, out bool inFront)
    {
        best = null;
        inFront = true;
        float bestDistance = float.MaxValue;
        foreach (var lockTarget in LockOnTarget.All)
        {
            var enemy = lockTarget.GetComponentInParent<EnemyHealth>();
            if (enemy == null || !enemy.IsAlive) continue;
            var ai = enemy.GetComponent<EnemyAI>();
            if (ai == null || !ai.CanBeRiposted) continue;

            Vector3 enemyToPlayer = transform.position - enemy.transform.position;
            enemyToPlayer.y = 0f;
            float distance = enemyToPlayer.magnitude;
            float range = riposteRange * Mathf.Max(1f, enemy.transform.lossyScale.x);
            if (distance > range || distance < 0.01f) continue;

            Vector3 playerToEnemy = -enemyToPlayer;
            Vector3 move = controller.MoveInputDirection;
            bool facing = Vector3.Angle(transform.forward, playerToEnemy) < backstabFacingAngle
                || (move.sqrMagnitude > 0.01f && Vector3.Angle(move, playerToEnemy) < backstabFacingAngle);
            if (!facing) continue;

            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = enemy;
                Vector3 enemyForward = enemy.transform.forward;
                enemyForward.y = 0f;
                inFront = Vector3.Angle(enemyForward, enemyToPlayer) <= 100f;
            }
        }
        return best != null;
    }

    /// <summary>
    /// 背刺开始：敌人整段动作期间动不了；玩家在很短的时间里滑到敌人正后方、面朝敌人的前方
    /// （先关掉和这个敌人之间的碰撞，不然会被它的身体挡住，停在歪的位置）
    /// </summary>
    void BeginBackstab()
    {
        var ai = criticalTarget.GetComponent<EnemyAI>();
        if (ai != null) ai.BeginCriticalHold(current.windup + current.active + current.recovery + 0.3f);

        criticalTargetCC = criticalTarget.GetComponent<CharacterController>();
        if (characterController != null && criticalTargetCC != null)
            Physics.IgnoreCollision(characterController, criticalTargetCC, true);

        Vector3 offset = BackstabSpot() - transform.position;
        offset.y = 0f;
        snapSpeed = backstabSnapTime > 0.001f ? offset.magnitude / backstabSnapTime : float.MaxValue;
        HoldBackstabPosition();
    }

    /// <summary>敌人正后方的那个点（处决时是正前方），和玩家脚底一样高</summary>
    Vector3 BackstabSpot()
    {
        Transform enemy = criticalTarget.transform;
        Vector3 enemyForward = enemy.forward;
        enemyForward.y = 0f;
        enemyForward.Normalize();
        bool front = riposting && riposteFromFront;
        float distance = (riposting ? riposteDistance : backstabDistance) * Mathf.Max(1f, enemy.lossyScale.x);
        Vector3 spot = enemy.position + (front ? enemyForward : -enemyForward) * distance;
        spot.y = transform.position.y;
        return spot;
    }

    /// <summary>每一帧把玩家往敌人背后那个点拉（吸附），到了以后就一直贴着，朝向也对准</summary>
    void HoldBackstabPosition()
    {
        Vector3 spot = BackstabSpot();
        Vector3 offset = spot - transform.position;
        offset.y = 0f;
        float step = snapSpeed * Time.deltaTime;
        Vector3 move = offset.magnitude <= step ? offset : offset.normalized * step;
        if (characterController != null && characterController.enabled) characterController.Move(move);
        else transform.position += move;

        Vector3 face = criticalTarget.transform.position - spot;
        face.y = 0f;
        if (face.sqrMagnitude > 0.001f)
        {
            Quaternion wanted = Quaternion.LookRotation(face);
            float turn = backstabSnapTime > 0.001f ? 720f * Time.deltaTime : 360f;
            transform.rotation = Quaternion.RotateTowards(transform.rotation, wanted, turn);
        }
    }

    /// <summary>背刺结束（播完、被打断、死亡）：恢复和那个敌人之间的碰撞</summary>
    void EndBackstab()
    {
        if (characterController != null && criticalTargetCC != null)
            Physics.IgnoreCollision(characterController, criticalTargetCC, false);
        criticalTargetCC = null;
        criticalTarget = null;
        riposting = false;
    }

    void Tick()
    {
        phaseTimer += Time.deltaTime;
        float lungeSpeed = current.lunge / Mathf.Max(0.01f, current.windup + current.active);

        switch (Phase)
        {
            case AttackPhase.Windup:
                LungeVelocity = transform.forward * lungeSpeed;
                if (criticalTarget == null) FaceAttackDirection(10f * Time.deltaTime); // 抬手时还能微调方向
                if (phaseTimer >= current.windup)
                {
                    NextPhase(AttackPhase.Active, current.windup);
                    // 出刀的风声（背刺不用，捅进去时有专门的声音）
                    if (criticalTarget == null)
                        GameFeel.Swing(transform.position + Vector3.up * 1.2f, current == heavyAttack || current == jumpAttack);
                }
                break;

            case AttackPhase.Active:
                LungeVelocity = transform.forward * lungeSpeed;
                if (current.projectile)
                {
                    if (!knifeThrown) ThrowKnife();
                    knifeThrown = true;
                }
                else CheckHits();
                if (phaseTimer >= current.active) NextPhase(AttackPhase.Recovery, current.active);
                break;

            case AttackPhase.Recovery:
                LungeVelocity = Vector3.zero;
                // 背刺要整段播完才能接下一招
                if (buffered != AttackInput.None && criticalTarget == null && phaseTimer >= current.recovery * cancelPoint)
                {
                    StartAttack(buffered); // 连招
                }
                else if (phaseTimer >= current.recovery)
                {
                    Phase = AttackPhase.None;
                    comboIndex = 0; // 没接上，连招重置
                    EndBackstab();
                }
                break;
        }
    }

    void NextPhase(AttackPhase next, float previousDuration)
    {
        Phase = next;
        phaseTimer -= previousDuration;
    }

    /// <summary>锁定时转向敌人，否则转向正在按的方向。amount = 1 表示瞬间转过去。</summary>
    void FaceAttackDirection(float amount)
    {
        Vector3 direction = Vector3.zero;
        if (lockOn != null && lockOn.IsLocked)
            direction = lockOn.CurrentTarget.transform.position - transform.position;
        else
            direction = controller.MoveInputDirection;
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.001f) return;
        transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(direction), amount);
    }

    // ---------- 飞刀 ----------

    /// <summary>
    /// 飞刀瞄准谁：锁定了就是锁定的敌人；没锁定就找正前方（knifeAutoAimAngle 度以内）最近、中间没有墙挡着的敌人。
    /// 返回敌人胸口的位置，找不到返回 null
    /// </summary>
    Vector3? FindKnifeTarget()
    {
        if (lockOn != null && lockOn.IsLocked && lockOn.CurrentTarget != null)
            return lockOn.CurrentTarget.LockPoint;

        Vector3 forward = controller.MoveInputDirection.sqrMagnitude > 0.01f ? controller.MoveInputDirection : transform.forward;
        forward.y = 0f;
        Vector3 eye = transform.position + Vector3.up * 1.5f;
        Vector3? best = null;
        float bestDistance = float.MaxValue;
        foreach (var target in LockOnTarget.All)
        {
            var enemy = target.GetComponentInParent<EnemyHealth>();
            if (enemy == null || !enemy.IsAlive) continue;
            Vector3 point = target.LockPoint;
            Vector3 flat = point - transform.position;
            flat.y = 0f;
            float distance = flat.magnitude;
            if (distance > knifeAutoAimRange || distance < 0.5f) continue;
            if (Vector3.Angle(forward, flat) > knifeAutoAimAngle) continue;
            if (distance >= bestDistance) continue;
            // 中间有墙挡着的不算
            Vector3 toPoint = point - eye;
            if (Physics.Raycast(eye, toPoint.normalized, out RaycastHit hit, toPoint.magnitude, ~0, QueryTriggerInteraction.Ignore)
                && hit.transform.GetComponentInParent<EnemyHealth>() != enemy && !hit.transform.IsChildOf(transform))
                continue;
            best = point;
            bestDistance = distance;
        }
        return best;
    }

    void ThrowKnife()
    {
        // 从手上那把刀的位置飞出去（没有就从胸口前面）
        Vector3 origin = heldKnife != null ? heldKnife.transform.position : transform.position + Vector3.up * 1.45f + transform.forward * 0.6f;
        Vector3 aim = knifeAimPoint ?? origin + transform.forward * 20f;
        Vector3 toAim = aim - origin;
        float distance = toAim.magnitude;
        if (distance < 0.01f) { toAim = transform.forward; distance = 1f; }
        Vector3 velocity = toAim / distance * knifeSpeed;
        // 抵消重力：飞到目标那么远会往下掉多少，就往上抬多少
        float flightTime = distance / knifeSpeed;
        velocity.y += 0.5f * knifeGravity * flightTime;
        float multiplier = stats != null ? stats.DamageMultiplier : 1f;
        ThrowingKnife.Throw(origin, velocity, knifeGravity, current.damage * multiplier, transform, knifeBladeMaterial, knifeHandleMaterial);
    }

    void GetHitBox(out Vector3 center, out Vector3 halfExtents)
    {
        center = transform.position + Vector3.up * 1f + transform.forward * (reach * 0.5f + 0.2f);
        halfExtents = new Vector3(width * 0.5f, 0.9f, reach * 0.5f);
    }

    void CheckHits()
    {
        float multiplier = stats != null ? stats.DamageMultiplier : 1f; // 力量加成

        // 背刺：直接打中被抓住的那个敌人，不用判定框
        if (criticalTarget != null)
        {
            if (criticalTarget.IsAlive && !criticalTarget.Invulnerable && hitThisSwing.Add(criticalTarget))
            {
                criticalTarget.TakeDamage(current.damage * multiplier * (riposting ? riposteDamageMultiplier : 1f));
                hitstopTimer = current.hitstop;
                Vector3 stabPoint = criticalTarget.transform.position + Vector3.up * 1.1f * criticalTarget.transform.lossyScale.y;
                GameFeel.Backstab(criticalTarget, stabPoint, -transform.forward + Vector3.up * 0.5f, current.hitstop);
            }
            return;
        }

        GetHitBox(out Vector3 center, out Vector3 halfExtents);
        foreach (var hit in Physics.OverlapBox(center, halfExtents, transform.rotation, hitMask, QueryTriggerInteraction.Ignore))
        {
            var enemy = hit.GetComponentInParent<EnemyHealth>();
            if (enemy == null || !enemy.IsAlive || enemy.Invulnerable) continue;
            if (!hitThisSwing.Add(enemy)) continue; // 一刀只打同一个敌人一次
            var ai = enemy.GetComponent<EnemyAI>();
            Vector3 chest = transform.position + Vector3.up * 1.2f;
            Vector3 point = hit.bounds.ClosestPoint(chest);
            Vector3 sprayDirection = -transform.forward + Vector3.up * 0.4f;
            bool heavy = current == heavyAttack || current == jumpAttack;

            // 盾兵举着盾、从正面砍：被盾挡住，不掉血，自己被弹开一点。
            // 盾的耐久打光会破防（重攻击消耗多），踢腿（破防招式）直接踢开盾
            if (!current.guardBreak && ai != null && ai.CanBlockFrom(transform.position))
            {
                bool broke = ai.BlockHit(current.damage * multiplier * (heavy ? 1.5f : 1f));
                hitstopTimer = current.hitstop * 0.8f;
                GameFeel.EnemyBlocked(enemy, point, sprayDirection, current.hitstop, broke);
                if (!broke) controller.ApplyGuardHit(-transform.forward * 3f, 0.15f); // 刀被盾弹开
                continue;
            }

            bool wasGuarding = current.guardBreak && ai != null && ai.IsGuarding;
            enemy.TakeDamage(current.damage * multiplier);
            hitstopTimer = current.hitstop;

            // 打击感：声音、火花、震动（打中的位置 = 敌人身上离主角胸口最近的点）
            GameFeel.PlayerHitEnemy(enemy, point, sprayDirection, current.hitstop, heavy, current == kick);

            if (current.guardBreak && enemy.IsAlive)
            {
                if (ai != null) ai.ReceiveGuardBreak(current.extraPoiseDamage);
                if (wasGuarding) GameFeel.EnemyGuardBroken(point, sprayDirection);
            }
        }
    }

    void UpdateWeaponPose()
    {
        if (weaponPivot == null) return;
        Quaternion idle = Quaternion.Euler(idlePose);

        if (!IsAttacking)
        {
            weaponPivot.localRotation = Quaternion.Slerp(weaponPivot.localRotation, idle, 1f - Mathf.Exp(-15f * Time.deltaTime));
            return;
        }

        Quaternion start = Quaternion.Euler(current.swingStart);
        Quaternion end = Quaternion.Euler(current.swingEnd);
        switch (Phase)
        {
            case AttackPhase.Windup:
                weaponPivot.localRotation = Quaternion.Slerp(idle, start, EaseOut(phaseTimer / current.windup));
                break;
            case AttackPhase.Active:
                weaponPivot.localRotation = Quaternion.Slerp(start, end, EaseOut(phaseTimer / current.active));
                break;
            case AttackPhase.Recovery:
                weaponPivot.localRotation = Quaternion.Slerp(end, idle, phaseTimer / current.recovery);
                break;
        }
    }

    static float EaseOut(float t)
    {
        t = Mathf.Clamp01(t);
        return 1f - (1f - t) * (1f - t);
    }

    void ReadInput()
    {
        var gamepad = Gamepad.current;
        var keyboard = Keyboard.current;

        // 记录“刚刚按下前进”的时间：W 按下的那一刻，或者左摇杆刚推到前面
        if (keyboard != null && (keyboard.wKey.wasPressedThisFrame || keyboard.upArrowKey.wasPressedThisFrame))
            forwardPressedAt = Time.time;
        bool stickForward = gamepad != null && gamepad.leftStick.ReadValue().y > 0.7f;
        if (stickForward && !stickWasForward) forwardPressedAt = Time.time;
        stickWasForward = stickForward;

        if (InputBlocker.Blocked || controller.ControlLocked) return;
        // 鼠标没锁定时（比如按了 Esc）点击只是为了回到游戏，不算攻击
        var mouse = Cursor.lockState == CursorLockMode.Locked ? Mouse.current : null;

        // 按住 Shift 再点左键 = 重攻击
        bool shiftHeld = keyboard != null && (keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed);
        bool click = mouse != null && mouse.leftButton.wasPressedThisFrame;

        bool light = (click && !shiftHeld)
            || (gamepad != null && gamepad.rightShoulder.wasPressedThisFrame);
        bool heavy = (click && shiftHeld)
            || (gamepad != null && gamepad.rightTrigger.wasPressedThisFrame);

        // 前进和攻击几乎同时按下 = 踢腿（冲刺时不算，冲刺本来就一直按着前进）
        bool kickTiming = Time.time - forwardPressedAt <= kickInputWindow && !controller.IsSprinting;

        bool throwPressed = (keyboard != null && keyboard.fKey.wasPressedThisFrame)
            || (gamepad != null && gamepad.buttonNorth.wasPressedThisFrame);

        if (throwPressed) { buffered = AttackInput.Throw; bufferedAt = Time.time; }
        else if (heavy) { buffered = AttackInput.Heavy; bufferedAt = Time.time; }
        else if (light) { buffered = kickTiming ? AttackInput.Kick : AttackInput.Light; bufferedAt = Time.time; }
    }

    void OnDrawGizmosSelected()
    {
        GetHitBox(out Vector3 center, out Vector3 halfExtents);
        Gizmos.color = new Color(1f, 0f, 0f, 0.5f);
        Gizmos.matrix = Matrix4x4.TRS(center, transform.rotation, Vector3.one);
        Gizmos.DrawWireCube(Vector3.zero, halfExtents * 2f);
    }
}
