using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 回血瓶。
/// 键鼠：R 喝药。手柄：X / □。
/// 喝药要花时间：喝的时候只能慢慢走，不能翻滚、不能攻击；
/// 在真正回血之前被打中，这一瓶就浪费了。在篝火休息会补满。
/// </summary>
[RequireComponent(typeof(PlayerStats))]
public class PlayerHealing : MonoBehaviour
{
    [Header("回血瓶")]
    public int maxCharges = 5;
    public float healAmount = 50f;

    [Header("喝药动作")]
    [Tooltip("整个喝药动作多长（秒）")]
    public float drinkDuration = 1.1f;
    [Tooltip("喝到第几秒才真正回血")]
    public float healPoint = 0.6f;
    [Tooltip("喝药时的走路速度")]
    public float drinkWalkSpeed = 1.2f;

    [Header("外观")]
    [Tooltip("喝药时出现的瓶子")]
    public Transform flaskVisual;
    [Tooltip("用代码把瓶子举起来。瓶子绑在人物手上、由动画带着动时要关掉")]
    public bool animateFlask = true;
    public Vector3 flaskLowPosition = new Vector3(-0.3f, 1.0f, 0.3f);
    public Vector3 flaskHighPosition = new Vector3(-0.12f, 1.65f, 0.3f);
    [Tooltip("喝药时收起来的东西（比如盾牌）。留空会自动找名字叫 PlayerShield 的物体")]
    public Transform[] hideWhileDrinking;
    [Tooltip("收起 / 拿出的速度，越大越快")]
    public float hideSpeed = 10f;

    public int Charges { get; private set; }
    public bool IsDrinking { get; private set; }

    PlayerStats stats;
    PlayerController controller;
    PlayerCombat combat;
    float timer;
    AudioSource drinkSource; // 喝药的“咕咚”用自己的声道：被打断时可以马上停掉
    bool drinkSoundPlayed;
    const float SecondGulpInClip = 0.58f; // drink_N.wav 里第二口在 0.58 秒
    bool healed;
    Vector3[] hiddenBaseScales;
    float shown = 1f; // 1 = 拿在手上，0 = 收起来了

    void Awake()
    {
        Charges = maxCharges;
        stats = GetComponent<PlayerStats>();
        controller = GetComponent<PlayerController>();
        combat = GetComponent<PlayerCombat>();
        if (flaskVisual != null) flaskVisual.gameObject.SetActive(false);

        if (hideWhileDrinking == null || hideWhileDrinking.Length == 0)
        {
            var shield = FindChild(transform, "PlayerShield");
            hideWhileDrinking = shield != null ? new[] { shield } : new Transform[0];
        }
        hiddenBaseScales = new Vector3[hideWhileDrinking.Length];
        for (int i = 0; i < hideWhileDrinking.Length; i++)
            if (hideWhileDrinking[i] != null) hiddenBaseScales[i] = hideWhileDrinking[i].localScale;
    }

    void Update()
    {
        UpdateHiddenItems();

        if (stats.IsDead)
        {
            if (IsDrinking) Cancel();
            return;
        }

        if (!IsDrinking)
        {
            if (UsePressed() && CanStartDrinking()) Begin();
            return;
        }

        timer += Time.deltaTime;
        // 让第二口“咕咚”刚好落在回血前一点（瓶子在嘴边的时候）
        if (!drinkSoundPlayed && timer >= healPoint - SecondGulpInClip - 0.1f)
        {
            drinkSoundPlayed = true;
            PlayDrinkSound();
        }
        if (!healed && timer >= healPoint)
        {
            healed = true;
            stats.Heal(healAmount);
            GameFeel.Play(Sfx.Heal, transform.position + Vector3.up, 0.7f);
        }

        // 瓶子举到嘴边再放下
        if (flaskVisual != null && animateFlask)
        {
            float lift = Mathf.Sin(Mathf.Clamp01(timer / drinkDuration) * Mathf.PI);
            flaskVisual.localPosition = Vector3.Lerp(flaskLowPosition, flaskHighPosition, lift);
        }

        if (timer >= drinkDuration) Finish();
    }

    /// <summary>喝药时把盾牌缩小收起来，喝完再变回来</summary>
    void UpdateHiddenItems()
    {
        float target = IsDrinking ? 0f : 1f;
        if (Mathf.Approximately(shown, target)) return;
        shown = Mathf.MoveTowards(shown, target, hideSpeed * Time.deltaTime);
        for (int i = 0; i < hideWhileDrinking.Length; i++)
        {
            var item = hideWhileDrinking[i];
            if (item == null) continue;
            item.localScale = hiddenBaseScales[i] * shown;
            item.gameObject.SetActive(shown > 0.01f);
        }
    }

    static Transform FindChild(Transform parent, string name)
    {
        foreach (Transform child in parent)
        {
            if (child.name == name) return child;
            var found = FindChild(child, name);
            if (found != null) return found;
        }
        return null;
    }

    bool CanStartDrinking()
    {
        if (Charges <= 0) return false;
        if (stats.Health >= stats.maxHealth) return false; // 满血不能喝，免得浪费
        if (controller != null && (controller.IsRolling || controller.IsStunned || controller.ControlLocked)) return false;
        if (combat != null && combat.IsAttacking) return false;
        return true;
    }

    void Begin()
    {
        Charges--;
        IsDrinking = true;
        timer = 0f;
        healed = false;
        drinkSoundPlayed = false;
        if (flaskVisual != null)
        {
            if (animateFlask) flaskVisual.localPosition = flaskLowPosition;
            flaskVisual.gameObject.SetActive(true);
        }
    }

    void PlayDrinkSound()
    {
        if (drinkSource == null)
        {
            drinkSource = gameObject.AddComponent<AudioSource>();
            drinkSource.playOnAwake = false;
            drinkSource.minDistance = 2f;
            drinkSource.maxDistance = 30f;
        }
        GameFeel.PlayOn(drinkSource, Sfx.Drink, 0.75f, Random.Range(0.97f, 1.03f));
    }

    void Finish()
    {
        IsDrinking = false;
        if (flaskVisual != null) flaskVisual.gameObject.SetActive(false);
    }

    /// <summary>被打断（被打中、死亡）。已经用掉的那一瓶不会退回。</summary>
    public void Cancel()
    {
        if (drinkSource != null) drinkSource.Stop(); // 被打断就不再“咕咚”了
        Finish();
    }

    /// <summary>回血瓶上限 +amount（捡到道具时调用），这次也多给 amount 瓶</summary>
    /// <summary>读档：回血瓶上限</summary>
    public void SetMaxCharges(int amount)
    {
        maxCharges = amount;
        Charges = amount;
    }

    public void AddMaxCharges(int amount)
    {
        maxCharges += amount;
        Charges = Mathf.Min(maxCharges, Charges + amount);
    }

    /// <summary>补满回血瓶（篝火休息、死亡复活时调用）</summary>
    public void Refill()
    {
        Charges = maxCharges;
    }

    static bool UsePressed()
    {
        if (InputBlocker.Blocked) return false;
        var keyboard = Keyboard.current;
        var gamepad = Gamepad.current;
        return (keyboard != null && keyboard.rKey.wasPressedThisFrame)
            || (gamepad != null && gamepad.buttonWest.wasPressedThisFrame);
    }
}
