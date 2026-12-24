using System;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class BuildWebGL
{
    public static void Build()
    {
        try
        {
            PlayerSettings.companyName = "Lunch Money Games";
            PlayerSettings.productName = "Scritchy Scratchy";
            PlayerSettings.runInBackground = true;
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Disabled;
            PlayerSettings.WebGL.decompressionFallback = false;
            PlayerSettings.WebGL.nameFilesAsHashes = false;
            PlayerSettings.WebGL.dataCaching = false;
            PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.FullWithStacktrace;
            PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.WebGL, ScriptingImplementation.IL2CPP);
            string outPath = "Builds/WebGL";
            string[] scenes = new string[]
            {
                "Assets/Scenes/Main Menu.unity",
                "Assets/Scenes/Game.unity",
                "Assets/Scenes/Persistent.unity"
            };
            BuildPlayerOptions opts = new BuildPlayerOptions();
            opts.scenes = scenes;
            opts.locationPathName = outPath;
            opts.target = BuildTarget.WebGL;
            opts.options = BuildOptions.None;
            BuildReport report = BuildPipeline.BuildPlayer(opts);
            Debug.Log("BUILD RESULT: " + report.summary.result + " errors=" + report.summary.totalErrors + " warnings=" + report.summary.totalWarnings + " size=" + report.summary.totalSize + " time=" + report.summary.totalTime);
            if (report.summary.result != BuildResult.Succeeded)
            {
                EditorApplication.Exit(1);
            }
        }
        catch (Exception ex)
        {
            Debug.LogError("BUILD EXCEPTION: " + ex);
            EditorApplication.Exit(1);
        }
    }
}
