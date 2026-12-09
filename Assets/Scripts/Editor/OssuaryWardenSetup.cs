using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// 菜单 Tools → Soul-like → Setup Ossuary Warden：把最终 Boss 换成 Blender 做的“骨冢守墓人”。
///   1. 导入设置：骨架 BossSkeleton.fbx 设成人形骨骼（Humanoid，骨骼名字一一对应，手臂摆成 T 字），
///      装备（斗篷、王冠、骨堆、脊椎砍刀）不要动画；Blender 的材质全部换成 URP 材质（Assets/Materials/Boss）
///   2. 场景里的 Boss：原来的骷髅模型隐藏（改名 Model_OldSkeleton，没删），换上新骨架，动作还是原来那一套
///   3. 穿戴：斗篷、骨堆挂在胸口（Spine2），王冠挂在头上，砍刀握在右手。
///      装备 fbx 里有标记点（Marker_Up / Forward / 左右肩），按标记点自动对准骨架，不用手调
///   4. 特效：胸腔里的火（灯 + 火焰粒子）、每个头骨眼眶里的鬼火
///   5. 挂上 OssuaryWardenFX（斗篷飘动、头骨转头看玩家、下巴开合、手臂抽搐、火光闪烁）
/// 可以重复点击（会先删掉上次装的再重新装）。
/// 需要先运行过 Setup Enemy Animation（要用到敌人的动画状态机）。
/// </summary>
public static class OssuaryWardenSetup
{
    const string BossFolder = "Assets/Models/Boss";
    const string SkeletonPath = BossFolder + "/BossSkeleton.fbx";
    const string CloakPath = BossFolder + "/BossCloak.fbx";
    const string CrownPath = BossFolder + "/BossCrown.fbx";
    const string PilePath = BossFolder + "/BossBonePile.fbx";
    const string SkullPath = BossFolder + "/Skull.fbx";
    const string CleaverPath = "Assets/Models/Weapons/SpineCleaver.fbx";
    const string ControllerPath = "Assets/Animations/EnemyAnimator.controller";
    const string MaterialFolder = "Assets/Materials/Boss";

    const string ModelName = "Model";
    const string OldModelName = "Model_OldSkeleton";

    /// <summary>Blender 里两个上臂骨骼之间的距离（米），用来换算 Blender 尺寸和场景里的尺寸</summary>
    const float BlenderShoulderWidth = 0.48f;

    /// <summary>Blender 骨骼名 → Unity 人形骨骼名</summary>
    static readonly (string bone, string human)[] HumanMap =
    {
        ("Hips", "Hips"), ("Spine", "Spine"), ("Spine1", "Chest"), ("Spine2", "UpperChest"),
        ("Neck", "Neck"), ("Head", "Head"),
        ("LeftShoulder", "LeftShoulder"), ("LeftArm", "LeftUpperArm"), ("LeftForeArm", "LeftLowerArm"), ("LeftHand", "LeftHand"),
        ("RightShoulder", "RightShoulder"), ("RightArm", "RightUpperArm"), ("RightForeArm", "RightLowerArm"), ("RightHand", "RightHand"),
        ("LeftUpLeg", "LeftUpperLeg"), ("LeftLeg", "LeftLowerLeg"), ("LeftFoot", "LeftFoot"), ("LeftToeBase", "LeftToes"),
        ("RightUpLeg", "RightUpperLeg"), ("RightLeg", "RightLowerLeg"), ("RightFoot", "RightFoot"), ("RightToeBase", "RightToes"),
    };

    // ===================== 材质（颜色和 Blender 里一样，线性空间） =====================

    struct MatSpec
    {
        public string name; public Color color; public float metallic, smoothness;
        public Color emission; public bool doubleSided;
        public MatSpec(string name, Color color, float metallic, float smoothness, Color emission = default, bool doubleSided = false)
        {
            this.name = name; this.color = color; this.metallic = metallic; this.smoothness = smoothness;
            this.emission = emission; this.doubleSided = doubleSided;
        }
    }

    static readonly MatSpec[] BoneMaterials =
    {
        new MatSpec("Skull_Bone",  new Color(0.46f, 0.41f, 0.31f), 0f, 0.25f),
        new MatSpec("Skull_Dark",  new Color(0.020f, 0.016f, 0.014f), 0f, 0.05f),
        new MatSpec("Skull_Dirty", new Color(0.37f, 0.32f, 0.235f), 0f, 0.15f),
        new MatSpec("Skull_Grime", new Color(0.085f, 0.062f, 0.042f), 0f, 0.05f),
        new MatSpec("Skull_Tooth", new Color(0.66f, 0.61f, 0.50f), 0f, 0.55f),
    };
    static readonly MatSpec[] CloakMaterials =
    {
        new MatSpec("Cloak_Fur",   new Color(0.030f, 0.026f, 0.026f), 0f, 0.10f, default, true),
        new MatSpec("Cloak_Cloth", new Color(0.045f, 0.036f, 0.030f), 0f, 0.05f, default, true),
    };
    static readonly MatSpec[] CrownMaterials =
    {
        new MatSpec("Crown_Bone",  new Color(0.66f, 0.60f, 0.47f), 0f, 0.30f),
        new MatSpec("Crown_Cord",  new Color(0.05f, 0.035f, 0.03f), 0f, 0.10f),
        new MatSpec("Crown_Ember", new Color(1f, 0.32f, 0.06f), 0f, 0.65f, new Color(4f, 1.4f, 0.32f)),
    };
    static readonly MatSpec EyeFireMaterial = new MatSpec("Warden_EyeFire", Color.black, 0f, 0f, new Color(5f, 1.6f, 0.3f));

    static readonly WeaponModelSetup.MaterialSpec[] CleaverMaterials =
    {
        new WeaponModelSetup.MaterialSpec("Cleaver_Bone",    new Color(0.62f, 0.56f, 0.44f), 0f, 0.30f),
        new WeaponModelSetup.MaterialSpec("Cleaver_OldBone", new Color(0.23f, 0.20f, 0.16f), 0f, 0.15f),
        new WeaponModelSetup.MaterialSpec("Cleaver_Iron",    new Color(0.42f, 0.42f, 0.44f), 1f, 0.55f),
        new WeaponModelSetup.MaterialSpec("Cleaver_Leather", new Color(0.05f, 0.04f, 0.035f), 0f, 0.15f),
    };

    /// <summary>骨架在场景里的方向和大小（用来对准装备）</summary>
    struct Frame { public Vector3 up, forward, right; public float width, scale; }

    [MenuItem("Tools/Soul-like/Setup Ossuary Warden")]
    static void Setup()
    {
        var report = new StringBuilder("<b>Setup Ossuary Warden</b>\n");

        // ---------- 0. 检查文件 ----------
        var missingFiles = new[] { SkeletonPath, CloakPath, CrownPath, PilePath, CleaverPath }
            .Where(p => AssetImporter.GetAtPath(p) == null).ToList();
        if (missingFiles.Count > 0)
        {
            EditorUtility.DisplayDialog("Setup Ossuary Warden", "找不到这些模型文件：\n" + string.Join("\n", missingFiles), "OK");
            return;
        }
        var bosses = Object.FindObjectsByType<BossFight>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Where(b => !EditorUtility.IsPersistent(b)).ToArray();
        if (bosses.Length == 0)
        {
            EditorUtility.DisplayDialog("Setup Ossuary Warden", "场景里没有 Boss（BossFight）。\n请先打开放了 Boss 的场景。", "OK");
            return;
        }

        // ---------- 1. 导入设置 ----------
        var boneMats = BoneMaterials.Select(GetOrCreateMaterial).ToArray();
        PrepareProp(SkullPath, BoneMaterials, boneMats);
        PrepareProp(PilePath, BoneMaterials, boneMats);
        PrepareProp(CloakPath, CloakMaterials, CloakMaterials.Select(GetOrCreateMaterial).ToArray());
        PrepareProp(CrownPath, CrownMaterials, CrownMaterials.Select(GetOrCreateMaterial).ToArray());
        Avatar avatar = PrepareSkeleton(boneMats, report);
        if (avatar == null)
        {
            EditorUtility.DisplayDialog("Setup Ossuary Warden",
                "骨架没能识别成人形骨骼（Humanoid）：\n" + SkeletonPath + "\n\n点这个文件，在 Inspector 的 Rig 页看看报了什么错。", "OK");
            return;
        }
        var skeletonAsset = AssetDatabase.LoadAssetAtPath<GameObject>(SkeletonPath);
        float modelScale = EnemyAnimationSetup.MeasureModelScale(skeletonAsset);
        report.AppendLine($"Model scale: {modelScale:0.000}");

        // ---------- 2-5. 场景里的 Boss ----------
        int done = 0;
        foreach (var boss in bosses)
        {
            if (SetupBoss(boss, skeletonAsset, avatar, modelScale, report)) done++;
            EditorSceneManager.MarkSceneDirty(boss.gameObject.scene);
        }

        AssetDatabase.SaveAssets();
        Debug.Log(report.ToString());
        if (done > 0) Selection.activeGameObject = bosses[0].gameObject;
        EditorUtility.DisplayDialog("Setup Ossuary Warden",
            done > 0
                ? $"完成！{done} 个 Boss 换成了骨冢守墓人。\n\n" +
                  "原来的骷髅模型隐藏了（Model_OldSkeleton，没删）。\n记得按 Ctrl+S 保存场景，然后按 Play 试试看。\n\n" +
                  "想调斗篷飘动、头骨转头、火光：选中 Boss，在 Inspector 里的 Ossuary Warden FX 改数值。"
                : "没装成功，详细情况看 Console 窗口。",
            "OK");
    }

    // ===================== 导入设置 =====================

    /// <summary>装备：不要动画，不要骨骼；材质换成 URP 材质</summary>
    static void PrepareProp(string path, MatSpec[] specs, Material[] materials)
    {
        var importer = (ModelImporter)AssetImporter.GetAtPath(path);
        bool changed = false;
        if (importer.animationType != ModelImporterAnimationType.None) { importer.animationType = ModelImporterAnimationType.None; changed = true; }
        if (importer.importAnimation) { importer.importAnimation = false; changed = true; }
        changed |= Remap(importer, specs, materials);
        if (changed) importer.SaveAndReimport();
    }

    static bool Remap(ModelImporter importer, MatSpec[] specs, Material[] materials)
    {
        bool changed = false;
        if (importer.materialImportMode == ModelImporterMaterialImportMode.None)
        {
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            changed = true;
        }
        var existing = importer.GetExternalObjectMap();
        for (int i = 0; i < specs.Length; i++)
        {
            var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), specs[i].name);
            if (existing.TryGetValue(id, out var current) && current == materials[i]) continue;
            importer.AddRemap(id, materials[i]);
            changed = true;
        }
        return changed;
    }

    /// <summary>
    /// 骨架：人形骨骼。骨骼名字是照 Mixamo 起的，这里直接指定“哪根骨头是什么”（不靠 Unity 猜），
    /// 然后把手臂在骨骼定义里抬成 T 字（Blender 里是垂着的），主角的 Mixamo 动作才能正确套上去。
    /// </summary>
    static Avatar PrepareSkeleton(Material[] boneMats, StringBuilder report)
    {
        var importer = (ModelImporter)AssetImporter.GetAtPath(SkeletonPath);
        bool changed = false;
        if (importer.animationType != ModelImporterAnimationType.Human) { importer.animationType = ModelImporterAnimationType.Human; changed = true; }
        if (importer.avatarSetup != ModelImporterAvatarSetup.CreateFromThisModel) { importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel; changed = true; }
        if (importer.importAnimation) { importer.importAnimation = false; changed = true; }
        if (importer.optimizeGameObjects) { importer.optimizeGameObjects = false; changed = true; } // 骨骼要留着，装备要挂上去
        // 不要勾 Bake Axis Conversion：勾了以后骨架在 Unity 里是面朝 -Z 的，
        // 人形骨骼要求初始姿势面朝 +Z，否则左右手脚的转动方向全反（膝盖往后弯、手举过头顶）
        if (importer.bakeAxisConversion) { importer.bakeAxisConversion = false; changed = true; }
        changed |= Remap(importer, BoneMaterials, boneMats);
        if (changed) importer.SaveAndReimport();

        HumanDescription description = importer.humanDescription;
        var asset = AssetDatabase.LoadAssetAtPath<GameObject>(SkeletonPath);
        bool mapped = description.human != null && description.skeleton != null && description.skeleton.Length > 0
                      && HumanMap.All(m => description.human.Any(h => h.humanName == m.human && h.boneName == m.bone))
                      && SkeletonMatches(description, asset);
        if (!mapped)
        {
            var names = new HashSet<string>(asset.GetComponentsInChildren<Transform>(true).Select(t => t.name));
            var missing = HumanMap.Where(m => !names.Contains(m.bone)).Select(m => m.bone).ToList();
            if (missing.Count > 0)
            {
                Debug.LogError("[Ossuary Warden] 骨架里找不到这些骨骼：" + string.Join(", ", missing));
                return null;
            }
            // 骨架的初始姿势 = 模型文件里的姿势
            description.skeleton = asset.GetComponentsInChildren<Transform>(true).Select(t => new SkeletonBone
            {
                name = t.name, position = t.localPosition, rotation = t.localRotation, scale = t.localScale,
            }).ToArray();
            description.human = HumanMap.Select(m => new HumanBone
            {
                boneName = m.bone, humanName = m.human, limit = new HumanLimit { useDefaultValues = true },
            }).ToArray();
            if (description.upperArmTwist == 0f && description.lowerArmTwist == 0f)
            {
                description.upperArmTwist = 0.5f; description.lowerArmTwist = 0.5f;
                description.upperLegTwist = 0.5f; description.lowerLegTwist = 0.5f;
                description.armStretch = 0.05f; description.legStretch = 0.05f;
            }
            importer.humanDescription = description;
            importer.SaveAndReimport();
            report.AppendLine("Skeleton: humanoid bones mapped by name");
        }
        EnemyAnimationSetup.EnforceTPose(importer, SkeletonPath, report);

        var avatar = AssetDatabase.LoadAllAssetsAtPath(SkeletonPath).OfType<Avatar>().FirstOrDefault();
        return avatar != null && avatar.isValid && avatar.isHuman ? avatar : null;
    }

    /// <summary>骨骼定义里记录的初始姿势和模型文件还对得上吗（模型重新导出、或者改了导入设置以后会对不上）</summary>
    static bool SkeletonMatches(HumanDescription description, GameObject asset)
    {
        if (asset == null) return false;
        var transforms = asset.GetComponentsInChildren<Transform>(true);
        if (description.skeleton.Length != transforms.Length) return false;
        foreach (var name in new[] { "Hips", "Spine", "LeftUpLeg" }) // 这几根骨头不会被“抬成 T 字”改动
        {
            var t = transforms.FirstOrDefault(x => x.name == name);
            int i = System.Array.FindIndex(description.skeleton, b => b.name == name);
            if (t == null || i < 0) return false;
            if (Vector3.Distance(description.skeleton[i].position, t.localPosition) > 0.001f) return false;
            if (Quaternion.Angle(description.skeleton[i].rotation, t.localRotation) > 0.5f) return false;
        }
        return true;
    }

    // ===================== 场景里的 Boss =====================

    static bool SetupBoss(BossFight boss, GameObject skeletonAsset, Avatar avatar, float modelScale, StringBuilder report)
    {
        Transform root = boss.transform;
        report.AppendLine(root.name + ":");

        // 动画状态机：用原来模型身上的（Setup Enemy Animation 做的那个）
        var enemyAnimator = root.GetComponent<EnemyAnimator>();
        RuntimeAnimatorController controller = enemyAnimator != null && enemyAnimator.animator != null
            ? enemyAnimator.animator.runtimeAnimatorController : null;
        if (controller == null) controller = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(ControllerPath);
        if (controller == null)
        {
            Debug.LogError("[Ossuary Warden] 找不到敌人的动画状态机，请先运行 Tools → Soul-like → Setup Enemy Animation。");
            return false;
        }

        // ---------- 旧模型隐藏，上次装的新模型删掉重装 ----------
        Transform oldModel = root.Find(ModelName);
        if (oldModel != null)
        {
            var source = PrefabUtility.GetCorrespondingObjectFromSource(oldModel.gameObject);
            if (source == skeletonAsset)
            {
                Undo.DestroyObjectImmediate(oldModel.gameObject);
            }
            else
            {
                var hidden = root.Find(OldModelName);
                if (hidden != null) Undo.DestroyObjectImmediate(hidden.gameObject); // 只留一份旧模型
                Undo.RecordObject(oldModel.gameObject, "Hide Old Boss Model");
                oldModel.gameObject.name = OldModelName;
                oldModel.gameObject.SetActive(false);
            }
        }
        var oldBody = root.Find("Body"); // 最早的方块身体
        if (oldBody != null && oldBody.gameObject.activeSelf)
        {
            Undo.RecordObject(oldBody.gameObject, "Hide Old Boss Body");
            oldBody.gameObject.SetActive(false);
        }
        foreach (var fx in root.GetComponents<OssuaryWardenFX>()) Undo.DestroyObjectImmediate(fx);

        // ---------- 新骨架 ----------
        var instance = (GameObject)PrefabUtility.InstantiatePrefab(skeletonAsset, root);
        instance.name = ModelName;
        Undo.RegisterCreatedObjectUndo(instance, "Create Ossuary Warden");
        Transform model = instance.transform;
        model.localPosition = Vector3.zero;
        // 人形动画会保留模型文件里身体的朝向：按骨骼量出身体朝哪，把 Model 绕 Y 转到脸朝 Boss 的前方
        // （现在的导入设置下骨架本来就面朝 +Z，这里算出来是 0）
        model.localRotation = Quaternion.Euler(0f, BindFacingYaw(skeletonAsset), 0f);
        model.localScale = Vector3.one * modelScale;

        var animator = model.GetComponent<Animator>();
        if (animator == null) animator = model.gameObject.AddComponent<Animator>();
        animator.runtimeAnimatorController = controller;
        animator.avatar = avatar;
        animator.applyRootMotion = false;
        animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
        if (enemyAnimator != null)
        {
            Undo.RecordObject(enemyAnimator, "Setup Ossuary Warden");
            enemyAnimator.animator = animator;
        }

        Transform Bone(string name) => FindDeep(model, name);
        Transform leftArm = Bone("LeftArm"), rightArm = Bone("RightArm");
        Transform spine2 = Bone("Spine2"), neck = Bone("Neck"), head = Bone("Head");
        Transform rightHand = Bone("RightHand"), rightForeArm = Bone("RightForeArm");
        Transform headSkull = Bone("HeadSkull");
        if (leftArm == null || rightArm == null || spine2 == null || neck == null || head == null || rightHand == null || rightForeArm == null)
        {
            Debug.LogError("[Ossuary Warden] 骨架里缺少骨骼（LeftArm / RightArm / Spine2 / Neck / Head / RightHand / RightForeArm）");
            return false;
        }

        // 骨架的方向全部从骨骼算（不能用 Boss 的上方：Blender 的模型根上带着 -90° 的转角，
        // 上面把它转正成 0 以后，还没播动画的骨架其实是躺着的）
        // 右 = 左上臂指向右上臂；上 = 胯指向头；前 = 右 × 上
        Transform hips = Bone("Hips");
        var frame = new Frame();
        Vector3 across = rightArm.position - leftArm.position;
        frame.width = across.magnitude;
        frame.right = across.normalized;
        frame.up = Vector3.ProjectOnPlane(head.position - (hips != null ? hips.position : spine2.position), frame.right).normalized;
        frame.forward = Vector3.Cross(frame.right, frame.up).normalized;
        frame.scale = frame.width / BlenderShoulderWidth; // Blender 里 1 米 = 场景里多少米

        // ---------- 装备 ----------
        var cloak = FitGear(CloakPath, "BossCloak", model, neck, spine2, frame);
        var pile = FitGear(PilePath, "BossBonePile", model, neck, spine2, frame);
        var crown = FitGear(CrownPath, "BossCrown", model, head, head, frame);
        report.AppendLine($"  gear: cloak={cloak != null}, bone pile={pile != null}, crown={crown != null}");

        // 砍刀：骨架是垂手站着的，拳头握刀时刀尖朝前、刀面朝两边
        Vector3 fingers = (rightHand.position - rightForeArm.position).normalized;
        var grip = new GameObject("WeaponGrip").transform;
        grip.SetPositionAndRotation(rightHand.position + fingers * 0.085f * frame.scale,
                                    Quaternion.LookRotation(Vector3.ProjectOnPlane(frame.forward, fingers).normalized, frame.right));
        grip.SetParent(rightHand, true);
        bool cleaver = WeaponModelSetup.EquipBlade(grip, CleaverPath, "CleaverModel", CleaverMaterials);
        report.AppendLine($"  cleaver: {cleaver}");

        // ---------- 特效 ----------
        var fxComponent = Undo.AddComponent<OssuaryWardenFX>(root.gameObject);
        var eyeMaterial = GetOrCreateMaterial(EyeFireMaterial);
        var eyes = new List<Transform>();
        var skulls = pile != null ? Children(pile, "Skull_") : new List<Transform>();
        foreach (var skull in skulls.Concat(headSkull != null ? new[] { headSkull } : new Transform[0]))
            foreach (Transform eye in skull)
                if (eye.name.StartsWith("Eye") || eye.name.StartsWith("HeadEye"))
                    eyes.Add(CreateEyeFire(eye, eyeMaterial));

        Light eyeLight = null;
        if (headSkull != null)
        {
            var eyeTransforms = headSkull.Cast<Transform>().Where(t => t.name.StartsWith("HeadEye")).ToList();
            if (eyeTransforms.Count > 0)
            {
                Vector3 between = eyeTransforms.Aggregate(Vector3.zero, (sum, t) => sum + t.position) / eyeTransforms.Count;
                eyeLight = CreateLight("EyeGlow", headSkull, between + frame.forward * 0.06f * frame.scale, 1.2f * frame.scale, 1.5f);
            }
        }

        Vector3 firePosition = spine2.position + frame.forward * 0.06f * frame.scale + frame.up * 0.01f * frame.scale;
        var chestLight = CreateLight("ChestFire", spine2, firePosition, 3.5f * frame.scale, 4f);
        var flames = CreateFlames(chestLight.transform, frame);

        fxComponent.capeStrips = cloak != null ? Children(cloak, "CapeStrip_").ToArray() : new Transform[0];
        fxComponent.skulls = skulls.ToArray();
        var jaws = pile != null ? Children(pile, "Jaw_") : new List<Transform>();
        var headJaw = Bone("HeadJaw");
        if (headJaw != null) jaws.Add(headJaw);
        fxComponent.jaws = jaws.ToArray();
        fxComponent.eyeFires = eyes.ToArray();
        fxComponent.eyeLight = eyeLight;
        fxComponent.arms = pile != null ? Children(pile, "Arm_").ToArray() : new Transform[0];
        fxComponent.chestLight = chestLight;
        fxComponent.chestFlames = flames;
        report.AppendLine($"  fx: {fxComponent.capeStrips.Length} cape strips, {fxComponent.skulls.Length} skulls, " +
                          $"{fxComponent.jaws.Length} jaws, {eyes.Count} eye fires, {fxComponent.arms.Length} arms");

        EditorUtility.SetDirty(fxComponent);
        return true;
    }

    /// <summary>
    /// 模型文件里身体面朝哪（右 = 左上臂指向右上臂，上 = 胯指向头，前 = 右 × 上），
    /// 返回要绕 Y 转多少度才能让它面朝 +Z（Unity 的前方）。
    /// </summary>
    internal static float BindFacingYaw(GameObject asset)
    {
        if (asset == null) return 0f;
        Transform leftArm = FindDeep(asset.transform, "LeftArm"), rightArm = FindDeep(asset.transform, "RightArm");
        Transform hips = FindDeep(asset.transform, "Hips"), head = FindDeep(asset.transform, "Head");
        if (leftArm == null || rightArm == null || hips == null || head == null) return 0f;
        Vector3 forward = Vector3.Cross(rightArm.position - leftArm.position, head.position - hips.position);
        forward.y = 0f;
        if (forward.sqrMagnitude < 1e-8f) return 0f;
        float yaw = Vector3.SignedAngle(forward, Vector3.forward, Vector3.up);
        return Mathf.Round(yaw / 90f) * 90f; // 只会差 0 / 90 / 180 度，取整免得留下小角度
    }

    /// <summary>
    /// 装备 fbx 里有 4 个标记点：Marker_Up（上方）、Marker_Forward（前方）、Marker_Left/RightShoulder（左右上臂的位置）。
    /// 按标记点把装备转到和骨架同一个方向、缩放到一样宽，原点（装备的根）对准 originBone，再挂到 parentBone 上。
    /// </summary>
    static Transform FitGear(string path, string rootName, Transform model, Transform originBone, Transform parentBone, Frame frame)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (prefab == null) return null;
        var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, model);
        instance.name = rootName;
        Transform t = instance.transform;
        t.localPosition = Vector3.zero;
        t.localRotation = Quaternion.identity;
        t.localScale = Vector3.one;

        Transform up = FindDeep(t, "Marker_Up"), forward = FindDeep(t, "Marker_Forward");
        Transform left = FindDeep(t, "Marker_LeftShoulder"), right = FindDeep(t, "Marker_RightShoulder");
        Transform gearRoot = up != null && up.parent != null ? up.parent : t; // 标记点挂在装备的根上
        if (up != null && forward != null && left != null && right != null)
        {
            Vector3 origin = gearRoot.position;
            Vector3 gearUp = (up.position - origin).normalized;
            Vector3 gearForward = Vector3.ProjectOnPlane(forward.position - origin, gearUp).normalized;
            float gearWidth = Vector3.Distance(left.position, right.position);

            Quaternion turn = Quaternion.LookRotation(frame.forward, frame.up) * Quaternion.Inverse(Quaternion.LookRotation(gearForward, gearUp));
            float k = gearWidth > 1e-5f ? frame.width / gearWidth : 1f;
            Vector3 newPosition = originBone.position + turn * ((t.position - origin) * k);
            t.rotation = turn * t.rotation;
            t.localScale *= k;
            t.position = newPosition;
        }
        else
        {
            Debug.LogWarning($"[Ossuary Warden] {path} 里没有标记点，按原位置放");
        }
        t.SetParent(parentBone, true);
        return t;
    }

    static Transform CreateEyeFire(Transform eye, Material material)
    {
        var old = eye.Find("EyeFire");
        if (old != null) Object.DestroyImmediate(old.gameObject);
        var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        go.name = "EyeFire";
        Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(eye, false);
        go.transform.localPosition = Vector3.zero;
        go.transform.localRotation = Quaternion.identity;
        go.transform.localScale = Vector3.one * 0.016f; // 头骨自己的尺寸（眼眶大约 4 厘米宽）
        var renderer = go.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        return go.transform;
    }

    static Light CreateLight(string name, Transform parent, Vector3 position, float range, float intensity)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = position;
        var light = go.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = new Color(1f, 0.45f, 0.15f);
        light.range = range;
        light.intensity = intensity;
        light.shadows = LightShadows.None;
        return light;
    }

    /// <summary>胸腔里往上窜的火苗（大小按 Blender 的米来写，粒子跟着骨架一起缩放）</summary>
    static ParticleSystem CreateFlames(Transform parent, Frame frame)
    {
        var go = new GameObject("Flames");
        go.transform.SetParent(parent, false);
        go.transform.rotation = Quaternion.LookRotation(frame.up, frame.forward); // 粒子的 Z 轴朝上，往上喷
        var system = go.AddComponent<ParticleSystem>();
        system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = system.main;
        main.loop = true;
        main.playOnAwake = true;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.scalingMode = ParticleSystemScalingMode.Hierarchy;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.85f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.2f, 0.45f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.07f, 0.16f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.startColor = new Color(1f, 0.45f, 0.15f);
        main.maxParticles = 150;

        var emission = system.emission;
        emission.rateOverTime = 40f;

        var shape = system.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 12f;
        shape.radius = 0.07f;

        var colorOverLifetime = system.colorOverLifetime;
        colorOverLifetime.enabled = true;
        var gradient = new Gradient();
        gradient.SetKeys(
            new[] { new GradientColorKey(new Color(1f, 0.9f, 0.55f), 0f), new GradientColorKey(new Color(1f, 0.45f, 0.12f), 0.4f),
                    new GradientColorKey(new Color(0.6f, 0.08f, 0.02f), 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.9f, 0.15f), new GradientAlphaKey(0.5f, 0.6f), new GradientAlphaKey(0f, 1f) });
        colorOverLifetime.color = gradient;

        var sizeOverLifetime = system.sizeOverLifetime;
        sizeOverLifetime.enabled = true;
        sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0.2f));

        var noise = system.noise;
        noise.enabled = true;
        noise.strength = 0.15f;
        noise.frequency = 1.5f;

        var renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = GetOrCreateFlameMaterial();
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        system.Play();
        return system;
    }

    // ===================== 工具 =====================

    static Transform FindDeep(Transform root, string name)
    {
        if (root.name == name) return root;
        foreach (Transform child in root)
        {
            var found = FindDeep(child, name);
            if (found != null) return found;
        }
        return null;
    }

    static List<Transform> Children(Transform root, string prefix)
    {
        return root.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith(prefix))
                   .OrderBy(t => t.name).ToList();
    }

    static Material GetOrCreateMaterial(MatSpec spec)
    {
        EnsureFolder(MaterialFolder);
        string path = $"{MaterialFolder}/{spec.name}.mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material != null) return material; // 已经有了就不改，免得覆盖你在 Unity 里调过的值

        material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        material.SetColor("_BaseColor", spec.color.gamma); // Blender 的颜色是线性的，Unity 面板里是 sRGB
        material.SetFloat("_Metallic", spec.metallic);
        material.SetFloat("_Smoothness", spec.smoothness);
        if (spec.emission.maxColorComponent > 0f)
        {
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", spec.emission);
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        }
        if (spec.doubleSided)
        {
            material.SetFloat("_Cull", 0f); // 两面都画（布料从背后看也看得见）
            material.doubleSidedGI = true;
        }
        AssetDatabase.CreateAsset(material, path);
        return material;
    }

    static Material GetOrCreateFlameMaterial()
    {
        EnsureFolder(MaterialFolder);
        string path = $"{MaterialFolder}/Warden_Flame.mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material != null) return material;
        material = GameFeel.CreateParticleMaterial(true, Resources.Load<Texture2D>("GameFeel/soft_dot"), "Warden_Flame");
        AssetDatabase.CreateAsset(material, path);
        return material;
    }

    static void EnsureFolder(string folder)
    {
        if (AssetDatabase.IsValidFolder(folder)) return;
        int slash = folder.LastIndexOf('/');
        string parent = folder.Substring(0, slash);
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, folder.Substring(slash + 1));
    }
}
