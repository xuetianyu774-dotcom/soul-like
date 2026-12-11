using System.Collections;
using UnityEngine;

/// <summary>
/// Boss 战流程（挂在 Boss 身上，Boss 本身还是普通的 EnemyAI + EnemyHealth）：
///   1. 平时 Boss 散架躺在地上（沉睡、打不动）
///   2. 玩家穿过雾门走进 Boss 房：雾门锁上，登场演出（BossIntro：黑烟把地上的骨头拼起来、燃起火焰），
///      怒吼的同时屏幕下方出现 Boss 名字和血条，音乐响起（没有 BossIntro 时：Boss 直接爬起来）
///   3. 血量降到一半：Boss 散架倒下、重新拼起来（这段时间打不动），进入第二阶段：
///      出招更快、伤害更高、多了新招式（延迟砸、四连击、连续飞扑），砸地时会放冲击波，身上亮起红光
///   4. 打败：大字横幅、雾门消散、Boss 房里出现篝火；以后休息、死亡都不会让它复活
///   玩家死了：战斗结束，雾门解锁，Boss 回满血躺回原位，可以重新挑战
/// </summary>
[RequireComponent(typeof(EnemyAI))]
[RequireComponent(typeof(EnemyHealth))]
public class BossFight : MonoBehaviour
{
    [Header("Boss")]
    public string bossName = "Bone Warden, the Ossuary King";

    [Header("战场")]
    [Tooltip("Boss 房的范围（世界坐标）：玩家走进来就开战")]
    public Bounds arena = new Bounds(Vector3.zero, new Vector3(28f, 12f, 30f));
    [Tooltip("进出 Boss 房的雾门：开战时锁上，打赢后消失")]
    public FogGate[] fogGates;
    [Tooltip("打赢后出现的东西（比如篝火）")]
    public GameObject[] victoryObjects;

    [Header("第二阶段")]
    [Range(0.1f, 0.9f)] public float phase2Health = 0.5f;
    [Tooltip("第二阶段出招速度倍率")]
    public float phase2ActionSpeed = 1.2f;
    [Tooltip("第二阶段移动速度倍率")]
    public float phase2MoveSpeed = 1.25f;
    [Tooltip("第二阶段伤害倍率")]
    public float phase2Damage = 1.15f;
    [Tooltip("第二阶段身上的红光颜色")]
    public Color phase2LightColor = new Color(1f, 0.25f, 0.1f);

    [Header("冲击波（第二阶段：名字里带 Smash 的招砸下去时）")]
    public string shockwaveKeyword = "Smash";
    public float shockwaveRadius = 5.5f;
    public float shockwaveDamage = 22f;
    [Tooltip("冲击波往外扩散的速度（米/秒）：跑不掉，要翻滚躲")]
    public float shockwaveSpeed = 14f;

    [Header("登场演出")]
    [Tooltip("开场时黑烟把地上的骨头拼成 Boss，再燃起火焰、怒吼（自动加上 Boss Intro，需要 OssuaryWardenFX）。取消勾选 = 直接爬起来")]
    public bool assembleIntro = true;
    [Tooltip("怒吼后过多久把操作还给玩家（秒）")]
    public float introRoarTime = 1.8f;
    [Tooltip("吼的时候出不出声。骷髅没有声带，默认不出声：吼的那一刻 Boss 音乐直接全音量响起，用音乐盖过去。活物 Boss 可以勾上")]
    public bool roarVoice = false;
    [Tooltip("勾上 Roar Voice 时用哪个声音（BossRoar = 嗓子吼，BoneRoar = 骨头版）")]
    public Sfx roarSound = Sfx.BossRoar;

    [Header("战吼（开场爬起来后、进第二阶段时）")]
    [Tooltip("招式表里战吼那一招的名字（伤害 0）。这招只在这两个时候用，不会被随机挑到；招式表里没有这招就不吼")]
    public string warCryPattern = "War Cry";

    [Header("音乐（空着就用 Assets/Resources/Music 里的 boss_phase1 / boss_phase2；Tools → Soul-like → Setup Music 会自动填）")]
    [Tooltip("第一阶段的音乐")]
    public AudioClip musicPhase1;
    [Tooltip("第二阶段叠加上去的一层（和第一层一样长、同时播放）")]
    public AudioClip musicPhase2Layer;
    [Range(0f, 1f)] public float musicVolume = 0.6f;
    [Tooltip("打赢后安静几秒，平时的音乐再慢慢回来")]
    public float victorySilence = 10f;

    public bool InFight { get; private set; }
    public bool Defeated { get; private set; }
    public bool InPhase2 { get; private set; }

    EnemyAI ai;
    EnemyHealth health;
    LockOnTarget lockTarget;
    PlayerStats player;
    PlayerHUD hud;
    BossHealthBar bar;
    AudioSource musicA, musicB;
    Light glow;
    float baseMoveSpeed, baseActionSpeed, baseDamage;
    bool transforming;
    bool pendingDormant = true;
    BossIntro intro;
    bool introPlayed;      // 已经看过一次登场演出（重新挑战时加快）
    bool blockingInput;    // 登场演出时挡住了玩家的操作
    float musicTargetA, musicTargetB;

    void Awake()
    {
        ai = GetComponent<EnemyAI>();
        health = GetComponent<EnemyHealth>();
        lockTarget = GetComponent<LockOnTarget>();
        baseMoveSpeed = ai.moveSpeed;
        baseActionSpeed = ai.actionSpeed;
        baseDamage = ai.damageMultiplier;
        ai.canBeBackstabbed = false;
        health.respawnTime = 0f;

        if (musicPhase1 == null) musicPhase1 = Resources.Load<AudioClip>("Music/boss_phase1");
        if (musicPhase2Layer == null) musicPhase2Layer = Resources.Load<AudioClip>("Music/boss_phase2");
        musicA = CreateMusicSource(musicPhase1);
        musicB = CreateMusicSource(musicPhase2Layer);

        // 第二阶段的红光（平时关着）
        var lightObject = new GameObject("Phase2Glow");
        lightObject.transform.SetParent(transform, false);
        lightObject.transform.localPosition = new Vector3(0f, 1.3f, 0.2f);
        glow = lightObject.AddComponent<Light>();
        glow.type = LightType.Point;
        glow.color = phase2LightColor;
        glow.range = 6f;
        glow.intensity = 0f;
        glow.shadows = LightShadows.None;
        glow.enabled = false;

        // 登场演出：骨头散在地上，开战时被黑烟拼起来（只有骨冢守墓人这种一块块骨头拼成的模型能用）
        intro = GetComponent<BossIntro>();
        if (intro == null && assembleIntro && GetComponent<OssuaryWardenFX>() != null) intro = gameObject.AddComponent<BossIntro>();
    }

    bool UseIntro => intro != null && intro.enabled && assembleIntro;

    void OnEnable()
    {
        health.Damaged += OnDamaged;
        health.Died += OnDied;
        health.Respawned += OnRespawned;
        ai.ActiveStarted += OnActiveStarted;
        if (ai.PatternFilter == null) ai.PatternFilter = NotWarCry;
    }

    /// <summary>平时挑招式时跳过战吼（战吼只在开场、进第二阶段时由这里安排）</summary>
    bool NotWarCry(EnemyAttackPattern pattern) => pattern.name != warCryPattern;

    bool HasWarCry()
    {
        if (ai.patterns == null || string.IsNullOrEmpty(warCryPattern)) return false;
        foreach (var p in ai.patterns)
            if (p != null && p.name == warCryPattern) return true;
        return false;
    }

    /// <summary>爬起来以后马上战吼一声（招式表里没有这招就什么都不做）</summary>
    void QueueWarCry()
    {
        if (!string.IsNullOrEmpty(warCryPattern)) ai.QueuePattern(warCryPattern, 0.1f, 2.5f);
    }

    void OnDisable()
    {
        health.Damaged -= OnDamaged;
        health.Died -= OnDied;
        health.Respawned -= OnRespawned;
        ai.ActiveStarted -= OnActiveStarted;
        if (ai.PatternFilter == NotWarCry) ai.PatternFilter = null;
        if (player != null) player.Died -= OnPlayerDied;
        ReleaseInput();
    }

    AudioSource CreateMusicSource(AudioClip clip)
    {
        var source = gameObject.AddComponent<AudioSource>();
        source.clip = clip;
        source.loop = true;
        source.playOnAwake = false;
        source.spatialBlend = 0f;
        source.volume = 0f;
        return source;
    }

    void Update()
    {
        if (player == null)
        {
            player = FindAnyObjectByType<PlayerStats>();
            if (player != null) player.Died += OnPlayerDied;
        }
        if (hud == null) hud = FindAnyObjectByType<PlayerHUD>();

        // 躺回原位（刚开始游戏、或者玩家死后 Boss 被重置之后）
        if (pendingDormant && !Defeated && health.IsAlive)
        {
            pendingDormant = false;
            ai.SetDormant();
            health.Invulnerable = true;
            if (lockTarget != null) lockTarget.enabled = false; // 躺着的时候锁定不了
            if (UseIntro) intro.Scatter(); // 骨头散在地上
        }

        if (!InFight && !Defeated && health.IsAlive && player != null && !player.IsDead && PlayerEnteredArena())
            StartFight();

        if (InFight && bar != null) bar.SetHealth(health.Health / health.maxHealth);

        // 音乐淡入淡出
        float fade = Time.deltaTime * 0.6f;
        musicA.volume = Mathf.MoveTowards(musicA.volume, musicTargetA * musicVolume * GameSettings.MusicVolume, fade);
        musicB.volume = Mathf.MoveTowards(musicB.volume, musicTargetB * musicVolume * GameSettings.MusicVolume, fade);
        if (musicA.isPlaying && musicA.volume <= 0f && musicTargetA <= 0f) { musicA.Stop(); musicB.Stop(); }

        // 第二阶段的红光一闪一闪
        if (glow.enabled) glow.intensity = Mathf.Lerp(glow.intensity, 2.5f + Mathf.Sin(Time.time * 6f) * 0.8f, Time.deltaTime * 5f);
    }

    bool PlayerEnteredArena()
    {
        if (!arena.Contains(player.transform.position + Vector3.up * 0.5f)) return false;
        if (fogGates != null)
            foreach (var gate in fogGates)
                if (gate != null && gate.IsPassing) return false; // 等穿完雾门、站稳了再开战
        return true;
    }

    // ===================== 开战 =====================

    void StartFight()
    {
        InFight = true;
        SetGatesLocked(true);

        if (bar == null) bar = BossHealthBar.Create(bossName);
        bar.SetHealth(health.Health / health.maxHealth, true);
        GameFeel.SetAmbientLevel(0.3f);
        GameFeel.SetMusicLevel(0f); // 平时的音乐淡出

        if (UseIntro)
        {
            StartCoroutine(IntroSequence());
            return;
        }
        bar.Show(true);
        StartMusic();
        StartCoroutine(WakeUpSequence());
    }

    /// <summary>音乐：两层同时开始播放（保证对齐），第二层先静音，第二阶段再淡入</summary>
    /// <summary>吼：默认不出声（骷髅没有声带），勾上 Roar Voice 才播声音</summary>
    void PlayRoar(float pitch)
    {
        if (roarVoice) GameFeel.Play(roarSound, transform.position + Vector3.up * 2f, 1f, pitch);
    }

    void StartMusic(bool instant = false)
    {
        if (musicA.clip == null) return;
        musicA.Play();
        if (musicB.clip != null) { musicB.timeSamples = 0; musicB.Play(); }
        musicTargetA = 1f;
        musicTargetB = 0f;
        if (instant) musicA.volume = musicVolume * GameSettings.MusicVolume;
    }

    /// <summary>登场演出：黑烟拼骨头 → 点火 → 怒吼（这时出现名字、血条、音乐）→ 把操作还给玩家</summary>
    IEnumerator IntroSequence()
    {
        InputBlocker.Blocked = true;
        blockingInput = true;
        float speed = introPlayed ? intro.retrySpeed : 1f;
        yield return intro.Assemble(speed);
        introPlayed = true;
        if (!InFight) yield break;

        // 怒吼：Boss 还站在原地、镜头还对着它；吼的同时出现名字、血条和音乐
        float roarTime = introRoarTime / speed;
        float roarAt = 0.35f / speed; // 张嘴吼出来的那一刻
        var animatorDriver = GetComponent<EnemyAnimator>();
        if (animatorDriver != null) animatorDriver.PlayScripted(roarTime, "WarCry", "Roar");
        yield return new WaitForSeconds(roarAt);
        if (!InFight) yield break;
        PlayRoar(1f);
        GameFeel.Shake(0.5f);
        bar.Show(true);
        StartMusic(true); // 不淡入，直接全音量砸下来

        yield return new WaitForSeconds(Mathf.Max(0f, roarTime - roarAt));
        if (!InFight) yield break;

        // 吼完：开打，把操作还给玩家
        ai.ReleaseHold();
        health.Invulnerable = false;
        if (lockTarget != null) lockTarget.enabled = true;
        intro.EndCamera();
        ReleaseInput();
    }

    void ReleaseInput()
    {
        if (!blockingInput) return;
        blockingInput = false;
        InputBlocker.Blocked = false;
    }

    IEnumerator WakeUpSequence()
    {
        yield return new WaitForSeconds(0.6f);
        if (!InFight) yield break;
        PlayRoar(1f);
        GameFeel.Shake(0.4f);
        ai.WakeUp();
        // 爬起来以后才能被打、被锁定
        while (InFight && ai.Down != DownPhase.None) yield return null;
        if (!InFight) yield break;
        health.Invulnerable = false;
        if (lockTarget != null) lockTarget.enabled = true;
        QueueWarCry();
    }

    // ===================== 第二阶段 =====================

    void OnDamaged(float amount)
    {
        if (bar != null) bar.AddDamage(amount);
        if (InFight && !InPhase2 && !transforming && health.Health <= health.maxHealth * phase2Health)
            StartCoroutine(Phase2Sequence());
    }

    IEnumerator Phase2Sequence()
    {
        transforming = true;
        health.Invulnerable = true;
        ai.ForceKnockdown(); // 骨头散架倒下……
        GameFeel.Play(Sfx.EnemyDeath, transform.position + Vector3.up, 1f, 0.7f);

        // ……重新拼起来，开始爬的时候吼一声
        while (InFight && ai.Down == DownPhase.Down) yield return null;
        if (!InFight) { transforming = false; yield break; }
        if (!HasWarCry()) PlayRoar(0.85f); // 有战吼的话爬起来后再吼
        GameFeel.Play(Sfx.Shockwave, transform.position, 0.8f);
        GameFeel.ShockwaveRing(transform.position, 4f);
        GameFeel.Shake(0.7f);
        var fx = GetComponent<OssuaryWardenFX>();
        if (fx != null) fx.FloorFireBurst(transform.position, 3f);
        glow.enabled = true;
        glow.intensity = 6f;
        musicTargetB = 1f;
        if (musicB.isPlaying) musicB.volume = musicVolume * GameSettings.MusicVolume; // 二阶段的音乐一下子加进来

        while (InFight && ai.Down != DownPhase.None) yield return null;
        if (!InFight) { transforming = false; yield break; }

        InPhase2 = true;
        ai.Enraged = true;
        ai.actionSpeed = baseActionSpeed * phase2ActionSpeed;
        ai.moveSpeed = baseMoveSpeed * phase2MoveSpeed;
        ai.damageMultiplier = baseDamage * phase2Damage;
        health.Invulnerable = false;
        transforming = false;
        QueueWarCry();
    }

    // ===================== 冲击波 =====================

    void OnActiveStarted(AttackData hit)
    {
        // 战吼吼出来的那一刻：吼声 + 震屏
        if (hit.damage <= 0f && !hit.projectile && hit.name == warCryPattern)
        {
            PlayRoar(InPhase2 ? 0.85f : 1f);
            GameFeel.Shake(0.5f);
            return;
        }
        if (!InPhase2 || string.IsNullOrEmpty(shockwaveKeyword) || !hit.name.Contains(shockwaveKeyword)) return;
        Vector3 center = transform.position + transform.forward * ai.reach * 0.7f;
        StartCoroutine(Shockwave(center));
    }

    IEnumerator Shockwave(Vector3 center)
    {
        // 刀砸到地上再出冲击波
        yield return new WaitForSeconds(0.08f);
        GameFeel.Play(Sfx.Shockwave, center, 1f);
        GameFeel.ShockwaveRing(center, shockwaveRadius);
        GameFeel.Shake(0.55f);

        // 波往外扩散，扫到玩家的那一刻判定一次（翻滚的无敌帧可以躲，举盾可以挡）
        float radius = 0f;
        while (radius < shockwaveRadius && player != null && !player.IsDead)
        {
            radius += shockwaveSpeed * Time.deltaTime;
            Vector3 offset = player.transform.position - center;
            float height = offset.y;
            offset.y = 0f;
            float distance = offset.magnitude;
            if (distance <= radius && distance > 0.3f && Mathf.Abs(height) < 1f)
            {
                player.TakeDamage(shockwaveDamage, offset.normalized * 7f);
                yield break;
            }
            if (distance <= 0.3f) yield break; // 站在正中间：刀已经砍到了，不重复算
            yield return null;
        }
    }

    // ===================== 结束 =====================

    void OnDied()
    {
        if (Defeated) return;
        Defeated = true;
        health.StayDead = true;
        StopAllCoroutines();
        EndFight();
        glow.enabled = false;
        if (UseIntro)
        {
            health.KeepBody = true; // 骨头散在地上，不消失
            intro.Collapse();
        }

        GameFeel.Play(Sfx.Victory, transform.position, 1f);
        SaveSystem.RequestSave();
        GameFeel.Shake(0.5f);
        if (hud != null) StartCoroutine(VictoryBanner());

        // 雾门消散，篝火出现
        if (fogGates != null)
            foreach (var gate in fogGates)
                if (gate != null) gate.gameObject.SetActive(false);
        if (victoryObjects != null)
            foreach (var go in victoryObjects)
                if (go != null) go.SetActive(true);
    }

    /// <summary>读档：Boss 以前就打倒了。骨头散在地上，雾门没了，打赢后出现的东西都在</summary>
    public void RestoreDefeated()
    {
        if (Defeated) return;
        Defeated = true;
        pendingDormant = false;
        health.SetDeadSilently();
        if (glow != null) glow.enabled = false;
        if (ai != null) ai.SetDormant();
        if (UseIntro) intro.Scatter();
        else foreach (var r in GetComponentsInChildren<Renderer>()) r.enabled = false;
        if (fogGates != null)
            foreach (var gate in fogGates)
                if (gate != null) gate.gameObject.SetActive(false);
        if (victoryObjects != null)
            foreach (var go in victoryObjects)
                if (go != null) go.SetActive(true);
    }

    IEnumerator VictoryBanner()
    {
        yield return new WaitForSeconds(1.2f);
        hud.ShowBanner("FOE VANQUISHED", 5f);
    }

    void OnPlayerDied()
    {
        if (!InFight) return;
        StopAllCoroutines();
        EndFight();
        // 玩家复活时 WorldReset 会让 Boss 回满血、回到出生点（触发 OnRespawned）
    }

    void EndFight()
    {
        InFight = false;
        transforming = false;
        if (intro != null) intro.Abort();
        ReleaseInput();
        SetGatesLocked(false);
        if (bar != null) bar.Show(false);
        musicTargetA = 0f;
        musicTargetB = 0f;
        GameFeel.SetAmbientLevel(1f);
        GameFeel.SetMusicLevel(1f, Defeated ? victorySilence : 3f); // 平时的音乐回来（打赢了先安静一会儿）
    }

    void OnRespawned()
    {
        // 回到第一阶段，重新躺下
        InPhase2 = false;
        transforming = false;
        ai.Enraged = false;
        ai.actionSpeed = baseActionSpeed;
        ai.moveSpeed = baseMoveSpeed;
        ai.damageMultiplier = baseDamage;
        glow.enabled = false;
        glow.intensity = 0f;
        pendingDormant = true; // 等 EnemyAI 处理完复活，下一帧再躺下
    }

    void SetGatesLocked(bool locked)
    {
        if (fogGates == null) return;
        foreach (var gate in fogGates)
            if (gate != null) gate.Locked = locked;
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.3f, 0.2f, 0.5f);
        Gizmos.DrawWireCube(arena.center, arena.size);
    }
}
