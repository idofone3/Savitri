using System;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>
/// Builds a headless Linux dedicated server. No networking code is defined here —
/// the project's netcode must supply the server-side NetworkManager.
/// </summary>
public static class DedicatedServerBuild
{
    public static void Perform()
    {
        string[] scenes = EditorBuildSettings.scenes
            .Where(scene => scene.enabled)
            .Select(scene => scene.path)
            .ToArray();

        if (scenes.Length == 0)
            throw new Exception("DedicatedServerBuild: no enabled scenes in EditorBuildSettings.");

        PlayerSettings.productName = "SavitriServer";
        PlayerSettings.dedicatedServerOptimizations = true;

        BuildPlayerOptions options = new BuildPlayerOptions
        {
            scenes = scenes,
            locationPathName = "Builds/Server/SavitriServer.x86_64",
            target = BuildTarget.StandaloneLinux64,
            subtarget = (int)StandaloneBuildSubtarget.Server,
            options = BuildOptions.None,
        };

        BuildReport report = BuildPipeline.BuildPlayer(options);
        if (report.summary.result != BuildResult.Succeeded)
            throw new Exception("Dedicated server build failed: " + report.summary.result);
    }
}
