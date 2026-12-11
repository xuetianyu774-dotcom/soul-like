using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Boss 登场演出（骨冢守墓人）：
///   平时 Boss 的骨头（骨盆、腿骨、胸腔、头骨、王冠、斧子、斗篷、背上的骨堆……）散在地上，就是一堆骨头。
///   玩家走进 Boss 房：地上冒出黑烟打转 → 骨头一块块抖动、被黑烟卷起来，绕着圈飞回身上拼好 →
///   胸腔和眼眶里的火“轰”地燃起来 → 怒吼，开战。
///   重新挑战时演出会快一点。演出期间玩家不能动，镜头对着 Boss。
///
/// 不用手动加：BossFight 的 Assemble Intro 勾着、Boss 身上有 OssuaryWardenFX 时，开始游戏会自动加上。
/// 想调参数：自己在 Boss 身上 Add Component → Boss Intro。
/// 骨头只是“看起来”散在地上（每帧把模型的零件摆到地上），Boss 本身还站在原地，所以不影响 AI 和动画。
/// </summary>
[DefaultExecutionOrder(200)] // 在 OssuaryWardenFX（斗篷、头骨）之后摆零件
[RequireComponent(typeof(BossFight))]
public class BossIntro : MonoBehaviour
{
    [Header("地上的骨堆")]
    [Tooltip("骨头散开的半径（米，按 Boss 的大小缩放）")]
    public float pileRadius = 2.2f;
    [Tooltip("随机种子：每次骨堆摆得一样")]
    public int seed = 7;

    [Header("拼起来的节奏（秒）")]
    [Tooltip("黑烟先冒多久，骨头才开始飞")]
    public float smokeRiseTime = 1.2f;
    [Tooltip("从第一块骨头起飞到最后一块起飞，总共多久")]
    public float gatherTime = 2.4f;
    [Tooltip("每块骨头飞回身上要多久")]
    public float flightTime = 0.8f;
    [Tooltip("骨头飞的时候往上拱多高（米）")]
    public float arcHeight = 1.2f;
    [Tooltip("骨头绕着 Boss 转多少度飞回去（黑烟卷着走的感觉）")]
    public float swirlAngle = 150f;
    [Tooltip("拼好后过多久点火")]
    public float igniteDelay = 0.35f;
    [Tooltip("重新挑战（死了再来）时演出加快几倍")]
    public float retrySpeed = 1.7f;

    [Header("镜头")]
    public float cameraDistance = 7f;
    public float cameraHeight = 1.2f;
    [Tooltip("镜头往侧面偏多少（米）")]
    public float cameraSide = 2.5f;
    [Tooltip("演出过程中镜头慢慢推近多少（米）")]
    public float cameraPushIn = 2f;

    [Header("黑烟、火星")]
    public Color smokeColor = new Color(0.03f, 0.025f, 0.035f, 0.8f);
    [ColorUsage(false, true)] public Color emberColor = new Color(2.5f, 1.1f, 0.3f, 1f);

    /// <summary>正在播放登场演出</summary>
    public bool Playing { get; private set; }

    class Piece
    {
        public Transform transform;
        public Vector3 restPosition;      // 本地位置、角度（每帧先摆回原位，再让动画、斗篷脚本算出该在哪）
        public Quaternion restRotation;
        public Bounds meshBounds;
        public float size;
        public Vector3 pilePosition;      // 散在地上的位置、角度
        public Quaternion pileRotation;
        public float launch;              // 什么时候起飞（演出时间）
        public float spinAxisSeed, seed;
        public float sizeRank;            // 0 = 最小的骨头，1 = 最大的（决定声音高低、轻重）
        public bool arrived;
        public Vector3 fallFrom;          // 死亡散架：从哪里开始掉、往上弹多快、掉多久
        public Quaternion fallFromRotation;
        public float fallUp, fallTime, fallDelay;
    }

    enum Mode { Normal, Scattered, Assembling, Collapsing }

    readonly List<Piece> pieces = new List<Piece>();
    Mode mode = Mode.Normal;
    float clock, speed = 1f, totalTime;
    bool launchAssigned;
    float nextClack;
    float nextRattle;
    AudioSource bedSource; // 拼骨头时垫底的长声音用自己的声道（不和短音效抢）
    bool cameraActive;
    ThirdPersonCamera cameraRig;
    Transform player;
    EnemyAI ai;
    EnemyAnimator enemyAnimator;
    OssuaryWardenFX fx;
    ParticleSystem smoke, embers;
    Vector3 home;

    float Scale => Mathf.Max(0.1f, transform.lossyScale.y * 0.5f); // 1 = Boss 原本的大小（2 倍大的骷髅）

    void Awake()
    {
        ai = GetComponent<EnemyAI>();
        enemyAnimator = GetComponent<EnemyAnimator>();
        fx = GetComponent<OssuaryWardenFX>();
        CollectPieces();
        CreateParticles();
    }

    void OnDisable()
    {
        if (cameraActive) EndCamera();
        RestorePieces();
        mode = Mode.Normal;
        Playing = false;
    }

    // ---------- 零件 ----------

    /// <summary>模型上每个“最外层”的网格就是一块骨头（子物体跟着父物体走，比如头骨上的下巴、眼睛里的鬼火）</summary>
    void CollectPieces()
    {
        Transform root = enemyAnimator != null && enemyAnimator.animator != null ? enemyAnimator.animator.transform : transform;
        foreach (var r in root.GetComponentsInChildren<MeshRenderer>())
        {
            var filter = r.GetComponent<MeshFilter>();
            if (filter == null || filter.sharedMesh == null) continue;
            bool nested = false;
            for (var p = r.transform.parent; p != null && p != root; p = p.parent)
                if (p.GetComponent<MeshRenderer>() != null) { nested = true; break; }
            if (nested) continue;
            Vector3 size = Vector3.Scale(filter.sharedMesh.bounds.size, r.transform.lossyScale);
            pieces.Add(new Piece
            {
                transform = r.transform,
                restPosition = r.transform.localPosition,
                restRotation = r.transform.localRotation,
                meshBounds = filter.sharedMesh.bounds,
                size = size.x * size.y * size.z,
                spinAxisSeed = Random.value * 100f,
                seed = Random.value * 100f,
            });
        }
    }

    void RestorePieces()
    {
        foreach (var p in pieces)
            if (p.transform != null) p.transform.SetLocalPositionAndRotation(p.restPosition, p.restRotation);
    }

    /// <summary>骨头散在地上（开始游戏、玩家死后 Boss 重置时由 BossFight 调用）</summary>
    public void Scatter()
    {
        StopAllCoroutines();
        if (cameraActive) EndCamera();
        Playing = false;
        home = transform.position;
        RestorePieces();
        if (fx != null) fx.Smoldering = true;
        smoke.Clear(); embers.Clear();
        ComputePile(seed);
        mode = Mode.Scattered;
    }

    /// <summary>算出每块骨头散在地上的位置、角度（围着 home 散开）</summary>
    void ComputePile(int pileSeed)
    {
        var oldState = Random.state;
        Random.InitState(pileSeed);
        float scale = Scale;
        // 大块的（胸腔、骨盆、骨堆）靠中间，小块的散得远一点
        var bySize = new List<Piece>(pieces);
        bySize.Sort((a, b) => b.size.CompareTo(a.size));
        for (int i = 0; i < bySize.Count; i++)
        {
            var p = bySize[i];
            float rank = bySize.Count > 1 ? i / (bySize.Count - 1f) : 0f;
            p.sizeRank = 1f - rank;
            float radius = pileRadius * scale * Mathf.Lerp(0.15f, 1f, rank) * Mathf.Sqrt(Random.Range(0.3f, 1f));
            float angle = Random.Range(0f, Mathf.PI * 2f);
            Vector3 spot = home + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius;
            float ground = GroundHeight(spot);

            // 躺倒：最长的那根轴放平，朝一个随机方向，再随机滚一下
            Vector3 s = p.meshBounds.size;
            Vector3 longAxis = s.x >= s.y && s.x >= s.z ? Vector3.right : s.y >= s.z ? Vector3.up : Vector3.forward;
            Vector3 along = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Vector3.forward;
            Quaternion lying = Quaternion.FromToRotation(p.transform.rotation * longAxis, along) * p.transform.rotation;
            lying = Quaternion.AngleAxis(Random.Range(0f, 360f), along) * lying;

            // 贴着地面：算出最低点，往上挪到地面（稍微陷进去一点点）
            float lowest = float.MaxValue;
            Vector3 lossy = p.transform.lossyScale;
            for (int c = 0; c < 8; c++)
            {
                Vector3 corner = p.meshBounds.center + Vector3.Scale(p.meshBounds.extents,
                    new Vector3((c & 1) == 0 ? -1 : 1, (c & 2) == 0 ? -1 : 1, (c & 4) == 0 ? -1 : 1));
                lowest = Mathf.Min(lowest, (lying * Vector3.Scale(lossy, corner)).y);
            }
            p.pilePosition = new Vector3(spot.x, ground - lowest - 0.02f * scale, spot.z);
            p.pileRotation = lying;
            p.arrived = false;
        }
        Random.state = oldState;
    }

    float GroundHeight(Vector3 spot)
    {
        float best = home.y;
        float bestDistance = float.MaxValue;
        foreach (var hit in Physics.RaycastAll(spot + Vector3.up * 3f, Vector3.down, 8f, ~0, QueryTriggerInteraction.Ignore))
        {
            if (hit.collider is CharacterController) continue;
            if (hit.distance < bestDistance) { bestDistance = hit.distance; best = hit.point.y; }
        }
        return best;
    }

    // ---------- 演出 ----------

    /// <summary>
    /// 黑烟把骨头拼起来，再点火。拼好、点完火后结束（怒吼由 BossFight 安排）。镜头一直对着 Boss，直到调用 EndCamera。
    /// </summary>
    public IEnumerator Assemble(float playSpeed)
    {
        if (mode != Mode.Scattered) Scatter();
        Playing = true;
        speed = Mathf.Max(0.1f, playSpeed);
        clock = 0f;
        launchAssigned = false;
        totalTime = smokeRiseTime + gatherTime + flightTime;

        var stats = FindAnyObjectByType<PlayerStats>();
        player = stats != null ? stats.transform : null;
        // 面朝玩家拼起来（拼好就对着玩家吼）
        if (player != null)
        {
            Vector3 to = player.position - transform.position; to.y = 0f;
            if (to.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(to);
        }
        ai.StandStill(999f); // 直接站着（不播爬起来的动作），先不动
        if (enemyAnimator != null) enemyAnimator.SnapToLocomotion();
        mode = Mode.Assembling;
        cameraRig = FindAnyObjectByType<ThirdPersonCamera>();
        cameraActive = cameraRig != null;

        GameFeel.Play(Sfx.Shockwave, home, 0.6f, 0.45f); // 低沉的轰隆声
        // 整个拼骨头过程垫在底下的阴森声音（低嗡鸣 + 黑烟低语 + 骨头摩擦 + 结尾往上涨）；重来时演出变快，声音只稍微加快一点，免得变尖
        if (bedSource == null)
        {
            bedSource = gameObject.AddComponent<AudioSource>();
            bedSource.playOnAwake = false;
            bedSource.rolloffMode = AudioRolloffMode.Linear;
            bedSource.minDistance = 8f;
            bedSource.maxDistance = 60f;
        }
        GameFeel.PlayOn(bedSource, Sfx.BoneGather, speed > 1f ? 0.4f : 0.5f, Mathf.Min(speed, 1.15f));
        GameFeel.Shake(0.15f);

        while (!AllArrived() || clock < totalTime) yield return null;
        RestorePieces();
        mode = Mode.Normal;

        yield return new WaitForSeconds(igniteDelay / speed);
        Ignite();
        yield return new WaitForSeconds(0.35f / speed);
        Playing = false;
    }

    bool AllArrived()
    {
        foreach (var p in pieces) if (!p.arrived) return false;
        return true;
    }

    void Ignite()
    {
        if (fx != null) fx.Ignite();
        if (fx != null) fx.FloorFireBurst(home, 2.2f / speed); // 脚下一圈火“轰”地窜起来
        float scale = Scale;
        Vector3 chest = home + Vector3.up * 2.4f * scale;
        GameFeel.Play(Sfx.BonfireLit, chest, 1f, 0.7f);
        GameFeel.Play(Sfx.Shockwave, home, 0.8f, 0.8f);
        GameFeel.ShockwaveRing(home, 3f * scale);
        GameFeel.Shake(0.45f);
        // 黑烟被火冲散，火星往上飘
        for (int i = 0; i < 50; i++)
        {
            Vector3 dir = Random.onUnitSphere; dir.y = Mathf.Abs(dir.y) * 0.4f;
            EmitSmoke(chest + Random.insideUnitSphere * 0.8f * scale, dir.normalized * Random.Range(2f, 5f) * scale, Random.Range(0.8f, 1.6f) * scale, Random.Range(0.8f, 1.4f));
        }
        for (int i = 0; i < 70; i++)
            EmitEmber(chest + Random.insideUnitSphere * 0.6f * scale, (Random.onUnitSphere + Vector3.up * 1.2f) * Random.Range(1.5f, 4.5f) * scale);
    }

    /// <summary>镜头回到玩家身后，对着 Boss</summary>
    public void EndCamera()
    {
        cameraActive = false;
        if (cameraRig == null) return;
        Vector3 look = player != null ? transform.position - player.position : transform.forward;
        cameraRig.EndCinematic(look);
    }

    /// <summary>演出被打断（比如玩家死了）：骨头马上回到身上，镜头还给玩家</summary>
    // ---------- 死亡：散架 ----------

    [Header("死亡散架")]
    [Tooltip("死后过多久开始散架（让倒下的动作先播一点）")]
    public float collapseDelay = 0.45f;
    [Tooltip("骨头往下掉的重力（越大掉得越快）")]
    public float collapseGravity = 16f;

    /// <summary>Boss 死了：火熄灭、黑烟散去，骨头一块块掉下来散在地上，之后一直躺着</summary>
    public void Collapse()
    {
        StopAllCoroutines();
        if (cameraActive) EndCamera();
        if (mode == Mode.Assembling) { RestorePieces(); mode = Mode.Normal; }
        Playing = false;
        StartCoroutine(CollapseRoutine());
    }

    IEnumerator CollapseRoutine()
    {
        yield return new WaitForSeconds(collapseDelay);
        if (fx != null) fx.Smoldering = true;
        float scale = Scale;
        home = transform.position;

        // 从倒下动作的当前姿势开始掉
        foreach (var p in pieces)
        {
            p.fallFrom = p.transform.position;
            p.fallFromRotation = p.transform.rotation;
        }
        ComputePile(Random.Range(0, 100000));
        float gravity = collapseGravity * scale;
        foreach (var p in pieces)
        {
            p.fallUp = Random.Range(0.3f, 2f) * scale; // 先往上弹一点（被黑烟冲散）
            float drop = Mathf.Max(0f, p.fallFrom.y - p.pilePosition.y);
            p.fallTime = Mathf.Max(0.2f, (p.fallUp + Mathf.Sqrt(p.fallUp * p.fallUp + 2f * gravity * drop)) / gravity);
            p.fallDelay = Random.Range(0f, 0.3f);
            p.arrived = false;
        }
        clock = 0f;
        mode = Mode.Collapsing;

        // 魂从胸口散出去：一大团黑烟往上冲，火星飘散
        Vector3 chest = home + Vector3.up * 1.6f * scale;
        GameFeel.BonesCollapse(home, scale);
        GameFeel.Play(Sfx.Shockwave, home, 0.5f, 0.5f);
        for (int i = 0; i < 60; i++)
        {
            Vector3 dir = Random.onUnitSphere; dir.y = Mathf.Abs(dir.y) + 0.6f;
            EmitSmoke(chest + Random.insideUnitSphere * 0.7f * scale, dir.normalized * Random.Range(1f, 3.5f) * scale,
                Random.Range(0.8f, 1.6f) * scale, Random.Range(1.2f, 2.2f));
        }
        for (int i = 0; i < 50; i++)
            EmitEmber(chest + Random.insideUnitSphere * 0.6f * scale, (Random.onUnitSphere + Vector3.up * 1.5f) * Random.Range(1f, 3f) * scale);
    }

    void UpdateCollapse(float dt)
    {
        clock += dt;
        float scale = Scale;
        float gravity = collapseGravity * scale;
        bool allDown = true;
        foreach (var p in pieces)
        {
            float t = clock - p.fallDelay;
            if (t < 0f)
            {
                p.transform.SetPositionAndRotation(p.fallFrom, p.fallFromRotation);
                allDown = false;
            }
            else if (t < p.fallTime)
            {
                float e = t / p.fallTime;
                Vector3 position = Vector3.Lerp(p.fallFrom, p.pilePosition, e);
                position.y = Mathf.Max(p.pilePosition.y, p.fallFrom.y + p.fallUp * t - 0.5f * gravity * t * t);
                Vector3 spinAxis = new Vector3(Mathf.Sin(p.spinAxisSeed), Mathf.Cos(p.spinAxisSeed * 1.3f), Mathf.Sin(p.spinAxisSeed * 0.7f)).normalized;
                Quaternion rotation = Quaternion.AngleAxis(200f * (1f - e), spinAxis) * Quaternion.Slerp(p.fallFromRotation, p.pileRotation, e);
                p.transform.SetPositionAndRotation(position, rotation);
                allDown = false;
            }
            else
            {
                p.transform.SetPositionAndRotation(p.pilePosition, p.pileRotation);
                if (!p.arrived)
                {
                    // 落地：咔啦一声，扬起一点灰
                    p.arrived = true;
                    if (Time.time >= nextClack || p.sizeRank > 0.85f)
                    {
                        nextClack = Time.time + 0.05f;
                        GameFeel.Play(Sfx.BoneClatter, p.pilePosition, Mathf.Lerp(0.3f, 0.65f, p.sizeRank),
                            Mathf.Lerp(1.15f, 0.8f, p.sizeRank) * Random.Range(0.95f, 1.05f));
                    }
                    for (int i = 0; i < 2; i++)
                        EmitSmoke(p.pilePosition + Random.insideUnitSphere * 0.2f * scale, (Random.insideUnitSphere + Vector3.up) * 0.5f * scale,
                            Random.Range(0.3f, 0.6f) * scale, Random.Range(0.5f, 0.9f));
                }
            }
        }
        if (allDown) mode = Mode.Scattered;
    }

    public void Abort()
    {
        StopAllCoroutines();
        if (cameraActive) EndCamera();
        if (mode == Mode.Assembling) { RestorePieces(); mode = Mode.Normal; }
        Playing = false;
    }

    // ---------- 每帧 ----------

    void Update()
    {
        // 先把零件摆回原位：动画、斗篷脚本照常算它们该在哪，LateUpdate 再挪到地上 / 半空
        if (mode != Mode.Normal) RestorePieces();
    }

    void LateUpdate()
    {
        float dt = Time.deltaTime;
        if (mode == Mode.Scattered)
        {
            foreach (var p in pieces) p.transform.SetPositionAndRotation(p.pilePosition, p.pileRotation);
        }
        else if (mode == Mode.Assembling)
        {
            clock += dt * speed;
            UpdateAssembly(dt);
        }
        else if (mode == Mode.Collapsing) UpdateCollapse(dt);
        if (cameraActive && cameraRig != null) UpdateCamera();
    }

    void AssignLaunchTimes()
    {
        // 从下往上拼：脚、腿、骨盆、脊椎、胸腔、手臂、头骨……最后是王冠、背上的骨堆
        var order = new List<Piece>(pieces);
        order.Sort((a, b) => a.transform.position.y.CompareTo(b.transform.position.y));
        var oldState = Random.state;
        Random.InitState(seed + 1);
        for (int i = 0; i < order.Count; i++)
        {
            float f = order.Count > 1 ? i / (order.Count - 1f) : 0f;
            order[i].launch = smokeRiseTime + gatherTime * f + Random.Range(-0.08f, 0.08f);
        }
        Random.state = oldState;
        launchAssigned = true;
    }

    void UpdateAssembly(float dt)
    {
        if (!launchAssigned) AssignLaunchTimes();
        float scale = Scale;
        float t = clock;

        foreach (var p in pieces)
        {
            Vector3 targetPosition = p.transform.position;   // 动画算出来的位置（拼好后该在的地方）
            Quaternion targetRotation = p.transform.rotation;

            if (t < p.launch)
            {
                // 还在地上：快起飞时抖起来、被烟托起来一点
                float shake = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(p.launch - 1.2f, p.launch, t));
                float lift = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(p.launch - 0.45f, p.launch, t));
                float n = Time.time * 30f + p.seed;
                Vector3 jitter = new Vector3(Mathf.PerlinNoise(n, 0f) - 0.5f, Mathf.PerlinNoise(0f, n) - 0.5f, Mathf.PerlinNoise(n, n) - 0.5f);
                Vector3 position = p.pilePosition + jitter * 0.08f * scale * shake + Vector3.up * 0.3f * scale * lift;
                Quaternion rotation = Quaternion.Euler(jitter * 14f * shake) * p.pileRotation;
                p.transform.SetPositionAndRotation(position, rotation);
                if (lift > 0.05f && Random.value < 0.5f) EmitTrail(position, scale);
                // 在地上抖：骨头互相碰得“咯咯”轻响
                if (shake > 0.3f && Time.time >= nextRattle)
                {
                    nextRattle = Time.time + Random.Range(0.05f, 0.13f);
                    GameFeel.Play(Sfx.BoneClick, position, Random.Range(0.08f, 0.16f) * shake, Random.Range(0.95f, 1.25f));
                }
            }
            else if (t < p.launch + flightTime)
            {
                // 飞回去：绕着 Boss 转着圈收拢（黑烟卷着走），中间往上拱一下，边飞边转
                float e = Mathf.SmoothStep(0f, 1f, (t - p.launch) / flightTime);
                Vector3 from = p.pilePosition + Vector3.up * 0.3f * scale;
                Vector3 offset = Quaternion.AngleAxis(swirlAngle * e, Vector3.up) * (from - targetPosition) * (1f - e);
                Vector3 position = targetPosition + offset + Vector3.up * arcHeight * scale * Mathf.Sin(e * Mathf.PI);
                Vector3 spinAxis = new Vector3(Mathf.Sin(p.spinAxisSeed), Mathf.Cos(p.spinAxisSeed * 1.3f), Mathf.Sin(p.spinAxisSeed * 0.7f)).normalized;
                Quaternion rotation = Quaternion.AngleAxis(240f * (1f - e), spinAxis) * Quaternion.Slerp(p.pileRotation, targetRotation, e);
                p.transform.SetPositionAndRotation(position, rotation);
                EmitTrail(position, scale);
            }
            else if (!p.arrived)
            {
                // 拼上去了：咔哒一声，冒一小团烟
                p.arrived = true;
                // 大骨头声音低、重一点；小骨头高、轻一点
                if (Time.time >= nextClack || p.sizeRank > 0.85f)
                {
                    nextClack = Time.time + 0.07f;
                    GameFeel.Play(Sfx.BoneClick, targetPosition, Mathf.Lerp(0.3f, 0.75f, p.sizeRank),
                        Mathf.Lerp(1.1f, 0.72f, p.sizeRank) * Random.Range(0.95f, 1.05f));
                }
                for (int i = 0; i < 4; i++)
                    EmitSmoke(targetPosition + Random.insideUnitSphere * 0.3f * scale, Random.insideUnitSphere * 0.8f * scale, Random.Range(0.4f, 0.8f) * scale, Random.Range(0.5f, 0.9f));
            }
        }

        // 地上的黑烟：一直往上冒、打着转，骨头差不多飞完时渐渐停
        float groundSmoke = Mathf.InverseLerp(0f, 0.6f, t) * (1f - Mathf.InverseLerp(totalTime - 0.6f, totalTime + 0.4f, t));
        int count = Mathf.RoundToInt(55f * dt * speed * groundSmoke + Random.value);
        for (int i = 0; i < count; i++)
        {
            float angle = Random.Range(0f, Mathf.PI * 2f);
            float radius = pileRadius * scale * Mathf.Sqrt(Random.value) * 1.1f;
            Vector3 outward = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            Vector3 tangent = Vector3.Cross(Vector3.up, outward);
            EmitSmoke(home + outward * radius + Vector3.up * 0.1f,
                (tangent * Random.Range(1f, 2.2f) - outward * 0.4f + Vector3.up * Random.Range(0.5f, 1.6f)) * scale,
                Random.Range(0.8f, 1.6f) * scale, Random.Range(1.2f, 2.2f));
        }

        // 后半段：黑烟裹住正在成形的身体
        float wrap = Mathf.InverseLerp(smokeRiseTime + gatherTime * 0.4f, totalTime, t) * (1f - Mathf.InverseLerp(totalTime, totalTime + 0.5f, t));
        count = Mathf.RoundToInt(35f * dt * speed * wrap + Random.value * wrap);
        for (int i = 0; i < count; i++)
        {
            float angle = Random.Range(0f, Mathf.PI * 2f);
            Vector3 outward = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            Vector3 point = home + outward * Random.Range(0.4f, 1.1f) * scale + Vector3.up * Random.Range(0.3f, 3.6f) * scale;
            EmitSmoke(point, (Vector3.Cross(Vector3.up, outward) * 1.5f - outward * 0.6f + Vector3.up * 0.4f) * scale,
                Random.Range(0.6f, 1.2f) * scale, Random.Range(0.7f, 1.2f));
        }
    }

    void UpdateCamera()
    {
        float scale = Scale;
        Vector3 toPlayer = player != null ? player.position - home : -transform.forward;
        toPlayer.y = 0f;
        toPlayer = toPlayer.sqrMagnitude > 0.01f ? toPlayer.normalized : transform.forward;
        Vector3 side = Vector3.Cross(Vector3.up, toPlayer);
        float progress = totalTime > 0f ? Mathf.Clamp01(clock / (totalTime + igniteDelay + 0.5f)) : 1f;
        float distance = (cameraDistance - cameraPushIn * Mathf.SmoothStep(0f, 1f, progress)) * scale;
        Vector3 lookAt = home + Vector3.up * Mathf.Lerp(1.0f, 2.2f, progress) * scale; // 先看地上的骨堆，再抬起来看拼好的 Boss
        Vector3 position = home + toPlayer * distance + side * cameraSide * scale + Vector3.up * cameraHeight * scale;

        // 镜头别穿进墙里
        Vector3 dir = position - lookAt;
        float length = dir.magnitude;
        foreach (var hit in Physics.RaycastAll(lookAt, dir / length, length, ~0, QueryTriggerInteraction.Ignore))
        {
            if (hit.collider is CharacterController || hit.transform.IsChildOf(transform)) continue;
            if (hit.distance < length) length = hit.distance;
        }
        position = lookAt + dir.normalized * Mathf.Max(1.5f, length - 0.4f);
        cameraRig.SetCinematic(position, lookAt);
    }

    // ---------- 粒子 ----------

    void CreateParticles()
    {
        var dot = Resources.Load<Texture2D>("GameFeel/soft_dot");
        var smokeMaterial = Resources.Load<Material>("GameFeel/GF_Dust");
        if (smokeMaterial == null) smokeMaterial = GameFeel.CreateParticleMaterial(false, dot);
        var emberMaterial = Resources.Load<Material>("GameFeel/GF_Spark");
        if (emberMaterial == null) emberMaterial = GameFeel.CreateParticleMaterial(true, dot);

        smoke = CreateSystem("IntroSmoke", smokeMaterial, -0.04f, 1500);
        var size = smoke.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.5f, 1f, 1.7f));
        var color = smoke.colorOverLifetime;
        color.enabled = true;
        var gradient = new Gradient();
        gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0.7f, 0.6f), new GradientAlphaKey(0f, 1f) });
        color.color = gradient;
        var drag = smoke.limitVelocityOverLifetime;
        drag.enabled = true;
        drag.drag = 1.2f;
        var rotation = smoke.rotationOverLifetime;
        rotation.enabled = true;
        rotation.z = new ParticleSystem.MinMaxCurve(-1.5f, 1.5f);

        embers = CreateSystem("IntroEmbers", emberMaterial, -0.25f, 300);
        var emberFade = embers.colorOverLifetime;
        emberFade.enabled = true;
        var fade = new Gradient();
        fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(1f, 0.4f, 0.2f), 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.5f), new GradientAlphaKey(0f, 1f) });
        emberFade.color = fade;
        var emberDrag = embers.limitVelocityOverLifetime;
        emberDrag.enabled = true;
        emberDrag.drag = 2f;
    }

    ParticleSystem CreateSystem(string name, Material material, float gravity, int max)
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
        main.maxParticles = max;
        var emission = system.emission;
        emission.enabled = false; // 手动发射
        var shape = system.shape;
        shape.enabled = false;
        var renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.sortMode = ParticleSystemSortMode.Distance;
        return system;
    }

    void EmitSmoke(Vector3 position, Vector3 velocity, float size, float life)
    {
        var p = new ParticleSystem.EmitParams
        {
            position = position,
            velocity = velocity,
            startSize = size,
            startLifetime = life,
            rotation = Random.Range(0f, 360f),
            startColor = new Color(smokeColor.r * Random.Range(0.8f, 1.3f), smokeColor.g * Random.Range(0.8f, 1.3f), smokeColor.b * Random.Range(0.8f, 1.3f), smokeColor.a * Random.Range(0.7f, 1f)),
        };
        smoke.Emit(p, 1);
    }

    void EmitTrail(Vector3 position, float scale)
    {
        EmitSmoke(position + Random.insideUnitSphere * 0.15f * scale, Random.insideUnitSphere * 0.4f * scale + Vector3.up * 0.3f * scale,
            Random.Range(0.35f, 0.7f) * scale, Random.Range(0.5f, 0.9f));
    }

    void EmitEmber(Vector3 position, Vector3 velocity)
    {
        var p = new ParticleSystem.EmitParams
        {
            position = position,
            velocity = velocity,
            startSize = Random.Range(0.04f, 0.09f) * Scale,
            startLifetime = Random.Range(1f, 2.2f),
            startColor = emberColor,
        };
        embers.Emit(p, 1);
    }
}
