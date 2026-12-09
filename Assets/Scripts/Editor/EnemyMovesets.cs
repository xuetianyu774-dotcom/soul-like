using System.Linq;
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
///   Kick = 踢腿，OwnAttack = 骷髅模型自带的攻击，
///   SlashB / SpinSlash / SlashD / SlashE / AttackB / ShieldBash / Roar = 只有敌人用的 Mixamo 动作（见 EnemyAnimationSetup）。
/// 名字以 Shield 开头的敌人是盾兵（会自动加上 EnemyShield），以 Berserker 开头的是狂战士（会自动加上 EnemyBerserker）。
/// windup / active / recovery 只是默认值，运行 Setup Enemy Animation 后会按动作重新算。
/// </summary>
public static class EnemyMovesets
{
    [MenuItem("Tools/Soul-like/Apply Combat Update")]
    static void ApplyCombatUpdate()
    {
        int swordsmen = 0, brutes = 0, archers = 0, shieldmen = 0, berserkers = 0;
        foreach (var ai in Object.FindObjectsByType<EnemyAI>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (EditorUtility.IsPersistent(ai)) continue;
            // 按名字认敌人种类；名字不认识的敌人不会被覆盖
            if (ai.name.StartsWith("Boss")) { Undo.RecordObject(ai, "Apply Boss Moveset"); ApplyBoss(ai); }
            else if (ai.name.StartsWith("Shield"))
            {
                Undo.RecordObject(ai, "Apply Shieldman Moveset");
                if (ai.GetComponent<EnemyShield>() == null) Undo.AddComponent<EnemyShield>(ai.gameObject);
                ApplyShieldman(ai);
                shieldmen++;
            }
            else if (ai.name.StartsWith("Berserker"))
            {
                Undo.RecordObject(ai, "Apply Berserker Moveset");
                if (ai.GetComponent<EnemyBerserker>() == null) Undo.AddComponent<EnemyBerserker>(ai.gameObject);
                ApplyBerserker(ai);
                berserkers++;
            }
            else if (ai.name.StartsWith("Brute")) { Undo.RecordObject(ai, "Apply Brute Moveset"); ApplyBrute(ai); brutes++; }
            else if (ai.name.StartsWith("Swordsman")) { Undo.RecordObject(ai, "Apply Swordsman Moveset"); ApplySwordsman(ai); swordsmen++; }
            else if (ai.name.StartsWith("Archer"))
            {
                Undo.RecordObject(ai, "Apply Archer Moveset");
                if (ai.GetComponent<EnemyArcher>() == null) Undo.AddComponent<EnemyArcher>(ai.gameObject);
                ApplyArcher(ai);
                archers++;
            }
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
        SoulLikeSceneSetup.SetupThrowingKnives(); // 主角的飞刀：材质、屏幕左下角的数量
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());

        EditorUtility.DisplayDialog("Apply Combat Update",
            $"已更新招式和受击 / 倒地数值：剑士 {swordsmen} 个，盾兵 {shieldmen} 个，狂战士 {berserkers} 个，巨汉 {brutes} 个，弓箭手 {archers} 个（Boss 也一起更新了）。\n\n" +
            "点 OK 后会自动依次运行：\n" +
            "1. Setup Player Animation（导入踢腿动作）\n" +
            "2. Setup Enemy Animation（给新招式配动作）\n" +
            "每一步都会弹一个完成的窗口，点 OK 就行。", "OK");

        EditorApplication.ExecuteMenuItem("Tools/Soul-like/Setup Player Animation");
        EditorApplication.ExecuteMenuItem("Tools/Soul-like/Setup Enemy Animation");
    }

    /// <summary>
    /// 剑士：快，招式多，有连招、踢腿接砍、远距离飞扑。
    /// 会变招：连招随机打到一半收手、偶尔举刀停一下再砍；玩家在身边出招时有时往后跳开再反击；
    /// 玩家举盾时多用踢腿；玩家在附近喝药会冲过来打断。
    /// </summary>
    internal static void ApplySwordsman(EnemyAI ai)
    {
        ai.evadeChance = 0.3f;
        ai.evadeRange = 3f;
        ai.evadeCooldown = 3.5f;
        ai.evadeCounterChance = 0.6f;
        ai.randomDelayChance = 0.2f;
        ai.randomDelay = new Vector2(0.25f, 0.5f);
        ai.punishHealing = true;
        ai.healPunishRange = 10f;
        ai.guardCounterPattern = "";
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
            Pattern("Swift Slash", 0.7f, // 只有敌人用的动作 slash (2)：快砍一刀，再跳起来转一圈往下劈（有时砍一刀就收手）
                Hit("Swift Slash", "SlashB", 16f, 0.6f),
                MayStop(Hit("Spin Slash", "SpinSlash", 24f, 0.8f, new Vector3(-80f, 0f, 0f), new Vector3(70f, 0f, 0f)), 0.25f)),
            Pattern("Double Slash", 0.7f,
                Hit("Slash 1", "Slash1", 18f, 0.5f),
                Hit("Slash 2", "Slash2", 18f, 0.6f)),
            Pattern("Triple Combo", 1.0f, // 三连砍，最后一下最重，打完破绽最大；有时只砍一两下就收手
                Hit("Slash 1", "Slash1", 16f, 0.4f),
                MayStop(Hit("Slash 2", "Slash2", 16f, 0.4f), 0.2f),
                MayStop(Hit("Finisher", "Slash3", 26f, 0.9f), 0.3f)),
            Pattern("Cross Combo", 0.8f, // 只有敌人用的动作 slash (4) → slash (5)
                Hit("Cross 1", "SlashD", 18f, 0.5f),
                MayStop(Hit("Cross 2", "SlashE", 20f, 0.6f), 0.3f)),
            Prefer(Pattern("Kick Into Slash", 0.8f, // 先踢一脚（举盾挡也会被踢开），再接重砍
                Kick(10f, 0.3f),
                MayStop(Hit("Heavy Slash", "Heavy", 24f, 0.7f), 0.25f))),
            Pattern("Overhead Chop", 0.8f, // 只有敌人用的动作 attack (2)
                Hit("Chop", "AttackB", 26f, 0.6f, new Vector3(-80f, 0f, 0f), new Vector3(70f, 0f, 0f))),
            Pattern("Thrust", 0.6f,
                Hit("Thrust", "OwnAttack", 22f, 0.8f)),
            Ranged(Pattern("Leaping Slash", 0.5f, // 离得稍远、冲过去够得着时飞扑过来
                LeapHit("Leap", 26f, 3.5f)), 3.5f),
        };
    }

    /// <summary>
    /// 盾兵：慢、血厚，追玩家时一直举着盾（EnemyShield）。
    ///   正面砍它会被盾挡住（不掉血），挡住后马上用盾砸回来（Shield Bash，能打破玩家的盾）。
    ///   打法：踢腿直接踢开盾；绕到侧面 / 背后砍；等它出招（盾放下）再砍；或者一直砍把盾的耐久打光。
    /// </summary>
    internal static void ApplyShieldman(EnemyAI ai)
    {
        ai.maxTurnSpeed = 150f;    // 转身比剑士慢，绕到侧面能砍到
        ai.hitReaction = HitReaction.NotWhileAttacking;
        ai.flinchDuration = 0.45f;
        ai.flinchCooldown = 1f;
        ai.knockdownDamage = 90f;
        ai.knockdownWindow = 3f;
        ai.knockdownImmunity = 4f;
        ai.knockdownLaunch = 7f;
        ai.knockdownLift = 2.8f;
        ai.flinchPush = 1.6f;

        ai.moveSpeed = 2.8f;
        ai.runDistance = 7f;
        ai.stopDistance = 1.8f;
        ai.attackRange = 2.2f;
        ai.minAttackCooldown = 1.6f; // 不急着出招，等玩家先砍
        ai.maxAttackCooldown = 3f;

        ai.guardAngle = 140f;
        ai.guardPoise = 70f;       // 大约挡 3 下轻攻击、2 下重攻击就破防
        ai.guardRecoverRate = 25f;
        ai.guardMoveScale = 0.75f;
        ai.guardBreakDuration = 1.8f;
        ai.guardCounterPattern = "Shield Bash";
        ai.guardCounterDelay = 0.15f;

        ai.evadeChance = 0f;       // 不闪，用盾挡
        ai.randomDelayChance = 0.15f;
        ai.randomDelay = new Vector2(0.3f, 0.5f);
        ai.punishHealing = true;
        ai.healPunishRange = 8f;

        ai.patterns = new[]
        {
            Prefer(Pattern("Shield Bash", 0.6f, // 用盾往前砸：伤害低，能打破玩家的盾，击退远
                Bash(12f, 0.6f))),
            Pattern("Shield Thrust", 0.7f, // 躲在盾后面往前捅
                Hit("Thrust", "OwnAttack", 22f, 0.7f)),
            Pattern("Overhead Slash", 0.9f,
                Hit("Overhead", "Heavy", 28f, 0.7f, new Vector3(-80f, 0f, 0f), new Vector3(70f, 0f, 0f))),
            Pattern("Bash Into Slash", 0.8f,
                Bash(10f, 0.5f),
                MayStop(Hit("Slash", "SlashB", 20f, 0.6f), 0.3f)),
            Pattern("Swift Slash", 0.7f, // 快砍一刀，再跳起来转一圈往下劈（有时砍一刀就收手）
                Hit("Swift Slash", "SlashB", 16f, 0.6f),
                MayStop(Hit("Spin Slash", "SpinSlash", 24f, 0.8f, new Vector3(-80f, 0f, 0f), new Vector3(70f, 0f, 0f)), 0.3f)),
        };
    }

    /// <summary>
    /// 狂战士：平时比较脆（每一下都会受击、容易被打倒），招式简单。
    /// 发现玩家后（以后每隔一段时间）会站着怒吼（Roar），吼完进入狂暴（EnemyBerserker 控制）：
    /// 冒红光、跑得快、打不断，只用下面标了 Rage 的招（四五连砍、跳劈接连砍），砍完两套就停下来喘气。
    /// 打法：看到它吼就退开，等它砍完喘气时再打。
    /// </summary>
    internal static void ApplyBerserker(EnemyAI ai)
    {
        ai.maxTurnSpeed = 220f;
        ai.hitReaction = HitReaction.Always;
        ai.flinchDuration = 0.5f;
        ai.flinchCooldown = 0f;
        ai.knockdownDamage = 60f;
        ai.knockdownWindow = 3f;
        ai.knockdownImmunity = 3f;
        ai.knockdownLaunch = 8.5f;
        ai.knockdownLift = 3.4f;
        ai.flinchPush = 2.2f;

        ai.moveSpeed = 3.6f;
        ai.runDistance = 4f;
        ai.stopDistance = 1.6f;
        ai.attackRange = 2.2f;
        ai.minAttackCooldown = 1.4f;
        ai.maxAttackCooldown = 2.4f;
        ai.evadeChance = 0f;
        ai.randomDelayChance = 0.15f;
        ai.randomDelay = new Vector2(0.25f, 0.45f);
        ai.punishHealing = true;
        ai.healPunishRange = 10f;
        ai.guardCounterPattern = "";

        ai.patterns = new[]
        {
            // ---------- 平时 ----------
            Pattern("Slash", 0.7f,
                Hit("Slash", "Slash1", 18f, 0.6f)),
            Pattern("Wild Swing", 0.8f,
                Hit("Swing 1", "SlashB", 16f, 0.5f),
                MayStop(Hit("Swing 2", "SlashD", 18f, 0.6f), 0.35f)),
            Prefer(Pattern("Kick", 0.6f,
                Kick(10f, 0.4f))),
            // 怒吼：伤害 0，不打人。EnemyBerserker 决定什么时候吼（不会被随机挑到）
            Within(Pattern("Roar", 0.1f, Roar()), 0f, 9f),

            // ---------- 狂暴（吼完以后才用） ----------
            Rage(Pattern("Frenzy", 1.4f, // 五连砍，最后一下最重；砍完破绽很大
                Hit("Frenzy 1", "Slash1", 14f, 0.6f),
                Hit("Frenzy 2", "Slash2", 14f, 0.6f),
                Hit("Frenzy 3", "SlashD", 15f, 0.6f),
                Hit("Frenzy 4", "SlashE", 15f, 0.6f),
                Hit("Frenzy Chop", "AttackB", 24f, 0.8f, new Vector3(-80f, 0f, 0f), new Vector3(70f, 0f, 0f)))),
            Rage(Pattern("Cross Frenzy", 1.2f,
                Hit("Cross 1", "SlashB", 15f, 0.7f),
                Hit("Cross 2", "SlashD", 15f, 0.6f),
                Hit("Cross 3", "SlashE", 16f, 0.6f),
                Hit("Cross Finisher", "Heavy", 24f, 0.8f))),
            Rage(Ranged(Pattern("Leap Frenzy", 1.2f, // 跳劈过来，落地接两刀
                LeapHit("Leap", 24f, 4.5f),
                Hit("Leap Follow 1", "Slash1", 14f, 0.6f),
                Hit("Leap Follow 2", "Slash3", 20f, 0.8f)), 3f)),
        };
    }

    /// <summary>怒吼：站着吼，不打人（时间由 Setup Enemy Animation 按动作长度算）</summary>
    static AttackData Roar()
    {
        var hit = Hit("Roar", "Roar", 0f, 0f);
        hit.windup = 1.0f;
        hit.active = 0.1f;
        hit.recovery = 0.6f;
        return hit;
    }

    /// <summary>狂暴招：只有狂战士吼完以后才用（借用 Boss 第二阶段的标记）</summary>
    static EnemyAttackPattern Rage(EnemyAttackPattern pattern) => Phase2(pattern);

    /// <summary>踢腿：破防招，玩家举着盾也会被踢开</summary>
    static AttackData Kick(float damage, float lunge)
    {
        var hit = Hit("Kick", "Kick", damage, lunge);
        hit.guardBreak = true;
        return hit;
    }

    /// <summary>盾击：破防招（用左手的盾往前砸）</summary>
    static AttackData Bash(float damage, float lunge)
    {
        var hit = Hit("Shield Bash", "ShieldBash", damage, lunge);
        hit.guardBreak = true;
        return hit;
    }

    static AttackData Named(AttackData hit, string name)
    {
        hit.name = name;
        return hit;
    }

    /// <summary>连招打到这一下之前，有 chance 的机率收手（不是每次都打完整套）</summary>
    static AttackData MayStop(AttackData hit, float chance)
    {
        hit.comboEndChance = chance;
        return hit;
    }

    /// <summary>玩家举盾时优先用这一招</summary>
    static EnemyAttackPattern Prefer(EnemyAttackPattern pattern)
    {
        pattern.preferVsBlock = true;
        return pattern;
    }

    /// <summary>
    /// 弓箭手：保持距离射箭，玩家贴近就往后退，太近了踢一脚把玩家踢开。血少，每一下都会被打出受击。
    ///   Aimed Shot  慢慢拉满再射，伤害高
    ///   Snap Shot   拉一半就射（中距离）
    ///   Held Shot   拉满后停住一会儿再放，专门骗提前翻滚
    ///   Double Shot 连射两箭
    /// 射箭的抬手时间就是拉弓的时间（没有专门动作，Setup Enemy Animation 不会改它）
    /// </summary>
    internal static void ApplyArcher(EnemyAI ai)
    {
        ai.maxTurnSpeed = 220f;
        ai.hitReaction = HitReaction.Always;
        ai.flinchDuration = 0.5f;
        ai.flinchCooldown = 0f;
        ai.knockdownDamage = 45f;
        ai.knockdownWindow = 3f;
        ai.knockdownImmunity = 3f;
        ai.knockdownLaunch = 8.5f;
        ai.knockdownLift = 3.4f;
        ai.flinchPush = 2.2f;
        ai.breakInsteadOfKnockdown = false; // 弓箭手身板小：还是被打飞（不跪下）

        ai.moveSpeed = 3f;
        ai.runDistance = 14f;      // 很少跑，一般是走着找射击位置
        ai.stopDistance = 9f;      // 走到离玩家 9 米就站住射
        ai.retreatDistance = 4f;   // 玩家贴到 4 米以内就往后退
        ai.detectRange = 18f;
        ai.loseRange = 28f;
        ai.viewAngle = 140f;
        ai.attackRange = 2f;       // 踢腿的距离
        ai.attackFacingAngle = 20f;
        ai.windupTurnSpeed = 4f;   // 拉弓时慢慢跟着玩家转
        ai.reach = 1.6f;
        ai.width = 1.4f;
        ai.knockback = 7f;         // 踢一脚把玩家踢开，再拉开距离
        ai.minAttackCooldown = 1.3f;
        ai.maxAttackCooldown = 2.6f;
        ai.punishHealing = true;    // 玩家喝药时马上射一箭（不会跑过去）
        ai.healPunishRange = 22f;
        ai.evadeChance = 0f;
        ai.randomDelayChance = 0f;
        ai.guardCounterPattern = "";

        ai.patterns = new[]
        {
            Within(Pattern("Aimed Shot", 0.5f, Shot(24f, 1.3f, 0.6f)), 3.5f, 22f),
            Within(Pattern("Snap Shot", 0.7f, Shot(16f, 0.7f, 0.5f)), 3.5f, 14f),
            Within(Pattern("Held Shot", 0.5f, Delayed(Shot(26f, 1.0f, 0.6f), 0.8f)), 5f, 22f),
            Within(Pattern("Double Shot", 0.8f, Shot(16f, 0.9f, 0.25f), Shot(16f, 0.6f, 0.6f)), 6f, 18f),
            Pattern("Kick Away", 0.4f, Kick(10f, 0.3f)),
        };
    }

    /// <summary>射一箭：windup = 搭箭 + 拉弓的时间</summary>
    static AttackData Shot(float damage, float windup, float recovery)
    {
        return new AttackData
        {
            name = "Arrow", animState = "", damage = damage, projectile = true,
            windup = windup, active = 0.05f, recovery = recovery, lunge = 0f,
        };
    }

    static EnemyAttackPattern Within(EnemyAttackPattern pattern, float minRange, float maxRange)
    {
        pattern.minRange = minRange;
        pattern.maxRange = maxRange;
        return pattern;
    }

    /// <summary>巨汉：慢，伤害高，打完破绽大；离得远会跳起来砸</summary>
    internal static void ApplyBrute(EnemyAI ai)
    {
        ai.maxTurnSpeed = 110f; // 转身慢，绕到背后比较容易
        ai.hitImpact = 1.2f;    // 大块头：砸中会把玩家打得踉跄后退，飞扑能把人砸倒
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
        ai.randomDelayChance = 0.2f; // 偶尔举着刀停一下再砸
        ai.randomDelay = new Vector2(0.3f, 0.6f);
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
                Kick(25f, 0.5f)),
            Ranged(Pattern("Leap Slam", 0.6f, // 跳起来砸
                LeapHit("Leap", 50f, 4f)), 3f),
        };
    }

    /// <summary>
    /// Boss（骨冢守墓人）：大体型骷髅，双手抡砍刀。动作用 Mixamo 的 Pro Melee Axe Pack（Mixamo/Axe 文件夹）。
    /// 第一阶段：快速两连、竖劈砸地、横扫、反手扫、两连砍、踢腿破防、冲过来跳劈。
    /// 第二阶段（血量一半以下）多五招：延迟砸（举刀停住骗翻滚）、旋风斩、扫脚、三连砍、连续两次跳劈。
    /// 开场和进第二阶段时会战吼（War Cry，BossFight 负责安排，不会随机用）。
    /// 名字里带 Smash 的招在第二阶段砸地时会放冲击波（BossFight 负责）。
    /// 没有斧头动作包时，招式会自动换成普通的剑盾动作（Setup Enemy Animation 负责）。
    /// </summary>
    internal static void ApplyBoss(EnemyAI ai)
    {
        ai.maxTurnSpeed = 140f;
        // 被 Boss 打中：大部分招会把玩家打得踉跄后退，砸地、飞扑、蓄力砸会直接把人打倒（分量 = 伤害 × 1.4）
        ai.hitImpact = 1.4f;
        // 受击：只有韧性被打穿才硬直；6 秒内挨 220 伤害会崩架势跪下 3.5 秒，可以正面处决（之后 10 秒内不会再崩）
        ai.hitReaction = HitReaction.PoiseOnly;
        ai.flinchDuration = 0.5f;
        ai.flinchCooldown = 0f;
        ai.knockdownDamage = 220f;
        ai.knockdownWindow = 6f;
        ai.knockdownImmunity = 10f;
        ai.breakInsteadOfKnockdown = true;
        ai.canBeRiposted = true;
        ai.brokenDuration = 3.5f;
        ai.knockdownLaunch = 5f;   // 体型 2 倍，实际飞 2.5 米/秒左右：踉跄着倒下
        ai.knockdownLift = 2f;
        ai.flinchPush = 0f;

        // 进攻节奏：冷却短、跑得快；连招打完玩家躲远了会直接冲过来接下一套（最多接 2 次，然后一定停下给破绽）
        ai.moveSpeed = 3f;
        ai.runDistance = 5f;
        ai.runSpeedMultiplier = 2f;
        ai.minAttackCooldown = 0.5f;
        ai.maxAttackCooldown = 1.2f;
        ai.maxFollowUps = 2;
        ai.followUpAt = 0.4f;
        ai.dashTurnSpeed = 200f;
        ai.randomDelayChance = 0.15f; // 偶尔举着斧头停一下，节奏不好背
        ai.randomDelay = new Vector2(0.3f, 0.6f);

        Vector3 overStart = new Vector3(-80f, 0f, 0f), overEnd = new Vector3(70f, 0f, 0f);
        Vector3 sweepStart = new Vector3(15f, 110f, 0f), sweepEnd = new Vector3(15f, -110f, 0f);
        Vector3 backStart = new Vector3(15f, -110f, 0f), backEnd = new Vector3(15f, 110f, 0f);
        // 玩家躲远了：冲刺劈砍 / 跳劈追过去（第二阶段还有冲刺连斩、二连跳劈）
        string[] chase = { "Charging Slash", "Leap Smash", "Relentless Charge", "Double Leap" };
        ai.patterns = new[]
        {
            FollowUp(Pattern("Quick Cleave", 0.8f, // 快速两连，第二下有时不砍；之后可能再接一个横扫
                Hit("Cleave 1", "AxeComboC1", 24f, 0.7f),
                MayStop(Hit("Cleave 2", "AxeComboC2", 28f, 0.8f), 0.2f)), 0.5f, Concat(chase, "Sweep Chain")),
            FollowUp(Pattern("Overhead Smash", 1.1f, // 竖劈砸地
                Hit("Overhead Smash", "AxeDown", 45f, 1.0f, overStart, overEnd)), 0.4f, chase),
            FollowUp(Pattern("Sweep Chain", 1.0f, // 横扫 → 反手扫 → 竖劈，越往后越可能收手
                Hit("Sweep", "AxeSweep", 30f, 0.6f, sweepStart, sweepEnd),
                MayStop(Hit("Backhand", "AxeBackhandFast", 26f, 0.6f, backStart, backEnd), 0.3f),
                MayStop(Hit("Crushing Smash", "AxeDownFast", 40f, 1.0f, overStart, overEnd), 0.4f)), 0.4f, chase),
            FollowUp(Pattern("Rending Combo", 1.0f, // 两连砍，第二下更重
                Hit("Rend 1", "AxeComboA1", 26f, 0.7f),
                MayStop(Hit("Rend 2", "AxeComboA2", 34f, 0.9f), 0.2f)), 0.4f, Concat(chase, "Bone Kick")),
            FollowUp(Prefer(Pattern("Bone Kick", 0.7f, // 一脚踹开盾，接着大概率一斧头砸下来
                Named(AxeKick(20f, 0.4f), "Bone Kick"))), 0.7f, "Overhead Smash"),
            // 冲刺劈砍：离得远时跑着冲过来（最多 14 米，转身有上限，看准时机往侧面翻滚），到跟前马上横扫、再反手一下
            FollowUp(Ranged(Pattern("Charging Slash", 1.0f,
                Dash(Hit("Charging Slash", "AxeSweepFast", 34f, 0.8f, sweepStart, sweepEnd), 14f, 10f, 2.5f),
                MayStop(Hit("Return Slash", "AxeBackhandFast", 28f, 0.6f, backStart, backEnd), 0.4f)), 3f), 0.3f, "Bone Kick", "Quick Cleave"),
            Ranged(Pattern("Leap Smash", 1.2f, // 离得远时冲过来跳劈
                AxeLeap("Leap Smash", 50f, 6f)), 2.5f),
            // 战吼：伤害 0，不打人。BossFight 在开场和进第二阶段时安排（不会被随机挑到）
            Within(Pattern("War Cry", 0.2f, WarCry()), 0f, 99f),

            // ---------- 第二阶段 ----------
            FollowUp(Phase2(Pattern("Delayed Smash", 1.0f, // 举刀停住，骗玩家提前翻滚；之后可能接横扫
                Delayed(Hit("Delayed Smash", "AxeDown", 50f, 1.0f, overStart, overEnd), 0.7f))), 0.5f, Concat(chase, "Sweep Chain")),
            FollowUp(Phase2(Pattern("Whirlwind", 1.2f, // 转两圈砍
                Hit("Whirlwind", "AxeSpin", 38f, 0.8f, sweepStart, sweepEnd),
                MayStop(Hit("Whirlwind 2", "AxeSpinFast", 38f, 0.8f, sweepStart, sweepEnd), 0.4f))), 0.4f, chase),
            FollowUp(Phase2(Pattern("Ankle Reaper", 0.9f, // 转一圈扫脚，接一记竖劈
                Hit("Ankle Reaper", "AxeSpinLow", 30f, 0.6f, sweepStart, sweepEnd),
                MayStop(Hit("Reaper Smash", "AxeDownFast", 40f, 1.0f, overStart, overEnd), 0.35f))), 0.4f, chase),
            FollowUp(Phase2(Pattern("Fury Combo", 1.4f, // 三连砍 + 转一圈收尾
                Hit("Fury 1", "AxeComboB1", 22f, 0.6f),
                Hit("Fury 2", "AxeComboB2", 24f, 0.6f),
                MayStop(Hit("Fury 3", "AxeComboB3", 34f, 1.0f), 0.15f),
                MayStop(Hit("Fury Spin", "AxeSpinFast", 36f, 0.8f, sweepStart, sweepEnd), 0.5f))), 0.4f, chase),
            FollowUp(Phase2(Pattern("Grand Combo", 1.5f, // 五连：两连砍 → 横扫 → 反手 → 砸地，每一刀之后都可能收手
                Hit("Grand 1", "AxeComboC1", 18f, 0.7f),
                MayStop(Hit("Grand 2", "AxeComboC2", 20f, 0.8f), 0.15f),
                MayStop(Hit("Grand 3", "AxeSweepFast", 20f, 0.6f, sweepStart, sweepEnd), 0.2f),
                MayStop(Hit("Grand 4", "AxeBackhandFast", 20f, 0.6f, backStart, backEnd), 0.25f),
                MayStop(Hit("Grand Smash", "AxeDownFast", 38f, 1.0f, overStart, overEnd), 0.3f))), 0.3f, chase),
            // 冲刺连斩：冲过来横扫 → 玩家躲开了就再冲一次反手扫 → 砸地
            Phase2(Ranged(Pattern("Relentless Charge", 1.3f,
                Dash(Hit("Charge Slash 1", "AxeSweepFast", 32f, 0.8f, sweepStart, sweepEnd), 14f, 11f, 2.5f),
                Dash(Hit("Charge Slash 2", "AxeBackhandFast", 28f, 0.8f, backStart, backEnd), 8f, 11f, 2f),
                MayStop(Hit("Charge Smash", "AxeDownFast", 42f, 1.0f, overStart, overEnd), 0.3f)), 3f)),
            Phase2(Ranged(Pattern("Double Leap", 1.3f,
                AxeLeap("Leap Smash", 45f, 6f),
                AxeLeap("Leap Smash", 50f, 6f)), 2.5f)),
        };
    }

    /// <summary>冲刺劈砍：抬手前先跑着冲向玩家（最多 distance 米，速度 speed），到跟前抬手时再往前冲 windupLunge 米</summary>
    static AttackData Dash(AttackData hit, float distance, float speed, float windupLunge)
    {
        hit.dashDistance = distance;
        hit.dashSpeed = speed;
        hit.windupLunge = windupLunge;
        return hit;
    }

    /// <summary>这一套打完后，有 chance 的机率直接接 followUps 里的某一套（挑距离合适的）</summary>
    static EnemyAttackPattern FollowUp(EnemyAttackPattern pattern, float chance, params string[] followUps)
    {
        pattern.followUps = followUps;
        pattern.followUpChance = chance;
        return pattern;
    }

    static string[] Concat(string[] list, params string[] more) => list.Concat(more).ToArray();

    /// <summary>Boss 的战吼：站着吼，不打人（时间由 Setup Enemy Animation 按动作长度算）</summary>
    static AttackData WarCry()
    {
        var hit = Hit("War Cry", "WarCry", 0f, 0f);
        hit.windup = 0.7f;
        hit.active = 0.1f;
        hit.recovery = 1.2f;
        return hit;
    }

    /// <summary>Boss 的踢腿：破防招</summary>
    static AttackData AxeKick(float damage, float lunge)
    {
        var hit = Hit("Kick", "AxeKick", damage, lunge);
        hit.guardBreak = true;
        return hit;
    }

    /// <summary>Boss 的跳劈：抬手时就冲过来</summary>
    static AttackData AxeLeap(string name, float damage, float windupLunge)
    {
        var hit = LeapHit(name, damage, windupLunge);
        hit.animState = "AxeLeap";
        return hit;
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
