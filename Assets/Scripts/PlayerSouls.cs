using UnityEngine;

public enum PlayerAttribute { Vigor, Endurance, Strength }

/// <summary>
/// 魂和等级。
/// - 杀敌获得魂（数量在敌人的 EnemyHealth 里设置）
/// - 死亡时所有魂掉在原地变成血迹，走过去按 E 捡回来
/// - 还没捡回来又死了，上一次的血迹就永远消失
/// - 在篝火花魂升级：生命 / 耐力 / 力量
/// </summary>
[RequireComponent(typeof(PlayerStats))]
public class PlayerSouls : MonoBehaviour
{
    [Header("魂")]
    public int startingSouls = 0;
    [Tooltip("离血迹多近可以捡回魂")]
    public float pickupRange = 1.5f;
    [Tooltip("血迹的材质（绿色）")]
    public Material bloodstainMaterial;

    [Header("属性（初始都是 10）")]
    public int vigor = 10;
    public int endurance = 10;
    public int strength = 10;

    [Header("每升一级的效果")]
    public float healthPerVigor = 15f;
    public float staminaPerEndurance = 8f;
    [Tooltip("每点力量增加的伤害比例，0.05 = 5%")]
    public float damagePerStrength = 0.05f;

    [Header("升级花费")]
    public int baseLevelCost = 100;
    [Tooltip("每升一级，下一级贵多少倍")]
    public float costGrowth = 1.1f;

    public int Souls { get; private set; }
    /// <summary>角色等级：三项都是 10 时是 1 级</summary>
    public int Level => vigor + endurance + strength - 29;
    public int NextLevelCost => Mathf.RoundToInt(baseLevelCost * Mathf.Pow(costGrowth, Level - 1));

    PlayerStats stats;
    float baseMaxHealth;
    float baseMaxStamina;
    Bloodstain bloodstain;

    void Awake()
    {
        stats = GetComponent<PlayerStats>();
        baseMaxHealth = stats.maxHealth;
        baseMaxStamina = stats.maxStamina;
        Souls = startingSouls;
    }

    void Start()
    {
        ApplyAttributes();
        stats.RestoreAll();
    }

    void OnEnable() => stats.Died += OnPlayerDied;
    void OnDisable() => stats.Died -= OnPlayerDied;

    public void Add(int amount)
    {
        Souls += amount;
    }

    public int GetAttribute(PlayerAttribute attribute)
    {
        switch (attribute)
        {
            case PlayerAttribute.Vigor: return vigor;
            case PlayerAttribute.Endurance: return endurance;
            default: return strength;
        }
    }

    /// <summary>花魂升一级。魂不够返回 false。</summary>
    public bool TryLevelUp(PlayerAttribute attribute)
    {
        int cost = NextLevelCost;
        if (Souls < cost) return false;

        Souls -= cost;
        switch (attribute)
        {
            case PlayerAttribute.Vigor: vigor++; break;
            case PlayerAttribute.Endurance: endurance++; break;
            case PlayerAttribute.Strength: strength++; break;
        }
        ApplyAttributes();
        stats.RestoreAll();
        SaveSystem.RequestSave();
        return true;
    }

    /// <summary>把属性换算成实际数值</summary>
    void ApplyAttributes()
    {
        stats.SetMaxValues(
            baseMaxHealth + (vigor - 10) * healthPerVigor,
            baseMaxStamina + (endurance - 10) * staminaPerEndurance);
        stats.DamageMultiplier = 1f + (strength - 10) * damagePerStrength;
    }

    /// <summary>地上还没捡回来的血迹（存档用）</summary>
    public Bloodstain CurrentBloodstain => bloodstain;

    /// <summary>读档：魂和属性</summary>
    public void LoadState(int souls, int newVigor, int newEndurance, int newStrength)
    {
        Souls = souls;
        vigor = newVigor;
        endurance = newEndurance;
        strength = newStrength;
        ApplyAttributes();
        stats.RestoreAll();
    }

    /// <summary>读档：上次掉在地上的魂</summary>
    public void RestoreBloodstain(Vector3 position, int amount)
    {
        if (bloodstain != null) Destroy(bloodstain.gameObject);
        bloodstain = Bloodstain.Spawn(position, amount, this, bloodstainMaterial);
    }

    void OnPlayerDied()
    {
        // 上一次的血迹还没捡就又死了：那些魂永远没了
        if (bloodstain != null) Destroy(bloodstain.gameObject);
        bloodstain = null;

        if (Souls > 0)
        {
            // 掉坑里死的话，血迹放在掉下去之前最后站稳的地方（不然捡不回来）
            var controller = GetComponent<PlayerController>();
            Vector3 where = controller != null ? controller.LastSafePosition : transform.position;
            bloodstain = Bloodstain.Spawn(where, Souls, this, bloodstainMaterial);
            Souls = 0;
        }
        SaveSystem.RequestSave();
    }

    /// <summary>捡回血迹里的魂（Bloodstain 调用）</summary>
    public void Retrieve(Bloodstain stain)
    {
        Souls += stain.Amount;
        if (bloodstain == stain) bloodstain = null;
        Destroy(stain.gameObject);
        SaveSystem.RequestSave();
    }
}
