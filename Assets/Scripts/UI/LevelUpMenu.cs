using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// 篝火升级菜单（在篝火按 F 打开）。
/// 键鼠：W / S 选择，E 升级，F 关闭。
/// 手柄：十字键上下选择，A / × 升级，B / ○ 关闭。
/// 打开时角色不能动。
/// </summary>
public class LevelUpMenu : MonoBehaviour
{
    public GameObject panel;
    public Text bodyText;

    public bool IsOpen { get; private set; }
    /// <summary>上次关闭菜单是在哪一帧（防止关闭的那次按键又把菜单打开）</summary>
    public int ClosedFrame { get; private set; } = -1;

    static readonly PlayerAttribute[] Attributes = { PlayerAttribute.Vigor, PlayerAttribute.Endurance, PlayerAttribute.Strength };

    PlayerSouls souls;
    PlayerStats stats;
    int selected;
    int openedFrame;
    string message = "";

    void Start()
    {
        if (panel != null) panel.SetActive(false);
    }

    void OnDisable()
    {
        if (IsOpen) Close();
    }

    public void Open()
    {
        if (IsOpen) return;
        if (souls == null) souls = FindAnyObjectByType<PlayerSouls>();
        if (stats == null) stats = FindAnyObjectByType<PlayerStats>();
        if (souls == null || panel == null) return;

        IsOpen = true;
        InputBlocker.Blocked = true;
        openedFrame = Time.frameCount;
        selected = 0;
        message = "";
        panel.SetActive(true);
        Refresh();
    }

    public void Close()
    {
        IsOpen = false;
        ClosedFrame = Time.frameCount;
        InputBlocker.Blocked = false;
        if (panel != null) panel.SetActive(false);
    }

    void Update()
    {
        if (!IsOpen) return;
        if (stats != null && stats.IsDead) { Close(); return; }
        if (Time.frameCount == openedFrame) return; // 打开菜单的那次按键不算

        var keyboard = Keyboard.current;
        var gamepad = Gamepad.current;

        bool up = (keyboard != null && (keyboard.wKey.wasPressedThisFrame || keyboard.upArrowKey.wasPressedThisFrame))
            || (gamepad != null && gamepad.dpad.up.wasPressedThisFrame);
        bool down = (keyboard != null && (keyboard.sKey.wasPressedThisFrame || keyboard.downArrowKey.wasPressedThisFrame))
            || (gamepad != null && gamepad.dpad.down.wasPressedThisFrame);
        bool confirm = (keyboard != null && (keyboard.eKey.wasPressedThisFrame || keyboard.enterKey.wasPressedThisFrame))
            || (gamepad != null && gamepad.buttonSouth.wasPressedThisFrame);
        bool close = (keyboard != null && keyboard.fKey.wasPressedThisFrame)
            || (gamepad != null && (gamepad.buttonEast.wasPressedThisFrame || gamepad.buttonNorth.wasPressedThisFrame));

        if (close) { Close(); return; }

        if (up) selected = (selected + Attributes.Length - 1) % Attributes.Length;
        if (down) selected = (selected + 1) % Attributes.Length;
        if (confirm)
            message = souls.TryLevelUp(Attributes[selected]) ? "Level up!" : "Not enough souls";

        if (up || down || confirm) Refresh();
    }

    void Refresh()
    {
        if (bodyText == null) return;
        int cost = souls.NextLevelCost;
        bool affordable = souls.Souls >= cost;

        var sb = new StringBuilder();
        sb.AppendLine("<size=44><b>LEVEL UP</b></size>");
        sb.AppendLine();
        sb.AppendLine($"Level    {souls.Level}");
        sb.AppendLine($"Souls    {souls.Souls}");
        sb.AppendLine($"Cost     <color={(affordable ? "#FFFFFF" : "#FF5555")}>{cost}</color>");
        sb.AppendLine();

        for (int i = 0; i < Attributes.Length; i++)
        {
            var attribute = Attributes[i];
            string line = $"{attribute,-10}  {souls.GetAttribute(attribute),3}    {Describe(attribute)}";
            sb.AppendLine(i == selected ? $"<color=#FFD070>> {line}</color>" : $"   {line}");
        }

        sb.AppendLine();
        sb.AppendLine($"<color=#AAFFAA>{message}</color>");
        sb.AppendLine("<size=22><color=#AAAAAA>W/S select    E level up    F close</color></size>");
        bodyText.text = sb.ToString();
    }

    string Describe(PlayerAttribute attribute)
    {
        switch (attribute)
        {
            case PlayerAttribute.Vigor: return $"Max HP {stats.maxHealth:0}";
            case PlayerAttribute.Endurance: return $"Max Stamina {stats.maxStamina:0}";
            default: return $"Damage x{stats.DamageMultiplier:0.00}";
        }
    }
}
