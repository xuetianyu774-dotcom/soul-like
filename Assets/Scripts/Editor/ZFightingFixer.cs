using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 自动修“两个面叠在一起闪烁”（Z-fighting）：
/// 白模关卡全是方块拼的，两个方块的面刚好在同一个平面上、朝同一个方向、又有重叠的部分时，
/// 显卡分不清哪个在前面，画面就会一闪一闪。
/// 这里把所有方块两两比较，找到这种面，就把小的那个面往自己里面缩 1 厘米（藏到另一个方块里，看不出来）。
///
/// Build Greybox Level 最后会自动运行；也可以用菜单 Tools → Soul-like → Fix Z-Fighting 对现有关卡再跑一次。
/// </summary>
public static class ZFightingFixer
{
    const float PlaneTolerance = 0.004f; // 两个面相差不到 4 毫米就算在同一个平面
    const float MinOverlap = 0.02f;      // 重叠部分两边都超过 2 厘米才算（只是边碰边的不算）
    const float Inset = 0.01f;           // 往里缩 1 厘米

    class Box
    {
        public Transform transform;
        public Vector3 min, max;
    }

    [MenuItem("Tools/Soul-like/Fix Z-Fighting")]
    static void FixMenu()
    {
        var root = GameObject.Find("GreyboxLevel");
        if (root == null)
        {
            EditorUtility.DisplayDialog("Fix Z-Fighting", "场景里找不到 GreyboxLevel。先运行 Tools → Soul-like → Build Greybox Level。", "OK");
            return;
        }
        var log = new StringBuilder();
        int count = Fix(root.transform, log, true);
        Debug.Log("[Soul-like] Fix Z-Fighting:\n" + log);
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(root.scene);
        EditorUtility.DisplayDialog("Fix Z-Fighting",
            count > 0 ? $"修好了 {count} 处叠在一起的面（详细列表在 Console）。\n记得按 Ctrl+S 保存。" : "没有找到叠在一起的面。", "OK");
    }

    /// <summary>修 root 下面所有方块之间叠在一起的面，返回修了几处</summary>
    internal static int Fix(Transform root, StringBuilder log, bool recordUndo = false)
    {
        var boxes = Collect(root);
        int total = 0;
        for (int pass = 0; pass < 4; pass++) // 缩了以后可能又和别的面叠上，多跑几遍
        {
            int fixedThisPass = 0;
            for (int i = 0; i < boxes.Count; i++)
            {
                for (int j = i + 1; j < boxes.Count; j++)
                {
                    Box a = boxes[i], b = boxes[j];
                    if (!Touching(a, b)) continue;
                    for (int axis = 0; axis < 3; axis++)
                    {
                        for (int side = 0; side < 2; side++)
                        {
                            float planeA = side == 1 ? a.max[axis] : a.min[axis];
                            float planeB = side == 1 ? b.max[axis] : b.min[axis];
                            if (Mathf.Abs(planeA - planeB) > PlaneTolerance) continue;
                            if (!FacesOverlap(a, b, axis)) continue;

                            // 缩面积小的那个（它的面大部分都藏在大的那个里面）；太薄的方块不缩
                            Box shrink = FaceArea(a, axis) <= FaceArea(b, axis) ? a : b;
                            if (shrink.max[axis] - shrink.min[axis] < Inset * 3f) shrink = shrink == a ? b : a;
                            if (shrink.max[axis] - shrink.min[axis] < Inset * 3f) continue;

                            if (side == 1) shrink.max[axis] -= Inset;
                            else shrink.min[axis] += Inset;
                            Apply(shrink, recordUndo);
                            fixedThisPass++;
                            Box other = shrink == a ? b : a;
                            log?.AppendLine($"{Path(shrink.transform)}  ({"XYZ"[axis]}{(side == 1 ? "+" : "-")} face, overlapped {Path(other.transform)})");
                        }
                    }
                }
            }
            total += fixedThisPass;
            if (fixedThisPass == 0) break;
        }
        return total;
    }

    /// <summary>root 下面所有方正摆放（没有斜着转）的方块。梯子不算（梯子的模型会动）</summary>
    static List<Box> Collect(Transform root)
    {
        var list = new List<Box>();
        foreach (var filter in root.GetComponentsInChildren<MeshFilter>(true))
        {
            if (filter.sharedMesh == null || filter.sharedMesh.name != "Cube") continue;
            var renderer = filter.GetComponent<Renderer>();
            if (renderer == null) continue;
            if (filter.GetComponentInParent<Ladder>(true) != null) continue;
            if (filter.GetComponentInParent<EnemyHealth>(true) != null) continue; // 敌人身上的东西不动
            Transform t = filter.transform;
            if (!AxisAligned(t)) continue;

            Vector3 min = Vector3.positiveInfinity, max = Vector3.negativeInfinity;
            for (int c = 0; c < 8; c++)
            {
                var corner = new Vector3((c & 1) == 0 ? -0.5f : 0.5f, (c & 2) == 0 ? -0.5f : 0.5f, (c & 4) == 0 ? -0.5f : 0.5f);
                Vector3 p = t.TransformPoint(corner);
                min = Vector3.Min(min, p);
                max = Vector3.Max(max, p);
            }
            list.Add(new Box { transform = t, min = min, max = max });
        }
        return list;
    }

    static bool AxisAligned(Transform t)
    {
        foreach (var axis in new[] { t.right, t.up, t.forward })
        {
            float m = Mathf.Max(Mathf.Abs(axis.x), Mathf.Abs(axis.y), Mathf.Abs(axis.z));
            if (m < 0.9999f) return false;
        }
        return true;
    }

    static bool Touching(Box a, Box b)
    {
        for (int k = 0; k < 3; k++)
            if (a.max[k] < b.min[k] - PlaneTolerance || b.max[k] < a.min[k] - PlaneTolerance) return false;
        return true;
    }

    /// <summary>两个面（法线是 axis）在另外两个方向上有没有真正重叠的部分</summary>
    static bool FacesOverlap(Box a, Box b, int axis)
    {
        for (int k = 0; k < 3; k++)
        {
            if (k == axis) continue;
            float overlap = Mathf.Min(a.max[k], b.max[k]) - Mathf.Max(a.min[k], b.min[k]);
            if (overlap < MinOverlap) return false;
        }
        return true;
    }

    static float FaceArea(Box box, int axis)
    {
        Vector3 size = box.max - box.min;
        return axis == 0 ? size.y * size.z : axis == 1 ? size.x * size.z : size.x * size.y;
    }

    /// <summary>按新的范围改方块的位置和缩放（方块的原点在中心）</summary>
    static void Apply(Box box, bool recordUndo)
    {
        Transform t = box.transform;
        if (recordUndo) Undo.RecordObject(t, "Fix Z-Fighting");
        Vector3 scale = t.localScale;
        Vector3 newSize = box.max - box.min;
        Vector3[] localAxes = { t.right, t.up, t.forward };
        for (int i = 0; i < 3; i++)
        {
            Vector3 d = localAxes[i];
            int world = Mathf.Abs(d.x) > 0.5f ? 0 : Mathf.Abs(d.y) > 0.5f ? 1 : 2;
            float current = WorldExtent(t, i);
            if (current > 1e-6f) scale[i] *= newSize[world] / current;
        }
        t.localScale = scale;
        t.position = (box.min + box.max) * 0.5f;
    }

    /// <summary>方块沿自己第 i 个轴在世界里有多长</summary>
    static float WorldExtent(Transform t, int i)
    {
        Vector3 axis = Vector3.zero;
        axis[i] = 1f;
        return t.TransformVector(axis).magnitude;
    }

    static string Path(Transform t)
    {
        string path = t.name;
        for (var p = t.parent; p != null && p.parent != null; p = p.parent) path = p.name + "/" + path;
        return path;
    }
}
