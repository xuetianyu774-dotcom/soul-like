using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

/// <summary>
/// 暂停菜单：Esc（手柄 Start）打开 / 关闭。
///   Resume / Settings（音量、视角灵敏度、反转 Y 轴）/ Controls（按键说明）/ Return to Title / Quit Game
/// 开始游戏时自动生成，不需要放进场景。设置会存到 PlayerPrefs（见 GameSettings）。
/// </summary>
public class PauseMenu : MonoBehaviour
{
    /// <summary>场景里有暂停菜单（相机就不自己处理 Esc 了）</summary>
    public static bool Active => instance != null;
    /// <summary>菜单开着</summary>
    public static bool IsOpen => instance != null && instance.open;
    /// <summary>暂时不让打开菜单（比如标题画面显示时）</summary>
    public static bool Suppressed { get; set; }

    static PauseMenu instance;

    static readonly Color Panel = new Color(0.03f, 0.025f, 0.03f, 0.82f);
    static readonly Color TextColor = new Color(0.92f, 0.9f, 0.82f);
    static readonly Color Dim = new Color(0.62f, 0.6f, 0.55f);
    static readonly Color Gold = new Color(0.95f, 0.78f, 0.42f);

    Canvas canvas;
    GameObject mainPage, settingsPage, controlsPage;
    GameObject currentPage;
    Selectable firstMain, firstSettings, firstControls;
    bool open;
    Action titleBack; // 从标题画面打开的设置页：关掉时回到标题
    Font font;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    public static void Create()
    {
        if (FindAnyObjectByType<PauseMenu>() != null) return;
        new GameObject("PauseMenu").AddComponent<PauseMenu>();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        instance = null;
        Suppressed = false;
    }

    void Awake()
    {
        instance = this;
        font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        EnsureEventSystem();
        BuildUI();
        canvas.gameObject.SetActive(false);
    }

    void OnDestroy()
    {
        if (instance != this) return;
        if (open) Close();
        instance = null;
    }

    // ===================== 打开 / 关闭 =====================

    void Update()
    {
        var keyboard = Keyboard.current;
        var gamepad = Gamepad.current;
        bool menuKey = (keyboard != null && keyboard.escapeKey.wasPressedThisFrame)
            || (gamepad != null && gamepad.startButton.wasPressedThisFrame);
        bool backKey = gamepad != null && gamepad.buttonEast.wasPressedThisFrame;

        if (!open)
        {
            if (menuKey && !Suppressed) Open();
            else if (!Suppressed && Cursor.lockState != CursorLockMode.Locked && Mouse.current != null
                && Mouse.current.leftButton.wasPressedThisFrame
                && (EventSystem.current == null || !EventSystem.current.IsPointerOverGameObject()))
                LockCursor(true); // 菜单外点一下回到游戏（和以前一样）
            return;
        }

        if (menuKey || backKey) GoBack();

        // 手柄 / 键盘操作时，保证总有一个选中的按钮
        if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject == null && !MouseMovedRecently())
            SelectFirst();
    }

    bool MouseMovedRecently() => Mouse.current != null && Mouse.current.delta.ReadValue().sqrMagnitude > 0.01f;

    /// <summary>标题画面的 Settings：只显示设置页，Back 回到标题（不暂停游戏）</summary>
    public static void OpenSettingsFromTitle(Action onBack)
    {
        if (instance == null) Create();
        var menu = instance != null ? instance : FindAnyObjectByType<PauseMenu>();
        if (menu == null) { onBack?.Invoke(); return; }
        menu.titleBack = onBack ?? (() => { });
        menu.open = true;
        menu.canvas.gameObject.SetActive(true);
        menu.ShowPage(menu.settingsPage);
    }

    /// <summary>Esc / 手柄 B / Back 按钮：设置页、操作页回到主页；主页关掉菜单</summary>
    void GoBack()
    {
        if (titleBack != null)
        {
            open = false;
            GameSettings.Save();
            canvas.gameObject.SetActive(false);
            var back = titleBack;
            titleBack = null;
            back();
        }
        else if (currentPage == mainPage) Close();
        else ShowPage(mainPage);
    }

    public void Open()
    {
        if (open) return;
        open = true;
        Time.timeScale = 0f;
        InputBlocker.Paused = true;
        LockCursor(false);
        canvas.gameObject.SetActive(true);
        ShowPage(mainPage);
    }

    public void Close()
    {
        if (!open) return;
        open = false;
        Time.timeScale = 1f;
        InputBlocker.Paused = false;
        GameSettings.Save();
        canvas.gameObject.SetActive(false);
        if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
        LockCursor(true);
    }

    static void LockCursor(bool locked)
    {
        Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !locked;
    }

    void ShowPage(GameObject page)
    {
        mainPage.SetActive(page == mainPage);
        settingsPage.SetActive(page == settingsPage);
        controlsPage.SetActive(page == controlsPage);
        currentPage = page;
        SelectFirst();
    }

    void SelectFirst()
    {
        if (EventSystem.current == null) return;
        Selectable first = currentPage == settingsPage ? firstSettings : currentPage == controlsPage ? firstControls : firstMain;
        if (first != null) EventSystem.current.SetSelectedGameObject(first.gameObject);
    }

    void ReturnToTitle()
    {
        Close();
        TitleScreen.ReturnToTitle();
    }

    void Quit()
    {
        SaveSystem.SaveNow();
#if UNITY_EDITOR
        Close();
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    // ===================== 界面 =====================

    /// <summary>界面要有 EventSystem 才能点按钮、用手柄选（场景里没有就建一个）</summary>
    public static void EnsureEventSystem()
    {
        if (FindAnyObjectByType<EventSystem>() != null) return;
        var go = new GameObject("EventSystem");
        go.AddComponent<EventSystem>();
        go.AddComponent<InputSystemUIInputModule>();
        DontDestroyOnLoad(go);
    }

    void BuildUI()
    {
        var canvasGo = new GameObject("PauseCanvas");
        canvasGo.transform.SetParent(transform, false);
        canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 100;
        var scaler = canvasGo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        canvasGo.AddComponent<GraphicRaycaster>();

        // 整个画面压暗
        var shade = Rect("Shade", canvasGo.transform);
        Stretch(shade);
        shade.gameObject.AddComponent<Image>().color = Panel;

        mainPage = BuildMain(shade);
        settingsPage = BuildSettings(shade);
        controlsPage = BuildControls(shade);
    }

    GameObject BuildMain(Transform parent)
    {
        var page = Column("Main", parent, 0f);
        Label(page, "PAUSED", 64, Gold, 110f);
        Spacer(page, 30f);
        firstMain = MenuButton(page, "Resume", Close);
        MenuButton(page, "Settings", () => ShowPage(settingsPage));
        MenuButton(page, "Controls", () => ShowPage(controlsPage));
        MenuButton(page, "Return to Title", ReturnToTitle);
        MenuButton(page, "Quit Game", Quit);
        Spacer(page, 30f);
        Label(page, "Esc / Start: back to game", 22, Dim, 40f);
        return page.gameObject;
    }

    GameObject BuildSettings(Transform parent)
    {
        var page = Column("Settings", parent, 0f);
        Label(page, "SETTINGS", 56, Gold, 100f);
        Spacer(page, 10f);
        firstSettings = SliderRow(page, "Master Volume", 0f, 1f, GameSettings.MasterVolume, v => GameSettings.MasterVolume = v, Percent);
        SliderRow(page, "Music", 0f, 1.5f, GameSettings.MusicVolume, v => GameSettings.MusicVolume = v, Percent);
        SliderRow(page, "Sound Effects", 0f, 1.5f, GameSettings.SfxVolume, v => GameSettings.SfxVolume = v, Percent);
        SliderRow(page, "Ambience", 0f, 1.5f, GameSettings.AmbientVolume, v => GameSettings.AmbientVolume = v, Percent);
        SliderRow(page, "Camera Speed", 0.3f, 2.5f, GameSettings.CameraSpeed, v => GameSettings.CameraSpeed = v, v => v.ToString("0.0") + "x");
        ToggleRow(page, "Invert Camera Y", GameSettings.InvertY, v => GameSettings.InvertY = v);
        Spacer(page, 20f);
        MenuButton(page, "Reset to Default", () =>
        {
            GameSettings.ResetAll();
            Destroy(settingsPage);
            settingsPage = BuildSettings(parent);
            ShowPage(settingsPage);
        });
        MenuButton(page, "Back", GoBack);
        return page.gameObject;
    }

    GameObject BuildControls(Transform parent)
    {
        var page = Column("Controls", parent, 0f);
        Label(page, "CONTROLS", 56, Gold, 100f);
        string[,] rows =
        {
            { "",               "Keyboard / Mouse",        "Gamepad" },
            { "Move",           "W A S D",                 "Left Stick" },
            { "Camera",         "Mouse",                   "Right Stick" },
            { "Light Attack",   "Left Click",              "RB" },
            { "Heavy Attack",   "Shift + Left Click",      "RT" },
            { "Kick",           "W + Left Click",          "Forward + RB" },
            { "Guard",          "Hold Right Click",        "Hold LB" },
            { "Roll / Sprint",  "Space (tap / hold)",      "B (tap / hold)" },
            { "Heal",           "R",                       "X" },
            { "Throwing Knife", "F",                       "Y" },
            { "Lock On",        "Q / Middle Click",        "R3" },
            { "Interact",       "E",                       "A" },
            { "Pause",          "Esc",                     "Start" },
        };
        for (int r = 0; r < rows.GetLength(0); r++)
        {
            var row = Rect("Row", page);
            row.sizeDelta = new Vector2(1000f, 40f);
            Color color = r == 0 ? Dim : TextColor;
            Cell(row, rows[r, 0], 0f, 0.3f, color, TextAnchor.MiddleLeft);
            Cell(row, rows[r, 1], 0.3f, 0.68f, color, TextAnchor.MiddleLeft);
            Cell(row, rows[r, 2], 0.68f, 1f, color, TextAnchor.MiddleLeft);
        }
        Label(page, "Attack from behind to backstab. When an enemy kneels (poise broken), attack it to execute.", 22, Dim, 50f);
        Spacer(page, 10f);
        firstControls = MenuButton(page, "Back", GoBack);
        return page.gameObject;
    }

    static string Percent(float v) => Mathf.RoundToInt(v * 100f) + "%";

    // ---------- 控件 ----------

    RectTransform Column(string name, Transform parent, float y)
    {
        var rect = Rect(name, parent);
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = new Vector2(0f, y);
        rect.sizeDelta = new Vector2(1000f, 900f);
        var layout = rect.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.childAlignment = TextAnchor.MiddleCenter;
        layout.childControlWidth = false;
        layout.childControlHeight = false;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = false;
        layout.spacing = 6f;
        return rect;
    }

    Text Label(RectTransform parent, string content, int size, Color color, float height)
    {
        var rect = Rect("Label", parent);
        rect.sizeDelta = new Vector2(1000f, height);
        var text = NewText(rect, content, size, color, TextAnchor.MiddleCenter);
        return text;
    }

    void Cell(RectTransform row, string content, float from, float to, Color color, TextAnchor alignment)
    {
        var rect = Rect("Cell", row);
        rect.anchorMin = new Vector2(from, 0f);
        rect.anchorMax = new Vector2(to, 1f);
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        NewText(rect, content, 26, color, alignment);
    }

    void Spacer(RectTransform parent, float height)
    {
        var rect = Rect("Space", parent);
        rect.sizeDelta = new Vector2(10f, height);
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
        shadow.effectDistance = new Vector2(2f, -2f);
        return text;
    }

    /// <summary>文字按钮：选中时变金色，左右两边出现小横线</summary>
    Selectable MenuButton(RectTransform parent, string label, Action onClick)
    {
        var rect = Rect(label, parent);
        rect.sizeDelta = new Vector2(520f, 62f);
        var background = rect.gameObject.AddComponent<Image>();
        background.color = Color.white;
        var button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = background;
        button.colors = HighlightColors();
        button.onClick.AddListener(() => onClick());

        var textRect = Rect("Text", rect);
        Stretch(textRect);
        NewText(textRect, label, 36, TextColor, TextAnchor.MiddleCenter);
        return button;
    }

    Selectable SliderRow(RectTransform parent, string label, float min, float max, float value, Action<float> onChange, Func<float, string> format)
    {
        var row = Rect(label, parent);
        row.sizeDelta = new Vector2(900f, 58f);
        var background = row.gameObject.AddComponent<Image>();
        background.color = Color.white;

        var name = Rect("Name", row);
        name.anchorMin = new Vector2(0f, 0f); name.anchorMax = new Vector2(0.4f, 1f);
        name.offsetMin = new Vector2(24f, 0f); name.offsetMax = Vector2.zero;
        NewText(name, label, 30, TextColor, TextAnchor.MiddleLeft);

        var valueRect = Rect("Value", row);
        valueRect.anchorMin = new Vector2(0.86f, 0f); valueRect.anchorMax = new Vector2(1f, 1f);
        valueRect.offsetMin = Vector2.zero; valueRect.offsetMax = new Vector2(-16f, 0f);
        var valueText = NewText(valueRect, format(value), 28, Dim, TextAnchor.MiddleRight);

        // 滑条：底槽 + 填充 + 把手
        var area = Rect("Slider", row);
        area.anchorMin = new Vector2(0.42f, 0.5f); area.anchorMax = new Vector2(0.84f, 0.5f);
        area.sizeDelta = new Vector2(0f, 10f);
        area.anchoredPosition = Vector2.zero;
        area.gameObject.AddComponent<Image>().color = new Color(1f, 1f, 1f, 0.15f);

        var fillArea = Rect("Fill Area", area); Stretch(fillArea);
        var fill = Rect("Fill", fillArea); Stretch(fill);
        fill.gameObject.AddComponent<Image>().color = new Color(0.75f, 0.55f, 0.3f);

        var handleArea = Rect("Handle Area", area); Stretch(handleArea);
        var handle = Rect("Handle", handleArea);
        handle.sizeDelta = new Vector2(14f, 28f);
        var handleImage = handle.gameObject.AddComponent<Image>();
        handleImage.color = TextColor;

        var slider = row.gameObject.AddComponent<RowSlider>(); // 整行都能选中，左右键改值
        slider.fillRect = fill;
        slider.handleRect = handle;
        slider.targetGraphic = background;
        slider.colors = HighlightColors();
        slider.direction = Slider.Direction.LeftToRight;
        slider.minValue = min;
        slider.maxValue = max;
        slider.value = value;
        slider.onValueChanged.AddListener(v => { onChange(v); valueText.text = format(v); });

        // 鼠标点 / 拖底槽改值
        var drag = area.gameObject.AddComponent<SliderDrag>();
        drag.slider = slider;
        drag.area = area;
        return slider;
    }

    Selectable ToggleRow(RectTransform parent, string label, bool value, Action<bool> onChange)
    {
        var row = Rect(label, parent);
        row.sizeDelta = new Vector2(900f, 58f);
        var background = row.gameObject.AddComponent<Image>();
        background.color = Color.white;

        var name = Rect("Name", row);
        name.anchorMin = new Vector2(0f, 0f); name.anchorMax = new Vector2(0.6f, 1f);
        name.offsetMin = new Vector2(24f, 0f); name.offsetMax = Vector2.zero;
        NewText(name, label, 30, TextColor, TextAnchor.MiddleLeft);

        var stateRect = Rect("State", row);
        stateRect.anchorMin = new Vector2(0.6f, 0f); stateRect.anchorMax = new Vector2(1f, 1f);
        stateRect.offsetMin = Vector2.zero; stateRect.offsetMax = new Vector2(-16f, 0f);
        var state = NewText(stateRect, value ? "On" : "Off", 30, Gold, TextAnchor.MiddleRight);

        var toggle = row.gameObject.AddComponent<Toggle>();
        toggle.targetGraphic = background;
        toggle.colors = HighlightColors();
        toggle.isOn = value;
        toggle.onValueChanged.AddListener(v => { onChange(v); state.text = v ? "On" : "Off"; });
        return toggle;
    }

    static ColorBlock HighlightColors()
    {
        var colors = ColorBlock.defaultColorBlock;
        colors.normalColor = new Color(1f, 1f, 1f, 0f);
        colors.highlightedColor = new Color(0.95f, 0.78f, 0.42f, 0.18f);
        colors.selectedColor = new Color(0.95f, 0.78f, 0.42f, 0.22f);
        colors.pressedColor = new Color(0.95f, 0.78f, 0.42f, 0.35f);
        colors.disabledColor = new Color(1f, 1f, 1f, 0f);
        colors.fadeDuration = 0.08f;
        return colors;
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

    /// <summary>整行都是这个滑条：点整行只是选中它（不改值），拖底槽才改值（见 SliderDrag）</summary>
    class RowSlider : Slider
    {
        public override void OnPointerDown(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Left) Select();
        }
        public override void OnDrag(PointerEventData eventData) { }
        public override void OnInitializePotentialDrag(PointerEventData eventData) { eventData.useDragThreshold = true; }
    }

    /// <summary>鼠标在滑条底槽上按下 / 拖动时，按鼠标位置设置滑条的值</summary>
    class SliderDrag : MonoBehaviour, IPointerDownHandler, IDragHandler
    {
        public Slider slider;
        public RectTransform area;

        public void OnPointerDown(PointerEventData data) => SetFromPointer(data);
        public void OnDrag(PointerEventData data) => SetFromPointer(data);

        void SetFromPointer(PointerEventData data)
        {
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(area, data.position, data.pressEventCamera, out Vector2 local)) return;
            float t = Mathf.InverseLerp(area.rect.xMin, area.rect.xMax, local.x);
            slider.value = Mathf.Lerp(slider.minValue, slider.maxValue, t);
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(slider.gameObject);
        }
    }
}
