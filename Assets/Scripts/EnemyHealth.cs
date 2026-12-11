using System;
using UnityEngine;

/// <summary>
/// 敌人血量。被打中时闪白一下，血量归零后消失，过几秒原地复活（方便反复测试）。
/// </summary>
public class EnemyHealth : MonoBehaviour
{
    public float maxHealth = 100f;
    [Tooltip("死后多少秒复活，0 = 不复活")]
    public float respawnTime = 5f;
    [Tooltip("被打中时闪白多久（秒）")]
    public float flashDuration = 0.1f;
    [Tooltip("打死它能得到多少魂")]
    public int soulReward = 50;
    [Tooltip("被打中时闪的颜色。带贴图的模型闪白看不出来，可以用淡红色；亮度可以超过 1（HDR），会更亮")]
    [ColorUsage(false, true)]
    public Color flashColor = Color.white;
    [Tooltip("死后过多久模型才消失（秒），用来播放死亡动画。0 = 立刻消失")]
    public float hideDelay = 0f;

    [Tooltip("身体是什么做的：决定砍中时的声音和特效（骷髅 = Bone，人 / 野兽 = Flesh，穿铠甲 = Metal）")]
    public HitMaterial hitMaterial = HitMaterial.Bone;
    [Tooltip("骷髅（Hit Material = Bone）死的时候散成一堆骨头（自动加上 Bone Scatter，Boss 除外）。取消勾选 = 播放死亡动作后消失")]
    public bool scatterBones = true;

    public float Health { get; private set; }

    /// <summary>打不动（Boss 沉睡、换阶段时）：砍上去没有伤害</summary>
    public bool Invulnerable { get; set; }

    /// <summary>死了就不再复活（Boss 被打败后，篝火休息、玩家死亡都不会让它回来）</summary>
    public bool StayDead { get; set; }
    /// <summary>死后不隐藏身体（Boss 散架后骨头一直留在地上）</summary>
    public bool KeepBody { get; set; }
    public bool IsAlive => Health > 0f;

    /// <summary>被打中时触发，参数是伤害值（敌人 AI 用来算硬直）</summary>
    public event Action<float> Damaged;
    public event Action Died;
    public event Action Respawned;

    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

    Renderer[] renderers;
    Collider[] colliders;
    LockOnTarget lockTarget;
    DummyMover mover;
    MaterialPropertyBlock propertyBlock;
    float flashUntil;
    bool flashing;

    void Awake()
    {
        Health = maxHealth;
        renderers = GetComponentsInChildren<Renderer>();
        colliders = GetComponentsInChildren<Collider>();
        lockTarget = GetComponent<LockOnTarget>();
        mover = GetComponent<DummyMover>();
        propertyBlock = new MaterialPropertyBlock();
        // 骷髅：死的时候散架（Boss 有自己的死亡演出）
        if (scatterBones && hitMaterial == HitMaterial.Bone && GetComponent<BoneScatter>() == null && GetComponent<BossFight>() == null
            && GetComponentInChildren<SkinnedMeshRenderer>() != null)
            gameObject.AddComponent<BoneScatter>();
    }

    void Update()
    {
        if (flashing && Time.time >= flashUntil) SetFlash(false);
    }

    public void TakeDamage(float amount)
    {
        if (!IsAlive || Invulnerable) return;
        Health = Mathf.Max(0f, Health - amount);
        flashUntil = Time.time + flashDuration;
        SetFlash(true);
        if (IsAlive) Damaged?.Invoke(amount);
        else Die();
    }

    void SetFlash(bool on)
    {
        flashing = on;
        foreach (var r in renderers)
        {
            if (on)
            {
                propertyBlock.SetColor(BaseColorId, flashColor);
                r.SetPropertyBlock(propertyBlock);
            }
            else
            {
                r.SetPropertyBlock(null); // 恢复原来的材质颜色
            }
        }
    }

    void Die()
    {
        SetFlash(false);
        SetInteractable(false);
        // 有死亡动画：先让它倒下去，过一会儿再消失
        float delay = respawnTime > 0f ? Mathf.Min(hideDelay, respawnTime - 0.1f) : hideDelay;
        if (delay > 0f) Invoke(nameof(HideBody), delay);
        else HideBody();
        GameFeel.Play(Sfx.EnemyDeath, transform.position + Vector3.up, 1f, 1f / Mathf.Max(0.7f, transform.lossyScale.y));
        Died?.Invoke();

        var souls = FindAnyObjectByType<PlayerSouls>();
        if (souls != null && soulReward > 0) souls.Add(soulReward);
        if (respawnTime > 0f) Invoke(nameof(Respawn), respawnTime);
    }

    /// <summary>读档：这个敌人已经死了（不掉魂、不播声音、不触发死亡事件），身体留着</summary>
    public void SetDeadSilently()
    {
        CancelInvoke();
        StayDead = true;
        KeepBody = true;
        Health = 0f;
        SetFlash(false);
        SetInteractable(false);
    }

    /// <summary>重置敌人：回满血，死了的复活，回到出生点（篝火休息时调用）</summary>
    public void ResetEnemy()
    {
        if (StayDead && !IsAlive) return;
        CancelInvoke(nameof(Respawn));
        SetFlash(false);
        Respawn();
    }

    void Respawn()
    {
        CancelInvoke(nameof(HideBody));
        Health = maxHealth;
        foreach (var r in renderers) r.enabled = true;
        SetInteractable(true);
        Respawned?.Invoke();
    }

    void HideBody()
    {
        if (KeepBody) return;
        foreach (var r in renderers) r.enabled = false;
    }

    /// <summary>碰撞、锁定、移动：死了马上关掉（尸体挡不住路、也锁定不了）</summary>
    void SetInteractable(bool alive)
    {
        foreach (var c in colliders) c.enabled = alive;
        if (lockTarget != null) lockTarget.enabled = alive; // 关掉后锁定会自动解除
        if (mover != null) mover.enabled = alive;
    }
}
