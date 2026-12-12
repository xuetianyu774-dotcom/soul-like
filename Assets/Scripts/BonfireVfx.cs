using UnityEngine;

/// <summary>
/// 篝火的特效：
///   点着的时候：火堆里一直有零星的火星往上飘。
///   点火：火“轰”地一亮（火光变亮再慢慢回落），一团火光闪一下，大把火星往上喷。
///   坐下休息：火光变暖变亮，火星绕着火堆盘旋着往上升；主角身上冒出金色的光点（血、瓶子回满）。
///
/// 不用手动加：Bonfire 自动加上。想调参数：自己在篝火上 Add Component → Bonfire Vfx。
/// </summary>
public class BonfireVfx : MonoBehaviour
{
    [Tooltip("火星的颜色（可以超过 1，配合 Bloom 发光）")]
    public Color emberColor = new Color(3f, 1.25f, 0.35f, 1f);
    [Tooltip("平时每秒飘几颗火星")]
    public float idleEmbers = 4f;
    [Tooltip("点火时喷出几颗火星")]
    public int litBurst = 70;
    [Tooltip("点火时火光最亮是平时的几倍")]
    public float litFlare = 3f;
    [Tooltip("休息时每秒有几颗火星绕着火堆往上转")]
    public float restSwirl = 22f;
    [Tooltip("休息时火光是平时的几倍（更暖更亮）")]
    public float restLight = 1.35f;
    [Tooltip("坐下休息时满屏涌上一阵烟（像黑魂 3）")]
    public bool restSmoke = true;
    [Tooltip("回满血时主角身上光点的颜色")]
    public Color restoreColor = new Color(2.4f, 1.8f, 0.8f, 1f);

    /// <summary>Bonfire 算火光亮度时乘上这个（点火时猛地一亮、休息时更亮）</summary>
    public float LightMultiplier { get; private set; } = 1f;

    ParticleSystem embers, swirl, flash, restore;
    bool built, lit, resting;
    float flareTimer = 999f;
    float restBlend;
    Vector3 fireCenter;

    void Build()
    {
        if (built) return;
        built = true;
        var bonfire = GetComponent<Bonfire>();
        fireCenter = bonfire != null && bonfire.fireLight != null
            ? transform.InverseTransformPoint(bonfire.fireLight.transform.position) : Vector3.up * 0.6f;
        fireCenter.x = 0f; fireCenter.z = 0f;
        fireCenter.y = Mathf.Clamp(fireCenter.y * 0.6f, 0.2f, 0.8f);

        var emberMaterial = VfxKit.Additive(VfxKit.SoftDot, emberColor);

        // 火星：从火堆往上飘，路线扭来扭去，越飘越红、越暗
        embers = VfxKit.MakeSystem("Embers", transform, fireCenter, emberMaterial, true, 300);
        var main = embers.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(1.2f, 2.6f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.025f, 0.06f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.9f, 0.6f), new Color(1f, 0.6f, 0.3f));
        var shape = embers.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Circle;
        shape.radius = 0.3f;
        shape.rotation = new Vector3(-90f, 0f, 0f); // 圆圈平躺在地上
        var velocity = embers.velocityOverLifetime;
        velocity.enabled = true;
        velocity.space = ParticleSystemSimulationSpace.World;
        velocity.x = new ParticleSystem.MinMaxCurve(-0.15f, 0.15f);
        velocity.y = new ParticleSystem.MinMaxCurve(0.6f, 1.4f);
        velocity.z = new ParticleSystem.MinMaxCurve(-0.15f, 0.15f);
        var drag = embers.limitVelocityOverLifetime;
        drag.enabled = true;
        drag.drag = 1.2f;
        VfxKit.FadeInOut(embers, 0.08f, 0.55f, new Color(1f, 0.35f, 0.15f));
        VfxKit.Wobble(embers, 0.6f, 1.2f);
        embers.Play();

        // 休息时的火星漩涡：在火堆周围一圈冒出来，绕着火堆转着往上升
        swirl = VfxKit.MakeSystem("RestSwirl", transform, Vector3.up * 0.1f, emberMaterial, false, 200);
        var swirlMain = swirl.main;
        swirlMain.startLifetime = new ParticleSystem.MinMaxCurve(2.5f, 3.8f);
        swirlMain.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.07f);
        swirlMain.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.85f, 0.5f), new Color(1f, 0.55f, 0.25f));
        var swirlShape = swirl.shape;
        swirlShape.enabled = true;
        swirlShape.shapeType = ParticleSystemShapeType.Circle;
        swirlShape.radius = 0.9f;
        swirlShape.radiusThickness = 0.2f;
        swirlShape.rotation = new Vector3(-90f, 0f, 0f);
        var swirlVelocity = swirl.velocityOverLifetime;
        swirlVelocity.enabled = true;
        swirlVelocity.space = ParticleSystemSimulationSpace.Local;
        swirlVelocity.x = new ParticleSystem.MinMaxCurve(0f, 0f);
        swirlVelocity.y = new ParticleSystem.MinMaxCurve(0.4f, 0.8f);
        swirlVelocity.z = new ParticleSystem.MinMaxCurve(0f, 0f);
        swirlVelocity.orbitalY = new ParticleSystem.MinMaxCurve(1.6f, 2.2f);   // 绕着火堆转
        swirlVelocity.radial = new ParticleSystem.MinMaxCurve(-0.25f, -0.15f); // 一边转一边往中间收
        VfxKit.FadeInOut(swirl, 0.15f, 0.6f, new Color(1f, 0.35f, 0.15f));
        VfxKit.Wobble(swirl, 0.15f, 1f);
        swirl.Play();

        // 点火时的一团火光（大而亮、一闪就没）
        flash = VfxKit.MakeSystem("LitFlash", transform, fireCenter + Vector3.up * 0.3f, VfxKit.Additive(VfxKit.Cloud, new Color(1.1f, 0.42f, 0.12f, 1f)), false, 20);
        var flashMain = flash.main;
        flashMain.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.6f);
        flashMain.startSize = new ParticleSystem.MinMaxCurve(1f, 1.7f);
        flashMain.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        var flashGrow = flash.sizeOverLifetime;
        flashGrow.enabled = true;
        flashGrow.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.6f, 1f, 1.4f));
        VfxKit.FadeInOut(flash, 0.1f, 0.3f, Color.white);
        flash.Play();

        // 回满血：主角身上往上冒的金色光点
        restore = VfxKit.MakeSystem("RestoreGlow", transform, Vector3.zero, VfxKit.Additive(VfxKit.SoftDot, restoreColor), true, 150);
        var restoreMain = restore.main;
        restoreMain.startLifetime = new ParticleSystem.MinMaxCurve(1f, 1.8f);
        restoreMain.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.09f);
        var restoreShape = restore.shape;
        restoreShape.enabled = true;
        restoreShape.shapeType = ParticleSystemShapeType.Box;
        restoreShape.scale = new Vector3(0.7f, 1.6f, 0.7f);
        restoreShape.position = Vector3.up * 0.8f;
        var restoreVelocity = restore.velocityOverLifetime;
        restoreVelocity.enabled = true;
        restoreVelocity.space = ParticleSystemSimulationSpace.World;
        restoreVelocity.x = new ParticleSystem.MinMaxCurve(-0.05f, 0.05f);
        restoreVelocity.y = new ParticleSystem.MinMaxCurve(0.5f, 1.1f);
        restoreVelocity.z = new ParticleSystem.MinMaxCurve(-0.05f, 0.05f);
        VfxKit.FadeInOut(restore, 0.15f, 0.5f, Color.white);
        VfxKit.Wobble(restore, 0.15f, 1f);
        restore.Play();

        SetLit(lit);
    }

    void Start() => Build();

    /// <summary>篝火点着 / 灭了：平时的火星跟着开关</summary>
    public void SetLit(bool on)
    {
        lit = on;
        if (!built) return;
        var e = embers.emission;
        e.rateOverTime = on ? idleEmbers : 0f;
    }

    /// <summary>点火：火光一亮、一团火光、大把火星往上喷，主角身上冒光（点火也会回满血）</summary>
    public void PlayLit(Transform player)
    {
        Build();
        flareTimer = 0f;
        flash.Emit(3);
        var p = new ParticleSystem.EmitParams();
        for (int i = 0; i < litBurst; i++)
        {
            Vector2 r = Random.insideUnitCircle * 0.35f;
            p.position = transform.TransformPoint(fireCenter + new Vector3(r.x, 0f, r.y));
            p.velocity = new Vector3(Random.Range(-0.8f, 0.8f), Random.Range(2f, 4.5f), Random.Range(-0.8f, 0.8f));
            embers.Emit(p, 1);
        }
        PlayRestore(player);
    }

    /// <summary>坐下休息：火更暖更亮、火星开始绕着火堆转，主角身上冒光</summary>
    public void BeginRest(Transform player)
    {
        Build();
        resting = true;
        flareTimer = Mathf.Min(flareTimer, 0.5f); // 坐下时火也轻轻一亮
        if (restSmoke) BonfireRestSmoke.Play();
        PlayRestore(player);
    }

    /// <summary>站起来离开：火星漩涡停下（已经飘着的会飘完）</summary>
    public void EndRest() => resting = false;

    void PlayRestore(Transform player)
    {
        if (player == null) return;
        restore.transform.position = player.position;
        restore.Emit(60);
    }

    void Update()
    {
        if (!built) return;
        flareTimer += Time.deltaTime;
        restBlend = Mathf.MoveTowards(restBlend, resting ? 1f : 0f, Time.deltaTime / 0.8f);

        var s = swirl.emission;
        s.rateOverTime = restSwirl * restBlend;

        // 点火：0.15 秒冲到最亮，再用 1.5 秒落回来
        float flare = flareTimer < 0.15f ? flareTimer / 0.15f : Mathf.Exp(-(flareTimer - 0.15f) * 2.5f);
        LightMultiplier = (1f + (litFlare - 1f) * Mathf.Clamp01(flare)) * Mathf.Lerp(1f, restLight, restBlend);
    }
}
