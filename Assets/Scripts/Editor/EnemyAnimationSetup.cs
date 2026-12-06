using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// 菜单 Tools → Soul-like → Setup Enemy Animation：
/// 1. 把敌人模型（默认用 Dungeon Skeletons Demo 的骷髅）设成人形骨骼，手臂摆成 T 字，这样主角的 Mixamo 动作也能套上去
/// 2. 生成敌人的动画状态机 Assets/Animations/EnemyAnimator.controller
///    （骷髅自带的待机、走路、攻击 + 主角的跑步、侧移、攻击、受击、死亡）
/// 3. 分析每个攻击动作，让敌人的伤害判定对准刀挥得最快的那一刻
/// 4. 把场景里所有敌人的方块身体换成骷髅
/// 可以重复点击。想换成自己的敌人模型：放进 Assets/Models/Enemies 再点一次。
/// 需要先运行过 Setup Player Animation（要用到主角已经导入好的动作）。
/// </summary>
public static class EnemyAnimationSetup
{
    const string ControllerPath = "Assets/Animations/EnemyAnimator.controller";
    const string CustomModelFolder = "Assets/Models/Enemies";
    const string DefaultModelPath = "Assets/DungeonCharacters/Skeletons_demo/models/DungeonSkeleton_demo.FBX";

    const float HeadHeight = 1.55f;  // 模型缩放到头顶大约这么高（和主角差不多）
    const float HitSpeed = 1.2f;
    const float BigEnemyAttackSpeed = 0.8f; // 大块头出招慢一点
    const float KnockdownSpeed = 1.3f;      // 被背刺倒下（用倒地动作时）
    const float GetUpSpeed = 1.6f;          // 爬起来
    const float LieTime = 0.6f;             // 倒下后在地上躺多久
    const float MaxLeapRecovery = 0.5f;     // 跳劈落地后最多收招多久（秒）

    // 攻击动作：状态名 → 播放速度
    static readonly Dictionary<string, float> AttackSpeeds = new Dictionary<string, float>
    {
        { "OwnAttack", 1.0f },  // 模型自带的攻击
        { "Slash1", 1.1f },     // 主角的轻攻击 1
        { "Slash2", 1.1f },     // 主角的轻攻击 2
        { "Heavy", 1.0f },      // 主角的重攻击
        { "Slash3", 1.0f },     // 主角的轻攻击 3（连招最后一下）
        { "Leap", 1.5f },       // 主角的跳劈（飞扑）：原动作起跳前准备太久，加快
        { "Kick", 1.1f },       // 踢腿
        // 下面是只给敌人用的动作（主角没用的 Mixamo 动作），剑士、盾兵的新招式
        { "SlashB", 1.1f },     // sword and shield slash (2)
        { "SlashD", 1.1f },     // sword and shield slash (4)
        { "SlashE", 1.1f },     // sword and shield slash (5)
        { "AttackB", 1.0f },    // sword and shield attack (2)
        { "ShieldBash", 1.3f }, // sword and shield block：把盾往前一推，当盾击用
    };

    /// <summary>只给敌人用的攻击动作：状态名 → Mixamo 文件名（文件不在就跳过这个动作）</summary>
    static readonly (string state, string file)[] EnemyOnlyAttacks =
    {
        ("SlashB", "sword and shield slash (2)"),
        ("SlashD", "sword and shield slash (4)"),
        ("SlashE", "sword and shield slash (5)"),
        ("AttackB", "sword and shield attack (2)"),
        ("ShieldBash", "sword and shield block"),
    };

    const string GuardMaskPath = "Assets/Animations/EnemyUpperBody.mask";

    static readonly string[] MixamoLocomotion = { "WalkB", "RunF", "RunB", "StrafeWalkA", "StrafeWalkB", "StrafeRunA", "StrafeRunB" };

    [MenuItem("Tools/Soul-like/Setup Enemy Animation")]
    static void Setup()
    {
        var report = new StringBuilder("<b>Setup Enemy Animation</b>\n");

        // ---------- 1. 敌人模型 ----------
        string modelPath = FindModelPath();
        if (modelPath == null)
        {
            EditorUtility.DisplayDialog("Setup Enemy Animation",
                "找不到敌人模型。\n请导入 Dungeon Skeletons Demo，或者把人形角色的 fbx 放进 " + CustomModelFolder + "。", "OK");
            return;
        }
        var importer = (ModelImporter)AssetImporter.GetAtPath(modelPath);
        if (importer.animationType != ModelImporterAnimationType.Human
            || importer.avatarSetup != ModelImporterAvatarSetup.CreateFromThisModel
            || importer.importAnimation)
        {
            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.importAnimation = false;
            importer.SaveAndReimport();
        }
        EnforceTPose(importer, modelPath, report);

        var avatar = AssetDatabase.LoadAllAssetsAtPath(modelPath).OfType<Avatar>().FirstOrDefault();
        var modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
        if (avatar == null || !avatar.isValid || !avatar.isHuman || modelAsset == null)
        {
            EditorUtility.DisplayDialog("Setup Enemy Animation",
                "敌人模型没能识别成人形骨骼（Humanoid）：\n" + modelPath + "\n\n点这个模型，在 Inspector 的 Rig 页看看报了什么错。", "OK");
            return;
        }
        report.AppendLine("Model: " + modelPath);

        // ---------- 2. 动画 ----------
        var shared = new Dictionary<string, AnimationClip>();
        var missing = new List<string>();
        foreach (var key in new[] { "Idle", "WalkF" }.Concat(MixamoLocomotion).Concat(new[] { "Light1", "Light2", "Light3", "Heavy", "JumpAttack", "Kick", "Hit", "Death", "BlockIdle", "BlockHit" }))
        {
            shared[key] = PlayerAnimationSetup.LoadPlayerClip(key);
            if (shared[key] == null) missing.Add(key);
        }
        if (missing.Count > 0)
        {
            EditorUtility.DisplayDialog("Setup Enemy Animation",
                "主角的动作还没导入（缺少：" + string.Join(", ", missing) + "）。\n请先运行 Tools → Soul-like → Setup Player Animation。", "OK");
            return;
        }

        // 模型自带的动作（骷髅包里有待机、走路、攻击）
        var folders = OwnAnimationFolders(modelPath);
        AnimationClip ownIdle = ImportOwnClip(folders, modelPath, "idle", "OwnIdle", true, avatar);
        AnimationClip ownWalk = ImportOwnClip(folders, modelPath, "walk", "OwnWalk", true, avatar);
        AnimationClip ownAttack = ImportOwnClip(folders, modelPath, "attack", "OwnAttack", false, avatar);
        report.AppendLine($"Own clips: idle={(ownIdle != null)}, walk={(ownWalk != null)}, attack={(ownAttack != null)}");

        // 移动混合树：(动画, 速度)
        var locomotion = new List<(AnimationClip clip, Vector2 velocity)>();
        locomotion.Add((ownIdle != null ? ownIdle : shared["Idle"], Vector2.zero));
        Vector3 ownWalkSpeed = ownWalk != null ? ownWalk.averageSpeed : Vector3.zero;
        if (ownWalk != null && ownWalkSpeed.z > 0.3f)
            locomotion.Add((ownWalk, new Vector2(ownWalkSpeed.x, ownWalkSpeed.z)));
        else
            locomotion.Add((shared["WalkF"], Velocity("WalkF", shared["WalkF"])));
        foreach (var key in MixamoLocomotion)
            locomotion.Add((shared[key], Velocity(key, shared[key])));
        float walkAnimSpeed = Mathf.Max(0.5f, locomotion[1].velocity.magnitude);
        float runAnimSpeed = Mathf.Max(1f, Velocity("RunF", shared["RunF"]).magnitude);

        // ---------- 3. 攻击动作分析 ----------
        var attackClips = new Dictionary<string, AnimationClip>
        {
            { "Slash1", shared["Light1"] },
            { "Slash2", shared["Light2"] },
            { "Heavy", shared["Heavy"] },
            { "Slash3", shared["Light3"] },
            { "Leap", shared["JumpAttack"] },
            { "Kick", shared["Kick"] },
        };
        if (ownAttack != null) attackClips["OwnAttack"] = ownAttack;

        // 只给敌人用的动作：用主角的骨骼导入（和主角的动作一样能套到骷髅身上）
        var playerAvatar = PlayerAnimationSetup.LoadPlayerAvatar();
        var enemyOnly = new List<string>();
        foreach (var (state, file) in EnemyOnlyAttacks)
        {
            string path = $"{PlayerAnimationSetup.AnimFolder}/{file}.fbx";
            if (playerAvatar == null || AssetImporter.GetAtPath(path) == null) continue;
            var clip = PlayerAnimationSetup.ImportClip(path, state, false, playerAvatar, -1, -1);
            if (clip == null) continue;
            attackClips[state] = clip;
            enemyOnly.Add(state);
        }
        report.AppendLine("Enemy-only attacks: " + (enemyOnly.Count > 0 ? string.Join(", ", enemyOnly) : "none"));

        var swings = new Dictionary<string, PlayerAnimationSetup.SwingTiming>();
        foreach (var pair in attackClips)
            swings[pair.Key] = pair.Key == "Kick"
                ? PlayerAnimationSetup.AnalyzeSwing(modelAsset, pair.Value, HumanBodyBones.RightFoot, HumanBodyBones.LeftFoot) // 踢腿看脚
                : pair.Key == "ShieldBash"
                ? PlayerAnimationSetup.AnalyzeSwing(modelAsset, pair.Value, HumanBodyBones.LeftHand, HumanBodyBones.LeftLowerArm) // 盾击看拿盾的左手
                : PlayerAnimationSetup.AnalyzeSwing(modelAsset, pair.Value);

        // ---------- 被背刺倒地 / 爬起 ----------
        // 有自己下载的 Mixamo 动作就用（文件名带 knocked down / getting up），没有就用死亡动作：正放 = 倒下，倒放 = 爬起
        AnimationClip knockdown = ImportMixamoClip("Knockdown", avatar, "knocked down", "knockdown", "knocked out");
        AnimationClip getUp = ImportMixamoClip("GetUp", avatar, "getting up", "get up", "stand up");
        bool getUpReversed = getUp == null;
        if (knockdown == null) knockdown = shared["Death"];
        if (getUp == null) getUp = shared["Death"];
        report.AppendLine($"Knockdown: {knockdown.name}, GetUp: {getUp.name}{(getUpReversed ? " (reversed)" : "")}");

        // ---------- 4. 动画状态机 ----------
        var controller = CreateController(locomotion, attackClips, shared["Hit"], shared["Death"], knockdown, getUp, getUpReversed,
                                          shared["BlockIdle"], shared["BlockHit"]);
        report.AppendLine("Controller: " + ControllerPath);

        // ---------- 5. 场景里的敌人 ----------
        float modelScale = MeasureModelScale(modelAsset);
        report.AppendLine($"Model scale: {modelScale:0.000}");
        float deathLength = shared["Death"].length;
        float getUpTime = getUp.length / GetUpSpeed;
        // 倒地动作跳过前面站着的部分，从身体开始往下倒的地方播（被打飞时边飞边倒）
        float knockdownStart = FindFallStart(knockdown);
        report.AppendLine($"Knockdown starts at {knockdownStart:0.00} of the clip");
        float knockdownTime = knockdown.length * (1f - knockdownStart) / KnockdownSpeed + LieTime + getUpTime;

        var enemies = Object.FindObjectsByType<EnemyAI>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Where(e => !EditorUtility.IsPersistent(e)).ToArray();
        if (enemies.Length == 0)
        {
            EditorUtility.DisplayDialog("Setup Enemy Animation", "场景里没有敌人（EnemyAI）。\n请先运行 Tools → Soul-like → Setup Test Scene。", "OK");
            return;
        }

        foreach (var ai in enemies)
        {
            Undo.RecordObject(ai, "Setup Knockdown Timing");
            ai.knockdownTime = knockdownTime;
            ai.getUpTime = getUpTime;
            SetupEnemy(ai, modelAsset, avatar, controller, modelScale, walkAnimSpeed, runAnimSpeed, deathLength,
                       ownAttack != null, swings, attackClips, report);
            var enemyAnimator = ai.GetComponent<EnemyAnimator>();
            if (enemyAnimator != null) enemyAnimator.knockdownStartTime = knockdownStart;
            ArcherSetup.Setup(ai, report); // 弓箭手：IK、弓的材质、去掉手里的剑
            ShieldmanSetup.Setup(ai, report); // 盾兵：左前臂装上盾
            EditorSceneManager.MarkSceneDirty(ai.gameObject.scene);
        }

        AssetDatabase.SaveAssets();
        Debug.Log(report.ToString());
        EditorUtility.DisplayDialog("Setup Enemy Animation",
            $"完成！{enemies.Length} 个敌人换成了骷髅。\n\n记得按 Ctrl+S 保存场景，然后按 Play 试试看。\n" +
            "（原来的方块身体和方块剑隐藏了，没删）", "OK");
    }

    // ===================== 模型 =====================

    static string FindModelPath()
    {
        if (AssetDatabase.IsValidFolder(CustomModelFolder))
        {
            foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { CustomModelFolder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                // 文件夹里可能还有单独的动作文件，名字带 idle / walk / attack 的不当成模型
                string name = Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
                if (path.EndsWith(".fbx", System.StringComparison.OrdinalIgnoreCase)
                    && !name.Contains("idle") && !name.Contains("walk") && !name.Contains("attack"))
                    return path;
            }
        }
        return AssetImporter.GetAtPath(DefaultModelPath) != null ? DefaultModelPath : null;
    }

    /// <summary>
    /// 人形骨骼要求模型是 T 字姿势（两臂平举），骷髅的绑定姿势是手臂下垂。
    /// 这里把手臂在“骨骼定义”里抬平（只改定义，不改模型），别的模型的动作套上去手臂才不会穿进身体。
    /// （相当于 Inspector 里 Rig → Configure → Pose → Enforce T-Pose）
    /// </summary>
    static void EnforceTPose(ModelImporter importer, string path, StringBuilder report)
    {
        HumanDescription description = importer.humanDescription;
        if (description.human == null || description.human.Length == 0 || description.skeleton == null) return;

        string BoneName(string humanName)
        {
            foreach (var h in description.human)
                if (h.humanName == humanName) return h.boneName;
            return null;
        }

        var instance = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(path));
        instance.hideFlags = HideFlags.HideAndDontSave;
        try
        {
            var all = instance.GetComponentsInChildren<Transform>(true);
            Transform Find(string name) => name == null ? null : all.FirstOrDefault(t => t != instance.transform && t.name == name);

            // 先摆成骨骼定义里现在记录的姿势（重复运行时就是上次抬好的 T 字）
            foreach (var bone in description.skeleton)
            {
                var t = Find(bone.name);
                if (t == null) continue;
                t.localPosition = bone.position;
                t.localRotation = bone.rotation;
            }

            Transform lu = Find(BoneName("LeftUpperArm")), ll = Find(BoneName("LeftLowerArm")), lh = Find(BoneName("LeftHand"));
            Transform ru = Find(BoneName("RightUpperArm")), rl = Find(BoneName("RightLowerArm")), rh = Find(BoneName("RightHand"));
            if (lu == null || ll == null || lh == null || ru == null || rl == null || rh == null) return;

            Vector3 right = ru.position - lu.position;
            right.y = 0f;
            if (right.sqrMagnitude < 1e-6f) return;
            right.Normalize();

            bool changed = false;
            changed |= PointBone(lu, ll, -right);
            changed |= PointBone(ll, lh, -right);
            changed |= PointBone(ru, rl, right);
            changed |= PointBone(rl, rh, right);
            if (!changed) return;

            var skeleton = description.skeleton;
            for (int i = 0; i < skeleton.Length; i++)
            {
                var t = Find(skeleton[i].name);
                if (t != null) skeleton[i].rotation = t.localRotation;
            }
            description.skeleton = skeleton;
            importer.humanDescription = description;
            importer.SaveAndReimport();
            report.AppendLine("T-pose: arms raised in the avatar definition");
        }
        finally { Object.DestroyImmediate(instance); }
    }

    /// <summary>转动 bone，让它指向 child 的方向变成 direction。已经差不多对齐就不动。</summary>
    static bool PointBone(Transform bone, Transform child, Vector3 direction)
    {
        Vector3 current = child.position - bone.position;
        if (current.sqrMagnitude < 1e-8f || Vector3.Angle(current, direction) < 3f) return false;
        bone.rotation = Quaternion.FromToRotation(current.normalized, direction) * bone.rotation;
        return true;
    }

    /// <summary>量一下模型头顶多高，算出缩放到和主角差不多高要乘多少</summary>
    static float MeasureModelScale(GameObject modelAsset)
    {
        var instance = Object.Instantiate(modelAsset);
        instance.hideFlags = HideFlags.HideAndDontSave;
        try
        {
            var animator = instance.GetComponent<Animator>();
            Transform head = animator != null ? animator.GetBoneTransform(HumanBodyBones.Head) : null;
            float height = head != null ? head.position.y - instance.transform.position.y : 0f;
            if (height < 0.01f)
            {
                var renderers = instance.GetComponentsInChildren<Renderer>();
                if (renderers.Length > 0) height = renderers.Max(r => r.bounds.max.y) * 0.9f;
            }
            return height > 0.01f ? HeadHeight / height : 1f;
        }
        finally { Object.DestroyImmediate(instance); }
    }

    // ===================== 动画 =====================

    /// <summary>模型自带动作可能放的文件夹：模型旁边、旁边的 animation 文件夹</summary>
    static List<string> OwnAnimationFolders(string modelPath)
    {
        string modelFolder = Path.GetDirectoryName(modelPath).Replace('\\', '/');
        string parent = Path.GetDirectoryName(modelFolder).Replace('\\', '/');
        var candidates = new[] { modelFolder, modelFolder + "/Animations", parent + "/animation", parent + "/Animations", parent + "/animations" };
        return candidates.Where(AssetDatabase.IsValidFolder).Distinct().ToList();
    }

    static AnimationClip ImportOwnClip(List<string> folders, string modelPath, string word, string clipName, bool loop, Avatar avatar)
    {
        foreach (var folder in folders)
        {
            foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { folder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (path == modelPath || !path.EndsWith(".fbx", System.StringComparison.OrdinalIgnoreCase)) continue;
                if (!Path.GetFileNameWithoutExtension(path).ToLowerInvariant().Contains(word)) continue;
                var clip = PlayerAnimationSetup.ImportClip(path, clipName, loop, avatar, -1, -1);
                if (clip != null) return clip;
            }
        }
        return null;
    }

    /// <summary>移动动画的速度：优先用 Unity 测出来的，测不出来就用主角动画表里写的</summary>
    static Vector2 Velocity(string key, AnimationClip clip)
    {
        Vector3 v = clip.averageSpeed;
        var measured = new Vector2(v.x, v.z);
        return measured.magnitude > 0.2f ? measured : PlayerAnimationSetup.DefaultVelocity(key);
    }

    /// <summary>从 Mixamo 文件夹里找名字带某些词的动作文件，导入成敌人用的动画；找不到返回 null</summary>
    static AnimationClip ImportMixamoClip(string clipName, Avatar avatar, params string[] words)
    {
        string file = PlayerAnimationSetup.FindFileContaining(words);
        if (file == null) return null;
        return PlayerAnimationSetup.ImportClip($"{PlayerAnimationSetup.AnimFolder}/{file}.fbx", clipName, false, avatar, -1, -1);
    }

    static AnimatorController CreateController(List<(AnimationClip clip, Vector2 velocity)> locomotion,
        Dictionary<string, AnimationClip> attacks, AnimationClip hit, AnimationClip death,
        AnimationClip knockdown, AnimationClip getUp, bool getUpReversed, AnimationClip blockIdle, AnimationClip blockHit)
    {
        AssetDatabase.DeleteAsset(ControllerPath); // 每次都重新生成，保证和代码一致
        var controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
        controller.AddParameter("MoveX", AnimatorControllerParameterType.Float);
        controller.AddParameter("MoveZ", AnimatorControllerParameterType.Float);
        controller.AddParameter("LocoSpeed", AnimatorControllerParameterType.Float);
        controller.AddParameter("ActionSpeed", AnimatorControllerParameterType.Float);
        controller.AddParameter("GetUpReversed", AnimatorControllerParameterType.Float);
        var parameters = controller.parameters;
        parameters[2].defaultFloat = 1f;
        parameters[3].defaultFloat = 1f;
        parameters[4].defaultFloat = getUpReversed ? 1f : 0f; // EnemyAnimator 看这个决定从头还是从尾播
        controller.parameters = parameters;

        // 打开 IK：弓箭手的拉弓姿势是用 IK 摆的（ArcherIK），对别的敌人没有影响
        var layers = controller.layers;
        layers[0].iKPass = true;
        controller.layers = layers;

        var root = controller.layers[0].stateMachine;
        var move = controller.CreateBlendTreeInController("Locomotion", out BlendTree tree, 0);
        tree.blendType = BlendTreeType.FreeformDirectional2D;
        tree.blendParameter = "MoveX";
        tree.blendParameterY = "MoveZ";
        foreach (var (clip, velocity) in locomotion)
            tree.AddChild(clip, velocity);
        move.speedParameter = "LocoSpeed";
        move.speedParameterActive = true;
        root.defaultState = move;

        foreach (var pair in attacks)
        {
            // 每个敌人可以设自己的攻击速度倍率（ActionSpeed），大块头出招慢一点
            var state = PlayerAnimationSetup.AddState(root, pair.Key, pair.Value, AttackSpeeds[pair.Key]);
            state.speedParameter = "ActionSpeed";
            state.speedParameterActive = true;
        }
        PlayerAnimationSetup.AddState(root, "Hit", hit, HitSpeed);
        PlayerAnimationSetup.AddState(root, "Death", death, 1f);
        PlayerAnimationSetup.AddState(root, "Knockdown", knockdown, KnockdownSpeed);
        PlayerAnimationSetup.AddState(root, "GetUp", getUp, getUpReversed ? -GetUpSpeed : GetUpSpeed); // 负数 = 倒着播

        // 上半身举盾层（盾兵用）：权重平时是 0，举盾时 EnemyAnimator 把它调到 1，腿照常走路
        controller.AddLayer("Guard");
        var all = controller.layers;
        all[1].defaultWeight = 0f;
        all[1].avatarMask = CreateGuardMask();
        controller.layers = all;
        var guard = controller.layers[1].stateMachine;
        var guardIdle = PlayerAnimationSetup.AddState(guard, "BlockIdle", blockIdle, 1f);
        guard.defaultState = guardIdle;
        var guardHit = PlayerAnimationSetup.AddState(guard, "BlockHit", blockHit, 1.4f);
        var back = guardHit.AddTransition(guardIdle); // 盾被砍中的动作播完，回到举盾
        back.hasExitTime = true;
        back.exitTime = 0.75f;
        back.duration = 0.15f;

        EditorUtility.SetDirty(controller);
        return controller;
    }

    /// <summary>上半身（身体、头、两只手臂）的遮罩，举盾层只影响这些部位</summary>
    static AvatarMask CreateGuardMask()
    {
        AssetDatabase.DeleteAsset(GuardMaskPath);
        var mask = new AvatarMask();
        for (int i = 0; i < (int)AvatarMaskBodyPart.LastBodyPart; i++)
            mask.SetHumanoidBodyPartActive((AvatarMaskBodyPart)i, false);
        foreach (var part in new[] { AvatarMaskBodyPart.Body, AvatarMaskBodyPart.Head,
                                     AvatarMaskBodyPart.LeftArm, AvatarMaskBodyPart.RightArm,
                                     AvatarMaskBodyPart.LeftFingers, AvatarMaskBodyPart.RightFingers })
            mask.SetHumanoidBodyPartActive(part, true);
        AssetDatabase.CreateAsset(mask, GuardMaskPath);
        return mask;
    }

    /// <summary>
    /// 找出倒地动作里身体开始往下倒的时间（0~1）。
    /// 看人形动画的重心高度（RootT.y）：掉下去 15% 的地方，再往前留 0.2 秒让身体先往后仰
    /// </summary>
    static float FindFallStart(AnimationClip clip)
    {
        const float fallback = 0.38f;
        if (clip == null || clip.length <= 0f) return 0f;
        AnimationCurve curve = null;
        foreach (var binding in AnimationUtility.GetCurveBindings(clip))
        {
            if (binding.propertyName != "RootT.y") continue;
            curve = AnimationUtility.GetEditorCurve(clip, binding);
            break;
        }
        if (curve == null) return fallback;

        const int steps = 120;
        float start = curve.Evaluate(0f), low = start;
        for (int i = 0; i <= steps; i++) low = Mathf.Min(low, curve.Evaluate(clip.length * i / steps));
        float drop = start - low;
        if (drop <= 0.0001f) return 0f;
        float threshold = start - drop * 0.15f;
        for (int i = 0; i <= steps; i++)
        {
            float t = clip.length * i / steps;
            if (curve.Evaluate(t) < threshold) return Mathf.Clamp((t - 0.2f) / clip.length, 0f, 0.9f);
        }
        return 0f;
    }

    // ===================== 场景里的敌人 =====================

    static void SetupEnemy(EnemyAI ai, GameObject modelAsset, Avatar avatar, AnimatorController controller, float modelScale,
        float walkAnimSpeed, float runAnimSpeed, float deathLength, bool hasOwnAttack,
        Dictionary<string, PlayerAnimationSetup.SwingTiming> swings, Dictionary<string, AnimationClip> attackClips, StringBuilder report)
    {
        Transform root = ai.transform;
        bool big = root.lossyScale.y > 1.15f;

        // 原来的方块身体和方块剑先隐藏（没有删除，想换回来可以在 Hierarchy 里勾回来）
        var oldBody = root.Find("Body");
        if (oldBody != null && oldBody.gameObject.activeSelf)
        {
            Undo.RecordObject(oldBody.gameObject, "Hide Old Enemy Body");
            oldBody.gameObject.SetActive(false);
        }
        Undo.RecordObject(ai, "Setup Enemy Animation");
        if (ai.weaponPivot != null)
        {
            Undo.RecordObject(ai.weaponPivot.gameObject, "Hide Old Enemy Sword");
            ai.weaponPivot.gameObject.SetActive(false); // 骷髅模型自己拿着剑
            ai.weaponPivot = null;
        }
        ai.weaponRenderer = null; // 不再用剑变橙色预警，看动作的起手来判断

        // 模型
        Transform model = root.Find("Model");
        if (model == null)
        {
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset, root);
            instance.name = "Model";
            Undo.RegisterCreatedObjectUndo(instance, "Create Enemy Model");
            model = instance.transform;
        }
        Undo.RecordObject(model, "Place Enemy Model");
        model.localPosition = Vector3.zero;
        model.localRotation = Quaternion.identity; // 人形动画会自动让身体朝向 Model 的前方
        model.localScale = Vector3.one * modelScale;

        var animator = model.GetComponent<Animator>();
        if (animator == null) animator = Undo.AddComponent<Animator>(model.gameObject);
        Undo.RecordObject(animator, "Setup Enemy Animator");
        animator.runtimeAnimatorController = controller;
        animator.avatar = avatar;
        animator.applyRootMotion = false;
        animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;

        var enemyAnimator = root.GetComponent<EnemyAnimator>();
        if (enemyAnimator == null) enemyAnimator = Undo.AddComponent<EnemyAnimator>(root.gameObject);
        Undo.RecordObject(enemyAnimator, "Setup Enemy Animator");
        enemyAnimator.animator = animator;
        enemyAnimator.walkAnimSpeed = walkAnimSpeed;
        enemyAnimator.runAnimSpeed = runAnimSpeed;
        enemyAnimator.attackAnimSpeed = big ? BigEnemyAttackSpeed : 1f;

        var health = root.GetComponent<EnemyHealth>();
        if (health != null)
        {
            Undo.RecordObject(health, "Setup Enemy Death");
            health.hideDelay = deathLength + 0.8f;            // 倒地之后再消失
            health.flashColor = new Color(2.2f, 1.25f, 1.1f);  // 骨头本来就是浅色，闪白看不出来（HDR，比 1 亮，配合泛光）
        }

        // 出招：每一刀配一个动作，伤害时机对准动作
        report.AppendLine($"{root.name}{(big ? " (big)" : "")}:");
        if (ai.patterns == null) return;
        string firstSingle = hasOwnAttack ? "OwnAttack" : "Slash1";
        for (int p = 0; p < ai.patterns.Length; p++)
        {
            var hits = ai.patterns[p].hits;
            if (hits == null) continue;
            for (int h = 0; h < hits.Length; h++)
            {
                // 射箭：没有专门的动作（用 IK 摆姿势），时间按招式表写的来
                if (hits[h].projectile)
                {
                    hits[h].animState = "";
                    report.AppendLine($"  {ai.patterns[p].name} #{h + 1}: arrow  windup {hits[h].windup:0.00}s");
                    continue;
                }
                string state;
                // 招式表（EnemyMovesets）里已经指定了动作，就用指定的
                if (!string.IsNullOrEmpty(hits[h].animState) && attackClips.ContainsKey(hits[h].animState))
                    state = hits[h].animState;
                else if (hits.Length == 1)
                    state = big ? (p % 2 == 0 ? "Heavy" : firstSingle) : (p % 2 == 0 ? firstSingle : "Heavy");
                else
                    state = new[] { "Slash1", "Slash2", hasOwnAttack ? "OwnAttack" : "Heavy" }[h % 3];

                float speed = AttackSpeeds[state] * enemyAnimator.attackAnimSpeed;
                ApplyTiming(hits[h], state, swings[state], speed, attackClips[state].length, h == hits.Length - 1);
                report.AppendLine($"  {ai.patterns[p].name} #{h + 1}: {state}  windup {hits[h].windup:0.00}s, " +
                                  $"active {hits[h].active:0.00}s, recovery {hits[h].recovery:0.00}s" +
                                  (swings[state].ok ? "" : " (analysis failed, using defaults)"));
            }
        }
        EditorUtility.SetDirty(ai);
    }

    static void ApplyTiming(AttackData attack, string state, PlayerAnimationSetup.SwingTiming swing, float speed, float clipLength, bool lastHit)
    {
        attack.animState = state;
        if (swing.ok)
        {
            attack.windup = swing.windup / speed;
            attack.active = swing.active / speed;
            // 最后一刀：收招时间长一点，给玩家反击的机会；连招中间的：很快接下一刀
            attack.recovery = lastHit
                ? Mathf.Max(0.35f, swing.recovery * 0.85f) / speed
                : Mathf.Min(0.2f, swing.recovery * 0.5f) / speed;
            // 跳劈动作落地后还有很长一段慢慢站直，不用全等完（破绽另外由招式的 End Lag 控制）
            if (state == "Leap") attack.recovery = Mathf.Min(attack.recovery, MaxLeapRecovery);
        }
        else
        {
            float total = clipLength / speed;
            attack.windup = total * 0.35f;
            attack.active = total * 0.15f;
            attack.recovery = lastHit ? total * 0.4f : total * 0.1f;
        }
    }
}
