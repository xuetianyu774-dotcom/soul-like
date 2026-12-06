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

    [Header("死亡")]
    [Tooltip("死亡后多少秒复活")]
    public float respawnDelay = 3f;

    public float Health { get; private set; }
    public float Stamina { get; private set; }
    public bool IsDead => Health <= 0f;
    /// <summary>类魂规则：只要体力大于 0 就能行动（哪怕不够这次的消耗）</summary>
    public bool HasStamina => Stamina > 0f;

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
        if (Time.time >= regenBlockedUntil && Stamina < maxStamina)
        {
            float rate = staminaRegenRate;
            if (block != null && block.IsBlocking) rate *= block.staminaRegenMultiplier; // 举盾时恢复慢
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
    /// </summary>
    public bool TakeDamage(float amount, Vector3 knockback = default, bool guardBreak = false)
    {
        if (IsDead) return false;
        if (controller != null && controller.IsRolling) return false; // 无敌帧
        if (combat != null && combat.IsInvulnerable) return false;    // 背刺中无敌

        // 举着盾、而且攻击是从正面来的：用体力挡
        bool blocked = false, guardBroken = false;
        if (block != null && block.CanBlockFrom(knockback))
        {
            blocked = true;
            float staminaCost = amount * block.staminaPerDamage;
            guardBroken = guardBreak || staminaCost > Stamina; // 体力不够扣，或者被踢 → 破防
            UseStamina(staminaCost);
            amount *= 1f - block.damageReduction;
            block.OnBlocked(guardBroken);
        }

        Health = Mathf.Max(0f, Health - amount);

        // 打击感：被打中 / 盾挡住的声音、火花、血、震动（打中的位置在胸口靠攻击来的一侧）
        Vector3 from = knockback.sqrMagnitude > 0.0001f ? -knockback.normalized : transform.forward;
        Vector3 point = transform.position + Vector3.up * 1.3f + from * 0.3f;
        if (blocked) GameFeel.PlayerBlocked(point, from + Vector3.up * 0.3f, guardBroken);
        else GameFeel.PlayerHit(point, -from + Vector3.up * 0.3f, amount);

        if (IsDead)
        {
            Die();
        }
        else if (controller != null)
        {
            if (!blocked)
                controller.ApplyHit(knockback); // 被打中会踉跄一下
            else if (guardBroken)
                controller.ApplyHit(knockback, block.guardBreakStunDuration); // 破防：踉跄很久
            else
                controller.ApplyGuardHit(knockback * block.guardKnockbackScale, block.guardStunDuration);
        }
        return true;
    }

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
