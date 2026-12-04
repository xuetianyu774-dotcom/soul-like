using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 血迹：玩家死亡时掉落的魂，一团上下浮动的绿光。走近按 E（手柄 A / ×）捡回来。
/// 由 PlayerSouls 在玩家死亡时用代码生成，不需要手动放进场景。
/// </summary>
public class Bloodstain : MonoBehaviour
{
    public int Amount { get; private set; }

    PlayerSouls owner;
    PlayerStats ownerStats;
    PlayerHUD hud;
    Transform orb;

    public static Bloodstain Spawn(Vector3 position, int amount, PlayerSouls owner, Material material)
    {
        var root = new GameObject("Bloodstain");
        root.transform.position = position;

        var orb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        orb.name = "Orb";
        Destroy(orb.GetComponent<Collider>());
        orb.transform.SetParent(root.transform, false);
        orb.transform.localPosition = new Vector3(0f, 0.5f, 0f);
        orb.transform.localScale = Vector3.one * 0.35f;
        if (material != null) orb.GetComponent<Renderer>().sharedMaterial = material;

        var glow = new GameObject("Glow").AddComponent<Light>();
        glow.transform.SetParent(root.transform, false);
        glow.transform.localPosition = new Vector3(0f, 0.7f, 0f);
        glow.type = LightType.Point;
        glow.color = new Color(0.3f, 1f, 0.5f);
        glow.range = 4f;
        glow.intensity = 2f;

        var stain = root.AddComponent<Bloodstain>();
        stain.Amount = amount;
        stain.owner = owner;
        stain.ownerStats = owner.GetComponent<PlayerStats>();
        stain.orb = orb.transform;
        return stain;
    }

    void Update()
    {
        // 上下浮动
        if (orb != null)
            orb.localPosition = new Vector3(0f, 0.5f + Mathf.Sin(Time.time * 2f) * 0.1f, 0f);

        if (owner == null || ownerStats == null || ownerStats.IsDead || InputBlocker.Blocked) return;
        if (hud == null) hud = FindAnyObjectByType<PlayerHUD>();

        Vector3 offset = owner.transform.position - transform.position;
        offset.y = 0f;
        if (offset.magnitude > owner.pickupRange) return;

        if (hud != null) hud.ShowPrompt($"[E] Retrieve souls ({Amount})");
        if (InteractPressed())
        {
            if (hud != null) hud.ShowBanner("SOULS RETRIEVED", 2f);
            GameFeel.Play(Sfx.Souls, transform.position, 0.8f);
            owner.Retrieve(this);
        }
    }

    static bool InteractPressed()
    {
        var keyboard = Keyboard.current;
        var gamepad = Gamepad.current;
        return (keyboard != null && keyboard.eKey.wasPressedThisFrame)
            || (gamepad != null && gamepad.buttonSouth.wasPressedThisFrame);
    }
}
