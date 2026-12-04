using UnityEngine;

/// <summary>
/// 一根数值条（血条 / 体力条）。
/// 通过改 fill 的右边锚点来控制长度，不需要图片素材。
/// 可选的 trail（残影）：受伤后先停一下，再慢慢缩到当前值——类魂血条那段黄色的就是它。
/// </summary>
public class StatBar : MonoBehaviour
{
    public RectTransform fill;
    [Tooltip("可选：受伤残影，留空就没有")]
    public RectTransform trail;
    [Tooltip("残影停留多久才开始缩短（秒）")]
    public float trailDelay = 0.6f;
    [Tooltip("残影每秒缩短整条的多少比例")]
    public float trailSpeed = 0.8f;

    [Header("长度（升级后变长）")]
    [Tooltip("条最长多少像素，免得超出屏幕")]
    public float maxWidth = 1300f;
    [Tooltip("变长的速度（像素/秒）")]
    public float growSpeed = 500f;

    float current = 1f;
    float trailValue = 1f;
    float trailHoldUntil;
    float baseWidth = -1f;
    float targetWidth;

    /// <summary>
    /// 设置条的长度：1 = 原本的长度，1.5 = 长一半。
    /// 上限提高（升级）时调用，条会慢慢伸长。
    /// </summary>
    public void SetLengthScale(float scale)
    {
        var rect = (RectTransform)transform;
        if (baseWidth < 0f)
        {
            baseWidth = rect.sizeDelta.x;
            targetWidth = baseWidth;
        }
        targetWidth = Mathf.Min(baseWidth * Mathf.Max(0.1f, scale), maxWidth);
    }

    /// <summary>设置当前比例，0 = 空，1 = 满</summary>
    public void SetValue(float normalized)
    {
        normalized = Mathf.Clamp01(normalized);
        if (normalized < current) trailHoldUntil = Time.time + trailDelay;
        current = normalized;
        SetWidth(fill, current);
    }

    void Update()
    {
        if (baseWidth > 0f)
        {
            var rect = (RectTransform)transform;
            Vector2 size = rect.sizeDelta;
            if (!Mathf.Approximately(size.x, targetWidth))
            {
                size.x = Mathf.MoveTowards(size.x, targetWidth, growSpeed * Time.deltaTime);
                rect.sizeDelta = size;
            }
        }

        if (trail == null) return;
        if (trailValue < current)
            trailValue = current; // 回血时残影直接跟上
        else if (trailValue > current && Time.time >= trailHoldUntil)
            trailValue = Mathf.MoveTowards(trailValue, current, trailSpeed * Time.deltaTime);
        SetWidth(trail, trailValue);
    }

    static void SetWidth(RectTransform rect, float value)
    {
        if (rect == null) return;
        Vector2 max = rect.anchorMax;
        max.x = value;
        rect.anchorMax = max;
    }
}
