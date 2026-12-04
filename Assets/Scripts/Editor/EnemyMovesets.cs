using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// 敌人的招式表（剑士、巨汉）。新建敌人（Setup Test Scene、Build Greybox Level）时用这里的招式。
///
/// 菜单 Tools → Soul-like → Apply Combat Update：把场景里已有的剑士和巨汉换成新招式，
/// 并依次运行 Setup Player Animation（导入踢腿动作）和 Setup Enemy Animation（给新招式配动作、对齐伤害时机）。
///
/// 每一刀的 animState 写的是敌人动画状态机里的名字：
///   Slash1 / Slash2 / Slash3 = 主角的三下轻攻击，Heavy = 主角的重攻击，Leap = 主角的跳劈，
///   Kick = 踢腿，OwnAttack = 骷髅模型自带的攻击。
/// windup / active / recovery 只是默认值，运行 Setup Enemy Animation 后会按动作重新算。
/// </summary>
public static class EnemyMovesets
{
    [MenuItem("Tools/Soul-like/Apply Combat Update")]
    static void ApplyCombatUpdate()
    {
        int swordsmen = 0, brutes = 0;
        foreach (var ai in Object.FindObjectsByType<EnemyAI>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (EditorUtility.IsPersistent(ai)) continue;
            // 只改剑士和巨汉，以后加的别的敌人（弓箭手、盾兵）不会被覆盖
            if (ai.name.StartsWith("Boss")) { Undo.RecordObject(ai, "Apply Boss Moveset"); ApplyBoss(ai); }
            else if (ai.name.StartsWith("Brute")) { Undo.RecordObject(ai, "Apply Brute Moveset"); ApplyBrute(ai); brutes++; }
            else if (ai.name.StartsWith("Swordsman")) { Undo.RecordObject(ai, "Apply Swordsman Moveset"); ApplySwordsman(ai); swordsmen++; }
            else continue;
            EditorUtility.SetDirty(ai);
        }

        // 主角：背刺判定放宽一点（只改还是旧默认值的，你自己改过的不动）
        foreach (var combat in Object.FindObjectsByType<PlayerCombat>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            Undo.RecordObject(combat, "Backstab Tuning");
            if (Mathf.Approximately(combat.backstabRange, 1.6f) || Mathf.Approximately(combat.backstabRange, 1.8f)) combat.backstabRange = 2.5f;
            if (Mathf.Approximately(combat.backstabAngle, 100f) || Mathf.Approximately(combat.backstabAngle, 120f)) combat.backstabAngle = 140f;
            EditorUtility.SetDirty(combat);
        }
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());

        EditorUtility.DisplayDialog("Apply Combat Update",
            $"已更新招式和受击 / 倒地数值：剑士 {swordsmen} 个，巨汉 {brutes} 个（Boss 也一起更新了）。\n\n" +
            "点 OK 后会自动依次运行：\n" +
            "1. Setup Player Animation（导入踢腿动作）\n" +
            "2. Setup Enemy Animation（给新招式配动作）\n" +
            "每一步都会弹一个完成的窗口，点 OK 就行。", "OK");

        EditorApplication.ExecuteMenuItem("Tools/Soul-like/Setup Player Animation");
        EditorApplication.ExecuteMenuItem("Tools/Soul-like/Setup Enemy Animation");
    }

    /// <summary>剑士：快，招式多，有连招、踢腿接砍、远距离飞扑</summary>
    internal static void ApplySwordsman(EnemyAI ai)
    {
        ai.maxTurnSpeed = 200f;
        // 受击：每一下都会被打出受击动作；3 秒内挨 65 伤害（轻攻击三连）就倒地
        ai.hitReaction = HitReaction.Always;
        ai.flinchDuration = 0.45f;
        ai.flinchCooldown = 0f;
        ai.knockdownDamage = 65f;
        ai.knockdownWindow = 3f;
        ai.knockdownImmunity = 3f;
        ai.knockdownLaunch = 8f;   // 被打倒时往后飞：低低地平着飞，边飞边倒
        ai.knockdownLift = 3.2f;
        ai.flinchPush = 2f;
        ai.patterns = new[]
        {
            Pattern("Single Slash", 0.6f,
                Hit("Slash", "Slash1", 20f, 0.6f)),
            Pattern("Double Slash", 0.7f,
                Hit("Slash 1", "Slash1", 18f, 0.5f),
                Hit("Slash 2", "Slash2", 18f, 0.6f)),
            Pattern("Triple Combo", 1.0f, // 三连砍，最后一下最重，打完破绽最大
                Hit("Slash 1", "Slash1", 16f, 0.4f),
                Hit("Slash 2", "Slash2", 16f, 0.4f),
                Hit("Finisher", "Slash3", 26f, 0.9f)),
            Pattern("Kick Into Slash", 0.8f, // 先踢一脚（举盾挡也会被踢开），再接重砍
                Hit("Kick", "Kick", 10f, 0.3f),
                Hit("Heavy Slash", "Heavy", 24f, 0.7f)),
            Pattern("Thrust", 0.6f,
                Hit("Thrust", "OwnAttack", 22f, 0.8f)),
            Ranged(Pattern("Leaping Slash", 0.5f, // 离得稍远、冲过去够得着时飞扑过来
                LeapHit("Leap", 26f, 3.5f)), 3.5f),
        };
    }

    /// <summary>巨汉：慢，伤害高，打完破绽大；离得远会跳起来砸</summary>
    internal static void ApplyBrute(EnemyAI ai)
    {
        ai.maxTurnSpeed = 110f; // 转身慢，绕到背后比较容易
        // 受击：走路时挨打会受击，出招时霸体；受击后 1.5 秒内不会再受击（不会被压着打）
        ai.hitReaction = HitReaction.NotWhileAttacking;
        ai.flinchDuration = 0.5f;
        ai.flinchCooldown = 1.5f;
        ai.knockdownDamage = 130f;
        ai.knockdownWindow = 4f;
        ai.knockdownImmunity = 5f;
        ai.knockdownLaunch = 6.5f; // 体型大（缩放 1.4），实际会飞得近一点
        ai.knockdownLift = 2.8f;
        ai.flinchPush = 1.2f;
        ai.patterns = new[]
        {
            Pattern("Overhead Slam", 1.0f,
                Hit("Slam", "Heavy", 45f, 1.0f, new Vector3(-80f, 0f, 0f), new Vector3(70f, 0f, 0f))),
            Pattern("Wide Sweep", 0.9f,
                Hit("Sweep", "OwnAttack", 35f, 0.4f, new Vector3(15f, 100f, 0f), new Vector3(15f, -100f, 0f))),
            Pattern("Sweep Into Slam", 1.2f,
                Hit("Sweep", "Slash1", 30f, 0.4f, new Vector3(15f, 100f, 0f), new Vector3(15f, -100f, 0f)),
                Hit("Slam", "Heavy", 45f, 1.0f, new Vector3(-80f, 0f, 0f), new Vector3(70f, 0f, 0f))),
            Pattern("Stomp Kick", 0.8f,
                Hit("Kick", "Kick", 25f, 0.5f)),
            Ranged(Pattern("Leap Slam", 0.6f, // 跳起来砸
                LeapHit("Leap", 50f, 4f)), 3f),
        };
    }

    /// <summary>
    /// Boss（骨之守卫）：大体型骷髅。
    /// 第一阶段：两连劈、过头砸、横扫、踩踏、远距离跳砸。
    /// 第二阶段（血量一半以下）多三招：延迟砸（举刀停住骗翻滚）、四连击、连续两次跳砸。
    /// 名字里带 Smash 的招在第二阶段砸地时会放冲击波（BossFight 负责）。
    /// </summary>
    internal static void ApplyBoss(EnemyAI ai)
    {
        ai.maxTurnSpeed = 140f;
        // 受击：只有韧性被打穿才硬直；6 秒内挨 220 伤害会被打倒（打倒后 10 秒内不会再倒）
        ai.hitReaction = HitReaction.PoiseOnly;
        ai.flinchDuration = 0.5f;
        ai.flinchCooldown = 0f;
        ai.knockdownDamage = 220f;
        ai.knockdownWindow = 6f;
        ai.knockdownImmunity = 10f;
        ai.knockdownLaunch = 5f;   // 体型 2 倍，实际飞 2.5 米/秒左右：踉跄着倒下
        ai.knockdownLift = 2f;
        ai.flinchPush = 0f;
        Vector3 overStart = new Vector3(-80f, 0f, 0f), overEnd = new Vector3(70f, 0f, 0f);
        Vector3 sweepStart = new Vector3(15f, 110f, 0f), sweepEnd = new Vector3(15f, -110f, 0f);
        ai.patterns = new[]
        {
            Pattern("Cleave Combo", 0.9f,
                Hit("Cleave 1", "Slash1", 28f, 0.8f),
                Hit("Cleave 2", "Slash2", 30f, 0.9f)),
            Pattern("Overhead Smash", 1.1f,
                Hit("Overhead Smash", "Heavy", 45f, 1.0f, overStart, overEnd)),
            Pattern("Wide Sweep", 0.9f,
                Hit("Sweep", "OwnAttack", 35f, 0.6f, sweepStart, sweepEnd)),
            Pattern("Stomp", 0.7f,
                Hit("Stomp", "Kick", 25f, 0.4f)),
            Ranged(Pattern("Leap Smash", 1.2f,
                LeapHit("Leap Smash", 50f, 6f)), 2.5f),

            // ---------- 第二阶段 ----------
            Phase2(Pattern("Delayed Smash", 1.0f,
                Delayed(Hit("Delayed Smash", "Heavy", 55f, 1.0f, overStart, overEnd), 0.7f))),
            Phase2(Pattern("Fury Combo", 1.4f,
                Hit("Fury 1", "Slash1", 25f, 0.6f),
                Hit("Fury 2", "Slash2", 25f, 0.6f),
                Hit("Fury 3", "Slash3", 30f, 0.8f),
                Hit("Fury Smash", "Heavy", 45f, 1.0f, overStart, overEnd))),
            Phase2(Ranged(Pattern("Double Leap", 1.3f,
                LeapHit("Leap Smash", 45f, 6f),
                LeapHit("Leap Smash", 50f, 6f)), 2.5f)),
        };
    }

    static EnemyAttackPattern Phase2(EnemyAttackPattern pattern)
    {
        pattern.phase2Only = true;
        return pattern;
    }

    /// <summary>延迟攻击：举到最高处停 hold 秒再砍</summary>
    static AttackData Delayed(AttackData hit, float hold)
    {
        hit.windupHold = hold;
        return hit;
    }

    static EnemyAttackPattern Pattern(string name, float endLag, params AttackData[] hits)
    {
        return new EnemyAttackPattern { name = name, endLag = endLag, hits = hits };
    }

    /// <summary>
    /// 离玩家至少 minRange 才用的招（太近不飞扑）。距离按标准体型算，大块头会自动乘上体型。
    /// 最远距离不用写：突进招会自动按能冲多远、刀有多长来算
    /// </summary>
    static EnemyAttackPattern Ranged(EnemyAttackPattern pattern, float minRange)
    {
        pattern.minRange = minRange;
        return pattern;
    }

    static AttackData Hit(string name, string animState, float damage, float lunge, Vector3? swingStart = null, Vector3? swingEnd = null)
    {
        return new AttackData
        {
            name = name, animState = animState, damage = damage,
            windup = 0.55f, active = 0.15f, recovery = 0.6f, lunge = lunge,
            swingStart = swingStart ?? new Vector3(10f, 75f, 0f),
            swingEnd = swingEnd ?? new Vector3(10f, -75f, 0f),
        };
    }

    static AttackData LeapHit(string name, float damage, float windupLunge)
    {
        var hit = Hit(name, "Leap", damage, 0.8f, new Vector3(-80f, 0f, 0f), new Vector3(70f, 0f, 0f));
        hit.windup = 0.7f;
        hit.windupLunge = windupLunge;
        return hit;
    }
}
