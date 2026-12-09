using UnityEngine;

/// <summary>
/// 火光一闪一闪：挂在火把、篝火旁边的点光源上（Tools > Soul-like > Add Fire Effects 会自动加）
/// </summary>
[RequireComponent(typeof(Light))]
public class FireFlicker : MonoBehaviour
{
    [Tooltip("亮度在原来的基础上上下浮动多少（0.25 = ±25%）")]
    public float amount = 0.25f;
    [Tooltip("闪烁快慢")]
    public float speed = 6f;

    Light fireLight;
    float baseIntensity;
    float seed;

    void Awake()
    {
        fireLight = GetComponent<Light>();
        baseIntensity = fireLight.intensity;
        seed = Random.value * 100f;
    }

    void Update()
    {
        float t = Time.time * speed;
        float noise = Mathf.PerlinNoise(t, seed) * 2f - 1f;          // 慢慢变
        float crackle = Mathf.PerlinNoise(t * 3.7f, seed + 50f) - 0.5f; // 噼啪的小抖动
        fireLight.intensity = baseIntensity * (1f + amount * (noise + crackle * 0.6f));
    }
}
