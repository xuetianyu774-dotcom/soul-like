using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 坐篝火时满屏的烟（参考黑魂 3）：坐下后，土黄色的烟从画面四周翻滚着涌进来，把整个画面盖住；
/// 停一会儿后，烟慢慢变成暖暖的橙褐色、越来越淡，画面重新露出来。
/// （烟在血条、升级菜单下面，不挡菜单。）
///
/// 用法：BonfireRestSmoke.Play()（BonfireVfx 坐下时会调用）
/// </summary>
public class BonfireRestSmoke : MonoBehaviour
{
    // 时间线（秒）
    const float StartDelay = 0.2f;   // 坐下后多久开始冒烟
    const float CoverTime = 0.9f;    // 涌进来、盖满画面用多久
    const float HoldTime = 0.7f;     // 盖满后停多久
    const float ClearTime = 2.6f;    // 慢慢散开用多久

    static readonly Color LightStart = new Color(0.86f, 0.8f, 0.62f);
    static readonly Color DarkStart = new Color(0.34f, 0.3f, 0.2f);
    static readonly Color LightEnd = new Color(0.88f, 0.6f, 0.4f);
    static readonly Color DarkEnd = new Color(0.36f, 0.21f, 0.14f);

    class Billow
    {
        public RawImage image;
        public Vector2 from, to;   // 屏幕上的位置（0..1，相对屏幕中心的偏移，以屏幕高度为单位）
        public float delay, size, spin, angle;
        public bool dark;
    }

    static BonfireRestSmoke current;

    RawImage fill, baseLight, baseDark;
    Billow[] billows;
    float t;

    /// <summary>播一次坐篝火的烟（正在播就从头开始）</summary>
    public static void Play()
    {
        if (current != null) Destroy(current.gameObject);
        current = new GameObject("BonfireRestSmoke").AddComponent<BonfireRestSmoke>();
    }

    void Awake()
    {
        var canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = -1; // 在 HUD、升级菜单（0）下面

        // 两层铺满全屏的雾（一亮一暗、往不同方向慢慢流），盖满时画面就是一片翻滚的烟
        // 最底下一层纯色：盖满时完全挡住画面；上面两层翻滚的烟（暗的褶子 + 亮的烟团）
        fill = MakeImage("Fill", Texture2D.whiteTexture);
        baseDark = MakeImage("BaseDark", VfxKit.SmokeNoise);
        baseLight = MakeImage("BaseLight", VfxKit.SmokeNoise);
        Stretch(fill.rectTransform);
        Stretch(baseDark.rectTransform);
        Stretch(baseLight.rectTransform);

        // 一团团大烟从四周涌进来
        billows = new Billow[12];
        for (int i = 0; i < billows.Length; i++)
        {
            float a = (i + Random.Range(-0.3f, 0.3f)) / billows.Length * Mathf.PI * 2f;
            var dir = new Vector2(Mathf.Cos(a) * 1.6f, Mathf.Sin(a));
            var b = new Billow
            {
                dark = i % 2 == 0,
                from = dir * 1.1f,
                to = dir * Random.Range(0.05f, 0.35f),
                delay = Random.Range(0f, 0.25f),
                size = Random.Range(1.1f, 1.6f),
                spin = Random.Range(-12f, 12f),
                angle = Random.Range(0f, 360f),
            };
            b.image = MakeImage("Billow" + i, VfxKit.Cloud);
            var rt = b.image.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            billows[i] = b;
        }
        // 大烟团在下面（先涌进来），翻滚的烟纹理盖在上面（不然一堆大烟团叠在中间会变成一片平平的颜色）
        fill.transform.SetAsLastSibling();
        baseDark.transform.SetAsLastSibling();
        baseLight.transform.SetAsLastSibling();
        Update();
    }

    RawImage MakeImage(string name, Texture texture)
    {
        var image = new GameObject(name).AddComponent<RawImage>();
        image.transform.SetParent(transform, false);
        image.texture = texture;
        image.raycastTarget = false;
        return image;
    }

    static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
    }

    void Update()
    {
        t += Time.deltaTime;
        float local = t - StartDelay;
        float clear = Smooth((local - CoverTime - HoldTime) / ClearTime); // 0 → 1：散开
        if (local > CoverTime + HoldTime + ClearTime)
        {
            Destroy(gameObject);
            return;
        }

        // 颜色：一开始是土黄色，散开时变成暖暖的橙褐色
        float warm = Smooth((local - CoverTime * 0.6f) / (HoldTime + ClearTime * 0.6f));
        Color light = Color.Lerp(LightStart, LightEnd, warm);
        Color dark = Color.Lerp(DarkStart, DarkEnd, warm);

        // 全屏的两层：比大烟团晚一点盖上来，填满缝隙；散的时候先散
        float baseAmount = Smooth((local - CoverTime * 0.35f) / (CoverTime * 0.65f)) * (1f - clear);
        var canvasRect = ((RectTransform)transform).rect; // 画布大小 = 屏幕大小
        float h = canvasRect.height > 1f ? canvasRect.height : Screen.height;
        float w = canvasRect.width > 1f ? canvasRect.width : Screen.width;
        float aspect = w / Mathf.Max(1f, h);
        // 底色是亮的土黄，上面一层暗褐色的烟褶子（对比明显），再一层更亮的烟团高光
        fill.color = WithAlpha(Color.Lerp(dark, light, 0.65f), 0.92f * baseAmount);
        baseDark.color = WithAlpha(dark, 0.85f * baseAmount);
        baseDark.uvRect = new Rect(t * 0.04f, t * 0.018f, 1.6f * aspect, 1.6f);
        baseLight.color = WithAlpha(light, 0.6f * baseAmount);
        baseLight.uvRect = new Rect(-t * 0.06f + 0.37f, t * 0.025f + 0.61f, 0.9f * aspect, 0.9f);

        foreach (var b in billows)
        {
            float p = Mathf.Clamp01((local - b.delay) / CoverTime);
            float move = 1f - (1f - p) * (1f - p) * (1f - p); // 先快后慢
            // 散开时大烟团往外飘一点
            Vector2 pos = Vector2.Lerp(b.from, b.to, move) + b.to.normalized * clear * 0.35f;
            float size = b.size * h * (1f + 0.25f * move + 0.4f * clear);
            var rt = b.image.rectTransform;
            rt.anchoredPosition = pos * h * 0.5f;
            rt.sizeDelta = new Vector2(size, size);
            rt.localRotation = Quaternion.Euler(0f, 0f, b.angle + b.spin * t);
            float alpha = Smooth(p * 1.6f) * (1f - clear) * (b.dark ? 0.85f : 0.8f);
            b.image.color = WithAlpha(b.dark ? dark : light, alpha);
        }
    }

    static float Smooth(float x)
    {
        x = Mathf.Clamp01(x);
        return x * x * (3f - 2f * x);
    }

    static Color WithAlpha(Color c, float a)
    {
        c.a = a;
        return c;
    }

    void OnDestroy()
    {
        if (current == this) current = null;
    }
}
