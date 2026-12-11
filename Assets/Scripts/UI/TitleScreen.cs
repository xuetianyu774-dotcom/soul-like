using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// 标题画面（打开游戏时自动出现，不需要放进场景）：
///   1. 黑底 + 游戏名 +「PRESS ANY BUTTON」：按任意键（键盘、鼠标、手柄都行）
///   2. 主菜单：Continue（继续最近的存档）/ Load Game / New Game / Settings / Quit Game
///   3. 存档位（3 个）：读档，或者选一个位置开新档（有存档会先问要不要覆盖）
/// 暂停菜单里的 Return to Title 会存档、重新加载场景，回到这里。
/// 编辑器里不想每次 Play 都看标题：菜单 Tools > Soul-like > Show Title Screen In Editor 取消勾选（这时不会存档）。
/// 想改游戏名：改下面的 GameTitle / Subtitle。
/// </summary>
public class TitleScreen : MonoBehaviour
{
    public const string GameTitle = "SOUL-LIKE";
    public const string Subtitle = "Playable Prototype v0.1";
    public const string EditorPrefKey = "SoulLike.ShowTitleInEditor";

    /// <summary>标题画面正在显示（相机不锁鼠标、玩家不能动、暂停菜单打不开）</summary>
    public static bool Showing { get; private set; }

    static readonly Color TextColor = new Color(0.86f, 0.84f, 0.78f);
    static readonly Color Dim = new Color(0.5f, 0.48f, 0.44f);
    static readonly Color Gold = new Color(0.96f, 0.8f, 0.5f);
    static readonly Color LogoColor = new Color(0.94f, 0.93f, 0.9f);

    enum Page { Press, Menu, Slots, Confirm, Settings, Starting }

    static bool returning;
    static float selectQuietUntil; // 换页后自动选中第一个按钮时不要响“嗒”
    static Font serif;

    Page page;
    bool slotsForNewGame;
    int pendingSlot;
    float pageTime;          // 这一页显示了多久（刚换页时先不接受按键，防止一次按键连跳两页）

    Canvas canvas;
    Image backdrop, fade;
    RectTransform logo;
    CanvasGroup logoGroup;
    CanvasGroup pressGroup, menuGroup, slotsGroup, confirmGroup;
    Text pressText, slotsTitle, confirmText;
    readonly List<Selectable> menuButtons = new List<Selectable>();
    readonly List<Selectable> slotButtons = new List<Selectable>();
    Selectable continueButton, loadButton, confirmNo;
    Image pressGlow;

    ThirdPersonCamera cameraRig;
    Transform player;
    Canvas hudCanvas;
    float orbit;
    Font font;

    // ===================== 什么时候出现 =====================

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Create()
    {
#if UNITY_EDITOR
        if (!UnityEditor.EditorPrefs.GetBool(EditorPrefKey, true)) return;
#endif
        Spawn();
    }

    static void Spawn()
    {
        if (FindAnyObjectByType<PlayerStats>() == null) return; // 不是游戏场景
        if (FindAnyObjectByType<TitleScreen>() != null) return;
        new GameObject("TitleScreen").AddComponent<TitleScreen>();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        Showing = false;
        returning = false;
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    /// <summary>暂停菜单的 Return to Title：存档，重新加载场景，显示标题画面</summary>
    public static void ReturnToTitle()
    {
        SaveSystem.Unload();
        Time.timeScale = 1f;
        InputBlocker.ResetAll();
        PauseMenu.Suppressed = false;
        returning = true;
        var scene = SceneManager.GetActiveScene();
        if (scene.buildIndex >= 0) SceneManager.LoadScene(scene.buildIndex);
        else SceneManager.LoadScene(scene.name);
    }

    static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (!returning) return;
        returning = false;
        PauseMenu.Create();
        Spawn();
    }

    // ===================== 开始 / 结束 =====================

    void Awake()
    {
        Showing = true;
        font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (serif == null) serif = Font.CreateDynamicFontFromOSFont(new[] { "Palatino Linotype", "Book Antiqua", "Georgia", "Times New Roman" }, 64);
        if (serif == null) serif = font;
        InputBlocker.Paused = true;
        PauseMenu.Suppressed = true;
        ShowCursor(true);
        PauseMenu.EnsureEventSystem();
        Build();
        SetPage(Page.Press);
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
    }

    void OnDestroy()
    {
        if (Showing) Finish();
    }

    /// <summary>交还控制：玩家能动、暂停菜单能开、锁鼠标、显示血条</summary>
    void Finish()
    {
        Showing = false;
        InputBlocker.Paused = false;
        PauseMenu.Suppressed = false;
        if (hudCanvas != null) hudCanvas.enabled = true;
        ShowCursor(false);
    }

    static void ShowCursor(bool show)
    {
        Cursor.lockState = show ? CursorLockMode.None : CursorLockMode.Locked;
        Cursor.visible = show;
    }

    // ===================== 每帧 =====================

    void Update()
    {
        float dt = Time.unscaledDeltaTime;
        pageTime += dt;

        // 镜头绕着角色慢慢转（主菜单时隐约能看到）
        if (cameraRig != null && player != null && page != Page.Starting)
        {
            orbit += dt * 5f;
            Quaternion around = Quaternion.Euler(0f, orbit, 0f);
            Vector3 lookAt = player.position + Vector3.up * 1.3f;
            cameraRig.SetCinematic(lookAt + around * new Vector3(0f, 0.6f, -4.2f), lookAt);
        }
        if (page == Page.Starting) return;

        if (page != Page.Settings && Cursor.lockState != CursorLockMode.None) ShowCursor(true); // 别的脚本锁了鼠标就解开

        // 画面：按任意键时全黑，进了菜单稍微透出一点场景
        float targetBackdrop = page == Page.Press ? 1f : 0.86f;
        var c = backdrop.color;
        c.a = Mathf.MoveTowards(c.a, targetBackdrop, dt * 0.5f);
        backdrop.color = c;

        // 游戏名：按任意键时在中间，菜单时移到上面缩小
        bool top = page != Page.Press;
        Vector2 targetPosition = top ? new Vector2(0f, 300f) : new Vector2(0f, 60f);
        float targetScale = top ? 0.62f : 1f;
        float k = 1f - Mathf.Exp(-8f * dt);
        logo.anchoredPosition = Vector2.Lerp(logo.anchoredPosition, targetPosition, k);
        logo.localScale = Vector3.one * Mathf.Lerp(logo.localScale.x, targetScale, k);

        logoGroup.alpha = Mathf.MoveTowards(logoGroup.alpha, page == Page.Settings ? 0f : 1f, dt * 4f); // 设置页时让开
        Fade(pressGroup, page == Page.Press, dt);
        Fade(menuGroup, page == Page.Menu, dt);
        Fade(slotsGroup, page == Page.Slots, dt);
        Fade(confirmGroup, page == Page.Confirm, dt);

        if (page == Page.Press)
        {
            float pulse = 0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * 2.2f);
            pressText.color = new Color(Gold.r, Gold.g, Gold.b, 0.45f + 0.55f * pulse);
            pressGlow.color = new Color(0.62f, 0.42f, 0.2f, 0.25f + 0.3f * pulse); // 暖色的光
            if (pageTime > 0.4f && AnyButtonPressed())
            {
                UiSound(Sfx.MenuOpen, 0.8f);
                SetPage(Page.Menu);
            }
            return;
        }
        if (page == Page.Settings) return; // 设置页由暂停菜单管

        if (pageTime > 0.25f && BackPressed())
        {
            if (page == Page.Menu) SetPage(Page.Press);
            else if (page == Page.Slots) SetPage(Page.Menu);
            else if (page == Page.Confirm) SetPage(Page.Slots);
            return;
        }

        // 手柄 / 键盘：保证总有一个选中的
        if (pageTime > 0.2f && EventSystem.current != null && EventSystem.current.currentSelectedGameObject == null && !MouseMoved())
            SelectFirst();
    }

    static void Fade(CanvasGroup group, bool visible, float dt)
    {
        group.alpha = Mathf.MoveTowards(group.alpha, visible ? 1f : 0f, dt * 4f);
        group.interactable = visible;
        group.blocksRaycasts = visible;
    }

    static bool AnyButtonPressed()
    {
        var keyboard = Keyboard.current;
        if (keyboard != null && keyboard.anyKey.wasPressedThisFrame) return true;
        var mouse = Mouse.current;
        if (mouse != null && (mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame)) return true;
        foreach (var gamepad in Gamepad.all)
            foreach (var control in gamepad.allControls)
                if (control is ButtonControl button && !control.synthetic && button.wasPressedThisFrame) return true;
        return false;
    }

    static bool BackPressed()
    {
        var keyboard = Keyboard.current;
        var gamepad = Gamepad.current;
        var mouse = Mouse.current;
        return (keyboard != null && (keyboard.escapeKey.wasPressedThisFrame || keyboard.backspaceKey.wasPressedThisFrame))
            || (gamepad != null && gamepad.buttonEast.wasPressedThisFrame)
            || (mouse != null && mouse.rightButton.wasPressedThisFrame);
    }

    static bool MouseMoved() => Mouse.current != null && Mouse.current.delta.ReadValue().sqrMagnitude > 0.01f;

    static Vector3 CameraPosition() => Camera.main != null ? Camera.main.transform.position : Vector3.zero;

    static void UiSound(Sfx id, float volume, float pitch = 1f) => GameFeel.Play(id, CameraPosition(), volume, pitch);

    /// <summary>点按钮：先做事，再“咚”一声（进游戏的按钮有自己的声音，就不响了）</summary>
    void Click(Action onClick)
    {
        onClick();
        if (page != Page.Starting) UiSound(Sfx.UiConfirm, 0.6f);
    }

    // ===================== 换页 =====================

    void SetPage(Page next)
    {
        page = next;
        pageTime = 0f;
        selectQuietUntil = Time.unscaledTime + 0.4f;
        if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
        if (next == Page.Menu) RefreshMenu();
        StartCoroutine(SelectSoon());
    }

    IEnumerator SelectSoon()
    {
        // 等一下再选中：换页的那次按键（回车、手柄 A）不会同时按下新页面的按钮
        yield return new WaitForSecondsRealtime(0.2f);
        SelectFirst();
    }

    void SelectFirst()
    {
        if (EventSystem.current == null) return;
        List<Selectable> list = page == Page.Menu ? menuButtons : page == Page.Slots ? slotButtons : null;
        Selectable first = null;
        if (page == Page.Confirm) first = confirmNo;
        else if (list != null)
            foreach (var s in list)
                if (s != null && s.gameObject.activeSelf && s.interactable) { first = s; break; }
        if (first != null) EventSystem.current.SetSelectedGameObject(first.gameObject);
    }

    /// <summary>没有存档时不显示 Continue / Load Game</summary>
    void RefreshMenu()
    {
        bool any = SaveSystem.MostRecentSlot() >= 0;
        continueButton.gameObject.SetActive(any);
        loadButton.gameObject.SetActive(any);
    }

    // ===================== 菜单按钮 =====================

    void OnContinue()
    {
        int slot = SaveSystem.MostRecentSlot();
        if (slot >= 0) StartGame(slot, false);
    }

    void OpenSlots(bool forNewGame)
    {
        slotsForNewGame = forNewGame;
        slotsTitle.text = forNewGame ? "NEW GAME  -  CHOOSE A SLOT" : "LOAD GAME";
        BuildSlotList();
        SetPage(Page.Slots);
    }

    void OnSlotChosen(int slot)
    {
        if (!slotsForNewGame) { StartGame(slot, false); return; }
        if (SaveSystem.Exists(slot))
        {
            pendingSlot = slot;
            confirmText.text = $"Slot {slot + 1} already has a save.\nStart a new game and overwrite it?";
            SetPage(Page.Confirm);
            return;
        }
        StartGame(slot, true);
    }

    void OpenSettings()
    {
        SetPage(Page.Settings);
        menuGroup.alpha = 0f;
        PauseMenu.OpenSettingsFromTitle(() => SetPage(Page.Menu));
    }

    static void Quit()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    // ===================== 进入游戏 =====================

    void StartGame(int slot, bool newGame)
    {
        if (page == Page.Starting) return;
        page = Page.Starting;
        if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
        menuGroup.interactable = slotsGroup.interactable = confirmGroup.interactable = false;
        StartCoroutine(StartRoutine(slot, newGame));
    }

    IEnumerator StartRoutine(int slot, bool newGame)
    {
        UiSound(Sfx.MenuStart, 0.85f);

        // 渐渐变黑
        for (float t = 0f; t < 0.7f; t += Time.unscaledDeltaTime)
        {
            SetFade(t / 0.7f);
            yield return null;
        }
        SetFade(1f);
        pressGroup.alpha = menuGroup.alpha = slotsGroup.alpha = confirmGroup.alpha = 0f;
        logo.gameObject.SetActive(false);
        backdrop.enabled = false;

        if (newGame) SaveSystem.BeginNewGame(slot);
        else if (!SaveSystem.Load(slot)) SaveSystem.BeginNewGame(slot); // 读不了就当新游戏

        if (cameraRig != null) cameraRig.SnapBehindTarget();
        Finish();
        yield return new WaitForSecondsRealtime(0.35f);

        // 从黑里亮起来
        for (float t = 0f; t < 1.2f; t += Time.unscaledDeltaTime)
        {
            SetFade(1f - t / 1.2f);
            yield return null;
        }
        Destroy(gameObject);
    }

    void SetFade(float alpha)
    {
        var c = fade.color;
        c.a = Mathf.Clamp01(alpha);
        fade.color = c;
    }

    // ===================== 界面 =====================

    void Build()
    {
        canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 90;
        var scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        gameObject.AddComponent<GraphicRaycaster>();

        backdrop = Rect("Backdrop", transform).gameObject.AddComponent<Image>();
        Stretch(backdrop.rectTransform);
        backdrop.color = Color.black;

        BuildLogo();

        // ---- 按任意键 ----
        pressGroup = Group("Press");
        var glowRect = Rect("Glow", pressGroup.transform);
        glowRect.anchoredPosition = new Vector2(0f, -250f);
        glowRect.sizeDelta = new Vector2(760f, 90f);
        pressGlow = glowRect.gameObject.AddComponent<Image>();
        pressGlow.sprite = MakeGlowSprite();
        pressGlow.raycastTarget = false;
        pressText = Label(pressGroup.transform, "PRESS ANY BUTTON", serif, 34, Gold, new Vector2(0f, -250f), new Vector2(900f, 60f));

        var footer = Label(pressGroup.transform, Subtitle, font, 20, Dim, Vector2.zero, new Vector2(1200f, 40f));
        footer.rectTransform.anchorMin = footer.rectTransform.anchorMax = new Vector2(0.5f, 0f);
        footer.rectTransform.anchoredPosition = new Vector2(0f, 70f);

        // ---- 主菜单 ----
        menuGroup = Group("Menu");
        var column = Column(menuGroup.transform, new Vector2(0f, -150f), 560f);
        continueButton = MenuButton(column, "Continue", OnContinue, menuButtons);
        loadButton = MenuButton(column, "Load Game", () => OpenSlots(false), menuButtons);
        MenuButton(column, "New Game", () => OpenSlots(true), menuButtons);
        MenuButton(column, "Settings", OpenSettings, menuButtons);
        MenuButton(column, "Quit Game", Quit, menuButtons);

        // ---- 存档位 ----
        slotsGroup = Group("Slots");
        slotsTitle = Label(slotsGroup.transform, "LOAD GAME", serif, 40, Gold, new Vector2(0f, 150f), new Vector2(1200f, 60f));

        // ---- 确认覆盖 ----
        confirmGroup = Group("Confirm");
        confirmText = Label(confirmGroup.transform, "", serif, 34, TextColor, new Vector2(0f, 20f), new Vector2(1400f, 120f));
        confirmText.horizontalOverflow = HorizontalWrapMode.Wrap;
        var confirmColumn = Column(confirmGroup.transform, new Vector2(0f, -170f), 200f);
        var confirmList = new List<Selectable>();
        MenuButton(confirmColumn, "Overwrite", () => StartGame(pendingSlot, true), confirmList);
        confirmNo = MenuButton(confirmColumn, "Cancel", () => SetPage(Page.Slots), confirmList);

        // ---- 最上面：进游戏时变黑用 ----
        fade = Rect("Fade", transform).gameObject.AddComponent<Image>();
        Stretch(fade.rectTransform);
        fade.color = new Color(0f, 0f, 0f, 0f);
        fade.raycastTarget = false;

        pressGroup.alpha = 1f;
        menuGroup.alpha = slotsGroup.alpha = confirmGroup.alpha = 0f;
    }

    /// <summary>游戏名，两边各有一条细横线</summary>
    void BuildLogo()
    {
        logo = Rect("Logo", transform);
        logoGroup = logo.gameObject.AddComponent<CanvasGroup>();
        logoGroup.blocksRaycasts = false;
        logo.sizeDelta = new Vector2(1800f, 220f);
        logo.anchoredPosition = new Vector2(0f, 60f);
        var title = Label(logo, GameTitle, serif, 150, LogoColor, Vector2.zero, new Vector2(1800f, 200f));
        var shadow = title.GetComponent<Shadow>();
        shadow.effectColor = new Color(0f, 0f, 0f, 1f);
        shadow.effectDistance = new Vector2(4f, -4f);

        float half = title.preferredWidth * 0.5f + 40f;
        var lineTexture = MakeLineTexture();
        for (int side = -1; side <= 1; side += 2)
        {
            var line = Rect("Line", logo);
            line.sizeDelta = new Vector2(520f, 2f);
            line.anchoredPosition = new Vector2(side * (half + 260f), -6f);
            var image = line.gameObject.AddComponent<RawImage>();
            image.texture = lineTexture;
            image.uvRect = side < 0 ? new UnityEngine.Rect(0f, 0f, 1f, 1f) : new UnityEngine.Rect(1f, 0f, -1f, 1f); // 越往外越淡
            image.color = new Color(LogoColor.r, LogoColor.g, LogoColor.b, 0.8f);
            image.raycastTarget = false;
        }
    }

    void BuildSlotList()
    {
        foreach (var s in slotButtons) if (s != null) Destroy(s.gameObject);
        slotButtons.Clear();
        var old = slotsGroup.transform.Find("SlotColumn");
        if (old != null) Destroy(old.gameObject);

        var column = Column(slotsGroup.transform, new Vector2(0f, -140f), 520f);
        column.name = "SlotColumn";
        for (int i = 0; i < SaveSystem.SlotCount; i++)
        {
            int slot = i;
            var data = SaveSystem.Peek(i);
            var button = SlotButton(column, slot, data, () => OnSlotChosen(slot));
            button.interactable = slotsForNewGame || data != null; // 读档时空的存档位选不了
            slotButtons.Add(button);
        }
        Spacer(column, 10f);
        slotButtons.Add(MenuButton(column, "Back", () => SetPage(Page.Menu), null));
    }

    Selectable SlotButton(RectTransform parent, int slot, SaveData data, Action onClick)
    {
        var rect = Rect($"Slot {slot + 1}", parent);
        rect.sizeDelta = new Vector2(1000f, 120f);
        var background = rect.gameObject.AddComponent<Image>();
        var button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = background;
        var colors = HighlightColors();
        colors.selectedColor = new Color(0.95f, 0.75f, 0.45f, 0.13f); // 整行亮一点就好
        colors.pressedColor = new Color(0.95f, 0.75f, 0.45f, 0.25f);
        button.colors = colors;
        button.onClick.AddListener(() => Click(onClick));

        var frame = Rect("Frame", rect);
        Stretch(frame);
        var outline = frame.gameObject.AddComponent<Outline>();
        frame.gameObject.AddComponent<Image>().color = new Color(1f, 1f, 1f, 0.03f);
        outline.effectColor = new Color(1f, 1f, 1f, 0.12f);
        outline.effectDistance = new Vector2(1f, -1f);
        frame.GetComponent<Image>().raycastTarget = false;

        var number = Label(rect, (slot + 1).ToString(), serif, 64, Dim, Vector2.zero, Vector2.zero);
        Place(number.rectTransform, 0f, 0.12f, 0f, 1f);
        number.alignment = TextAnchor.MiddleCenter;

        Text main, detail;
        if (data == null)
        {
            main = Label(rect, "Empty", serif, 36, Dim, Vector2.zero, Vector2.zero);
            Place(main.rectTransform, 0.12f, 1f, 0f, 1f);
            main.alignment = TextAnchor.MiddleLeft;
            detail = null;
        }
        else
        {
            string where = string.IsNullOrEmpty(data.location) ? "Starting Area" : data.location;
            main = Label(rect, $"Level {data.Level}     {where}", serif, 36, TextColor, Vector2.zero, Vector2.zero);
            Place(main.rectTransform, 0.12f, 1f, 0.5f, 0.9f);
            main.alignment = TextAnchor.LowerLeft;
            string boss = data.bossDefeated ? "     Warden defeated" : "";
            detail = Label(rect, $"Souls {data.souls}     Play time {SaveSystem.FormatPlayTime(data.playTime)}     {data.saved}{boss}",
                font, 22, new Color(0.7f, 0.68f, 0.62f), Vector2.zero, Vector2.zero);
            Place(detail.rectTransform, 0.12f, 1f, 0.1f, 0.5f);
            detail.alignment = TextAnchor.MiddleLeft;
        }
        var item = rect.gameObject.AddComponent<MenuItem>();
        item.label = main;
        item.normal = main.color;
        return button;
    }

    // ---------- 控件 ----------

    CanvasGroup Group(string name)
    {
        var rect = Rect(name, transform);
        Stretch(rect);
        return rect.gameObject.AddComponent<CanvasGroup>();
    }

    RectTransform Column(Transform parent, Vector2 position, float height)
    {
        var rect = Rect("Column", parent);
        rect.anchoredPosition = position;
        rect.sizeDelta = new Vector2(1000f, height);
        var layout = rect.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.childAlignment = TextAnchor.MiddleCenter;
        layout.childControlWidth = layout.childControlHeight = false;
        layout.childForceExpandWidth = layout.childForceExpandHeight = false;
        layout.spacing = 8f;
        return rect;
    }

    void Spacer(RectTransform parent, float height) => Rect("Space", parent).sizeDelta = new Vector2(10f, height);

    /// <summary>文字按钮：选中（鼠标移上去也算）时文字变金色，背后一条淡淡的光</summary>
    Selectable MenuButton(RectTransform parent, string label, Action onClick, List<Selectable> list)
    {
        var rect = Rect(label, parent);
        rect.sizeDelta = new Vector2(460f, 64f);
        var background = rect.gameObject.AddComponent<Image>();
        background.sprite = MakeGlowSprite();
        var button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = background;
        button.colors = HighlightColors();
        button.onClick.AddListener(() => Click(onClick));
        var text = Label(rect, label, serif, 38, TextColor, Vector2.zero, Vector2.zero);
        Stretch(text.rectTransform);
        var item = rect.gameObject.AddComponent<MenuItem>();
        item.label = text;
        item.normal = TextColor;
        list?.Add(button);
        return button;
    }

    Text Label(Transform parent, string content, Font withFont, int size, Color color, Vector2 position, Vector2 sizeDelta)
    {
        var rect = Rect("Text", parent);
        rect.anchoredPosition = position;
        rect.sizeDelta = sizeDelta;
        var text = rect.gameObject.AddComponent<Text>();
        text.font = withFont;
        text.fontSize = size;
        text.color = color;
        text.alignment = TextAnchor.MiddleCenter;
        text.text = content;
        text.raycastTarget = false;
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        var shadow = rect.gameObject.AddComponent<Shadow>();
        shadow.effectColor = new Color(0f, 0f, 0f, 0.8f);
        shadow.effectDistance = new Vector2(2f, -2f);
        return text;
    }

    static ColorBlock HighlightColors()
    {
        var colors = ColorBlock.defaultColorBlock;
        colors.normalColor = new Color(1f, 1f, 1f, 0f);
        colors.highlightedColor = colors.normalColor; // 鼠标移上去就会选中它，用“选中”的颜色就好（不然会亮两行）
        colors.selectedColor = new Color(0.95f, 0.75f, 0.45f, 0.28f);
        colors.pressedColor = new Color(0.95f, 0.75f, 0.45f, 0.45f);
        colors.disabledColor = new Color(1f, 1f, 1f, 0f);
        colors.fadeDuration = 0.1f;
        return colors;
    }

    static Sprite glowSprite;
    static Texture2D lineTexture;

    /// <summary>中间亮、往四周淡掉的椭圆光（按钮选中、PRESS ANY BUTTON 背后）</summary>
    static Sprite MakeGlowSprite()
    {
        if (glowSprite != null) return glowSprite;
        const int w = 128, h = 32;
        var texture = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float dx = (x + 0.5f) / w * 2f - 1f, dy = (y + 0.5f) / h * 2f - 1f;
                float a = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                texture.SetPixel(x, y, new Color(1f, 1f, 1f, a * a));
            }
        texture.Apply();
        glowSprite = Sprite.Create(texture, new UnityEngine.Rect(0, 0, w, h), new Vector2(0.5f, 0.5f));
        return glowSprite;
    }

    static Texture2D MakeLineTexture()
    {
        if (lineTexture != null) return lineTexture;
        lineTexture = new Texture2D(128, 1, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int x = 0; x < 128; x++) lineTexture.SetPixel(x, 0, new Color(1f, 1f, 1f, Mathf.Pow(x / 127f, 1.5f)));
        lineTexture.Apply();
        return lineTexture;
    }

    static RectTransform Rect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
    }

    /// <summary>按比例摆在父物体里：横向 x0~x1，纵向 y0~y1（0~1，0 是下边）</summary>
    static void Place(RectTransform rect, float x0, float x1, float y0, float y1)
    {
        rect.anchorMin = new Vector2(x0, y0);
        rect.anchorMax = new Vector2(x1, y1);
        rect.offsetMin = rect.offsetMax = Vector2.zero;
    }

    /// <summary>选中时文字变金色；鼠标移上去就选中它（鼠标和手柄用起来一样）</summary>
    class MenuItem : MonoBehaviour, ISelectHandler, IDeselectHandler, IPointerEnterHandler
    {
        public Text label;
        public Color normal;

        public void OnSelect(BaseEventData data)
        {
            if (label != null) label.color = Gold;
            if (Time.unscaledTime >= selectQuietUntil) UiSound(Sfx.UiSelect, 0.3f, UnityEngine.Random.Range(0.95f, 1.05f));
        }
        public void OnDeselect(BaseEventData data) { if (label != null) label.color = normal; }

        public void OnPointerEnter(PointerEventData data)
        {
            var selectable = GetComponent<Selectable>();
            if (selectable != null && selectable.interactable && EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(gameObject);
        }

        void OnDisable() { if (label != null) label.color = normal; }
    }
}
