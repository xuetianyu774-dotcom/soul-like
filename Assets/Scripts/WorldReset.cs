using UnityEngine;

/// <summary>
/// 世界重置：在篝火休息、或者玩家死亡复活时调用，让所有敌人回满血、回到出生点（死掉的也会复活）。
/// </summary>
public static class WorldReset
{
    public static void ResetEnemies()
    {
        foreach (var enemy in Object.FindObjectsByType<EnemyHealth>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            enemy.ResetEnemy();
    }
}
