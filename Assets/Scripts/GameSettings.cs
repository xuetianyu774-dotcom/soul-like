using UnityEngine;

/// <summary>
/// 玩家在暂停菜单里改的设置（音量、视角灵敏度……）。自动存到 PlayerPrefs，下次打开游戏还在。
/// 各个脚本读这里的值乘到自己的音量 / 灵敏度上。
/// </summary>
public static class GameSettings
{
    const string Prefix = "SoulLike.";

    public static float MasterVolume { get => Get("MasterVolume", 1f); set { Set("MasterVolume", value); ApplyMaster(); } }
    public static float MusicVolume { get => Get("MusicVolume", 1f); set => Set("MusicVolume", value); }
    public static float SfxVolume { get => Get("SfxVolume", 1f); set => Set("SfxVolume", value); }
    public static float AmbientVolume { get => Get("AmbientVolume", 1f); set => Set("AmbientVolume", value); }
    /// <summary>视角转动速度（1 = 默认）</summary>
    public static float CameraSpeed { get => Get("CameraSpeed", 1f); set => Set("CameraSpeed", value); }
    public static bool InvertY { get => Get("InvertY", 0f) > 0.5f; set => Set("InvertY", value ? 1f : 0f); }

    // 读 PlayerPrefs 有点慢，缓存一下（每帧都会读）
    static readonly System.Collections.Generic.Dictionary<string, float> cache = new System.Collections.Generic.Dictionary<string, float>();

    static float Get(string key, float fallback)
    {
        if (cache.TryGetValue(key, out float value)) return value;
        value = PlayerPrefs.GetFloat(Prefix + key, fallback);
        cache[key] = value;
        return value;
    }

    static void Set(string key, float value)
    {
        cache[key] = value;
        PlayerPrefs.SetFloat(Prefix + key, value);
    }

    /// <summary>把改过的设置写进硬盘（关菜单时调用）</summary>
    public static void Save() => PlayerPrefs.Save();

    /// <summary>恢复默认</summary>
    public static void ResetAll()
    {
        MasterVolume = 1f; MusicVolume = 1f; SfxVolume = 1f; AmbientVolume = 1f;
        CameraSpeed = 1f; InvertY = false;
        Save();
    }

    static void ApplyMaster() => AudioListener.volume = Mathf.Clamp01(MasterVolume);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void OnPlay()
    {
        cache.Clear(); // 编辑器里关了 Domain Reload，静态变量会留着，每次 Play 重新读
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void ApplyOnStart() => ApplyMaster();
}
