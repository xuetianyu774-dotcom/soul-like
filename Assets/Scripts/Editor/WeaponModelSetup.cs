using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// 把 Blender 做的武器模型装到主角身上，替换方块拼的剑和盾：
/// - 剑：Assets/Models/Weapons/Longsword.fbx → 右手的 PlayerSword
/// - 盾：Assets/Models/Weapons/KiteShield.fbx → 左前臂的 PlayerShield
/// 菜单：Tools/Soul-like/Equip Weapon Models
///
/// 方向不用手动对：工具会量一下模型，自动摆正。
/// - 剑：最长的方向当剑身，原点（握柄中间）对准手握的位置
/// - 盾：最长的方向当上下（宽的一头朝上、尖的一头朝下），鼓起来的那面朝外，原点（盾背中间）贴着前臂
/// </summary>
public static class WeaponModelSetup
{
    public const string SwordModelPath = "Assets/Models/Weapons/Longsword.fbx";
    public const string ShieldModelPath = "Assets/Models/Weapons/KiteShield.fbx";
    const string MaterialFolder = "Assets/Materials/Weapons";
    const string SwordChildName = "SwordModel";
    const string ShieldChildName = "ShieldModel";
    /// <summary>盾背离挂点多远（米，朝外为正）。盾贴进手臂就调大，离手臂太远就调小。</summary>
    const float ShieldBackOffset = 0.02f;

    public struct MaterialSpec
    {
        public string name;          // 和 Blender 里的材质名一样
        public Color linearColor;    // Blender 里填的颜色（线性空间）
        public float metallic, smoothness;
        public MaterialSpec(string name, Color linearColor, float metallic, float smoothness)
        {
            this.name = name; this.linearColor = linearColor; this.metallic = metallic; this.smoothness = smoothness;
        }
    }

    static readonly MaterialSpec[] SwordMaterials =
    {
        new MaterialSpec("Sword_Blade",   new Color(0.50f, 0.51f, 0.53f),   1f, 0.50f),
        new MaterialSpec("Sword_Iron",    new Color(0.26f, 0.26f, 0.27f),   1f, 0.40f),
        new MaterialSpec("Sword_Leather", new Color(0.035f, 0.04f, 0.05f), 0f, 0.15f),
    };

    static readonly MaterialSpec[] ShieldMaterials =
    {
        new MaterialSpec("Shield_Face",    new Color(0.10f, 0.10f, 0.105f), 1f, 0.45f),
        new MaterialSpec("Shield_Trim",    new Color(0.42f, 0.42f, 0.43f),  1f, 0.60f),
        new MaterialSpec("Shield_Leather", new Color(0.06f, 0.04f, 0.03f),  0f, 0.15f),
    };

    [MenuItem("Tools/Soul-like/Equip Weapon Models")]
    static void EquipMenu()
    {
        var playerAnimator = Object.FindAnyObjectByType<PlayerAnimator>();
        if (playerAnimator == null || playerAnimator.animator == null)
        {
            EditorUtility.DisplayDialog("装武器", "场景里找不到带动画的主角。\n先运行 Tools/Soul-like/Setup Player Animation。", "好");
            return;
        }
        Animator animator = playerAnimator.animator;
        Transform hand = animator.GetBoneTransform(HumanBodyBones.RightHand);
        Transform forearm = animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
        Transform sword = hand != null ? hand.Find("PlayerSword") : null;
        Transform shield = forearm != null ? forearm.Find("PlayerShield") : null;

        string report = "";
        if (sword == null) report += "剑：右手上找不到 PlayerSword（先运行 Setup Player Animation）\n";
        else report += EquipSword(sword) ? "剑：装好了\n" : $"剑：找不到模型 {SwordModelPath}\n";
        if (shield == null) report += "盾：左前臂上找不到 PlayerShield（先运行 Setup Player Animation）\n";
        else report += EquipShield(shield) ? "盾：装好了\n" : $"盾：找不到模型 {ShieldModelPath}\n";

        EditorSceneManager.MarkSceneDirty(animator.gameObject.scene);
        EditorUtility.DisplayDialog("装武器", report + "\n" +
            "原来的方块剑和方块盾隐藏了（没删）。\n记得按 Ctrl+S 保存场景。\n\n" +
            "想调颜色或光泽：Assets/Materials/Weapons 里的材质。\n" +
            "想调位置或角度：选中 SwordModel / ShieldModel 来改。", "好");
    }

    /// <summary>剑的挂点：Z 轴 = 剑尖方向，原点 = 手握的位置。模型不存在时返回 false，什么都不改。</summary>
    public static bool EquipSword(Transform sword)
    {
        var model = Install(sword, SwordModelPath, SwordChildName, SwordMaterials, readable: false);
        if (model == null) return false;
        AlignSword(sword, model);
        return true;
    }

    /// <summary>
    /// 任意一把剑形武器（比如 Boss 的脊椎砍刀）：最长的方向当刀身，原点（握柄中间）对准挂点。
    /// 挂点的 Z 轴 = 刀尖方向，Y 轴 = 刀面的法线（手背方向）。模型不存在时返回 false。
    /// </summary>
    public static bool EquipBlade(Transform pivot, string modelPath, string childName, MaterialSpec[] materials)
    {
        var model = Install(pivot, modelPath, childName, materials, readable: false);
        if (model == null) return false;
        AlignSword(pivot, model);
        return true;
    }

    /// <summary>盾的挂点：Z 轴 = 盾的上方，Y 轴 = 盾面朝外，原点 = 前臂外侧。模型不存在时返回 false。</summary>
    public static bool EquipShield(Transform shield)
    {
        var model = Install(shield, ShieldModelPath, ShieldChildName, ShieldMaterials, readable: true);
        if (model == null) return false;
        AlignShield(shield, model);
        return true;
    }

    /// <summary>隐藏挂点下原来的方块，放进模型（原样的位置，之后再摆正）</summary>
    static Transform Install(Transform root, string modelPath, string childName, MaterialSpec[] materials, bool readable)
    {
        if (!PrepareAsset(modelPath, materials, readable)) return null;
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
        if (prefab == null) return null;

        for (int i = root.childCount - 1; i >= 0; i--)
        {
            var child = root.GetChild(i);
            if (child.name == childName)
            {
                Undo.DestroyObjectImmediate(child.gameObject); // 重新装：先删掉上次装的
            }
            else if (child.gameObject.activeSelf)
            {
                Undo.RecordObject(child.gameObject, "Hide Old Weapon");
                child.gameObject.SetActive(false); // 方块隐藏，不删
            }
        }

        var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, root);
        instance.name = childName;
        instance.transform.localPosition = Vector3.zero;
        Undo.RegisterCreatedObjectUndo(instance, "Equip Weapon Model");
        return instance.transform;
    }

    // ===================== 摆正 =====================

    /// <summary>最长的方向 → Z（剑尖朝原点远的那头），最薄的方向 → Y，原点（握柄中间）放到挂点上</summary>
    static void AlignSword(Transform root, Transform model)
    {
        var meshFilter = model.GetComponentInChildren<MeshFilter>();
        if (meshFilter == null || meshFilter.sharedMesh == null) return;

        GetBoundsInRoot(root, meshFilter, out Vector3 min, out Vector3 max);
        Vector3 origin = root.InverseTransformPoint(meshFilter.transform.position);
        GetAxes(max - min, out int longAxis, out int thinAxis, out _);

        Vector3 bladeDir = Axis(longAxis, max[longAxis] - origin[longAxis] >= origin[longAxis] - min[longAxis] ? 1f : -1f);
        Vector3 flatDir = Axis(thinAxis, 1f);
        Rotate(model, Quaternion.Inverse(Quaternion.LookRotation(bladeDir, flatDir)));
        MoveOriginTo(root, model, meshFilter, Vector3.zero);
    }

    /// <summary>最长的方向 → Z（宽的一头朝上），最薄的方向 → Y（鼓起来的盾面朝外），盾背中间贴着挂点</summary>
    static void AlignShield(Transform root, Transform model)
    {
        var meshFilter = model.GetComponentInChildren<MeshFilter>();
        if (meshFilter == null || meshFilter.sharedMesh == null) return;
        Vector3[] vertices = meshFilter.sharedMesh.vertices;
        if (vertices.Length == 0) return;

        var points = new Vector3[vertices.Length];
        Vector3 min = Vector3.positiveInfinity, max = Vector3.negativeInfinity;
        for (int i = 0; i < vertices.Length; i++)
        {
            points[i] = root.InverseTransformPoint(meshFilter.transform.TransformPoint(vertices[i]));
            min = Vector3.Min(min, points[i]);
            max = Vector3.Max(max, points[i]);
        }
        Vector3 origin = root.InverseTransformPoint(meshFilter.transform.position);
        GetAxes(max - min, out int longAxis, out int thinAxis, out int widthAxis);

        float low = min[longAxis], length = max[longAxis] - min[longAxis];
        float halfWidth = Mathf.Max(Mathf.Abs(max[widthAxis] - origin[widthAxis]), Mathf.Abs(min[widthAxis] - origin[widthAxis]));

        // 上下：两头各取 15%，比比哪头宽。宽的是上面，尖的是下面
        float spreadLow = 0f, spreadHigh = 0f;
        // 朝外：盾面是鼓的，中间那块比左右两边更靠外
        float centerSum = 0f, edgeSum = 0f;
        int centerCount = 0, edgeCount = 0;
        foreach (var p in points)
        {
            float along = (p[longAxis] - low) / length;
            float side = Mathf.Abs(p[widthAxis] - origin[widthAxis]);
            if (along < 0.15f) spreadLow = Mathf.Max(spreadLow, side);
            else if (along > 0.85f) spreadHigh = Mathf.Max(spreadHigh, side);

            if (along > 0.3f && along < 0.7f)
            {
                if (side < 0.15f * halfWidth) { centerSum += p[thinAxis]; centerCount++; }
                else if (side > 0.85f * halfWidth) { edgeSum += p[thinAxis]; edgeCount++; }
            }
        }
        float topSign = spreadHigh >= spreadLow ? 1f : -1f;
        float outSign = 1f;
        if (centerCount > 0 && edgeCount > 0)
            outSign = centerSum / centerCount >= edgeSum / edgeCount ? 1f : -1f;

        Vector3 up = Axis(longAxis, topSign);
        Vector3 outward = Axis(thinAxis, outSign);
        Rotate(model, Quaternion.Inverse(Quaternion.LookRotation(up, outward)));
        MoveOriginTo(root, model, meshFilter, new Vector3(0f, ShieldBackOffset, 0f));
    }

    static void GetBoundsInRoot(Transform root, MeshFilter meshFilter, out Vector3 min, out Vector3 max)
    {
        Bounds bounds = meshFilter.sharedMesh.bounds;
        min = Vector3.positiveInfinity;
        max = Vector3.negativeInfinity;
        for (int i = 0; i < 8; i++)
        {
            var corner = new Vector3(
                (i & 1) == 0 ? bounds.min.x : bounds.max.x,
                (i & 2) == 0 ? bounds.min.y : bounds.max.y,
                (i & 4) == 0 ? bounds.min.z : bounds.max.z);
            Vector3 p = root.InverseTransformPoint(meshFilter.transform.TransformPoint(corner));
            min = Vector3.Min(min, p);
            max = Vector3.Max(max, p);
        }
    }

    /// <summary>找出最长、最薄、剩下的那个轴（0=X 1=Y 2=Z）</summary>
    static void GetAxes(Vector3 size, out int longAxis, out int thinAxis, out int otherAxis)
    {
        longAxis = size.x >= size.y && size.x >= size.z ? 0 : (size.y >= size.z ? 1 : 2);
        thinAxis = size.x <= size.y && size.x <= size.z ? 0 : (size.y <= size.z ? 1 : 2);
        if (thinAxis == longAxis) thinAxis = (longAxis + 1) % 3;
        otherAxis = 3 - longAxis - thinAxis;
    }

    static Vector3 Axis(int index, float sign)
    {
        Vector3 v = Vector3.zero;
        v[index] = sign;
        return v;
    }

    /// <summary>绕挂点原点转动模型</summary>
    static void Rotate(Transform model, Quaternion fix)
    {
        model.localRotation = fix * model.localRotation;
        model.localPosition = fix * model.localPosition;
    }

    /// <summary>平移模型，让它的原点落在挂点坐标的 target 位置</summary>
    static void MoveOriginTo(Transform root, Transform model, MeshFilter meshFilter, Vector3 target)
    {
        Vector3 origin = root.InverseTransformPoint(meshFilter.transform.position);
        model.localPosition += target - origin;
    }

    // ===================== 导入设置和材质 =====================

    /// <summary>导入设置：不要动画；Blender 的材质换成 URP 材质</summary>
    static bool PrepareAsset(string modelPath, MaterialSpec[] materials, bool readable)
    {
        var importer = AssetImporter.GetAtPath(modelPath) as ModelImporter;
        if (importer == null) return false;

        bool changed = false;
        if (importer.animationType != ModelImporterAnimationType.None)
        {
            importer.animationType = ModelImporterAnimationType.None;
            changed = true;
        }
        if (importer.importAnimation)
        {
            importer.importAnimation = false;
            changed = true;
        }
        if (readable && !importer.isReadable)
        {
            importer.isReadable = true; // 要读顶点来判断盾的朝向
            changed = true;
        }
        if (importer.materialImportMode == ModelImporterMaterialImportMode.None)
        {
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            changed = true;
        }

        var existing = importer.GetExternalObjectMap();
        foreach (var spec in materials)
        {
            var material = GetOrCreateMaterial(spec);
            var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), spec.name);
            if (existing.TryGetValue(id, out var current) && current == material) continue;
            importer.AddRemap(id, material);
            changed = true;
        }

        if (changed) importer.SaveAndReimport();
        return true;
    }

    static Material GetOrCreateMaterial(MaterialSpec spec)
    {
        EnsureFolder(MaterialFolder);
        string path = $"{MaterialFolder}/{spec.name}.mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material != null) return material; // 已经有了就不改，免得覆盖你在 Unity 里调过的值

        material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        material.SetColor("_BaseColor", spec.linearColor.gamma); // Blender 的颜色是线性的，Unity 面板里是 sRGB
        material.SetFloat("_Metallic", spec.metallic);
        material.SetFloat("_Smoothness", spec.smoothness);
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
