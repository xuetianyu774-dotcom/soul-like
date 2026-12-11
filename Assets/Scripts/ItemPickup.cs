using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>捡到以后得到什么</summary>
public enum PickupReward
{
    /// <summary>回血瓶上限 +amount</summary>
    FlaskCharge,
    /// <summary>得到 amount 个魂</summary>
    Souls,
}

/// <summary>
/// 地上发光的道具：走近按 E（手柄 A / ×）捡起来。
/// 捡过就没了：篝火休息、玩家死亡都不会再出现（类魂规则）。
/// 外观（发光的小球 + 灯光）由 Build Greybox Level 生成，挂在这个物体下面；捡起来时整个物体关掉。
/// </summary>
public class ItemPickup : MonoBehaviour
{
    public PickupReward reward = PickupReward.FlaskCharge;
    public int amount = 1;
    [Tooltip("捡起来时屏幕上显示的字")]
    public string bannerText = "FLASK CAPACITY +1";
    [Tooltip("离多近可以捡（米）")]
    public float interactRange = 1.5f;
    [Tooltip("发光的小球（上下浮动用），可以不填")]
    public Transform glow;

    public bool PickedUp { get; private set; }

    PlayerStats player;
    PlayerController controller;
    PlayerHUD hud;
    Vector3 glowBase;

    void Awake()
    {
        if (glow != null) glowBase = glow.localPosition;
    }

    void Update()
    {
        if (PickedUp) return;
        if (glow != null) glow.localPosition = glowBase + Vector3.up * Mathf.Sin(Time.time * 2f) * 0.06f;

        if (player == null)
        {
            player = FindAnyObjectByType<PlayerStats>();
            if (player != null) controller = player.GetComponent<PlayerController>();
        }
        if (hud == null) hud = FindAnyObjectByType<PlayerHUD>();
        if (player == null || player.IsDead || InputBlocker.Blocked) return;
        if (controller != null && (controller.ControlLocked || controller.IsStunned || controller.IsRolling)) return;

        Vector3 offset = player.transform.position - transform.position;
        if (Mathf.Abs(offset.y) > 1.5f) return;
        offset.y = 0f;
        if (offset.magnitude > interactRange) return;

        if (hud != null) hud.ShowPrompt("[E] Pick up");
        if (InteractPressed()) PickUp();
    }

    void PickUp()
    {
        PickedUp = true;
        switch (reward)
        {
            case PickupReward.FlaskCharge:
                var healing = player.GetComponent<PlayerHealing>();
                if (healing != null) healing.AddMaxCharges(amount);
                break;
            case PickupReward.Souls:
                var souls = player.GetComponent<PlayerSouls>();
                if (souls == null) souls = FindAnyObjectByType<PlayerSouls>();
                if (souls != null) souls.Add(amount);
                break;
        }
        GameFeel.Play(Sfx.ItemPickup, transform.position + Vector3.up * 0.5f, 0.8f, Random.Range(0.97f, 1.03f));
        if (hud != null) hud.ShowBanner(bannerText, 2.5f);
        gameObject.SetActive(false);
        SaveSystem.RequestSave();
    }

    /// <summary>读档：这个东西以前捡过了</summary>
    public void MarkTaken()
    {
        PickedUp = true;
        gameObject.SetActive(false);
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
        Gizmos.color = new Color(1f, 0.9f, 0.5f, 0.8f);
        Gizmos.DrawWireSphere(transform.position, interactRange);
    }
}
