using UnityEngine;

/// <summary>
/// 导入的火焰特效（Vefects Free Fire VFX）的小工具：
///   这套特效是按“开了色调映射（Tonemapping）”的画面做的，火的颜色非常亮。
///   我们的场景没开色调映射，太亮的橙色会被截成黄色，所以把火焰粒子的颜色调暗、调红一点。
/// </summary>
public static class FireVfx
{
    /// <summary>普通的火（橙色）</summary>
    public static readonly Color DefaultTint = new Color(0.8f, 0.3f, 0.12f);

    /// <summary>
    /// 调好一个火焰特效：火焰调色；关掉热浪扭曲（要开 URP 的 Opaque Texture 才能正常显示，没开会变灰块）；
    /// keepLights = false 时关掉粒子灯光（旁边已经有点光源了，省性能）
    /// </summary>
    public static void Prepare(GameObject fire, Color tint, bool keepLights)
    {
        foreach (var system in fire.GetComponentsInChildren<ParticleSystem>(true))
        {
            string name = system.name;
            if (name.Contains("Distortion")) { system.gameObject.SetActive(false); continue; }
            if (name.Contains("Light"))
            {
                if (!keepLights) system.gameObject.SetActive(false);
                continue;
            }
            var main = system.main;
            main.startColor = Tint(main.startColor, tint);
        }
    }

    /// <summary>把粒子的起始颜色乘上 tint（渐变色不改）</summary>
    public static ParticleSystem.MinMaxGradient Tint(ParticleSystem.MinMaxGradient color, Color tint)
    {
        switch (color.mode)
        {
            case ParticleSystemGradientMode.Color: return new ParticleSystem.MinMaxGradient(color.color * tint);
            case ParticleSystemGradientMode.TwoColors: return new ParticleSystem.MinMaxGradient(color.colorMin * tint, color.colorMax * tint);
            default: return color;
        }
    }
}
