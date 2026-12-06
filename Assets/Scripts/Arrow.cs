using UnityEngine;

/// <summary>
/// 弓箭手射出的箭：自己算飞行（带一点重力，远了会往下掉），每帧用球形射线检查有没有打中东西。
///   打中玩家：伤害 + 击退（举盾挡得住，翻滚的无敌帧能躲过去——箭会直接穿过去）
///   被盾挡住：弹开掉在地上
///   打中墙 / 地：插在上面，过几秒消失
///   打中别的敌人：穿过去（不会误伤）
/// 箭的模型是用几个方块拼的（EnemyArcher 拉弓时手上那支也是用 BuildVisual 做的）。
/// </summary>
public class Arrow : MonoBehaviour
{
    public const float Length = 0.8f;   // 箭长（米），模型的原点在箭尾，箭头朝 +Z
    const float Radius = 0.08f;         // 判定粗细：比箭本身粗一点，比较好打中
    const float Lifetime = 5f;
    const float StuckTime = 6f;

    Vector3 velocity;
    float gravity;
    float damage;
    float knockback;
    Transform shooter;
    float age;
    bool done;

    /// <summary>射出一支箭。origin = 箭尾的位置</summary>
    public static Arrow Fire(Vector3 origin, Vector3 velocity, float gravity, float damage, float knockback,
                             Transform shooter, Material wood, Material metal)
    {
        var visual = BuildVisual(null, wood, metal);
        visual.name = "Arrow";
        visual.transform.SetPositionAndRotation(origin, Quaternion.LookRotation(velocity));
        var arrow = visual.AddComponent<Arrow>();
        arrow.velocity = velocity;
        arrow.gravity = gravity;
        arrow.damage = damage;
        arrow.knockback = knockback;
        arrow.shooter = shooter;
        return arrow;
    }

    /// <summary>箭的模型：箭杆 + 箭头 + 两片羽毛。原点在箭尾，箭头朝 +Z，没有碰撞体</summary>
    public static GameObject BuildVisual(Transform parent, Material wood, Material metal)
    {
        var root = new GameObject("ArrowVisual");
        if (parent != null) root.transform.SetParent(parent, false);

        Part(root.transform, "Shaft", new Vector3(0f, 0f, Length * 0.45f), new Vector3(0.014f, 0.014f, Length * 0.9f), Vector3.zero, wood);
        Part(root.transform, "Head", new Vector3(0f, 0f, Length * 0.93f), new Vector3(0.028f, 0.028f, 0.07f), new Vector3(0f, 0f, 45f), metal);
        Part(root.transform, "Fletch_A", new Vector3(0f, 0f, 0.07f), new Vector3(0.002f, 0.045f, 0.11f), Vector3.zero, wood);
        Part(root.transform, "Fletch_B", new Vector3(0f, 0f, 0.07f), new Vector3(0.045f, 0.002f, 0.11f), Vector3.zero, wood);
        return root;
    }

    static void Part(Transform parent, string name, Vector3 position, Vector3 size, Vector3 euler, Material material)
    {
        var part = GameObject.CreatePrimitive(PrimitiveType.Cube);
        part.name = name;
        Destroy(part.GetComponent<Collider>());
        part.transform.SetParent(parent, false);
        part.transform.localPosition = position;
        part.transform.localRotation = Quaternion.Euler(euler);
        part.transform.localScale = size;
        var renderer = part.GetComponent<Renderer>();
        if (material != null) renderer.sharedMaterial = material;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    void Update()
    {
        if (done) return;
        age += Time.deltaTime;
        if (age > Lifetime) { Destroy(gameObject); return; }

        Vector3 tip = transform.position + transform.forward * Length;
        velocity += Vector3.down * gravity * Time.deltaTime;
        Vector3 step = velocity * Time.deltaTime;

        if (CheckHit(tip, step)) return;

        transform.position += step;
        if (velocity.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(velocity);
    }

    /// <summary>从箭头往前扫这一帧要飞的距离，按远近处理碰到的东西。返回 true = 箭停下了</summary>
    bool CheckHit(Vector3 tip, Vector3 step)
    {
        float distance = step.magnitude;
        if (distance < 0.0001f) return false;
        Vector3 direction = step / distance;

        var hits = Physics.SphereCastAll(tip, Radius, direction, distance, ~0, QueryTriggerInteraction.Ignore);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
        foreach (var hit in hits)
        {
            Transform other = hit.collider.transform;
            if (other.gameObject.layer == 2) continue;                       // Ignore Raycast（比如被挡开掉在地上的箭）
            if (shooter != null && other.IsChildOf(shooter)) continue;      // 自己
            if (other.GetComponentInParent<EnemyHealth>() != null) continue; // 别的敌人：穿过去

            var player = other.GetComponentInParent<PlayerStats>();
            if (player != null)
            {
                if (player.IsDead) continue;
                var block = player.GetComponent<PlayerBlock>();
                bool blocked = block != null && block.CanBlockFrom(direction);
                if (!player.TakeDamage(damage, direction * knockback)) continue; // 翻滚无敌：穿过去
                if (blocked) Deflect(hit.point, direction);
                else Destroy(gameObject); // 射进身体里了
                return true;
            }

            Stick(hit, direction);
            return true;
        }
        return false;
    }

    /// <summary>插在墙上 / 地上</summary>
    void Stick(RaycastHit hit, Vector3 direction)
    {
        done = true;
        Vector3 point = hit.point != Vector3.zero ? hit.point : transform.position + transform.forward * Length;
        // 箭头扎进去一点点
        transform.position = point - direction * (Length * 0.85f);
        transform.rotation = Quaternion.LookRotation(direction);
        GameFeel.Play(Sfx.ArrowHit, point, 0.8f, Random.Range(0.9f, 1.1f));
        Destroy(gameObject, StuckTime);
    }

    /// <summary>被盾挡开：给它一个物理刚体，翻着跟头掉下去</summary>
    void Deflect(Vector3 point, Vector3 direction)
    {
        done = true;
        transform.position = point - direction * Length;
        var body = gameObject.AddComponent<Rigidbody>();
        var box = gameObject.AddComponent<BoxCollider>();
        box.center = new Vector3(0f, 0f, Length * 0.5f);
        box.size = new Vector3(0.03f, 0.03f, Length);
        body.mass = 0.05f;
        body.linearVelocity = -direction * 2.5f + Vector3.up * 2.5f + Random.insideUnitSphere;
        body.angularVelocity = Random.insideUnitSphere * 15f;
        gameObject.layer = 2; // Ignore Raycast：别挡住镜头和敌人的视线
        Destroy(gameObject, 3f);
    }
}
