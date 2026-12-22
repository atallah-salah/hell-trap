using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.Build.Reporting;
using UnityEngine;
using System.IO;

public static class LaptopBuild
{
    const string Scene = "Assets/Tiptoe.unity";
    [MenuItem("Tiptoe/Build for Windows")]
    public static void Windows()
    {
        if (!File.Exists(Scene))
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var s = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            if (!EditorSceneManager.SaveScene(s, Scene)) throw new Exception("Could not save startup scene.");
        }
        PlayerSettings.companyName = "Pip Quill";
        PlayerSettings.productName = "Tiptoe Tricks";
        PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
        PlayerSettings.defaultScreenWidth = 1280;
        PlayerSettings.defaultScreenHeight = 720;
        PlayerSettings.resizableWindow = true;
        Directory.CreateDirectory("Build/Windows");
        var report = BuildPipeline.BuildPlayer(new[] { Scene }, "Build/Windows/TiptoeTricks.exe", BuildTarget.StandaloneWindows64, BuildOptions.None);
        if (report.summary.result != BuildResult.Succeeded) throw new Exception("Build failed. See Unity log.");
        Debug.Log("Finished Build/Windows/TiptoeTricks.exe");
    }
}
class TiptoeTextures : AssetPostprocessor
{
    void OnPreprocessTexture()
    {
        if (!assetPath.StartsWith("Assets/Resources/")) return;
        var t = (TextureImporter)assetImporter;
        t.npotScale = TextureImporterNPOTScale.None; t.mipmapEnabled = false;
        t.textureCompression = TextureImporterCompression.Uncompressed;
        t.alphaIsTransparency = true; t.wrapMode = TextureWrapMode.Clamp; t.maxTextureSize = 2048;
    }
}
