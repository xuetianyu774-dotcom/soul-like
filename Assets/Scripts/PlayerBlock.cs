using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 盾牌防御。
/// 键鼠：按住右键举盾。手柄：按住 LB / L1。
/// - 只挡得住正面来的攻击，背后挨打照样受伤
/// - 挡住时几乎不掉血，但会扣体力（伤害越高扣得越多）
/// - 体力不够扣的时候会被破防：踉跄很久，还要吃伤害
/// - 举盾时走得慢，体力恢复也变慢
/// </summary>
[RequireComponent(typeof(PlayerController))]
public class PlayerBlock : MonoBehaviour
{
    [Header("防御")]
    [Tooltip("盾能挡住正前方多大角度内的攻击（度）")]
    public float blockAngle = 140f;
    [Tooltip("挡住时减免多少伤害（1 = 一点血都不掉）")]
    [Range(0f, 1f)] public float damageReduction = 0.9f;
    [Tooltip("挡住时，每 1 点伤害消耗多少体力")]
    public float staminaPerDamage = 1.2f;
    [Tooltip("举盾时的走路速度")]
    public float blockWalkSpeed = 2f;
    [Tooltip("举盾时体力恢复速度是平时的几倍")]
    [Range(0f, 1f)] public float staminaRegenMultiplier = 0.4f;

    [Header("挨打")]
    [Tooltip("挡住攻击后被震住多久（秒）")]
    public float guardStunDuration = 0.25f;
    [Tooltip("挡住时被推开的力度是正常击退的几倍")]
    public float guardKnockbackScale = 0.5f;
    [Tooltip("被破防后踉跄多久（秒）。勾了 Knockdown On Guard Break 就不用这个，改成摔倒")]
    public float guardBreakStunDuration = 1f;
    [Tooltip("被破防（被踢、盾击，或者体力不够挡）时摔倒在地，躺一会儿再爬起来。倒地时按翻滚可以滚开")]
    public bool knockdownOnGuardBreak = true;

    [Header("重击（大块头、Boss 的重招）")]
    [Tooltip("多重算普通攻击（伤害 × 冲击力）：小兵普通砍大概 15~25。到这个值以下按普通算")]
    public float lightAttackWeight = 18f;
    [Tooltip("多重算最重的攻击：Boss 跳劈大概 70。越接近这个值，下面几项越接近“最重”的数值")]
    public float heavyAttackWeight = 65f;
    [Tooltip("最重的攻击挡住时，扣的体力是普通算法的几倍（1.6 = Boss 跳劈满体力挡也只剩一点）")]
    public float heavyStaminaMultiplier = 1.6f;
    [Tooltip("最重的攻击挡住时被推开的力度（正常击退的几倍）")]
    public float heavyGuardKnockbackScale = 1.1f;
    [Tooltip("最重的攻击挡住时被震住多久（秒）")]
    public float heavyGuardStunDuration = 0.6f;
    [Tooltip("挡住重击后多久体力才开始恢复（秒，普通的按体力本身的设置）")]
    public float heavyStaminaRegenDelay = 1.2f;

    /// <summary>这一下有多重：0 = 普通攻击，1 = 最重的（Boss 跳劈）</summary>
    public float Heaviness(float weight) => Mathf.InverseLerp(lightAttackWeight, heavyAttackWeight, weight);

    /// <summary>现在盾是不是举着的</summary>
    public bool IsBlocking { get; private set; }
    /// <summary>用盾挡住攻击的次数（动画脚本用它播放挡格动作）</summary>
    public int BlockedCount { get; private set; }

    PlayerController controller;
    PlayerCombat combat;
    PlayerStats stats;
    PlayerHUD hud;

    void Awake()
    {
        controller = GetComponent<PlayerController>();
        combat = GetComponent<PlayerCombat>();
        stats = GetComponent<PlayerStats>();
    }

    void Start()
    {
        hud = FindAnyObjectByType<PlayerHUD>();
    }

    void Update()
    {
        bool canBlock = (stats == null || !stats.IsDead)
            && !controller.IsRolling && !controller.IsStunned && !controller.IsDrinking && !controller.IsSprinting && !controller.ControlLocked
            && (combat == null || !combat.IsAttacking);
        IsBlocking = canBlock && BlockHeld();
    }

    /// <summary>从 attackDirection 方向（攻击飞来的方向）打过来的攻击，盾挡不挡得住</summary>
    public bool CanBlockFrom(Vector3 attackDirection)
    {
        if (!IsBlocking) return false;
        attackDirection.y = 0f;
        if (attackDirection.sqrMagnitude < 0.0001f) return false; // 不知道从哪来的伤害（比如踩到陷阱）挡不住
        // 攻击飞来的方向反过来，就是敌人所在的方向
        float angle = Vector3.Angle(transform.forward, -attackDirection);
        return angle <= blockAngle * 0.5f;
    }

    /// <summary>挡住了一次攻击（PlayerStats 调用）</summary>
    public void OnBlocked(bool guardBroken)
    {
        BlockedCount++;
        if (guardBroken && hud != null) hud.ShowBanner("GUARD BROKEN", 1f);
    }

    static bool BlockHeld()
    {
        if (InputBlocker.Blocked) return false;
        // 鼠标没锁定时（比如按了 Esc）右键不算
        var mouse = Cursor.lockState == CursorLockMode.Locked ? Mouse.current : null;
        var gamepad = Gamepad.current;
        return (mouse != null && mouse.rightButton.isPressed)
            || (gamepad != null && gamepad.leftShoulder.isPressed);
    }
}
