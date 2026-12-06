using UnityEngine;

/// <summary>
/// 主角扔出去的飞刀：飞得快、几乎直线（带一点重力），边飞边翻跟头，每帧用球形射线检查有没有打中东西。
///   打中敌人：伤害（能打断弓箭手拉弓、叫醒装死的骨头堆）
///   打中盾兵举着的盾：叮的一声弹开，只消耗盾的耐久
///   打中墙 / 地：插在上面，过几秒消失
/// 模型是用几个方块拼的：刀身 + 护手 + 握柄。
/// </summary>
public class ThrowingKnife : MonoBehaviour
{
    const float Length = 0.32f;   // 刀长（米），原点在刀柄尾，刀尖朝 +Z
    const float Radius = 0.12f;   // 判定粗细：比刀本身粗，比较好打中
    const float Lifetime = 4f;
    const float StuckTime = 6f;
    const float SpinSpeed = 1100f; // 翻跟头的速度（度/秒）

    Vector3 velocity;
    float gravity;
    float damage;
    Transform thrower;
    Transform spin;
    float age;
    bool done;

    /// <summary>扔出一把飞刀。origin = 刀出手的位置</summary>
    public static ThrowingKnife Throw(Vector3 origin, Vector3 velocity, float gravity, float damage,
                                      Transform thrower, Material blade, Material handle)
    {
        var root = new GameObject("ThrowingKnife");
        root.transform.SetPositionAndRotation(origin, Quaternion.LookRotation(velocity));
        var spin = BuildVisual(root.transform, blade, handle);
        var knife = root.AddComponent<ThrowingKnife>();
        knife.velocity = velocity;
        knife.gravity = gravity;
        knife.damage = damage;
        knife.thrower = thrower;
        knife.spin = spin;
        return knife;
    }

    /// <summary>拿在手上的刀（只是模型）：握柄中间对准 grip 的原点，刀尖朝 grip 的 +Z</summary>
    public static GameObject BuildHeldVisual(Transform grip, Material blade, Material handle)
    {
        var model = new GameObject("HeldKnife").transform;
        model.SetParent(grip, false);
        model.localPosition = new Vector3(0f, 0f, -0.045f);
        BuildParts(model, blade, handle);
        return model.gameObject;
    }

    /// <summary>飞刀的模型，绕着刀的中间翻转</summary>
    static Transform BuildVisual(Transform parent, Material blade, Material handle)
    {
        var pivot = new GameObject("Spin").transform;
        pivot.SetParent(parent, false);
        pivot.localPosition = new Vector3(0f, 0f, Length * 0.5f);
        var model = new GameObject("Model").transform;
        model.SetParent(pivot, false);
        model.localPosition = new Vector3(0f, 0f, -Length * 0.5f);

        BuildParts(model, blade, handle);
        return pivot;
    }

    /// <summary>刀身 + 刀尖 + 护手 + 握柄。原点在刀柄尾，刀尖朝 +Z</summary>
    static void BuildParts(Transform model, Material blade, Material handle)
    {
        Part(model, "Blade", new Vector3(0f, 0f, 0.2f), new Vector3(0.035f, 0.006f, 0.2f), blade);
        Part(model, "Tip", new Vector3(0f, 0f, 0.305f), new Vector3(0.02f, 0.005f, 0.03f), blade);
        Part(model, "Guard", new Vector3(0f, 0f, 0.095f), new Vector3(0.07f, 0.014f, 0.014f), handle);
        Part(model, "Handle", new Vector3(0f, 0f, 0.045f), new Vector3(0.02f, 0.02f, 0.09f), handle);
    }

    static void Part(Transform parent, string name, Vector3 position, Vector3 size, Material material)
    {
        var part = GameObject.CreatePrimitive(PrimitiveType.Cube);
        part.name = name;
        Destroy(part.GetComponent<Collider>());
        part.transform.SetParent(parent, false);
        part.transform.localPosition = position;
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

        velocity += Vector3.down * gravity * Time.deltaTime;
        Vector3 step = velocity * Time.deltaTime;
        if (CheckHit(transform.position, step)) return;

        transform.position += step;
        if (velocity.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(velocity);
        if (spin != null) spin.localRotation *= Quaternion.Euler(SpinSpeed * Time.deltaTime, 0f, 0f);
    }

    /// <summary>往前扫这一帧要飞的距离（多扫一个刀长），按远近处理碰到的东西。返回 true = 飞刀停下了</summary>
    bool CheckHit(Vector3 from, Vector3 step)
    {
        float distance = step.magnitude;
        if (distance < 0.0001f) return false;
        Vector3 direction = step / distance;

        var hits = Physics.SphereCastAll(from, Radius, direction, distance + Length, ~0, QueryTriggerInteraction.Ignore);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
        foreach (var hit in hits)
        {
            Transform other = hit.collider.transform;
            if (other.gameObject.layer == 2) continue;                        // Ignore Raycast（掉在地上的箭、刀）
            if (thrower != null && other.IsChildOf(thrower)) continue;       // 自己
            if (other.GetComponentInParent<PlayerStats>() != null) continue;

            Vector3 point = hit.point != Vector3.zero ? hit.point : from + direction * hit.distance;
            var enemy = other.GetComponentInParent<EnemyHealth>();
            if (enemy != null)
            {
                if (!enemy.IsAlive) continue;
                HitEnemy(enemy, point, direction);
                return true;
            }

            Stick(point, direction);
            return true;
        }
        return false;
    }

    void HitEnemy(EnemyHealth enemy, Vector3 point, Vector3 direction)
    {
        Vector3 spray = -direction + Vector3.up * 0.4f;
        var ai = enemy.GetComponent<EnemyAI>();

        // 盾兵举着盾、飞刀从正面来：被盾挡开
        Vector3 from = point - direction * 5f;
        if (enemy.Invulnerable || (ai != null && ai.CanBlockFrom(from)))
        {
            bool broke = ai != null && !enemy.Invulnerable && ai.BlockHit(damage * 0.5f);
            GameFeel.EnemyBlocked(enemy, point, spray, 0.03f, broke);
            Deflect(point, direction);
            return;
        }

        enemy.TakeDamage(damage);
        GameFeel.PlayerHitEnemy(enemy, point, spray, 0.03f, false, false);
        Destroy(gameObject); // 扎进身体里了
    }

    /// <summary>插在墙上 / 地上</summary>
    void Stick(Vector3 point, Vector3 direction)
    {
        done = true;
        transform.position = point - direction * (Length * 0.75f);
        transform.rotation = Quaternion.LookRotation(direction);
        if (spin != null) spin.localRotation = Quaternion.identity;
        GameFeel.Play(Sfx.ArrowHit, point, 0.7f, Random.Range(1.15f, 1.35f));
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
        box.size = new Vector3(0.04f, 0.02f, Length);
        body.mass = 0.05f;
        body.linearVelocity = -direction * 3f + Vector3.up * 3f + Random.insideUnitSphere;
        body.angularVelocity = Random.insideUnitSphere * 20f;
        foreach (var t in GetComponentsInChildren<Transform>()) t.gameObject.layer = 2; // 不挡镜头和敌人的视线
        Destroy(gameObject, 3f);
    }
}
