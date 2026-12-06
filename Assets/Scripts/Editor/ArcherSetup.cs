using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 弓箭手的模型配置（Setup Enemy Animation 换完骷髅模型后自动调用）：
///   1. 模型上加 ArcherIK（用 IK 摆拉弓的姿势）
///   2. 弓、弦、箭的材质（Assets/Materials/Archer）
///   3. 骷髅模型手里自带一把剑：复制一份网格，把右手上那把剑的三角面删掉，换给弓箭手用。
///      复制出来的网格放在 Assets/DungeonCharacters/Generated（第三方素材，和原模型一样不上传 GitHub）。
/// </summary>
public static class ArcherSetup
{
    const string MaterialFolder = "Assets/Materials/Archer";
    const string GeneratedFolder = "Assets/DungeonCharacters/Generated";
    const string NoSwordSuffix = "_NoSword";

    internal static void Setup(EnemyAI ai, StringBuilder report)
    {
        var archer = ai.GetComponent<EnemyArcher>();
        if (archer == null) return;
        Transform model = ai.transform.Find("Model");
        if (model == null) return;
        var animator = model.GetComponent<Animator>();

        var ik = model.GetComponent<ArcherIK>();
        if (ik == null) ik = Undo.AddComponent<ArcherIK>(model.gameObject);
        Undo.RecordObject(ik, "Setup Archer IK");
        ik.archer = archer;

        Undo.RecordObject(archer, "Setup Archer Materials");
        archer.bowMaterial = GetMaterial("Archer_Bow", new Color(0.3f, 0.19f, 0.1f), false, 0.35f);
        archer.stringMaterial = GetMaterial("Archer_String", new Color(0.78f, 0.74f, 0.64f), true, 0f);
        archer.arrowWoodMaterial = GetMaterial("Archer_ArrowWood", new Color(0.45f, 0.33f, 0.2f), false, 0.3f);
        archer.arrowMetalMaterial = GetMaterial("Archer_ArrowMetal", new Color(0.36f, 0.37f, 0.4f), false, 0.6f, 0.8f);
        EditorUtility.SetDirty(archer);

        var skinned = model.GetComponentInChildren<SkinnedMeshRenderer>();
        if (skinned == null || animator == null || !animator.isHuman) return;
        Mesh noSword = GetSwordlessMesh(skinned, animator, report);
        if (noSword != null && skinned.sharedMesh != noSword)
        {
            Undo.RecordObject(skinned, "Remove Archer Sword");
            skinned.sharedMesh = noSword;
        }
    }

    // ===================== 去掉手里的剑 =====================

    static Mesh GetSwordlessMesh(SkinnedMeshRenderer skinned, Animator animator, StringBuilder report)
    {
        Mesh source = skinned.sharedMesh;
        if (source == null) return null;
        if (source.name.EndsWith(NoSwordSuffix)) return source; // 已经换过了

        string path = $"{GeneratedFolder}/{source.name}{NoSwordSuffix}.asset";
        var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (existing != null) return existing;

        source = MakeReadable(source);
        if (source == null) { report.AppendLine("  Archer: mesh is not readable, sword kept"); return null; }

        Transform rightHand = animator.GetBoneTransform(HumanBodyBones.RightHand);
        Transform[] bones = skinned.bones;
        int handIndex = System.Array.IndexOf(bones, rightHand);
        if (rightHand == null || handIndex < 0) { report.AppendLine("  Archer: right hand bone not found, sword kept"); return null; }
        var rightSide = new HashSet<int>();
        for (int i = 0; i < bones.Length; i++)
            if (bones[i] != null && bones[i].IsChildOf(rightHand)) rightSide.Add(i);

        Vector3[] vertices = source.vertices;
        BoneWeight[] weights = source.boneWeights;
        Matrix4x4[] bindposes = source.bindposes;
        if (weights.Length != vertices.Length || handIndex >= bindposes.Length) return null;

        Vector3 hand = bindposes[handIndex].inverse.MultiplyPoint3x4(Vector3.zero); // 右手在网格坐标里的位置
        float bladeDistance = source.bounds.size.y * 0.22f;                         // 离手这么远的还挂在手上 = 剑身

        // 把连在一起的三角面分成一块一块（位置相同的顶点也算连着，UV 接缝不会把一块拆开）
        var parent = Enumerable.Range(0, vertices.Length).ToArray();
        int Find(int v) { while (parent[v] != v) v = parent[v] = parent[parent[v]]; return v; }
        void Union(int a, int b) { a = Find(a); b = Find(b); if (a != b) parent[a] = b; }

        var byPosition = new Dictionary<Vector3Int, int>();
        float cell = source.bounds.size.magnitude * 1e-5f;
        for (int v = 0; v < vertices.Length; v++)
        {
            var key = Vector3Int.RoundToInt(vertices[v] / Mathf.Max(cell, 1e-6f));
            if (byPosition.TryGetValue(key, out int other)) Union(v, other);
            else byPosition[key] = v;
        }
        var submeshTriangles = new List<int[]>();
        for (int sub = 0; sub < source.subMeshCount; sub++)
        {
            int[] tris = source.GetTriangles(sub);
            submeshTriangles.Add(tris);
            for (int i = 0; i < tris.Length; i += 3) { Union(tris[i], tris[i + 1]); Union(tris[i], tris[i + 2]); }
        }

        // 每一块：是不是全部挂在右手上、离手最远有多远
        var allRight = new Dictionary<int, bool>();
        var farthest = new Dictionary<int, float>();
        for (int v = 0; v < vertices.Length; v++)
        {
            int island = Find(v);
            bool right = rightSide.Contains(Dominant(weights[v]));
            allRight[island] = (allRight.TryGetValue(island, out bool r) ? r : true) && right;
            float d = Vector3.Distance(vertices[v], hand);
            farthest[island] = Mathf.Max(farthest.TryGetValue(island, out float f) ? f : 0f, d);
        }
        var removeIsland = new HashSet<int>(allRight.Where(p => p.Value && farthest[p.Key] > bladeDistance).Select(p => p.Key));
        if (removeIsland.Count == 0) { report.AppendLine("  Archer: no sword found in the mesh, kept as is"); return null; }

        var mesh = Object.Instantiate(source);
        mesh.name = source.name + NoSwordSuffix;
        int removed = 0;
        for (int sub = 0; sub < submeshTriangles.Count; sub++)
        {
            var kept = new List<int>();
            int[] tris = submeshTriangles[sub];
            for (int i = 0; i < tris.Length; i += 3)
            {
                if (removeIsland.Contains(Find(tris[i]))) { removed++; continue; }
                kept.Add(tris[i]); kept.Add(tris[i + 1]); kept.Add(tris[i + 2]);
            }
            mesh.SetTriangles(kept, sub);
        }

        EnsureFolder(GeneratedFolder);
        AssetDatabase.CreateAsset(mesh, path);
        report.AppendLine($"  Archer: removed the sword ({removed} triangles) → {path}");
        return mesh;
    }

    static int Dominant(BoneWeight w)
    {
        int bone = w.boneIndex0; float best = w.weight0;
        if (w.weight1 > best) { bone = w.boneIndex1; best = w.weight1; }
        if (w.weight2 > best) { bone = w.boneIndex2; best = w.weight2; }
        if (w.weight3 > best) { bone = w.boneIndex3; }
        return bone;
    }

    /// <summary>模型导入设置里没勾 Read/Write 的话勾上，重新导入，再把同名网格找回来</summary>
    static Mesh MakeReadable(Mesh mesh)
    {
        if (mesh.isReadable) return mesh;
        string path = AssetDatabase.GetAssetPath(mesh);
        if (!(AssetImporter.GetAtPath(path) is ModelImporter importer)) return null;
        importer.isReadable = true;
        importer.SaveAndReimport();
        return AssetDatabase.LoadAllAssetsAtPath(path).OfType<Mesh>().FirstOrDefault(m => m.name == mesh.name && m.isReadable);
    }

    // ===================== 材质 =====================

    static Material GetMaterial(string name, Color color, bool unlit, float smoothness, float metallic = 0f)
    {
        EnsureFolder(MaterialFolder);
        string path = $"{MaterialFolder}/{name}.mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material != null) return material;

        var shader = Shader.Find(unlit ? "Universal Render Pipeline/Unlit" : "Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");
        material = new Material(shader);
        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
        material.color = color;
        if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", smoothness);
        if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", metallic);
        AssetDatabase.CreateAsset(material, path);
        return material;
    }

    static void EnsureFolder(string folder)
    {
        if (AssetDatabase.IsValidFolder(folder)) return;
        string parent = System.IO.Path.GetDirectoryName(folder).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(folder));
    }
}
