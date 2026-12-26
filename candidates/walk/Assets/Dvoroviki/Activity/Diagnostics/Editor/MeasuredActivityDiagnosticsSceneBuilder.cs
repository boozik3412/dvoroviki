using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Dvoroviki.Activity.Diagnostics.Editor
{
    public static class MeasuredActivityDiagnosticsSceneBuilder
    {
        public const string ScenePath =
            "Assets/Dvoroviki/Activity/Diagnostics/Scenes/MeasuredActivityDiagnostics.unity";

        [MenuItem("Dvoroviki/Diagnostics/Validate Measured Activity Scene")]
        public static void ValidateCommittedScene()
        {
            if (!File.Exists(ScenePath))
                throw new InvalidOperationException("Diagnostic scene is missing: " + ScenePath);
            Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            GameObject[] roots = scene.GetRootGameObjects();
            if (roots.Length != 1 || roots[0].name != "Measured Activity Diagnostics" ||
                roots[0].GetComponents<Component>().Length != 2 ||
                roots[0].GetComponent<MeasuredActivityDiagnosticsView>() == null ||
                !roots[0].activeSelf)
                throw new InvalidOperationException("Diagnostic scene must contain only its adult view.");
            Debug.Log("DV_MEASURE002_SCENE result=PASS path=" + ScenePath);
        }

        // A recovery builder, deliberately create-new: the committed scene is never silently rewritten.
        public static void BuildFreshScene(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !path.StartsWith(
                    "Assets/Dvoroviki/Activity/Diagnostics/Scenes/", StringComparison.Ordinal) ||
                !path.EndsWith(".unity", StringComparison.Ordinal) ||
                path.Contains("..") || path.Contains("\\") || Path.IsPathRooted(path) ||
                File.Exists(path) || Directory.Exists(path))
                throw new InvalidOperationException("A fresh diagnostics scene path is required.");
            string directory = Path.GetDirectoryName(path)!;
            if (!Directory.Exists(directory) ||
                (new DirectoryInfo(directory).Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Diagnostic scene directory is missing or redirected.");
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            new GameObject("Measured Activity Diagnostics").AddComponent<MeasuredActivityDiagnosticsView>();
            if (!EditorSceneManager.SaveScene(scene, path))
                throw new IOException("Unable to save fresh diagnostic scene.");
        }
    }
}
