using UnityEngine;

/// <summary>
/// 脚步声：按走过的距离播放，走得快步子就大。GameFeel 会自动给主角和敌人加上这个组件。
/// </summary>
[RequireComponent(typeof(CharacterController))]
public class FootstepAudio : MonoBehaviour
{
    [Range(0f, 1f)] public float volume = 0.4f;
    [Tooltip("走路时一步多远（米）")]
    public float walkStride = 0.75f;
    [Tooltip("跑步时一步多远（米）")]
    public float runStride = 1.3f;

    CharacterController controller;
    PlayerController player;
    EnemyHealth enemyHealth;
    PlayerStats playerStats;
    float distance;

    void Awake()
    {
        controller = GetComponent<CharacterController>();
        player = GetComponent<PlayerController>();
        enemyHealth = GetComponent<EnemyHealth>();
        playerStats = GetComponent<PlayerStats>();
    }

    void Update()
    {
        if (enemyHealth != null && !enemyHealth.IsAlive) return;
        if (playerStats != null && playerStats.IsDead) return;
        if (player != null && (player.IsRolling || player.IsClimbing)) { distance = 0f; return; }
        if (!controller.enabled || !controller.isGrounded) return;

        Vector3 velocity = controller.velocity;
        velocity.y = 0f;
        float speed = velocity.magnitude;
        if (speed < 0.3f) { distance = Mathf.Min(distance, walkStride * 0.5f); return; } // 停下后再走，第一步来得快一点

        float scale = transform.lossyScale.y; // 大块头步子大、声音低沉
        float stride = Mathf.Lerp(walkStride, runStride, Mathf.InverseLerp(1.5f, 5f, speed)) * scale;
        distance += speed * Time.deltaTime;
        if (distance < stride) return;
        distance -= stride;
        GameFeel.Play(Sfx.Footstep, transform.position, volume * Mathf.Lerp(0.7f, 1f, speed / 5f), 1f / Mathf.Max(0.5f, scale));
    }
}
