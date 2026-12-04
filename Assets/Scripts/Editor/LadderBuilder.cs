using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 梯子的编辑器工具。
///   GameObject → Soul-like → Ladder：在选中物体的位置（没选就在场景视图中心）放一个 3 米高的梯子
///   Tools → Soul-like → Rebuild Ladder Visuals：改了梯子的 Height 以后点一下，按新高度重新生成竖杆和横档
/// 梯子物体放在墙脚，蓝色箭头指向墙里。外观只是装饰（没有碰撞），能不能爬由 Ladder 脚本决定。
/// </summary>
public static class LadderBuilder
{
    const string VisualName = "Visual";
    const float RailSpacing = 0.5f;   // 两根竖杆之间的距离
    const float RungStep = 0.3f;      // 横档间距
    const float HandrailAbove = 1.0f; // 竖杆比平台高出多少（上下梯子时好扶）
    const float WallGap = 0.12f;      // 梯子离墙多远

    /// <summary>在 parent 下面建一个梯子。baseOnWall = 墙脚的位置（本地坐标），intoWall = 指向墙里的方向</summary>
    internal static Ladder CreateLadder(Transform parent, string name, Vector3 baseOnWall, Vector3 intoWall, float height)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = baseOnWall;
        go.transform.localRotation = Quaternion.LookRotation(intoWall);
        var ladder = go.AddComponent<Ladder>();
        ladder.height = height;
        BuildVisual(ladder);
        return ladder;
    }

    /// <summary>按梯子的高度重新生成竖杆和横档</summary>
    internal static void BuildVisual(Ladder ladder)
    {
        var old = ladder.transform.Find(VisualName);
        if (old != null) Object.DestroyImmediate(old.gameObject);

        var visual = new GameObject(VisualName).transform;
        visual.SetParent(ladder.transform, false);
        var wood = SoulLikeSceneSetup.GetOrCreateMaterial("LadderWood", new Color(0.36f, 0.24f, 0.14f));

        float h = Mathf.Max(0.5f, ladder.height);
        float railHeight = h + HandrailAbove;
        foreach (float x in new[] { -RailSpacing * 0.5f, RailSpacing * 0.5f })
            Part(visual, "Rail", new Vector3(x, railHeight * 0.5f, -WallGap), new Vector3(0.07f, railHeight, 0.07f), wood);

        int rungs = Mathf.FloorToInt((h - 0.1f) / RungStep);
        for (int i = 1; i <= rungs; i++)
            Part(visual, "Rung_" + i, new Vector3(0f, i * RungStep, -WallGap), new Vector3(RailSpacing, 0.045f, 0.05f), wood);
    }

    static void Part(Transform parent, string name, Vector3 localPosition, Vector3 size, Material material)
    {
        var part = GameObject.CreatePrimitive(PrimitiveType.Cube);
        part.name = name;
        Object.DestroyImmediate(part.GetComponent<Collider>()); // 只是装饰，不挡人
        part.transform.SetParent(parent, false);
        part.transform.localPosition = localPosition;
        part.transform.localScale = size;
        var renderer = part.GetComponent<Renderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.On;
    }

    [MenuItem("Tools/Soul-like/Rebuild Ladder Visuals")]
    static void RebuildAll()
    {
        int count = 0;
        foreach (var ladder in Object.FindObjectsByType<Ladder>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (EditorUtility.IsPersistent(ladder)) continue;
            Undo.RegisterFullObjectHierarchyUndo(ladder.gameObject, "Rebuild Ladder Visuals");
            // 旧版本的默认值（爬太快、离梯子太远）换成新的；自己改过的不动
            if (Mathf.Approximately(ladder.climbSpeed, 2f)) ladder.climbSpeed = 1f;
            if (Mathf.Approximately(ladder.slideSpeed, 6f)) ladder.slideSpeed = 5f;
            if (Mathf.Approximately(ladder.standOffset, 0.55f) || Mathf.Approximately(ladder.standOffset, 0.6f)) ladder.standOffset = 0.5f;
            BuildVisual(ladder);
            count++;
        }
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        EditorUtility.DisplayDialog("Rebuild Ladder Visuals", $"重新生成了 {count} 个梯子的外观。", "OK");
    }

    [MenuItem("GameObject/Soul-like/Ladder", false, 10)]
    static void CreateFromMenu(MenuCommand command)
    {
        var context = command.context as GameObject;
        Vector3 position;
        if (context != null) position = context.transform.position;
        else if (SceneView.lastActiveSceneView != null) position = SceneView.lastActiveSceneView.pivot;
        else position = Vector3.zero;

        var ladder = CreateLadder(null, "Ladder", position, Vector3.forward, 3f);
        Undo.RegisterCreatedObjectUndo(ladder.gameObject, "Create Ladder");
        Selection.activeGameObject = ladder.gameObject;
    }
}
