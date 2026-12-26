#nullable enable
using System;
using System.IO;
using System.Security.Cryptography;
using Dvoroviki.Headquarters.Client;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Dvoroviki.WalkConsumer.Client.Editor
{
    /// <summary>One new technical copy of accepted G3; never rewrites its source scene.</summary>
    public static class WalkConsumerDemoSceneBuilder
    {
        public const string SourceScenePath =
            "Assets/Dvoroviki/Headquarters/Scenes/HeadquartersB0.unity";
        public const string DemoScenePath =
            "Assets/Dvoroviki/WalkConsumer/Scenes/WalkConsumerDemo.unity";
        public const string SourceSceneSha256 =
            "2f16582ecec7216c748c4e6bc34bb29a4cab901e625a88d7c9917385e07eab42";

        public static void CreateOnce()
        {
            string sourceFile = AbsoluteAssetPath(SourceScenePath);
            string targetFile = AbsoluteAssetPath(DemoScenePath);
            if (!File.Exists(sourceFile) || Hash(sourceFile) != SourceSceneSha256)
                throw new InvalidDataException("Accepted G3 scene bytes changed.");
            if (File.Exists(targetFile) || Directory.Exists(targetFile))
                throw new IOException("Technical walk scene output must be fresh.");
            string directory = Path.GetDirectoryName(targetFile) ??
                throw new InvalidOperationException("Walk scene directory is unresolved.");
            Directory.CreateDirectory(directory);
            _ = AbsoluteAssetPath(DemoScenePath);
            Scene previous = SceneManager.GetActiveScene();
            bool replacePristineBatchStartup = Application.isBatchMode &&
                previous.IsValid() && previous.isLoaded && string.IsNullOrEmpty(previous.path) &&
                !previous.isDirty && SceneManager.sceneCount == 1;
            if (Application.isBatchMode && previous.IsValid() && previous.isLoaded &&
                string.IsNullOrEmpty(previous.path) && !replacePristineBatchStartup)
                throw new InvalidOperationException("Batch startup scene is not pristine.");
            Scene opened = EditorSceneManager.OpenScene(SourceScenePath,
                replacePristineBatchStartup ? OpenSceneMode.Single : OpenSceneMode.Additive);
            try
            {
                if (!replacePristineBatchStartup && !SceneManager.SetActiveScene(opened))
                    throw new InvalidOperationException("Cannot activate isolated G3 source scene.");
                GameObject[] roots = opened.GetRootGameObjects();
                if (roots.Length != 1 || roots[0].name != "HeadquartersB0SyntheticRoot" ||
                    roots[0].GetComponent<HeadquartersB0View>() == null ||
                    roots[0].GetComponent<HeadquartersB0Composition>() == null ||
                    roots[0].GetComponent<WalkConsumerDemoRoot>() != null)
                    throw new InvalidDataException("G3 source scene is not the expected one-root composition.");
                roots[0].AddComponent<WalkConsumerDemoRoot>();
                roots[0].SetActive(false); // PlayMode injects an owned nonce before first Awake.
                if (!EditorSceneManager.SaveScene(opened, DemoScenePath, true))
                    throw new IOException("Unity did not save the fresh walk demo scene copy.");
                AssetDatabase.ImportAsset(DemoScenePath, ImportAssetOptions.ForceSynchronousImport);
                if (!File.Exists(targetFile) || Hash(sourceFile) != SourceSceneSha256)
                    throw new InvalidDataException("G3 source changed or walk scene is missing after save.");
            }
            finally
            {
                if (!replacePristineBatchStartup)
                {
                    if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
                    if (opened.IsValid() && opened.isLoaded) EditorSceneManager.CloseScene(opened, true);
                }
            }
        }

        private static string AbsoluteAssetPath(string assetPath)
        {
            if (!assetPath.StartsWith("Assets/", StringComparison.Ordinal) || assetPath.Contains(".."))
                throw new ArgumentException("Only fixed Unity Assets paths are supported.");
            string assets = Path.GetFullPath(Application.dataPath);
            string candidate = Path.GetFullPath(Path.Combine(assets,
                assetPath.Substring("Assets/".Length).Replace('/', Path.DirectorySeparatorChar)));
            if (!candidate.StartsWith(assets + Path.DirectorySeparatorChar,
                    StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Walk scene path escaped Assets.");
            DirectoryInfo? cursor = new FileInfo(candidate).Directory;
            while (cursor != null)
            {
                if (cursor.Exists && (cursor.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidOperationException("Walk scene crosses a reparse point.");
                cursor = cursor.Parent;
            }
            return candidate;
        }

        private static string Hash(string path)
        {
            using var stream = File.OpenRead(path);
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "")
                .ToLowerInvariant();
        }
    }
}
