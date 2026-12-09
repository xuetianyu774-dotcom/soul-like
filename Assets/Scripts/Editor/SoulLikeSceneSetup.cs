using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 菜单 Tools → Soul-like → Setup Test Scene：
/// 一键在当前场景里搭好地面、障碍物、玩家和第三人称相机。
/// 已经存在的物体（按名字查找）不会重复创建，可以放心多点几次。
/// </summary>
public static class SoulLikeSceneSetup
{
    const string MaterialFolder = "Assets/Materials";

    [MenuItem("Tools/Soul-like/Setup Test Scene")]
    static void Setup()
    {
        // ---------- 地面和障碍物 ----------
        if (GameObject.Find("Ground") == null)
        {
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground";
            ground.transform.localScale = new Vector3(5f, 1f, 5f); // 50 x 50 米
            ground.GetComponent<Renderer>().sharedMaterial = GetOrCreateMaterial("Ground", new Color(0.35f, 0.38f, 0.35f));
            Undo.RegisterCreatedObjectUndo(ground, "Create Ground");

            var obstacles = new GameObject("Obstacles");
            Undo.RegisterCreatedObjectUndo(obstacles, "Create Obstacles");
            var stone = GetOrCreateMaterial("Stone", new Color(0.55f, 0.5f, 0.45f));
            CreateBox(obstacles.transform, "Pillar", new Vector3(4f, 2f, 6f), new Vector3(1.5f, 4f, 1.5f), Quaternion.identity, stone);
            CreateBox(obstacles.transform, "Wall", new Vector3(-6f, 1.5f, 8f), new Vector3(8f, 3f, 1f), Quaternion.identity, stone);
            CreateBox(obstacles.transform, "LowBox", new Vector3(-3f, 0.5f, 3f), new Vector3(2f, 1f, 2f), Quaternion.identity, stone);
            CreateBox(obstacles.transform, "Ramp", new Vector3(8f, 1f, -2f), new Vector3(3f, 0.4f, 8f), Quaternion.Euler(-15f, 0f, 0f), stone);
        }

        // ---------- 玩家 ----------
        var player = GameObject.Find("Player");
        if (player == null)
        {
            player = new GameObject("Player");
            var cc = player.AddComponent<CharacterController>();
            cc.center = new Vector3(0f, 1f, 0f);
            cc.height = 2f;
            cc.radius = 0.4f;

            var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            body.name = "Body";
            Object.DestroyImmediate(body.GetComponent<Collider>());
            body.transform.SetParent(player.transform, false);
            body.transform.localPosition = new Vector3(0f, 1f, 0f);
            body.GetComponent<Renderer>().sharedMaterial = GetOrCreateMaterial("Player", new Color(0.2f, 0.4f, 0.8f));

            // 一个小方块当“鼻子”，用来看角色朝向
            var nose = GameObject.CreatePrimitive(PrimitiveType.Cube);
            nose.name = "Nose";
            Object.DestroyImmediate(nose.GetComponent<Collider>());
            nose.transform.SetParent(body.transform, false);
            nose.transform.localPosition = new Vector3(0f, 0.4f, 0.5f);
            nose.transform.localScale = new Vector3(0.3f, 0.15f, 0.3f);
            nose.GetComponent<Renderer>().sharedMaterial = GetOrCreateMaterial("PlayerNose", new Color(0.95f, 0.8f, 0.2f));

            var controller = player.AddComponent<PlayerController>();
            controller.body = body.transform;
            Undo.RegisterCreatedObjectUndo(player, "Create Player");
        }

        // ---------- 相机 ----------
        Camera cam = Camera.main;
        if (cam == null)
        {
            var camObject = new GameObject("Main Camera");
            camObject.tag = "MainCamera";
            cam = camObject.AddComponent<Camera>();
            camObject.AddComponent<AudioListener>();
            Undo.RegisterCreatedObjectUndo(camObject, "Create Camera");
        }

        var follow = cam.GetComponent<ThirdPersonCamera>();
        if (follow == null) follow = Undo.AddComponent<ThirdPersonCamera>(cam.gameObject);
        Undo.RecordObject(follow, "Set Camera Target");
        follow.target = player.transform;

        var playerController = player.GetComponent<PlayerController>();
        if (playerController != null)
        {
            Undo.RecordObject(playerController, "Set Player Camera");
            playerController.cameraTransform = cam.transform;
        }

        Undo.RecordObject(cam.transform, "Move Camera");
        cam.transform.SetPositionAndRotation(player.transform.position + new Vector3(0f, 3f, -5f), Quaternion.Euler(15f, 0f, 0f));

        // ---------- 生命 / 体力 ----------
        var stats = player.GetComponent<PlayerStats>();
        if (stats == null) stats = Undo.AddComponent<PlayerStats>(player);

        // ---------- 锁定 ----------
        if (player.GetComponent<PlayerLockOn>() == null) Undo.AddComponent<PlayerLockOn>(player);

        // ---------- 测试用伤害区域 ----------
        if (GameObject.Find("DamageZone") == null)
            CreateDamageZone();

        // ---------- 攻击 ----------
        if (player.GetComponent<PlayerCombat>() == null)
        {
            var combat = Undo.AddComponent<PlayerCombat>(player);
            combat.weaponPivot = CreateWeapon(player.transform);
            EditorUtility.SetDirty(combat);
        }

        // ---------- 回血瓶 ----------
        if (player.GetComponent<PlayerHealing>() == null)
        {
            var healing = Undo.AddComponent<PlayerHealing>(player);
            healing.flaskVisual = CreateFlask(player.transform, healing.flaskLowPosition);
            EditorUtility.SetDirty(healing);
        }

        // ---------- 盾牌防御 ----------
        if (player.GetComponent<PlayerBlock>() == null) Undo.AddComponent<PlayerBlock>(player);

        // ---------- 魂 / 等级 ----------
        if (player.GetComponent<PlayerSouls>() == null)
        {
            var playerSouls = Undo.AddComponent<PlayerSouls>(player);
            playerSouls.bloodstainMaterial = GetOrCreateMaterial("Bloodstain", new Color(0.3f, 1f, 0.5f));
            EditorUtility.SetDirty(playerSouls);
        }

        // ---------- 篝火 ----------
        if (GameObject.Find("Bonfire") == null)
            CreateBonfire();

        // ---------- 测试用敌人 ----------
        var enemies = GameObject.Find("Enemies");
        if (enemies == null)
            enemies = CreateEnemies();
        foreach (var target in enemies.GetComponentsInChildren<LockOnTarget>(true))
        {
            if (target.GetComponent<EnemyHealth>() == null)
                Undo.AddComponent<EnemyHealth>(target.gameObject);
        }

        // ---------- 会反击的敌人 ----------
        if (GameObject.Find("Hostiles") == null)
            CreateHostiles();

        // 掉落的魂：只改还是默认值 50 的，你自己改过的不会动
        foreach (var enemyHealth in Object.FindObjectsByType<EnemyHealth>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (enemyHealth.soulReward != 50) continue;
            int reward = enemyHealth.name == "Swordsman" ? 100
                : enemyHealth.name == "Brute" ? 300
                : enemyHealth.GetComponent<EnemyAI>() == null ? 10 // 木桩
                : 50;
            if (reward == 50) continue;
            Undo.RecordObject(enemyHealth, "Set Soul Reward");
            enemyHealth.soulReward = reward;
            EditorUtility.SetDirty(enemyHealth);
        }

        // 类魂规则：会反击的敌人死了不会自己复活，要等篝火休息或玩家死亡。
        // 只改还是默认值 5 秒的，你自己在 Inspector 里改过的不会动。
        foreach (var ai in Object.FindObjectsByType<EnemyAI>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            var enemyHealth = ai.GetComponent<EnemyHealth>();
            if (enemyHealth != null && Mathf.Approximately(enemyHealth.respawnTime, 5f))
            {
                Undo.RecordObject(enemyHealth, "Disable Enemy Auto Respawn");
                enemyHealth.respawnTime = 0f;
                EditorUtility.SetDirty(enemyHealth);
            }
        }

        // ---------- 屏幕 UI ----------
        if (GameObject.Find("HUD") == null)
            CreateHUD(stats);
        var hud = Object.FindAnyObjectByType<PlayerHUD>();
        if (hud != null && hud.lockIndicator == null)
            CreateLockIndicator(hud);
        if (hud != null && hud.targetHealthBar == null)
            CreateTargetHealthBar(hud);
        if (hud != null && (hud.flaskCountText == null || hud.promptText == null || hud.bannerText == null))
            CreateHealingAndPromptUI(hud);
        if (hud != null && hud.soulsText == null)
            CreateSoulsCounter(hud);
        SetupThrowingKnives();
        if (hud != null && hud.GetComponent<LevelUpMenu>() == null)
            CreateLevelUpMenu(hud);

        EditorSceneManager.MarkSceneDirty(player.scene);
        Selection.activeGameObject = player;
        Debug.Log("[Soul-like] 测试场景已搭好。按 Ctrl+S 保存场景，然后点 Play 试试。");
    }

    static void CreateDamageZone()
    {
        var zone = GameObject.CreatePrimitive(PrimitiveType.Cube);
        zone.name = "DamageZone";
        zone.transform.position = new Vector3(0f, 0.025f, -7f);
        zone.transform.localScale = new Vector3(4f, 0.05f, 4f); // 地上一块薄薄的红色区域
        zone.GetComponent<Renderer>().sharedMaterial = GetOrCreateMaterial("Danger", new Color(0.6f, 0.05f, 0.05f));

        // 看起来很薄，但触发范围往上延伸约 2 米，保证能碰到角色
        var box = zone.GetComponent<BoxCollider>();
        box.isTrigger = true;
        box.size = new Vector3(1f, 40f, 1f);
        box.center = new Vector3(0f, 20f, 0f);

        // 加一个运动学刚体，确保触发事件一定会发出
        var body = zone.AddComponent<Rigidbody>();
        body.isKinematic = true;
        body.useGravity = false;

        zone.AddComponent<DamageZone>();
        Undo.RegisterCreatedObjectUndo(zone, "Create Damage Zone");
    }

    static Transform CreateWeapon(Transform player)
    {
        // 肩膀位置的一个空物体，剑挂在它下面；挥剑就是转动这个点
        var pivot = new GameObject("WeaponPivot").transform;
        pivot.SetParent(player, false);
        pivot.localPosition = new Vector3(0.35f, 1.3f, 0.1f);
        pivot.localRotation = Quaternion.Euler(70f, 0f, 0f);

        var sword = GameObject.CreatePrimitive(PrimitiveType.Cube);
        sword.name = "Sword";
        Object.DestroyImmediate(sword.GetComponent<Collider>());
        sword.transform.SetParent(pivot, false);
        sword.transform.localPosition = new Vector3(0f, 0f, 0.7f);
        sword.transform.localScale = new Vector3(0.08f, 0.08f, 1.2f);
        sword.GetComponent<Renderer>().sharedMaterial = GetOrCreateMaterial("Sword", new Color(0.8f, 0.8f, 0.85f));

        Undo.RegisterCreatedObjectUndo(pivot.gameObject, "Create Weapon");
        return pivot;
    }

    static Transform CreateFlask(Transform player, Vector3 localPosition)
    {
        var flask = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        flask.name = "Flask";
        Object.DestroyImmediate(flask.GetComponent<Collider>());
        flask.transform.SetParent(player, false);
        flask.transform.localPosition = localPosition;
        flask.transform.localScale = new Vector3(0.14f, 0.12f, 0.14f);
        flask.GetComponent<Renderer>().sharedMaterial = GetOrCreateMaterial("Flask", new Color(1f, 0.55f, 0.1f));
        flask.SetActive(false); // 只在喝药时出现
        Undo.RegisterCreatedObjectUndo(flask, "Create Flask");
        return flask.transform;
    }

    static void CreateBonfire()
    {
        var root = new GameObject("Bonfire");
        root.transform.position = new Vector3(3f, 0f, -3f);
        root.transform.rotation = Quaternion.Euler(0f, 180f, 0f);

        // 石头底座
        var stones = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        stones.name = "Stones";
        stones.transform.SetParent(root.transform, false);
        stones.transform.localPosition = new Vector3(0f, 0.08f, 0f);
        stones.transform.localScale = new Vector3(1.2f, 0.08f, 1.2f);
        stones.GetComponent<Renderer>().sharedMaterial = GetOrCreateMaterial("BonfireStone", new Color(0.3f, 0.28f, 0.26f));
        // 圆柱自带的胶囊碰撞体压扁后会变成一个球，换成方盒子，矮到可以直接跨过去
        Object.DestroyImmediate(stones.GetComponent<Collider>());
        stones.AddComponent<BoxCollider>();

        // 插在中间的剑
        var sword = GameObject.CreatePrimitive(PrimitiveType.Cube);
        sword.name = "CoiledSword";
        Object.DestroyImmediate(sword.GetComponent<Collider>());
        sword.transform.SetParent(root.transform, false);
        sword.transform.localPosition = new Vector3(0f, 0.7f, 0f);
        sword.transform.localRotation = Quaternion.Euler(8f, 0f, 5f);
        sword.transform.localScale = new Vector3(0.08f, 1.3f, 0.08f);
        sword.GetComponent<Renderer>().sharedMaterial = GetOrCreateMaterial("BonfireSword", new Color(0.2f, 0.18f, 0.16f));

        // 火焰（点燃后才出现）
        var fire = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        fire.name = "Fire";
        Object.DestroyImmediate(fire.GetComponent<Collider>());
        fire.transform.SetParent(root.transform, false);
        fire.transform.localPosition = new Vector3(0f, 0.35f, 0f);
        fire.transform.localScale = new Vector3(0.6f, 0.5f, 0.6f);
        fire.GetComponent<Renderer>().sharedMaterial = GetOrCreateMaterial("BonfireFire", new Color(1f, 0.5f, 0.1f));

        // 橙色点光源
        var lightObject = new GameObject("FireLight");
        lightObject.transform.SetParent(root.transform, false);
        lightObject.transform.localPosition = new Vector3(0f, 1f, 0f);
        var light = lightObject.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = new Color(1f, 0.55f, 0.2f);
        light.range = 8f;
        light.intensity = 3f;

        var bonfire = root.AddComponent<Bonfire>();
        bonfire.fireVisual = fire;
        bonfire.fireLight = light;

        Undo.RegisterCreatedObjectUndo(root, "Create Bonfire");
    }

    static void CreateHealingAndPromptUI(PlayerHUD hud)
    {
        Undo.RecordObject(hud, "Create Healing UI");

        if (hud.flaskCountText == null)
        {
            // 左下角：橙色方块代表回血瓶，旁边是数量
            var icon = NewUIObject("FlaskIcon", hud.transform);
            icon.anchorMin = icon.anchorMax = icon.pivot = Vector2.zero;
            icon.anchoredPosition = new Vector2(40f, 40f);
            icon.sizeDelta = new Vector2(44f, 44f);
            icon.gameObject.AddComponent<Image>().color = new Color(1f, 0.55f, 0.1f);
            Undo.RegisterCreatedObjectUndo(icon.gameObject, "Create Flask Icon");

            hud.flaskCountText = CreateText(hud.transform, "FlaskCount", Vector2.zero, Vector2.zero,
                new Vector2(95f, 36f), new Vector2(100f, 60f), 40, TextAnchor.MiddleLeft, Color.white);
        }

        if (hud.promptText == null)
        {
            var anchor = new Vector2(0.5f, 0f);
            hud.promptText = CreateText(hud.transform, "Prompt", anchor, anchor,
                new Vector2(0f, 180f), new Vector2(900f, 60f), 34, TextAnchor.MiddleCenter, Color.white);
            hud.promptText.gameObject.SetActive(false);
        }

        if (hud.bannerText == null)
        {
            var anchor = new Vector2(0.5f, 0.5f);
            hud.bannerText = CreateText(hud.transform, "Banner", anchor, anchor,
                new Vector2(0f, 120f), new Vector2(1400f, 160f), 96, TextAnchor.MiddleCenter, new Color(1f, 0.8f, 0.4f));
            hud.bannerText.gameObject.SetActive(false);
        }

        EditorUtility.SetDirty(hud);
    }

    /// <summary>
    /// 飞刀：主角的飞刀材质 + 左下角回血瓶上面的飞刀数量（已经有了就不重复建）。
    /// Setup Test Scene 和 Apply Combat Update 都会调用
    /// </summary>
    internal static void SetupThrowingKnives()
    {
        foreach (var combat in Object.FindObjectsByType<PlayerCombat>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            Undo.RecordObject(combat, "Setup Throwing Knives");
            if (combat.knifeBladeMaterial == null) combat.knifeBladeMaterial = GetOrCreateMaterial("KnifeBlade", new Color(0.72f, 0.73f, 0.76f));
            if (combat.knifeHandleMaterial == null) combat.knifeHandleMaterial = GetOrCreateMaterial("KnifeHandle", new Color(0.18f, 0.12f, 0.08f));
            EditorUtility.SetDirty(combat);
        }

        var hud = Object.FindAnyObjectByType<PlayerHUD>();
        if (hud == null || hud.knifeCountText != null) return;
        Undo.RecordObject(hud, "Create Knife Counter");
        // 回血瓶图标上面：一个细长的灰色方块代表飞刀（斜着放），旁边是数量
        var icon = NewUIObject("KnifeIcon", hud.transform);
        icon.anchorMin = icon.anchorMax = icon.pivot = Vector2.zero;
        icon.anchoredPosition = new Vector2(55f, 100f);
        icon.sizeDelta = new Vector2(12f, 44f);
        icon.localRotation = Quaternion.Euler(0f, 0f, -35f);
        icon.gameObject.AddComponent<Image>().color = new Color(0.78f, 0.8f, 0.85f);
        Undo.RegisterCreatedObjectUndo(icon.gameObject, "Create Knife Icon");
        hud.knifeCountText = CreateText(hud.transform, "KnifeCount", Vector2.zero, Vector2.zero,
            new Vector2(95f, 96f), new Vector2(100f, 60f), 34, TextAnchor.MiddleLeft, Color.white);
        EditorUtility.SetDirty(hud);
    }

    static void CreateSoulsCounter(PlayerHUD hud)
    {
        // 右下角：深色底框 + 魂的数量
        var anchor = new Vector2(1f, 0f);
        var box = NewUIObject("SoulsBox", hud.transform);
        box.anchorMin = box.anchorMax = box.pivot = anchor;
        box.anchoredPosition = new Vector2(-40f, 40f);
        box.sizeDelta = new Vector2(240f, 56f);
        box.gameObject.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.6f);
        Undo.RegisterCreatedObjectUndo(box.gameObject, "Create Souls Box");

        Undo.RecordObject(hud, "Create Souls Counter");
        hud.soulsText = CreateText(box, "SoulsCount", new Vector2(1f, 0.5f), new Vector2(1f, 0.5f),
            new Vector2(-16f, 0f), new Vector2(220f, 56f), 36, TextAnchor.MiddleRight, new Color(0.85f, 0.95f, 1f));
        EditorUtility.SetDirty(hud);
    }

    static void CreateLevelUpMenu(PlayerHUD hud)
    {
        var panel = NewUIObject("LevelUpPanel", hud.transform);
        panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(0.5f, 0.5f);
        panel.sizeDelta = new Vector2(700f, 560f);
        panel.gameObject.AddComponent<Image>().color = new Color(0.05f, 0.04f, 0.03f, 0.9f);
        Undo.RegisterCreatedObjectUndo(panel.gameObject, "Create Level Up Panel");

        var body = CreateText(panel, "Body", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            Vector2.zero, new Vector2(620f, 500f), 30, TextAnchor.UpperLeft, Color.white);
        body.supportRichText = true;
        body.horizontalOverflow = HorizontalWrapMode.Wrap;
        body.verticalOverflow = VerticalWrapMode.Overflow;
        panel.gameObject.SetActive(false);

        var menu = Undo.AddComponent<LevelUpMenu>(hud.gameObject);
        menu.panel = panel.gameObject;
        menu.bodyText = body;
        EditorUtility.SetDirty(menu);
    }

    static Text CreateText(Transform parent, string name, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size,
        int fontSize, TextAnchor alignment, Color color)
    {
        var rect = NewUIObject(name, parent);
        rect.anchorMin = rect.anchorMax = anchor;
        rect.pivot = pivot;
        rect.anchoredPosition = position;
        rect.sizeDelta = size;

        var text = rect.gameObject.AddComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize = fontSize;
        text.alignment = alignment;
        text.color = color;
        text.raycastTarget = false;
        text.horizontalOverflow = HorizontalWrapMode.Overflow;

        var outline = rect.gameObject.AddComponent<Outline>(); // 黑色描边，亮背景上也看得清
        outline.effectColor = new Color(0f, 0f, 0f, 0.8f);

        Undo.RegisterCreatedObjectUndo(rect.gameObject, "Create " + name);
        return text;
    }

    static void CreateHostiles()
    {
        var parent = new GameObject("Hostiles");
        CreateSwordsman(parent.transform, "Swordsman", new Vector3(-12f, 0f, -10f));
        CreateBrute(parent.transform, "Brute", new Vector3(12f, 0f, -12f));
        Undo.RegisterCreatedObjectUndo(parent, "Create Hostiles");
    }

    /// <summary>
    /// 剑士：快、招式多、容易被打出硬直。
    /// 别的工具（比如 Build Greybox Level）也用这个，保证数值一样。创建后会面朝世界原点，需要的话自己改朝向。
    /// </summary>
    internal static GameObject CreateSwordsman(Transform parent, string name, Vector3 position)
    {
        var swordsman = CreateHostile(parent, name, position, 1f,
            GetOrCreateMaterial("Swordsman", new Color(0.25f, 0.27f, 0.32f)));
        var health = swordsman.GetComponent<EnemyHealth>();
        health.maxHealth = 100f;
        health.soulReward = 100;
        health.respawnTime = 0f; // 类魂规则：死了不会自己复活，要等篝火休息或玩家死亡
        var swordsmanAI = swordsman.GetComponent<EnemyAI>();
        swordsmanAI.moveSpeed = 3.5f;
        swordsmanAI.poise = 35f;
        EnemyMovesets.ApplySwordsman(swordsmanAI); // 招式表在 EnemyMovesets.cs
        return swordsman;
    }

    /// <summary>弓箭手：血少、怕近身，离远了射箭；名字要以 Archer 开头（Apply Combat Update 按名字认）</summary>
    internal static GameObject CreateArcher(Transform parent, string name, Vector3 position)
    {
        var archer = CreateHostile(parent, name, position, 1f,
            GetOrCreateMaterial("Archer", new Color(0.3f, 0.3f, 0.22f)));
        var health = archer.GetComponent<EnemyHealth>();
        health.maxHealth = 70f;
        health.soulReward = 120;
        health.respawnTime = 0f;
        var archerAI = archer.GetComponent<EnemyAI>();
        archerAI.poise = 25f;
        archer.AddComponent<EnemyArcher>();
        EnemyMovesets.ApplyArcher(archerAI);
        return archer;
    }

    /// <summary>盾兵：举着盾、血厚，正面砍会被挡住；名字要以 Shield 开头（Apply Combat Update 按名字认）</summary>
    internal static GameObject CreateShieldman(Transform parent, string name, Vector3 position)
    {
        var shieldman = CreateHostile(parent, name, position, 1f,
            GetOrCreateMaterial("Shieldman", new Color(0.28f, 0.3f, 0.28f)));
        var health = shieldman.GetComponent<EnemyHealth>();
        health.maxHealth = 130f;
        health.soulReward = 150;
        health.respawnTime = 0f;
        var shieldAI = shieldman.GetComponent<EnemyAI>();
        shieldAI.poise = 45f;
        shieldman.AddComponent<EnemyShield>();
        EnemyMovesets.ApplyShieldman(shieldAI);
        return shieldman;
    }

    /// <summary>狂战士：平时脆，怒吼后狂暴连砍；名字要以 Berserker 开头（Apply Combat Update 按名字认）</summary>
    internal static GameObject CreateBerserker(Transform parent, string name, Vector3 position)
    {
        var berserker = CreateHostile(parent, name, position, 1f,
            GetOrCreateMaterial("Berserker", new Color(0.4f, 0.18f, 0.14f)));
        var health = berserker.GetComponent<EnemyHealth>();
        health.maxHealth = 120f;
        health.soulReward = 200;
        health.respawnTime = 0f;
        var berserkerAI = berserker.GetComponent<EnemyAI>();
        berserkerAI.poise = 30f;
        berserker.AddComponent<EnemyBerserker>();
        EnemyMovesets.ApplyBerserker(berserkerAI);
        return berserker;
    }

    /// <summary>巨汉：慢、血厚、伤害高、范围大、几乎打不出硬直</summary>
    internal static GameObject CreateBrute(Transform parent, string name, Vector3 position)
    {
        var brute = CreateHostile(parent, name, position, 1.4f,
            GetOrCreateMaterial("Brute", new Color(0.35f, 0.2f, 0.1f)));
        var health = brute.GetComponent<EnemyHealth>();
        health.maxHealth = 220f;
        health.soulReward = 300;
        health.respawnTime = 0f;
        var bruteAI = brute.GetComponent<EnemyAI>();
        bruteAI.moveSpeed = 2.5f;
        bruteAI.turnSpeed = 5f;
        bruteAI.windupTurnSpeed = 2f;
        bruteAI.poise = 90f;
        bruteAI.staggerDuration = 0.8f;
        bruteAI.attackRange = 3f;
        bruteAI.stopDistance = 2.2f;
        bruteAI.reach = 2.6f;
        bruteAI.width = 3f;
        bruteAI.knockback = 9f;
        bruteAI.minAttackCooldown = 1.8f;
        bruteAI.maxAttackCooldown = 3f;
        EnemyMovesets.ApplyBrute(bruteAI);
        return brute;
    }

    /// <summary>Boss：两倍大的骷髅，血厚、韧性高、不能背刺。招式见 EnemyMovesets.ApplyBoss，战斗流程见 BossFight</summary>
    internal static GameObject CreateBoss(Transform parent, string name, Vector3 position)
    {
        var boss = CreateHostile(parent, name, position, 2f,
            GetOrCreateMaterial("Boss", new Color(0.45f, 0.42f, 0.38f)));
        var health = boss.GetComponent<EnemyHealth>();
        health.maxHealth = 900f;
        health.soulReward = 3000;
        health.respawnTime = 0f;
        var ai = boss.GetComponent<EnemyAI>();
        ai.detectRange = 40f;
        ai.viewAngle = 360f;
        ai.loseRange = 60f;
        ai.moveSpeed = 2.6f;
        ai.runDistance = 7f;
        ai.runSpeedMultiplier = 1.8f;
        ai.turnSpeed = 5f;
        ai.windupTurnSpeed = 2.5f;
        ai.poise = 150f;
        ai.staggerDuration = 0.8f;
        ai.attackRange = 4.2f;
        ai.stopDistance = 3f;
        ai.reach = 3.4f;
        ai.width = 3.6f;
        ai.knockback = 10f;
        ai.minAttackCooldown = 1.2f;
        ai.maxAttackCooldown = 2.2f;
        ai.canBeBackstabbed = false;
        EnemyMovesets.ApplyBoss(ai);
        return boss;
    }

    static GameObject CreateHostile(Transform parent, string name, Vector3 position, float scale, Material material)
    {
        // 根物体在脚底，跟玩家结构一样
        var root = new GameObject(name);
        root.transform.SetParent(parent, false);
        root.transform.position = position;
        if (position.sqrMagnitude > 0.001f)
            root.transform.rotation = Quaternion.LookRotation(-new Vector3(position.x, 0f, position.z).normalized); // 面朝场地中间
        root.transform.localScale = Vector3.one * scale;

        var cc = root.AddComponent<CharacterController>();
        cc.center = new Vector3(0f, 1f, 0f);
        cc.height = 2f;
        cc.radius = 0.4f;

        var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        body.name = "Body";
        Object.DestroyImmediate(body.GetComponent<Collider>());
        body.transform.SetParent(root.transform, false);
        body.transform.localPosition = new Vector3(0f, 1f, 0f);
        body.GetComponent<Renderer>().sharedMaterial = material;

        // 发光的“眼睛”，看得出敌人朝哪边
        var eyes = GameObject.CreatePrimitive(PrimitiveType.Cube);
        eyes.name = "Eyes";
        Object.DestroyImmediate(eyes.GetComponent<Collider>());
        eyes.transform.SetParent(body.transform, false);
        eyes.transform.localPosition = new Vector3(0f, 0.45f, 0.45f);
        eyes.transform.localScale = new Vector3(0.5f, 0.08f, 0.15f);
        eyes.GetComponent<Renderer>().sharedMaterial = GetOrCreateMaterial("EnemyEyes", new Color(1f, 0.2f, 0.1f));

        var pivot = new GameObject("WeaponPivot").transform;
        pivot.SetParent(root.transform, false);
        pivot.localPosition = new Vector3(0.35f, 1.3f, 0.1f);
        pivot.localRotation = Quaternion.Euler(70f, 0f, 0f);

        var sword = GameObject.CreatePrimitive(PrimitiveType.Cube);
        sword.name = "Sword";
        Object.DestroyImmediate(sword.GetComponent<Collider>());
        sword.transform.SetParent(pivot, false);
        sword.transform.localPosition = new Vector3(0f, 0f, 0.7f);
        sword.transform.localScale = new Vector3(0.1f, 0.1f, 1.2f);
        sword.GetComponent<Renderer>().sharedMaterial = GetOrCreateMaterial("EnemySword", new Color(0.45f, 0.45f, 0.5f));

        var lockTarget = root.AddComponent<LockOnTarget>();
        lockTarget.lockPointOffset = new Vector3(0f, 1.3f * scale, 0f);
        root.AddComponent<EnemyHealth>();
        var ai = root.AddComponent<EnemyAI>();
        ai.weaponPivot = pivot;
        ai.weaponRenderer = sword.GetComponent<Renderer>();
        ai.eyeHeight = 1.6f * scale;
        return root;
    }

    static void CreateTargetHealthBar(PlayerHUD hud)
    {
        var bar = CreateBar(hud.transform, "TargetHealthBar", Vector2.zero, new Vector2(120f, 8f),
            new Color(0.7f, 0.08f, 0.08f), new Color(0.9f, 0.75f, 0.2f));
        var rect = (RectTransform)bar.transform;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f); // 以中心定位，跟着敌人走
        bar.gameObject.SetActive(false);
        Undo.RegisterCreatedObjectUndo(bar.gameObject, "Create Target Health Bar");

        Undo.RecordObject(hud, "Assign Target Health Bar");
        hud.targetHealthBar = bar;
        EditorUtility.SetDirty(hud);
    }

    static GameObject CreateEnemies()
    {
        var parent = new GameObject("Enemies");
        var material = GetOrCreateMaterial("Enemy", new Color(0.55f, 0.12f, 0.18f));
        CreateDummy(parent.transform, "Dummy_A", new Vector3(0f, 1f, 8f), material, false);
        CreateDummy(parent.transform, "Dummy_BehindWall", new Vector3(-5f, 1f, 11f), material, false); // 被墙挡住，用来测试视线检测
        CreateDummy(parent.transform, "Dummy_Moving", new Vector3(6f, 1f, 12f), material, true);
        Undo.RegisterCreatedObjectUndo(parent, "Create Enemies");
        return parent;
    }

    static void CreateDummy(Transform parent, string name, Vector3 position, Material material, bool moving)
    {
        var dummy = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        dummy.name = name;
        dummy.transform.SetParent(parent, false);
        dummy.transform.position = position;
        dummy.GetComponent<Renderer>().sharedMaterial = material;
        dummy.AddComponent<LockOnTarget>();
        if (moving) dummy.AddComponent<DummyMover>();
    }

    static void CreateLockIndicator(PlayerHUD hud)
    {
        // 一个白色小菱形
        var marker = NewUIObject("LockIndicator", hud.transform);
        marker.sizeDelta = new Vector2(16f, 16f);
        marker.localRotation = Quaternion.Euler(0f, 0f, 45f);
        var image = marker.gameObject.AddComponent<Image>();
        image.color = new Color(1f, 1f, 1f, 0.9f);
        image.raycastTarget = false;
        marker.gameObject.SetActive(false);
        Undo.RegisterCreatedObjectUndo(marker.gameObject, "Create Lock Indicator");

        Undo.RecordObject(hud, "Assign Lock Indicator");
        hud.lockIndicator = marker;
        EditorUtility.SetDirty(hud);
    }

    static void CreateHUD(PlayerStats stats)
    {
        var hudObject = new GameObject("HUD", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        hudObject.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
        var scaler = hudObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        var hud = hudObject.AddComponent<PlayerHUD>();
        hud.stats = stats;
        hud.healthBar = CreateBar(hudObject.transform, "HealthBar", new Vector2(40f, -40f), new Vector2(420f, 22f),
            new Color(0.7f, 0.08f, 0.08f), new Color(0.9f, 0.75f, 0.2f));
        hud.staminaBar = CreateBar(hudObject.transform, "StaminaBar", new Vector2(40f, -70f), new Vector2(320f, 14f),
            new Color(0.2f, 0.6f, 0.25f), null);
        hud.deathScreen = CreateDeathScreen(hudObject.transform);

        Undo.RegisterCreatedObjectUndo(hudObject, "Create HUD");
    }

    static StatBar CreateBar(Transform parent, string name, Vector2 position, Vector2 size, Color fillColor, Color? trailColor)
    {
        // 背景：固定在屏幕左上角
        var background = NewUIObject(name, parent);
        background.anchorMin = background.anchorMax = background.pivot = new Vector2(0f, 1f);
        background.anchoredPosition = position;
        background.sizeDelta = size;
        background.gameObject.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.6f);

        var bar = background.gameObject.AddComponent<StatBar>();
        if (trailColor.HasValue)
            bar.trail = CreateFill(background, "Trail", trailColor.Value);
        bar.fill = CreateFill(background, "Fill", fillColor);
        return bar;
    }

    static RectTransform CreateFill(RectTransform parent, string name, Color color)
    {
        var rect = NewUIObject(name, parent);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        rect.gameObject.AddComponent<Image>().color = color;
        return rect;
    }

    static GameObject CreateDeathScreen(Transform parent)
    {
        var overlay = NewUIObject("DeathScreen", parent);
        overlay.anchorMin = Vector2.zero;
        overlay.anchorMax = Vector2.one;
        overlay.offsetMin = overlay.offsetMax = Vector2.zero;
        overlay.gameObject.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.55f);

        var label = NewUIObject("Text", overlay);
        label.anchorMin = Vector2.zero;
        label.anchorMax = Vector2.one;
        label.offsetMin = label.offsetMax = Vector2.zero;
        var text = label.gameObject.AddComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.text = "YOU DIED";
        text.fontSize = 110;
        text.alignment = TextAnchor.MiddleCenter;
        text.color = new Color(0.65f, 0.08f, 0.08f);

        overlay.gameObject.SetActive(false);
        return overlay.gameObject;
    }

    static RectTransform NewUIObject(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        var rect = (RectTransform)go.transform;
        rect.SetParent(parent, false);
        return rect;
    }

    static void CreateBox(Transform parent, string name, Vector3 position, Vector3 scale, Quaternion rotation, Material material)
    {
        var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
        box.name = name;
        box.transform.SetParent(parent, false);
        box.transform.SetPositionAndRotation(position, rotation);
        box.transform.localScale = scale;
        box.GetComponent<Renderer>().sharedMaterial = material;
    }

    internal static Material GetOrCreateMaterial(string name, Color color)
    {
        string path = $"{MaterialFolder}/{name}.mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material != null) return material;

        if (!AssetDatabase.IsValidFolder(MaterialFolder))
            AssetDatabase.CreateFolder("Assets", "Materials");

        var shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");
        material = new Material(shader) { color = color };
        AssetDatabase.CreateAsset(material, path);
        return material;
    }
}
