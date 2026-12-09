using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// 菜单 Tools → Soul-like → Setup Player Animation：
/// 1. 设置人物模型和 Mixamo 动画的导入方式（Humanoid、循环、原地播放）
/// 2. 生成动画状态机 Assets/Animations/PlayerAnimator.controller
/// 3. 分析每个攻击动作，算出“剑挥得最快”的时刻，用来对齐伤害判定
/// 4. 把场景里玩家的方块身体换成人物模型
/// 可以重复点击；想换动作的话，改下面 Clips 表里的文件名，再点一次即可。
/// </summary>
public static class PlayerAnimationSetup
{
    internal const string AnimFolder = "Assets/Animations/Mixamo";
    const string ControllerPath = "Assets/Animations/PlayerAnimator.controller";
    const string MaskPath = "Assets/Animations/PlayerUpperBody.mask";
    const string PlayerMaterialFolder = "Assets/Materials/Player";

    // 动作播放速度：Mixamo 的动作偏慢，轻攻击加快一些，手感更利落
    const float LightAttackSpeed = 1.4f;
    const float HeavyAttackSpeed = 1.15f;
    const float JumpAttackSpeed = 1.2f;
    const float BackstabSpeed = 0.9f; // 背刺放慢一点，更有分量
    const float KickSpeed = 1.2f;
    const float ThrowSpeed = 1.5f; // 扔飞刀：要快
    const float HitSpeed = 1.1f;
    const float HeavyHitTargetDuration = 0.95f; // 重击踉跄大约多少秒
    const float KnockdownSpeed = 1.15f;   // 被破防摔倒
    const float GetUpTargetDuration = 1.5f; // 爬起来大约多少秒（动作太长就加快）
    const float DrinkTargetDuration = 1.8f; // 喝一口药大约多少秒

    class Clip
    {
        public string key;          // 动画状态的名字
        public string file;         // Mixamo 文件名（不含 .fbx）
        public bool loop;
        public Vector2 velocity;    // 移动动画的速度（米/秒，x = 往右，y = 往前）；导入后会用实际测到的值
        public AnimationClip asset;
        public Clip(string key, string file, bool loop, float vx = 0f, float vz = 0f)
        { this.key = key; this.file = file; this.loop = loop; velocity = new Vector2(vx, vz); }
    }

    // 想换成别的动作，就改这里的文件名
    static Clip[] CreateClipTable() => new[]
    {
        new Clip("Idle",        "sword and shield idle",       true),
        new Clip("WalkF",       "sword and shield walk",       true, 0f, 1.40f),
        new Clip("WalkB",       "sword and shield walk (2)",   true, 0f, -1.06f),
        new Clip("RunF",        "sword and shield run",        true, 0f, 3.87f),
        new Clip("RunB",        "sword and shield run (2)",    true, 0f, -4.12f),
        new Clip("StrafeWalkA", "sword and shield strafe",     true, 1.15f, 0f),
        new Clip("StrafeWalkB", "sword and shield strafe (2)", true, -1.02f, 0f),
        new Clip("StrafeRunA",  "sword and shield strafe (3)", true, -3.25f, 0f),
        new Clip("StrafeRunB",  "sword and shield strafe (4)", true, 3.17f, 0f),
        new Clip("Light1",      "sword and shield slash",      false),
        new Clip("Light2",      "sword and shield slash (3)",  false),
        new Clip("Light3",      "sword and shield attack (4)", false),
        new Clip("Heavy",       "sword and shield attack (3)", false),
        new Clip("JumpAttack",  "sword and shield attack",     false),
        new Clip("Backstab",    FindStabFile() ?? "sword and shield attack (4)", false),
        new Clip("Kick",        FindFileContaining("kick") ?? "sword and shield kick", false),
        // 扔飞刀：有自己下载的 Mixamo 动作（文件名带 throw）就用它，没有就用施法的动作代替
        new Clip("Throw",       FindFileContaining("throw") ?? "sword and shield casting", false),
        new Clip("Hit",         "sword and shield impact (3)", false),
        // 被重击踉跄后退：有自己下载的 Mixamo 动作（文件名带 big hit / stumble back 等）就用它，没有就把普通受击放慢
        new Clip("HitHeavy",    FindHeavyHitFile() ?? "sword and shield impact (3)", false),
        new Clip("Death",       "sword and shield death",      false),
        // 被破防摔倒 → 爬起来（自己下载的 Mixamo 动作：文件名带 falling down / stand up；没有就用死亡、站起的动作代替）
        new Clip("Knockdown",   FindFileContaining("falling down", "knocked down", "falling back", "knockdown") ?? "sword and shield death", false),
        new Clip("GetUp",       FindFileContaining("stand up", "getting up", "get up") ?? "sword and shield crouching", false),
        new Clip("Drink",       "Drinking",                    false),
        // 篝火：站着点火；坐下 → 坐着 → 站起（没有下载坐下的动作时，先用蹲下代替）
        new Clip("LightBonfire", "sword and shield casting (2)", false),
        new Clip("SitDown",     FindFileContaining("stand to sit", "sitting down") ?? "sword and shield crouch", false),
        new Clip("SitIdle",     FindFileContaining("sitting idle", "sitting") ?? "sword and shield crouch idle", true),
        new Clip("StandUp",     FindFileContaining("sit to stand", "standing up") ?? "sword and shield crouching", false),
        new Clip("BlockIdle",   "sword and shield block idle", true),
        new Clip("BlockHit",    "sword and shield impact",     false),
        new Clip("Roll",        FindRollFile() ?? "sword and shield jump", false),
        // 爬梯子（可选）：没下载就先用站着不动的动作代替
        new Clip("ClimbLadder", FindClimbFile() ?? "sword and shield idle", true),
        new Clip("ClimbToTop",  FindClimbTopFile() ?? FindClimbFile() ?? "sword and shield idle", false),
    };

    static readonly string[] LocomotionKeys = { "Idle", "WalkF", "WalkB", "RunF", "RunB", "StrafeWalkA", "StrafeWalkB", "StrafeRunA", "StrafeRunB" };

    [MenuItem("Tools/Soul-like/Setup Player Animation")]
    static void Setup()
    {
        var report = new StringBuilder("<b>Setup Player Animation</b>\n");

        // ---------- 1. 人物模型 ----------
        string modelPath = FindModelPath();
        if (modelPath == null)
        {
            EditorUtility.DisplayDialog("Setup Player Animation", "找不到人物模型。\n请把 Mixamo 下载的人物 fbx 放进 Assets/Models/Player。", "OK");
            return;
        }
        var modelImporter = (ModelImporter)AssetImporter.GetAtPath(modelPath);
        if (modelImporter.animationType != ModelImporterAnimationType.Human
            || modelImporter.avatarSetup != ModelImporterAvatarSetup.CreateFromThisModel
            || modelImporter.importAnimation)
        {
            modelImporter.animationType = ModelImporterAnimationType.Human;
            modelImporter.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            modelImporter.importAnimation = false;
            modelImporter.SaveAndReimport();
        }
        FixModelMaterials(modelImporter, modelPath);

        var avatar = AssetDatabase.LoadAllAssetsAtPath(modelPath).OfType<Avatar>().FirstOrDefault();
        var modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
        if (avatar == null || !avatar.isHuman || modelAsset == null)
        {
            EditorUtility.DisplayDialog("Setup Player Animation", "人物模型没能识别成人形骨骼（Humanoid）。\n请确认用的是 Mixamo 下载的人物。", "OK");
            return;
        }
        report.AppendLine("Model: " + modelPath);

        // ---------- 2. 导入动画 ----------
        var clips = CreateClipTable();
        var missing = new List<string>();
        try
        {
            for (int i = 0; i < clips.Length; i++)
            {
                var c = clips[i];
                EditorUtility.DisplayProgressBar("Setup Player Animation", "导入动画 " + c.file, (float)i / clips.Length);
                // 同一个文件被两个动作共用（比如背刺暂时借用第 3 下轻攻击）：直接用已经导入好的，不要覆盖掉
                var shared = clips.Take(i).FirstOrDefault(o => o.file == c.file && o.asset != null);
                if (shared != null) { c.asset = shared.asset; continue; }
                // 爬梯子的动作：上下的位移不要留在动作里（角色多高由梯子脚本决定，不然会爬两倍高）；
                // 朝向按身体算（Mixamo 的爬梯子动作原本是背对前方录的，按原始朝向会反着爬）
                bool climbClip = c.key.StartsWith("Climb");
                c.asset = ImportClip($"{AnimFolder}/{c.file}.fbx", c.key, c.loop, avatar, -1, -1, !climbClip, climbClip, climbClip);
                if (c.asset == null) missing.Add(c.file);
            }
        }
        finally { EditorUtility.ClearProgressBar(); }

        if (missing.Count > 0)
        {
            EditorUtility.DisplayDialog("Setup Player Animation",
                "下面这些动画文件找不到（应该在 " + AnimFolder + "）：\n\n" + string.Join("\n", missing), "OK");
            return;
        }
        var byKey = clips.ToDictionary(c => c.key);

        // 移动动画的实际速度（Unity 导入时算出来的），用来摆放混合树
        foreach (var key in LocomotionKeys)
        {
            var c = byKey[key];
            Vector3 v = c.asset.averageSpeed;
            if (key != "Idle" && new Vector2(v.x, v.z).magnitude > 0.2f) c.velocity = new Vector2(v.x, v.z);
            if (key == "Idle") c.velocity = Vector2.zero;
        }

        // ---------- 3. 分析攻击和喝药动作 ----------
        var swings = new Dictionary<string, SwingTiming>();
        foreach (var key in new[] { "Light1", "Light2", "Light3", "Heavy", "JumpAttack", "Backstab" })
            swings[key] = AnalyzeSwing(modelAsset, byKey[key].asset);
        swings["Kick"] = AnalyzeSwing(modelAsset, byKey["Kick"].asset, HumanBodyBones.RightFoot, HumanBodyBones.LeftFoot); // 踢腿看脚
        swings["Throw"] = AnalyzeSwing(modelAsset, byKey["Throw"].asset, HumanBodyBones.RightHand, HumanBodyBones.LeftHand);

        var drink = AnalyzeDrink(modelAsset, byKey["Drink"].asset);
        if (drink.ok)
        {
            // 只保留“举瓶 → 喝 → 放下”这一段
            float fps = byKey["Drink"].asset.frameRate;
            byKey["Drink"].asset = ImportClip($"{AnimFolder}/{byKey["Drink"].file}.fbx", "Drink", false, avatar,
                Mathf.FloorToInt(drink.start * fps), Mathf.CeilToInt(drink.end * fps));
        }

        float drinkLength = byKey["Drink"].asset.length;
        float drinkSpeed = Mathf.Clamp(drinkLength / DrinkTargetDuration, 1f, 2.5f);
        float rollLength = byKey["Roll"].asset.length;

        // 摔倒 / 爬起：剪掉前后躺着不动的部分（摔倒只要倒下去那段，爬起只要从开始动到站起来那段）
        TrimKnockdownClips(byKey, modelAsset, avatar, report);

        // ---------- 4. 动画状态机 ----------
        var mask = CreateUpperBodyMask();
        var player = GameObject.Find("Player");
        float rollDuration = player != null && player.GetComponent<PlayerController>() != null
            ? player.GetComponent<PlayerController>().rollDuration : 0.5f;
        float rollSpeed = Mathf.Clamp(rollLength / (rollDuration + 0.15f), 0.8f, 2.5f);

        var controller = CreateController(byKey, mask, rollSpeed, drinkSpeed);
        report.AppendLine("Controller: " + ControllerPath);

        // ---------- 5. 场景里的玩家 ----------
        if (player == null)
        {
            EditorUtility.DisplayDialog("Setup Player Animation", "场景里找不到 Player，请先运行 Tools → Soul-like → Setup Test Scene。", "OK");
            return;
        }

        Transform model = player.transform.Find("Model");
        if (model == null)
        {
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset, player.transform);
            instance.name = "Model";
            Undo.RegisterCreatedObjectUndo(instance, "Create Player Model");
            model = instance.transform;
        }
        Undo.RecordObject(model, "Place Player Model");
        model.localPosition = Vector3.zero;
        model.localRotation = Quaternion.identity;

        var animator = model.GetComponent<Animator>();
        if (animator == null) animator = Undo.AddComponent<Animator>(model.gameObject);
        Undo.RecordObject(animator, "Setup Animator");
        animator.runtimeAnimatorController = controller;
        animator.avatar = avatar;
        animator.applyRootMotion = false;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        animator.Rebind(); // 让 GetBoneTransform 能找到骨头

        // 原来的方块身体先隐藏（没有删除，想换回来可以在 Hierarchy 里勾回来）
        var oldBody = player.transform.Find("Body");
        if (oldBody != null && oldBody.gameObject.activeSelf)
        {
            Undo.RecordObject(oldBody.gameObject, "Hide Old Body");
            oldBody.gameObject.SetActive(false);
        }

        var playerController = player.GetComponent<PlayerController>();
        Undo.RecordObject(playerController, "Set Player Body");
        playerController.body = model;

        if (player.GetComponent<PlayerBlock>() == null) Undo.AddComponent<PlayerBlock>(player);

        var playerAnimator = player.GetComponent<PlayerAnimator>();
        if (playerAnimator == null) playerAnimator = Undo.AddComponent<PlayerAnimator>(player);
        Undo.RecordObject(playerAnimator, "Setup Player Animator");
        playerAnimator.animator = animator;
        playerAnimator.walkAnimSpeed = Mathf.Max(0.5f, byKey["WalkF"].velocity.magnitude);
        playerAnimator.runAnimSpeed = Mathf.Max(1f, byKey["RunF"].velocity.magnitude);

        // 被破防摔倒：倒下、爬起的时间跟着动作长度走
        Undo.RecordObject(playerController, "Setup Knockdown Timing");
        playerController.knockdownFallTime = byKey["Knockdown"].asset.length / KnockdownSpeed;
        playerController.getUpTime = byKey["GetUp"].asset.length / GetUpSpeed(byKey["GetUp"].asset);
        report.AppendLine($"Knockdown timing: fall {playerController.knockdownFallTime:0.00}s, lie {playerController.knockdownLieTime:0.00}s, get up {playerController.getUpTime:0.00}s");
        // 受击硬直跟着动作长度走（动作最后一点和走路动作混合，提前一点放开）
        playerController.hitStunDuration = Mathf.Clamp(byKey["Hit"].asset.length / HitSpeed - 0.15f, 0.35f, 0.7f);
        playerController.heavyHitStunDuration = Mathf.Clamp(
            byKey["HitHeavy"].asset.length / HeavyHitSpeed(byKey["HitHeavy"], byKey["Hit"]) - 0.15f, 0.6f, 1.2f);
        report.AppendLine($"Hit: {byKey["Hit"].file} stun {playerController.hitStunDuration:0.00}s; heavy hit: {byKey["HitHeavy"].file} stun {playerController.heavyHitStunDuration:0.00}s");

        // 攻击：伤害判定的时机对齐到动画里挥剑最快的那一段
        var combat = player.GetComponent<PlayerCombat>();
        if (combat != null)
        {
            Undo.RecordObject(combat, "Setup Attack Animations");
            if (combat.weaponPivot != null)
            {
                Undo.RecordObject(combat.weaponPivot.gameObject, "Hide Old Sword");
                combat.weaponPivot.gameObject.SetActive(false); // 人物模型自带剑和盾
                combat.weaponPivot = null;
            }
            string[] lightKeys = { "Light1", "Light2", "Light3" };
            for (int i = 0; i < combat.lightCombo.Length; i++)
            {
                string key = lightKeys[Mathf.Min(i, lightKeys.Length - 1)];
                ApplyTiming(combat.lightCombo[i], key, swings[key], LightAttackSpeed, byKey[key].asset.length, report);
            }
            ApplyTiming(combat.heavyAttack, "Heavy", swings["Heavy"], HeavyAttackSpeed, byKey["Heavy"].asset.length, report);
            ApplyTiming(combat.jumpAttack, "JumpAttack", swings["JumpAttack"], JumpAttackSpeed, byKey["JumpAttack"].asset.length, report);
            ApplyTiming(combat.backstab, "Backstab", swings["Backstab"], BackstabSpeed, byKey["Backstab"].asset.length, report);
            ApplyTiming(combat.kick, "Kick", swings["Kick"], KickSpeed, byKey["Kick"].asset.length, report);
            ApplyTiming(combat.throwKnife, "Throw", swings["Throw"], ThrowSpeed, byKey["Throw"].asset.length, report);
            combat.throwKnife.recovery = Mathf.Min(combat.throwKnife.recovery, 0.35f); // 扔完很快就能动
            combat.backstab.recovery = Mathf.Max(combat.backstab.recovery, 0.7f); // 背刺后摇长一点，敌人倒地的时间也跟着长
        }

        // 喝药：回血时机对齐到瓶子碰到嘴的那一刻，瓶子绑到手上
        var healing = player.GetComponent<PlayerHealing>();
        if (healing != null)
        {
            Undo.RecordObject(healing, "Setup Drink Animation");
            healing.drinkDuration = drinkLength / drinkSpeed;
            healing.healPoint = drink.ok
                ? Mathf.Clamp((drink.mouth - drink.start + 0.1f) / drinkSpeed, 0.2f, healing.drinkDuration - 0.1f)
                : healing.drinkDuration * 0.55f;
            report.AppendLine($"Drink: {healing.drinkDuration:0.00}s, heal at {healing.healPoint:0.00}s"
                + (drink.ok ? $" (hand: {drink.hand})" : " (analysis failed, using defaults)"));

            Transform flask = CreateFlaskInHand(animator, drink.hand, player.transform);
            if (flask != null)
            {
                // 旧的瓶子（橙色圆柱）删掉，换成新做的
                if (healing.flaskVisual != null) Undo.DestroyObjectImmediate(healing.flaskVisual.gameObject);
                healing.flaskVisual = flask;
                healing.animateFlask = false;
            }
        }

        AttachWeapons(animator, player.transform);
        SetupKnifeGrip(animator, player.transform, swings["Throw"], report);

        // 篝火：点火、站起来的时间跟着动作长度走
        foreach (var bonfire in Object.FindObjectsByType<Bonfire>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            Undo.RecordObject(bonfire, "Setup Bonfire Timing");
            bonfire.lightDuration = Mathf.Clamp(byKey["LightBonfire"].asset.length, 0.6f, 2f);
            bonfire.standUpDuration = Mathf.Clamp(byKey["StandUp"].asset.length, 0.3f, 1.5f);
        }

        // 爬梯子：动作本身每秒往上爬多少米，用来让手脚和实际爬的速度对上
        Undo.RecordObject(playerAnimator, "Setup Climb Animation");
        float climbRate = byKey["ClimbLadder"].asset.averageSpeed.y;
        // 测不出来（比如下载时勾了 In Place）就按 Mixamo 爬梯子动作的大概速度 0.6 米/秒
        playerAnimator.climbAnimSpeed = FindClimbFile() == null ? 1f : climbRate > 0.1f ? climbRate : 0.6f;

        // 翻上平台：从动作里测出身体什么时候往上、什么时候往前，梯子脚本照着这个节奏移动人物
        var top = byKey["ClimbToTop"];
        bool hasTopClip = top.file != byKey["ClimbLadder"].file && top.file != byKey["Idle"].file;
        if (hasTopClip && MeasureClimbTop(top.asset, out AnimationCurve up, out AnimationCurve forward, out float rise))
        {
            playerAnimator.climbTopUp = up;
            playerAnimator.climbTopForward = forward;
            playerAnimator.climbTopRise = rise;
            playerAnimator.climbTopDuration = top.asset.length / ClimbTopSpeed(top.asset);
            report.AppendLine($"Climb over: rise {rise:0.00} (human units), {playerAnimator.climbTopDuration:0.00}s");
        }
        else
        {
            playerAnimator.climbTopRise = 0f;
            playerAnimator.climbTopDuration = 0f;
        }
        EditorUtility.SetDirty(playerAnimator);
        report.AppendLine($"Climb clip: {byKey["ClimbLadder"].file} ({playerAnimator.climbAnimSpeed:0.00} m/s), top: {byKey["ClimbToTop"].file}");

        report.AppendLine($"Roll clip: {byKey["Roll"].file} (speed x{rollSpeed:0.00})");
        report.AppendLine($"Run anim speed: {playerAnimator.runAnimSpeed:0.00} m/s");
        foreach (var key in LocomotionKeys)
            report.AppendLine($"  {key,-12} {byKey[key].velocity}");

        EditorSceneManager.MarkSceneDirty(player.scene);
        AssetDatabase.SaveAssets();
        Debug.Log(report.ToString());

        string note = "";
        if (FindRollFile() == null)
            note += "\n\n注意：没有翻滚动作，暂时用跳跃动作代替。\n去 Mixamo 下载一个名字带 roll 的动作放进 " + AnimFolder + "，再点一次这个菜单就会换上。";
        if (FindClimbFile() == null)
            note += "\n\n提示：没有爬梯子的动作，爬梯子时人物会站着往上飘。\n想要的话去 Mixamo 搜 Climbing Ladder 和 Climbing To Top 下载放进 " + AnimFolder + "，再点一次这个菜单。";
        if (FindStabFile() == null)
            note += "\n\n注意：没有背刺用的“捅”的动作，暂时用普通攻击动作代替。\n去 Mixamo 下载一个名字带 stab 的动作（比如 Stabbing）放进 " + AnimFolder + "，再点一次这个菜单就会换上。";
        EditorUtility.DisplayDialog("Setup Player Animation", "完成！按 Play 试试看。" + note, "OK");
    }

    // ===================== 导入 =====================

    static string FindModelPath()
    {
        foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { "Assets/Models" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (!path.EndsWith(".fbx", System.StringComparison.OrdinalIgnoreCase)) continue;
            // 武器、敌人、Boss 的模型也放在 Assets/Models 下面，不能当成主角
            string lower = path.ToLowerInvariant();
            if (lower.Contains("/weapons/") || lower.Contains("/enemies/") || lower.Contains("/boss/")) continue;
            return path;
        }
        string paladin = AnimFolder + "/Paladin J Nordstrom.fbx";
        return AssetImporter.GetAtPath(paladin) != null ? paladin : null;
    }

    static string FindRollFile() => FindFileContaining("roll");
    static string FindStabFile() => FindFileContaining("stab");
    static string FindClimbFile() => FindFileContaining("climbing ladder", "ladder climb", "ladder");
    static float ClimbTopSpeed(AnimationClip clip) => Mathf.Clamp(clip.length / Ladder.DefaultClimbOverTime, 1f, 3f);

    /// <summary>
    /// 看翻上平台动作的重心（RootT）：y = 往上，z = 往前。
    /// 输出两条 0~1 的曲线（动作进行到哪 → 已经升高 / 往前了多少），和一共升高多少
    /// </summary>
    static bool MeasureClimbTop(AnimationClip clip, out AnimationCurve up, out AnimationCurve forward, out float rise)
    {
        up = forward = null;
        rise = 0f;
        if (clip == null || clip.length <= 0f) return false;
        AnimationCurve y = null, z = null;
        foreach (var binding in AnimationUtility.GetCurveBindings(clip))
        {
            if (binding.propertyName == "RootT.y") y = AnimationUtility.GetEditorCurve(clip, binding);
            else if (binding.propertyName == "RootT.z") z = AnimationUtility.GetEditorCurve(clip, binding);
        }
        if (y == null || z == null) return false;
        float y0 = y.Evaluate(0f), y1 = y.Evaluate(clip.length);
        float z0 = z.Evaluate(0f), z1 = z.Evaluate(clip.length);
        if (y1 - y0 < 0.3f || Mathf.Abs(z1 - z0) < 0.1f) return false;
        rise = y1 - y0;
        up = Progress(y, y0, y1, clip.length);
        forward = Progress(z, z0, z1, clip.length);
        return true;
    }

    /// <summary>把曲线换成 0~1 的进度（只往前不往回），方便按比例套到不同高度的梯子上</summary>
    static AnimationCurve Progress(AnimationCurve source, float from, float to, float length)
    {
        const int steps = 40;
        var curve = new AnimationCurve();
        float best = 0f;
        for (int i = 0; i <= steps; i++)
        {
            float t = (float)i / steps;
            float p = Mathf.Clamp01((source.Evaluate(t * length) - from) / (to - from));
            best = Mathf.Max(best, p);
            curve.AddKey(t, i == steps ? 1f : best);
        }
        for (int i = 0; i < curve.length; i++) AnimationUtility.SetKeyLeftTangentMode(curve, i, AnimationUtility.TangentMode.Linear);
        for (int i = 0; i < curve.length; i++) AnimationUtility.SetKeyRightTangentMode(curve, i, AnimationUtility.TangentMode.Linear);
        return curve;
    }

    static string FindClimbTopFile() => FindFileContaining("climbing to top", "climb to top", "climbing top");

    /// <summary>
    /// 在动画文件夹里找名字包含某个词的文件（比如自己另外下载的 roll、stab、sit 动作）。
    /// 给了好几个词时，按顺序找，先找到的优先。
    /// </summary>
    /// <summary>主角模型的人形骨骼（导入只给敌人用的 Mixamo 动作时要用它当来源）；找不到返回 null</summary>
    internal static Avatar LoadPlayerAvatar()
    {
        string path = FindModelPath();
        return path == null ? null : AssetDatabase.LoadAllAssetsAtPath(path).OfType<Avatar>().FirstOrDefault(a => a.isHuman);
    }

    static string FindHeavyHitFile() =>
        FindFileContaining("big hit", "big stomach hit", "big side hit", "big kidney hit", "heavy hit", "stumble back",
                           "react large", "receiving an uppercut", "knocked back", "hit reaction");

    /// <summary>重击踉跄的播放速度：自己下载的动作按长度调到大约 HeavyHitTargetDuration 秒；借用普通受击就放慢</summary>
    static float HeavyHitSpeed(Clip heavy, Clip hit) =>
        heavy.file == hit.file ? 0.75f : Mathf.Clamp(heavy.asset.length / HeavyHitTargetDuration, 0.8f, 1.8f);

    internal static string FindFileContaining(params string[] words)
    {
        if (!Directory.Exists(AnimFolder)) return null;
        var names = Directory.GetFiles(AnimFolder, "*.fbx").Select(Path.GetFileNameWithoutExtension).ToList();
        foreach (var word in words)
        {
            var match = names.FirstOrDefault(n => n.ToLowerInvariant().Contains(word));
            if (match != null) return match;
        }
        return null;
    }

    /// <summary>
    /// 读取已经导入好的主角动画（敌人共用）。key 是动画状态的名字，比如 "WalkB"、"Hit"。
    /// 需要先运行过 Setup Player Animation；找不到返回 null。
    /// </summary>
    internal static AnimationClip LoadPlayerClip(string key)
    {
        var entry = CreateClipTable().FirstOrDefault(c => c.key == key);
        if (entry == null) return null;
        return AssetDatabase.LoadAllAssetsAtPath($"{AnimFolder}/{entry.file}.fbx").OfType<AnimationClip>()
            .FirstOrDefault(c => c.name == key);
    }

    /// <summary>动画表里预先写好的移动速度（导入后测不出速度时备用）</summary>
    internal static Vector2 DefaultVelocity(string key)
    {
        var entry = CreateClipTable().FirstOrDefault(c => c.key == key);
        return entry != null ? entry.velocity : Vector2.zero;
    }

    /// <summary>设置一个动画文件：人形骨骼、用人物的骨骼定义、原地播放。firstFrame &lt; 0 表示用完整长度。</summary>
    /// <param name="heightFromFeet">
    /// 身体高度按脚算（Based Upon: Feet）。爬梯子的动作要开：Mixamo 录的时候人已经站在一米左右高的横档上，
    /// 按原始高度（Original）人会画在比实际位置高 0.7 米的地方，快到顶时看起来已经爬上去了却还在爬
    /// </param>
    internal static AnimationClip ImportClip(string path, string clipName, bool loop, Avatar avatar, int firstFrame, int lastFrame, bool bakeHeight = true, bool bodyOrientation = false, bool heightFromFeet = false)
    {
        var importer = AssetImporter.GetAtPath(path) as ModelImporter;
        if (importer == null) return null;

        importer.animationType = ModelImporterAnimationType.Human;
        importer.avatarSetup = ModelImporterAvatarSetup.CopyFromOther;
        importer.sourceAvatar = avatar;
        importer.importAnimation = true;
        importer.materialImportMode = ModelImporterMaterialImportMode.None;

        var takes = importer.defaultClipAnimations;
        if (takes.Length == 0) return null;
        var clip = takes[0];
        clip.name = clipName;
        clip.loopTime = loop;
        clip.loopPose = loop;
        // 转向和上下起伏保留在动作里；前后左右的位移去掉（角色怎么移动由代码决定）
        clip.lockRootRotation = true;
        clip.keepOriginalOrientation = !bodyOrientation;
        clip.lockRootHeightY = bakeHeight;
        clip.keepOriginalPositionY = !heightFromFeet;
        clip.heightFromFeet = heightFromFeet;
        clip.lockRootPositionXZ = false;
        if (firstFrame >= 0)
        {
            clip.firstFrame = Mathf.Max(firstFrame, takes[0].firstFrame);
            clip.lastFrame = Mathf.Min(lastFrame, takes[0].lastFrame);
        }
        importer.clipAnimations = new[] { clip };
        importer.SaveAndReimport();

        var result = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().FirstOrDefault(c => c.name == clipName);
        if (result == null || !result.humanMotion)
        {
            // 别的 Mixamo 角色下载的动作（比如僵尸起身），骨架少几根骨头（眼睛），套不上主角的骨骼定义：
            // 改用它自己的骨架识别人形，动作照样能用在主角身上
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.sourceAvatar = null;
            importer.SaveAndReimport();
            result = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().FirstOrDefault(c => c.name == clipName);
        }
        return result;
    }

    /// <summary>
    /// 把模型自带的材质复制出来，放到 Assets/Materials/Player，并改成不透明。
    /// （Mixamo 的材质在 URP 里经常变成半透明，人物看起来像幽灵）
    /// </summary>
    static void FixModelMaterials(ModelImporter importer, string modelPath)
    {
        var embedded = AssetDatabase.LoadAllAssetsAtPath(modelPath).OfType<Material>().ToArray();
        if (embedded.Length > 0) // 0 个说明已经处理过了
        {
            EnsureFolder(PlayerMaterialFolder);
            foreach (var source in embedded)
            {
                string safeName = string.Join("_", source.name.Split(Path.GetInvalidFileNameChars()));
                string path = $"{PlayerMaterialFolder}/{safeName}.mat";
                var material = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (material == null)
                {
                    material = new Material(source);
                    MakeOpaqueURP(material);
                    AssetDatabase.CreateAsset(material, path);
                }
                importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), source.name), material);
            }
            importer.SaveAndReimport();
        }
        AssignTextures(importer, modelPath);
    }

    /// <summary>
    /// Mixamo 的贴图是打包在 fbx 里面的，Unity 不会自动用，要先提取成 png 文件，
    /// 放到模型旁边的 Textures 文件夹，再填进材质。
    /// </summary>
    static void AssignTextures(ModelImporter importer, string modelPath)
    {
        string textureFolder = Path.GetDirectoryName(modelPath).Replace('\\', '/') + "/Textures";
        if (!AssetDatabase.IsValidFolder(textureFolder)
            || AssetDatabase.FindAssets("t:Texture2D", new[] { textureFolder }).Length == 0)
        {
            EnsureFolder(textureFolder);
            importer.ExtractTextures(textureFolder);
            AssetDatabase.Refresh();
        }

        var texturePaths = AssetDatabase.FindAssets("t:Texture2D", new[] { textureFolder })
            .Select(AssetDatabase.GUIDToAssetPath).ToList();
        if (texturePaths.Count == 0)
        {
            Debug.LogWarning("Setup Player Animation: 模型里没有找到贴图。");
            return;
        }

        // 法线贴图要标记成 Normal map，不然光照会很奇怪
        foreach (var path in texturePaths.Where(p => Path.GetFileName(p).ToLowerInvariant().Contains("normal")))
        {
            var textureImporter = (TextureImporter)AssetImporter.GetAtPath(path);
            if (textureImporter.textureType != TextureImporterType.NormalMap)
            {
                textureImporter.textureType = TextureImporterType.NormalMap;
                textureImporter.SaveAndReimport();
            }
        }

        // 只处理模型自己的材质（剑、盾的材质不要动）
        foreach (var material in importer.GetExternalObjectMap().Values.OfType<Material>())
        {
            // 优先用和材质名字开头相同的贴图（Paladin_MAT ↔ Paladin_diffuse）
            string prefix = material.name.Split('_')[0].ToLowerInvariant();
            var candidates = texturePaths.Where(p => Path.GetFileName(p).ToLowerInvariant().StartsWith(prefix)).ToList();
            if (candidates.Count == 0) candidates = texturePaths;

            string baseMap = FindTexture(candidates, "diffuse", "albedo", "basecolor", "base_color", "color");
            string normalMap = FindTexture(candidates, "normal");

            if (baseMap != null)
            {
                var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(baseMap);
                material.SetTexture("_BaseMap", texture);
                if (material.HasProperty("_MainTex")) material.SetTexture("_MainTex", texture);
                material.SetColor("_BaseColor", Color.white);
            }
            if (normalMap != null)
            {
                material.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(normalMap));
                material.EnableKeyword("_NORMALMAP");
            }
            SetFloatIfExists(material, "_Smoothness", 0.35f);
            EditorUtility.SetDirty(material);
        }
        AssetDatabase.SaveAssets();
    }

    static string FindTexture(List<string> paths, params string[] keywords)
    {
        foreach (var keyword in keywords)
        {
            var match = paths.FirstOrDefault(p => Path.GetFileNameWithoutExtension(p).ToLowerInvariant().Contains(keyword));
            if (match != null) return match;
        }
        return null;
    }

    static void MakeOpaqueURP(Material material)
    {
        if (!material.shader.name.StartsWith("Universal Render Pipeline"))
        {
            Texture mainTex = material.HasProperty("_MainTex") ? material.GetTexture("_MainTex") : null;
            Color color = material.HasProperty("_Color") ? material.GetColor("_Color") : Color.white;
            material.shader = Shader.Find("Universal Render Pipeline/Lit");
            if (mainTex != null) material.SetTexture("_BaseMap", mainTex);
            material.SetColor("_BaseColor", color);
        }
        SetFloatIfExists(material, "_Surface", 0f);
        SetFloatIfExists(material, "_Blend", 0f);
        SetFloatIfExists(material, "_AlphaClip", 0f);
        SetFloatIfExists(material, "_SrcBlend", 1f);
        SetFloatIfExists(material, "_DstBlend", 0f);
        SetFloatIfExists(material, "_SrcBlendAlpha", 1f);
        SetFloatIfExists(material, "_DstBlendAlpha", 0f);
        SetFloatIfExists(material, "_ZWrite", 1f);
        material.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        material.DisableKeyword("_ALPHATEST_ON");
        material.SetOverrideTag("RenderType", "Opaque");
        material.renderQueue = -1;
        if (material.HasProperty("_BaseColor"))
        {
            Color c = material.GetColor("_BaseColor");
            c.a = 1f;
            material.SetColor("_BaseColor", c);
        }
    }

    static void SetFloatIfExists(Material material, string name, float value)
    {
        if (material.HasProperty(name)) material.SetFloat(name, value);
    }

    static void EnsureFolder(string folder)
    {
        if (AssetDatabase.IsValidFolder(folder)) return;
        string parent = Path.GetDirectoryName(folder).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(folder));
    }

    // ===================== 剑和盾 =====================

    /// <summary>
    /// 人物模型本身不带武器，这里用方块拼一把剑绑在右手、一面盾绑在左前臂。
    /// 绑在骨头上，所以会跟着动画一起动。模型此时是 T 字姿势（手心朝下），按这个姿势摆放。
    /// </summary>
    static void AttachWeapons(Animator animator, Transform player)
    {
        Vector3 up = player.up, forward = player.forward;

        Transform rightHand = animator.GetBoneTransform(HumanBodyBones.RightHand);
        Transform rightFinger = animator.GetBoneTransform(HumanBodyBones.RightMiddleProximal);
        if (rightHand != null && rightHand.Find("PlayerSword") == null)
        {
            Vector3 fingers = rightFinger != null ? (rightFinger.position - rightHand.position).normalized : player.right;
            // 握拳时剑身朝大拇指方向：手心朝下、手指朝右时，大拇指朝前
            Vector3 blade = Vector3.Cross(-up, fingers).normalized;
            Vector3 grip = (rightFinger != null ? Vector3.Lerp(rightHand.position, rightFinger.position, 0.6f) : rightHand.position) - up * 0.03f;

            var sword = new GameObject("PlayerSword").transform;
            sword.SetPositionAndRotation(grip, Quaternion.LookRotation(blade, up));
            // 有 Blender 做的剑模型就用它，没有就用方块拼一把
            if (!WeaponModelSetup.EquipSword(sword))
            {
                var steel = GetOrCreateMaterial("PlayerSwordSteel", new Color(0.75f, 0.75f, 0.8f), 0.8f);
                var leather = GetOrCreateMaterial("PlayerSwordGrip", new Color(0.25f, 0.15f, 0.08f), 0.2f);
                AddPart(sword, PrimitiveType.Cube, new Vector3(0f, 0f, 0.62f), new Vector3(0.06f, 0.012f, 0.95f), steel);   // 剑身
                AddPart(sword, PrimitiveType.Cube, new Vector3(0f, 0f, 0.13f), new Vector3(0.24f, 0.035f, 0.035f), steel); // 护手
                AddPart(sword, PrimitiveType.Cube, Vector3.zero, new Vector3(0.035f, 0.035f, 0.24f), leather);              // 握柄
                AddPart(sword, PrimitiveType.Sphere, new Vector3(0f, 0f, -0.13f), Vector3.one * 0.06f, steel);              // 剑柄尾
            }
            sword.SetParent(rightHand, true);
            Undo.RegisterCreatedObjectUndo(sword.gameObject, "Create Player Sword");
        }

        Transform leftForearm = animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
        Transform leftHand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
        if (leftForearm != null && leftHand != null && leftForearm.Find("PlayerShield") == null)
        {
            // 盾绑在前臂外侧（手背那一面），T 字姿势时手背朝上
            Vector3 center = Vector3.Lerp(leftForearm.position, leftHand.position, 0.5f) + up * 0.07f;
            var shield = new GameObject("PlayerShield").transform;
            shield.SetPositionAndRotation(center, Quaternion.LookRotation(forward, up));
            // 有 Blender 做的盾模型就用它，没有就用方块拼一面
            if (!WeaponModelSetup.EquipShield(shield))
            {
                var wood = GetOrCreateMaterial("PlayerShieldFace", new Color(0.45f, 0.12f, 0.1f), 0.3f);
                var iron = GetOrCreateMaterial("PlayerShieldRim", new Color(0.5f, 0.5f, 0.52f), 0.7f);
                AddPart(shield, PrimitiveType.Cube, new Vector3(0f, 0.02f, 0f), new Vector3(0.5f, 0.03f, 0.72f), wood);      // 盾面
                AddPart(shield, PrimitiveType.Cube, new Vector3(0f, 0.025f, 0f), new Vector3(0.54f, 0.025f, 0.76f), iron);   // 包边
                AddPart(shield, PrimitiveType.Sphere, new Vector3(0f, 0.05f, 0f), new Vector3(0.14f, 0.07f, 0.14f), iron);   // 盾中间的凸起
            }
            shield.SetParent(leftForearm, true);
            Undo.RegisterCreatedObjectUndo(shield.gameObject, "Create Player Shield");
        }
    }

    /// <summary>
    /// 扔飞刀时手里拿刀的位置（KnifeGrip）：扔的动作是哪只手挥得快，就放在哪只手上。
    ///   右手扔：刀放在剑握着的位置，扔的时候剑先收起来（不然剑和刀同时拿在手上）
    ///   左手扔：按左手握拳的位置算（和剑的算法一样，左右反过来）
    /// </summary>
    static void SetupKnifeGrip(Animator animator, Transform player, SwingTiming throwSwing, StringBuilder report)
    {
        var combat = player.GetComponent<PlayerCombat>();
        if (combat == null) return;
        bool left = throwSwing.ok && throwSwing.bone == HumanBodyBones.LeftHand;
        Transform hand = animator.GetBoneTransform(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
        if (hand == null) return;

        var old = hand.Find("KnifeGrip");
        if (old != null) Undo.DestroyObjectImmediate(old.gameObject);
        var grip = new GameObject("KnifeGrip").transform;
        Transform sword = animator.GetBoneTransform(HumanBodyBones.RightHand)?.Find("PlayerSword");

        if (!left && sword != null)
        {
            // 和剑握在同一个位置、同一个方向
            grip.SetParent(hand, false);
            grip.localPosition = sword.localPosition;
            grip.localRotation = sword.localRotation;
            grip.localScale = sword.localScale;
        }
        else
        {
            // 模型此时是 T 字姿势（手心朝下）：握拳时刀尖朝大拇指方向
            Vector3 up = player.up;
            Transform finger = animator.GetBoneTransform(left ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal);
            Vector3 fingers = finger != null ? (finger.position - hand.position).normalized : (left ? -player.right : player.right);
            Vector3 blade = (left ? Vector3.Cross(fingers, -up) : Vector3.Cross(-up, fingers)).normalized;
            Vector3 position = (finger != null ? Vector3.Lerp(hand.position, finger.position, 0.6f) : hand.position) - up * 0.03f;
            grip.SetPositionAndRotation(position, Quaternion.LookRotation(blade, up));
            grip.SetParent(hand, true);
        }
        Undo.RegisterCreatedObjectUndo(grip.gameObject, "Create Knife Grip");

        Undo.RecordObject(combat, "Setup Knife Grip");
        combat.knifeGrip = grip;
        // 右手扔：扔的时候把剑收起来
        combat.hideWhileThrowing = !left && sword != null ? new[] { sword } : new Transform[0];
        EditorUtility.SetDirty(combat);
        report.AppendLine($"Throw: {(left ? "left" : "right")} hand{(left ? "" : ", sword hidden while throwing")}");
    }

    /// <summary>
    /// 做一个握在拳头里的小药瓶：瓶身在手心里，瓶口从大拇指那一侧伸出来，
    /// 这样把手举到嘴边时，瓶口正好对着嘴。瓶子会发出橙色的光（类似原素瓶）。
    /// </summary>
    static Transform CreateFlaskInHand(Animator animator, HumanBodyBones handBone, Transform player)
    {
        bool left = handBone == HumanBodyBones.LeftHand;
        Transform hand = animator.GetBoneTransform(handBone);
        Transform finger = animator.GetBoneTransform(left ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal);
        if (hand == null || finger == null) return null;

        Vector3 up = player.up;
        Vector3 fingers = (finger.position - hand.position).normalized;
        // T 字姿势手心朝下：右手的大拇指 = Cross(下, 手指方向)，左手反过来
        Vector3 thumb = Vector3.Cross(-up, fingers).normalized * (left ? -1f : 1f);
        // 拳头中心：手掌和手指根部之间，往手心那面（下方）偏一点
        Vector3 grip = Vector3.Lerp(hand.position, finger.position, 0.55f) - up * 0.04f;

        var flask = new GameObject("PlayerFlask").transform;
        flask.SetPositionAndRotation(grip, Quaternion.LookRotation(fingers, thumb)); // 瓶子的 Y 轴 = 大拇指方向

        var glass = GetOrCreateGlowMaterial("PlayerFlaskLiquid", new Color(1f, 0.45f, 0.08f), 2.5f);
        var cork = GetOrCreateMaterial("PlayerFlaskCork", new Color(0.35f, 0.22f, 0.12f), 0.1f);
        AddPart(flask, PrimitiveType.Sphere, Vector3.zero, new Vector3(0.075f, 0.09f, 0.075f), glass);              // 瓶身
        AddPart(flask, PrimitiveType.Cylinder, new Vector3(0f, 0.07f, 0f), new Vector3(0.028f, 0.03f, 0.028f), glass); // 瓶颈
        AddPart(flask, PrimitiveType.Cylinder, new Vector3(0f, 0.105f, 0f), new Vector3(0.034f, 0.01f, 0.034f), cork);  // 瓶塞

        flask.SetParent(hand, true);
        flask.gameObject.SetActive(false); // 只在喝药时出现
        Undo.RegisterCreatedObjectUndo(flask.gameObject, "Create Flask");
        return flask;
    }

    static Material GetOrCreateGlowMaterial(string name, Color color, float intensity)
    {
        var material = GetOrCreateMaterial(name, color, 0.9f);
        material.EnableKeyword("_EMISSION");
        material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        material.SetColor("_EmissionColor", color * intensity);
        EditorUtility.SetDirty(material);
        return material;
    }

    static void AddPart(Transform parent, PrimitiveType type, Vector3 localPosition, Vector3 localScale, Material material)
    {
        var part = GameObject.CreatePrimitive(type);
        Object.DestroyImmediate(part.GetComponent<Collider>()); // 只是外观，不要碰撞
        part.transform.SetParent(parent, false);
        part.transform.localPosition = localPosition;
        part.transform.localScale = localScale;
        part.GetComponent<Renderer>().sharedMaterial = material;
    }

    static Material GetOrCreateMaterial(string name, Color color, float smoothness)
    {
        EnsureFolder(PlayerMaterialFolder);
        string path = $"{PlayerMaterialFolder}/{name}.mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material != null) return material;
        material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        material.SetColor("_BaseColor", color);
        material.SetFloat("_Smoothness", smoothness);
        AssetDatabase.CreateAsset(material, path);
        return material;
    }

    // ===================== 分析动作 =====================

    internal struct SwingTiming { public bool ok; public float windup, active, recovery; public HumanBodyBones bone; }
    struct DrinkTiming { public bool ok; public float start, mouth, end; public HumanBodyBones hand; }

    const float SampleStep = 1f / 60f;

    /// <summary>把动作一帧一帧摆出来，记录某根骨头相对于胯部的位置</summary>
    static List<Vector3> SampleBone(GameObject modelAsset, AnimationClip clip, HumanBodyBones bone)
    {
        var result = new List<Vector3>();
        var instance = Object.Instantiate(modelAsset);
        instance.hideFlags = HideFlags.HideAndDontSave;
        try
        {
            var animator = instance.GetComponent<Animator>();
            if (animator == null) return result;
            Transform target = animator.GetBoneTransform(bone);
            Transform hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            if (target == null || hips == null) return result;
            for (float t = 0f; t <= clip.length + 0.0001f; t += SampleStep)
            {
                clip.SampleAnimation(instance, t);
                result.Add(instance.transform.InverseTransformVector(target.position - hips.position));
            }
        }
        finally { Object.DestroyImmediate(instance); }
        return result;
    }

    /// <summary>找出手（或者给定的骨头，比如踢腿时的脚）动得最快的那一段，当作出伤害的时间</summary>
    internal static SwingTiming AnalyzeSwing(GameObject modelAsset, AnimationClip clip, params HumanBodyBones[] bones)
        => AnalyzeSwing(modelAsset, clip, 0.1f, 0.85f, bones);

    /// <summary>同上，只在动作的 searchFrom ~ searchTo 这一段里找（占整个动作的比例）</summary>
    internal static SwingTiming AnalyzeSwing(GameObject modelAsset, AnimationClip clip, float searchFrom, float searchTo, params HumanBodyBones[] bones)
    {
        if (bones == null || bones.Length == 0) bones = new[] { HumanBodyBones.RightHand, HumanBodyBones.LeftHand };
        var best = new SwingTiming();
        float bestPeak = 0f;
        foreach (var bone in bones)
        {
            var points = SampleBone(modelAsset, clip, bone);
            int n = points.Count;
            if (n < 10) continue;
            var speed = new float[n];
            for (int i = 1; i < n; i++) speed[i] = (points[i] - points[i - 1]).magnitude / SampleStep;

            int peak = -1;
            int from = Mathf.Max(1, (int)(n * searchFrom)), to = Mathf.Min(n - 1, (int)(n * searchTo));
            for (int i = from; i < to; i++)
                if (peak < 0 || speed[i] > speed[peak]) peak = i;
            if (peak < 0 || speed[peak] <= bestPeak) continue;

            float threshold = speed[peak] * 0.55f;
            int left = peak, right = peak;
            int minLeft = searchFrom > 0.1f ? from : 1, maxRight = searchTo < 0.85f ? to : n - 1; // 指定了范围就不要伸出范围
            while (left > minLeft && speed[left - 1] > threshold) left--;
            while (right < maxRight && speed[right + 1] > threshold) right++;
            float start = (left - 1) * SampleStep;
            float end = right * SampleStep;
            // 出伤害的时间不要太长，以最快的那一刻为中心最多 0.3 秒
            float peakTime = peak * SampleStep;
            start = Mathf.Max(start, peakTime - 0.15f);
            end = Mathf.Min(end, peakTime + 0.15f);

            bestPeak = speed[peak];
            best.ok = true;
            best.bone = bone; // 动得最快的是哪只手（扔飞刀用来判断用哪只手扔）
            best.windup = start;
            best.active = Mathf.Max(0.08f, end - start);
            best.recovery = Mathf.Max(0f, clip.length - end);
        }
        if (bestPeak < 1f) best.ok = false; // 手几乎没动，说明分析失败
        return best;
    }

    /// <summary>找出手举到最高（瓶子到嘴边）的时刻，以及举起、放下的时间</summary>
    static DrinkTiming AnalyzeDrink(GameObject modelAsset, AnimationClip clip)
    {
        var best = new DrinkTiming { hand = HumanBodyBones.LeftHand };
        float bestRange = 0.15f; // 手至少要抬高 15 厘米才算
        foreach (var bone in new[] { HumanBodyBones.RightHand, HumanBodyBones.LeftHand })
        {
            var points = SampleBone(modelAsset, clip, bone);
            if (points.Count < 10) continue;
            float min = points.Min(p => p.y), max = points.Max(p => p.y);
            float range = max - min;
            if (range <= bestRange) continue;

            int mouth = points.FindIndex(p => p.y >= min + range * 0.85f);
            int start = mouth;
            while (start > 0 && points[start - 1].y > min + range * 0.15f) start--;
            int end = mouth;
            while (end < points.Count - 1 && points[end + 1].y > min + range * 0.15f) end++;

            float startTime = Mathf.Max(0f, start * SampleStep - 0.1f);
            float mouthTime = mouth * SampleStep;
            float endTime = Mathf.Min(clip.length, end * SampleStep + 0.1f);
            // 手举着不放的时间太长的话截短，放下的动作交给淡出
            if (endTime - mouthTime > 1.2f) endTime = mouthTime + 0.6f;

            bestRange = range;
            best = new DrinkTiming { ok = true, start = startTime, mouth = mouthTime, end = endTime, hand = bone };
        }
        return best;
    }

    static void ApplyTiming(AttackData attack, string state, SwingTiming swing, float speed, float clipLength, StringBuilder report)
    {
        attack.animState = state;
        if (swing.ok)
        {
            attack.windup = swing.windup / speed;
            attack.active = swing.active / speed;
            // 动作最后一段只是慢慢收回到站姿，不必全部等完
            attack.recovery = Mathf.Max(0.25f, swing.recovery * 0.6f) / speed;
        }
        else
        {
            float total = clipLength / speed;
            attack.windup = total * 0.35f;
            attack.active = total * 0.15f;
            attack.recovery = total * 0.3f;
        }
        report.AppendLine($"{state}: windup {attack.windup:0.00}s, active {attack.active:0.00}s, recovery {attack.recovery:0.00}s"
            + (swing.ok ? "" : " (analysis failed, using defaults)"));
    }

    // ===================== 动画状态机 =====================

    static AvatarMask CreateUpperBodyMask()
    {
        AssetDatabase.DeleteAsset(MaskPath);
        var mask = new AvatarMask();
        for (int i = 0; i < (int)AvatarMaskBodyPart.LastBodyPart; i++)
            mask.SetHumanoidBodyPartActive((AvatarMaskBodyPart)i, false);
        foreach (var part in new[] { AvatarMaskBodyPart.Body, AvatarMaskBodyPart.Head,
                                     AvatarMaskBodyPart.LeftArm, AvatarMaskBodyPart.RightArm,
                                     AvatarMaskBodyPart.LeftFingers, AvatarMaskBodyPart.RightFingers,
                                     AvatarMaskBodyPart.LeftHandIK, AvatarMaskBodyPart.RightHandIK })
            mask.SetHumanoidBodyPartActive(part, true);
        AssetDatabase.CreateAsset(mask, MaskPath);
        return mask;
    }

    /// <summary>爬起动作的播放速度：太长的话加快到大约 GetUpTargetDuration 秒</summary>
    static float GetUpSpeed(AnimationClip clip) => Mathf.Clamp(clip.length / GetUpTargetDuration, 1f, 2.2f);

    /// <summary>
    /// 按头的高度剪摔倒、爬起的动作：
    /// 摔倒 = 从开头到头落到地上（再多留 0.3 秒让身体弹一下）；
    /// 爬起 = 从头开始抬起来（往前留 0.2 秒）到头升到最高。
    /// </summary>
    static void TrimKnockdownClips(Dictionary<string, Clip> byKey, GameObject modelAsset, Avatar avatar, StringBuilder report)
    {
        // 动作文件和别的动作共用（没下载，借用死亡 / 站起的动作）就不剪，不然会把那个动作也剪掉
        bool Own(Clip c) => byKey.Values.Count(o => o.file == c.file) == 1;
        var fall = byKey["Knockdown"];
        var h = SampleHeight(modelAsset, fall.asset, HumanBodyBones.Head);
        if (Own(fall) && h.Count > 10)
        {
            float stand = h[0], low = h.Min();
            int land = h.FindIndex(y => y <= low + (stand - low) * 0.1f);
            float end = Mathf.Min(fall.asset.length, land * SampleStep + 0.3f);
            float fps = fall.asset.frameRate;
            var trimmed = ImportClip($"{AnimFolder}/{fall.file}.fbx", "Knockdown", false, avatar, 0, Mathf.CeilToInt(end * fps));
            if (trimmed != null) fall.asset = trimmed;
        }

        var up = byKey["GetUp"];
        h = SampleHeight(modelAsset, up.asset, HumanBodyBones.Head);
        if (Own(up) && h.Count > 10)
        {
            float low = h.Min(), high = h.Max();
            int rise = h.FindIndex(y => y > low + (high - low) * 0.08f);
            int top = h.FindIndex(y => y >= high - (high - low) * 0.03f);
            if (rise >= 0 && top > rise)
            {
                float start = Mathf.Max(0f, rise * SampleStep - 0.2f);
                float end = Mathf.Min(up.asset.length, top * SampleStep + 0.15f);
                float fps = up.asset.frameRate;
                var trimmed = ImportClip($"{AnimFolder}/{up.file}.fbx", "GetUp", false, avatar,
                    Mathf.FloorToInt(start * fps), Mathf.CeilToInt(end * fps));
                if (trimmed != null) up.asset = trimmed;
            }
        }
        report.AppendLine($"Knockdown: {fall.file} ({fall.asset.length:0.00}s), get up: {up.file} ({up.asset.length:0.00}s)");
    }

    /// <summary>某根骨头离地多高（每 SampleStep 秒一个）</summary>
    static List<float> SampleHeight(GameObject modelAsset, AnimationClip clip, HumanBodyBones bone)
    {
        var result = new List<float>();
        var instance = Object.Instantiate(modelAsset);
        instance.hideFlags = HideFlags.HideAndDontSave;
        try
        {
            var animator = instance.GetComponent<Animator>();
            Transform target = animator != null ? animator.GetBoneTransform(bone) : null;
            if (target == null) return result;
            for (float t = 0f; t <= clip.length + 0.0001f; t += SampleStep)
            {
                clip.SampleAnimation(instance, t);
                result.Add(instance.transform.InverseTransformPoint(target.position).y);
            }
        }
        finally { Object.DestroyImmediate(instance); }
        return result;
    }

    static AnimatorController CreateController(Dictionary<string, Clip> clips, AvatarMask mask, float rollSpeed, float drinkSpeed)
    {
        AssetDatabase.DeleteAsset(ControllerPath); // 每次都重新生成，保证和代码一致
        var controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
        controller.AddParameter("MoveX", AnimatorControllerParameterType.Float);
        controller.AddParameter("MoveZ", AnimatorControllerParameterType.Float);
        controller.AddParameter("LocoSpeed", AnimatorControllerParameterType.Float);
        controller.AddParameter("ClimbSpeed", AnimatorControllerParameterType.Float); // 爬梯子：1 = 往上，-1 = 往下，0 = 停
        var parameters = controller.parameters;
        parameters[2].defaultFloat = 1f;
        controller.parameters = parameters;

        // 基础层：移动混合树 + 各种动作
        var root = controller.layers[0].stateMachine;
        var locomotion = controller.CreateBlendTreeInController("Locomotion", out BlendTree tree, 0);
        tree.blendType = BlendTreeType.FreeformDirectional2D;
        tree.blendParameter = "MoveX";
        tree.blendParameterY = "MoveZ";
        foreach (var key in LocomotionKeys)
            tree.AddChild(clips[key].asset, clips[key].velocity);
        locomotion.speedParameter = "LocoSpeed";
        locomotion.speedParameterActive = true;
        root.defaultState = locomotion;

        AddState(root, "Light1", clips["Light1"].asset, LightAttackSpeed);
        AddState(root, "Light2", clips["Light2"].asset, LightAttackSpeed);
        AddState(root, "Light3", clips["Light3"].asset, LightAttackSpeed);
        AddState(root, "Heavy", clips["Heavy"].asset, HeavyAttackSpeed);
        AddState(root, "JumpAttack", clips["JumpAttack"].asset, JumpAttackSpeed);
        AddState(root, "LightBonfire", clips["LightBonfire"].asset, 1f);
        AddState(root, "StandUp", clips["StandUp"].asset, 1f);
        var sitDown = AddState(root, "SitDown", clips["SitDown"].asset, 1f);
        var sitIdle = AddState(root, "SitIdle", clips["SitIdle"].asset, 1f);
        var settle = sitDown.AddTransition(sitIdle); // 坐下的动作播完，接着一直坐着
        settle.hasExitTime = true;
        settle.exitTime = 0.9f;
        settle.duration = 0.2f;
        AddState(root, "Backstab", clips["Backstab"].asset, BackstabSpeed);
        AddState(root, "Kick", clips["Kick"].asset, KickSpeed);
        AddState(root, "Throw", clips["Throw"].asset, ThrowSpeed);
        AddState(root, "Roll", clips["Roll"].asset, rollSpeed);
        AddState(root, "Hit", clips["Hit"].asset, HitSpeed);
        AddState(root, "HitHeavy", clips["HitHeavy"].asset, HeavyHitSpeed(clips["HitHeavy"], clips["Hit"]));
        AddState(root, "Death", clips["Death"].asset, 1f);
        AddState(root, "Knockdown", clips["Knockdown"].asset, KnockdownSpeed);
        AddState(root, "GetUp", clips["GetUp"].asset, GetUpSpeed(clips["GetUp"].asset));
        var climb = AddState(root, "ClimbLadder", clips["ClimbLadder"].asset, 1f);
        if (clips["ClimbLadder"].file != clips["Idle"].file)
        {
            climb.speedParameter = "ClimbSpeed"; // 爬得快动作就快，往下爬就倒着播，停住就不动
            climb.speedParameterActive = true;
        }
        var climbTop = clips["ClimbToTop"];
        bool realTop = climbTop.file != clips["ClimbLadder"].file && climbTop.file != clips["Idle"].file;
        // 翻上平台的动作加快到大约 Ladder.DefaultClimbOverTime 秒播完
        AddState(root, "ClimbToTop", climbTop.asset, realTop ? ClimbTopSpeed(climbTop.asset) : 1f);

        // 上半身层：喝药时腿照常走路
        controller.AddLayer("UpperBody");
        var layers = controller.layers;
        layers[1].defaultWeight = 1f;
        layers[1].avatarMask = mask;
        controller.layers = layers;
        var upper = controller.layers[1].stateMachine;
        var empty = upper.AddState("Empty");
        upper.defaultState = empty;
        AddState(upper, "Drink", clips["Drink"].asset, drinkSpeed);
        var blockIdle = AddState(upper, "BlockIdle", clips["BlockIdle"].asset, 1f);
        var blockHit = AddState(upper, "BlockHit", clips["BlockHit"].asset, 1.3f);
        // 盾被打中的动作播完，自动回到举盾姿势
        var back = blockHit.AddTransition(blockIdle);
        back.hasExitTime = true;
        back.exitTime = 0.8f;
        back.duration = 0.15f;

        EditorUtility.SetDirty(controller);
        return controller;
    }

    internal static AnimatorState AddState(AnimatorStateMachine machine, string name, Motion motion, float speed)
    {
        var state = machine.AddState(name);
        state.motion = motion;
        state.speed = speed;
        return state;
    }
}
