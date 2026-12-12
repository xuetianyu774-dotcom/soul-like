using UnityEngine;

/// <summary>
/// 雾门、篝火、场景雾气共用的小工具：用代码生成贴图、材质、粒子系统（不用额外的素材文件）。
/// 材质是复制 Resources/GameFeel 里的 GF_Dust / GF_Spark（这样打包后着色器不会被删掉），再换上自己的贴图和颜色。
/// </summary>
public static class VfxKit
{
    static Texture2D softDot, cloud, fogNoise, smokeNoise;

    /// <summary>柔和的圆点（火星、光点）</summary>
    public static Texture2D SoftDot
    {
        get
        {
            if (softDot == null) softDot = Resources.Load<Texture2D>("GameFeel/soft_dot");
            if (softDot == null) softDot = MakeCloud(64, 0, 0f);
            return softDot;
        }
    }

    /// <summary>一团边缘柔和、中间有疙瘩的云（雾团）</summary>
    public static Texture2D Cloud => cloud != null ? cloud : (cloud = MakeCloud(128, 7, 0.75f));

    /// <summary>可以无缝平铺的雾的纹理（雾门表面，滚动起来像雾在流动）</summary>
    public static Texture2D FogNoise => fogNoise != null ? fogNoise : (fogNoise = MakeTilingNoise(128, 11, 0.18f, 1.5f));

    /// <summary>对比更强的翻滚烟雾纹理（浓的地方很浓、中间有缝），可以无缝平铺</summary>
    public static Texture2D SmokeNoise => smokeNoise != null ? smokeNoise : (smokeNoise = MakeTilingNoise(256, 23, 0.4f, 3.4f));

    /// <summary>半透明材质（雾、烟）。tint 的 alpha = 整体透明度</summary>
    public static Material Alpha(Texture2D texture, Color tint) => Clone("GameFeel/GF_Dust", false, texture, tint);

    /// <summary>
    /// 雾气材质：半透明；碰到地面、墙的地方柔和地化开（不会切出硬边）；离镜头太近时自动变淡（镜头穿过雾团时不会糊一脸）。
    /// softness = 离地面、墙多远开始化开（米），雾团越大设得越大。
    /// 要 URP 开 Depth Texture，并且渲染器的 Copy Depth Mode = After Opaques（项目里已经设好了）
    /// </summary>
    public static Material Mist(Texture2D texture, Color tint, float softness = 1.2f)
    {
        var material = Clone("GameFeel/GF_Mist", false, texture, tint);
        softness = Mathf.Max(0.05f, softness);
        if (material.HasProperty("_SoftParticlesFarFadeDistance")) material.SetFloat("_SoftParticlesFarFadeDistance", softness);
        if (material.HasProperty("_SoftParticleFadeParams")) material.SetVector("_SoftParticleFadeParams", new Vector4(0f, 1f / softness, 0f, 0f));
        return material;
    }

    /// <summary>叠加发光材质（火星、光点）。tint 可以超过 1（配合 Bloom 发光）</summary>
    public static Material Additive(Texture2D texture, Color tint) => Clone("GameFeel/GF_Spark", true, texture, tint);

    static Material Clone(string path, bool additive, Texture2D texture, Color tint)
    {
        var source = Resources.Load<Material>(path);
        if (source == null && path != "GameFeel/GF_Dust" && !additive) source = Resources.Load<Material>("GameFeel/GF_Dust");
        var material = source != null ? new Material(source) : GameFeel.CreateParticleMaterial(additive, texture);
        if (material.HasProperty("_BaseMap")) material.SetTexture("_BaseMap", texture);
        material.mainTexture = texture;
        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", tint);
        else material.color = tint;
        return material;
    }

    /// <summary>
    /// 新建一个代码控制的粒子系统（不自动播放、不自动发射，调好参数后自己 Play / Emit）。
    /// world = 粒子在世界里留在原地（发射器动了也不跟着走）
    /// </summary>
    public static ParticleSystem MakeSystem(string name, Transform parent, Vector3 localPosition, Material material, bool world, int maxParticles)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPosition;
        var system = go.AddComponent<ParticleSystem>();
        system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = system.main;
        main.playOnAwake = false;
        main.loop = true;
        main.duration = 5f;
        main.simulationSpace = world ? ParticleSystemSimulationSpace.World : ParticleSystemSimulationSpace.Local;
        main.scalingMode = ParticleSystemScalingMode.Hierarchy;
        main.maxParticles = maxParticles;
        main.startSpeed = 0f;
        main.gravityModifier = 0f;
        var emission = system.emission;
        emission.rateOverTime = 0f;
        var shape = system.shape;
        shape.enabled = false;
        var renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        return system;
    }

    /// <summary>粒子出生时慢慢显出来、快死时慢慢消失（不会一下冒出来、一下不见）</summary>
    public static void FadeInOut(ParticleSystem system, float fadeInEnd, float fadeOutStart, Color endTint)
    {
        var col = system.colorOverLifetime;
        col.enabled = true;
        var gradient = new Gradient();
        gradient.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(endTint, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, fadeInEnd), new GradientAlphaKey(1f, fadeOutStart), new GradientAlphaKey(0f, 1f) });
        col.color = gradient;
    }

    /// <summary>粒子飘的路线带一点随机的扭动（像被气流吹着）</summary>
    public static void Wobble(ParticleSystem system, float strength, float frequency)
    {
        var noise = system.noise;
        noise.enabled = true;
        noise.strength = strength;
        noise.frequency = frequency;
        noise.scrollSpeed = 0.3f;
        noise.damping = true;
        noise.quality = ParticleSystemNoiseQuality.Medium;
    }

    // ---------- 生成贴图 ----------

    /// <summary>一团云：中间不透明、边缘柔和，lumpiness 越大里面的疙瘩越明显</summary>
    static Texture2D MakeCloud(int size, int seed, float lumpiness)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, name = "VfxCloud" };
        var pixels = new Color32[size * size];
        float ox = seed * 17.31f, oy = seed * 9.77f;
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = (x + 0.5f) / size, v = (y + 0.5f) / size;
                float d = Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.5f)) * 2f;
                float falloff = Mathf.Clamp01(1f - d);
                falloff = falloff * falloff * (3f - 2f * falloff);
                float n = 0f, amp = 0.5f, freq = 3f;
                for (int o = 0; o < 4; o++) { n += amp * Mathf.PerlinNoise(ox + u * freq, oy + v * freq); amp *= 0.5f; freq *= 2f; }
                float a = falloff * Mathf.Lerp(1f, Mathf.Clamp01(n * 1.6f - 0.15f), lumpiness);
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(a) * 255));
            }
        tex.SetPixels32(pixels);
        tex.Apply();
        return tex;
    }

    /// <summary>无缝平铺的分形噪声（周期性的格子随机数，平滑插值，叠几层）</summary>
    static Texture2D MakeTilingNoise(int size, int seed, float floor, float contrast)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat, name = "VfxFogNoise" };
        var random = new System.Random(seed);
        int[] periods = { 3, 6, 12, 24, 48 };
        float[] weights = { 0.45f, 0.27f, 0.15f, 0.08f, 0.05f };
        var grids = new float[periods.Length][];
        for (int i = 0; i < periods.Length; i++)
        {
            grids[i] = new float[periods[i] * periods[i]];
            for (int k = 0; k < grids[i].Length; k++) grids[i][k] = (float)random.NextDouble();
        }
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float n = 0f;
                for (int i = 0; i < periods.Length; i++)
                {
                    int p = periods[i];
                    float fx = (float)x / size * p, fy = (float)y / size * p;
                    int x0 = Mathf.FloorToInt(fx), y0 = Mathf.FloorToInt(fy);
                    float tx = fx - x0, ty = fy - y0;
                    tx = tx * tx * (3f - 2f * tx); ty = ty * ty * (3f - 2f * ty);
                    float G(int gx, int gy) => grids[i][((gy % p + p) % p) * p + ((gx % p + p) % p)];
                    float a = Mathf.Lerp(G(x0, y0), G(x0 + 1, y0), tx);
                    float b = Mathf.Lerp(G(x0, y0 + 1), G(x0 + 1, y0 + 1), tx);
                    n += weights[i] * Mathf.Lerp(a, b, ty);
                }
                float alpha = Mathf.Clamp01((n - floor) * contrast); // 拉开对比：有浓有淡
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(alpha * 255));
            }
        tex.SetPixels32(pixels);
        tex.Apply();
        return tex;
    }
}
