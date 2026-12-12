using UnityEngine;

/// <summary>
/// 场景的雾气氛：
///   1. 远处的雾：远处的东西淡淡地隐进雾里（Unity 自带的雾，开始玩时打开）；天空也换成雾的颜色。
///   2. 立体的雾团：主角周围飘着一团团有厚度的雾（两层：贴地的低雾 + 半空中淡淡的雾），
///      走过去能从雾里穿过，碰到地面、墙的地方柔和地化开。只在主角周围生成，用射线找地面，楼上楼下都对。
///   3. 空气里的浮尘：主角周围零星飘着的小灰尘。
///
/// 不用手动加：开始玩时自动生成。想调参数：Hierarchy 里新建一个空物体，Add Component → Scene Atmosphere
/// （场景里有了就不会再自动生成），调好后保存场景。
/// </summary>
public class SceneAtmosphere : MonoBehaviour
{
    /// <summary>一层雾团的设置</summary>
    [System.Serializable]
    public class FogLayer
    {
        public bool enabled = true;
        [Tooltip("雾的颜色（alpha = 每一团有多浓，叠起来会更浓）")]
        public Color color = new Color(0.6f, 0.64f, 0.72f, 0.1f);
        [Tooltip("同时最多几团")]
        public int count = 60;
        [Tooltip("主角周围多大范围内有（米）")]
        public float radius = 18f;
        [Tooltip("雾团中心离地最低 / 最高（米）")]
        public Vector2 height = new Vector2(0.3f, 1f);
        [Tooltip("雾团大小最小 / 最大（米）")]
        public Vector2 size = new Vector2(3f, 5f);
        [Tooltip("碰到地面、墙时从多远开始化开（米）")]
        public float softness = 1.2f;
    }

    [Header("远处的雾")]
    public bool distanceFog = true;
    [Tooltip("雾的颜色")]
    public Color fogColor = new Color(0.07f, 0.075f, 0.09f);
    [Tooltip("雾有多浓：0.01 大概 80 米外看不清，0.02 大概 40 米")]
    [Range(0f, 0.1f)] public float fogDensity = 0.014f;
    [Tooltip("天空（看得到天的地方）也换成雾的颜色，远处不会突然露出亮的天空")]
    public bool skyMatchesFog = true;

    [Header("立体的雾团")]
    [Tooltip("贴地的低雾：比较浓，在脚边、膝盖高度")]
    public FogLayer lowFog = new FogLayer
    {
        color = new Color(0.58f, 0.62f, 0.7f, 0.13f), count = 70, radius = 16f,
        height = new Vector2(0.2f, 0.8f), size = new Vector2(2.5f, 4.5f), softness = 0.8f,
    };
    [Tooltip("半空中的雾：很淡、很大，让空间有层次（远近能看出来）")]
    public FogLayer airFog = new FogLayer
    {
        color = new Color(0.5f, 0.54f, 0.62f, 0.05f), count = 45, radius = 22f,
        height = new Vector2(1.2f, 3f), size = new Vector2(5f, 9f), softness = 2f,
    };

    [Header("空气里的浮尘")]
    public bool dustMotes = true;
    public Color dustColor = new Color(0.55f, 0.5f, 0.42f, 1f);
    public int dustCount = 120;

    ParticleSystem low, air, dust;
    Transform player;
    Vector3 lastPlayerPosition;
    int groundMask;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void AutoCreate()
    {
        if (FindAnyObjectByType<SceneAtmosphere>() != null) return;
        new GameObject("SceneAtmosphere").AddComponent<SceneAtmosphere>();
    }

    void Start()
    {
        // 只打地面、墙这些东西（触发器不算）
        groundMask = Physics.DefaultRaycastLayers & ~LayerMask.GetMask("Ignore Raycast");
        ApplyFog();
        low = BuildFog("LowFog", lowFog);
        air = BuildFog("AirFog", airFog);
        if (dustMotes) BuildDust();
    }

    void ApplyFog()
    {
        if (!distanceFog) return;
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = fogColor;
        RenderSettings.fogDensity = fogDensity;
        if (skyMatchesFog)
        {
            var cam = Camera.main;
            if (cam != null)
            {
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = fogColor;
            }
        }
    }

    ParticleSystem BuildFog(string name, FogLayer layer)
    {
        if (!layer.enabled || layer.count <= 0) return null;
        var system = VfxKit.MakeSystem(name, transform, Vector3.zero, VfxKit.Mist(VfxKit.Cloud, Color.white, layer.softness), true, layer.count + 20);
        var main = system.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(12f, 20f);
        main.startSize = new ParticleSystem.MinMaxCurve(layer.size.x, layer.size.y);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.startColor = layer.color;
        var spin = system.rotationOverLifetime;
        spin.enabled = true;
        spin.z = new ParticleSystem.MinMaxCurve(-0.06f, 0.06f);
        var grow = system.sizeOverLifetime;
        grow.enabled = true;
        grow.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.85f, 1f, 1.15f));
        VfxKit.FadeInOut(system, 0.25f, 0.7f, Color.white);
        system.GetComponent<ParticleSystemRenderer>().sortMode = ParticleSystemSortMode.Distance;
        system.Play();
        return system;
    }

    void BuildDust()
    {
        dust = VfxKit.MakeSystem("DustMotes", transform, Vector3.zero, VfxKit.Additive(VfxKit.SoftDot, dustColor), true, dustCount + 20);
        var main = dust.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(6f, 10f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.012f, 0.03f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 1f, 1f, 0.35f), new Color(1f, 1f, 1f, 0.8f));
        VfxKit.FadeInOut(dust, 0.2f, 0.7f, Color.white);
        VfxKit.Wobble(dust, 0.12f, 0.35f);
        dust.Play();
    }

    void Update()
    {
        if (player == null)
        {
            var stats = FindAnyObjectByType<PlayerStats>();
            if (stats == null) return;
            player = stats.transform;
            lastPlayerPosition = player.position;
            Seed();
        }

        // 主角一下子跑了很远（复活、读档传送）：旧位置的雾清掉，在新位置重新铺满
        if ((player.position - lastPlayerPosition).sqrMagnitude > 15f * 15f)
        {
            if (low != null) low.Clear();
            if (air != null) air.Clear();
            if (dust != null) dust.Clear();
            Seed();
        }
        lastPlayerPosition = player.position;

        // 不够了就补：一帧最多补几团（雾团活 10 多秒，补得很慢也够）
        for (int i = 0; i < 3; i++)
        {
            if (low != null && low.particleCount < lowFog.count) EmitFog(low, lowFog, false);
            if (air != null && air.particleCount < airFog.count) EmitFog(air, airFog, false);
        }
        if (dust != null)
            for (int i = 0; i < 4 && dust.particleCount < dustCount; i++) EmitDust(false);
    }

    /// <summary>一开始（或者传送后）一次铺满：每团的剩余寿命随机，之后不会在同一时刻一起消失</summary>
    void Seed()
    {
        if (low != null) for (int i = 0; i < lowFog.count; i++) EmitFog(low, lowFog, true);
        if (air != null) for (int i = 0; i < airFog.count; i++) EmitFog(air, airFog, true);
        if (dust != null) for (int i = 0; i < dustCount; i++) EmitDust(true);
    }

    void EmitFog(ParticleSystem system, FogLayer layer, bool seeding)
    {
        // 主角周围随机一个点，从上往下打射线找地面（楼上楼下、坑里都能贴着地）
        Vector2 r = Random.insideUnitCircle * layer.radius;
        Vector3 from = player.position + new Vector3(r.x, 1.5f, r.y);
        if (!Physics.Raycast(from, Vector3.down, out var hit, 8f, groundMask, QueryTriggerInteraction.Ignore)) return;
        if (hit.normal.y < 0.6f) return; // 太陡（墙、斜坡侧面）不放
        if (hit.collider.GetComponentInParent<EnemyAI>() != null || hit.collider.GetComponentInParent<PlayerStats>() != null) return;
        var p = new ParticleSystem.EmitParams
        {
            position = hit.point + Vector3.up * Random.Range(layer.height.x, layer.height.y),
            velocity = new Vector3(Random.Range(-0.12f, 0.12f), Random.Range(-0.01f, 0.02f), Random.Range(-0.12f, 0.12f)),
        };
        if (seeding) p.startLifetime = Random.Range(4f, 20f);
        system.Emit(p, 1);
    }

    void EmitDust(bool seeding)
    {
        Vector3 offset = new Vector3(Random.Range(-9f, 9f), Random.Range(0.2f, 4f), Random.Range(-9f, 9f));
        var p = new ParticleSystem.EmitParams
        {
            position = player.position + offset,
            velocity = new Vector3(Random.Range(-0.05f, 0.05f), Random.Range(-0.03f, 0.05f), Random.Range(-0.05f, 0.05f)),
        };
        if (seeding) p.startLifetime = Random.Range(2f, 10f);
        dust.Emit(p, 1);
    }
}
