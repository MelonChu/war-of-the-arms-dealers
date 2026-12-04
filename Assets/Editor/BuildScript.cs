// 建置腳本（只在 Editor 用）。批次指令：
// Unity.exe -batchmode -quit -projectPath <專案> -executeMethod BuildScript.BuildWindows -logFile build.log
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class BuildScript
{
    private static string[] Scenes()
    {
        var list = new System.Collections.Generic.List<string>();
        if (File.Exists("Assets/Scenes/SampleScene.unity")) list.Add("Assets/Scenes/SampleScene.unity");
        if (list.Count == 0) list.Add("Assets/Scenes/SampleScene.unity");
        return list.ToArray();
    }

    private static void SetScenes()
    {
        var scenes = Scenes();
        var arr = new EditorBuildSettingsScene[scenes.Length];
        for (int i = 0; i < scenes.Length; i++) arr[i] = new EditorBuildSettingsScene(scenes[i], true);
        EditorBuildSettings.scenes = arr;
    }

    [MenuItem("Profiteer/建置 Windows 版")]
    public static void BuildWindowsMenu() { BuildWindows(); }

    public static void BuildWindows()
    {
        SetScenes();
        Directory.CreateDirectory("Build");
        var opts = new BuildPlayerOptions
        {
            scenes = Scenes(),
            locationPathName = "Build/Profiteer.exe",
            target = BuildTarget.StandaloneWindows64,
            options = BuildOptions.None
        };
        var report = BuildPipeline.BuildPlayer(opts);
        Debug.Log("BUILD_RESULT=" + report.summary.result + " errors=" + report.summary.totalErrors + " size=" + report.summary.totalSize);
        if (report.summary.result != BuildResult.Succeeded)
        {
            if (Application.isBatchMode) EditorApplication.Exit(1);
        }
    }

    [MenuItem("Profiteer/建置 Android APK")]
    public static void BuildAndroid()
    {
        SetScenes();
        Directory.CreateDirectory("Build");
        var opts = new BuildPlayerOptions
        {
            scenes = Scenes(),
            locationPathName = "Build/Profiteer.apk",
            target = BuildTarget.Android,
            options = BuildOptions.None
        };
        var report = BuildPipeline.BuildPlayer(opts);
        Debug.Log("BUILD_RESULT=" + report.summary.result + " errors=" + report.summary.totalErrors);
    }
}
