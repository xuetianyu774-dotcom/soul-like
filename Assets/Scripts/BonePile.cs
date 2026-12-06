using UnityEngine;

/// <summary>
/// 骨头堆骷髅：平时散架躺在地上（看起来就是一堆骨头），玩家走近或者砍它一刀才爬起来。
/// 被玩家打死、玩家死亡或者在篝火休息后，敌人复活时会重新躺回去。
/// 躺着的时候锁定不了，也背刺不了（EnemyAI.Dormant）。
/// 挂在普通剑士敌人身上就行（需要 EnemyAI + EnemyHealth）。
/// </summary>
[RequireComponent(typeof(EnemyAI), typeof(EnemyHealth))]
public class BonePile : MonoBehaviour
{
    [Tooltip("玩家走到多近（米）就爬起来")]
    public float wakeRange = 4.5f;
    [Tooltip("上下差多少米以内才算走近（玩家在头顶的桥上走过不会惊醒）")]
    public float wakeHeight = 2.5f;
    [Tooltip("被砍到时立刻爬起来")]
    public bool wakeOnHit = true;

    EnemyAI ai;
    EnemyHealth health;
    LockOnTarget lockTarget;
    PlayerStats player;
    bool pendingDormant = true;
    bool sleeping;

    /// <summary>现在是不是还躺着装死</summary>
    public bool Sleeping => sleeping;

    void Awake()
    {
        ai = GetComponent<EnemyAI>();
        health = GetComponent<EnemyHealth>();
        lockTarget = GetComponent<LockOnTarget>();
    }

    void OnEnable()
    {
        health.Respawned += OnRespawned;
        health.Damaged += OnDamaged;
    }

    void OnDisable()
    {
        health.Respawned -= OnRespawned;
        health.Damaged -= OnDamaged;
    }

    // 复活（回到出生点）以后，下一帧重新躺下（等 EnemyAI 自己的复活处理做完）
    void OnRespawned() => pendingDormant = true;

    void OnDamaged(float amount)
    {
        if (sleeping && wakeOnHit) Wake();
    }

    void Update()
    {
        if (pendingDormant && health.IsAlive)
        {
            pendingDormant = false;
            sleeping = true;
            ai.SetDormant();
            if (lockTarget != null) lockTarget.enabled = false;
        }

        if (!sleeping) return;

        // 别的东西把它弄醒了 / 死了
        if (!ai.Dormant || !health.IsAlive)
        {
            sleeping = false;
            if (lockTarget != null && health.IsAlive) lockTarget.enabled = true;
            return;
        }

        if (player == null) player = FindAnyObjectByType<PlayerStats>();
        if (player == null || player.IsDead) return;

        Vector3 offset = player.transform.position - transform.position;
        if (Mathf.Abs(offset.y) > wakeHeight) return;
        offset.y = 0f;
        if (offset.sqrMagnitude <= wakeRange * wakeRange) Wake();
    }

    void Wake()
    {
        sleeping = false;
        ai.WakeUp();
        if (lockTarget != null) lockTarget.enabled = true;
        // 骨头哗啦一声
        GameFeel.Play(Sfx.HitBone, transform.position + Vector3.up * 0.5f, 0.7f, 0.6f);
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.9f, 0.8f, 0.5f, 0.6f);
        Gizmos.DrawWireSphere(transform.position, wakeRange);
    }
}
