using System.Collections.Generic;
using UnityEngine;

/// <summary>音效种类。文件放在 Assets/Resources/SFX，名字以下面对应的前缀开头（比如 hit_bone_1.wav、hit_bone_2.wav）</summary>
public enum Sfx
{
    SwingLight, SwingHeavy, HitBone, HitBoneHeavy, HitFlesh, HitFleshHeavy, HitMetal, HitPlayer, Block, GuardBreak, Backstab, BackstabBone, Kick, Ladder,
    Footstep, Roll, EnemyDeath, PlayerDeath, Heal, BonfireLit, Rest, DoorOpen, FogPass, Souls,
    BossRoar, Shockwave, Victory,
    BowDraw, BowRelease, ArrowHit,
    BoneClick, BoneClatter, BoneRoar, BoneGather,
    BlockThump, SwingBig, HitPlayerHeavy, HeavyBoom,
    MenuOpen, MenuStart, UiConfirm, UiSelect, Drink, ItemPickup,
}

/// <summary>敌人身体是什么做的：决定砍中时的声音和特效</summary>
public enum HitMaterial
{
    [Tooltip("骨头（骷髅）：空心的“咔哒”声 + 飞出碎骨片和骨灰")] Bone,
    [Tooltip("肉体（人、野兽）：闷响 + 血")] Flesh,
    [Tooltip("金属铠甲：金属声 + 火花")] Metal,
}

/// <summary>
/// 打击感和声音：音效、命中火花 / 骨屑 / 血、镜头震动、环境音。
/// 场景里没有这个物体时，游戏开始会自动创建一个（用默认设置）。
/// 想调音量、震动强度：菜单 Tools → Soul-like → Setup Hit Feel and Sound，会在场景里放一个 GameFeel 物体，选中它在 Inspector 里调。
///
/// 换音效：把同名前缀的文件（wav / ogg / mp3）放进 Assets/Resources/SFX 就行，同一种有好几个文件时随机挑一个播。
///   swing_light 轻攻击挥空声    swing_heavy 重攻击挥空声
///   hit_bone / hit_bone_heavy 砍中骷髅（轻 / 重）    hit_flesh / hit_flesh_heavy 砍中肉体    hit_metal 砍中铠甲
///   hit_player 主角被打中        block 盾挡住               guard_break 破防      backstab 背刺（肉） backstab_bone 背刺（骷髅）
///   kick 踢中                   footstep 脚步              roll 翻滚             enemy_death 敌人死亡
///   player_death 主角死亡        heal 喝药回血              bonfire_lit 点篝火    rest 篝火休息
///   door_open 开近路门           fog_pass 穿过雾门          souls 捡回魂          ambient 环境音（循环）
/// </summary>
public class GameFeel : MonoBehaviour
{
    [Header("音量")]
    [Range(0f, 1f)] public float masterVolume = 1f;
    [Range(0f, 1f)] public float sfxVolume = 0.8f;
    [Range(0f, 1f)] public float ambientVolume = 0.35f;
    [Range(0f, 1f)] public float musicVolume = 0.5f;
    [Tooltip("平时的背景音乐（可选）。拖一个音乐文件进来就会循环播放；Boss 战时自动淡出，打完再淡入。\n" +
             "Tools → Soul-like → Setup Music 会自动填")]
    public AudioClip music;
    [Tooltip("平时音乐淡入要几秒（淡出固定 1.5 秒左右）")]
    public float musicFadeInTime = 4f;
    [Tooltip("音效有多少是“立体声位置”：0 = 不管远近一样大，1 = 完全按位置（远了就小声）")]
    [Range(0f, 1f)] public float spatialBlend = 0.6f;

    [Header("打击感")]
    [Tooltip("镜头震动的强度。0 = 关掉震动，1 = 默认，2 = 很夸张")]
    [Range(0f, 2f)] public float shakeStrength = 1f;
    [Tooltip("盾挡住的这一下多重（伤害 × 冲击力）算“轻”：小兵普通砍大概 15~25")]
    public float blockLightWeight = 18f;
    [Tooltip("多重算“最重”：Boss 跳劈大概 70。越接近这个值，挡住时的声音越低沉、震得越厉害；超过一半就会顿帧")]
    public float blockHeavyWeight = 65f;
    [Tooltip("命中时的火花、骨屑、血")]
    public bool hitParticles = true;
    [Tooltip("砍中敌人时敌人的动作也停顿一下（和主角的停顿一起，砍中的手感更重）")]
    public bool freezeEnemyOnHit = true;

    [Header("粒子材质（Setup Hit Feel and Sound 会自动生成；空着就在运行时临时生成）")]
    public Material sparkMaterial;
    public Material dustMaterial;
    public Material chipMaterial;

    static GameFeel instance;
    static bool quitting;

    /// <summary>场景里的 GameFeel（没有就自动创建）</summary>
    public static GameFeel Instance
    {
        get
        {
            if (instance == null && Application.isPlaying && !quitting)
            {
                instance = FindAnyObjectByType<GameFeel>();
                if (instance == null) instance = new GameObject("GameFeel").AddComponent<GameFeel>();
            }
            return instance;
        }
    }

    static readonly Dictionary<Sfx, string> Prefixes = new Dictionary<Sfx, string>
    {
        { Sfx.SwingLight, "swing_light" }, { Sfx.SwingHeavy, "swing_heavy" }, { Sfx.HitBone, "hit_bone" },
        { Sfx.HitBoneHeavy, "hit_bone_heavy" }, { Sfx.HitFlesh, "hit_flesh" }, { Sfx.HitFleshHeavy, "hit_flesh_heavy" },
        { Sfx.HitMetal, "hit_metal" }, { Sfx.HitPlayer, "hit_player" }, { Sfx.Block, "block" },
        { Sfx.GuardBreak, "guard_break" }, { Sfx.Backstab, "backstab" }, { Sfx.BackstabBone, "backstab_bone" }, { Sfx.Kick, "kick" }, { Sfx.Ladder, "ladder" },
        { Sfx.Footstep, "footstep" }, { Sfx.Roll, "roll" }, { Sfx.EnemyDeath, "enemy_death" },
        { Sfx.PlayerDeath, "player_death" }, { Sfx.Heal, "heal" }, { Sfx.BonfireLit, "bonfire_lit" },
        { Sfx.Rest, "rest" }, { Sfx.DoorOpen, "door_open" }, { Sfx.FogPass, "fog_pass" }, { Sfx.Souls, "souls" },
        { Sfx.BossRoar, "boss_roar" }, { Sfx.Shockwave, "shockwave" }, { Sfx.Victory, "victory" },
        { Sfx.BowDraw, "bow_draw" }, { Sfx.BowRelease, "bow_release" }, { Sfx.ArrowHit, "arrow_hit" },
        { Sfx.BoneClick, "bone_click" }, { Sfx.BoneClatter, "bone_clatter" }, { Sfx.BoneRoar, "bone_roar" }, { Sfx.BoneGather, "bone_gather" },
        { Sfx.BlockThump, "block_thump" }, { Sfx.SwingBig, "swing_big" }, { Sfx.HitPlayerHeavy, "hit_player_heavy" }, { Sfx.HeavyBoom, "heavy_boom" },
        { Sfx.MenuOpen, "menu_open" }, { Sfx.MenuStart, "menu_start" }, { Sfx.UiConfirm, "ui_confirm" }, { Sfx.UiSelect, "ui_select" },
        { Sfx.Drink, "drink" }, { Sfx.ItemPickup, "item_pickup" },
    };

    readonly Dictionary<Sfx, AudioClip[]> clips = new Dictionary<Sfx, AudioClip[]>();
    readonly Dictionary<Sfx, int> lastIndex = new Dictionary<Sfx, int>();
    AudioSource[] pool;
    int nextSource;
    AudioSource ambientSource, musicSource;
    ParticleSystem sparks, dust, blood, chips;
    float ambientDuck = 1f, ambientDuckTarget = 1f;
    float musicDuck = 1f, musicDuckTarget = 1f, musicDelay;

    /// <summary>
    /// 平时的背景音乐调大调小（Boss 战时调成 0）。1 = 正常，0 = 静音，会慢慢过渡；
    /// delay = 等几秒再开始变（打赢 Boss 后先安静一会儿）
    /// </summary>
    public static void SetMusicLevel(float level, float delay = 0f)
    {
        var feel = Instance;
        if (feel == null) return;
        feel.musicDuckTarget = Mathf.Clamp01(level);
        feel.musicDelay = Mathf.Max(0f, delay);
    }

    /// <summary>环境音调小（Boss 战有音乐时）。1 = 正常，0 = 静音，会慢慢过渡</summary>
    public static void SetAmbientLevel(float level)
    {
        var feel = Instance;
        if (feel != null) feel.ambientDuckTarget = Mathf.Clamp01(level);
    }

    /// <summary>骷髅散架：哗啦一声，一团骨灰，飞出一把碎骨片</summary>
    public static void BonesCollapse(Vector3 center, float scale)
    {
        var feel = Instance;
        if (feel == null) return;
        Play(Sfx.HitBoneHeavy, center, 0.9f, Random.Range(0.75f, 0.9f) / Mathf.Max(0.7f, scale));
        feel.EmitDust(center, Vector3.up, Mathf.RoundToInt(14 * scale), 1.1f * scale, HitMaterial.Bone);
        feel.EmitBoneChips(center + Vector3.up * 0.3f * scale, Vector3.up, Mathf.RoundToInt(12 * scale), 2.5f);
        Shake(0.15f);
    }

    /// <summary>冲击波：一圈尘土往外扩散（Boss 砸地）</summary>
    public static void ShockwaveRing(Vector3 center, float radius)
    {
        var feel = Instance;
        if (feel == null || !feel.hitParticles || feel.dust == null) return;
        var p = new ParticleSystem.EmitParams();
        int count = 48;
        for (int i = 0; i < count; i++)
        {
            float angle = i * Mathf.PI * 2f / count + Random.Range(-0.05f, 0.05f);
            Vector3 dir = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            p.position = center + dir * 0.6f + Vector3.up * 0.15f;
            p.velocity = dir * radius * Random.Range(3.6f, 4.4f) + Vector3.up * Random.Range(0.2f, 0.8f);
            p.startLifetime = Random.Range(0.5f, 0.8f);
            p.startSize = Random.Range(0.5f, 0.9f);
            float g = Random.Range(0.55f, 0.75f);
            p.startColor = new Color(g, g * 0.93f, g * 0.82f, 0.55f);
            feel.dust.Emit(p, 1);
        }
        feel.EmitBoneChips(center, Vector3.up, 10, 4f);
    }
    ThirdPersonCamera cameraRig;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void AutoCreate()
    {
        quitting = false;
        _ = Instance;
    }

    void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }
        instance = this;
        LoadClips();
        CreateAudioSources();
        CreateParticles();
    }

    void OnApplicationQuit() => quitting = true;

    void Start()
    {
        // 主角和敌人自动加上脚步声
        foreach (var player in FindObjectsByType<PlayerController>(FindObjectsSortMode.None))
            if (player.GetComponent<FootstepAudio>() == null) player.gameObject.AddComponent<FootstepAudio>();
        foreach (var enemy in FindObjectsByType<EnemyAI>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (enemy.GetComponent<FootstepAudio>() == null)
            {
                var steps = enemy.gameObject.AddComponent<FootstepAudio>();
                steps.volume = 0.35f;
            }
    }

    void Update()
    {
        UpdateFlash(Time.unscaledDeltaTime);
        float master = masterVolume;
        ambientDuck = Mathf.MoveTowards(ambientDuck, ambientDuckTarget, Time.deltaTime * 0.5f);
        if (ambientSource != null) ambientSource.volume = ambientVolume * master * ambientDuck * GameSettings.AmbientVolume;
        if (musicSource != null)
        {
            if (music != null && musicSource.clip != music) { musicSource.clip = music; musicSource.Play(); }
            if (musicDelay > 0f) musicDelay -= Time.deltaTime;
            else
            {
                float speed = musicDuckTarget > musicDuck ? 1f / Mathf.Max(0.1f, musicFadeInTime) : 0.7f;
                musicDuck = Mathf.MoveTowards(musicDuck, musicDuckTarget, Time.deltaTime * speed);
            }
            musicSource.volume = musicVolume * master * musicDuck * GameSettings.MusicVolume;
            // 完全静音时暂停（之后从停下的地方接着放），调大时接着放
            if (musicDuck <= 0f) { if (musicSource.isPlaying) musicSource.Pause(); }
            else if (!musicSource.isPlaying && musicSource.clip != null) musicSource.UnPause();
        }
    }

    // ===================== 声音 =====================

    void LoadClips()
    {
        var all = Resources.LoadAll<AudioClip>("SFX");
        // Resources/SFXPack：从第三方声音包里挑出来的声音（不上传 GitHub）。有同名前缀的就用它们，代替自己合成的
        var pack = Resources.LoadAll<AudioClip>("SFXPack");
        foreach (var pair in Prefixes)
        {
            var list = Matching(pack, pair.Value);
            if (list.Count == 0) list = Matching(all, pair.Value);
            clips[pair.Key] = list.ToArray();
        }
    }

    static List<AudioClip> Matching(AudioClip[] source, string prefix)
    {
        var list = new List<AudioClip>();
        foreach (var clip in source)
            if (MatchesPrefix(clip.name.ToLowerInvariant(), prefix)) list.Add(clip);
        return list;
    }

    /// <summary>名字 = 前缀，或者 前缀_数字（hit_bone_2 算 hit_bone，但 hit_bone_heavy_1 不算）</summary>
    static bool MatchesPrefix(string name, string prefix)
    {
        if (name == prefix) return true;
        if (!name.StartsWith(prefix + "_")) return false;
        string rest = name.Substring(prefix.Length + 1);
        if (rest.Length == 0) return false;
        foreach (char c in rest)
            if (!char.IsDigit(c)) return false;
        return true;
    }

    void CreateAudioSources()
    {
        pool = new AudioSource[20];
        for (int i = 0; i < pool.Length; i++)
        {
            var go = new GameObject("Sfx " + i);
            go.transform.SetParent(transform, false);
            var source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 4f;
            source.maxDistance = 40f;
            source.dopplerLevel = 0f;
            pool[i] = source;
        }

        ambientSource = gameObject.AddComponent<AudioSource>();
        ambientSource.loop = true;
        ambientSource.spatialBlend = 0f;
        ambientSource.playOnAwake = false;
        foreach (var clip in Resources.LoadAll<AudioClip>("SFX"))
            if (clip.name.ToLowerInvariant().StartsWith("ambient")) { ambientSource.clip = clip; break; }
        if (ambientSource.clip != null) ambientSource.Play();

        musicSource = gameObject.AddComponent<AudioSource>();
        musicSource.loop = true;
        musicSource.spatialBlend = 0f;
        musicSource.playOnAwake = false;
    }

    /// <summary>在某个位置播一个音效。pitch 会自动随机一点点，同一个声音连播不会太单调</summary>
    public static void Play(Sfx id, Vector3 position, float volume = 1f, float pitch = 1f)
    {
        var feel = Instance;
        if (feel != null) feel.PlayInternal(id, position, volume, pitch);
    }

    /// <summary>
    /// 用调用者自己的 AudioSource 播（长的声音用这个：公共的 20 个声道轮流用，短音效一多就会把长声音挤掉）。
    /// 音量同样跟着总音量 / 音效音量走。
    /// </summary>
    public static void PlayOn(AudioSource source, Sfx id, float volume = 1f, float pitch = 1f)
    {
        var feel = Instance;
        if (feel == null || source == null) return;
        if (!feel.clips.TryGetValue(id, out var list) || list.Length == 0) return;
        source.spatialBlend = feel.spatialBlend;
        source.pitch = pitch;
        source.volume = Mathf.Clamp01(volume * feel.sfxVolume * feel.masterVolume * GameSettings.SfxVolume);
        source.clip = list[Random.Range(0, list.Length)];
        source.Play();
    }

    void PlayInternal(Sfx id, Vector3 position, float volume, float pitch)
    {
        if (!clips.TryGetValue(id, out var list) || list.Length == 0 || pool == null) return;
        int index = Random.Range(0, list.Length);
        if (list.Length > 1 && lastIndex.TryGetValue(id, out int last) && index == last) index = (index + 1) % list.Length;
        lastIndex[id] = index;

        var source = pool[nextSource];
        nextSource = (nextSource + 1) % pool.Length;
        source.transform.position = position;
        source.spatialBlend = spatialBlend;
        source.pitch = pitch * Random.Range(0.93f, 1.07f);
        source.volume = Mathf.Clamp01(volume * sfxVolume * masterVolume * GameSettings.SfxVolume);
        source.clip = list[index];
        source.Play();
    }

    // ===================== 镜头震动 =====================

    /// <summary>重击后画面慢慢晃几下（头晕的感觉）。amount 0~1</summary>
    public static void Sway(float amount)
    {
        var feel = Instance;
        if (feel == null || feel.shakeStrength <= 0f) return;
        if (feel.cameraRig == null) feel.cameraRig = FindAnyObjectByType<ThirdPersonCamera>();
        if (feel.cameraRig != null) feel.cameraRig.AddSway(amount * feel.shakeStrength);
    }

    /// <summary>镜头顺着冲击的方向被顶开一下再弹回来。direction = 冲击往哪走，amount = 米</summary>
    public static void Kick(Vector3 direction, float amount)
    {
        var feel = Instance;
        if (feel == null || feel.shakeStrength <= 0f) return;
        if (feel.cameraRig == null) feel.cameraRig = FindAnyObjectByType<ThirdPersonCamera>();
        if (feel.cameraRig != null) feel.cameraRig.AddKick(direction, amount * feel.shakeStrength);
    }

    /// <summary>震一下镜头。amount 0~1：0.3 = 轻，0.5 = 中，0.8 = 重</summary>
    public static void Shake(float amount)
    {
        var feel = Instance;
        if (feel == null || feel.shakeStrength <= 0f) return;
        if (feel.cameraRig == null) feel.cameraRig = FindAnyObjectByType<ThirdPersonCamera>();
        if (feel.cameraRig != null) feel.cameraRig.AddShake(amount * feel.shakeStrength);
    }

    // ===================== 组合好的打击效果（给战斗脚本调用） =====================

    /// <summary>挥刀出手（判定开始）时的风声。big = 重攻击 / 大体型敌人</summary>
    public static void Swing(Vector3 position, bool heavy, float pitch = 1f)
    {
        Play(heavy ? Sfx.SwingHeavy : Sfx.SwingLight, position, heavy ? 0.8f : 0.6f, pitch);
    }

    /// <summary>主角砍中敌人</summary>
    public static void PlayerHitEnemy(EnemyHealth enemy, Vector3 point, Vector3 direction, float hitstop, bool heavy, bool kick)
    {
        var feel = Instance;
        if (feel == null) return;
        HitMaterial material = enemy != null ? enemy.hitMaterial : HitMaterial.Bone;
        if (kick)
        {
            Play(Sfx.Kick, point, 0.9f);
            feel.EmitDust(point, direction, 6, 0.5f, material);
            if (material == HitMaterial.Bone) feel.EmitBoneChips(point, direction, 3, 2f);
            Shake(0.3f);
        }
        else
        {
            feel.MaterialHit(material, point, direction, heavy);
            Shake(heavy ? 0.5f : 0.3f);
        }
        if (feel.freezeEnemyOnHit && enemy != null)
        {
            var animator = enemy.GetComponent<EnemyAnimator>();
            if (animator != null) animator.Freeze(hitstop);
        }
    }

    /// <summary>处决时一脚踹在挂在剑上的敌人身上：比普通踢腿更重的“嘭”，再叠一层身体被踹中的闷响</summary>
    public static void CriticalKick(EnemyHealth enemy, Vector3 point, Vector3 direction, float hitstop)
    {
        var feel = Instance;
        if (feel == null) return;
        HitMaterial material = enemy != null ? enemy.hitMaterial : HitMaterial.Bone;
        Play(Sfx.Kick, point, 1f, 0.85f);                                          // 靴子踹上去
        Play(material == HitMaterial.Bone ? Sfx.HitBoneHeavy : Sfx.HitFleshHeavy, point, 0.7f, 0.75f); // 身体被踹中的闷响
        feel.EmitDust(point, direction, 10, 0.7f, material);
        if (material == HitMaterial.Bone) feel.EmitBoneChips(point, direction, 5, 2.5f);
        Shake(0.45f);
        if (feel.freezeEnemyOnHit && enemy != null)
        {
            var animator = enemy.GetComponent<EnemyAnimator>();
            if (animator != null) animator.Freeze(hitstop);
        }
    }

    /// <summary>处决时一脚把敌人从剑上踢开：剑拔出来的那一下再喷一点血 / 骨渣（声音由踢中的声音负责）</summary>
    public static void SwordPulledOut(EnemyHealth enemy, Vector3 point, Vector3 direction)
    {
        var feel = Instance;
        if (feel == null) return;
        HitMaterial material = enemy != null ? enemy.hitMaterial : HitMaterial.Bone;
        feel.MaterialHit(material, point, direction, true, false);
        if (material == HitMaterial.Bone) feel.EmitBoneChips(point, direction, 6, 2.5f);
        Shake(0.5f);
    }

    /// <summary>处决时剑从身体另一边穿出来：那一边往外喷血 / 骨渣。first = 刚捅穿的那一下（多），否则是挂在剑上时再顶一下（少）</summary>
    public static void ImpaleThrough(EnemyHealth enemy, Vector3 point, Vector3 direction, bool first)
    {
        var feel = Instance;
        if (feel == null) return;
        HitMaterial material = enemy != null ? enemy.hitMaterial : HitMaterial.Bone;
        feel.MaterialHit(material, point, direction, first, !first && material != HitMaterial.Bone);
        if (material == HitMaterial.Bone) feel.EmitBoneChips(point, direction, first ? 12 : 5, first ? 4f : 2f);
        if (!first)
        {
            if (material == HitMaterial.Bone) Play(Sfx.HitBone, point, 0.55f, 0.8f); // 剑在骨头里一顶：闷闷的“咔”
            Shake(0.25f);
        }
    }

    /// <summary>踢中举盾的敌人：破防</summary>
    public static void EnemyGuardBroken(Vector3 point, Vector3 direction)
    {
        var feel = Instance;
        if (feel == null) return;
        Play(Sfx.GuardBreak, point, 1f);
        feel.EmitSparks(point, direction, 26, 6f);
        Shake(0.55f);
    }

    /// <summary>主角砍在敌人的盾上。broke = 这一下把盾打破了</summary>
    public static void EnemyBlocked(EnemyHealth enemy, Vector3 point, Vector3 direction, float hitstop, bool broke)
    {
        var feel = Instance;
        if (feel == null) return;
        Play(Sfx.Block, point, 0.8f, broke ? 0.8f : 1.1f);
        if (broke) { Play(Sfx.GuardBreak, point, 0.85f); Play(Sfx.BlockThump, point, 0.7f); }
        feel.EmitSparks(point, direction, broke ? 28 : 14, broke ? 6f : 4.5f);
        Shake(broke ? 0.55f : 0.25f);
        if (feel.freezeEnemyOnHit && enemy != null)
        {
            var animator = enemy.GetComponent<EnemyAnimator>();
            if (animator != null) animator.Freeze(hitstop * 0.8f);
        }
    }

    /// <summary>敌人被打倒：身体砸到地上的那一下（等倒地动作摔到地面再响）</summary>
    public static void EnemyKnockedDown(EnemyAI enemy)
    {
        var feel = Instance;
        if (feel == null || enemy == null) return;
        Shake(0.3f);
        feel.StartCoroutine(feel.KnockdownImpact(enemy, 0.2f));
    }

    System.Collections.IEnumerator KnockdownImpact(EnemyAI enemy, float delay)
    {
        yield return new WaitForSeconds(delay);
        // 等它飞完落地（最多等 1.5 秒）
        float giveUp = Time.time + 1.5f;
        while (enemy != null && enemy.IsAirborne && Time.time < giveUp) yield return null;
        if (enemy == null) yield break;
        var health = enemy.GetComponent<EnemyHealth>();
        HitMaterial material = health != null ? health.hitMaterial : HitMaterial.Bone;
        float scale = enemy.transform.lossyScale.y;
        Vector3 ground = enemy.transform.position + Vector3.up * 0.15f;
        Play(material == HitMaterial.Bone ? Sfx.HitBoneHeavy : Sfx.Kick, ground, 0.8f, 0.7f);
        EmitDust(ground, Vector3.up, Mathf.RoundToInt(10 * scale), 0.9f * scale, material);
        Shake(0.2f);
    }

    /// <summary>背刺捅进去的那一下</summary>
    public static void Backstab(EnemyHealth enemy, Vector3 point, Vector3 direction, float hitstop)
    {
        var feel = Instance;
        if (feel == null) return;
        HitMaterial material = enemy != null ? enemy.hitMaterial : HitMaterial.Bone;
        // 背刺有自己的专属音效（比普通重击更重、更长），不再播普通砍中的声音
        bool special = material == HitMaterial.Flesh || material == HitMaterial.Bone;
        if (material == HitMaterial.Flesh) Play(Sfx.Backstab, point, 1f);          // 捅进肉里的闷响
        else if (material == HitMaterial.Bone) Play(Sfx.BackstabBone, point, 1f);  // 刀刮过脊椎、骨头碎裂、重击、碎骨落地
        feel.MaterialHit(material, point, direction, true, !special);
        if (material == HitMaterial.Bone) feel.EmitBoneChips(point, direction, 10, 3f); // 背刺：骨头碎得更多
        Shake(0.65f);
        if (feel.freezeEnemyOnHit && enemy != null)
        {
            var animator = enemy.GetComponent<EnemyAnimator>();
            if (animator != null) animator.Freeze(hitstop);
        }
    }

    /// <summary>按材质播放砍中的声音和特效</summary>
    void MaterialHit(HitMaterial material, Vector3 point, Vector3 direction, bool heavy, bool sound = true)
    {
        switch (material)
        {
            case HitMaterial.Bone:
                if (sound) Play(heavy ? Sfx.HitBoneHeavy : Sfx.HitBone, point, 1f);
                EmitBoneChips(point, direction, heavy ? 14 : 7, heavy ? 3.5f : 2.5f);
                EmitDust(point, direction, heavy ? 8 : 4, heavy ? 0.7f : 0.5f, material);
                break;
            case HitMaterial.Flesh:
                if (sound) Play(heavy ? Sfx.HitFleshHeavy : Sfx.HitFlesh, point, 1f);
                EmitBlood(point, direction, heavy ? 16 : 9);
                break;
            default:
                Play(Sfx.HitMetal, point, 1f);
                EmitSparks(point, direction, heavy ? 22 : 12, heavy ? 6f : 4.5f);
                break;
        }
    }

    /// <summary>
    /// 主角被打中。weight = 这一下有多重（伤害 × 冲击力，不填 = 按伤害算）。
    /// 越重：砍中身体的声音越低，叠上骨头碎裂的“咔嚓”和很低的“轰”，震得越厉害，血越多，屏幕边缘闪红，
    /// 特别重的（Boss 跳劈）整个画面顿一下。
    /// </summary>
    public static void PlayerHit(Vector3 point, Vector3 direction, float damage, float weight = -1f)
    {
        var feel = Instance;
        if (feel == null) return;
        if (weight < 0f) weight = damage;
        float heavy = Mathf.InverseLerp(feel.blockLightWeight, feel.blockHeavyWeight, weight); // 0 = 小兵轻砍，1 = Boss 重砸
        Play(Sfx.HitPlayer, point, 0.8f, Mathf.Lerp(1.05f, 0.8f, heavy));
        if (heavy > 0.25f) Play(Sfx.HitPlayerHeavy, point, Mathf.Lerp(0.45f, 0.75f, heavy), Mathf.Lerp(1f, 0.8f, heavy));
        if (heavy > 0.1f) Play(Sfx.HeavyBoom, point, Mathf.Lerp(0.3f, 0.7f, heavy), Mathf.Lerp(1.1f, 0.85f, heavy));
        feel.EmitBlood(point, direction, Mathf.RoundToInt(Mathf.Lerp(6f, 24f, heavy)));
        Shake(Mathf.Lerp(0.4f, 1f, heavy));
        if (heavy > 0.4f) ImpactFreeze(Mathf.Lerp(0.05f, 0.13f, (heavy - 0.4f) / 0.6f));
        feel.Flash(new Color(0.55f, 0f, 0f), Mathf.Lerp(0.25f, 0.6f, heavy), Mathf.Lerp(0.3f, 0.6f, heavy));
        Kick(direction, Mathf.Lerp(0.06f, 0.3f, heavy));       // 镜头顺着这一刀的方向被顶开
        if (heavy > 0.2f) Sway(Mathf.Lerp(0.3f, 0.9f, heavy)); // 重击：画面晃几下
    }

    // ===================== 屏幕边缘闪一下（被重击时闪红） =====================

    UnityEngine.UI.RawImage flashImage;
    float flashAlpha, flashFade;

    /// <summary>屏幕四周闪一下颜色，duration 秒内淡掉（真实时间，顿帧时也会淡）</summary>
    public void Flash(Color color, float strength, float duration)
    {
        if (flashImage == null) CreateFlash();
        color.a = 1f;
        flashImage.color = color;
        flashAlpha = Mathf.Max(flashAlpha, Mathf.Clamp01(strength));
        flashFade = flashAlpha / Mathf.Max(0.05f, duration);
        UpdateFlash(0f);
    }

    void CreateFlash()
    {
        var go = new GameObject("HitFlash");
        go.transform.SetParent(transform, false);
        var canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 40; // 在血条、HUD 上面，在暂停菜单、标题下面
        flashImage = new GameObject("Vignette").AddComponent<UnityEngine.UI.RawImage>();
        flashImage.transform.SetParent(go.transform, false);
        flashImage.raycastTarget = false;
        var rt = flashImage.rectTransform;
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
        // 中间透明、四周渐渐变实的圆形渐变
        const int size = 128;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f) / size * 2f - 1f, dy = (y + 0.5f) / size * 2f - 1f;
                float d = Mathf.Sqrt(dx * dx + dy * dy) / 1.41421f;
                float a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.35f, 1f, d));
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255));
            }
        tex.SetPixels32(pixels);
        tex.Apply();
        flashImage.texture = tex;
        flashImage.enabled = false;
    }

    void UpdateFlash(float dt)
    {
        if (flashImage == null) return;
        flashAlpha = Mathf.Max(0f, flashAlpha - flashFade * dt);
        var c = flashImage.color;
        c.a = flashAlpha;
        flashImage.color = c;
        flashImage.enabled = flashAlpha > 0.001f;
    }

    /// <summary>
    /// 用盾挡住了。guardBroken = 体力不够被打破防。
    /// weight = 这一下有多重（伤害 × 冲击力）：越重，“铛”越低沉，底下垫的“咚”越响，震得越厉害，火花越多，
    /// 特别重的（Boss 跳劈）整个画面还会顿一下。
    /// </summary>
    public static void PlayerBlocked(Vector3 point, Vector3 direction, bool guardBroken, float weight = 20f)
    {
        var feel = Instance;
        if (feel == null) return;
        float heavy = Mathf.InverseLerp(feel.blockLightWeight, feel.blockHeavyWeight, weight); // 0 = 小兵轻砍，1 = Boss 重砸
        if (guardBroken) heavy = Mathf.Max(heavy, 0.6f);
        // 几层叠在一起容易爆音，所以每层都留一点余量
        Play(Sfx.Block, point, 0.8f, Mathf.Lerp(1.05f, 0.72f, heavy));
        if (guardBroken) Play(Sfx.GuardBreak, point, 0.85f);
        if (heavy > 0.15f) Play(Sfx.BlockThump, point, Mathf.Lerp(0.4f, 0.85f, heavy), Mathf.Lerp(1.1f, 0.85f, heavy));
        feel.EmitSparks(point, direction, Mathf.RoundToInt(Mathf.Lerp(16f, 36f, heavy)) + (guardBroken ? 10 : 0), Mathf.Lerp(5f, 7.5f, heavy));
        Shake(Mathf.Max(guardBroken ? 0.6f : 0f, Mathf.Lerp(0.3f, 0.8f, heavy)));
        if (heavy > 0.4f) ImpactFreeze(Mathf.Lerp(0.05f, 0.12f, (heavy - 0.4f) / 0.6f));
        if (heavy > 0.3f || guardBroken) feel.Flash(new Color(1f, 0.6f, 0.25f), Mathf.Lerp(0.12f, 0.35f, heavy), 0.35f); // 火星迸出来的橙色闪光
        Kick(-direction, Mathf.Lerp(0.04f, 0.22f, heavy));                    // 连人带盾被往后顶
        if (heavy > 0.3f || guardBroken) Sway(Mathf.Lerp(0.25f, 0.7f, heavy)); // 重击挡住：画面晃几下
    }

    /// <summary>重击的“顿帧”：整个画面停住一瞬间（秒，真实时间）。暂停菜单打开了就不管</summary>
    public static void ImpactFreeze(float duration)
    {
        var feel = Instance;
        if (feel == null || duration <= 0f || Time.timeScale < 0.99f) return;
        feel.StartCoroutine(feel.FreezeRoutine(duration));
    }

    const float FreezeTimeScale = 0.03f;

    System.Collections.IEnumerator FreezeRoutine(float duration)
    {
        Time.timeScale = FreezeTimeScale;
        yield return new WaitForSecondsRealtime(duration);
        if (Mathf.Approximately(Time.timeScale, FreezeTimeScale)) Time.timeScale = 1f; // 中途打开了暂停菜单就别改回来
    }

    // ===================== 粒子 =====================

    void CreateParticles()
    {
        var dot = Resources.Load<Texture2D>("GameFeel/soft_dot");
        if (sparkMaterial == null) sparkMaterial = Resources.Load<Material>("GameFeel/GF_Spark");
        if (dustMaterial == null) dustMaterial = Resources.Load<Material>("GameFeel/GF_Dust");
        if (sparkMaterial == null) sparkMaterial = CreateParticleMaterial(true, dot);
        if (dustMaterial == null) dustMaterial = CreateParticleMaterial(false, dot);
        if (chipMaterial == null) chipMaterial = Resources.Load<Material>("GameFeel/GF_Chip");
        if (chipMaterial == null) chipMaterial = CreateParticleMaterial(false, Resources.Load<Texture2D>("GameFeel/bone_chip"), "GF_Chip");

        sparks = CreateSystem("Sparks", sparkMaterial, 1.2f, true);
        dust = CreateSystem("Dust", dustMaterial, 0.15f, false);
        blood = CreateSystem("Blood", dustMaterial, 2.2f, false);
        chips = CreateSystem("BoneChips", chipMaterial, 2.5f, false);

        // 碎骨片：掉到地上会弹两下，然后慢慢消失
        var collision = chips.collision;
        collision.enabled = true;
        collision.type = ParticleSystemCollisionType.World;
        collision.mode = ParticleSystemCollisionMode.Collision3D;
        collision.dampen = 0.45f;
        collision.bounce = 0.3f;
        collision.quality = ParticleSystemCollisionQuality.Medium;
        collision.radiusScale = 0.5f;
        FadeOut(chips, 0.75f);
        FadeOut(dust, 0.3f);
        FadeOut(blood, 0.6f);

        // 骨屑、尘土：慢慢变大、变淡
        var size = dust.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.5f, 1f, 1.6f));
        var dustDrag = dust.limitVelocityOverLifetime;
        dustDrag.enabled = true;
        dustDrag.drag = 4f;
    }

    /// <summary>粒子在生命的最后一段慢慢变透明（而不是突然消失）</summary>
    static void FadeOut(ParticleSystem system, float fadeStart)
    {
        var col = system.colorOverLifetime;
        col.enabled = true;
        var gradient = new Gradient();
        gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, fadeStart), new GradientAlphaKey(0f, 1f) });
        col.color = gradient;
    }

    /// <summary>
    /// 粒子材质：URP 的粒子着色器，贴一张柔和的圆点贴图。additive = 叠加发光（火花），否则半透明（灰尘、血）
    /// （编辑器工具也用这个函数生成材质文件）
    /// </summary>
    public static Material CreateParticleMaterial(bool additive, Texture2D texture, string name = null)
    {
        var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (shader == null) shader = Shader.Find("Sprites/Default");
        var material = new Material(shader) { name = name ?? (additive ? "GF_Spark" : "GF_Dust") };
        if (texture != null)
        {
            if (material.HasProperty("_BaseMap")) material.SetTexture("_BaseMap", texture);
            material.mainTexture = texture;
        }
        if (material.HasProperty("_Surface"))
        {
            material.SetFloat("_Surface", 1f); // 透明
            material.SetFloat("_Blend", additive ? 2f : 0f); // 2 = 叠加，0 = 普通半透明
            material.SetFloat("_SrcBlend", additive ? (float)UnityEngine.Rendering.BlendMode.SrcAlpha : (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", additive ? (float)UnityEngine.Rendering.BlendMode.One : (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0f);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        }
        // 火花颜色调亮（超过 1 的颜色配合 Bloom 会发光）
        Color tint = additive ? new Color(3f, 2.2f, 1.2f, 1f) : Color.white;
        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", tint);
        else material.color = tint;
        return material;
    }

    ParticleSystem CreateSystem(string name, Material material, float gravity, bool stretch)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        var system = go.AddComponent<ParticleSystem>();
        system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = system.main;
        main.loop = false;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.gravityModifier = gravity;
        main.maxParticles = 400;
        var emission = system.emission;
        emission.enabled = false; // 只在命中时手动发射
        var shape = system.shape;
        shape.enabled = false;

        var renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        if (stretch)
        {
            renderer.renderMode = ParticleSystemRenderMode.Stretch; // 火花拉成细线
            renderer.velocityScale = 0.03f;
            renderer.lengthScale = 1f;
        }
        return system;
    }

    /// <summary>火花：亮黄色细线，朝 direction 方向的半球喷出去</summary>
    void EmitSparks(Vector3 point, Vector3 direction, int count, float speed)
    {
        if (!hitParticles || sparks == null) return;
        var p = new ParticleSystem.EmitParams();
        for (int i = 0; i < count; i++)
        {
            p.position = point;
            p.velocity = RandomCone(direction, 70f) * speed * Random.Range(0.4f, 1.2f);
            p.startLifetime = Random.Range(0.12f, 0.35f);
            p.startSize = Random.Range(0.025f, 0.05f);
            p.startColor = Color.Lerp(new Color(1f, 0.85f, 0.45f), new Color(1f, 0.5f, 0.15f), Random.value);
            sparks.Emit(p, 1);
        }
    }

    /// <summary>碎骨片：象牙白的小碎块，旋转着飞出去，掉到地上弹几下</summary>
    void EmitBoneChips(Vector3 point, Vector3 direction, int count, float speed)
    {
        if (!hitParticles || chips == null) return;
        var p = new ParticleSystem.EmitParams();
        for (int i = 0; i < count; i++)
        {
            p.position = point + Random.insideUnitSphere * 0.06f;
            p.velocity = RandomCone(direction, 65f) * speed * Random.Range(0.5f, 1.2f) + Vector3.up * Random.Range(0.5f, 1.5f);
            p.startLifetime = Random.Range(1.2f, 2.2f);
            p.startSize = Random.Range(0.025f, 0.06f);
            p.rotation = Random.Range(0f, 360f);
            p.angularVelocity = Random.Range(-720f, 720f);
            float shade = Random.Range(0.75f, 0.95f);
            p.startColor = new Color(shade, shade * 0.95f, shade * 0.82f, 1f);
            chips.Emit(p, 1);
        }
    }

    /// <summary>骨屑、尘土：小团，飘一下就散（骨头是米白色，其他是灰色）</summary>
    void EmitDust(Vector3 point, Vector3 direction, int count, float size, HitMaterial material = HitMaterial.Flesh)
    {
        if (!hitParticles || dust == null) return;
        var p = new ParticleSystem.EmitParams();
        for (int i = 0; i < count; i++)
        {
            p.position = point + Random.insideUnitSphere * 0.1f;
            p.velocity = RandomCone(direction, 80f) * Random.Range(0.8f, 2.5f) + Vector3.up * 0.3f;
            p.startLifetime = Random.Range(0.35f, 0.7f);
            p.startSize = size * Random.Range(0.25f, 0.5f);
            float g = material == HitMaterial.Bone ? Random.Range(0.75f, 0.9f) : Random.Range(0.55f, 0.8f);
            p.startColor = new Color(g, g * 0.95f, g * 0.85f, Random.Range(0.3f, 0.5f));
            dust.Emit(p, 1);
        }
    }

    /// <summary>血：暗红色小点，往下掉</summary>
    void EmitBlood(Vector3 point, Vector3 direction, int count)
    {
        if (!hitParticles || blood == null) return;
        var p = new ParticleSystem.EmitParams();
        for (int i = 0; i < count; i++)
        {
            p.position = point + Random.insideUnitSphere * 0.08f;
            p.velocity = RandomCone(direction, 60f) * Random.Range(1.5f, 3.5f) + Vector3.up * 1f;
            p.startLifetime = Random.Range(0.3f, 0.6f);
            p.startSize = Random.Range(0.05f, 0.12f);
            p.startColor = new Color(Random.Range(0.35f, 0.55f), 0.02f, 0.02f, 0.9f);
            blood.Emit(p, 1);
        }
    }

    static Vector3 RandomCone(Vector3 direction, float angle)
    {
        if (direction.sqrMagnitude < 0.0001f) direction = Vector3.up;
        Quaternion spread = Quaternion.Euler(Random.Range(-angle, angle), Random.Range(-angle, angle), 0f);
        return Quaternion.LookRotation(direction.normalized) * spread * Vector3.forward;
    }
}
