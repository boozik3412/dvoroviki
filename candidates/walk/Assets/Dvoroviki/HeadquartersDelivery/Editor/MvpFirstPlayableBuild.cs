#nullable enable
using System;
using System.IO;
using Dvoroviki.WalkConsumer.Client;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Dvoroviki.HeadquartersDelivery.Client.Editor
{
    public static class MvpFirstPlayableBuild
    {
        public const string ScenePath = "Assets/Dvoroviki/HeadquartersDelivery/Scenes/MvpFirstPlayable.unity";
        public static void PrepareScene()
        {
            if (Application.isPlaying) throw new InvalidOperationException("Build outside PlayMode.");
            if (File.Exists(ScenePath)) return;
            Scene previous = SceneManager.GetActiveScene();
            Scene copy = EditorSceneManager.OpenScene(B1HeroSceneBuilder.ScenePath, OpenSceneMode.Additive);
            try
            {
                GameObject[] roots = copy.GetRootGameObjects();
                if (roots.Length != 1) throw new InvalidDataException("Expected one accepted HQ root.");
                HeadquartersDeliveryRoot owner = roots[0].GetComponent<HeadquartersDeliveryRoot>();
                if (owner == null || !owner.IsHeroScene) throw new InvalidDataException("Accepted hero composition missing.");
                owner.MarkOfflineMvp();
                roots[0].AddComponent<WalkConsumerDemoRoot>();
                roots[0].AddComponent<SyntheticEventPreview>();
                roots[0].AddComponent<MvpPlaythroughProof>();
                Camera clear = roots[0].AddComponent<Camera>();
                clear.clearFlags = CameraClearFlags.SolidColor; clear.backgroundColor = Color.black;
                clear.cullingMask = 0; clear.depth = -100;
                roots[0].name = "DvorovikiMvpRoot";
                roots[0].SetActive(true);
                if (!EditorSceneManager.SaveScene(copy, ScenePath, true)) throw new IOException("Cannot save MVP scene.");
            }
            finally
            {
                if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
                if (copy.IsValid() && copy.isLoaded) EditorSceneManager.CloseScene(copy, true);
            }
        }

        public static void BuildWindows()
        {
            PrepareScene();
            string repository = Path.GetFullPath(Path.Combine(Application.dataPath, "../.."));
            string output = Argument("-mvpOutput") ?? throw new ArgumentException("Missing owned -mvpOutput.");
            output = Path.GetFullPath(output);
            string allowed = Path.Combine(repository, "builds", "DV-MVP002-UI") + Path.DirectorySeparatorChar;
            if (!output.StartsWith(allowed, StringComparison.OrdinalIgnoreCase) || File.Exists(output))
                throw new IOException("Fresh owned Windows output required.");
            string projectSettings = Path.Combine(Application.dataPath, "../ProjectSettings/ProjectSettings.asset");
            byte[] originalSettings = File.ReadAllBytes(projectSettings);
            string company = PlayerSettings.companyName, product = PlayerSettings.productName;
            int width = PlayerSettings.defaultScreenWidth, height = PlayerSettings.defaultScreenHeight;
            FullScreenMode mode = PlayerSettings.fullScreenMode;
            bool resize = PlayerSettings.resizableWindow, background = PlayerSettings.runInBackground;
            var backend = PlayerSettings.GetScriptingBackend(NamedBuildTarget.Standalone);
            var graphics = PlayerSettings.GetGraphicsAPIs(BuildTarget.StandaloneWindows64);
            bool automaticGraphics = PlayerSettings.GetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64);
            try
            {
                PlayerSettings.companyName = "Dvoroviki"; PlayerSettings.productName = "DvorovikiMVP";
                PlayerSettings.defaultScreenWidth = 412; PlayerSettings.defaultScreenHeight = 893;
                PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
                PlayerSettings.resizableWindow = false; PlayerSettings.runInBackground = true;
                PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);
                PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64, false);
                PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64, new[] { GraphicsDeviceType.Direct3D11 });
                Directory.CreateDirectory(Path.GetDirectoryName(output)!);
                BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = new[] { ScenePath, "Assets/Dvoroviki/Arenas/ChalkDuel/Scenes/ChalkDuelTechnical.unity" },
                    locationPathName = output, target = BuildTarget.StandaloneWindows64,
                    options = BuildOptions.None, extraScriptingDefines = new[] { "DV_OFFLINE_MVP" }
                });
                var result = new Result { result = report.summary.result.ToString(), errors = report.summary.totalErrors,
                    warnings = report.summary.totalWarnings, bytes = report.summary.totalSize,
                    seconds = report.summary.totalTime.TotalSeconds, unity = Application.unityVersion,
                    source = Argument("-mvpSource") ?? "WORKING_SOURCE", artifact = output };
                File.WriteAllText(Path.Combine(Path.GetDirectoryName(output)!, "build-result.json"), JsonUtility.ToJson(result, true));
                if (report.summary.result != BuildResult.Succeeded) throw new InvalidOperationException("Windows MVP build failed.");
                Debug.Log("MVP_WINDOWS_BUILD_SUCCEEDED " + output);
            }
            finally
            {
                PlayerSettings.companyName = company; PlayerSettings.productName = product;
                PlayerSettings.defaultScreenWidth = width; PlayerSettings.defaultScreenHeight = height;
                PlayerSettings.fullScreenMode = mode; PlayerSettings.resizableWindow = resize; PlayerSettings.runInBackground = background;
                PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, backend);
                PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64, graphics);
                PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64, automaticGraphics);
                AssetDatabase.SaveAssets();
                File.WriteAllBytes(projectSettings, originalSettings);
            }
        }
        private static string? Argument(string name)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < args.Length; i++) if (args[i] == name) return args[i + 1];
            return null;
        }
        [Serializable] private sealed class Result
        {
            public string result = "", unity = "", source = "", artifact = "";
            public int errors, warnings; public ulong bytes; public double seconds;
        }
    }
}
