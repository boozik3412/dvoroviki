using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Dvoroviki.ReceiptPrototype.Client;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Dvoroviki.ReceiptPrototype.Editor
{
    public static class ReceiptDiagnosticBuild
    {
        private const string ScenePath = "Assets/Dvoroviki/ReceiptPrototype/Scenes/ReceiptDiagnostic.unity";
        private const string DiagnosticPackage = "com.dvoroviki.internal.receipt";

        public static void ValidateInputs(string moduleVersion, bool hasInternet, bool cleartext,
            string androidDefines, InsecureHttpOption httpOption)
        {
            if (moduleVersion != "1.0.0" || !hasInternet || !cleartext ||
                androidDefines != "DV_INTERNAL_RECEIPT" || httpOption != InsecureHttpOption.DevelopmentOnly)
                throw new BuildFailedException("The owned INTERNAL network build inputs are missing or changed.");
        }

        public static void BuildAndroid()
        {
            string output = RequirePath("-dvReceiptOutput", ".apk");
            string info = RequirePath("-dvReceiptInfo", ".json");
            if (File.Exists(output) || File.Exists(info)) throw new BuildFailedException("Fresh diagnostic output is required.");
            if (Application.unityVersion != "6000.3.24f1") throw new BuildFailedException("Pinned Unity version mismatch.");
            ValidateStagedProject();
            if (PlayerSettings.Android.targetArchitectures != AndroidArchitecture.X86_64)
                throw new BuildFailedException("Diagnostic emulator build requires exactly x86_64.");

            string originalPackage = PlayerSettings.GetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.Android);
            string originalVersion = PlayerSettings.bundleVersion;
            try
            {
                PlayerSettings.SetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.Android, DiagnosticPackage);
                PlayerSettings.bundleVersion = "0.0.0-q012-internal";
                Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(Application.dataPath,
                    "Dvoroviki/ReceiptPrototype/Scenes/ReceiptDiagnostic.unity")));
                Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var camera = new GameObject("Diagnostic Camera").AddComponent<Camera>();
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(0.08f, 0.12f, 0.17f);
                new GameObject("INTERNAL Receipt Diagnostic").AddComponent<ReceiptDiagnosticBehaviour>();
                if (!EditorSceneManager.SaveScene(scene, ScenePath))
                    throw new BuildFailedException("Could not save the owned diagnostic scene.");
                AssetDatabase.Refresh();
                BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = new[] { ScenePath },
                    locationPathName = output,
                    target = BuildTarget.Android,
                    options = BuildOptions.Development
                });
                if (report.summary.result != BuildResult.Succeeded || report.summary.totalErrors != 0 || !File.Exists(output))
                    throw new BuildFailedException("INTERNAL diagnostic Android build failed.");
                string result = "{\"state\":\"built\",\"package\":\"" + DiagnosticPackage +
                    "\",\"output\":\"" + Escape(output) + "\",\"warnings\":" +
                    report.summary.totalWarnings + ",\"errors\":" + report.summary.totalErrors + "}";
                File.WriteAllText(info, result, Encoding.UTF8);
            }
            finally
            {
                PlayerSettings.SetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.Android, originalPackage);
                PlayerSettings.bundleVersion = originalVersion;
            }
        }

        private static void ValidateStagedProject()
        {
            string project = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string packages = File.ReadAllText(Path.Combine(project, "Packages/manifest.json"));
            string packageLock = File.ReadAllText(Path.Combine(project, "Packages/packages-lock.json"));
            string manifest = File.ReadAllText(Path.Combine(Application.dataPath, "Plugins/Android/AndroidManifest.xml"));
            bool pinned = Regex.IsMatch(packages,
                "\"com\\.unity\\.modules\\.unitywebrequest\"\\s*:\\s*\"1\\.0\\.0\"") &&
                Regex.IsMatch(packageLock,
                    "\"com\\.unity\\.modules\\.unitywebrequest\"\\s*:\\s*\\{\\s*\"version\"\\s*:\\s*\"1\\.0\\.0\"");
            int internetCount = Regex.Matches(manifest,
                "<uses-permission\\s+android:name=\"android\\.permission\\.INTERNET\"").Count;
            bool hasInternet = internetCount == 1 && !manifest.Contains("tools:node=\"remove\"");
            bool cleartext = manifest.Contains("android:usesCleartextTraffic=\"true\"");
            string defines = PlayerSettings.GetScriptingDefineSymbols(UnityEditor.Build.NamedBuildTarget.Android);
            ValidateInputs(pinned ? "1.0.0" : string.Empty, hasInternet, cleartext,
                defines, PlayerSettings.insecureHttpOption);
        }

        private static string RequirePath(string switchName, string extension)
        {
            string[] args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, switchName);
            if (index < 0 || index + 1 >= args.Length) throw new BuildFailedException("Missing diagnostic output argument.");
            string path = Path.GetFullPath(args[index + 1]);
            string project = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string runRoot = Directory.GetParent(Directory.GetParent(project).FullName).FullName;
            if (!path.StartsWith(runRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                !path.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
                throw new BuildFailedException("Diagnostic output must stay in the owned run directory.");
            return path;
        }

        private static string Escape(string value) => value.Replace("\\", "\\\\").Replace("\"", "\\\"");
    }
}
