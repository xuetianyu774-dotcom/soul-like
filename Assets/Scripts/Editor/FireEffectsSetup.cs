using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// 把导入的火焰特效（Vefects Free Fire VFX URP）放到场景里需要火的地方：
///   墙上的火把、篝火、Boss 胸口；Boss 点火 / 进第二阶段时脚下窜起的地面火。
/// 可以重复运行：会先删掉上次加的特效再重新加。
/// </summary>
public static class FireEffectsSetup
{
    const string Folder = "Assets/Vefects/Free Fire VFX URP/Particles/";
    const string TorchFire = "VFX_Fire_01_Small";
    const string BonfireFire = "VFX_Fire_01_Medium";
    const string BossFire = "VFX_Fire_01_Small_Simple";
    const string FloorFire = "VFX_Fire_01_Medium_Simple";
    const string ChildName = "FireVFX";

    // 大小（世界尺寸的缩放，特效原本是按 1 米左右的火做的）
    const float TorchScale = 0.5f;
    static readonly Color TorchTint = new Color(0.95f, 0.38f, 0.15f); // 火把小，颜色稍微亮一点
    const float BonfireScale = 0.8f;
    const float BossScale = 0.9f;

    [MenuItem("Tools/Soul-like/Add Fire Effects")]
    public static void Run()
    {
        var torchPrefab = Load(TorchFire);
        var bonfirePrefab = Load(BonfireFire);
        var bossPrefab = Load(BossFire);
        var floorPrefab = Load(FloorFire);
        if (torchPrefab == null || bonfirePrefab == null || bossPrefab == null || floorPrefab == null)
        {
            EditorUtility.DisplayDialog("Add Fire Effects",
                "找不到火焰特效。请先导入 Vefects 的 Free Fire VFX URP（应该在 " + Folder + "）。", "OK");
            return;
        }

        int torches = 0, bonfires = 0, bosses = 0;

        // ---------- 墙上的火把：叫 Flame 的小球，旁边有个点光源 ----------
        foreach (var renderer in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            var flame = renderer.transform;
            if (flame.name != "Flame" || flame.parent == null || !flame.parent.name.StartsWith("Torch")) continue;
            var torch = flame.parent;
            RemoveOld(torch);
            Undo.RecordObject(renderer, "Add Fire Effects");
            renderer.enabled = false; // 小球藏起来，换成特效

            var fire = Spawn(torchPrefab, torch, flame.position - Vector3.up * 0.2f, TorchScale); // 从棍子头上烧起来
            FireVfx.Prepare(fire, TorchTint, false); // 火把旁边本来就有点光源
            SetVolume(fire, 0.5f);

            var light = torch.GetComponentInChildren<Light>(true);
            if (light != null && light.GetComponent<FireFlicker>() == null) Undo.AddComponent<FireFlicker>(light.gameObject);
            torches++;
        }

        // ---------- 篝火：点着时才显示 fireVisual，所以特效放在它下面 ----------
        foreach (var bonfire in Object.FindObjectsByType<Bonfire>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (bonfire.fireVisual == null) continue;
            var visual = bonfire.fireVisual.transform;
            RemoveOld(visual);
            var sphere = visual.GetComponent<MeshRenderer>();
            if (sphere != null) { Undo.RecordObject(sphere, "Add Fire Effects"); sphere.enabled = false; }

            var fire = Spawn(bonfirePrefab, visual, bonfire.transform.position + Vector3.up * 0.12f, BonfireScale);
            FireVfx.Prepare(fire, FireVfx.DefaultTint, false); // 篝火有自己的火光
            bonfires++;
        }

        // ---------- Boss：胸口的火 + 地面火 ----------
        foreach (var fx in Object.FindObjectsByType<OssuaryWardenFX>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            Transform anchor = fx.chestFlames != null ? fx.chestFlames.transform : fx.chestLight != null ? fx.chestLight.transform : null;
            Undo.RecordObject(fx, "Add Fire Effects");
            if (anchor != null)
            {
                var parent = anchor.parent != null ? anchor.parent : anchor;
                RemoveOld(parent);
                var fire = Spawn(bossPrefab, parent, anchor.position, BossScale * Mathf.Max(0.1f, fx.transform.lossyScale.y * 0.5f));
                FireVfx.Prepare(fire, FireVfx.DefaultTint, false); // 胸口有自己的火光
                SetVolume(fire, 0.7f);
                fx.bodyFire = fire;
            }
            fx.floorFirePrefab = floorPrefab;
            EditorUtility.SetDirty(fx);
            bosses++;
        }

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        string report = $"加好了：火把 {torches} 个、篝火 {bonfires} 个、Boss {bosses} 个。\n\n记得按 Ctrl+S 保存场景。";
        Debug.Log("[Add Fire Effects] " + report.Replace("\n", " "));
        if (!Application.isBatchMode) EditorUtility.DisplayDialog("Add Fire Effects", report, "OK");
    }

    static GameObject Load(string name) => AssetDatabase.LoadAssetAtPath<GameObject>(Folder + name + ".prefab");

    /// <summary>删掉上次加的特效（可以重复运行）</summary>
    static void RemoveOld(Transform parent)
    {
        var old = new List<GameObject>();
        foreach (Transform child in parent)
            if (child.name == ChildName) old.Add(child.gameObject);
        foreach (var go in old) Undo.DestroyObjectImmediate(go);
    }

    /// <summary>放一个特效：世界坐标 position，火朝上，世界大小 worldScale</summary>
    static GameObject Spawn(GameObject prefab, Transform parent, Vector3 position, float worldScale)
    {
        var fire = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        Undo.RegisterCreatedObjectUndo(fire, "Add Fire Effects");
        fire.name = ChildName;
        fire.transform.SetPositionAndRotation(position, Quaternion.identity);
        Vector3 parentScale = parent.lossyScale;
        fire.transform.localScale = new Vector3(
            worldScale / Mathf.Max(0.0001f, parentScale.x),
            worldScale / Mathf.Max(0.0001f, parentScale.y),
            worldScale / Mathf.Max(0.0001f, parentScale.z));
        return fire;
    }

    static void SetVolume(GameObject fire, float volume)
    {
        foreach (var source in fire.GetComponentsInChildren<AudioSource>(true)) source.volume = volume;
    }
}
