using System;
using UnityEngine;

/// <summary>
/// 玩家属性：生命值和体力。
/// - 体力用掉后会停顿一下再恢复（类魂的规则）
/// - 翻滚中受到伤害会被忽略（无敌帧）
/// - 死亡后过几秒在出生点复活
/// </summary>
public class PlayerStats : MonoBehaviour
{
    [Header("生命")]
    public float maxHealth = 100f;

    [Header("体力")]
    public float maxStamina = 100f;
    [Tooltip("每秒恢复多少体力")]
    public float staminaRegenRate = 35f;
    [Tooltip("用掉体力后，停顿多少秒才开始恢复")]
    public float staminaRegenDelay = 0.8f;
    [Tooltip("被打倒的惩罚：倒在地上、和爬起来以后一段时间，体力恢复速度乘这个数（0.35 = 只有平时的 35%）")]
    [Range(0f, 1f)] public float knockdownStaminaRegenMultiplier = 0.35f;
    [Tooltip("爬起来（或滚开）以后，体力恢复还要慢多久（秒）")]
    public float knockdownStaminaSlowTime = 4f;

    [Header("受击反应（只决定动作有多大，不影响伤害）")]
    [Tooltip("一下的分量（伤害 × 敌人的 Hit Impact）到这么多 → 重受击：踉跄着往后退，硬直更久")]
    public float heavyHitDamage = 27f;
    [Tooltip("一下的分量到这么多 → 直接被打倒在地（Boss 的砸地、飞扑）。0 = 不会被打倒")]
    public float knockdownHitDamage = 60f;

    [Header("死亡")]
    [Tooltip("死亡后多少秒复活")]
    public float respawnDelay = 3f;

    public float Health { get; private set; }
    public float Stamina { get; private set; }
    public bool IsDead => Health <= 0f;
    /// <summary>类魂规则：只要体力大于 0 就能行动（哪怕不够这次的消耗）</summary>
    public bool HasStamina => Stamina > 0f;
    /// <summary>被打倒的惩罚：现在体力恢复变慢（体力条会变暗）</summary>
    public bool IsStaminaRegenSlowed => Time.time < regenSlowUntil;
    float regenSlowUntil;

    /// <summary>攻击伤害倍率（升级力量会提高）</summary>
    public float DamageMultiplier { get; set; } = 1f;

    /// <summary>死亡的那一刻触发（掉魂用）</summary>
    public event Action Died;

    PlayerController controller;
    CharacterController characterController;
    PlayerBlock block;
    PlayerCombat combat;
    float regenBlockedUntil;
    Vector3 spawnPosition;
    Quaternion spawnRotation;

    void Awake()
    {
        Health = maxHealth;
        Stamina = maxStamina;
        controller = GetComponent<PlayerController>();
        characterController = GetComponent<CharacterController>();
        block = GetComponent<PlayerBlock>();
        combat = GetComponent<PlayerCombat>();
        spawnPosition = transform.position;
        spawnRotation = transform.rotation;
    }

    void Update()
    {
        if (IsDead) return;
        if (controller != null && controller.IsKnockedDown) regenSlowUntil = Time.time + knockdownStaminaSlowTime; // 被打倒：体力恢复变慢
        if (Time.time >= regenBlockedUntil && Stamina < maxStamina)
        {
            float rate = staminaRegenRate;
            if (block != null && block.IsBlocking) rate *= block.staminaRegenMultiplier; // 举盾时恢复慢
            if (IsStaminaRegenSlowed) rate *= knockdownStaminaRegenMultiplier;
            Stamina = Mathf.Min(maxStamina, Stamina + rate * Time.deltaTime);
        }
    }

    public void UseStamina(float amount)
    {
        Stamina = Mathf.Max(0f, Stamina - amount);
        regenBlockedUntil = Time.time + staminaRegenDelay;
    }

    /// <summary>
    /// 受到伤害。返回 true 表示真的打中了，false 表示被无敌帧躲掉或已经死了。
    /// knockback：把玩家往哪个方向击退（速度，米/秒），不需要就不填。
    /// guardBreak：破防招式（敌人的踢腿、盾击）：举着盾挡住了也会被打破防。
    /// impact：这一下有多重（决定受击动作大小，不影响伤害）。不填 = 按伤害算；Boss、大块头会填得比伤害大。
    /// </summary>
    public bool TakeDamage(float amount, Vector3 knockback = default, bool guardBreak = false, float impact = -1f)
    {
        float weight = impact >= 0f ? impact : amount;
        if (IsDead) return false;
        if (controller != null && controller.IsRolling) return false; // 无敌帧
        if (combat != null && combat.IsInvulnerable) return false;    // 背刺中无敌
        if (controller != null && controller.IsKnockedDown)
        {
            // 刚摔下去那一下、快站起来的那一段无敌；躺在地上会被追着砍（不会再被打出新的硬直）
            if (!controller.IsDownVulnerable) return false;
            return TakeDownedDamage(amount, knockback, weight);
        }

        // 举着盾、而且攻击是从正面来的：用体力挡
        bool blocked = false, guardBroken = false;
        float heaviness = 0f;
        if (block != null && block.CanBlockFrom(knockback))
        {
            blocked = true;
            // 越重的攻击扣得越多（Boss 跳劈是普通算法的 1.6 倍），体力也更久才开始恢复
            heaviness = block.Heaviness(weight);
            float staminaCost = amount * block.staminaPerDamage * Mathf.Lerp(1f, block.heavyStaminaMultiplier, heaviness);
            guardBroken = guardBreak || staminaCost > Stamina; // 体力不够扣，或者被踢 → 破防
            UseStamina(staminaCost);
            regenBlockedUntil = Mathf.Max(regenBlockedUntil, Time.time + Mathf.Lerp(staminaRegenDelay, Mathf.Max(staminaRegenDelay, block.heavyStaminaRegenDelay), heaviness));
            amount *= 1f - block.damageReduction;
            block.OnBlocked(guardBroken);
        }

        Health = Mathf.Max(0f, Health - amount);

        // 打击感：被打中 / 盾挡住的声音、火花、血、震动（打中的位置在胸口靠攻击来的一侧）
        Vector3 from = knockback.sqrMagnitude > 0.0001f ? -knockback.normalized : transform.forward;
        Vector3 point = transform.position + Vector3.up * 1.3f + from * 0.3f;
        if (blocked) GameFeel.PlayerBlocked(point, from + Vector3.up * 0.3f, guardBroken, weight);
        else GameFeel.PlayerHit(point, -from + Vector3.up * 0.3f, amount, weight);

        if (IsDead)
        {
            Die();
        }
        else if (controller != null)
        {
            bool canFall = controller.CanBeKnockedDown; // 刚爬起来的一小段时间不会再被打倒
            if (!blocked && knockdownHitDamage > 0f && weight >= knockdownHitDamage && canFall)
                controller.ApplyKnockdown(knockback); // 特别重的一下（Boss 砸地）：直接被打倒在地
            else if (!blocked)
                controller.ApplyHit(knockback, -1f, weight >= heavyHitDamage); // 被打中会踉跄一下，重击踉跄着后退
            else if (guardBroken && block.knockdownOnGuardBreak && canFall)
                controller.ApplyKnockdown(knockback); // 破防：被打得摔倒在地
            else if (guardBroken)
                controller.ApplyHit(knockback, block.guardBreakStunDuration); // 破防：踉跄很久
            else
                controller.ApplyGuardHit(knockback * Mathf.Lerp(block.guardKnockbackScale, block.heavyGuardKnockbackScale, heaviness),
                    Mathf.Lerp(block.guardStunDuration, block.heavyGuardStunDuration, heaviness), heaviness > 0.5f); // 重击：被推得更远、震得更久
        }
        return true;
    }

    /// <summary>倒在地上被砍：照样掉血、有打击感，但不会被打出新的硬直（还是躺着）</summary>
    bool TakeDownedDamage(float amount, Vector3 knockback, float weight)
    {
        Health = Mathf.Max(0f, Health - amount);
        Vector3 from = knockback.sqrMagnitude > 0.0001f ? -knockback.normalized : transform.forward;
        Vector3 point = transform.position + Vector3.up * 0.4f + from * 0.2f;
        GameFeel.PlayerHit(point, Vector3.up * 0.6f - from * 0.3f, amount, weight);
        DownedHitCount++;
        if (IsDead) Die();
        return true;
    }

    /// <summary>倒在地上被砍中的次数（动画脚本用来让身体抖一下）</summary>
    public int DownedHitCount { get; private set; }

    /// <summary>不管无敌帧、盾牌，直接扣血（摔落伤害用）</summary>
    public void TakeTrueDamage(float amount)
    {
        if (IsDead) return;
        Health = Mathf.Max(0f, Health - amount);
        GameFeel.Play(Sfx.HitPlayer, transform.position + Vector3.up, 1f);
        GameFeel.Shake(0.5f);
        if (IsDead) Die();
        else if (controller != null) controller.ApplyHit(Vector3.zero); // 摔疼了，踉跄一下
    }

    /// <summary>直接死亡（掉出地图）</summary>
    public void Kill() => TakeTrueDamage(Health);

    void Die()
    {
        Debug.Log("[Soul-like] 你死了");
        GameFeel.Play(Sfx.PlayerDeath, transform.position + Vector3.up, 1f);
        Died?.Invoke();
        Invoke(nameof(Respawn), respawnDelay);
    }

    public void Heal(float amount)
    {
        if (IsDead) return;
        Health = Mathf.Min(maxHealth, Health + amount);
    }

    /// <summary>回满血和体力（篝火休息时调用）</summary>
    public void RestoreAll()
    {
        Health = maxHealth;
        Stamina = maxStamina;
        if (combat != null) combat.RefillKnives(); // 飞刀也补满（篝火休息、死亡复活都会调用这里）
    }

    /// <summary>修改血量和体力上限（升级时调用）</summary>
    public void SetMaxValues(float newMaxHealth, float newMaxStamina)
    {
        maxHealth = newMaxHealth;
        maxStamina = newMaxStamina;
        Health = Mathf.Min(Health, maxHealth);
        Stamina = Mathf.Min(Stamina, maxStamina);
    }

    public Vector3 SpawnPosition => spawnPosition;
    public Quaternion SpawnRotation => spawnRotation;

    /// <summary>把玩家放到某个位置（读档用）</summary>
    public void PlaceAt(Vector3 position, Quaternion rotation)
    {
        if (characterController != null) characterController.enabled = false;
        transform.SetPositionAndRotation(position, rotation);
        if (characterController != null) characterController.enabled = true;
        var playerController = GetComponent<PlayerController>();
        if (playerController != null) playerController.LastSafePosition = position;
    }

    /// <summary>设置死亡后的复活点（篝火休息时调用）</summary>
    public void SetRespawnPoint(Vector3 position, Quaternion rotation)
    {
        spawnPosition = position;
        spawnRotation = rotation;
    }

    void Respawn()
    {
        // CharacterController 开着的时候直接改位置会被它改回去，所以先关掉
        if (characterController != null) characterController.enabled = false;
        transform.SetPositionAndRotation(spawnPosition, spawnRotation);
        if (characterController != null) characterController.enabled = true;

        RestoreAll();
        var healing = GetComponent<PlayerHealing>();
        if (healing != null) healing.Refill();
        WorldReset.ResetEnemies(); // 类魂规则：死了敌人也全部复活
    }
}
