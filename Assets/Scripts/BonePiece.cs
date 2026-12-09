using UnityEngine;

/// <summary>
/// 散架后的一块骨头（BoneScatter 自动生成，不用手动加）：落地、互相撞的时候“咔哒”响一下。
/// </summary>
public class BonePiece : MonoBehaviour
{
    /// <summary>这块骨头自己生成的网格，删掉时一起删（盾、弓这种原来的模型不删）</summary>
    [HideInInspector] public Mesh ownedMesh;

    static float nextClatter;
    int clatters;

    void OnCollisionEnter(Collision collision)
    {
        float speed = collision.relativeVelocity.magnitude;
        if (nextClatter > Time.time + 1f) nextClatter = 0f; // 上一次 Play 留下来的时间（没开重新加载代码时）
        if (speed < 1.2f || clatters >= 3 || Time.time < nextClatter) return;
        clatters++;
        nextClatter = Time.time + 0.05f; // 一堆骨头同时落地：不要一下子响几十声
        Vector3 point = collision.contactCount > 0 ? collision.GetContact(0).point : transform.position;
        GameFeel.Play(Sfx.HitBone, point, Mathf.Clamp01(speed / 6f) * 0.35f, Random.Range(1.4f, 1.9f));
    }

    void OnDestroy()
    {
        if (ownedMesh != null) Destroy(ownedMesh);
    }
}
