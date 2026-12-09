using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// 撤销“每种骷髅换颜色 + 挂装备”：
///   1. 删掉骷髅身上挂的装备（名字以 Look_ 开头的物体）
///   2. 骨头的材质换回模型原来的材质
///   3. 保存场景，再删掉 Assets/Materials/EnemyLooks 文件夹
/// 菜单 Tools → Soul-like → Remove Enemy Looks，点一次就行。用完这个文件可以删掉。
/// </summary>
public static class RemoveEnemyLooks
{
    const string Folder = "Assets/Materials/EnemyLooks";
    const string GearPrefix = "Look_";

    [MenuItem("Tools/Soul-like/Remove Enemy Looks")]
    static void Remove()
    {
        int gear = 0, renderers = 0;
        foreach (var ai in Object.FindObjectsByType<EnemyAI>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (EditorUtility.IsPersistent(ai)) continue;
            bool changed = false;

            // 1. 装备
            foreach (var t in ai.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith(GearPrefix)).ToArray())
            {
                if (t == null) continue; // 父物体已经删了
                Object.DestroyImmediate(t.gameObject);
                gear++;
                changed = true;
            }

            // 2. 骨头材质
            foreach (var renderer in ai.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var source = PrefabUtility.GetCorrespondingObjectFromSource(renderer);
                var originals = source != null ? source.sharedMaterials : new Material[0];
                var materials = renderer.sharedMaterials;
                bool tinted = false;
                for (int i = 0; i < materials.Length; i++)
                {
                    if (materials[i] == null || !AssetDatabase.GetAssetPath(materials[i]).StartsWith(Folder)) continue;
                    materials[i] = i < originals.Length ? originals[i] : null;
                    tinted = true;
                }
                if (!tinted) continue;
                renderer.sharedMaterials = materials;
                EditorUtility.SetDirty(renderer);
                renderers++;
                changed = true;
            }
            if (changed) EditorSceneManager.MarkSceneDirty(ai.gameObject.scene);
        }

        // 3. 先保存场景（场景里已经不再用那些材质），再删材质文件夹
        EditorSceneManager.SaveOpenScenes();
        bool deleted = AssetDatabase.IsValidFolder(Folder) && AssetDatabase.DeleteAsset(Folder);

        EditorUtility.DisplayDialog("Remove Enemy Looks",
            $"删掉了 {gear} 件装备，{renderers} 个骷髅换回了原来的骨头颜色" +
            (deleted ? "，材质文件夹 EnemyLooks 也删掉了。" : "。") +
            "\n场景已经自动保存。", "OK");
    }
}
