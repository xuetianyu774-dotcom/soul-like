using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 捷径门：只能从一边打开（门的“前方” transform.forward 那一边），按 E（手柄 A / ×）。
/// 打开后一直开着；篝火休息、玩家死亡都不会关上（类魂规则：捷径开了就是开了）。
/// 从另一边走近只会提示“这边打不开”。
/// 门板挂在 hinge（门轴）下面，开门就是让门轴绕 Y 轴转 openAngle 度，往背面（远离开门的人）转。
/// </summary>
public class ShortcutDoor : MonoBehaviour
{
    [Tooltip("门轴：门板挂在它下面，开门时转动它")]
    public Transform hinge;
    [Tooltip("开门转多少度（正数 = 往门的背面转）")]
    public float openAngle = 90f;
    [Tooltip("开门动作多长（秒）")]
    public float openDuration = 1.2f;
    [Tooltip("离门多近可以互动")]
    public float interactRange = 2f;
    [Tooltip("一开始就是开着的（测试用）")]
    public bool startOpen = false;

    public bool IsOpen { get; private set; }

    PlayerStats player;
    PlayerController controller;
    PlayerHUD hud;
    Quaternion closedRotation;
    float openProgress;

    void Awake()
    {
        if (hinge != null) closedRotation = hinge.localRotation;
        if (startOpen)
        {
            IsOpen = true;
            openProgress = 1f;
            ApplyRotation();
        }
    }

    void Update()
    {
        if (IsOpen)
        {
            if (openProgress < 1f)
            {
                openProgress = Mathf.Min(1f, openProgress + Time.deltaTime / Mathf.Max(0.01f, openDuration));
                ApplyRotation();
            }
            return;
        }

        if (player == null)
        {
            player = FindAnyObjectByType<PlayerStats>();
            if (player != null) controller = player.GetComponent<PlayerController>();
        }
        if (hud == null) hud = FindAnyObjectByType<PlayerHUD>();
        if (player == null || player.IsDead || InputBlocker.Blocked) return;
        if (controller != null && (controller.ControlLocked || controller.IsStunned)) return;

        Vector3 offset = player.transform.position - transform.position;
        offset.y = 0f;
        if (offset.magnitude > interactRange) return;

        bool openSide = Vector3.Dot(offset, transform.forward) > 0f;
        if (!openSide)
        {
            if (hud != null) hud.ShowPrompt("It does not open from this side");
            return;
        }

        if (hud != null) hud.ShowPrompt("[E] Open door");
        if (InteractPressed())
        {
            IsOpen = true;
            if (hud != null) hud.ShowBanner("SHORTCUT OPENED", 2f);
            GameFeel.Play(Sfx.DoorOpen, transform.position + Vector3.up, 1f);
            SaveSystem.RequestSave();
        }
    }

    /// <summary>读档：门以前开过了，直接开着</summary>
    public void OpenInstantly()
    {
        if (hinge != null && !IsOpen && openProgress <= 0f) closedRotation = hinge.localRotation;
        IsOpen = true;
        openProgress = 1f;
        ApplyRotation();
    }

    void ApplyRotation()
    {
        if (hinge == null) return;
        float t = Mathf.SmoothStep(0f, 1f, openProgress);
        hinge.localRotation = closedRotation * Quaternion.Euler(0f, openAngle * t, 0f);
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
        // 绿色箭头指向能开门的那一边
        Gizmos.color = new Color(0.3f, 1f, 0.3f, 0.8f);
        Vector3 from = transform.position + Vector3.up * 1.5f;
        Gizmos.DrawLine(from, from + transform.forward * interactRange);
        Gizmos.DrawWireSphere(transform.position, interactRange);
    }
}
