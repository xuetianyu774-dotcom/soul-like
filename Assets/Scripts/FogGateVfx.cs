using UnityEngine;

/// <summary>
/// 雾门的样子：几层会流动的雾面（边缘柔和地化开）、在门里翻滚的雾团、往上飘的小光点，门后的光一明一暗。
/// 穿过去时雾被冲开、往穿的方向涌一下；Boss 打倒后雾门慢慢散掉。
///
/// 不用手动加：FogGate 开始时自动加上（原来那块半透明的墙只留碰撞，不显示）。
/// 想调参数：自己在雾门上 Add Component → Fog Gate Vfx。
/// </summary>
[RequireComponent(typeof(FogGate))]
public class FogGateVfx : MonoBehaviour
{
    [Tooltip("雾的颜色（alpha = 雾面有多浓）")]
    public Color fogColor = new Color(0.85f, 0.89f, 1f, 0.8f);
    [Tooltip("雾门中间那层底色雾有多不透明（1 = 完全看不见门后面）。浓一点，玩家就看不见 Boss 房里面")]
    [Range(0f, 1f)] public float coreOpacity = 0.93f;
    [Tooltip("底色雾的颜色")]
    public Color coreColor = new Color(0.38f, 0.41f, 0.5f, 1f);
    [Tooltip("雾面有几层（层与层之间往不同方向流，看起来有厚度）")]
    [Range(1, 4)] public int layers = 3;
    [Tooltip("雾流动的速度")]
    public float flowSpeed = 0.06f;
    [Tooltip("每秒在门里冒出几团翻滚的雾")]
    public float puffsPerSecond = 14f;
    [Tooltip("每秒往上飘几个小光点")]
    public float motesPerSecond = 10f;
    [Tooltip("光点的颜色（可以超过 1，配合 Bloom 发光）")]
    public Color moteColor = new Color(1.4f, 1.5f, 1.8f, 1f);
    [Tooltip("Boss 打倒后雾门散掉用多久（秒）")]
    public float dissipateTime = 2.5f;

    FogGate gate;
    Vector2 size = new Vector2(4f, 4.5f);
    Vector3 center = new Vector3(0f, 2.25f, 0f);
    Material[] layerMaterials;
    Material coreMaterial;
    Vector2[] layerSpeeds;
    Vector2[] layerOffsets;
    ParticleSystem puffs, motes;
    Light glow;
    float glowBase;
    float ripple;          // 刚有人穿过去：1，慢慢回到 0
    float fade = 1f;       // 散掉：1 → 0
    bool dissipating;
    bool built;

    void Awake() => gate = GetComponent<FogGate>();

    void Start() => Build();

    void OnEnable()
    {
        fade = 1f;
        dissipating = false;
        if (!built) return;
        var pe = puffs.emission; pe.rateOverTime = puffsPerSecond;
        var me = motes.emission; me.rateOverTime = motesPerSecond;
    }

    void Build()
    {
        if (built) return;
        built = true;

        // 大小、位置按原来那块雾墙算；原来的墙只留碰撞，不显示
        if (gate.wall != null)
        {
            if (gate.wall is BoxCollider box)
            {
                Vector3 scaled = Vector3.Scale(box.size, box.transform.lossyScale);
                size = new Vector2(scaled.x, scaled.y);
                center = transform.InverseTransformPoint(box.transform.TransformPoint(box.center));
            }
            var wallRenderer = gate.wall.GetComponent<Renderer>();
            if (wallRenderer != null) wallRenderer.enabled = false;
        }
        foreach (var l in GetComponentsInChildren<Light>()) { glow = l; glowBase = l.intensity; break; }

        // 1. 几层流动的雾面：每层往不同方向慢慢流，前后错开一点
        var mesh = BuildSheet(size.x, size.y);

        // 0. 中间一层几乎不透明的底色雾：挡住门后面（Boss 房）的东西
        var core = new GameObject("FogCore");
        core.transform.SetParent(transform, false);
        core.transform.localPosition = center;
        core.AddComponent<MeshFilter>().sharedMesh = mesh;
        var coreRenderer = core.AddComponent<MeshRenderer>();
        coreRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        coreRenderer.receiveShadows = false;
        coreMaterial = VfxKit.Alpha(Texture2D.whiteTexture, coreColor);
        if (coreMaterial.HasProperty("_Cull")) coreMaterial.SetFloat("_Cull", 0f);
        coreRenderer.sharedMaterial = coreMaterial;

        layerMaterials = new Material[layers];
        layerSpeeds = new Vector2[layers];
        layerOffsets = new Vector2[layers];
        Vector2[] directions = { new Vector2(0.35f, 1f), new Vector2(-0.6f, 0.8f), new Vector2(0.15f, -0.5f), new Vector2(-0.3f, 1.2f) };
        for (int i = 0; i < layers; i++)
        {
            var go = new GameObject($"FogSheet{i}");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = center + Vector3.forward * ((i - (layers - 1) * 0.5f) * 0.12f);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            var material = VfxKit.Alpha(VfxKit.SmokeNoise, fogColor);
            if (material.HasProperty("_Cull")) material.SetFloat("_Cull", 0f); // 两面都看得见
            float tile = 2.6f + i * 0.9f; // 每层纹理大小不一样，叠起来不会重复
            material.SetTextureScale("_BaseMap", new Vector2(size.x / tile, size.y / tile));
            renderer.sharedMaterial = material;
            layerMaterials[i] = material;
            layerSpeeds[i] = directions[i % directions.Length] * flowSpeed * (1f + i * 0.35f);
            layerOffsets[i] = new Vector2(Random.value, Random.value);
        }

        // 2. 门里翻滚的雾团（一直朝向镜头，从侧面看也有厚度）
        puffs = VfxKit.MakeSystem("FogPuffs", transform, center, VfxKit.Mist(VfxKit.Cloud, Color.white), false, 160);
        var main = puffs.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(3.5f, 5.5f);
        main.startSize = new ParticleSystem.MinMaxCurve(1f, 2f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.startColor = new Color(fogColor.r, fogColor.g, fogColor.b, 0.12f);
        var shape = puffs.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(size.x * 0.85f, size.y * 0.55f, 0.25f);
        shape.position = Vector3.up * size.y * 0.12f; // 雾团不要碰到地面（会切出一条硬边）
        var velocity = puffs.velocityOverLifetime;
        velocity.enabled = true;
        velocity.space = ParticleSystemSimulationSpace.Local;
        velocity.x = new ParticleSystem.MinMaxCurve(-0.15f, 0.15f);
        velocity.y = new ParticleSystem.MinMaxCurve(0.02f, 0.18f);
        velocity.z = new ParticleSystem.MinMaxCurve(-0.03f, 0.03f);
        var spin = puffs.rotationOverLifetime;
        spin.enabled = true;
        spin.z = new ParticleSystem.MinMaxCurve(-0.35f, 0.35f);
        var grow = puffs.sizeOverLifetime;
        grow.enabled = true;
        grow.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.8f, 1f, 1.25f));
        VfxKit.FadeInOut(puffs, 0.25f, 0.65f, Color.white);
        VfxKit.Wobble(puffs, 0.25f, 0.4f);
        var puffEmission = puffs.emission;
        puffEmission.rateOverTime = puffsPerSecond;
        main.prewarm = true;
        puffs.Play();

        // 3. 往上飘的小光点
        motes = VfxKit.MakeSystem("FogMotes", transform, center, VfxKit.Additive(VfxKit.SoftDot, moteColor), false, 120);
        var moteMain = motes.main;
        moteMain.startLifetime = new ParticleSystem.MinMaxCurve(2f, 4f);
        moteMain.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.08f);
        moteMain.startColor = Color.white;
        var moteShape = motes.shape;
        moteShape.enabled = true;
        moteShape.shapeType = ParticleSystemShapeType.Box;
        moteShape.scale = new Vector3(size.x * 0.9f, size.y * 0.9f, 0.4f);
        var moteVelocity = motes.velocityOverLifetime;
        moteVelocity.enabled = true;
        moteVelocity.space = ParticleSystemSimulationSpace.Local;
        moteVelocity.x = new ParticleSystem.MinMaxCurve(-0.05f, 0.05f);
        moteVelocity.y = new ParticleSystem.MinMaxCurve(0.2f, 0.5f);
        moteVelocity.z = new ParticleSystem.MinMaxCurve(0f, 0f);
        VfxKit.FadeInOut(motes, 0.2f, 0.6f, Color.white);
        VfxKit.Wobble(motes, 0.3f, 0.8f);
        var moteEmission = motes.emission;
        moteEmission.rateOverTime = motesPerSecond;
        moteMain.prewarm = true;
        motes.Play();
    }

    /// <summary>
    /// 一块竖着的雾面（门的本地 XY 平面上，中心在原点），细分成格子：
    /// 每个顶点的透明度按离边多近算，左右、上面化开，底下贴着地面也淡一点
    /// </summary>
    static Mesh BuildSheet(float width, float height)
    {
        const int nx = 12, ny = 12;
        var vertices = new Vector3[(nx + 1) * (ny + 1)];
        var uvs = new Vector2[vertices.Length];
        var colors = new Color[vertices.Length];
        for (int y = 0; y <= ny; y++)
            for (int x = 0; x <= nx; x++)
            {
                float u = (float)x / nx, v = (float)y / ny;
                int i = y * (nx + 1) + x;
                vertices[i] = new Vector3((u - 0.5f) * width, (v - 0.5f) * height, 0f);
                uvs[i] = new Vector2(u, v);
                float side = Mathf.Clamp01(Mathf.Min(u, 1f - u) / 0.14f);
                float top = Mathf.Clamp01((1f - v) / 0.22f);
                float bottom = Mathf.Clamp01(v / 0.05f);
                float a = Mathf.SmoothStep(0f, 1f, side) * Mathf.SmoothStep(0f, 1f, top) * Mathf.Lerp(0.6f, 1f, bottom);
                colors[i] = new Color(1f, 1f, 1f, a);
            }
        var triangles = new int[nx * ny * 6];
        int t = 0;
        for (int y = 0; y < ny; y++)
            for (int x = 0; x < nx; x++)
            {
                int i = y * (nx + 1) + x;
                triangles[t++] = i; triangles[t++] = i + nx + 1; triangles[t++] = i + 1;
                triangles[t++] = i + 1; triangles[t++] = i + nx + 1; triangles[t++] = i + nx + 2;
            }
        var mesh = new Mesh { name = "FogGateSheet", vertices = vertices, uv = uvs, colors = colors, triangles = triangles };
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    void Update()
    {
        if (!built) return;
        ripple = Mathf.MoveTowards(ripple, 0f, Time.deltaTime / 1.2f);
        if (dissipating)
        {
            fade = Mathf.MoveTowards(fade, 0f, Time.deltaTime / Mathf.Max(0.1f, dissipateTime));
            if (fade <= 0f)
            {
                dissipating = false;
                gameObject.SetActive(false);
                return;
            }
        }

        // 雾面流动：有人穿过时流得更快、变淡（被冲开），散掉时整体变淡
        float flow = 1f + 4f * ripple;
        float opacity = fade * (1f - 0.55f * ripple);
        var core = coreColor;
        core.a = coreOpacity * fade * (1f - 0.35f * ripple);
        coreMaterial.SetColor("_BaseColor", core);
        for (int i = 0; i < layerMaterials.Length; i++)
        {
            layerOffsets[i] += layerSpeeds[i] * flow * Time.deltaTime;
            layerMaterials[i].SetTextureOffset("_BaseMap", layerOffsets[i]);
            float breathe = 0.85f + 0.15f * Mathf.Sin(Time.time * (0.7f + i * 0.31f) + i * 1.7f);
            var c = fogColor;
            c.a *= opacity * breathe / Mathf.Sqrt(layerMaterials.Length);
            layerMaterials[i].SetColor("_BaseColor", c);
        }
        if (glow != null) glow.intensity = glowBase * fade * (0.85f + 0.15f * Mathf.PerlinNoise(Time.time * 0.8f, 3.1f) + 0.6f * ripple);
    }

    /// <summary>有人穿过去：雾往穿的方向涌一下、冒一阵光点，雾面被冲淡一会儿</summary>
    public void OnPass(Vector3 direction)
    {
        if (!built) Build();
        ripple = 1f;
        Vector3 local = transform.InverseTransformDirection(direction);
        var p = new ParticleSystem.EmitParams { applyShapeToPosition = true };
        for (int i = 0; i < 18; i++)
        {
            p.velocity = local * Random.Range(0.6f, 1.6f) + Random.insideUnitSphere * 0.3f;
            puffs.Emit(p, 1);
        }
        for (int i = 0; i < 40; i++)
        {
            p.velocity = local * Random.Range(0.5f, 1.5f) + Vector3.up * Random.Range(0.2f, 0.8f) + Random.insideUnitSphere * 0.4f;
            motes.Emit(p, 1);
        }
    }

    /// <summary>Boss 打倒了：不再冒雾，慢慢散掉，散完后整个雾门关掉</summary>
    public void Dissipate()
    {
        if (!built) Build();
        dissipating = true;
        var pe = puffs.emission; pe.rateOverTime = 0f;
        var me = motes.emission; me.rateOverTime = 0f;
        // 散的时候光点往上飘走一阵
        var p = new ParticleSystem.EmitParams { applyShapeToPosition = true };
        for (int i = 0; i < 60; i++)
        {
            p.velocity = Vector3.up * Random.Range(0.4f, 1.2f) + Random.insideUnitSphere * 0.3f;
            motes.Emit(p, 1);
        }
    }
}
