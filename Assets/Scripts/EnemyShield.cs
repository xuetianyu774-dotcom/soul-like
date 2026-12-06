using UnityEngine;

/// <summary>
/// 盾兵：追玩家、在玩家身边游走时一直举着盾。
/// - 正面砍过来的攻击被盾挡住，不掉血；挡住后马上用盾砸回去（招式表里的 Shield Bash）
/// - 盾有耐久（EnemyAI 的 Guard Poise），一直砍会把盾打破，破防后硬直很久
/// - 踢腿直接踢开盾；绕到侧面、背后砍不会被挡；出招时盾是放下的，可以趁它出招打
/// 真正的格挡判定在 EnemyAI（CanBlockFrom / BlockHit），这里只决定什么时候把盾举起来。
/// 由 Tools → Soul-like → Apply Combat Update 自动加到名字以 Shield 开头的敌人身上。
/// </summary>
[DefaultExecutionOrder(10)] // EnemyAI 之后、EnemyAnimator 之前
[RequireComponent(typeof(EnemyAI))]
public class EnemyShield : MonoBehaviour
{
    [Tooltip("出完招、硬直结束后，过多久才重新举起盾（秒）。这段时间可以趁机砍")]
    public float raiseDelay = 0.45f;
    [Tooltip("玩家离多远以内才举盾（米）。远的时候放下盾跑过来")]
    public float guardRange = 7f;

    EnemyAI ai;
    EnemyHealth health;
    PlayerStats player;
    float readyAt;

    void Awake()
    {
        ai = GetComponent<EnemyAI>();
        health = GetComponent<EnemyHealth>();
    }

    void Update()
    {
        if (player == null) player = FindAnyObjectByType<PlayerStats>();
        bool canGuard = health.IsAlive && !ai.Dormant && ai.Down == DownPhase.None && ai.State == EnemyState.Chase
                        && player != null && !player.IsDead;
        if (!canGuard)
        {
            readyAt = Time.time + raiseDelay;
            ai.IsGuarding = false;
            return;
        }
        Vector3 toPlayer = player.transform.position - transform.position;
        toPlayer.y = 0f;
        ai.IsGuarding = Time.time >= readyAt && toPlayer.magnitude <= guardRange * transform.lossyScale.y;
    }

    void OnDisable()
    {
        if (ai != null) ai.IsGuarding = false;
    }
}
