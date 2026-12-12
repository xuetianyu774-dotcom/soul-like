using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 篝火（存档点）。走近按 E（手柄 A / ×）：
/// - 第一次：站着点燃篝火
/// - 之后：坐在篝火旁休息（回满血、体力、回血瓶，敌人全部复活）
///   坐着时按 E 升级，按 F（手柄 B / ○ 或 Y / △）站起来离开
/// - 死亡后会在这里复活
/// 附近有敌人在追你时不能用。
/// </summary>
public class Bonfire : MonoBehaviour
{
    [Tooltip("离篝火多近可以互动")]
    public float interactRange = 2.2f;
    [Tooltip("复活、坐下休息时在篝火的哪个位置（相对篝火）")]
    public Vector3 respawnOffset = new Vector3(0f, 0f, -1.5f);
    public bool litAtStart = false;
    [Tooltip("这个范围（米）内有敌人在追你、打你时不能休息")]
    public float enemyCheckRange = 30f;

    [Header("动作")]
    [Tooltip("点火动作多长（秒），这段时间不能动")]
    public float lightDuration = 1.2f;
    [Tooltip("站起来的动作多长（秒）")]
    public float standUpDuration = 0.6f;

    [Header("外观")]
    public GameObject fireVisual;
    public Light fireLight;
    public float lightIntensity = 3f;

    public bool IsLit { get; private set; }

    enum Interaction { None, Lighting, Sitting, StandingUp }

    PlayerStats player;
    PlayerController controller;
    PlayerAnimator playerAnimator;
    PlayerHUD hud;
    LevelUpMenu levelUpMenu;
    Interaction interaction;
    float interactionTimer;
    int sitFrame;

    bool restored; // 读档时已经设好了点没点燃
    BonfireVfx vfx;

    /// <summary>篝火的特效（火星、点火时的火光、休息时的火星漩涡）：没手动加就自动加上</summary>
    BonfireVfx Vfx
    {
        get
        {
            if (vfx == null) vfx = GetComponent<BonfireVfx>();
            if (vfx == null) vfx = gameObject.AddComponent<BonfireVfx>();
            return vfx;
        }
    }

    void Start()
    {
        if (!restored) SetLit(litAtStart);
    }

    /// <summary>读档：这个篝火以前点燃过</summary>
    public void RestoreLit()
    {
        restored = true;
        SetLit(true);
    }

    void Update()
    {
        // 火光闪烁
        if (IsLit && fireLight != null)
            fireLight.intensity = lightIntensity * (0.85f + 0.3f * Mathf.PerlinNoise(Time.time * 4f, 0f)) * Vfx.LightMultiplier;

        if (player == null)
        {
            player = FindAnyObjectByType<PlayerStats>();
            if (player != null)
            {
                controller = player.GetComponent<PlayerController>();
                playerAnimator = player.GetComponent<PlayerAnimator>();
            }
        }
        if (hud == null) hud = FindAnyObjectByType<PlayerHUD>();
        if (levelUpMenu == null) levelUpMenu = FindAnyObjectByType<LevelUpMenu>();
        if (player == null) return;

        if (interaction != Interaction.None)
        {
            UpdateInteraction();
            return;
        }

        if (player.IsDead || InputBlocker.Blocked) return;
        if (controller != null && controller.ControlLocked) return; // 正在用别的篝火

        Vector3 offset = player.transform.position - transform.position;
        offset.y = 0f;
        if (offset.magnitude > interactRange) return;

        bool enemiesNear = AnyEnemyInCombat();
        if (hud != null)
            hud.ShowPrompt(enemiesNear ? "Cannot rest: enemies nearby" : !IsLit ? "[E] Light bonfire" : "[E] Rest");
        if (enemiesNear) return;

        if (InteractPressed())
        {
            if (!IsLit) BeginLighting();
            else BeginSitting();
        }
    }

    // ---------- 点火（站着） ----------

    void BeginLighting()
    {
        SetLit(true);
        Restore();
        if (hud != null) hud.ShowBanner("BONFIRE LIT", 2.5f);
        GameFeel.Play(Sfx.BonfireLit, transform.position, 1f);
        Vfx.PlayLit(player.transform);

        LockPlayer(movePlayer: false);
        if (playerAnimator != null) playerAnimator.PlayAction("LightBonfire");
        interaction = Interaction.Lighting;
        interactionTimer = lightDuration;
    }

    // ---------- 休息（坐下，直到按 F 离开） ----------

    void BeginSitting()
    {
        Restore();
        WorldReset.ResetEnemies();
        if (hud != null) hud.ShowBanner("RESTED", 2.5f);
        GameFeel.Play(Sfx.Rest, transform.position, 0.8f);
        Vfx.BeginRest(player.transform);

        LockPlayer(movePlayer: true);
        if (playerAnimator != null) playerAnimator.PlayAction("SitDown");
        interaction = Interaction.Sitting;
        sitFrame = Time.frameCount;
    }

    void UpdateInteraction()
    {
        // 被打中或者死了：互动中断
        if (player.IsDead || (controller != null && controller.IsStunned))
        {
            Release();
            return;
        }

        switch (interaction)
        {
            case Interaction.Lighting:
            case Interaction.StandingUp:
                interactionTimer -= Time.deltaTime;
                if (interactionTimer <= 0f) Release();
                break;

            case Interaction.Sitting:
                // 升级菜单开着、或者刚关掉的那一帧（关菜单也是 F），不处理按键
                if (InputBlocker.Blocked) break;
                if (levelUpMenu != null && levelUpMenu.ClosedFrame == Time.frameCount) break;

                if (hud != null) hud.ShowPrompt(levelUpMenu != null ? "[E] Level up      [F] Leave" : "[F] Leave");
                if (Time.frameCount == sitFrame) break; // 坐下的那次按键不算

                if (levelUpMenu != null && InteractPressed())
                {
                    levelUpMenu.Open();
                }
                else if (LeavePressed())
                {
                    if (playerAnimator != null) playerAnimator.PlayAction("StandUp");
                    Vfx.EndRest();
                    interaction = Interaction.StandingUp;
                    interactionTimer = standUpDuration;
                }
                break;
        }
    }

    /// <summary>接管玩家：面朝篝火。movePlayer = true 时把玩家移到篝火旁的固定位置</summary>
    void LockPlayer(bool movePlayer)
    {
        Vector3 position = movePlayer ? transform.TransformPoint(respawnOffset) : player.transform.position;
        position.y = player.transform.position.y;
        Vector3 face = transform.position - position;
        face.y = 0f;
        Quaternion rotation = face.sqrMagnitude > 0.001f ? Quaternion.LookRotation(face) : player.transform.rotation;

        // CharacterController 开着的时候直接改位置会被它改回去，所以先关掉
        var cc = player.GetComponent<CharacterController>();
        if (cc != null) cc.enabled = false;
        player.transform.SetPositionAndRotation(position, rotation);
        if (cc != null) cc.enabled = true;

        if (controller != null) controller.ControlLocked = true;
    }

    void Release()
    {
        interaction = Interaction.None;
        Vfx.EndRest();
        if (controller != null) controller.ControlLocked = false;
    }

    /// <summary>回满血、体力、回血瓶，记录复活点</summary>
    void Restore()
    {
        player.RestoreAll();
        var healing = player.GetComponent<PlayerHealing>();
        if (healing != null) healing.Refill();

        // 复活点：篝火旁边，面朝篝火
        Vector3 spawn = transform.TransformPoint(respawnOffset);
        Vector3 face = transform.position - spawn;
        face.y = 0f;
        player.SetRespawnPoint(spawn, face.sqrMagnitude > 0.001f ? Quaternion.LookRotation(face) : transform.rotation);
        SaveSystem.NoteBonfire(this); // 自动保存
    }

    void SetLit(bool lit)
    {
        IsLit = lit;
        Vfx.SetLit(lit);
        if (fireVisual != null) fireVisual.SetActive(lit);
        if (fireLight != null) fireLight.enabled = lit;
    }

    /// <summary>
    /// 附近（enemyCheckRange 米之内）有没有正在战斗的敌人。
    /// 沉睡的 Boss（躺着等玩家进门）、死了的敌人不算。
    /// </summary>
    bool AnyEnemyInCombat()
    {
        foreach (var ai in FindObjectsByType<EnemyAI>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (ai.Dormant) continue;
            var health = ai.GetComponent<EnemyHealth>();
            if (health != null && !health.IsAlive) continue;
            if (Vector3.Distance(ai.transform.position, transform.position) > enemyCheckRange) continue;
            if (ai.State == EnemyState.Chase || ai.State == EnemyState.Attack || ai.State == EnemyState.Stagger || ai.State == EnemyState.Evade)
                return true;
        }
        return false;
    }

    static bool InteractPressed()
    {
        var keyboard = Keyboard.current;
        var gamepad = Gamepad.current;
        return (keyboard != null && keyboard.eKey.wasPressedThisFrame)
            || (gamepad != null && gamepad.buttonSouth.wasPressedThisFrame);
    }

    static bool LeavePressed()
    {
        var keyboard = Keyboard.current;
        var gamepad = Gamepad.current;
        return (keyboard != null && keyboard.fKey.wasPressedThisFrame)
            || (gamepad != null && (gamepad.buttonEast.wasPressedThisFrame || gamepad.buttonNorth.wasPressedThisFrame));
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.6f, 0.1f, 0.5f);
        Gizmos.DrawWireSphere(transform.position, interactRange);
        Gizmos.DrawWireCube(transform.TransformPoint(respawnOffset) + Vector3.up, new Vector3(0.8f, 2f, 0.8f));
    }
}
