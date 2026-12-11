using UnityEngine;

/// <summary>
/// 打开菜单时挡住游戏操作：角色不会动、不会攻击，相机也不会转。
/// 菜单打开时设为 true，关闭时设回 false。
/// 关闭的那一帧也算挡住，防止关菜单的按键（比如手柄 B）同时触发翻滚。
/// </summary>
public static class InputBlocker
{
    static bool blocked, paused;
    static int releasedFrame = -1;

    public static bool Blocked
    {
        get => blocked || paused || Time.frameCount == releasedFrame;
        set
        {
            if (blocked && !value) releasedFrame = Time.frameCount;
            blocked = value;
        }
    }

    /// <summary>暂停菜单 / 标题画面用的（和 Blocked 分开记，关菜单不会把 Boss 登场演出的“挡住”也解除）</summary>
    public static bool Paused
    {
        get => paused;
        set
        {
            if (paused && !value) releasedFrame = Time.frameCount;
            paused = value;
        }
    }

    /// <summary>全部解除（回标题画面重新加载场景时用）</summary>
    public static void ResetAll() => ResetOnPlay();

    // 每次点 Play 时重置，防止上一次没关掉菜单导致一直被挡住
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetOnPlay()
    {
        blocked = false;
        paused = false;
        releasedFrame = -1;
    }
}
