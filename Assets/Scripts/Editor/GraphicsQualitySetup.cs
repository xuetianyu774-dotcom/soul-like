using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// 菜单 Tools → Soul-like → Improve Graphics Quality：一键把画质调好，可以重复点。
/// 1. 渲染管线资源（URP Asset）：抗锯齿 MSAA 4x、HDR、软阴影（高）、4 级阴影、阴影距离 60 米、每个物体最多 8 盏灯
/// 2. 渲染器（Renderer）：Forward → Forward+（灯多的时候不会再有“有的火把照不到地板”的问题）
/// 3. 主相机：打开后处理、允许 HDR 和 MSAA
/// 4. 场景里加一个 Global Volume（后处理）：ACES 色调映射、泛光（火光会发光）、暗角、稍微提亮和加对比度
///    配置保存在 Assets/Settings/PostProcessProfile.asset，想微调就点它在 Inspector 里改。
/// </summary>
public static class GraphicsQualitySetup
{
    const string ProfileFolder = "Assets/Settings";
    const string ProfilePath = ProfileFolder + "/PostProcessProfile.asset";
    const string VolumeName = "Global Volume";

    [MenuItem("Tools/Soul-like/Improve Graphics Quality")]
    static void Setup()
    {
        var report = new StringBuilder();

        // ---------- 1 + 2. URP Asset 和 Renderer ----------
        // 默认的和当前画质等级用的可能是两个不同的资源，都改
        var assets = new System.Collections.Generic.HashSet<RenderPipelineAsset>();
        if (GraphicsSettings.defaultRenderPipeline != null) assets.Add(GraphicsSettings.defaultRenderPipeline);
        if (QualitySettings.renderPipeline != null) assets.Add(QualitySettings.renderPipeline);
        int count = 0;
        foreach (var asset in assets)
        {
            if (asset is UniversalRenderPipelineAsset urp)
            {
                SetupPipelineAsset(urp, report);
                count++;
            }
        }
        if (count == 0)
        {
            EditorUtility.DisplayDialog("Improve Graphics Quality",
                "没找到 URP 渲染管线资源。\n请检查 Edit → Project Settings → Graphics 里的 Default Render Pipeline。", "OK");
            return;
        }

        // ---------- 3. 相机 ----------
        Camera cam = Camera.main;
        if (cam != null)
        {
            Undo.RecordObject(cam, "Camera HDR / MSAA");
            cam.allowHDR = true;
            cam.allowMSAA = true;

            var data = cam.GetComponent<UniversalAdditionalCameraData>();
            if (data == null) data = Undo.AddComponent<UniversalAdditionalCameraData>(cam.gameObject);
            Undo.RecordObject(data, "Camera Post Processing");
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.None; // 已经用 MSAA 4x 了，不用再叠一层（会变糊）
            EditorUtility.SetDirty(data);
            report.AppendLine("相机 " + cam.name + "：后处理 开");
        }
        else
        {
            report.AppendLine("没找到主相机（Tag 是 MainCamera 的相机），相机设置跳过了");
        }

        // ---------- 4. 后处理 Volume ----------
        var profile = GetOrCreateProfile();
        SetupProfile(profile);

        Volume volume = null;
        foreach (var v in Object.FindObjectsByType<Volume>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (v.isGlobal && v.gameObject.name == VolumeName) { volume = v; break; }
        }
        if (volume == null)
        {
            var go = new GameObject(VolumeName);
            volume = go.AddComponent<Volume>();
            Undo.RegisterCreatedObjectUndo(go, "Create Global Volume");
        }
        Undo.RecordObject(volume, "Setup Global Volume");
        volume.isGlobal = true;
        volume.priority = 0f;
        volume.weight = 1f;
        volume.sharedProfile = profile;
        EditorUtility.SetDirty(volume);
        report.AppendLine("后处理：" + ProfilePath);

        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log("[Soul-like] Improve Graphics Quality\n" + report);
        EditorUtility.DisplayDialog("Improve Graphics Quality",
            "画质设置完成！\n\n" + report + "\n记得按 Ctrl+S 保存场景。", "OK");
    }

    // ===================== URP Asset =====================

    static void SetupPipelineAsset(UniversalRenderPipelineAsset urp, StringBuilder report)
    {
        var so = new SerializedObject(urp);
        SetInt(so, "m_MSAA", 4);                          // 抗锯齿 4x
        SetBool(so, "m_SupportsHDR", true);
        SetFloat(so, "m_RenderScale", 1f);
        SetBool(so, "m_MainLightShadowsSupported", true);
        SetInt(so, "m_MainLightShadowmapResolution", 4096);
        SetFloat(so, "m_ShadowDistance", 60f);
        SetInt(so, "m_ShadowCascadeCount", 4);            // 4 级阴影：近处清楚，远处也有
        SetBool(so, "m_SoftShadowsSupported", true);
        SetInt(so, "m_SoftShadowQuality", 3);             // 3 = High
        SetInt(so, "m_AdditionalLightsRenderingMode", 1); // 1 = Per Pixel
        SetInt(so, "m_AdditionalLightsPerObjectLimit", 8);
        so.ApplyModifiedProperties();
        EditorUtility.SetDirty(urp);
        report.AppendLine($"{urp.name}：MSAA 4x，软阴影（高），4 级阴影，阴影距离 60 米");

        // 渲染器：Forward → Forward+
        var list = so.FindProperty("m_RendererDataList");
        if (list == null) return;
        for (int i = 0; i < list.arraySize; i++)
        {
            if (list.GetArrayElementAtIndex(i).objectReferenceValue is UniversalRendererData renderer)
            {
                if (renderer.renderingMode != RenderingMode.ForwardPlus)
                {
                    Undo.RecordObject(renderer, "Forward+");
                    renderer.renderingMode = RenderingMode.ForwardPlus;
                    EditorUtility.SetDirty(renderer);
                }
                report.AppendLine($"{renderer.name}：Forward+");
            }
        }
    }

    static void SetInt(SerializedObject so, string name, int value)
    {
        var p = so.FindProperty(name);
        if (p == null) { Debug.LogWarning("[Soul-like] URP 设置里找不到 " + name + "，跳过"); return; }
        if (p.propertyType == SerializedPropertyType.Enum) p.enumValueFlag = value;
        else p.intValue = value;
    }

    static void SetFloat(SerializedObject so, string name, float value)
    {
        var p = so.FindProperty(name);
        if (p == null) { Debug.LogWarning("[Soul-like] URP 设置里找不到 " + name + "，跳过"); return; }
        p.floatValue = value;
    }

    static void SetBool(SerializedObject so, string name, bool value)
    {
        var p = so.FindProperty(name);
        if (p == null) { Debug.LogWarning("[Soul-like] URP 设置里找不到 " + name + "，跳过"); return; }
        p.boolValue = value;
    }

    // ===================== 后处理 =====================

    static VolumeProfile GetOrCreateProfile()
    {
        var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(ProfilePath);
        if (profile != null) return profile;
        if (!AssetDatabase.IsValidFolder(ProfileFolder)) AssetDatabase.CreateFolder("Assets", "Settings");
        profile = ScriptableObject.CreateInstance<VolumeProfile>();
        AssetDatabase.CreateAsset(profile, ProfilePath);
        return profile;
    }

    /// <summary>拿到（没有就添加）某个后处理效果。效果要作为子资源存进 profile 文件里，不然重开 Unity 就没了</summary>
    static T Get<T>(VolumeProfile profile) where T : VolumeComponent
    {
        if (profile.TryGet(out T component)) return component;
        component = profile.Add<T>(false);
        component.name = typeof(T).Name;
        component.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
        AssetDatabase.AddObjectToAsset(component, profile);
        return component;
    }

    static void SetupProfile(VolumeProfile profile)
    {
        // 色调映射：亮的地方不会一片死白，颜色更有电影感
        var tonemapping = Get<Tonemapping>(profile);
        tonemapping.active = true;
        tonemapping.mode.Override(TonemappingMode.ACES);

        // 泛光：火把、篝火、雾门这些发光的东西周围会有一圈光晕
        var bloom = Get<Bloom>(profile);
        bloom.active = true;
        bloom.threshold.Override(1f);
        bloom.intensity.Override(0.6f);
        bloom.scatter.Override(0.7f);

        // 暗角：画面四周稍微暗一点
        var vignette = Get<Vignette>(profile);
        vignette.active = true;
        vignette.intensity.Override(0.25f);
        vignette.smoothness.Override(0.4f);

        // ACES 会让画面变暗一些，稍微提亮；再加一点对比度
        var color = Get<ColorAdjustments>(profile);
        color.active = true;
        color.postExposure.Override(0.3f);
        color.contrast.Override(10f);

        EditorUtility.SetDirty(profile);
        foreach (var c in profile.components) EditorUtility.SetDirty(c);
    }
}
