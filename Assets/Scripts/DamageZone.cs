using UnityEngine;

/// <summary>
/// 测试用伤害区域：玩家站在里面每隔一段时间扣一次血。
/// 翻滚中不会被打到（无敌帧），可以用来练习躲伤害。
/// 需要一个勾选了 Is Trigger 的 Collider。
/// </summary>
[RequireComponent(typeof(Collider))]
public class DamageZone : MonoBehaviour
{
    public float damage = 25f;
    [Tooltip("每隔多少秒伤害一次")]
    public float interval = 1f;

    float nextHitTime;

    void Reset()
    {
        GetComponent<Collider>().isTrigger = true;
    }

    void OnTriggerStay(Collider other)
    {
        if (Time.time < nextHitTime) return;
        var stats = other.GetComponent<PlayerStats>();
        if (stats == null) return;
        if (stats.TakeDamage(damage)) nextHitTime = Time.time + interval;
    }
}
