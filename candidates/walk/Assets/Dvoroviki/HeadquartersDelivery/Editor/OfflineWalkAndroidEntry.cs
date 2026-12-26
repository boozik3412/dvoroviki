#nullable enable
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;

namespace Dvoroviki.HeadquartersDelivery.Client.Editor
{
    // Only the separately qualified disposable projection receives this Editor entry.
    // The external owner pins the project, tools, identity, inputs and fresh output before launch.
    public static class OfflineWalkAndroidEntry
    {
        public static void Build()
        {
            if (!Application.isBatchMode || Application.isPlaying || Application.unityVersion != "6000.3.24f1" ||
                Argument("-executeMethod") != "Dvoroviki.HeadquartersDelivery.Client.Editor.OfflineWalkAndroidEntry.Build" ||
                Argument("-buildTarget") != "Android" || EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android ||
                EditorUserBuildSettings.buildAppBundle || EditorUserBuildSettings.exportAsGoogleAndroidProject ||
                PlayerSettings.Android.useCustomKeystore ||
                EditorUserBuildSettings.androidBuildSystem != AndroidBuildSystem.Gradle ||
                !string.IsNullOrWhiteSpace(PlayerSettings.GetScriptingDefineSymbols(NamedBuildTarget.Android)))
                throw new InvalidOperationException("Isolated offline Android batch project required.");

            string root = Argument("-walkRoot").Replace('\\', '/');
            string output = Argument("-walkOutput").Replace('\\', '/');
            if (!Regex.IsMatch(root, @"\A[A-Za-z]:/DvorovikiBuilds/dv-offlinewalk-[A-Za-z0-9_-]+\z") ||
                !Regex.IsMatch(output, @"\A" + Regex.Escape(root) + @"/artifacts/walk-[A-Za-z0-9_-]+\.apk\z") ||
                !string.Equals(Argument("-projectPath").Replace('\\', '/'), root + "/client", StringComparison.OrdinalIgnoreCase) ||
                !SamePath(Application.dataPath, root + "/client/Assets"))
                throw new IOException("Wrong disposable root, actual Unity project or APK location.");
            CheckDirectory(Application.dataPath);
            CheckDirectory(root + "/client/ProjectSettings");
            string artifacts = root + "/artifacts";
            RequireFreshOutputRoot(root, artifacts);

            string package = Argument("-walkApplicationId");
            string label = Argument("-walkLabel");
            string version = Argument("-walkVersionName");
            string code = Argument("-walkVersionCode");
            if (!Regex.IsMatch(package, @"\A[a-z][a-z0-9_]*(\.[a-z][a-z0-9_]*)+\z") ||
                package.Length > 223 || package == "com.dvoroviki.mvp.preview" ||
                package == "com.dvoroviki.mvp.offlinebeta" || package == "com.dvoroviki.mvp.channel12test" ||
                package == PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android) ||
                label.Length > 64 || label.Any(char.IsControl) ||
                !Regex.IsMatch(version, @"\A[0-9]+(\.[0-9]+){2}([+-][A-Za-z0-9._-]+)?\z") ||
                !int.TryParse(code, NumberStyles.None, CultureInfo.InvariantCulture, out int versionCode) ||
                versionCode <= 0 || versionCode > 2100000000 || code != versionCode.ToString(CultureInfo.InvariantCulture))
                throw new ArgumentException("Explicit isolated application identity and version required.");

            // This claim survives failures. Never reuse this root or an existing artifact directory.
            using var claim = new FileStream(root + "/offline-walk.claim", FileMode.CreateNew, FileAccess.Write, FileShare.None);
            RequireFreshOutputRoot(root, artifacts);
            Directory.CreateDirectory(artifacts);
            CheckDirectory(artifacts);
            var android = NamedBuildTarget.Android;
            PlayerSettings.productName = label;
            PlayerSettings.SetApplicationIdentifier(android, package);
            PlayerSettings.bundleVersion = version;
            PlayerSettings.Android.bundleVersionCode = versionCode;
            PlayerSettings.SetScriptingBackend(android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = (AndroidSdkVersions)31;
            PlayerSettings.Android.targetSdkVersion = (AndroidSdkVersions)36;
            PlayerSettings.Android.buildApkPerCpuArchitecture = false;
            PlayerSettings.Android.forceInternetPermission = false;
            PlayerSettings.Android.forceSDCardPermission = false;
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.Portrait;
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.OpenGLES3 });

            if (PlayerSettings.GetApplicationIdentifier(android) != package || PlayerSettings.productName != label ||
                PlayerSettings.bundleVersion != version || PlayerSettings.Android.bundleVersionCode != versionCode ||
                PlayerSettings.Android.buildApkPerCpuArchitecture || PlayerSettings.Android.forceSDCardPermission)
                throw new InvalidOperationException("Android identity or packaging settings differ.");
            CheckDirectory(artifacts);
            if (Directory.EnumerateFileSystemEntries(artifacts).Any()) throw new IOException("Output collision.");
            var approved = new BuildPlayerOptions
            {
                target = BuildTarget.Android, locationPathName = Path.GetFullPath(output), options = BuildOptions.None
            };
            BuildReport report = OfflineWalkAndroidBuild.Build(approved);
            var summary = report.summary;
            Debug.Log($"OFFLINE_WALK_BUILD {summary.result} errors={summary.totalErrors} warnings={summary.totalWarnings}");
            if (summary.result != BuildResult.Succeeded || summary.totalErrors != 0 ||
                !SamePath(summary.outputPath, output) || !File.Exists(output) || new FileInfo(output).Length == 0)
                throw new InvalidOperationException("Offline walk build did not produce the requested APK.");
        }

        private static string Argument(string key)
        {
            string[] args = Environment.GetCommandLineArgs();
            int index = Array.FindIndex(args, x => string.Equals(x, key, StringComparison.OrdinalIgnoreCase));
            if (index < 0 || index + 1 >= args.Length || args[index] != key ||
                Array.FindLastIndex(args, x => string.Equals(x, key, StringComparison.OrdinalIgnoreCase)) != index ||
                string.IsNullOrWhiteSpace(args[index + 1]) || args[index + 1].StartsWith("-", StringComparison.Ordinal) ||
                args[index + 1].Trim() != args[index + 1])
                throw new ArgumentException("One explicit value required for " + key);
            return args[index + 1];
        }

        private static bool SamePath(string actual, string expected) =>
            Path.IsPathFullyQualified(actual) &&
            string.Equals(Path.GetFullPath(actual), Path.GetFullPath(expected), StringComparison.OrdinalIgnoreCase);

        private static void CheckDirectory(string directory)
        {
            for (DirectoryInfo? d = new DirectoryInfo(directory); d != null; d = d.Parent)
                if ((File.GetAttributes(d.FullName) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != FileAttributes.Directory)
                    throw new IOException("Missing or redirected directory.");
        }

        private static void RequireFreshOutputRoot(string root, string artifacts)
        {
            CheckDirectory(root);
            if (Directory.EnumerateFileSystemEntries(root).Any(path => SamePath(path, artifacts)))
                throw new IOException("A fresh artifact directory is required.");
        }
    }
}
