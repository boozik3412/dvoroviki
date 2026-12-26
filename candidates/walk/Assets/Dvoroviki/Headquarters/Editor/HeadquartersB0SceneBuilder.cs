using System;
using System.IO;
using System.Security.Cryptography;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Dvoroviki.Headquarters.Client.Editor
{
    /// <summary>Materialization is a later bridge/runtime operation, not source-prep proof.</summary>
    public static class HeadquartersB0SceneBuilder
    {
        public const string ScenePath = "Assets/Dvoroviki/Headquarters/Scenes/HeadquartersB0.unity";
        public const string CourtyardPath = "Assets/Dvoroviki/Headquarters/Art/ModernCourtyardV4.png";
        public const string ApprovedCourtyardSha256 =
            "e331712f8230be1515954b46548e5d629e069a2ad6d94244c51183d60ff8f3e1";

        [MenuItem("Dvoroviki/Headquarters/Build B0 Synthetic Scene")]
        public static void Build()
        {
            string sceneFile = AbsoluteAssetPath(ScenePath);
            if (File.Exists(sceneFile))
                throw new InvalidOperationException("B0 scene already exists; no overwrite is allowed.");
            string baselineFile = AbsoluteAssetPath(HeadquartersB0Composition.BaselineAssetPath);
            if (!File.Exists(baselineFile))
                throw new InvalidOperationException("Pinned B0 baseline is not materialized in Unity Assets.");
            string baselineSha = HashFile(baselineFile);
            if (!string.Equals(baselineSha, HeadquartersB0Composition.BaselineSha256, StringComparison.Ordinal))
                throw new InvalidOperationException("B0 baseline bytes do not match the pinned design baseline.");
            TextAsset baseline = AssetDatabase.LoadAssetAtPath<TextAsset>(HeadquartersB0Composition.BaselineAssetPath);
            if (baseline == null || !HeadquartersB0Composition.TryBuildRules(baseline.bytes, out _, out _))
                throw new InvalidOperationException("B0 baseline import or typed rules contract is invalid.");
            string courtyardFile = AbsoluteAssetPath(CourtyardPath);
            if (!File.Exists(courtyardFile))
                throw new InvalidOperationException("Approved V4 courtyard is not materialized in Unity Assets.");
            if (!string.Equals(HashFile(courtyardFile), ApprovedCourtyardSha256, StringComparison.Ordinal))
                throw new InvalidOperationException("Courtyard bytes do not match the approved V4 digest.");
            Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(CourtyardPath);
            if (sprite == null)
                throw new InvalidOperationException("Approved V4 courtyard must be imported as Sprite (2D and UI).");
            string directory = Path.GetDirectoryName(sceneFile);
            if (string.IsNullOrEmpty(directory)) throw new InvalidOperationException("Scene directory is unresolved.");
            Directory.CreateDirectory(directory);
            _ = AbsoluteAssetPath(ScenePath); // Recheck newly created ancestry before writing the scene.
            Scene previous = SceneManager.GetActiveScene();
            bool replacePristineBatchStartup = Application.isBatchMode &&
                previous.IsValid() && previous.isLoaded && string.IsNullOrEmpty(previous.path) &&
                !previous.isDirty && SceneManager.sceneCount == 1;
            if (Application.isBatchMode && previous.IsValid() && previous.isLoaded &&
                string.IsNullOrEmpty(previous.path) && !replacePristineBatchStartup)
                throw new InvalidOperationException("Batch startup scene is not a pristine single untitled scene.");
            // Unity refuses Additive while its fresh batch Editor has an unsaved Untitled scene.
            // Replace only that pristine process-local startup scene; interactive scenes stay Additive.
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,
                replacePristineBatchStartup ? NewSceneMode.Single : NewSceneMode.Additive);
            try
            {
                if (!replacePristineBatchStartup && !SceneManager.SetActiveScene(scene))
                    throw new InvalidOperationException("Cannot activate isolated B0 scene.");
                var root = new GameObject("HeadquartersB0SyntheticRoot", typeof(HeadquartersB0View),
                    typeof(HeadquartersB0Composition));
                root.GetComponent<HeadquartersB0Composition>().BindReferences(
                    root.GetComponent<HeadquartersB0View>(), baseline, sprite);
                SavePinnedScene(scene, EditorSceneManager.SaveScene);
            }
            finally
            {
                if (!replacePristineBatchStartup)
                {
                    if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
                    if (scene.IsValid() && scene.isLoaded) EditorSceneManager.CloseScene(scene, true);
                }
                // Single is already active and must remain loaded until this owned batch process exits.
            }
        }

        /// <summary>The same Editor-only call path is testable without writing a scene.</summary>
        public static void SavePinnedScene(Scene scene, Func<Scene, string, bool, bool> saveScene)
        {
            if (saveScene == null) throw new ArgumentNullException(nameof(saveScene));
            if (!saveScene(scene, ScenePath, false))
                throw new IOException("Unity did not save the B0 scene.");
        }

        private static string HashFile(string path)
        {
            using (var stream = File.OpenRead(path))
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        }

        private static string AbsoluteAssetPath(string assetPath)
        {
            if (!assetPath.StartsWith("Assets/", StringComparison.Ordinal) || assetPath.Contains(".."))
                throw new ArgumentException("Only fixed Assets paths are accepted.", nameof(assetPath));
            string relative = assetPath.Substring("Assets/".Length).Replace('/', Path.DirectorySeparatorChar);
            string assets = Path.GetFullPath(Application.dataPath);
            string full = Path.GetFullPath(Path.Combine(assets, relative));
            if (!full.StartsWith(assets + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Asset path leaves Unity Assets.");
            DirectoryInfo parent = new FileInfo(full).Directory;
            while (parent != null)
            {
                if (parent.Exists && (parent.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidOperationException("A reparse ancestor is not an owned Unity asset path.");
                parent = parent.Parent;
            }
            if (File.Exists(full) && (File.GetAttributes(full) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidOperationException("Asset target must be a regular file.");
            return full;
        }
    }
}
