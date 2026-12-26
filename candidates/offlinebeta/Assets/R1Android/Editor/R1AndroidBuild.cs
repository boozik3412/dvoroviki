#nullable enable
using System;
using System.IO;
using UnityEditor;
using UnityEditor.Android;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;
using Dvoroviki.HeadquartersDelivery.Client.Editor;

namespace Dvoroviki.R1Android.Editor
{
    public static class R1AndroidBuild
    {
        public static void Android() => Build(true);
        public static void Windows() => Build(false);
        private static void Build(bool android)
        {
            const string root = "X:/Workspace/BuildTools/builds/dv-r1-android-20261023-c06";
            const string tools = "X:/UnityEditors/6000.3.24f1/Editor/Data/PlaybackEngines/AndroidPlayer";
            if (Application.unityVersion != "6000.3.24f1" || Path.GetFullPath(Application.dataPath).Replace('\\', '/') != root + "/client/Assets")
                throw new InvalidOperationException("Pinned C06 ASCII project and Unity required.");
            string output = Path.GetFullPath(Argument("-r1Output"));
            if (!output.StartsWith(Path.GetFullPath(root + "/builds/DV-R1-ANDROID-C06") + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || File.Exists(output))
                throw new IOException("Fresh own C06 build output required.");
            int version = int.Parse(Argument("-r1Version"));
            string settings = Path.GetFullPath(Application.dataPath + "/../ProjectSettings/ProjectSettings.asset");
            byte[] original = File.ReadAllBytes(settings);
            string sdk = AndroidExternalToolsSettings.sdkRootPath, ndk = AndroidExternalToolsSettings.ndkRootPath, jdk = AndroidExternalToolsSettings.jdkRootPath;
            try
            {
                C03ApprovedArtGate.ValidateOptional();
                MvpFirstPlayableBuild.PrepareScene();
                PlayerSettings.companyName = "Dvoroviki";
                PlayerSettings.productName = android ? "Дворовики MVP" : "DvorovikiMVP";
                PlayerSettings.bundleVersion = "0.4.2"; PlayerSettings.defaultInterfaceOrientation = UIOrientation.Portrait;
                BuildTarget target = android ? BuildTarget.Android : BuildTarget.StandaloneWindows64;
                if (android)
                {
                    if (version < 11) throw new InvalidOperationException("Android compatible update version must exceed10.");
                    AndroidExternalToolsSettings.sdkRootPath = tools + "/SDK"; AndroidExternalToolsSettings.ndkRootPath = tools + "/NDK"; AndroidExternalToolsSettings.jdkRootPath = tools + "/OpenJDK";
                    PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, "com.dvoroviki.mvp.preview");
                    PlayerSettings.Android.bundleVersionCode = version; PlayerSettings.Android.minSdkVersion = (AndroidSdkVersions)31;
                    PlayerSettings.Android.targetSdkVersion = (AndroidSdkVersions)36; PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
                    PlayerSettings.Android.useCustomKeystore = false; PlayerSettings.Android.forceInternetPermission = true; PlayerSettings.Android.forceSDCardPermission = false;
                    PlayerSettings.Android.buildApkPerCpuArchitecture = false;
                    PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
                    PlayerSettings.SetUseDefaultGraphicsAPIs(target, false); PlayerSettings.SetGraphicsAPIs(target, new[] { GraphicsDeviceType.OpenGLES3 });
                    EditorUserBuildSettings.buildAppBundle = false; EditorUserBuildSettings.exportAsGoogleAndroidProject = false;
                }
                else
                {
                    PlayerSettings.defaultScreenWidth = 412; PlayerSettings.defaultScreenHeight = 915;
                    PlayerSettings.fullScreenMode = FullScreenMode.Windowed; PlayerSettings.resizableWindow = true; PlayerSettings.runInBackground = true;
                    PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);
                    PlayerSettings.SetUseDefaultGraphicsAPIs(target, false); PlayerSettings.SetGraphicsAPIs(target, new[] { GraphicsDeviceType.Direct3D11 });
                }
                AssetDatabase.SaveAssets(); Directory.CreateDirectory(Path.GetDirectoryName(output)!);
                BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions { target = target, locationPathName = output,
                    scenes = new[] { MvpFirstPlayableBuild.ScenePath, "Assets/Dvoroviki/Arenas/ChalkDuel/Scenes/ChalkDuelTechnical.unity" },
                    options = BuildOptions.None, extraScriptingDefines = new[] { "DV_OFFLINE_MVP", "DV_R1_CLIENT", "DV_R1_INTERNAL_FIXTURE" } });
                File.WriteAllText(Path.Combine(Path.GetDirectoryName(output)!, "build-result.json"), JsonUtility.ToJson(new Result
                { result = report.summary.result.ToString(), errors = report.summary.totalErrors, warnings = report.summary.totalWarnings,
                    bytes = report.summary.totalSize, seconds = report.summary.totalTime.TotalSeconds, versionCode = version,
                    source = "b2a58ecdd4e4e87194761ad26856001c8e5aeeac+c75c24d5+C03+E02+C04-f0ddb604+C06-correctives" }, true));
                if (report.summary.result != BuildResult.Succeeded) throw new InvalidOperationException("R1 C06 build failed.");
            }
            finally
            {
                AndroidExternalToolsSettings.sdkRootPath = sdk; AndroidExternalToolsSettings.ndkRootPath = ndk; AndroidExternalToolsSettings.jdkRootPath = jdk;
                AssetDatabase.SaveAssets(); File.WriteAllBytes(settings, original); Debug.Log("R1_C06_SETTINGS_AND_TOOLS_RESTORED");
            }
        }
        private static string Argument(string name)
        { string[] args = Environment.GetCommandLineArgs(); for (int i = 0; i + 1 < args.Length; i++) if (args[i] == name) return args[i + 1]; throw new ArgumentException("Missing build argument " + name); }
        [Serializable] private sealed class Result
        { public string result = "", source = ""; public int errors, warnings, versionCode; public ulong bytes; public double seconds; }
    }
}
