using System.Collections;
using UnityEngine;

/// <summary>
/// 骨冢守墓人（最终 Boss）身上的程序动画，挂在 Boss 根物体上（Tools → Soul-like → Setup Ossuary Warden 会自动挂好、连好）：
///   - 斗篷：几条破布随走动和转身往后飘，站着时也轻轻摆
///   - 背上骨堆里的头骨：慢慢转头盯着玩家，下巴一张一合
///   - 眼眶里的鬼火、胸腔里的火：一闪一闪；Boss 沉睡时暗下去，醒来点亮，第二阶段烧得更旺更红
///   - 骨堆里伸出来的手臂：慢慢蠕动，偶尔抽搐一下
/// 这些都不是骨骼动画，是每帧用代码转动物体，所以不影响 Animator。
/// </summary>
public class OssuaryWardenFX : MonoBehaviour
{
    [Header("斗篷（布条的原点在上边缘）")]
    public Transform[] capeStrips;
    [Tooltip("走动时布条往后飘的最大角度")]
    public float capeMaxAngle = 35f;
    [Tooltip("速度对飘起角度的影响")]
    public float capeSpeedFactor = 7f;
    [Tooltip("站着时轻轻摆动的角度")]
    public float capeIdleSway = 3f;
    [Tooltip("布条的弹性：越大越快回到位置")]
    public float capeStiffness = 30f;
    [Tooltip("布条的阻尼：越大晃得越少")]
    public float capeDamping = 6f;

    [Header("背上的头骨")]
    public Transform[] skulls;
    [Tooltip("每个头骨最多能转多少度去看玩家")]
    public float skullMaxTurn = 35f;
    public float skullTurnSpeed = 2.5f;

    [Header("下巴（背上的头骨 + 戴王冠的头）")]
    public Transform[] jaws;
    [Tooltip("下巴最多张开多少度")]
    public float jawOpenAngle = 22f;

    [Header("鬼火眼睛")]
    public Transform[] eyeFires;
    [Tooltip("戴王冠的头的眼睛里的灯")]
    public Light eyeLight;

    [Header("骨堆里伸出来的手臂")]
    public Transform[] arms;
    [Tooltip("平时蠕动的角度")]
    public float armWriggle = 6f;
    [Tooltip("抽搐的角度")]
    public float armTwitch = 18f;

    [Header("胸腔里的火")]
    public Light chestLight;
    public ParticleSystem chestFlames;
    public float chestLightIntensity = 4f;
    public Color fireColor = new Color(1f, 0.45f, 0.15f);
    public Color phase2FireColor = new Color(1f, 0.18f, 0.06f);

    [Header("火焰特效（Tools > Soul-like > Add Fire Effects 会自动填好，不填也能用）")]
    [Tooltip("胸口里的火焰特效：火越旺喷得越多，熄灭时停下")]
    public GameObject bodyFire;
    [Tooltip("点火、进第二阶段时，脚下“轰”地窜起的一圈地面火（预制体）")]
    public GameObject floorFirePrefab;
    [Tooltip("每一团地面火的大小（Boss 原本大小时）")]
    public float floorFireScale = 0.8f;
    [Tooltip("一圈有几团火（中间还有一团）")]
    public int floorFireCount = 7;
    [Tooltip("这一圈火的半径（米，Boss 原本大小时）")]
    public float floorFireRadius = 1.7f;
    [Tooltip("第二阶段火焰特效的颜色（乘在原来的颜色上）")]
    public Color phase2FireTint = new Color(1f, 0.5f, 0.4f);

    // ---------------------------------------------------------------- 内部状态
    struct Strip { public Quaternion rest; public float angle, velocity, phase; }
    struct Look { public Quaternion rest; public Vector3 faceInParent; public float seed; }
    struct Jaw { public Quaternion rest; public float sign, seed, open; }
    struct Arm { public Quaternion rest; public float seed, twitchTime, twitchAmount; public Vector3 twitchAxis; }

    Strip[] strips;
    Look[] looks;
    Jaw[] jawStates;
    Arm[] armStates;
    Vector3[] eyeScales;
    float eyeLightBase;

    EnemyAI ai;
    EnemyHealth health;
    BossFight fight;
    Transform player;
    Vector3 lastPosition;
    float lastYaw;
    float fire = 1f;          // 0 = 熄灭（沉睡、死亡），1 = 燃烧

    /// <summary>火完全熄灭（登场前骨头散在地上、拼的过程中）。Ignite 点燃</summary>
    public bool Smoldering { get; set; }

    /// <summary>“轰”地点燃：火先猛地窜高，再回到正常大小</summary>
    public void Ignite()
    {
        Smoldering = false;
        fire = 2f;
    }
    float flamesRate;
    ParticleSystem[] bodySystems;
    float[] bodyRates;
    ParticleSystem.MinMaxGradient[] bodyColors;
    AudioSource bodyAudio;
    float bodyAudioVolume;
    bool bodyTinted;

    void Awake()
    {
        ai = GetComponent<EnemyAI>();
        health = GetComponent<EnemyHealth>();
        fight = GetComponent<BossFight>();

        strips = new Strip[capeStrips != null ? capeStrips.Length : 0];
        for (int i = 0; i < strips.Length; i++)
            if (capeStrips[i] != null)
                strips[i] = new Strip { rest = capeStrips[i].localRotation, phase = i * 1.3f };

        looks = new Look[skulls != null ? skulls.Length : 0];
        for (int i = 0; i < looks.Length; i++)
        {
            var skull = skulls[i];
            if (skull == null || skull.parent == null) continue;
            looks[i] = new Look
            {
                rest = skull.localRotation,
                faceInParent = skull.parent.InverseTransformDirection(FaceDirection(skull)),
                seed = Random.value * 100f,
            };
        }

        jawStates = new Jaw[jaws != null ? jaws.Length : 0];
        for (int i = 0; i < jawStates.Length; i++)
            if (jaws[i] != null)
                jawStates[i] = new Jaw { rest = jaws[i].localRotation, sign = OpenSign(jaws[i]), seed = Random.value * 100f };

        armStates = new Arm[arms != null ? arms.Length : 0];
        for (int i = 0; i < armStates.Length; i++)
            if (arms[i] != null)
                armStates[i] = new Arm { rest = arms[i].localRotation, seed = Random.value * 100f, twitchTime = Random.Range(1f, 4f) };

        eyeScales = new Vector3[eyeFires != null ? eyeFires.Length : 0];
        for (int i = 0; i < eyeScales.Length; i++)
            if (eyeFires[i] != null) eyeScales[i] = eyeFires[i].localScale;
        if (eyeLight != null) eyeLightBase = eyeLight.intensity;
        if (chestFlames != null) flamesRate = chestFlames.emission.rateOverTimeMultiplier;
        if (bodyFire != null)
        {
            bodySystems = bodyFire.GetComponentsInChildren<ParticleSystem>(true);
            bodyRates = new float[bodySystems.Length];
            bodyColors = new ParticleSystem.MinMaxGradient[bodySystems.Length];
            for (int i = 0; i < bodySystems.Length; i++)
            {
                bodyRates[i] = bodySystems[i].emission.rateOverTimeMultiplier;
                bodyColors[i] = bodySystems[i].main.startColor;
            }
            bodyAudio = bodyFire.GetComponentInChildren<AudioSource>(true);
            if (bodyAudio != null) bodyAudioVolume = bodyAudio.volume;
        }

        lastPosition = transform.position;
        lastYaw = transform.eulerAngles.y;
    }

    /// <summary>头骨脸朝的方向：从头骨原点指向两个眼眶中间</summary>
    static Vector3 FaceDirection(Transform skull)
    {
        Vector3 sum = Vector3.zero;
        int count = 0;
        foreach (Transform child in skull)
            if (child.name.StartsWith("Eye")) { sum += child.position; count++; }
        if (count == 0) return skull.forward;
        Vector3 dir = sum / count - skull.position;
        return dir.sqrMagnitude > 1e-8f ? dir.normalized : skull.forward;
    }

    /// <summary>下巴绕本地 X 轴转：试转一下，看下巴是不是离头骨更远了（张开），决定正负方向</summary>
    static float OpenSign(Transform jaw)
    {
        var jawMesh = jaw.GetComponent<MeshFilter>();
        var skullMesh = jaw.parent != null ? jaw.parent.GetComponent<MeshFilter>() : null;
        if (jawMesh == null || jawMesh.sharedMesh == null || skullMesh == null || skullMesh.sharedMesh == null) return 1f;
        Vector3 skullCenter = jaw.parent.TransformPoint(skullMesh.sharedMesh.bounds.center);
        Vector3 jawCenter = Vector3.Scale(jaw.localScale, jawMesh.sharedMesh.bounds.center);
        Vector3 Where(float angle) =>
            jaw.parent.TransformPoint(jaw.localPosition + jaw.localRotation * Quaternion.AngleAxis(angle, Vector3.right) * jawCenter);
        return Vector3.Distance(Where(15f), skullCenter) >= Vector3.Distance(Where(-15f), skullCenter) ? 1f : -1f;
    }

    void OnEnable()
    {
        if (health != null) { health.Died += OnDied; health.Respawned += OnRespawned; }
    }

    void OnDisable()
    {
        if (health != null) { health.Died -= OnDied; health.Respawned -= OnRespawned; }
    }

    void OnDied()
    {
        if (chestFlames != null) chestFlames.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        if (bodySystems != null) foreach (var system in bodySystems) system.Stop(false, ParticleSystemStopBehavior.StopEmitting);
    }

    void OnRespawned()
    {
        if (chestFlames != null) chestFlames.Play(true);
        if (bodySystems != null) foreach (var system in bodySystems) system.Play(false);
    }

    /// <summary>脚下“轰”地窜起一圈地面火，duration 秒后熄灭（没设置地面火特效就什么都不做）</summary>
    public void FloorFireBurst(Vector3 center, float duration)
    {
        if (floorFirePrefab == null) return;
        float scale = Mathf.Max(0.1f, transform.lossyScale.y * 0.5f);
        Color tint = fight != null && fight.InPhase2 ? FireVfx.DefaultTint * phase2FireTint : FireVfx.DefaultTint;
        int count = Mathf.Max(0, floorFireCount);
        float turn = Random.value * 360f;
        for (int i = 0; i <= count; i++)
        {
            Vector3 position = center;
            if (i > 0)
            {
                float angle = (turn + i * 360f / count) * Mathf.Deg2Rad;
                position += new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * floorFireRadius * scale;
            }
            var burst = Instantiate(floorFirePrefab, position, Quaternion.Euler(0f, Random.value * 360f, 0f));
            burst.transform.localScale = Vector3.one * floorFireScale * scale * (i == 0 ? 1.3f : Random.Range(0.8f, 1.1f));
            FireVfx.Prepare(burst, tint, i == 0); // 只有中间那团带粒子灯光，省性能
            if (i > 1) foreach (var sound in burst.GetComponentsInChildren<AudioSource>()) sound.enabled = false; // 声音两团就够了
            Destroy(burst, duration + 3f); // 保险：脚本被关掉时也会删掉
            StartCoroutine(EndFloorFire(burst, duration * Random.Range(0.85f, 1.1f)));
        }
    }

    IEnumerator EndFloorFire(GameObject burst, float duration)
    {
        yield return new WaitForSeconds(duration);
        if (burst == null) yield break;
        foreach (var system in burst.GetComponentsInChildren<ParticleSystem>())
            system.Stop(false, ParticleSystemStopBehavior.StopEmitting);
        var sound = burst.GetComponentInChildren<AudioSource>();
        float start = sound != null ? sound.volume : 0f;
        for (float t = 0f; t < 1.5f && burst != null; t += Time.deltaTime)
        {
            if (sound != null) sound.volume = start * (1f - t / 1.5f);
            yield return null;
        }
    }

    void LateUpdate()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        if (player == null)
        {
            var stats = FindAnyObjectByType<PlayerStats>();
            if (stats != null) player = stats.transform;
        }

        // 火的强弱：沉睡、死了 → 熄灭；醒着 → 燃烧
        bool burning = !Smoldering && (health == null || (health.IsAlive && (ai == null || !ai.Dormant)));
        fire = Mathf.MoveTowards(fire, burning ? 1f : Smoldering ? 0f : 0.08f, dt * (burning ? 1.5f : Smoldering ? 3f : 0.6f));
        bool phase2 = fight != null && fight.InPhase2;

        UpdateCape(dt);
        UpdateSkulls(dt);
        UpdateJaws(dt, phase2);
        UpdateArms(dt);
        UpdateFire(phase2);
    }

    // ---------------------------------------------------------------- 斗篷
    void UpdateCape(float dt)
    {
        // Boss 往前走 → 布条往后飘；转身 → 往反方向甩
        Vector3 velocity = (transform.position - lastPosition) / dt;
        lastPosition = transform.position;
        float forwardSpeed = Vector3.Dot(velocity, transform.forward) / Mathf.Max(0.1f, transform.lossyScale.y);
        float yaw = transform.eulerAngles.y;
        float yawSpeed = Mathf.DeltaAngle(lastYaw, yaw) / dt;
        lastYaw = yaw;

        Vector3 right = transform.right;
        for (int i = 0; i < strips.Length; i++)
        {
            var strip = capeStrips[i];
            if (strip == null || strip.parent == null) continue;
            float side = strips.Length > 1 ? (i / (strips.Length - 1f)) * 2f - 1f : 0f; // 左边的布条 -1，右边 +1
            float target = Mathf.Clamp(forwardSpeed * capeSpeedFactor, -capeMaxAngle * 0.3f, capeMaxAngle)
                           + Mathf.Abs(yawSpeed) * 0.04f
                           + Mathf.Sin(Time.time * 1.3f + strips[i].phase) * capeIdleSway
                           + (Mathf.PerlinNoise(Time.time * 0.8f, strips[i].phase) - 0.5f) * capeIdleSway * 2f;
            // 弹簧：布条有一点延迟、会晃
            float accel = (target - strips[i].angle) * capeStiffness - strips[i].velocity * capeDamping;
            strips[i].velocity += accel * dt;
            strips[i].angle += strips[i].velocity * dt;
            float twist = -yawSpeed * 0.02f * side;
            Quaternion restWorld = strip.parent.rotation * strips[i].rest;
            strip.rotation = Quaternion.AngleAxis(strips[i].angle, right) * Quaternion.AngleAxis(twist, transform.forward) * restWorld;
        }
    }

    // ---------------------------------------------------------------- 头骨看玩家
    void UpdateSkulls(float dt)
    {
        float k = 1f - Mathf.Exp(-skullTurnSpeed * dt);
        for (int i = 0; i < looks.Length; i++)
        {
            var skull = skulls[i];
            if (skull == null || skull.parent == null) continue;
            Quaternion restWorld = skull.parent.rotation * looks[i].rest;
            Vector3 face = skull.parent.TransformDirection(looks[i].faceInParent);

            Quaternion turn = Quaternion.identity;
            if (player != null && fire > 0.5f)
            {
                Vector3 toPlayer = player.position + Vector3.up * 1.2f - skull.position;
                Quaternion full = Quaternion.FromToRotation(face, toPlayer);
                full.ToAngleAxis(out float angle, out Vector3 axis);
                if (angle > 180f) angle -= 360f;
                turn = Quaternion.AngleAxis(Mathf.Clamp(angle, -skullMaxTurn, skullMaxTurn), axis);
            }
            // 每个头骨自己再轻轻晃一晃，看起来不是整齐划一的机器
            float s = looks[i].seed, t = Time.time * 0.5f;
            Quaternion wobble = Quaternion.Euler((Mathf.PerlinNoise(t, s) - 0.5f) * 10f,
                                                 (Mathf.PerlinNoise(s, t) - 0.5f) * 14f, 0f);
            skull.rotation = Quaternion.Slerp(skull.rotation, turn * restWorld * wobble, k);
        }
    }

    // ---------------------------------------------------------------- 下巴
    void UpdateJaws(float dt, bool phase2)
    {
        for (int i = 0; i < jawStates.Length; i++)
        {
            var jaw = jaws[i];
            if (jaw == null) continue;
            float s = jawStates[i].seed, t = Time.time;
            // 慢慢张开、合上；偶尔上下牙咔哒咔哒打几下
            float open = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.35f, 0.8f, Mathf.PerlinNoise(t * (phase2 ? 0.9f : 0.45f), s)));
            float chatter = Mathf.PerlinNoise(s, t * 0.3f) > 0.68f ? Mathf.Abs(Mathf.Sin(t * 22f + s)) * 0.35f : 0f;
            float target = Mathf.Clamp01(open + chatter) * fire;
            jawStates[i].open = Mathf.MoveTowards(jawStates[i].open, target, dt * 4f);
            jaw.localRotation = jawStates[i].rest
                                * Quaternion.AngleAxis(jawStates[i].sign * jawOpenAngle * jawStates[i].open, Vector3.right);
        }
    }

    // ---------------------------------------------------------------- 手臂
    void UpdateArms(float dt)
    {
        for (int i = 0; i < armStates.Length; i++)
        {
            var arm = arms[i];
            if (arm == null) continue;
            ref Arm a = ref armStates[i];
            float t = Time.time * 0.4f;
            Quaternion wriggle = Quaternion.Euler((Mathf.PerlinNoise(t, a.seed) - 0.5f) * 2f * armWriggle,
                                                  (Mathf.PerlinNoise(a.seed, t) - 0.5f) * 2f * armWriggle,
                                                  (Mathf.PerlinNoise(t + 7f, a.seed) - 0.5f) * 2f * armWriggle);
            // 抽搐：隔几秒猛地一动，然后慢慢恢复
            a.twitchTime -= dt;
            if (a.twitchTime <= 0f && fire > 0.5f)
            {
                a.twitchTime = Random.Range(1.5f, 5f);
                a.twitchAmount = 1f;
                a.twitchAxis = Random.onUnitSphere;
            }
            a.twitchAmount = Mathf.MoveTowards(a.twitchAmount, 0f, dt * 2.5f);
            float jerk = armTwitch * a.twitchAmount * a.twitchAmount;
            arm.localRotation = a.rest * wriggle * Quaternion.AngleAxis(jerk, a.twitchAxis);
        }
    }

    // ---------------------------------------------------------------- 火
    void UpdateFire(bool phase2)
    {
        float t = Time.time;
        float flicker = 0.75f + 0.5f * Mathf.PerlinNoise(t * 7f, 0.3f) + 0.15f * Mathf.Sin(t * 23f);
        Color color = phase2 ? phase2FireColor : fireColor;
        float strength = fire * (phase2 ? 1.6f : 1f);

        if (chestLight != null)
        {
            chestLight.color = color;
            chestLight.intensity = chestLightIntensity * flicker * strength;
            chestLight.enabled = chestLight.intensity > 0.05f;
        }
        if (chestFlames != null)
        {
            var emission = chestFlames.emission;
            emission.rateOverTimeMultiplier = flamesRate * strength;
            var main = chestFlames.main;
            main.startColor = color;
        }
        if (bodySystems != null)
        {
            for (int i = 0; i < bodySystems.Length; i++)
            {
                var emission = bodySystems[i].emission;
                emission.rateOverTimeMultiplier = bodyRates[i] * strength;
                if (bodyTinted != phase2)
                {
                    var main = bodySystems[i].main;
                    main.startColor = phase2 ? FireVfx.Tint(bodyColors[i], phase2FireTint) : bodyColors[i];
                }
            }
            bodyTinted = phase2;
            if (bodyAudio != null) bodyAudio.volume = bodyAudioVolume * Mathf.Clamp01(strength);
        }
        if (eyeLight != null)
        {
            eyeLight.color = color;
            eyeLight.intensity = eyeLightBase * flicker * strength;
        }
        for (int i = 0; i < eyeScales.Length; i++)
        {
            var eye = eyeFires[i];
            if (eye == null) continue;
            float f = 0.8f + 0.4f * Mathf.PerlinNoise(t * 9f, i * 3.7f);
            eye.localScale = eyeScales[i] * (f * Mathf.Lerp(0.25f, 1f, fire) * (phase2 ? 1.25f : 1f));
        }
    }
}
