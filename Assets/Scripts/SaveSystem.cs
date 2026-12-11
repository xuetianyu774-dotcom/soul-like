using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

/// <summary>一个存档里记的东西（存成 JSON 文件）</summary>
[Serializable]
public class SaveData
{
    public int version = 1;
    public string created;          // 建档时间
    public string saved;            // 最后保存时间
    public float playTime;          // 玩了多少秒

    // 角色
    public int souls;
    public int vigor = 10, endurance = 10, strength = 10;
    public int flaskMax;

    // 复活点（最后休息的篝火）
    public bool hasSpawn;
    public Vector3 spawnPosition;
    public Quaternion spawnRotation;
    public string location = "";

    // 世界
    public List<string> litBonfires = new List<string>();
    public List<string> pickups = new List<string>();
    public List<string> doors = new List<string>();
    public List<string> ladders = new List<string>();
    public bool bossDefeated;

    // 掉在地上的魂（血迹）
    public bool hasBloodstain;
    public Vector3 bloodstainPosition;
    public int bloodstainAmount;

    public int Level => vigor + endurance + strength - 29;
    public DateTime SavedTime => DateTime.TryParse(saved, out var t) ? t : DateTime.MinValue;
}

/// <summary>
/// 存档：3 个存档位，存在 Application.persistentDataPath/saves/slot_N.json。
/// 自动保存：篝火点火 / 休息、捡东西、开捷径、升级、死亡、打倒 Boss 时马上存；另外每 30 秒、退出游戏时也存。
/// 读档后从最后休息的篝火开始（和魂系一样）。
/// </summary>
public static class SaveSystem
{
    public const int SlotCount = 3;

    /// <summary>现在用的是哪个存档位（-1 = 没有，比如编辑器里关掉了标题画面）</summary>
    public static int CurrentSlot { get; private set; } = -1;

    static SaveData current;
    static bool dirty;
    static string lastBonfire = "";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        CurrentSlot = -1;
        current = null;
        dirty = false;
        lastBonfire = "";
    }

    static string Folder => Path.Combine(Application.persistentDataPath, "saves");
    static string FilePath(int slot) => Path.Combine(Folder, $"slot_{slot + 1}.json");

    public static bool Exists(int slot) => File.Exists(FilePath(slot));

    /// <summary>读出一个存档位的内容（只是看，不加载）。没有存档或读不了返回 null</summary>
    public static SaveData Peek(int slot)
    {
        try
        {
            if (!Exists(slot)) return null;
            return JsonUtility.FromJson<SaveData>(File.ReadAllText(FilePath(slot)));
        }
        catch (Exception e)
        {
            Debug.LogWarning($"[Soul-like] 存档 {slot + 1} 读不了：{e.Message}");
            return null;
        }
    }

    /// <summary>最近保存的那个存档位（Continue 用），没有存档返回 -1</summary>
    public static int MostRecentSlot()
    {
        int best = -1;
        DateTime bestTime = DateTime.MinValue;
        for (int i = 0; i < SlotCount; i++)
        {
            var data = Peek(i);
            if (data == null) continue;
            if (best < 0 || data.SavedTime > bestTime) { best = i; bestTime = data.SavedTime; }
        }
        return best;
    }

    public static void Delete(int slot)
    {
        if (Exists(slot)) File.Delete(FilePath(slot));
    }

    /// <summary>新游戏：用这个存档位（原来的存档会被覆盖），世界保持刚打开游戏时的样子</summary>
    public static void BeginNewGame(int slot)
    {
        CurrentSlot = slot;
        current = new SaveData { created = Now() };
        lastBonfire = "";
        StartRunner();
        SaveNow();
    }

    /// <summary>读档：把存档里的东西套到现在的世界上</summary>
    public static bool Load(int slot)
    {
        var data = Peek(slot);
        if (data == null) return false;
        CurrentSlot = slot;
        current = data;
        lastBonfire = data.location ?? "";
        Apply(data);
        StartRunner();
        return true;
    }

    /// <summary>回标题画面前调用：存一下，然后不再用这个存档位</summary>
    public static void Unload()
    {
        SaveNow();
        CurrentSlot = -1;
        current = null;
    }

    /// <summary>有东西变了，这一帧结束时存一下</summary>
    public static void RequestSave() => dirty = true;

    /// <summary>在这个篝火休息 / 点火了（存档里显示的地点）</summary>
    public static void NoteBonfire(Bonfire bonfire)
    {
        if (bonfire != null) lastBonfire = PrettyName(bonfire.name);
        RequestSave();
    }

    public static void SaveNow()
    {
        dirty = false;
        if (CurrentSlot < 0 || current == null) return;
        try
        {
            Capture(current);
            Directory.CreateDirectory(Folder);
            string path = FilePath(CurrentSlot);
            string temp = path + ".tmp";
            File.WriteAllText(temp, JsonUtility.ToJson(current, true));
            if (File.Exists(path)) File.Delete(path);
            File.Move(temp, path); // 先写临时文件再换掉，存到一半关游戏也不会坏档
        }
        catch (Exception e)
        {
            Debug.LogWarning($"[Soul-like] 保存失败：{e.Message}");
        }
    }

    static string Now() => DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");

    // ===================== 记下 / 还原世界 =====================

    static void Capture(SaveData data)
    {
        data.saved = Now();
        data.location = lastBonfire;

        var stats = UnityEngine.Object.FindAnyObjectByType<PlayerStats>();
        if (stats != null)
        {
            data.hasSpawn = true;
            data.spawnPosition = stats.SpawnPosition;
            data.spawnRotation = stats.SpawnRotation;
            var souls = stats.GetComponent<PlayerSouls>();
            if (souls != null)
            {
                data.souls = souls.Souls;
                data.vigor = souls.vigor;
                data.endurance = souls.endurance;
                data.strength = souls.strength;
                var stain = souls.CurrentBloodstain;
                data.hasBloodstain = stain != null;
                if (stain != null) { data.bloodstainPosition = stain.transform.position; data.bloodstainAmount = stain.Amount; }
            }
            var healing = stats.GetComponent<PlayerHealing>();
            if (healing != null) data.flaskMax = healing.maxCharges;
        }

        data.litBonfires = Collect<Bonfire>(b => b.IsLit);
        data.pickups = Collect<ItemPickup>(p => p.PickedUp);
        data.doors = Collect<ShortcutDoor>(d => d.IsOpen);
        data.ladders = Collect<Ladder>(l => l.IsLowered);
        var boss = UnityEngine.Object.FindAnyObjectByType<BossFight>(FindObjectsInactive.Include);
        data.bossDefeated = boss != null && boss.Defeated;
    }

    static void Apply(SaveData data)
    {
        // Boss 先处理：打赢后出现的篝火会被打开，下面才能点燃它
        if (data.bossDefeated)
        {
            var boss = UnityEngine.Object.FindAnyObjectByType<BossFight>(FindObjectsInactive.Include);
            if (boss != null) boss.RestoreDefeated();
        }
        foreach (var b in All<Bonfire>()) if (data.litBonfires.Contains(Id(b))) b.RestoreLit();
        foreach (var p in All<ItemPickup>()) if (data.pickups.Contains(Id(p))) p.MarkTaken();
        foreach (var d in All<ShortcutDoor>()) if (data.doors.Contains(Id(d))) d.OpenInstantly();
        foreach (var l in All<Ladder>()) if (data.ladders.Contains(Id(l))) l.LowerInstantly();

        var stats = UnityEngine.Object.FindAnyObjectByType<PlayerStats>();
        if (stats == null) return;
        var souls = stats.GetComponent<PlayerSouls>();
        if (souls != null)
        {
            souls.LoadState(data.souls, data.vigor, data.endurance, data.strength);
            if (data.hasBloodstain && data.bloodstainAmount > 0) souls.RestoreBloodstain(data.bloodstainPosition, data.bloodstainAmount);
        }
        var healing = stats.GetComponent<PlayerHealing>();
        if (healing != null && data.flaskMax > 0) healing.SetMaxCharges(data.flaskMax);
        if (data.hasSpawn)
        {
            Quaternion rotation = data.spawnRotation;
            if (Mathf.Abs(Quaternion.Dot(rotation, rotation) - 1f) > 0.01f) rotation = Quaternion.identity; // 坏掉的角度
            stats.SetRespawnPoint(data.spawnPosition, rotation);
            stats.PlaceAt(data.spawnPosition, rotation);
        }
        stats.RestoreAll();
    }

    static List<string> Collect<T>(Func<T, bool> include) where T : Component
    {
        var list = new List<string>();
        foreach (var item in All<T>()) if (include(item)) list.Add(Id(item));
        return list;
    }

    static T[] All<T>() where T : Component =>
        UnityEngine.Object.FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None);

    /// <summary>场景里的东西用 名字 + 位置 认出来（场景里同名的东西位置不一样）</summary>
    static string Id(Component c)
    {
        Vector3 p = c.transform.position;
        return $"{c.name}@{Mathf.RoundToInt(p.x * 10f)},{Mathf.RoundToInt(p.y * 10f)},{Mathf.RoundToInt(p.z * 10f)}";
    }

    /// <summary>Bonfire_BossRoom → Boss Room</summary>
    public static string PrettyName(string name)
    {
        if (name.StartsWith("Bonfire_")) name = name.Substring(8);
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < name.Length; i++)
        {
            char c = name[i];
            if (c == '_') { sb.Append(' '); continue; }
            if (i > 0 && char.IsUpper(c) && char.IsLower(name[i - 1])) sb.Append(' ');
            sb.Append(c);
        }
        return sb.ToString().Trim();
    }

    // ===================== 自动保存 =====================

    static void StartRunner()
    {
        if (UnityEngine.Object.FindAnyObjectByType<SaveRunner>() == null)
            new GameObject("SaveSystem").AddComponent<SaveRunner>();
    }

    /// <summary>计时、每 30 秒存一次、有变化时存、退出时存</summary>
    class SaveRunner : MonoBehaviour
    {
        float nextAutosave;

        void Start() => nextAutosave = Time.unscaledTime + 30f;

        void Update()
        {
            if (current != null && !TitleScreen.Showing && !PauseMenu.IsOpen) current.playTime += Time.unscaledDeltaTime;
        }

        void LateUpdate()
        {
            if (dirty || Time.unscaledTime >= nextAutosave)
            {
                nextAutosave = Time.unscaledTime + 30f;
                SaveNow();
            }
        }

        void OnApplicationQuit() => SaveNow();
    }

    /// <summary>存档列表里显示的玩了多久：1:05:09</summary>
    public static string FormatPlayTime(float seconds)
    {
        int s = Mathf.FloorToInt(seconds);
        return $"{s / 3600}:{s / 60 % 60:00}:{s % 60:00}";
    }
}
