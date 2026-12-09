using UnityEditor;

/// <summary>菜单 Tools > Soul-like > Show Title Screen In Editor：编辑器里点 Play 时要不要先显示标题画面（打包出来的游戏一定会显示）</summary>
public static class TitleScreenMenu
{
    const string Menu = "Tools/Soul-like/Show Title Screen In Editor";

    [MenuItem(Menu)]
    static void Toggle() => EditorPrefs.SetBool(TitleScreen.EditorPrefKey, !EditorPrefs.GetBool(TitleScreen.EditorPrefKey, true));

    [MenuItem(Menu, true)]
    static bool ToggleValidate()
    {
        UnityEditor.Menu.SetChecked(Menu, EditorPrefs.GetBool(TitleScreen.EditorPrefKey, true));
        return true;
    }
}
