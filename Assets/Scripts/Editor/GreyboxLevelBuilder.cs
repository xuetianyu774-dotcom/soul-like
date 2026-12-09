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
///   大厅北边有一道雾门，里面是 Boss 房间。
///   大厅往西：骨坑（深坑上的窄桥，掉下去就死，骨头堆会爬起来）→ 北边的小教堂（第二个篝火，巨汉守着）
///   → 小教堂楼上的上层走廊 → 大厅西北角的高台（爬梯子下到大厅）= 回到大厅的捷径。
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
    // 地板 / 天花板往墙里伸的长度：比半个墙厚少一点点。
    // 刚好等于半个墙厚的话，走廊天花板的端面会和隔壁房间墙的内表面在同一个平面上，
    // 显卡分不清谁在前面，画面上会出现一条锯齿状、跟着镜头乱闪的黑条（Z-fighting）。
    const float FloorInset = Wall * 0.5f - 0.02f;

    static Material floorMat, wallMat, ceilingMat, stairMat, platformMat, doorMat, fogMat, torchMat, flameMat, pickupMat;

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
        BuildPitPassage(root);
        BuildBonePit(root);
        BuildChapel(root);
        BuildUpperWalkway(root);

        // 两个方块的面叠在同一个平面上会一闪一闪（Z-fighting）：自动找出来，把小的那个面往里缩 1 厘米
        var zLog = new System.Text.StringBuilder();
        int zFixed = ZFightingFixer.Fix(root, zLog);
        if (zFixed > 0) Debug.Log($"[Soul-like] 修了 {zFixed} 处叠在一起的面：\n{zLog}");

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
            "1. 点 Tools → Soul-like → Apply Combat Update，把新敌人换成骷髅、设置招式\n" +
            "2. 点 Tools → Soul-like → Setup Hit Feel and Sound（骨头的受击声音和碎屑）\n" +
            "3. 按 Ctrl+S 保存场景\n" +
            "4. 点 Play\n\n" +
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
        WallZ(hall, "Wall_W", -15f, 30f, 60f, h,
            new Vector4(34f, 37f, 0f, 4.5f),     // 往西去骨坑
            new Vector4(55f, 58f, 5f, 8.5f));    // 西北高台 <-> 上层走廊（从小教堂过来的捷径）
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

        // 西北角高 5 的平台；西墙上的洞通往上层走廊。南面前方 z 46..52 留空
        // 梯子一开始是收起来的：要先绕骨坑 → 小教堂 → 上层走廊走一圈，从平台上把梯子踢下来，才打通捷径
        BoxMinMax(hall, "Ledge_NW", new Vector3(-15f, 0f, 52f), new Vector3(-10f, 5f, 60f), platformMat);
        LadderSpot(hall, "Ladder_Ledge", new Vector3(-12.5f, 0f, 52f), Vector3.forward, 5f).startsRaised = true;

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

        // 狂战士：守着捷径门，看到玩家从楼梯下来就吼。走廊窄，躲它的狂暴要往后（楼梯上）退
        var enemies = Group(passage, "Enemies");
        BerserkerEnemy(enemies, "Passage", new Vector3(10.5f, 0f, 9f), Vector3.forward);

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

    // ===================== 6. 去骨坑的过道 =====================
    // 大厅西墙 z 34..37 的门 → x -21..-15 的短过道 → 骨坑东边的平台。

    static void BuildPitPassage(Transform root)
    {
        var passage = Group(root, "6_PitPassage");
        const float h = 4.5f;

        Floor(passage, "Floor", -21f, -15f, 34f, 37f);
        Ceiling(passage, "Ceiling", -21f, -15f, 34f, 37f, h);
        WallX(passage, "Wall_S", 34f, -21f, -15f, h);
        WallX(passage, "Wall_N", 37f, -21f, -15f, h);
        Torch(passage, "Torch", new Vector3(-18f, 2.8f, 37f - Wall * 0.5f), Vector3.back);
    }

    // ===================== 7. 骨坑 =====================
    // x -45..-21, z 24..50, 上面高 12，下面是 14 米深的坑（坑底有死亡区域，掉下去就死）。
    // 能走的地方（高度都是 0）：
    //   东平台 x -25..-21, z 31..40（从过道进来）
    //   → 东桥（宽 1.2）往西 → 中间的石柱岛 x -38..-34, z 33..39（骨头堆）
    //   → 北桥（宽 1.2）→ 北平台 x -41..-29, z 45..50（弓箭手 + 剑士 + 骨头堆），北墙上的门进小教堂
    //   北平台的弓箭手在玩家过东桥、站在岛上时就开始放箭
    //   岛往南还有一条更窄的南桥（宽 1）→ 南边的死胡同平台（剑士守着，以后放道具）

    const float PitDepth = 14f;

    static void BuildBonePit(Transform root)
    {
        var pit = Group(root, "7_BonePit");
        const float h = 12f;
        const float x0 = -45f, x1 = -21f, z0 = 24f, z1 = 50f;

        Ceiling(pit, "Ceiling", x0, x1, z0, z1, h);
        WallZ(pit, "Wall_E", x1, z0, z1, h, new Vector4(34f, 37f, 0f, 4.5f));    // 从过道进来
        WallZ(pit, "Wall_W", x0, z0, z1, h);
        WallX(pit, "Wall_S", z0, x0, x1, h);
        WallX(pit, "Wall_N", z1, x0, x1, h, new Vector4(-37f, -33f, 0f, 4.5f));  // 小教堂的门

        // 坑壁（地面以下的墙）和坑底
        float m = Wall * 0.5f;
        var lining = Group(pit, "PitLining");
        BoxMinMax(lining, "Lining_E", new Vector3(x1 - m, -PitDepth, z0 - m), new Vector3(x1 + m, 0f, z1 + m), wallMat);
        BoxMinMax(lining, "Lining_W", new Vector3(x0 - m, -PitDepth, z0 - m), new Vector3(x0 + m, 0f, z1 + m), wallMat);
        BoxMinMax(lining, "Lining_S", new Vector3(x0 - m, -PitDepth, z0 - m), new Vector3(x1 + m, 0f, z0 + m), wallMat);
        BoxMinMax(lining, "Lining_N", new Vector3(x0 - m, -PitDepth, z1 - m), new Vector3(x1 + m, 0f, z1 + m), wallMat);
        BoxMinMax(pit, "PitBottom", new Vector3(x0, -PitDepth - 0.5f, z0), new Vector3(x1, -PitDepth, z1), floorMat);

        // 能走的地方：平台是从坑底一直立上来的石柱，桥是薄薄的石板
        var walk = Group(pit, "Walkways");
        BoxMinMax(walk, "Landing_E", new Vector3(-25f, -PitDepth, 31f), new Vector3(x1, 0f, 40f), platformMat);
        BoxMinMax(walk, "Bridge_E", new Vector3(-34f, -0.6f, 34.9f), new Vector3(-25f, 0f, 36.1f), stairMat);
        BoxMinMax(walk, "Island", new Vector3(-38f, -PitDepth, 33f), new Vector3(-34f, 0f, 39f), platformMat);
        BoxMinMax(walk, "Bridge_N", new Vector3(-36.6f, -0.6f, 39f), new Vector3(-35.4f, 0f, 45f), stairMat);
        BoxMinMax(walk, "Landing_N", new Vector3(-41f, -PitDepth, 45f), new Vector3(-29f, 0f, z1), platformMat);
        BoxMinMax(walk, "Bridge_S", new Vector3(-36.5f, -0.6f, 28f), new Vector3(-35.5f, 0f, 33f), stairMat);
        BoxMinMax(walk, "Ledge_S", new Vector3(-40f, -PitDepth, z0), new Vector3(-32f, 0f, 28f), platformMat);

        // 死亡区域：桥下 4 米以下的整个坑
        var killZone = new GameObject("KillZone");
        killZone.transform.SetParent(pit, false);
        var trigger = killZone.AddComponent<BoxCollider>();
        trigger.isTrigger = true;
        trigger.center = new Vector3((x0 + x1) * 0.5f, (-PitDepth - 4f) * 0.5f, (z0 + z1) * 0.5f);
        trigger.size = new Vector3(x1 - x0, PitDepth - 4f, z1 - z0);
        killZone.AddComponent<KillZone>();

        // 灯：坑底一团冷光（看得出有多深），墙上火把，岛上一盏小灯
        NewLight(pit, "PitGlow", new Vector3(-33f, -PitDepth + 2f, 37f), new Color(0.45f, 0.55f, 0.8f), 22f, 2f);
        NewLight(pit, "IslandLight", new Vector3(-36f, 2.2f, 36f), new Color(1f, 0.58f, 0.25f), 7f, 1.5f);
        Torch(pit, "Torch_Door", new Vector3(x1 - Wall * 0.5f, 3f, 32f), Vector3.left);
        Torch(pit, "Torch_ChapelL", new Vector3(-38.5f, 3f, z1 - Wall * 0.5f), Vector3.back);
        Torch(pit, "Torch_ChapelR", new Vector3(-31.5f, 3f, z1 - Wall * 0.5f), Vector3.back);
        Torch(pit, "Torch_S", new Vector3(-36f, 3f, z0 + Wall * 0.5f), Vector3.forward);

        var enemies = Group(pit, "Enemies");
        // 岛上的骨头堆：玩家走到东桥快到头时爬起来，在桥头打
        BonePileEnemy(enemies, "BonePile_Island", new Vector3(-36.5f, 0f, 36f), Vector3.right, 4f);
        // 北平台：弓箭手（西头，朝着桥）+ 站着的剑士 + 桥头装死的骨头堆
        ArcherEnemy(enemies, "PitN", new Vector3(-40f, 0f, 48.8f), new Vector3(0.6f, 0f, -1f));
        Enemy(enemies, false, "Swordsman_PitN", new Vector3(-31f, 0f, 47.5f), Vector3.back);
        BonePileEnemy(enemies, "BonePile_PitN", new Vector3(-38.5f, 0f, 46.5f), Vector3.right, 3.5f);
        // 南边死胡同：盾兵守着窄桥后面的平台（桥窄绕不过去：踢开它的盾，或者一直砍把盾打破）
        ShieldEnemy(enemies, "PitS", new Vector3(-36f, 0f, 25.5f), Vector3.forward);
        // 盾兵守着的奖励：回血瓶上限 +1（平台西南角）
        Pickup(pit, "Pickup_FlaskCharge", new Vector3(-39f, 0f, 24.8f), PickupReward.FlaskCharge, 1, "FLASK CAPACITY +1");
    }

    // ===================== 8. 小教堂 =====================
    // x -42..-28, z 50..70, 高 9。南门接骨坑北平台。巨汉守在门口，楼座上有弓箭手往下射，篝火在里面。
    // 东北角有高 5 的楼座（x -32..-28, z 62..70），楼梯从楼座往南下来；楼座东墙的洞通上层走廊。

    static void BuildChapel(Transform root)
    {
        var chapel = Group(root, "8_Chapel");
        const float h = 9f;

        Floor(chapel, "Floor", -42f, -28f, 50f, 70f);
        Ceiling(chapel, "Ceiling", -42f, -28f, 50f, 70f, h);
        WallZ(chapel, "Wall_W", -42f, 50f, 70f, h);
        WallZ(chapel, "Wall_E", -28f, 50f, 70f, h, new Vector4(64f, 67f, 5f, 8.5f)); // 上层走廊
        WallX(chapel, "Wall_N", 70f, -42f, -28f, h);
        // 南墙就是骨坑的北墙（已经有门了）

        // 楼座 + 楼梯 + 栏杆
        BoxMinMax(chapel, "Balcony", new Vector3(-32f, 0f, 62f), new Vector3(-28f, 5f, 70f), platformMat);
        Stairs(chapel, "Stairs_ToBalcony", -32f, -28f, 62f, -1f, 5f);
        BoxMinMax(chapel, "Balcony_Rail", new Vector3(-32.15f, 5f, 62.3f), new Vector3(-31.85f, 6f, 70f), stairMat);

        // 祭坛 + 雕像（西墙）
        BoxMinMax(chapel, "Altar", new Vector3(-42f, 0f, 60f), new Vector3(-40.5f, 1.2f, 66f), platformMat);
        BoxMinMax(chapel, "Statue", new Vector3(-41.7f, 1.2f, 62.3f), new Vector3(-40.9f, 4.2f, 63.7f), wallMat);

        // 长椅（只放在西半边，东半边留给打巨汉）
        var pews = Group(chapel, "Pews");
        for (int i = 0; i < 3; i++)
        {
            float z = 53.5f + i * 2.2f;
            BoxMinMax(pews, $"Pew_{i + 1}", new Vector3(-40f, 0f, z), new Vector3(-36.5f, 0.8f, z + 0.5f), stairMat);
        }

        // 第二个篝火：坐下时面朝祭坛
        var bonfire = CreateBonfire(chapel, new Vector3(-37.5f, 0f, 63f), Quaternion.Euler(0f, -90f, 0f));
        bonfire.name = "Bonfire_Chapel";

        Torch(chapel, "Torch_W", new Vector3(-42f + Wall * 0.5f, 3f, 56f), Vector3.right);
        Torch(chapel, "Torch_N", new Vector3(-37f, 3.5f, 70f - Wall * 0.5f), Vector3.back);
        Torch(chapel, "Torch_Balcony", new Vector3(-28f - Wall * 0.5f, 6.8f, 68.5f), Vector3.left);
        NewLight(chapel, "WindowLight", new Vector3(-35f, 7.5f, 60f), new Color(0.75f, 0.8f, 1f), 14f, 1f);

        var enemies = Group(chapel, "Enemies");
        Enemy(enemies, true, "Brute_Chapel", new Vector3(-35f, 0f, 56.5f), Vector3.back);
        // 楼座上的弓箭手：打巨汉的时候从上面射你，上楼梯去收拾它
        ArcherEnemy(enemies, "Balcony", new Vector3(-30f, 5f, 67f), new Vector3(-0.3f, 0f, -1f));
    }

    // ===================== 9. 上层走廊 =====================
    // 高度 5 的走廊：小教堂楼座往东（x -28..-18, z 64..67），再往南（x -18..-15, z 55..67），
    // 从大厅西墙上的洞（z 55..58）走到大厅西北角的高台上，爬梯子下到大厅 = 回篝火 / Boss 的捷径。

    static void BuildUpperWalkway(Transform root)
    {
        var walkway = Group(root, "9_UpperWalkway");
        const float y = 5f, top = 8.5f;
        float m = Wall * 0.5f;

        BoxMinMax(walkway, "Floor_A", new Vector3(-28f, y - 0.5f, 64f - m), new Vector3(-18f, y, 67f + m), floorMat);
        BoxMinMax(walkway, "Floor_B", new Vector3(-18f, y - 0.5f, 55f - m), new Vector3(-15f, y, 67f + m), floorMat);
        BoxMinMax(walkway, "Ceiling_A", new Vector3(-28f, top, 64f - m), new Vector3(-18f, top + 0.5f, 67f + m), ceilingMat);
        BoxMinMax(walkway, "Ceiling_B", new Vector3(-18f, top, 55f - m), new Vector3(-15f, top + 0.5f, 67f + m), ceilingMat);

        var walls = Group(walkway, "Walls");
        WallPiece(walls, "Wall_N", true, 67f, -28f, -15f + m, y - 0.5f, top);
        WallPiece(walls, "Wall_S_A", true, 64f, -28f, -18f + m, y - 0.5f, top);
        WallPiece(walls, "Wall_W_B", false, -18f, 55f - m, 64f, y - 0.5f, top);
        WallPiece(walls, "Wall_S_B", true, 55f, -18f - m, -15f, y - 0.5f, top);
        WallPiece(walls, "Wall_E_B", false, -15f, 60f, 67f + m, y - 0.5f, top);   // 大厅墙在 z 60 以北没有了，这里补上

        Torch(walkway, "Torch", new Vector3(-23f, 7.2f, 67f - Wall * 0.5f), Vector3.back);

        // 拐角处的骨头堆
        var enemies = Group(walkway, "Enemies");
        BonePileEnemy(enemies, "BonePile_Walkway", new Vector3(-16.5f, y, 65.5f), Vector3.left, 4f);
        // 窄走廊里的盾兵：面朝拐角（从小教堂过来的方向）；从大厅爬上来的话正好在它背后，可以背刺
        ShieldEnemy(enemies, "Walkway", new Vector3(-16.5f, y, 60.5f), Vector3.forward);
    }

    // ===================== 敌人 / 篝火 =====================

    static GameObject Enemy(Transform parent, bool brute, string name, Vector3 localPosition, Vector3 localFacing)
    {
        Vector3 world = parent.TransformPoint(localPosition);
        var enemy = brute
            ? SoulLikeSceneSetup.CreateBrute(parent, name, world)
            : SoulLikeSceneSetup.CreateSwordsman(parent, name, world);
        enemy.transform.rotation = parent.rotation * Quaternion.LookRotation(localFacing);
        return enemy;
    }

    /// <summary>弓箭手骷髅（名字前面自动加 Archer_，Apply Combat Update 按名字认）</summary>
    static void ArcherEnemy(Transform parent, string name, Vector3 localPosition, Vector3 localFacing)
    {
        var enemy = SoulLikeSceneSetup.CreateArcher(parent, "Archer_" + name, parent.TransformPoint(localPosition));
        enemy.transform.rotation = parent.rotation * Quaternion.LookRotation(localFacing);
    }

    /// <summary>盾兵骷髅（名字前面自动加 Shield_，Apply Combat Update 按名字认）</summary>
    static void ShieldEnemy(Transform parent, string name, Vector3 localPosition, Vector3 localFacing)
    {
        var enemy = SoulLikeSceneSetup.CreateShieldman(parent, "Shield_" + name, parent.TransformPoint(localPosition));
        enemy.transform.rotation = parent.rotation * Quaternion.LookRotation(localFacing);
    }

    /// <summary>狂战士骷髅（名字前面自动加 Berserker_，Apply Combat Update 按名字认）</summary>
    static void BerserkerEnemy(Transform parent, string name, Vector3 localPosition, Vector3 localFacing)
    {
        var enemy = SoulLikeSceneSetup.CreateBerserker(parent, "Berserker_" + name, parent.TransformPoint(localPosition));
        enemy.transform.rotation = parent.rotation * Quaternion.LookRotation(localFacing);
    }

    /// <summary>骨头堆骷髅：普通剑士 + BonePile（躺着装死，走近才爬起来）</summary>
    static void BonePileEnemy(Transform parent, string name, Vector3 localPosition, Vector3 localFacing, float wakeRange)
    {
        // 名字以 Swordsman 开头，Apply Combat Update 才会给它剑士的招式
        var enemy = Enemy(parent, false, "Swordsman_" + name, localPosition, localFacing);
        enemy.AddComponent<BonePile>().wakeRange = wakeRange;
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
        float m = FloorInset;
        BoxMinMax(parent, name, new Vector3(x0 - m, -0.5f, z0 - m), new Vector3(x1 + m, 0f, z1 + m), floorMat);
    }

    /// <summary>天花板：挡住太阳光，让室内暗下来（相机碰到会自动拉近）</summary>
    static void Ceiling(Transform parent, string name, float x0, float x1, float z0, float z1, float height)
    {
        float m = FloorInset;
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
    static Ladder LadderSpot(Transform parent, string name, Vector3 baseOnWall, Vector3 intoWall, float height)
    {
        return LadderBuilder.CreateLadder(parent, name, baseOnWall, intoWall, height);
    }

    /// <summary>地上发光的道具（ItemPickup）：一个浮动的小光球 + 灯光</summary>
    static ItemPickup Pickup(Transform parent, string name, Vector3 localPosition, PickupReward reward, int amount, string banner)
    {
        var root = new GameObject(name);
        root.transform.SetParent(parent, false);
        root.transform.localPosition = localPosition;

        var glow = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        glow.name = "Glow";
        Object.DestroyImmediate(glow.GetComponent<Collider>());
        glow.transform.SetParent(root.transform, false);
        glow.transform.localPosition = new Vector3(0f, 0.45f, 0f);
        glow.transform.localScale = Vector3.one * 0.2f;
        var renderer = glow.GetComponent<Renderer>();
        renderer.sharedMaterial = pickupMat;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        NewLight(glow.transform, "Light", Vector3.zero, new Color(1f, 0.85f, 0.55f), 4f, 2f);

        var pickup = root.AddComponent<ItemPickup>();
        pickup.reward = reward;
        pickup.amount = amount;
        pickup.bannerText = banner;
        pickup.glow = glow.transform;
        return pickup;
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
        pickupMat = GreyMaterial("GB_Pickup", new Color(1f, 0.9f, 0.65f));
        SetEmission(pickupMat, new Color(1f, 0.85f, 0.55f) * 2.5f);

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
