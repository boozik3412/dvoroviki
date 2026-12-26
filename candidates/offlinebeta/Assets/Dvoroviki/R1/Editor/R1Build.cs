#nullable enable
using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;

namespace Dvoroviki.R1.Editor
{
    public static class R1Build
    {
        public static void BuildWindows()
        {
            string project = Path.GetFullPath(Path.Combine(Application.dataPath, "../.."));
            string output = Path.GetFullPath(Argument("-r1Output"));
            string allowed = Path.GetFullPath(Path.Combine(project, "builds", "DV-R1-CLIENT")) + Path.DirectorySeparatorChar;
            if (!output.StartsWith(allowed, StringComparison.OrdinalIgnoreCase) || File.Exists(output)) throw new IOException("Fresh owned R1 Windows output required.");
            string settings = Path.GetFullPath(Path.Combine(Application.dataPath, "../ProjectSettings/ProjectSettings.asset"));
            byte[] original = File.ReadAllBytes(settings);
            try
            {
                // Keep MVP persistentDataPath stable. Isolated proofs use existing --mvp-proof-session.
                PlayerSettings.companyName = "Dvoroviki"; PlayerSettings.productName = "DvorovikiMVP";
                PlayerSettings.defaultScreenWidth = 412; PlayerSettings.defaultScreenHeight = 915;
                PlayerSettings.fullScreenMode = FullScreenMode.Windowed; PlayerSettings.resizableWindow = true; PlayerSettings.runInBackground = true;
                PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);
                PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64, false);
                PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64, new[] { GraphicsDeviceType.Direct3D11 });
                Directory.CreateDirectory(Path.GetDirectoryName(output)!);
                BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = new[] { "Assets/Dvoroviki/HeadquartersDelivery/Scenes/MvpFirstPlayable.unity", "Assets/Dvoroviki/Arenas/ChalkDuel/Scenes/ChalkDuelTechnical.unity" },
                    locationPathName = output, target = BuildTarget.StandaloneWindows64,
                    options = BuildOptions.None, extraScriptingDefines = new[] { "DV_OFFLINE_MVP", "DV_R1_CLIENT" }
                });
                var result = new Result { state = report.summary.result.ToString(), source = Argument("-r1Source"), engine = Application.unityVersion,
                    errors = report.summary.totalErrors, warnings = report.summary.totalWarnings, bytes = report.summary.totalSize };
                File.WriteAllText(Path.Combine(Path.GetDirectoryName(output)!, "build-result.json"), JsonUtility.ToJson(result, true));
                if (report.summary.result != BuildResult.Succeeded) throw new InvalidOperationException("R1 Windows build failed.");
            }
            finally { AssetDatabase.SaveAssets(); File.WriteAllBytes(settings, original); }
        }
        private static string Argument(string name)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < args.Length; i++) if (args[i] == name) return args[i + 1];
            throw new ArgumentException("Missing bounded build argument.");
        }
        [Serializable] private sealed class Result
        { public string state = "", source = "", engine = ""; public int errors, warnings; public ulong bytes; }
    }
}
