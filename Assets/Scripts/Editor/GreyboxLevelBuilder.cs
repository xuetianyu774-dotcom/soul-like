using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 菜单 Tools → Soul-like → Build Greybox Level：
/// 用方块（白模）在测试场地东边（X +60）搭一个小关卡，全部放在 GreyboxLevel 下面：
///   篝火房间 → 窄走廊（2 个剑士，其中一个躲在侧边凹室里）→ 大厅（巨汉）
///   → 楼梯上高台 → 高台后面的回头路 → 捷径门（只能从回头路这边开）回到篝火房间
///   大厅北边有一道雾门，里面是空的 Boss 房间。
/// 再点一次会删掉旧的 GreyboxLevel 重新搭（可以 Ctrl+Z 撤销）。
/// 搭完以后记得再点一次 Tools → Soul-like → Setup Enemy Animation，把新敌人换成骷髅。
///
/// 坐标说明：下面写的位置都是相对 GreyboxLevel 的（它放在世界坐标 (60, 0, 0)）。
/// 玩家从篝火房间往 +Z（北）走。
/// </summary>
public static class GreyboxLevelBuilder
{
    const string RootName = "GreyboxLevel";
    const string MaterialFolder = "Assets/Materials/Greybox";
    static readonly Vector3 LevelOrigin = new Vector3(60f, 0f, 0f);

    const float Wall = 0.5f;       // 墙厚
    const float StepRise = 0.25f;  // 台阶高（角色能直接走上去的高度是 0.3）
    const float StepDepth = 0.4f;  // 台阶深

    static Material floorMat, wallMat, ceilingMat, stairMat, platformMat, doorMat, fogMat, torchMat, flameMat;

    [MenuItem("Tools/Soul-like/Build Greybox Level")]
    static void Build()
    {
        LoadMaterials();

        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("Build Greybox Level");
        int undoGroup = Undo.GetCurrentGroup();

        // ---------- 删掉旧的 ----------
        var scene = EditorSceneManager.GetActiveScene();
        foreach (var go in scene.GetRootGameObjects())
        {
            if (go.name == RootName) Undo.DestroyObjectImmediate(go);
        }

        var root = new GameObject(RootName).transform;
        root.position = LevelOrigin;

        BuildBonfireRoom(root);
        BuildCorridor(root);
        BuildHall(root);
        BuildReturnPassage(root);
        BuildBossRoom(root);

        Undo.RegisterCreatedObjectUndo(root.gameObject, "Build Greybox Level");

        // ---------- 玩家放到篝火旁边 ----------
        Vector3 spawn = root.TransformPoint(new Vector3(0f, 0f, 1.5f));
        Quaternion spawnRotation = root.rotation; // 面朝北（走廊方向）
        var stats = Object.FindAnyObjectByType<PlayerStats>();
        GameObject player = stats != null ? stats.gameObject : GameObject.Find("Player");
        if (player != null)
        {
            Undo.RecordObject(player.transform, "Move Player To Greybox");
            player.transform.SetPositionAndRotation(spawn, spawnRotation);

            Camera cam = Camera.main;
            if (cam != null)
            {
                Undo.RecordObject(cam.transform, "Move Camera To Greybox");
                cam.transform.SetPositionAndRotation(spawn + spawnRotation * new Vector3(0f, 3f, -5f),
                    spawnRotation * Quaternion.Euler(15f, 0f, 0f));
            }
        }

        Undo.CollapseUndoOperations(undoGroup);
        EditorSceneManager.MarkSceneDirty(scene);
        Selection.activeGameObject = root.gameObject;
        if (SceneView.lastActiveSceneView != null) SceneView.lastActiveSceneView.FrameSelected();

        Debug.Log("[Soul-like] 白模关卡已搭好（GreyboxLevel，在 X = 60 的位置）。");
        EditorUtility.DisplayDialog("Build Greybox Level",
            "白模关卡搭好了！\n\n" +
            "接下来：\n" +
            "1. 点 Tools → Soul-like → Setup Enemy Animation，把新敌人换成骷髅\n" +
            "2. 按 Ctrl+S 保存场景\n" +
            "3. 点 Play\n\n" +
            (player != null ? "玩家已经移到篝火房间。" : "没找到玩家（Player），请先运行 Setup Test Scene。") +
            "\n想要更暗的气氛：Tools → Soul-like → Toggle Greybox Fog", "OK");
    }

    /// <summary>雾 + 暗一点的环境光。影响整个场景，再点一次恢复。</summary>
    [MenuItem("Tools/Soul-like/Toggle Greybox Fog")]
    static void ToggleFog()
    {
        bool on = !RenderSettings.fog;
        RenderSettings.fog = on;
        if (on)
        {
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.04f, 0.04f, 0.05f);
            RenderSettings.fogDensity = 0.03f;
            RenderSettings.ambientIntensity = 0.5f;
        }
        else
        {
            RenderSettings.ambientIntensity = 1f;
        }
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log(on ? "[Soul-like] 雾已打开（环境光调暗）。再点一次关掉。" : "[Soul-like] 雾已关掉。");
    }

    // ===================== 1. 篝火房间 =====================
    // x -6..6, z -6..6, 高 6。北墙通走廊，东墙是捷径门。

    static void BuildBonfireRoom(Transform root)
    {
        var room = Group(root, "1_BonfireRoom");
        const float h = 6f;

        Floor(room, "Floor", -6f, 6f, -6f, 6f);
        Ceiling(room, "Ceiling", -6f, 6f, -6f, 6f, h);
        WallX(room, "Wall_S", -6f, -6f, 6f, h);
        WallX(room, "Wall_N", 6f, -6f, 6f, h, new Vector4(-1.5f, 1.5f, 0f, 4.5f));  // 去走廊
        WallZ(room, "Wall_W", -6f, -6f, 6f, h);
        WallZ(room, "Wall_E", 6f, -6f, 6f, h, new Vector4(-1.2f, 1.2f, 0f, 3f));   // 捷径门

        // 篝火：转 180°，这样坐下时玩家在篝火北边、面朝南
        var bonfire = CreateBonfire(room, new Vector3(0f, 0f, -1.5f), Quaternion.Euler(0f, 180f, 0f));
        bonfire.name = "Bonfire_Greybox";

        Torch(room, "Torch_S", new Vector3(0f, 2.8f, -6f + Wall * 0.5f), Vector3.forward);
        Torch(room, "Torch_W", new Vector3(-6f + Wall * 0.5f, 2.8f, 3f), Vector3.right);

        var spawn = new GameObject("PlayerSpawn").transform;
        spawn.SetParent(room, false);
        spawn.localPosition = new Vector3(0f, 0f, 1.5f);
    }

    // ===================== 2. 走廊 =====================
    // x -1.5..1.5, z 6..30, 高 4.5。西边 z 21..25 有个凹室，第二个剑士躲在里面。

    static void BuildCorridor(Transform root)
    {
        var corridor = Group(root, "2_Corridor");
        const float h = 4.5f;

        Floor(corridor, "Floor", -1.5f, 1.5f, 6f, 30f);
        Ceiling(corridor, "Ceiling", -1.5f, 1.5f, 6f, 30f, h);
        WallZ(corridor, "Wall_E", 1.5f, 6f, 30f, h);
        WallZ(corridor, "Wall_W", -1.5f, 6f, 30f, h, new Vector4(21f, 25f, 0f, 3.5f));

        // 凹室
        Floor(corridor, "Alcove_Floor", -4.5f, -1.5f, 21f, 25f);
        Ceiling(corridor, "Alcove_Ceiling", -4.5f, -1.5f, 21f, 25f, 3.5f);
        WallZ(corridor, "Alcove_Wall_W", -4.5f, 21f, 25f, 3.5f);
        WallX(corridor, "Alcove_Wall_S", 21f, -4.5f, -1.5f, 3.5f);
        WallX(corridor, "Alcove_Wall_N", 25f, -4.5f, -1.5f, 3.5f);

        Torch(corridor, "Torch_1", new Vector3(1.5f - Wall * 0.5f, 2.8f, 11f), Vector3.left);
        Torch(corridor, "Torch_2", new Vector3(1.5f - Wall * 0.5f, 2.8f, 27f), Vector3.left);

        var enemies = Group(corridor, "Enemies");
        // 第一个：站在走廊中间，面朝篝火房间（离房间门口 11.5 米，在房间里不会被看见）
        Enemy(enemies, false, "Swordsman_A", new Vector3(0f, 0f, 17.5f), Vector3.back);
        // 第二个：躲在凹室里，面朝走廊，玩家走过去时从侧面杀出来
        Enemy(enemies, false, "Swordsman_B", new Vector3(-3f, 0f, 23f), Vector3.right);
    }

    // ===================== 3. 大厅 =====================
    // x -15..15, z 30..60, 高 10。东南角是高台（高 3），楼梯在高台北边。
    // 北墙中间是雾门。西北角有一块高 5 的平台，爬梯子上去。

    static void BuildHall(Transform root)
    {
        var hall = Group(root, "3_Hall");
        const float h = 10f;

        Floor(hall, "Floor", -15f, 15f, 30f, 60f);
        Ceiling(hall, "Ceiling", -15f, 15f, 30f, 60f, h);
        WallX(hall, "Wall_S", 30f, -15f, 15f, h,
            new Vector4(-1.5f, 1.5f, 0f, 4.5f),   // 走廊进来
            new Vector4(9f, 12f, 3f, 6.5f));     // 高台通往回头路
        WallX(hall, "Wall_N", 60f, -15f, 15f, 12f, new Vector4(-2f, 2f, 0f, 4.5f)); // 雾门（墙高 12，和 Boss 房一样高）
        WallZ(hall, "Wall_W", -15f, 30f, 60f, h);
        WallZ(hall, "Wall_E", 15f, 30f, 60f, h);

        // 柱子（挡视线、绕着打）
        foreach (var (name, x, z) in new[] { ("Pillar_1", -7f, 40f), ("Pillar_2", -7f, 51f), ("Pillar_3", 6f, 51f), ("Pillar_4", 4f, 44f) })
            BoxMinMax(hall, name, new Vector3(x - 0.75f, 0f, z - 0.75f), new Vector3(x + 0.75f, h, z + 0.75f), wallMat);

        // 高台 + 楼梯（楼梯从北往南爬，最上面一级接高台）
        BoxMinMax(hall, "Platform", new Vector3(8f, 0f, 30f), new Vector3(15f, 3f, 38f), platformMat);
        Stairs(hall, "Stairs_ToPlatform", 12f, 15f, 38f, +1f, 3f); // 从高台北边缘往北一级级下到地面
        Torch(hall, "Torch_Platform", new Vector3(14f, 5.5f, 30f + Wall * 0.5f), Vector3.forward);

        // 梯子：高台西侧（地面 0 → 高台 3），前面 x 5..8 留空
        LadderSpot(hall, "Ladder_Platform", new Vector3(8f, 0f, 34f), Vector3.right, 3f);

        // 西北角高 5 的平台，只能爬梯子上去；南面前方 z 46..52 留空
        BoxMinMax(hall, "Ledge_NW", new Vector3(-15f, 0f, 52f), new Vector3(-10f, 5f, 60f), platformMat);
        LadderSpot(hall, "Ladder_Ledge", new Vector3(-12.5f, 0f, 52f), Vector3.forward, 5f);

        Torch(hall, "Torch_W", new Vector3(-15f + Wall * 0.5f, 3.5f, 40f), Vector3.right);
        Torch(hall, "Torch_E", new Vector3(15f - Wall * 0.5f, 3.5f, 50f), Vector3.left);
        Torch(hall, "Torch_FogL", new Vector3(-3.5f, 3.5f, 60f - Wall * 0.5f), Vector3.back);
        Torch(hall, "Torch_FogR", new Vector3(3.5f, 3.5f, 60f - Wall * 0.5f), Vector3.back);

        var enemies = Group(hall, "Enemies");
        Enemy(enemies, true, "Brute", new Vector3(0f, 0f, 48f), Vector3.back);

        // 雾门
        BuildFogGate(hall, new Vector3(0f, 0f, 60f));
    }

    // ===================== 4. 回头路 + 捷径门 =====================
    // 从高台往南：x 9..12, z -1.5..30，高 7。先是高 3 的平地，再下楼梯到地面，
    // 走到最南头往西拐（x 6..9, z -1.5..1.5），就是篝火房间东墙的捷径门。

    static void BuildReturnPassage(Transform root)
    {
        var passage = Group(root, "4_ReturnPassage");
        const float h = 7f;

        Floor(passage, "Floor", 9f, 12f, -1.5f, 30f);
        Ceiling(passage, "Ceiling", 9f, 12f, -1.5f, 30f, h);
        WallZ(passage, "Wall_W", 9f, -1.5f, 30f, h, new Vector4(-1.5f, 1.5f, 0f, 3.5f)); // 拐进捷径门
        WallZ(passage, "Wall_E", 12f, -1.5f, 30f, h);
        WallX(passage, "Wall_S", -1.5f, 6f, 12f, h);

        // 上层平地（和高台一样高 3），接着是往南下去的楼梯
        const float upperStart = 30f - 4.8f;
        BoxMinMax(passage, "UpperFloor", new Vector3(9f, 0f, upperStart), new Vector3(12f, 3f, 30f), platformMat);
        Stairs(passage, "Stairs_Down", 9f, 12f, upperStart, -1f, 3f); // 从上层平地南边缘往南下到地面

        // 拐角小通道
        Floor(passage, "Connector_Floor", 6f, 9f, -1.5f, 1.5f);
        Ceiling(passage, "Connector_Ceiling", 6f, 9f, -1.5f, 1.5f, 3.5f);
        WallX(passage, "Connector_Wall_N", 1.5f, 6f, 9f, 3.5f);

        Torch(passage, "Torch_Top", new Vector3(12f - Wall * 0.5f, 5.5f, 27f), Vector3.left);
        Torch(passage, "Torch_Door", new Vector3(12f - Wall * 0.5f, 2.5f, 3f), Vector3.left);

        BuildShortcutDoor(passage, new Vector3(6f, 0f, 0f));
    }

    static void BuildShortcutDoor(Transform parent, Vector3 position)
    {
        // 门的 forward 指向能开门的一边（东边，回头路），开门时往西（篝火房间里）转
        var door = new GameObject("ShortcutDoor").transform;
        door.SetParent(parent, false);
        door.localPosition = position;
        door.localRotation = Quaternion.LookRotation(Vector3.right);

        const float width = 2.4f, height = 3f;
        var hinge = new GameObject("Hinge").transform;
        hinge.SetParent(door, false);
        hinge.localPosition = new Vector3(-width * 0.5f, 0f, 0f);

        Box(hinge, "Panel", new Vector3(width * 0.5f, height * 0.5f, 0f), new Vector3(width - 0.04f, height - 0.02f, 0.2f), doorMat);
        // 门把手（穿过门板，两边都看得到）
        Box(hinge, "Handle", new Vector3(width - 0.35f, 1.05f, 0f), new Vector3(0.08f, 0.08f, 0.45f), torchMat, false);

        var shortcut = door.gameObject.AddComponent<ShortcutDoor>();
        shortcut.hinge = hinge;
        shortcut.openAngle = 90f;
    }

    static void BuildFogGate(Transform parent, Vector3 position)
    {
        var gate = new GameObject("FogGate").transform;
        gate.SetParent(parent, false);
        gate.localPosition = position;
        gate.localRotation = Quaternion.identity; // forward = 北 = Boss 房

        var fog = Box(gate, "Fog", new Vector3(0f, 2.25f, 0f), new Vector3(4f, 4.5f, 0.3f), fogMat);
        fog.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;

        NewLight(gate, "FogGlow", new Vector3(0f, 2.5f, -1f), new Color(0.75f, 0.8f, 1f), 5f, 1.2f);

        var component = gate.gameObject.AddComponent<FogGate>();
        component.wall = fog.GetComponent<Collider>();
        component.width = 4f;
    }

    // ===================== 5. Boss 房间 =====================
    // x -14..14, z 60..90, 高 12。

    static void BuildBossRoom(Transform root)
    {
        var boss = Group(root, "5_BossRoom");
        const float h = 12f;

        Floor(boss, "Floor", -14f, 14f, 60f, 90f);
        Ceiling(boss, "Ceiling", -14f, 14f, 60f, 90f, h);
        WallZ(boss, "Wall_W", -14f, 60f, 90f, h);
        WallZ(boss, "Wall_E", 14f, 60f, 90f, h);
        WallX(boss, "Wall_N", 90f, -14f, 14f, h);

        Torch(boss, "Torch_1", new Vector3(-14f + Wall * 0.5f, 4f, 70f), Vector3.right);
        Torch(boss, "Torch_2", new Vector3(14f - Wall * 0.5f, 4f, 70f), Vector3.left);
        Torch(boss, "Torch_3", new Vector3(-14f + Wall * 0.5f, 4f, 84f), Vector3.right);
        Torch(boss, "Torch_4", new Vector3(14f - Wall * 0.5f, 4f, 84f), Vector3.left);

        // Boss 出生的位置
        var marker = new GameObject("BossSpawnPoint").transform;
        marker.SetParent(boss, false);
        marker.localPosition = new Vector3(0f, 0f, 80f);
        marker.localRotation = Quaternion.LookRotation(Vector3.back);

        // Boss：骨之守卫（平时散架躺着，玩家走进来才爬起来）
        var bossObject = SoulLikeSceneSetup.CreateBoss(boss, "Boss_BoneWarden", marker.position);
        bossObject.transform.rotation = marker.rotation;
        var fight = bossObject.AddComponent<BossFight>();
        fight.arena = new Bounds(boss.TransformPoint(new Vector3(0f, 6f, 75.5f)), new Vector3(27f, 12f, 28.5f));
        fight.fogGates = root.GetComponentsInChildren<FogGate>(true);

        // 打赢后出现的篝火（平时隐藏）
        var victoryBonfire = CreateBonfire(boss, new Vector3(0f, 0f, 74f), Quaternion.Euler(0f, 180f, 0f));
        victoryBonfire.name = "Bonfire_BossRoom";
        victoryBonfire.SetActive(false);
        fight.victoryObjects = new[] { victoryBonfire };
    }

    // ===================== 敌人 / 篝火 =====================

    static void Enemy(Transform parent, bool brute, string name, Vector3 localPosition, Vector3 localFacing)
    {
        Vector3 world = parent.TransformPoint(localPosition);
        var enemy = brute
            ? SoulLikeSceneSetup.CreateBrute(parent, name, world)
            : SoulLikeSceneSetup.CreateSwordsman(parent, name, world);
        enemy.transform.rotation = parent.rotation * Quaternion.LookRotation(localFacing);
    }

    /// <summary>和 Setup Test Scene 里的篝火一样，只是位置不同</summary>
    static GameObject CreateBonfire(Transform parent, Vector3 localPosition, Quaternion localRotation)
    {
        var root = new GameObject("Bonfire");
        root.transform.SetParent(parent, false);
        root.transform.localPosition = localPosition;
        root.transform.localRotation = localRotation;

        var stones = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        stones.name = "Stones";
        stones.transform.SetParent(root.transform, false);
        stones.transform.localPosition = new Vector3(0f, 0.08f, 0f);
        stones.transform.localScale = new Vector3(1.2f, 0.08f, 1.2f);
        stones.GetComponent<Renderer>().sharedMaterial = SoulLikeSceneSetup.GetOrCreateMaterial("BonfireStone", new Color(0.3f, 0.28f, 0.26f));
        Object.DestroyImmediate(stones.GetComponent<Collider>());
        stones.AddComponent<BoxCollider>();

        var sword = GameObject.CreatePrimitive(PrimitiveType.Cube);
        sword.name = "CoiledSword";
        Object.DestroyImmediate(sword.GetComponent<Collider>());
        sword.transform.SetParent(root.transform, false);
        sword.transform.localPosition = new Vector3(0f, 0.7f, 0f);
        sword.transform.localRotation = Quaternion.Euler(8f, 0f, 5f);
        sword.transform.localScale = new Vector3(0.08f, 1.3f, 0.08f);
        sword.GetComponent<Renderer>().sharedMaterial = SoulLikeSceneSetup.GetOrCreateMaterial("BonfireSword", new Color(0.2f, 0.18f, 0.16f));

        var fire = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        fire.name = "Fire";
        Object.DestroyImmediate(fire.GetComponent<Collider>());
        fire.transform.SetParent(root.transform, false);
        fire.transform.localPosition = new Vector3(0f, 0.35f, 0f);
        fire.transform.localScale = new Vector3(0.6f, 0.5f, 0.6f);
        fire.GetComponent<Renderer>().sharedMaterial = SoulLikeSceneSetup.GetOrCreateMaterial("BonfireFire", new Color(1f, 0.5f, 0.1f));

        var light = NewLight(root.transform, "FireLight", new Vector3(0f, 1f, 0f), new Color(1f, 0.55f, 0.2f), 8f, 3f);

        var bonfire = root.AddComponent<Bonfire>();
        bonfire.fireVisual = fire;
        bonfire.fireLight = light;
        return root;
    }

    // ===================== 小工具：几何体 =====================

    static Transform Group(Transform parent, string name)
    {
        var t = new GameObject(name).transform;
        t.SetParent(parent, false);
        return t;
    }

    static GameObject Box(Transform parent, string name, Vector3 localCenter, Vector3 size, Material material, bool collider = true)
    {
        var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
        box.name = name;
        box.transform.SetParent(parent, false);
        box.transform.localPosition = localCenter;
        box.transform.localScale = size;
        box.GetComponent<Renderer>().sharedMaterial = material;
        if (!collider) Object.DestroyImmediate(box.GetComponent<Collider>());
        return box;
    }

    static GameObject BoxMinMax(Transform parent, string name, Vector3 min, Vector3 max, Material material, bool collider = true)
    {
        return Box(parent, name, (min + max) * 0.5f, max - min, material, collider);
    }

    /// <summary>地板：上表面在 y = 0，往外多铺半个墙厚，和墙接上</summary>
    static void Floor(Transform parent, string name, float x0, float x1, float z0, float z1)
    {
        float m = Wall * 0.5f;
        BoxMinMax(parent, name, new Vector3(x0 - m, -0.5f, z0 - m), new Vector3(x1 + m, 0f, z1 + m), floorMat);
    }

    /// <summary>天花板：挡住太阳光，让室内暗下来（相机碰到会自动拉近）</summary>
    static void Ceiling(Transform parent, string name, float x0, float x1, float z0, float z1, float height)
    {
        float m = Wall * 0.5f;
        BoxMinMax(parent, name, new Vector3(x0 - m, height, z0 - m), new Vector3(x1 + m, height + 0.5f, z1 + m), ceilingMat);
    }

    /// <summary>东西走向的墙（在 z 处，从 x0 到 x1）。openings = (x 起, x 终, y 起, y 终)</summary>
    static void WallX(Transform parent, string name, float z, float x0, float x1, float height, params Vector4[] openings)
    {
        WallWithOpenings(parent, name, true, z, x0, x1, height, openings);
    }

    /// <summary>南北走向的墙（在 x 处，从 z0 到 z1）。openings = (z 起, z 终, y 起, y 终)</summary>
    static void WallZ(Transform parent, string name, float x, float z0, float z1, float height, params Vector4[] openings)
    {
        WallWithOpenings(parent, name, false, x, z0, z1, height, openings);
    }

    /// <summary>
    /// 一面带洞的墙：沿着墙把它按洞的边界切成几段，没洞的段整块，有洞的段只做洞下面和洞上面的部分。
    /// 两头各多伸出半个墙厚，转角处不会漏光。
    /// </summary>
    static void WallWithOpenings(Transform parent, string name, bool alongX, float at, float a0, float a1, float height, Vector4[] openings)
    {
        float m = Wall * 0.5f;
        var cuts = new List<float> { a0 - m, a1 + m };
        foreach (var o in openings)
        {
            cuts.Add(Mathf.Clamp(o.x, a0 - m, a1 + m));
            cuts.Add(Mathf.Clamp(o.y, a0 - m, a1 + m));
        }
        cuts.Sort();

        var wallGroup = Group(parent, name);
        int index = 0;
        for (int i = 0; i + 1 < cuts.Count; i++)
        {
            float s0 = cuts[i], s1 = cuts[i + 1];
            if (s1 - s0 < 0.01f) continue;
            float mid = (s0 + s1) * 0.5f;

            Vector4? hole = null;
            foreach (var o in openings)
                if (mid > o.x && mid < o.y) { hole = o; break; }

            if (hole == null)
            {
                WallPiece(wallGroup, $"Part{index++}", alongX, at, s0, s1, 0f, height);
                continue;
            }
            if (hole.Value.z > 0.01f) WallPiece(wallGroup, $"Part{index++}_Below", alongX, at, s0, s1, 0f, hole.Value.z);
            if (hole.Value.w < height - 0.01f) WallPiece(wallGroup, $"Part{index++}_Above", alongX, at, s0, s1, hole.Value.w, height);
        }
    }

    static void WallPiece(Transform parent, string name, bool alongX, float at, float s0, float s1, float y0, float y1)
    {
        float m = Wall * 0.5f;
        Vector3 min = alongX ? new Vector3(s0, y0, at - m) : new Vector3(at - m, y0, s0);
        Vector3 max = alongX ? new Vector3(s1, y1, at + m) : new Vector3(at + m, y1, s1);
        BoxMinMax(parent, name, min, max, wallMat);
    }

    /// <summary>
    /// 楼梯：在 x0..x1 之间，从平台边缘 zTop（平台高 topHeight）开始，往 outward（+1 北 / -1 南）方向一级一级降到地面。
    /// 每一级都是从地面堆上来的实心方块，下面不会有缝。紧挨平台的那一级高 topHeight - StepRise。
    /// </summary>
    static void Stairs(Transform parent, string name, float x0, float x1, float zTop, float outward, float topHeight)
    {
        var group = Group(parent, name);
        int steps = Mathf.RoundToInt(topHeight / StepRise) - 1;
        for (int k = 0; k < steps; k++)
        {
            float top = topHeight - (k + 1) * StepRise;
            float za = zTop + outward * k * StepDepth;
            float zb = zTop + outward * (k + 1) * StepDepth;
            BoxMinMax(group, $"Step{steps - k:00}", new Vector3(x0, 0f, Mathf.Min(za, zb)), new Vector3(x1, top, Mathf.Max(za, zb)), stairMat);
        }
    }

    /// <summary>梯子：baseOnWall = 墙脚的位置，intoWall = 指向墙里的方向（爬梯子时角色看的方向）</summary>
    static void LadderSpot(Transform parent, string name, Vector3 baseOnWall, Vector3 intoWall, float height)
    {
        LadderBuilder.CreateLadder(parent, name, baseOnWall, intoWall, height);
    }

    /// <summary>墙上的火把：一根短棍 + 发光的小火球 + 橙色点光源（不投影，省性能）</summary>
    static void Torch(Transform parent, string name, Vector3 onWall, Vector3 outOfWall)
    {
        var torch = new GameObject(name).transform;
        torch.SetParent(parent, false);
        torch.localPosition = onWall;
        torch.localRotation = Quaternion.LookRotation(outOfWall);

        var stick = Box(torch, "Stick", new Vector3(0f, 0f, 0.2f), new Vector3(0.08f, 0.08f, 0.45f), torchMat, false);
        stick.transform.localRotation = Quaternion.Euler(-35f, 0f, 0f);

        var flame = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        flame.name = "Flame";
        Object.DestroyImmediate(flame.GetComponent<Collider>());
        flame.transform.SetParent(torch, false);
        flame.transform.localPosition = new Vector3(0f, 0.2f, 0.38f);
        flame.transform.localScale = new Vector3(0.16f, 0.22f, 0.16f);
        var flameRenderer = flame.GetComponent<Renderer>();
        flameRenderer.sharedMaterial = flameMat;
        flameRenderer.shadowCastingMode = ShadowCastingMode.Off;

        NewLight(torch, "Light", new Vector3(0f, 0.3f, 0.7f), new Color(1f, 0.58f, 0.25f), 8f, 2.5f);
    }

    static Light NewLight(Transform parent, string name, Vector3 localPosition, Color color, float range, float intensity)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPosition;
        var light = go.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = color;
        light.range = range;
        light.intensity = intensity;
        light.shadows = LightShadows.None;
        return light;
    }

    // ===================== 材质 =====================

    static void LoadMaterials()
    {
        floorMat = GreyMaterial("GB_Floor", new Color(0.30f, 0.30f, 0.31f));
        wallMat = GreyMaterial("GB_Wall", new Color(0.42f, 0.42f, 0.43f));
        ceilingMat = GreyMaterial("GB_Ceiling", new Color(0.22f, 0.22f, 0.23f));
        stairMat = GreyMaterial("GB_Stairs", new Color(0.36f, 0.35f, 0.34f));
        platformMat = GreyMaterial("GB_Platform", new Color(0.33f, 0.32f, 0.31f));
        doorMat = GreyMaterial("GB_Door", new Color(0.30f, 0.21f, 0.14f));
        torchMat = GreyMaterial("GB_TorchStick", new Color(0.15f, 0.12f, 0.10f));

        flameMat = GreyMaterial("GB_TorchFlame", new Color(1f, 0.55f, 0.15f));
        SetEmission(flameMat, new Color(1f, 0.5f, 0.12f) * 2f);

        fogMat = GreyMaterial("GB_FogGate", new Color(0.85f, 0.88f, 0.95f, 0.35f));
        MakeTransparent(fogMat, new Color(0.85f, 0.88f, 0.95f, 0.35f));
        SetEmission(fogMat, new Color(0.35f, 0.37f, 0.42f));

        AssetDatabase.SaveAssets();
    }

    static Material GreyMaterial(string name, Color color)
    {
        string path = $"{MaterialFolder}/{name}.mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material != null) return material;

        if (!AssetDatabase.IsValidFolder("Assets/Materials")) AssetDatabase.CreateFolder("Assets", "Materials");
        if (!AssetDatabase.IsValidFolder(MaterialFolder)) AssetDatabase.CreateFolder("Assets/Materials", "Greybox");

        var shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");
        material = new Material(shader) { color = color };
        if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", 0.15f);
        AssetDatabase.CreateAsset(material, path);
        return material;
    }

    static void SetEmission(Material material, Color emission)
    {
        if (!material.HasProperty("_EmissionColor")) return;
        material.EnableKeyword("_EMISSION");
        material.SetColor("_EmissionColor", emission);
        material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        EditorUtility.SetDirty(material);
    }

    /// <summary>URP Lit 改成半透明（相当于 Inspector 里 Surface Type 选 Transparent）</summary>
    static void MakeTransparent(Material material, Color color)
    {
        SetFloatIfExists(material, "_Surface", 1f);
        SetFloatIfExists(material, "_Blend", 0f);
        SetFloatIfExists(material, "_AlphaClip", 0f);
        SetFloatIfExists(material, "_SrcBlend", (float)BlendMode.SrcAlpha);
        SetFloatIfExists(material, "_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        SetFloatIfExists(material, "_SrcBlendAlpha", (float)BlendMode.One);
        SetFloatIfExists(material, "_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
        SetFloatIfExists(material, "_ZWrite", 0f);
        SetFloatIfExists(material, "_Cull", (float)CullMode.Off);
        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.DisableKeyword("_ALPHATEST_ON");
        material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        material.SetOverrideTag("RenderType", "Transparent");
        material.renderQueue = (int)RenderQueue.Transparent;
        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
        else material.color = color;
        EditorUtility.SetDirty(material);
    }

    static void SetFloatIfExists(Material material, string property, float value)
    {
        if (material.HasProperty(property)) material.SetFloat(property, value);
    }
}
