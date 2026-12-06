using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 盾兵的模型配置（Setup Enemy Animation 换完骷髅模型后自动调用）：
/// 在骷髅的左前臂上挂一个 ShieldMount，装上主角用的那面盾（Assets/Models/Weapons/KiteShield.fbx，
/// 没有这个模型就用方块拼一面）。
///
/// 摆放方法和主角一样：先把骷髅摆成人形骨骼定义里的 T 字姿势，在这个姿势下把盾贴在前臂外侧（手背那一面），
/// 再换算成相对前臂的位置。这样套上主角的举盾动作（block idle）时，盾会正好挡在身前。
/// </summary>
public static class ShieldmanSetup
{
    const string MountName = "ShieldMount";
    const string MaterialFolder = "Assets/Materials/Shieldman";
    /// <summary>盾离前臂骨头多远（米）。骷髅的手臂比主角细，比主角的 0.07 近一点</summary>
    const float ArmOffset = 0.05f;

    internal static void Setup(EnemyAI ai, StringBuilder report)
    {
        if (ai.GetComponent<EnemyShield>() == null) return;
        Transform model = ai.transform.Find("Model");
        var animator = model != null ? model.GetComponent<Animator>() : null;
        if (animator == null || !animator.isHuman) return;
        Transform forearm = animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
        if (forearm == null) return;

        if (!ComputeMountPose(model, out Vector3 localPosition, out Quaternion localRotation, out float localScale))
        {
            report.AppendLine($"  {ai.name}: 盾的位置算不出来（模型的人形骨骼定义读不到）");
            return;
        }

        Transform mount = forearm.Find(MountName);
        if (mount == null)
        {
            mount = new GameObject(MountName).transform;
            mount.SetParent(forearm, false);
            Undo.RegisterCreatedObjectUndo(mount.gameObject, "Create Enemy Shield");
        }
        Undo.RecordObject(mount, "Place Enemy Shield");
        mount.localPosition = localPosition;
        mount.localRotation = localRotation;
        mount.localScale = Vector3.one * localScale; // 抵消模型的缩放，盾和主角的一样大（大块头会跟着变大）

        bool model3D = WeaponModelSetup.EquipShield(mount);
        if (!model3D) BuildBoxShield(mount);
        report.AppendLine($"  {ai.name}: 左前臂装上了盾（{(model3D ? "KiteShield 模型" : "方块盾")}）");
    }

    /// <summary>在 T 字姿势下算出盾相对前臂的位置、角度和缩放</summary>
    static bool ComputeMountPose(Transform model, out Vector3 localPosition, out Quaternion localRotation, out float localScale)
    {
        localPosition = Vector3.zero;
        localRotation = Quaternion.identity;
        localScale = 1f;

        var source = PrefabUtility.GetCorrespondingObjectFromSource(model.gameObject);
        string path = source != null ? AssetDatabase.GetAssetPath(source) : null;
        var importer = string.IsNullOrEmpty(path) ? null : AssetImporter.GetAtPath(path) as ModelImporter;
        if (importer == null) return false;
        HumanDescription description = importer.humanDescription;
        if (description.human == null || description.skeleton == null) return false;

        string BoneName(string humanName) => description.human.FirstOrDefault(h => h.humanName == humanName).boneName;

        var instance = Object.Instantiate(source);
        instance.hideFlags = HideFlags.HideAndDontSave;
        try
        {
            instance.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            instance.transform.localScale = model.localScale; // 和场景里的骷髅一样大

            var all = instance.GetComponentsInChildren<Transform>(true);
            Transform Find(string name) => name == null ? null : all.FirstOrDefault(t => t != instance.transform && t.name == name);

            // 摆成骨骼定义里的 T 字姿势（Setup Enemy Animation 已经把手臂抬平了）
            foreach (var bone in description.skeleton)
            {
                var t = Find(bone.name);
                if (t == null) continue;
                t.localPosition = bone.position;
                t.localRotation = bone.rotation;
            }

            Transform forearm = Find(BoneName("LeftLowerArm"));
            Transform hand = Find(BoneName("LeftHand"));
            Transform leftShoulder = Find(BoneName("LeftUpperArm"));
            Transform rightShoulder = Find(BoneName("RightUpperArm"));
            if (forearm == null || hand == null || leftShoulder == null || rightShoulder == null) return false;

            Vector3 up = Vector3.up;
            Vector3 right = rightShoulder.position - leftShoulder.position;
            right.y = 0f;
            if (right.sqrMagnitude < 1e-6f) return false;
            Vector3 forward = Vector3.Cross(right.normalized, up);

            // 和主角一样：盾绑在前臂中间的外侧（T 字姿势时手背朝上），盾的上方朝前
            Vector3 center = Vector3.Lerp(forearm.position, hand.position, 0.5f) + up * ArmOffset;
            Quaternion rotation = Quaternion.LookRotation(forward, up);

            localPosition = forearm.InverseTransformPoint(center);
            localRotation = Quaternion.Inverse(forearm.rotation) * rotation;
            float boneScale = forearm.lossyScale.x;
            localScale = boneScale > 1e-5f ? 1f / boneScale : 1f;
            return true;
        }
        finally
        {
            Object.DestroyImmediate(instance);
        }
    }

    /// <summary>没有 KiteShield 模型时，用方块拼一面盾（和主角的方块盾一样）</summary>
    static void BuildBoxShield(Transform mount)
    {
        for (int i = mount.childCount - 1; i >= 0; i--)
            Undo.DestroyObjectImmediate(mount.GetChild(i).gameObject);
        var wood = GetMaterial("Shieldman_Wood", new Color(0.3f, 0.2f, 0.12f), 0f, 0.25f);
        var iron = GetMaterial("Shieldman_Iron", new Color(0.42f, 0.42f, 0.44f), 0.8f, 0.5f);
        AddPart(mount, PrimitiveType.Cube, new Vector3(0f, 0.02f, 0f), new Vector3(0.5f, 0.03f, 0.72f), wood);
        AddPart(mount, PrimitiveType.Cube, new Vector3(0f, 0.025f, 0f), new Vector3(0.54f, 0.025f, 0.76f), iron);
        AddPart(mount, PrimitiveType.Sphere, new Vector3(0f, 0.05f, 0f), new Vector3(0.14f, 0.07f, 0.14f), iron);
    }

    static void AddPart(Transform parent, PrimitiveType type, Vector3 position, Vector3 scale, Material material)
    {
        var part = GameObject.CreatePrimitive(type);
        Object.DestroyImmediate(part.GetComponent<Collider>()); // 盾不挡路，也不参与命中判定
        part.transform.SetParent(parent, false);
        part.transform.localPosition = position;
        part.transform.localScale = scale;
        part.GetComponent<Renderer>().sharedMaterial = material;
        Undo.RegisterCreatedObjectUndo(part, "Create Enemy Shield Part");
    }

    static Material GetMaterial(string name, Color color, float metallic, float smoothness)
    {
        if (!AssetDatabase.IsValidFolder(MaterialFolder)) AssetDatabase.CreateFolder("Assets/Materials", "Shieldman");
        string path = $"{MaterialFolder}/{name}.mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material != null) return material;
        material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        material.SetColor("_BaseColor", color);
        material.SetFloat("_Metallic", metallic);
        material.SetFloat("_Smoothness", smoothness);
        AssetDatabase.CreateAsset(material, path);
        return material;
    }
}
