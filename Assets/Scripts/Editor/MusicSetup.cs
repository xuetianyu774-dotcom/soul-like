using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// 菜单 Tools → Soul-like → Setup Music：
///   1. 平时的背景音乐（默认 Dark Dungeon Ambient Music 里的 Darkest Depths）填进场景里 GameFeel 的 Music
///   2. Boss 战音乐（默认 Knight On Duty Loop）填进 Boss 的 BossFight → Music Phase 1
///   3. 这两首的导入方式改成“边播边读 + 压缩”（WAV 很大，直接放进内存会占几百 MB）
/// 想换别的曲子：直接把音乐文件拖进 GameFeel 的 Music 或 BossFight 的 Music Phase 1 就行，不用再点这个菜单。
/// </summary>
public static class MusicSetup
{
    // 按顺序找，找到第一个就用（名字里包含这段文字就算）
    static readonly string[] ExploreNames = { "Darkest Depths", "Dark Dungeon", "Dungeon" };
    static readonly string[] BossNames = { "Knight On Duty Loop", "Knight On Duty" };

    [MenuItem("Tools/Soul-like/Setup Music")]
    static void Setup()
    {
        AudioClip explore = FindClip(ExploreNames);
        AudioClip boss = FindClip(BossNames);

        string report = "";
        var feel = Object.FindAnyObjectByType<GameFeel>(FindObjectsInactive.Include);
        if (feel == null) feel = new GameObject("GameFeel").AddComponent<GameFeel>();
        if (explore != null)
        {
            Undo.RecordObject(feel, "Setup Music");
            feel.music = explore;
            EditorUtility.SetDirty(feel);
            report += $"平时的音乐：{explore.name}\n";
        }
        else report += "平时的音乐：没找到（名字里要有 Darkest Depths 或 Dungeon）\n";

        var fights = Object.FindObjectsByType<BossFight>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        if (boss != null && fights.Length > 0)
        {
            foreach (var fight in fights)
            {
                Undo.RecordObject(fight, "Setup Music");
                fight.musicPhase1 = boss;
                fight.musicPhase2Layer = null; // 原来的第二阶段叠加层是配合旧曲子的，换了曲子就对不上了
                EditorUtility.SetDirty(fight);
            }
            report += $"Boss 战音乐：{boss.name}\n";
        }
        else report += boss == null ? "Boss 战音乐：没找到（名字里要有 Knight On Duty）\n" : "Boss 战音乐：场景里没有 Boss\n";

        EditorSceneManager.MarkSceneDirty(feel.gameObject.scene);
        Selection.activeObject = feel.gameObject;
        EditorUtility.DisplayDialog("Setup Music", report +
            "\n记得 Ctrl+S 保存场景。\n音量在 GameFeel 的 Music Volume、BossFight 的 Music Volume 里调。", "OK");
    }

    /// <summary>按名字找音乐文件：同一首有 ogg / mp3 / wav 几种时优先用 ogg（最小、循环最准）</summary>
    static AudioClip FindClip(string[] names)
    {
        foreach (string name in names)
        {
            var paths = AssetDatabase.FindAssets("t:AudioClip " + name)
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => System.IO.Path.GetFileNameWithoutExtension(p).ToLowerInvariant().Contains(name.ToLowerInvariant()))
                .Where(p => !p.Contains("/Resources/")) // Resources 里的会被整个打包进游戏
                .OrderBy(p => System.IO.Path.GetFileNameWithoutExtension(p).Length) // “Knight On Duty Loop” 优先于更长的名字
                .ThenBy(p => p.EndsWith(".ogg") ? 0 : p.EndsWith(".wav") ? 1 : 2)
                .ToList();
            if (paths.Count == 0) continue;
            SetStreaming(paths[0]);
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(paths[0]);
            if (clip != null) return clip;
        }
        return null;
    }

    static void SetStreaming(string path)
    {
        if (!(AssetImporter.GetAtPath(path) is AudioImporter importer)) return;
        var settings = importer.defaultSampleSettings;
        if (settings.loadType == AudioClipLoadType.Streaming && settings.compressionFormat == AudioCompressionFormat.Vorbis) return;
        settings.loadType = AudioClipLoadType.Streaming;
        settings.compressionFormat = AudioCompressionFormat.Vorbis;
        settings.quality = 0.6f;
        importer.defaultSampleSettings = settings;
        importer.loadInBackground = true;
        importer.SaveAndReimport();
    }
}
