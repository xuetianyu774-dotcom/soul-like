using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 雾门：一面雾墙（样子由 FogGateVfx 做：流动的雾、翻滚的雾团、光点），平时挡路。走到它跟前按 E（手柄 A / ×），
/// 角色会自己慢慢穿过去，走到另一边（两边都能穿）。
/// 穿门时玩家不能操作；穿过之后雾门还在，想回去再按一次 E。
/// </summary>
public class FogGate : MonoBehaviour
{
    [Tooltip("挡路的碰撞体（雾墙）。穿门时只对玩家关掉碰撞")]
    public Collider wall;
    [Tooltip("门有多宽（米），站在门框范围内才能穿")]
    public float width = 4f;
    [Tooltip("离雾墙多近可以互动")]
    public float interactRange = 2f;
    [Tooltip("穿过去后停在门另一边多远的地方")]
    public float exitDistance = 2.2f;
    [Tooltip("穿门时走路的速度")]
    public float passSpeed = 2.2f;

    public bool IsPassing => passing;

    /// <summary>锁住了（Boss 战进行中）：不能穿过去</summary>
    public bool Locked { get; set; }

    PlayerStats player;
    PlayerController controller;
    CharacterController playerCC;
    PlayerHUD hud;
    bool passing;
    Vector3 target;
    Vector3 passDirection;
    float passTimer;
    FogGateVfx vfx;

    void Start()
    {
        // 雾门的样子（流动的雾、光点）：没手动加就自动加上
        vfx = GetComponent<FogGateVfx>();
        if (vfx == null) vfx = gameObject.AddComponent<FogGateVfx>();
    }

    /// <summary>Boss 打倒了：雾慢慢散掉，散完后雾门关掉</summary>
    public void Dissipate()
    {
        if (vfx != null && isActiveAndEnabled) vfx.Dissipate();
        else gameObject.SetActive(false);
    }

    void Update()
    {
        if (player == null)
        {
            player = FindAnyObjectByType<PlayerStats>();
            if (player != null)
            {
                controller = player.GetComponent<PlayerController>();
                playerCC = player.GetComponent<CharacterController>();
            }
        }
        if (hud == null) hud = FindAnyObjectByType<PlayerHUD>();
        if (player == null) return;

        if (passing)
        {
            UpdatePassing();
            return;
        }

        if (player.IsDead || InputBlocker.Blocked || Locked) return;
        if (controller != null && (controller.ControlLocked || controller.IsStunned || controller.IsRolling)) return;

        Vector3 offset = player.transform.position - transform.position;
        offset.y = 0f;
        float along = Vector3.Dot(offset, transform.forward);  // 在门的前面还是后面
        float side = Vector3.Dot(offset, transform.right);      // 离门中线多远
        if (Mathf.Abs(along) > interactRange || Mathf.Abs(side) > width * 0.5f - 0.4f) return;

        if (hud != null) hud.ShowPrompt("[E] Traverse the fog");
        if (InteractPressed()) BeginPassing(along >= 0f ? -transform.forward : transform.forward);
    }

    void BeginPassing(Vector3 direction)
    {
        passing = true;
        GameFeel.Play(Sfx.FogPass, transform.position + Vector3.up, 0.9f);
        if (vfx != null) vfx.OnPass(direction);
        passTimer = 0f;
        passDirection = direction;
        target = transform.position + direction * exitDistance;
        if (wall != null && playerCC != null) Physics.IgnoreCollision(playerCC, wall, true);
        if (controller != null) controller.ControlLocked = true;
    }

    void UpdatePassing()
    {
        passTimer += Time.deltaTime;
        Vector3 toTarget = target - player.transform.position;
        toTarget.y = 0f;
        float distance = toTarget.magnitude;

        // 被打、死了、走到了、或者被什么卡住超时了：结束
        bool interrupted = player.IsDead || (controller != null && controller.IsStunned);
        if (interrupted || distance < 0.1f || passTimer > 4f)
        {
            EndPassing();
            return;
        }

        player.transform.rotation = Quaternion.Slerp(player.transform.rotation, Quaternion.LookRotation(passDirection),
            1f - Mathf.Exp(-12f * Time.deltaTime));
        Vector3 step = toTarget / distance * Mathf.Min(distance, passSpeed * Time.deltaTime);
        if (playerCC != null && playerCC.enabled) playerCC.Move(step);
        else player.transform.position += step;
    }

    void EndPassing()
    {
        passing = false;
        if (wall != null && playerCC != null) Physics.IgnoreCollision(playerCC, wall, false);
        if (controller != null) controller.ControlLocked = false;
    }

    void OnDisable()
    {
        if (passing) EndPassing();
    }

    static bool InteractPressed()
    {
        var keyboard = Keyboard.current;
        var gamepad = Gamepad.current;
        return (keyboard != null && keyboard.eKey.wasPressedThisFrame)
            || (gamepad != null && gamepad.buttonSouth.wasPressedThisFrame);
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.8f, 0.85f, 1f, 0.8f);
        Gizmos.matrix = Matrix4x4.TRS(transform.position + Vector3.up, transform.rotation, Vector3.one);
        Gizmos.DrawWireCube(Vector3.zero, new Vector3(width - 0.8f, 2f, interactRange * 2f));
    }
}
