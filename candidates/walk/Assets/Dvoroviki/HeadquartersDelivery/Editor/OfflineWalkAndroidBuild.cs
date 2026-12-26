#nullable enable
using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

namespace Dvoroviki.HeadquartersDelivery.Client.Editor
{
    // Only the isolated projection contains this adapter. The caller owns the output
    // and the approved application identity. No CLI entry, project edits or target switching.
    public static class OfflineWalkAndroidBuild
    {
        public static BuildReport Build(BuildPlayerOptions approved)
        {
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android ||
                approved.target != BuildTarget.Android || approved.options != BuildOptions.None ||
                string.IsNullOrEmpty(approved.locationPathName) ||
                !Path.IsPathFullyQualified(approved.locationPathName) ||
                !approved.locationPathName.EndsWith(".apk", StringComparison.OrdinalIgnoreCase) ||
                File.Exists(approved.locationPathName) || Directory.Exists(approved.locationPathName) ||
                EditorUserBuildSettings.exportAsGoogleAndroidProject || EditorUserBuildSettings.buildAppBundle)
                throw new InvalidOperationException("Fresh approved Android APK options required.");
            if (!string.IsNullOrWhiteSpace(PlayerSettings.GetScriptingDefineSymbols(NamedBuildTarget.Android)) ||
                (approved.extraScriptingDefines?.Length ?? 0) != 0 ||
                PlayerSettings.Android.forceInternetPermission ||
                PlayerSettings.Android.targetArchitectures != AndroidArchitecture.ARM64 ||
                PlayerSettings.GetScriptingBackend(NamedBuildTarget.Android) != ScriptingImplementation.IL2CPP ||
                (int)PlayerSettings.Android.minSdkVersion != 31 || (int)PlayerSettings.Android.targetSdkVersion != 36)
                throw new InvalidOperationException("The isolated offline Android build configuration differs.");
            const string duel = "Assets/Dvoroviki/Arenas/ChalkDuel/Scenes/ChalkDuelTechnical.unity";
            if (!File.Exists(MvpFirstPlayableBuild.ScenePath) || !File.Exists(duel))
                throw new InvalidDataException("Both original game scenes are required.");
            approved.scenes = new[] { MvpFirstPlayableBuild.ScenePath, duel };
            approved.extraScriptingDefines = new[] { "DV_OFFLINE_MVP", "DV_OFFLINE_WALK_LOCAL_FIND" };
            return BuildPipeline.BuildPlayer(approved);
        }
    }
}
