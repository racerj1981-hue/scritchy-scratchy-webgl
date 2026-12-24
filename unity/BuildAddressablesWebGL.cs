using System;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Build;
using UnityEditor.AddressableAssets.Settings;
using UnityEngine;

// Builds the Addressables content for WebGL into Library/com.unity.addressables/aa/WebGL.
// The player build copies that output into StreamingAssets itself (Addressables player build
// processor), so do not copy it into Assets/StreamingAssets: the player build fails on conflicts.
public static class BuildAddressablesWebGL
{
    public static void Build()
    {
        try
        {
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.WebGL)
            {
                EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.WebGL, BuildTarget.WebGL);
            }
            AddressableAssetSettings settings = AddressableAssetSettingsDefaultObject.Settings;
            if (settings == null)
            {
                Debug.LogError("ADDR BUILD: no AddressableAssetSettings");
                EditorApplication.Exit(1);
                return;
            }
            AddressableAssetSettings.BuildPlayerContent(out AddressablesPlayerBuildResult result);
            Debug.Log("ADDR BUILD RESULT: error=" + result.Error + " duration=" + result.Duration);
            if (!string.IsNullOrEmpty(result.Error))
            {
                EditorApplication.Exit(1);
            }
        }
        catch (Exception ex)
        {
            Debug.LogError("ADDR BUILD EXCEPTION: " + ex);
            EditorApplication.Exit(1);
        }
    }
}
