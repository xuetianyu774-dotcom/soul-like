using UnityEngine;

/// <summary>
/// 弓箭手骷髅：挂在敌人身上（需要 EnemyAI），配合招式表里 projectile = true 的招使用。
///   - 射箭的招只在“看得到玩家、中间没有墙”时才会用（EnemyAI.PatternFilter）
///   - 抬手（Windup）= 搭箭、拉弓、瞄准；出伤害（Active）那一刻放箭（Arrow）
///   - 瞄准时转身侧对玩家，左手举弓、右手拉弦（ArcherIK 用 IK 摆手臂，不需要专门的射箭动画）
///   - 弓、弦、手上那支箭都是代码生成的，不用模型文件
/// 瞄准的方向只在左右 maxAimYaw 度之内修正：看准时机往侧面翻滚就能躲开。
/// 用菜单 Tools → Soul-like → Apply Combat Update 自动配置。
/// </summary>
[DefaultExecutionOrder(60)] // 在 EnemyAI、EnemyAnimator 之后
[RequireComponent(typeof(EnemyAI))]
public class EnemyArcher : MonoBehaviour
{
    [Header("箭")]
    public float arrowSpeed = 30f;
    [Tooltip("箭的重力（越大掉得越快）。瞄准时会自动往上抬一点补偿")]
    public float arrowGravity = 6f;
    [Tooltip("打中玩家时的击退")]
    public float arrowKnockback = 3f;
    [Tooltip("放箭时最多能往左右修正多少度（越小越容易侧滚躲开）")]
    public float maxAimYaw = 18f;
    [Tooltip("瞄准玩家身上多高的地方（米）")]
    public float aimHeight = 1.2f;

    [Header("姿势")]
    [Tooltip("瞄准时身体侧转多少度（左肩对着玩家）")]
    public float stanceTurn = 50f;
    [Tooltip("弓的长度（米）")]
    public float bowLength = 1.25f;

    [Header("材质（Setup 会自动设置，空着就用默认颜色）")]
    public Material bowMaterial;
    public Material stringMaterial;
    public Material arrowWoodMaterial;
    public Material arrowMetalMaterial;

    /// <summary>瞄准姿势的权重（0 = 平常姿势，1 = 举弓瞄准）。ArcherIK 用</summary>
    public float AimWeight { get; private set; }
    /// <summary>拉弓拉了多少（0 = 刚搭箭，1 = 拉满）。ArcherIK 用</summary>
    public float Draw { get; private set; }
    /// <summary>瞄准的点（玩家胸口）</summary>
    public Vector3 AimTarget { get; private set; }
    /// <summary>左手臂长（米，世界坐标）</summary>
    public float LeftArmLength { get; private set; }
    public float Scale => transform.lossyScale.y;

    EnemyAI ai;
    EnemyHealth health;
    PlayerStats player;
    Animator animator;
    Transform model;
    Renderer body;
    Transform leftLowerArm, leftHand, rightHand;

    Transform bow;
    Renderer[] bowRenderers;
    LineRenderer bowString;
    GameObject nockedArrow;
    Vector3 tipTop, tipBottom, stringRest; // 弓的本地坐标

    AttackData drawSoundFor;

    void Awake()
    {
        ai = GetComponent<EnemyAI>();
        health = GetComponent<EnemyHealth>();
    }

    void OnEnable()
    {
        ai.PatternFilter = CanUsePattern;
        ai.ActiveStarted += OnActiveStarted;
    }

    void OnDisable()
    {
        if (ai.PatternFilter == (System.Func<EnemyAttackPattern, bool>)CanUsePattern) ai.PatternFilter = null;
        ai.ActiveStarted -= OnActiveStarted;
    }

    void Start()
    {
        animator = GetComponentInChildren<Animator>();
        if (animator != null && animator.isHuman)
        {
            model = animator.transform;
            leftLowerArm = animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
            leftHand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
            rightHand = animator.GetBoneTransform(HumanBodyBones.RightHand);
            var upper = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            if (upper != null && leftLowerArm != null && leftHand != null)
                LeftArmLength = Vector3.Distance(upper.position, leftLowerArm.position) + Vector3.Distance(leftLowerArm.position, leftHand.position);
            var skinned = model.GetComponentInChildren<SkinnedMeshRenderer>();
            body = skinned != null ? skinned : (Renderer)model.GetComponentInChildren<Renderer>();
        }
        if (LeftArmLength <= 0.01f) LeftArmLength = 0.55f * Scale;
        BuildBow();
    }

    // ===================== 什么时候能射 =====================

    static bool IsBowPattern(EnemyAttackPattern pattern)
    {
        if (pattern.hits == null) return false;
        foreach (var hit in pattern.hits)
            if (hit.projectile) return true;
        return false;
    }

    bool CanUsePattern(EnemyAttackPattern pattern) => !IsBowPattern(pattern) || HasLineOfFire();

    /// <summary>从胸口到玩家胸口之间没有墙（别的敌人不算，箭会穿过去）</summary>
    bool HasLineOfFire()
    {
        if (!FindPlayer()) return false;
        Vector3 from = transform.position + Vector3.up * 1.4f * Scale;
        Vector3 to = PlayerChest();
        Vector3 delta = to - from;
        foreach (var hit in Physics.SphereCastAll(from, 0.1f, delta.normalized, delta.magnitude, ~0, QueryTriggerInteraction.Ignore))
        {
            Transform other = hit.collider.transform;
            if (other.IsChildOf(transform)) continue;
            if (other.GetComponentInParent<EnemyHealth>() != null) continue;
            if (other.GetComponentInParent<PlayerStats>() != null) continue;
            return false;
        }
        return true;
    }

    bool FindPlayer()
    {
        if (player == null) player = FindAnyObjectByType<PlayerStats>();
        return player != null;
    }

    Vector3 PlayerChest() => player.transform.position + Vector3.up * aimHeight;

    // ===================== 拉弓 / 放箭 =====================

    void Update()
    {
        AttackData hit = health.IsAlive ? ai.CurrentAttack : null;
        float targetWeight = 0f, targetDraw = 0f;
        if (hit != null && hit.projectile)
        {
            float t = ai.PhaseTime;
            switch (ai.Phase)
            {
                case AttackPhase.Windup:
                    float f = t / Mathf.Max(0.01f, hit.windup);
                    targetWeight = Smooth(0f, 0.3f, f);
                    targetDraw = Smooth(0.3f, 0.85f, f);
                    // 拉弓的吱呀声：每一箭放一次（听声音也能知道要射了）
                    if (f >= 0.3f && drawSoundFor != hit)
                    {
                        drawSoundFor = hit;
                        GameFeel.Play(Sfx.BowDraw, transform.position + Vector3.up * 1.4f * Scale, 0.7f, Random.Range(0.95f, 1.05f));
                    }
                    break;
                case AttackPhase.Active:
                    targetWeight = 1f;
                    break;
                case AttackPhase.Recovery:
                    targetWeight = 1f - Smooth(0f, Mathf.Clamp(hit.recovery, 0.1f, 0.5f), t);
                    break;
            }
        }
        if (hit == null) drawSoundFor = null;

        float dt = Time.deltaTime;
        AimWeight = Mathf.MoveTowards(AimWeight, targetWeight, dt * 5f);
        Draw = targetDraw >= Draw ? targetDraw : Mathf.MoveTowards(Draw, targetDraw, dt * 15f); // 放箭时弦一下子弹回去

        AimTarget = FindPlayer() ? PlayerChest() : transform.position + Vector3.up * 1.4f * Scale + transform.forward * 10f;

        // 侧身：左肩对着玩家（转的是模型，不影响 AI 的朝向）
        if (model != null) model.localRotation = Quaternion.Euler(0f, stanceTurn * AimWeight, 0f);
    }

    void OnActiveStarted(AttackData hit)
    {
        if (hit.projectile) Fire(hit);
    }

    void Fire(AttackData hit)
    {
        if (!FindPlayer()) return;
        Vector3 origin = bow != null ? NockPoint() : transform.position + Vector3.up * 1.4f * Scale;
        Vector3 target = PlayerChest();
        Vector3 toTarget = target - origin;

        // 补偿重力：飞过去要多久，就往上抬多少
        float time = toTarget.magnitude / Mathf.Max(1f, arrowSpeed);
        Vector3 direction = (toTarget + Vector3.up * 0.5f * arrowGravity * time * time).normalized;

        // 左右只修正 maxAimYaw 度：出手前往侧面翻滚就能躲开
        Vector3 flat = new Vector3(direction.x, 0f, direction.z);
        Vector3 forward = new Vector3(transform.forward.x, 0f, transform.forward.z);
        if (flat.sqrMagnitude > 0.0001f && forward.sqrMagnitude > 0.0001f)
        {
            float yaw = Vector3.SignedAngle(forward, flat, Vector3.up);
            float clamped = Mathf.Clamp(yaw, -maxAimYaw, maxAimYaw);
            direction = Quaternion.AngleAxis(clamped - yaw, Vector3.up) * direction;
        }

        Arrow.Fire(origin, direction * arrowSpeed, arrowGravity, hit.damage * ai.damageMultiplier, arrowKnockback,
                   transform, WoodMaterial(), MetalMaterial());
        GameFeel.Play(Sfx.BowRelease, origin, 0.9f, Random.Range(0.95f, 1.05f));
        Draw = 0f;
    }

    static float Smooth(float a, float b, float x)
    {
        float t = Mathf.Clamp01((x - a) / Mathf.Max(0.0001f, b - a));
        return t * t * (3f - 2f * t);
    }

    // ===================== 弓、弦、手上的箭 =====================

    void LateUpdate()
    {
        if (bow == null) return;
        bool visible = body == null || body.enabled;
        foreach (var r in bowRenderers) r.enabled = visible;
        bowString.enabled = visible;

        if (leftHand != null && leftLowerArm != null)
        {
            // 弓握在左手：弓背朝手臂伸出去的方向，弓身和手臂垂直
            Vector3 arm = (leftHand.position - leftLowerArm.position).normalized;
            // 举平的时候弓竖着；手臂垂下来的时候弓横着朝前
            float hanging = Smooth(0.5f, 0.9f, Mathf.Abs(Vector3.Dot(arm, Vector3.up)));
            Vector3 candidate = Vector3.Slerp(Vector3.up, transform.forward, hanging);
            Vector3 up = Vector3.ProjectOnPlane(candidate, arm);
            if (up.sqrMagnitude < 0.0001f) up = Vector3.ProjectOnPlane(transform.right, arm);
            bow.SetPositionAndRotation(leftHand.position + arm * 0.07f * Scale, Quaternion.LookRotation(arm, up.normalized));
        }
        else
        {
            bow.position = transform.position + Vector3.up * 1.1f * Scale + transform.right * -0.3f * Scale;
            bow.rotation = transform.rotation;
        }

        Vector3 nock = NockPoint();
        bowString.SetPosition(0, bow.TransformPoint(tipTop));
        bowString.SetPosition(1, nock);
        bowString.SetPosition(2, bow.TransformPoint(tipBottom));

        // 搭在弦上的箭：拉弓的时候才有
        AttackData hit = ai.CurrentAttack;
        bool showArrow = visible && hit != null && hit.projectile && ai.Phase == AttackPhase.Windup
                         && ai.PhaseTime > hit.windup * 0.2f && AimWeight > 0.3f;
        nockedArrow.SetActive(showArrow);
        if (showArrow)
        {
            Vector3 toGrip = bow.position + bow.forward * 0.05f - nock;
            if (toGrip.sqrMagnitude > 0.0001f)
                nockedArrow.transform.SetPositionAndRotation(nock, Quaternion.LookRotation(toGrip, bow.up));
        }
    }

    /// <summary>弦中间（搭箭的地方）：拉弓时跟着右手走</summary>
    Vector3 NockPoint()
    {
        Vector3 rest = bow.TransformPoint(stringRest);
        if (rightHand == null || Draw <= 0.001f) return rest;
        return Vector3.Lerp(rest, rightHand.position, Draw);
    }

    void BuildBow()
    {
        float s = Scale;
        var root = new GameObject("Bow");
        root.transform.SetParent(transform, false);
        // 网格本身按世界尺寸生成，所以抵消掉敌人本身的缩放
        Vector3 parentScale = transform.lossyScale;
        root.transform.localScale = new Vector3(1f / parentScale.x, 1f / parentScale.y, 1f / parentScale.z);
        bow = root.transform;

        var mesh = BuildBowMesh(bowLength * s, out tipTop, out tipBottom);
        stringRest = new Vector3(0f, 0f, (tipTop.z + tipBottom.z) * 0.5f);
        root.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = root.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = bowMaterial != null ? bowMaterial : DefaultMaterial("Bow", new Color(0.32f, 0.2f, 0.11f), false);

        // 握把上缠的皮
        var grip = GameObject.CreatePrimitive(PrimitiveType.Cube);
        grip.name = "Grip";
        Destroy(grip.GetComponent<Collider>());
        grip.transform.SetParent(bow, false);
        grip.transform.localPosition = new Vector3(0f, 0f, -0.005f * s);
        grip.transform.localScale = new Vector3(0.05f, 0.14f, 0.045f) * s;
        grip.GetComponent<Renderer>().sharedMaterial = WoodMaterial();

        bowRenderers = new Renderer[] { renderer, grip.GetComponent<Renderer>() };

        var stringObject = new GameObject("String");
        stringObject.transform.SetParent(bow, false);
        bowString = stringObject.AddComponent<LineRenderer>();
        bowString.positionCount = 3;
        bowString.useWorldSpace = true;
        bowString.widthMultiplier = 0.006f * s;
        bowString.numCapVertices = 0;
        bowString.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        bowString.sharedMaterial = stringMaterial != null ? stringMaterial : DefaultMaterial("BowString", new Color(0.8f, 0.76f, 0.66f), true);

        nockedArrow = Arrow.BuildVisual(transform, WoodMaterial(), MetalMaterial());
        nockedArrow.name = "NockedArrow";
        nockedArrow.SetActive(false);
    }

    /// <summary>
    /// 弓的网格：沿着弓身（Y 轴）做一圈一圈的方形截面，中间粗两头细；
    /// 两臂往后（-Z，拉弓的人那边）弯，弓梢再往前翘一点（反曲弓）
    /// </summary>
    static Mesh BuildBowMesh(float length, out Vector3 top, out Vector3 bottom)
    {
        const int segments = 24;
        float k = length / 1.25f;
        var vertices = new System.Collections.Generic.List<Vector3>();
        var triangles = new System.Collections.Generic.List<int>();

        Vector3 Center(float u) // u: -1（下梢）~ 1（上梢）
        {
            float a = Mathf.Abs(u);
            float recurve = Smooth(0.78f, 1f, a);
            float z = (-0.17f * u * u + 0.07f * recurve * recurve) * k;
            return new Vector3(0f, u * length * 0.5f, z);
        }

        var rings = new Vector3[segments + 1][];
        for (int i = 0; i <= segments; i++)
        {
            float u = -1f + 2f * i / segments;
            float a = Mathf.Abs(u);
            Vector3 c = Center(u);
            Vector3 tangent = (Center(Mathf.Min(1f, u + 0.01f)) - Center(Mathf.Max(-1f, u - 0.01f))).normalized;
            Vector3 normal = new Vector3(0f, -tangent.z, tangent.y); // 在 YZ 平面里和弓身垂直
            float width = Mathf.Lerp(0.04f, 0.016f, a) * k * 0.5f;
            float thick = Mathf.Lerp(0.034f, 0.012f, a) * k * 0.5f;
            rings[i] = new[]
            {
                c + Vector3.right * width + normal * thick,
                c - Vector3.right * width + normal * thick,
                c - Vector3.right * width - normal * thick,
                c + Vector3.right * width - normal * thick,
            };
        }

        // 四个面分开存顶点，法线才是平的
        for (int side = 0; side < 4; side++)
        {
            int next = (side + 1) % 4;
            int start = vertices.Count;
            for (int i = 0; i <= segments; i++)
            {
                vertices.Add(rings[i][side]);
                vertices.Add(rings[i][next]);
            }
            for (int i = 0; i < segments; i++)
            {
                int a0 = start + i * 2, a1 = a0 + 1, b0 = a0 + 2, b1 = a0 + 3;
                triangles.Add(a0); triangles.Add(b0); triangles.Add(a1);
                triangles.Add(a1); triangles.Add(b0); triangles.Add(b1);
            }
        }

        var mesh = new Mesh { name = "BowMesh" };
        mesh.SetVertices(vertices);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();

        // 弦挂在弓梢往里一点的地方
        top = Center(0.98f);
        bottom = Center(-0.98f);
        return mesh;
    }

    Material WoodMaterial() => arrowWoodMaterial != null ? arrowWoodMaterial : (arrowWoodMaterial = DefaultMaterial("ArrowWood", new Color(0.45f, 0.33f, 0.2f), false));
    Material MetalMaterial() => arrowMetalMaterial != null ? arrowMetalMaterial : (arrowMetalMaterial = DefaultMaterial("ArrowMetal", new Color(0.35f, 0.36f, 0.38f), false));

    static Material DefaultMaterial(string name, Color color, bool unlit)
    {
        var shader = Shader.Find(unlit ? "Universal Render Pipeline/Unlit" : "Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");
        var material = new Material(shader) { name = name };
        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
        material.color = color;
        return material;
    }
}
