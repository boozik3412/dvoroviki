#nullable enable
using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Dvoroviki.ExpeditionEvents.Client.Editor
{
    /// <summary>Creates one new owned technical scene; never edits an accepted scene.</summary>
    public static class ExpeditionEventSceneBuilder
    {
        public const string ScenePath =
            "Assets/Dvoroviki/ExpeditionEvents/Scenes/ExpeditionEventDemo.unity";

        public static void CreateOnce()
        {
            _ = ExpeditionEventCatalog.LoadPinned();
            string output = AbsoluteAssetPath(ScenePath);
            if (File.Exists(output) || Directory.Exists(output))
                throw new IOException("Expedition event demo scene output must be fresh.");
            string directory = Path.GetDirectoryName(output) ??
                throw new InvalidOperationException("Event scene directory is unresolved.");
            Directory.CreateDirectory(directory);
            _ = AbsoluteAssetPath(ScenePath);
            Scene previous = SceneManager.GetActiveScene();
            bool pristineBatch = Application.isBatchMode && previous.IsValid() && previous.isLoaded &&
                string.IsNullOrEmpty(previous.path) && !previous.isDirty && SceneManager.sceneCount == 1;
            if (Application.isBatchMode && previous.IsValid() && previous.isLoaded &&
                string.IsNullOrEmpty(previous.path) && !pristineBatch)
                throw new InvalidOperationException("Batch startup scene is not pristine.");
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,
                pristineBatch ? NewSceneMode.Single : NewSceneMode.Additive);
            try
            {
                if (!pristineBatch && !SceneManager.SetActiveScene(scene))
                    throw new InvalidOperationException("Cannot activate isolated event scene.");
                var root = new GameObject("ExpeditionEventTechnicalRoot",
                    typeof(ExpeditionEventDemoRoot));
                root.SetActive(false); // PlayMode binds an owned nonce/snapshot before Awake/Start.
                if (!EditorSceneManager.SaveScene(scene, ScenePath, false))
                    throw new IOException("Unity did not save the fresh event demo scene.");
                AssetDatabase.ImportAsset(ScenePath, ImportAssetOptions.ForceSynchronousImport);
                if (!File.Exists(output) || scene.GetRootGameObjects().Length != 1)
                    throw new InvalidDataException("Owned event scene was not materialized.");
            }
            finally
            {
                if (!pristineBatch)
                {
                    if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
                    if (scene.IsValid() && scene.isLoaded) EditorSceneManager.CloseScene(scene, true);
                }
            }
        }

        private static string AbsoluteAssetPath(string assetPath)
        {
            if (!assetPath.StartsWith("Assets/", StringComparison.Ordinal) || assetPath.Contains(".."))
                throw new ArgumentException("Only fixed Assets paths are supported.");
            string assets = Path.GetFullPath(Application.dataPath);
            string result = Path.GetFullPath(Path.Combine(assets,
                assetPath.Substring("Assets/".Length).Replace('/', Path.DirectorySeparatorChar)));
            if (!result.StartsWith(assets + Path.DirectorySeparatorChar,
                    StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Event scene path escaped Assets.");
            DirectoryInfo? cursor = new FileInfo(result).Directory;
            while (cursor != null)
            {
                if (cursor.Exists && (cursor.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidOperationException("Event scene crosses a reparse point.");
                cursor = cursor.Parent;
            }
            return result;
        }
    }
}
