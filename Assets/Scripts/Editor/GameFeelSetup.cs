using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// 菜单 Tools → Soul-like → Setup Hit Feel and Sound：
///   1. 生成火花、灰尘用的粒子材质（Assets/Resources/GameFeel）
///   2. 设置音效文件的导入方式（Assets/Resources/SFX）
///   3. 在场景里放一个 GameFeel 物体（选中它可以调音量、震动强度、换背景音乐）
///   4. 敌人被砍中时的闪光调亮一点
/// 不点这个菜单游戏也有声音和打击感（运行时会自动生成），点了以后打包出来的游戏也正常，而且可以在 Inspector 里调。
/// </summary>
public static class GameFeelSetup
{
    const string Folder = "Assets/Resources/GameFeel";
    const string SfxFolder = "Assets/Resources/SFX";

    [MenuItem("Tools/Soul-like/Setup Hit Feel and Sound")]
    static void Setup()
    {
        // ---------- 粒子贴图、材质 ----------
        if (!AssetDatabase.IsValidFolder("Assets/Resources")) AssetDatabase.CreateFolder("Assets", "Resources");
        if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/Resources", "GameFeel");

        var dot = LoadParticleTexture(Folder + "/soft_dot.png");
        var chipTexture = LoadParticleTexture(Folder + "/bone_chip.png");
        var spark = GetOrCreateMaterial("GF_Spark", true, dot);
        var dust = GetOrCreateMaterial("GF_Dust", false, dot);
        var chip = GetOrCreateMaterial("GF_Chip", false, chipTexture);

        // ---------- 音效导入设置：环境音边播边读，短音效直接放进内存 ----------
        int sounds = 0;
        foreach (string guid in AssetDatabase.FindAssets("t:AudioClip", new[] { SfxFolder }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (!(AssetImporter.GetAtPath(path) is AudioImporter importer)) continue;
            bool longClip = System.IO.Path.GetFileName(path).ToLowerInvariant().StartsWith("ambient");
            var settings = importer.defaultSampleSettings;
            var wanted = longClip ? AudioClipLoadType.Streaming : AudioClipLoadType.DecompressOnLoad;
            if (settings.loadType != wanted || !importer.forceToMono)
            {
                settings.loadType = wanted;
                settings.compressionFormat = AudioCompressionFormat.Vorbis;
                settings.quality = 0.7f;
                importer.defaultSampleSettings = settings;
                importer.forceToMono = true;
                importer.SaveAndReimport();
            }
            sounds++;
        }

        // ---------- 场景里的 GameFeel 物体 ----------
        var feel = Object.FindAnyObjectByType<GameFeel>();
        if (feel == null)
        {
            var go = new GameObject("GameFeel");
            Undo.RegisterCreatedObjectUndo(go, "Create GameFeel");
            feel = go.AddComponent<GameFeel>();
        }
        Undo.RecordObject(feel, "Setup GameFeel");
        feel.sparkMaterial = spark;
        feel.dustMaterial = dust;
        feel.chipMaterial = chip;
        EditorUtility.SetDirty(feel);

        // 相机上要有 AudioListener 才听得到声音
        var cam = Camera.main;
        if (cam != null && cam.GetComponent<AudioListener>() == null && Object.FindAnyObjectByType<AudioListener>() == null)
            Undo.AddComponent<AudioListener>(cam.gameObject);

        // ---------- 敌人被砍中的闪光调亮（只改还是旧默认值的） ----------
        int enemies = 0;
        foreach (var health in Object.FindObjectsByType<EnemyHealth>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (EditorUtility.IsPersistent(health)) continue;
            Color c = health.flashColor;
            Color bright;
            if (Near(c, new Color(1f, 0.55f, 0.5f))) bright = new Color(2.2f, 1.25f, 1.1f);
            else if (Near(c, Color.white)) bright = new Color(2.5f, 2.5f, 2.5f);
            else continue;
            Undo.RecordObject(health, "Brighter Hit Flash");
            health.flashColor = bright;
            health.flashDuration = Mathf.Max(health.flashDuration, 0.08f);
            EditorUtility.SetDirty(health);
            enemies++;
        }

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        AssetDatabase.SaveAssets();
        Selection.activeGameObject = feel.gameObject;

        EditorUtility.DisplayDialog("Setup Hit Feel and Sound",
            $"完成！\n\n音效文件：{sounds} 个（{SfxFolder}）\n闪光调亮的敌人：{enemies} 个\n\n" +
            "已经选中场景里的 GameFeel 物体，可以在 Inspector 里调音量、镜头震动强度，也可以拖一首背景音乐进 Music。\n\n" +
            "按 Ctrl+S 保存场景，然后 Play。", "OK");
    }

    /// <summary>粒子贴图：边缘不重复、透明部分当透明用</summary>
    static Texture2D LoadParticleTexture(string path)
    {
        var importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (importer != null && (importer.wrapMode != TextureWrapMode.Clamp || !importer.alphaIsTransparency))
        {
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.alphaIsTransparency = true;
            importer.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    static Material GetOrCreateMaterial(string name, bool additive, Texture2D texture)
    {
        string path = $"{Folder}/{name}.mat";
        var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (existing != null) return existing;
        var material = GameFeel.CreateParticleMaterial(additive, texture, name);
        AssetDatabase.CreateAsset(material, path);
        return material;
    }

    static bool Near(Color a, Color b)
    {
        return Mathf.Abs(a.r - b.r) < 0.02f && Mathf.Abs(a.g - b.g) < 0.02f && Mathf.Abs(a.b - b.b) < 0.02f;
    }
}
