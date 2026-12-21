using System;
using CharliesCabin;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class BuildCabinScene
{
    private const string ScenePath = "Assets/Scenes/CharliesCabin.unity";

    [MenuItem("Tools/Charlie's Cabin/Open Workshop")]
    private static void OpenWorkshop()
    {
        if (!EditorApplication.isPlaying && EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            EditorSceneManager.OpenScene(ScenePath);
    }

    [MenuItem("Tools/Charlie's Cabin/Run Offline Checks")]
    private static void RunOfflineChecks()
    {
        if (EditorApplication.isPlaying || !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            return;
        EditorSceneManager.OpenScene(ScenePath);
        CabinOfflineVerification.Schedule();
        EditorApplication.isPlaying = true;
    }

    public static void ExportAndroid()
    {
        string output = Environment.GetEnvironmentVariable("CHARLIES_CABIN_APK");
        if (string.IsNullOrEmpty(output))
            throw new InvalidOperationException("Set CHARLIES_CABIN_APK to the destination .apk path.");
        if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
            throw new InvalidOperationException("Run Unity with -buildTarget Android before export.");

        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = new[] { ScenePath },
            target = BuildTarget.Android,
            locationPathName = output,
            options = BuildOptions.None
        });
        if (report.summary.result != BuildResult.Succeeded)
            throw new InvalidOperationException("Quest APK build failed: " + report.summary.result);
        Debug.Log("[Cabin Setup] Android APK built.");
    }
}
