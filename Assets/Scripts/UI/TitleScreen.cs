using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// 标题画面：开始游戏时显示游戏名，镜头绕着角色慢慢转；选 Start 进入游戏，Quit 退出。
/// 开始游戏时自动生成，不需要放进场景。
/// 编辑器里不想每次 Play 都看标题：菜单 Tools > Soul-like > Show Title Screen In Editor 取消勾选。
/// 想改游戏名：改下面的 GameTitle / Subtitle。
/// </summary>
public class TitleScreen : MonoBehaviour
{
    public const string GameTitle = "SOUL-LIKE";
    public const string Subtitle = "Playable Prototype";
    public const string EditorPrefKey = "SoulLike.ShowTitleInEditor";

    /// <summary>标题画面正在显示</summary>
    public static bool Showing { get; private set; }

    static readonly Color TextColor = new Color(0.92f, 0.9f, 0.82f);
    static readonly Color Dim = new Color(0.62f, 0.6f, 0.55f);
    static readonly Color Gold = new Color(0.95f, 0.78f, 0.42f);

    CanvasGroup group;
    Selectable startButton;
    ThirdPersonCamera cameraRig;
    Transform player;
    Canvas hudCanvas;
    float orbit;
    bool leaving;
    float leaveTime;
    Font font;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Create()
    {
#if UNITY_EDITOR
        if (!UnityEditor.EditorPrefs.GetBool(EditorPrefKey, true)) return;
#endif
        if (FindAnyObjectByType<PlayerStats>() == null) return; // 不是游戏场景
        new GameObject("TitleScreen").AddComponent<TitleScreen>();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => Showing = false;

    void Awake()
    {
        Showing = true;
        font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        InputBlocker.Paused = true;
        PauseMenu.Suppressed = true;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        PauseMenu.EnsureEventSystem();
        Build();
    }

    void Start()
    {
        cameraRig = FindAnyObjectByType<ThirdPersonCamera>();
        var stats = FindAnyObjectByType<PlayerStats>();
        if (stats != null) player = stats.transform;
        var hud = FindAnyObjectByType<PlayerHUD>();
        if (hud != null) hudCanvas = hud.GetComponentInParent<Canvas>();
        if (hudCanvas != null) hudCanvas.enabled = false; // 标题画面时不显示血条
        orbit = player != null ? player.eulerAngles.y + 150f : 0f;
        if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(startButton.gameObject);
    }

    void OnDestroy()
    {
        if (!Showing) return;
        Finish();
    }

    void Update()
    {
        // 镜头绕着角色慢慢转
        if (cameraRig != null && player != null && !leaving)
        {
            orbit += Time.unscaledDeltaTime * 6f;
            Quaternion around = Quaternion.Euler(0f, orbit, 0f);
            Vector3 lookAt = player.position + Vector3.up * 1.3f;
            cameraRig.SetCinematic(lookAt + around * new Vector3(0f, 0.6f, -4.2f), lookAt);
        }

        if (leaving)
        {
            leaveTime += Time.unscaledDeltaTime;
            group.alpha = 1f - Mathf.Clamp01(leaveTime / 0.8f);
            if (leaveTime >= 0.8f) Destroy(gameObject);
            return;
        }

        // 手柄 / 键盘：保证有选中的按钮
        if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject == null
            && (Gamepad.current != null && Gamepad.current.leftStick.ReadValue().sqrMagnitude > 0.2f
                || Keyboard.current != null && Keyboard.current.anyKey.wasPressedThisFrame))
            EventSystem.current.SetSelectedGameObject(startButton.gameObject);
    }

    void StartGame()
    {
        if (leaving) return;
        leaving = true;
        GameFeel.Play(Sfx.BonfireLit, player != null ? player.position : Vector3.zero, 0.6f, 1.2f);
        if (cameraRig != null && player != null) cameraRig.EndCinematic(player.forward);
        if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
        group.interactable = false;
        Finish();
    }

    void Finish()
    {
        Showing = false;
        InputBlocker.Paused = false;
        PauseMenu.Suppressed = false;
        if (hudCanvas != null) hudCanvas.enabled = true;
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    void Quit()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    // ===================== 界面 =====================

    void Build()
    {
        var canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 90;
        var scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        gameObject.AddComponent<GraphicRaycaster>();
        group = gameObject.AddComponent<CanvasGroup>();

        // 左边压暗（渐变），右边能看到角色
        var shade = Rect("Shade", transform);
        shade.anchorMin = Vector2.zero; shade.anchorMax = Vector2.one;
        shade.offsetMin = shade.offsetMax = Vector2.zero;
        var image = shade.gameObject.AddComponent<RawImage>();
        image.texture = MakeGradient();
        image.raycastTarget = false;

        var column = Rect("Column", transform);
        column.anchorMin = column.anchorMax = new Vector2(0f, 0.5f);
        column.pivot = new Vector2(0f, 0.5f);
        column.anchoredPosition = new Vector2(160f, -20f);
        column.sizeDelta = new Vector2(900f, 700f);
        var layout = column.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.childAlignment = TextAnchor.MiddleLeft;
        layout.childControlWidth = layout.childControlHeight = false;
        layout.childForceExpandWidth = layout.childForceExpandHeight = false;
        layout.spacing = 4f;

        Label(column, GameTitle, 120, Gold, 150f);
        Label(column, Subtitle, 30, Dim, 50f);
        Spacer(column, 90f);
        startButton = Button(column, "Start", StartGame);
        Button(column, "Quit", Quit);
        Spacer(column, 60f);
        Label(column, "Esc / Start in game: pause menu, settings and controls", 22, Dim, 36f);
    }

    static Texture2D MakeGradient()
    {
        var texture = new Texture2D(64, 1, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int x = 0; x < 64; x++)
        {
            float t = x / 63f;
            texture.SetPixel(x, 0, new Color(0.02f, 0.015f, 0.02f, Mathf.Lerp(0.92f, 0.1f, Mathf.SmoothStep(0f, 1f, t))));
        }
        texture.Apply();
        return texture;
    }

    Text Label(RectTransform parent, string content, int size, Color color, float height)
    {
        var rect = Rect("Label", parent);
        rect.sizeDelta = new Vector2(900f, height);
        return NewText(rect, content, size, color, TextAnchor.MiddleLeft);
    }

    void Spacer(RectTransform parent, float height) => Rect("Space", parent).sizeDelta = new Vector2(10f, height);

    Selectable Button(RectTransform parent, string label, System.Action onClick)
    {
        var rect = Rect(label, parent);
        rect.sizeDelta = new Vector2(360f, 64f);
        var background = rect.gameObject.AddComponent<Image>();
        var button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = background;
        var colors = ColorBlock.defaultColorBlock;
        colors.normalColor = new Color(1f, 1f, 1f, 0f);
        colors.highlightedColor = new Color(0.95f, 0.78f, 0.42f, 0.18f);
        colors.selectedColor = new Color(0.95f, 0.78f, 0.42f, 0.22f);
        colors.pressedColor = new Color(0.95f, 0.78f, 0.42f, 0.35f);
        colors.fadeDuration = 0.08f;
        button.colors = colors;
        button.onClick.AddListener(() => onClick());

        var textRect = Rect("Text", rect);
        textRect.anchorMin = Vector2.zero; textRect.anchorMax = Vector2.one;
        textRect.offsetMin = new Vector2(24f, 0f); textRect.offsetMax = Vector2.zero;
        NewText(textRect, label, 40, TextColor, TextAnchor.MiddleLeft);
        return button;
    }

    Text NewText(RectTransform rect, string content, int size, Color color, TextAnchor alignment)
    {
        var text = rect.gameObject.AddComponent<Text>();
        text.font = font;
        text.fontSize = size;
        text.color = color;
        text.alignment = alignment;
        text.text = content;
        text.raycastTarget = false;
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        var shadow = rect.gameObject.AddComponent<Shadow>();
        shadow.effectColor = new Color(0f, 0f, 0f, 0.8f);
        shadow.effectDistance = new Vector2(3f, -3f);
        return text;
    }

    static RectTransform Rect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }
}
