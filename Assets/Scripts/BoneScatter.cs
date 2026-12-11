using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 骷髅死的时候散架：模型按骨头切成十几块（头骨、胸腔、骨盆、上臂、前臂、手、大腿、小腿、脚，再加上剑、盾），
/// 每块带物理，顺着死前的动作散开，哗啦一声堆在地上。骨头一直留着，敌人复活（篝火休息、玩家死亡）时才清掉。
///
/// 不用手动加：EnemyHealth 的 Scatter Bones 勾着、身体是骨头（Hit Material = Bone）的敌人，开始游戏时会自动加上（Boss 除外）。
/// 想调参数：自己在敌人身上 Add Component → Bone Scatter，就用你调的数值。
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(EnemyHealth))]
[DefaultExecutionOrder(60)] // 在 EnemyAnimator 之后：记下的骨头速度包括被踢死往外倒的那一下
public class BoneScatter : MonoBehaviour
{
    [Tooltip("死后过多久散架（秒）：先让死亡动作踉跄一下，再垮成一堆骨头")]
    public float collapseDelay = 0.25f;
    [Tooltip("骨头往四周散开的速度（米/秒）")]
    public float burst = 0.8f;
    [Tooltip("往被打的方向（远离主角）飞的速度（米/秒）")]
    public float killPush = 1.2f;
    [Tooltip("多少秒后骨头停住不再动（之后就是地上的一堆骨头，不占物理计算）")]
    public float settleTime = 4f;
    [Tooltip("0 = 骨头一直留在地上，直到敌人复活；大于 0 = 过这么多秒后沉进地里消失")]
    public float sinkAfter = 0f;

    EnemyHealth health;
    Animator animator;
    SkinnedMeshRenderer skin;
    int[] vertexGroup;              // 每个顶点属于哪一块骨头
    Transform[] groupBones;         // 每一块骨头跟着哪根骨骼动（算散开时的速度）
    Vector3[] lastBonePositions, boneVelocities;
    bool tracking;
    readonly List<GameObject> pieces = new List<GameObject>();
    readonly List<Renderer> hidden = new List<Renderer>();
    CharacterController[] characters; // 主角和敌人：骨头不和它们碰

    static PhysicsMaterial boneMaterial;

    void Awake()
    {
        health = GetComponent<EnemyHealth>();
        animator = GetComponentInChildren<Animator>();
        // 模型可能有好几个蒙皮网格（比如旧模型藏起来了），用显示着的、顶点最多的那个
        foreach (var s in GetComponentsInChildren<SkinnedMeshRenderer>())
            if (s.sharedMesh != null && (skin == null || s.sharedMesh.vertexCount > skin.sharedMesh.vertexCount)) skin = s;
        if (skin != null && skin.sharedMesh.isReadable) BuildGroups();
    }

    void OnEnable()
    {
        health.Died += OnDied;
        health.Respawned += OnRespawned;
    }

    void OnDisable()
    {
        health.Died -= OnDied;
        health.Respawned -= OnRespawned;
        CancelInvoke(nameof(Shatter));
        tracking = false;
        ClearPieces();
    }

    void OnDied()
    {
        if (vertexGroup == null) return;
        ClearPieces();
        tracking = true;
        for (int i = 0; i < groupBones.Length; i++)
        {
            lastBonePositions[i] = groupBones[i] != null ? groupBones[i].position : transform.position;
            boneVelocities[i] = Vector3.zero;
        }
        // 被主角一脚踢下剑踢死：先往外倒在地上（EnemyAnimator 做），摔到地上才散架
        float delay = collapseDelay;
        var ai = GetComponent<EnemyAI>();
        var enemyAnimator = GetComponent<EnemyAnimator>();
        if (ai != null && enemyAnimator != null && Time.time - ai.KickedOffAt < 0.05f)
            delay = Mathf.Max(collapseDelay, enemyAnimator.kickToppleTime);
        Invoke(nameof(Shatter), delay);
    }

    void OnRespawned()
    {
        CancelInvoke(nameof(Shatter));
        tracking = false;
        ClearPieces();
        foreach (var r in hidden) if (r != null) r.enabled = true;
        hidden.Clear();
    }

    // 死亡动作播的这一小段里，记下每根骨骼怎么动的：散架时每块骨头接着这个速度飞
    void LateUpdate()
    {
        if (!tracking || Time.deltaTime <= 0f) return;
        for (int i = 0; i < groupBones.Length; i++)
        {
            if (groupBones[i] == null) continue;
            Vector3 position = groupBones[i].position;
            boneVelocities[i] = Vector3.Lerp(boneVelocities[i], (position - lastBonePositions[i]) / Time.deltaTime, 0.6f);
            lastBonePositions[i] = position;
        }
    }

    // ---------- 把模型按骨头分块 ----------

    /// <summary>人形骨骼 → 属于哪一块（手指、脚趾、下巴并到手、脚、头骨里）</summary>
    static string GroupName(HumanBodyBones bone)
    {
        string name = bone.ToString();
        string side = name.StartsWith("Left") ? "L" : name.StartsWith("Right") ? "R" : "";
        if (name.Contains("Thumb") || name.Contains("Index") || name.Contains("Middle") || name.Contains("Ring") || name.Contains("Little"))
            return side + "Hand";
        switch (bone)
        {
            case HumanBodyBones.Head: case HumanBodyBones.Jaw: case HumanBodyBones.LeftEye: case HumanBodyBones.RightEye: return "Skull";
            case HumanBodyBones.Neck: case HumanBodyBones.Chest: case HumanBodyBones.UpperChest:
            case HumanBodyBones.LeftShoulder: case HumanBodyBones.RightShoulder: return "Ribs";
            case HumanBodyBones.Hips: case HumanBodyBones.Spine: return "Pelvis";
            case HumanBodyBones.LeftUpperArm: case HumanBodyBones.RightUpperArm: return side + "UpperArm";
            case HumanBodyBones.LeftLowerArm: case HumanBodyBones.RightLowerArm: return side + "Forearm";
            case HumanBodyBones.LeftHand: case HumanBodyBones.RightHand: return side + "Hand";
            case HumanBodyBones.LeftUpperLeg: case HumanBodyBones.RightUpperLeg: return side + "Thigh";
            case HumanBodyBones.LeftLowerLeg: case HumanBodyBones.RightLowerLeg: return side + "Shin";
            case HumanBodyBones.LeftFoot: case HumanBodyBones.RightFoot: case HumanBodyBones.LeftToes: case HumanBodyBones.RightToes: return side + "Foot";
        }
        return "Pelvis";
    }

    void BuildGroups()
    {
        var mesh = skin.sharedMesh;
        var bones = skin.bones;
        var weights = mesh.boneWeights;
        if (bones == null || bones.Length == 0 || weights.Length != mesh.vertexCount) return;

        // 骨骼 → 人形骨骼（不是人形的骨骼往上找最近的人形骨骼，比如下巴、武器挂点）
        var human = new Dictionary<Transform, HumanBodyBones>();
        if (animator != null && animator.isHuman)
            for (var b = HumanBodyBones.Hips; b < HumanBodyBones.LastBone; b++)
            {
                var t = animator.GetBoneTransform(b);
                if (t != null && !human.ContainsKey(t)) human[t] = b;
            }

        var groupIndex = new Dictionary<string, int>();
        var groupBoneList = new List<Transform>();
        var boneGroup = new int[bones.Length];
        for (int i = 0; i < bones.Length; i++)
        {
            string name; Transform owner = bones[i];
            if (human.Count > 0)
            {
                while (owner != null && !human.ContainsKey(owner) && owner != transform) owner = owner.parent;
                name = owner != null && human.TryGetValue(owner, out var hb) ? GroupName(hb) : "Pelvis";
                if (owner == null || !human.ContainsKey(owner)) owner = bones[i];
            }
            else name = bones[i] != null ? bones[i].name : "Bone" + i; // 不是人形骨骼：每根骨骼一块
            if (!groupIndex.TryGetValue(name, out int g))
            {
                g = groupBoneList.Count;
                groupIndex[name] = g;
                groupBoneList.Add(owner);
            }
            boneGroup[i] = g;
        }

        vertexGroup = new int[weights.Length];
        for (int v = 0; v < weights.Length; v++)
        {
            var w = weights[v];
            int best = w.boneIndex0; float bestWeight = w.weight0;
            if (w.weight1 > bestWeight) { best = w.boneIndex1; bestWeight = w.weight1; }
            if (w.weight2 > bestWeight) { best = w.boneIndex2; bestWeight = w.weight2; }
            if (w.weight3 > bestWeight) { best = w.boneIndex3; }
            vertexGroup[v] = best >= 0 && best < boneGroup.Length ? boneGroup[best] : 0;
        }
        groupBones = groupBoneList.ToArray();
        lastBonePositions = new Vector3[groupBones.Length];
        boneVelocities = new Vector3[groupBones.Length];
    }

    // ---------- 散架 ----------

    void Shatter()
    {
        tracking = false;
        if (skin == null || vertexGroup == null || !skin.gameObject.activeInHierarchy) return;
        if (boneMaterial == null)
            boneMaterial = new PhysicsMaterial("Bone") { bounciness = 0.15f, dynamicFriction = 0.7f, staticFriction = 0.9f, frictionCombine = PhysicsMaterialCombine.Maximum };

        // 往远离主角的方向倒
        Vector3 away = transform.forward * -1f;
        var player = FindAnyObjectByType<PlayerStats>();
        if (player != null)
        {
            Vector3 d = transform.position - player.transform.position; d.y = 0f;
            if (d.sqrMagnitude > 0.01f) away = d.normalized;
        }
        Vector3 center = skin.bounds.center;
        float scale = transform.lossyScale.y;
        characters = FindObjectsByType<CharacterController>(FindObjectsSortMode.None);

        // 1. 蒙皮网格：按现在的姿势算出每个顶点在哪（自己按骨骼算，Unity 的 BakeMesh 遇到缩放过的模型位置会偏），再按骨头切块
        var source = skin.sharedMesh;
        Vector3[] vertices = source.vertices, normals = source.normals;
        Vector4[] tangents = source.tangents;
        Vector2[] uv = source.uv;
        Pose(source, vertices, normals, tangents);
        var materials = skin.sharedMaterials;
        for (int sub = 0; sub < source.subMeshCount; sub++)
        {
            var triangles = source.GetTriangles(sub);
            var byGroup = new Dictionary<int, List<int>>();
            for (int t = 0; t < triangles.Length; t += 3)
            {
                int a = vertexGroup[triangles[t]], b = vertexGroup[triangles[t + 1]], c = vertexGroup[triangles[t + 2]];
                int g = b == c ? b : a; // 三个顶点里有两个是同一块的，就归那一块
                if (!byGroup.TryGetValue(g, out var list)) byGroup[g] = list = new List<int>();
                list.Add(triangles[t]); list.Add(triangles[t + 1]); list.Add(triangles[t + 2]);
            }
            var material = materials.Length > 0 ? materials[Mathf.Min(sub, materials.Length - 1)] : null;
            foreach (var pair in byGroup)
                MakeSkinPiece(pair.Value, vertices, normals, tangents, uv, material, pair.Key, center, away, scale);
        }
        skin.enabled = false;
        hidden.Add(skin);

        // 2. 挂在骨头上的普通模型（盾、弓、头盔……）：整个掉下来
        var root = animator != null ? animator.transform : skin.transform.parent;
        foreach (var r in root.GetComponentsInChildren<MeshRenderer>())
        {
            if (!r.enabled) continue;
            if (r.transform.parent != null && r.transform.parent.GetComponentInParent<MeshRenderer>() is MeshRenderer parent && parent.enabled
                && parent.transform.IsChildOf(root)) continue; // 子物体跟着父物体一起掉（比如盾上的装饰）
            MakePropPiece(r, center, away, scale);
            r.enabled = false;
            hidden.Add(r);
        }

        GameFeel.BonesCollapse(transform.position + Vector3.up * 0.3f * scale, scale);
        StartCoroutine(Settle());
    }

    /// <summary>蒙皮：每个顶点 = 各骨骼（现在的姿势 × 绑定姿势的逆）按权重混合。结果是世界坐标，直接改在传进来的数组里</summary>
    void Pose(Mesh mesh, Vector3[] vertices, Vector3[] normals, Vector4[] tangents)
    {
        var bones = skin.bones;
        var bindposes = mesh.bindposes;
        var weights = mesh.boneWeights;
        var matrices = new Matrix4x4[bones.Length];
        for (int i = 0; i < bones.Length; i++)
            matrices[i] = bones[i] != null && i < bindposes.Length ? bones[i].localToWorldMatrix * bindposes[i] : skin.transform.localToWorldMatrix;
        for (int v = 0; v < vertices.Length; v++)
        {
            var w = weights[v];
            Matrix4x4 m = Blend(matrices, w);
            vertices[v] = m.MultiplyPoint3x4(vertices[v]);
            if (v < normals.Length) normals[v] = m.MultiplyVector(normals[v]).normalized;
            if (v < tangents.Length)
            {
                Vector3 t = m.MultiplyVector(tangents[v]).normalized;
                tangents[v] = new Vector4(t.x, t.y, t.z, tangents[v].w);
            }
        }
    }

    static Matrix4x4 Blend(Matrix4x4[] matrices, BoneWeight w)
    {
        var m = new Matrix4x4();
        Add(ref m, matrices, w.boneIndex0, w.weight0);
        Add(ref m, matrices, w.boneIndex1, w.weight1);
        Add(ref m, matrices, w.boneIndex2, w.weight2);
        Add(ref m, matrices, w.boneIndex3, w.weight3);
        return m;
    }

    static void Add(ref Matrix4x4 m, Matrix4x4[] matrices, int index, float weight)
    {
        if (weight <= 0f || index < 0 || index >= matrices.Length) return;
        var b = matrices[index];
        for (int i = 0; i < 16; i++) m[i] += b[i] * weight;
    }

    void MakeSkinPiece(List<int> triangles, Vector3[] vertices, Vector3[] normals, Vector4[] tangents, Vector2[] uv,
        Material material, int group, Vector3 center, Vector3 away, float scale)
    {
        var remap = new Dictionary<int, int>();
        var v = new List<Vector3>(); var n = new List<Vector3>(); var tg = new List<Vector4>(); var u = new List<Vector2>();
        var tris = new int[triangles.Count];
        var bounds = new Bounds();
        for (int i = 0; i < triangles.Count; i++)
        {
            int src = triangles[i];
            if (!remap.TryGetValue(src, out int dst))
            {
                dst = v.Count;
                remap[src] = dst;
                Vector3 world = vertices[src];
                if (dst == 0) bounds = new Bounds(world, Vector3.zero); else bounds.Encapsulate(world);
                v.Add(world);
                if (normals.Length > 0) n.Add(normals[src]);
                if (tangents.Length > 0) tg.Add(tangents[src]);
                if (uv.Length > 0) u.Add(uv[src]);
            }
            tris[i] = dst;
        }
        if (v.Count < 3) return;
        Vector3 pivot = bounds.center;
        for (int i = 0; i < v.Count; i++) v[i] -= pivot;

        var mesh = new Mesh { name = "Bone_" + group };
        mesh.SetVertices(v);
        if (n.Count == v.Count) mesh.SetNormals(n);
        if (tg.Count == v.Count) mesh.SetTangents(tg);
        if (u.Count == v.Count) mesh.SetUVs(0, u);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateBounds();

        var go = new GameObject(mesh.name);
        go.transform.position = pivot;
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterial = material;
        Collider collider;
        Vector3 size = mesh.bounds.size;
        if (v.Count >= 8 && Mathf.Min(size.x, Mathf.Min(size.y, size.z)) > 0.01f)
        {
            var meshCollider = go.AddComponent<MeshCollider>();
            meshCollider.convex = true;
            meshCollider.sharedMesh = mesh;
            collider = meshCollider;
        }
        else
        {
            var box = go.AddComponent<BoxCollider>();
            box.size = Vector3.Max(size, Vector3.one * 0.03f);
            collider = box;
        }
        Vector3 velocity = groupBones[group] != null ? boneVelocities[group] : Vector3.zero;
        AddBody(go, collider, mesh, size, velocity, center, away, scale);
    }

    void MakePropPiece(MeshRenderer source, Vector3 center, Vector3 away, float scale)
    {
        var filter = source.GetComponent<MeshFilter>();
        if (filter == null || filter.sharedMesh == null) return;
        var go = new GameObject(source.name + "_Dropped");
        go.transform.SetPositionAndRotation(source.transform.position, source.transform.rotation);
        go.transform.localScale = source.transform.lossyScale;
        go.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
        go.AddComponent<MeshRenderer>().sharedMaterials = source.sharedMaterials;
        var box = go.AddComponent<BoxCollider>();
        box.center = filter.sharedMesh.bounds.center;
        box.size = Vector3.Max(filter.sharedMesh.bounds.size, Vector3.one * 0.02f);
        Vector3 worldSize = Vector3.Scale(filter.sharedMesh.bounds.size, go.transform.lossyScale);
        AddBody(go, box, null, worldSize, Vector3.zero, center, away, scale);
    }

    void AddBody(GameObject go, Collider collider, Mesh ownedMesh, Vector3 size, Vector3 velocity, Vector3 center, Vector3 away, float scale)
    {
        go.layer = 2; // Ignore Raycast：挡不住镜头、视线
        collider.sharedMaterial = boneMaterial;
        var body = go.AddComponent<Rigidbody>();
        body.mass = Mathf.Clamp(size.x * size.y * size.z * 300f, 0.2f, 6f);
        body.interpolation = RigidbodyInterpolation.Interpolate;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        body.angularDamping = 0.8f;
        // 接着死亡动作的速度飞，再往四周、往远离主角的方向散开（太快的动作速度削一下，免得飞太远）
        Vector3 outward = go.transform.position - center; outward.y = 0f;
        outward = outward.sqrMagnitude > 0.0001f ? outward.normalized : Random.insideUnitCircle.normalized;
        Vector3 v = Vector3.ClampMagnitude(velocity, 2.5f * scale)
                    + (outward * burst * Random.Range(0.4f, 1.2f) + away * killPush * Random.Range(0.4f, 1f)) * Mathf.Sqrt(scale)
                    + Vector3.up * Random.Range(0f, 0.6f);
        body.linearVelocity = v;
        body.angularVelocity = Random.insideUnitSphere * 5f;
        // 不和主角、敌人碰（走过去不会被骨头绊住）
        foreach (var cc in characters) if (cc != null) Physics.IgnoreCollision(collider, cc);
        go.AddComponent<BonePiece>().ownedMesh = ownedMesh;
        pieces.Add(go);
    }

    IEnumerator Settle()
    {
        float startY = transform.position.y;
        yield return new WaitForSeconds(settleTime);
        // 停住：不再算物理，就是地上的一堆骨头。掉下悬崖的直接删掉
        for (int i = pieces.Count - 1; i >= 0; i--)
        {
            var go = pieces[i];
            if (go == null) { pieces.RemoveAt(i); continue; }
            if (go.transform.position.y < startY - 15f) { Destroy(go); pieces.RemoveAt(i); continue; }
            var body = go.GetComponent<Rigidbody>();
            if (body != null) body.isKinematic = true;
            var collider = go.GetComponent<Collider>();
            if (collider != null) collider.enabled = false;
        }
        if (sinkAfter <= 0f) yield break;

        yield return new WaitForSeconds(Mathf.Max(0f, sinkAfter - settleTime));
        // 慢慢沉进地里
        float t = 0f;
        var starts = new List<Vector3>();
        foreach (var go in pieces) starts.Add(go != null ? go.transform.position : Vector3.zero);
        while (t < 2f)
        {
            t += Time.deltaTime;
            for (int i = 0; i < pieces.Count; i++)
                if (pieces[i] != null) pieces[i].transform.position = starts[i] + Vector3.down * (t / 2f) * 0.4f * transform.lossyScale.y;
            yield return null;
        }
        ClearPieces();
    }

    void ClearPieces()
    {
        StopAllCoroutines();
        foreach (var go in pieces) if (go != null) Destroy(go);
        pieces.Clear();
    }
}
