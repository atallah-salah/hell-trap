using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class WebGLBuild
{
    const string Scene = "Assets/Tiptoe.unity";

    [MenuItem("Tiptoe/Build for WebGL")]
    public static void Build()
    {
        if (!File.Exists(Scene)) throw new Exception("Missing startup scene: " + Scene);

        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(Scene, true) };
        PlayerSettings.companyName = "Atallah";
        PlayerSettings.productName = "Hell Trap";
        PlayerSettings.defaultScreenWidth = 1280;
        PlayerSettings.defaultScreenHeight = 720;
        PlayerSettings.runInBackground = true;
        PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Disabled;
        PlayerSettings.WebGL.decompressionFallback = false;
        PlayerSettings.WebGL.template = "PROJECT:HellTrap";
        PlayerSettings.WebGL.dataCaching = true;

        var outDir = "WebGLBuild";
        if (Directory.Exists(outDir)) Directory.Delete(outDir, true);
        Directory.CreateDirectory(outDir);

        var opts = new BuildPlayerOptions
        {
            scenes = new[] { Scene },
            locationPathName = outDir,
            target = BuildTarget.WebGL,
            options = BuildOptions.None
        };

        var report = BuildPipeline.BuildPlayer(opts);
        Debug.Log("[HellTrap] WebGL build result: " + report.summary.result + " errors: " + report.summary.totalErrors + " warnings: " + report.summary.totalWarnings);
        if (report.summary.result != BuildResult.Succeeded)
        {
            EditorApplication.Exit(2);
        }
    }
}
