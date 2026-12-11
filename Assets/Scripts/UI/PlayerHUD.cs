using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 屏幕 UI：
/// - 左上角：血条、体力条
/// - 左下角：回血瓶剩余数量
/// - 锁定的敌人：标记和头顶血条
/// - 屏幕下方：互动提示（比如篝火的 [E] Rest）
/// - 屏幕中间：大字横幅（BONFIRE LIT）和死亡画面
/// </summary>
[DefaultExecutionOrder(100)] // 保证在相机和篝火脚本之后执行
public class PlayerHUD : MonoBehaviour
{
    [Tooltip("留空会自动在场景里找")]
    public PlayerStats stats;
    public StatBar healthBar;
    public StatBar staminaBar;
    public GameObject deathScreen;
    [Tooltip("血量上限是这个数时，血条是原本的长度；升级后上限越高，血条越长")]
    public float referenceMaxHealth = 100f;
    [Tooltip("体力上限是这个数时，体力条是原本的长度")]
    public float referenceMaxStamina = 100f;

    [Header("锁定")]
    [Tooltip("留空会自动在场景里找")]
    public PlayerLockOn lockOn;
    [Tooltip("锁定时显示在敌人身上的标记")]
    public RectTransform lockIndicator;
    [Tooltip("锁定敌人时显示在它头上的血条")]
    public StatBar targetHealthBar;
    [Tooltip("敌人血条在锁定标记上方多少像素")]
    public float targetBarOffset = 45f;

    [Header("回血瓶 / 提示")]
    [Tooltip("留空会自动在场景里找")]
    public PlayerHealing healing;
    public Text flaskCountText;
    [Tooltip("飞刀数量（留空就不显示）")]
    public Text knifeCountText;
    public Text promptText;
    public Text bannerText;

    [Header("魂")]
    [Tooltip("留空会自动在场景里找")]
    public PlayerSouls souls;
    public Text soulsText;

    [Tooltip("被打倒后体力恢复变慢时，体力条变成这个颜色（慢慢变回原来的颜色）")]
    public Color staminaSlowColor = new Color(0.35f, 0.42f, 0.3f);

    Camera cam;
    Image staminaFill;
    Color staminaBaseColor;
    float staminaSlowBlend;
    float displayedSouls = -1f;
    int promptFrame = -1;
    float bannerUntil;
    int shownCharges = -1;
    int shownKnives = -1;
    PlayerCombat combat;

    void Start()
    {
        if (stats == null) stats = FindAnyObjectByType<PlayerStats>();
        if (lockOn == null) lockOn = FindAnyObjectByType<PlayerLockOn>();
        if (healing == null) healing = FindAnyObjectByType<PlayerHealing>();
        if (souls == null) souls = FindAnyObjectByType<PlayerSouls>();
        if (deathScreen != null) deathScreen.SetActive(false);
        if (lockIndicator != null) lockIndicator.gameObject.SetActive(false);
        if (targetHealthBar != null) targetHealthBar.gameObject.SetActive(false);
        if (promptText != null) promptText.gameObject.SetActive(false);
        if (bannerText != null) bannerText.gameObject.SetActive(false);
    }

    /// <summary>显示一行互动提示。需要每一帧都调用，不调用了就自动消失。</summary>
    public void ShowPrompt(string message)
    {
        if (promptText == null) return;
        promptText.text = message;
        promptFrame = Time.frameCount;
    }

    /// <summary>屏幕中间显示大字，几秒后淡出</summary>
    public void ShowBanner(string message, float duration)
    {
        if (bannerText == null) return;
        bannerText.text = message;
        bannerUntil = Time.time + duration;
    }

    /// <summary>体力恢复变慢（被打倒的惩罚）时，体力条变暗；恢复正常后慢慢变回来</summary>
    void TintStaminaBar()
    {
        if (staminaFill == null)
        {
            if (staminaBar.fill == null || (staminaFill = staminaBar.fill.GetComponent<Image>()) == null) return;
            staminaBaseColor = staminaFill.color;
        }
        staminaSlowBlend = Mathf.MoveTowards(staminaSlowBlend, stats.IsStaminaRegenSlowed ? 1f : 0f, Time.deltaTime * 3f);
        staminaFill.color = Color.Lerp(staminaBaseColor, staminaSlowColor, staminaSlowBlend);
    }

    void Update()
    {
        if (stats != null)
        {
            if (healthBar != null)
            {
                healthBar.SetValue(stats.Health / stats.maxHealth);
                healthBar.SetLengthScale(stats.maxHealth / referenceMaxHealth); // 升级后血条变长
            }
            if (staminaBar != null)
            {
                staminaBar.SetValue(stats.Stamina / stats.maxStamina);
                staminaBar.SetLengthScale(stats.maxStamina / referenceMaxStamina);
                TintStaminaBar();
            }
            if (deathScreen != null) SetVisible(deathScreen, stats.IsDead);
        }

        if (healing != null && flaskCountText != null && shownCharges != healing.Charges)
        {
            shownCharges = healing.Charges;
            flaskCountText.text = shownCharges.ToString();
        }

        if (knifeCountText != null)
        {
            if (combat == null && stats != null) combat = stats.GetComponent<PlayerCombat>();
            if (combat != null && shownKnives != combat.Knives)
            {
                shownKnives = combat.Knives;
                knifeCountText.text = shownKnives.ToString();
            }
        }

        if (souls != null && soulsText != null)
        {
            // 数字滚动到目标值，差得越多滚得越快
            float target = souls.Souls;
            if (displayedSouls < 0f) displayedSouls = target;
            float speed = Mathf.Max(Mathf.Abs(target - displayedSouls) * 4f, 40f);
            displayedSouls = Mathf.MoveTowards(displayedSouls, target, speed * Time.deltaTime);
            soulsText.text = Mathf.RoundToInt(displayedSouls).ToString();
        }
    }

    void LateUpdate()
    {
        UpdateLockOn();

        if (promptText != null)
            SetVisible(promptText.gameObject, promptFrame == Time.frameCount);

        if (bannerText != null)
        {
            float remaining = bannerUntil - Time.time;
            bool show = remaining > 0f;
            if (show)
            {
                Color c = bannerText.color;
                c.a = Mathf.Clamp01(remaining / 0.6f); // 最后 0.6 秒淡出
                bannerText.color = c;
            }
            SetVisible(bannerText.gameObject, show);
        }
    }

    void UpdateLockOn()
    {
        // 放在 LateUpdate：等相机这一帧移动完再算标记位置，标记才不会抖
        if (cam == null) cam = Camera.main;

        bool onScreen = false;
        Vector3 screen = Vector3.zero;
        EnemyHealth enemy = null;
        if (lockOn != null && lockOn.IsLocked && cam != null)
        {
            screen = cam.WorldToScreenPoint(lockOn.CurrentTarget.LockPoint);
            onScreen = screen.z > 0f;
            enemy = lockOn.CurrentTarget.GetComponent<EnemyHealth>();
        }

        if (lockIndicator != null)
        {
            if (onScreen) lockIndicator.position = new Vector3(screen.x, screen.y, 0f);
            SetVisible(lockIndicator.gameObject, onScreen);
        }

        if (targetHealthBar != null)
        {
            bool showBar = onScreen && enemy != null && enemy.IsAlive;
            if (showBar)
            {
                targetHealthBar.transform.position = new Vector3(screen.x, screen.y + targetBarOffset, 0f);
                targetHealthBar.SetValue(enemy.Health / enemy.maxHealth);
            }
            SetVisible(targetHealthBar.gameObject, showBar);
        }
    }

    static void SetVisible(GameObject go, bool visible)
    {
        if (go.activeSelf != visible) go.SetActive(visible);
    }
}
