using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 屏幕下方的 Boss 血条：名字 + 长血条 + 受伤残影，右边显示这一轮连击打了多少伤害。
/// 由 BossFight 在开战时自动生成（放在 HUD 的画布里），不需要自己摆。
/// </summary>
public class BossHealthBar : MonoBehaviour
{
    StatBar bar;
    Text damageText;
    CanvasGroup group;
    float targetAlpha;
    float damageShown;
    float damageUntil;

    /// <summary>生成血条。名字显示在血条左上方</summary>
    public static BossHealthBar Create(string bossName)
    {
        Transform parent = FindCanvas();

        var root = NewRect("BossHealthBar", parent);
        root.anchorMin = root.anchorMax = new Vector2(0.5f, 0f);
        root.pivot = new Vector2(0.5f, 0f);
        root.anchoredPosition = new Vector2(0f, 110f);
        root.sizeDelta = new Vector2(1100f, 18f);
        root.gameObject.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.65f);

        var component = root.gameObject.AddComponent<BossHealthBar>();
        component.group = root.gameObject.AddComponent<CanvasGroup>();
        component.group.alpha = 0f;
        component.group.blocksRaycasts = false;

        component.bar = root.gameObject.AddComponent<StatBar>();
        component.bar.trail = NewFill(root, "Trail", new Color(0.85f, 0.7f, 0.3f));
        component.bar.fill = NewFill(root, "Fill", new Color(0.6f, 0.06f, 0.05f));
        component.bar.trailDelay = 0.8f;
        component.bar.trailSpeed = 0.5f;

        var title = NewText(root, "Name", bossName, 30, TextAnchor.LowerLeft);
        title.rectTransform.anchorMin = title.rectTransform.anchorMax = new Vector2(0f, 1f);
        title.rectTransform.pivot = new Vector2(0f, 0f);
        title.rectTransform.anchoredPosition = new Vector2(2f, 6f);

        component.damageText = NewText(root, "Damage", "", 26, TextAnchor.LowerRight);
        component.damageText.rectTransform.anchorMin = component.damageText.rectTransform.anchorMax = new Vector2(1f, 1f);
        component.damageText.rectTransform.pivot = new Vector2(1f, 0f);
        component.damageText.rectTransform.anchoredPosition = new Vector2(-2f, 6f);
        return component;
    }

    static Transform FindCanvas()
    {
        var hud = FindAnyObjectByType<PlayerHUD>();
        if (hud != null)
        {
            var canvas = hud.GetComponentInParent<Canvas>();
            if (canvas != null) return canvas.transform;
        }
        // 没有 HUD：自己建一个画布
        var go = new GameObject("BossCanvas");
        var c = go.AddComponent<Canvas>();
        c.renderMode = RenderMode.ScreenSpaceOverlay;
        c.sortingOrder = 10;
        var scaler = go.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        return go.transform;
    }

    static RectTransform NewRect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    static RectTransform NewFill(RectTransform parent, string name, Color color)
    {
        var rect = NewRect(name, parent);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        rect.gameObject.AddComponent<Image>().color = color;
        return rect;
    }

    static Text NewText(RectTransform parent, string name, string content, int size, TextAnchor alignment)
    {
        var rect = NewRect(name, parent);
        rect.sizeDelta = new Vector2(800f, 40f);
        var text = rect.gameObject.AddComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize = size;
        text.alignment = alignment;
        text.color = new Color(0.92f, 0.9f, 0.82f);
        text.text = content;
        text.raycastTarget = false;
        var shadow = rect.gameObject.AddComponent<Shadow>();
        shadow.effectColor = new Color(0f, 0f, 0f, 0.8f);
        shadow.effectDistance = new Vector2(2f, -2f);
        return text;
    }

    /// <summary>显示 / 隐藏（淡入淡出）</summary>
    public void Show(bool visible)
    {
        targetAlpha = visible ? 1f : 0f;
        if (!visible) damageShown = 0f;
    }

    /// <summary>设置血量比例。instant = 不播放残影动画（开战时）</summary>
    public void SetHealth(float normalized, bool instant = false)
    {
        if (instant)
        {
            bar.SetValue(1f);
            bar.SetValue(normalized);
        }
        else bar.SetValue(normalized);
    }

    /// <summary>挨了一下：右上角的数字累加；一段时间没再打就清零</summary>
    public void AddDamage(float amount)
    {
        if (Time.time > damageUntil) damageShown = 0f;
        damageShown += amount;
        damageUntil = Time.time + 2f;
    }

    void Update()
    {
        group.alpha = Mathf.MoveTowards(group.alpha, targetAlpha, Time.deltaTime * 1.5f);
        if (damageText != null)
            damageText.text = Time.time <= damageUntil && damageShown > 0f ? Mathf.RoundToInt(damageShown).ToString() : "";
    }
}
