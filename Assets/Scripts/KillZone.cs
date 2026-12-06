using UnityEngine;

/// <summary>
/// 深坑底部的"死亡区域"：玩家或敌人掉进来就直接死。
/// 放在坑里（桥下面几米的地方），玩家在半空中就死掉，不用等落地。
/// 需要一个勾选了 Is Trigger 的 Collider。
/// 血迹不会掉在坑里：PlayerSouls 会把血迹放在最后一次站稳的地方（PlayerController.LastSafePosition）。
/// </summary>
[RequireComponent(typeof(Collider))]
public class KillZone : MonoBehaviour
{
    void Reset()
    {
        GetComponent<Collider>().isTrigger = true;
    }

    void OnTriggerEnter(Collider other) => KillIfInside(other);

    // 万一出生/复活时就在里面（OnTriggerEnter 不会再触发），每帧再检查一次
    void OnTriggerStay(Collider other) => KillIfInside(other);

    static void KillIfInside(Collider other)
    {
        var player = other.GetComponentInParent<PlayerStats>();
        if (player != null)
        {
            if (!player.IsDead) player.Kill();
            return;
        }

        var enemy = other.GetComponentInParent<EnemyHealth>();
        if (enemy != null && enemy.IsAlive)
        {
            // Boss 战之类的无敌状态也一样摔死
            enemy.Invulnerable = false;
            enemy.TakeDamage(enemy.maxHealth * 10f);
        }
    }
}
