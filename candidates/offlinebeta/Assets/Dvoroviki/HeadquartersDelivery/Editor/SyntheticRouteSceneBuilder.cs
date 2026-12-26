#nullable enable
using System;
using System.IO;
using System.Security.Cryptography;
using Dvoroviki.Headquarters.Client;
using Dvoroviki.ImpulseRuntime;
using Dvoroviki.WalkConsumer.Client;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Dvoroviki.HeadquartersDelivery.Client.Editor
{
    /// <summary>Fresh INTERNAL copy only. Never overwrites B1Hero, LocalRoute, art or BuildSettings.</summary>
    public static class SyntheticRouteSceneBuilder
    {
        public const string SourceSha256 = "993579cfcd44394df007a9952729cb100005b16cb4e3c28e4b80c15a9d89d5a7";
        public const string SourceMetaSha256 = "c1339c58a56dbe1f661f20027f719a9952992246b74c4a46e7be3e4ebd326ed1";

        [MenuItem("Dvoroviki/Headquarters/Build INTERNAL Synthetic B2 B3 Route")]
        public static void Build()
        {
            if (Application.isPlaying) throw new InvalidOperationException("Build the synthetic scene only outside PlayMode.");
            string source = Resolve(B1HeroSceneBuilder.ScenePath);
            string sourceMeta = Resolve(B1HeroSceneBuilder.ScenePath + ".meta");
            string destination = Resolve(HeadquartersDeliveryRoot.SyntheticScenePath);
            if (File.Exists(destination) || Directory.Exists(destination) || File.Exists(destination + ".meta"))
                throw new IOException("Fresh synthetic scene destination required; no overwrite.");
            if (Hash(source) != SourceSha256 || Hash(sourceMeta) != SourceMetaSha256)
                throw new InvalidDataException("Accepted hero route source drifted.");
            var binding = AssetDatabase.LoadAssetAtPath<ImpulseNeutralBinding>(B1HeroSceneBuilder.BindingPath);
            B1HeroSceneBuilder.ValidateFullHero(binding);
            Scene alreadyOpen = SceneManager.GetSceneByPath(B1HeroSceneBuilder.ScenePath);
            if (alreadyOpen.IsValid() && alreadyOpen.isLoaded) throw new InvalidOperationException("Close original hero scene before copying.");
            Scene previous = SceneManager.GetActiveScene();
            Scene copy = EditorSceneManager.OpenScene(B1HeroSceneBuilder.ScenePath, OpenSceneMode.Additive);
            try
            {
                GameObject[] roots = copy.GetRootGameObjects();
                if (roots.Length != 1 || roots[0].name != "B1HeroRoot") throw new InvalidDataException("Unexpected hero scene root.");
                var owner = roots[0].GetComponent<HeadquartersDeliveryRoot>();
                if (owner == null || !owner.IsHeroScene || roots[0].GetComponent<HeadquartersB0View>() == null ||
                    roots[0].GetComponent<WalkConsumerDemoRoot>() != null)
                    throw new InvalidDataException("Original hero composition is incomplete or already extended.");
                owner.MarkSyntheticWalkScene();
                roots[0].AddComponent<WalkConsumerDemoRoot>();
                roots[0].AddComponent<SyntheticEventPreview>();
                roots[0].name = "B2B3SyntheticRouteRoot";
                roots[0].SetActive(false); // Test injects nonce before activation; manual activation uses the explicit interactive fixture.
                if (!EditorSceneManager.SaveScene(copy, HeadquartersDeliveryRoot.SyntheticScenePath, true))
                    throw new IOException("Fresh synthetic scene save failed.");
                AssetDatabase.ImportAsset(HeadquartersDeliveryRoot.SyntheticScenePath);
                if (!File.Exists(destination) || Hash(source) != SourceSha256 || Hash(sourceMeta) != SourceMetaSha256)
                    throw new IOException("Scene copy failed readback or altered original source.");
            }
            finally
            {
                if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
                if (copy.IsValid() && copy.isLoaded) EditorSceneManager.CloseScene(copy, true);
            }
        }

        private static string Resolve(string relative)
        {
            if (!relative.StartsWith("Assets/", StringComparison.Ordinal) || relative.Contains(".."))
                throw new ArgumentException("Fixed Assets path required.");
            string root = Path.GetFullPath(Application.dataPath);
            string path = Path.GetFullPath(Path.Combine(root, relative.Substring(7)));
            if (!path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new IOException("Scene escaped Assets.");
            FileSystemInfo? item = new FileInfo(path);
            while (item != null)
            {
                if (item.Exists && (item.Attributes & FileAttributes.ReparsePoint) != 0) throw new IOException("Reparse scene path.");
                item = item is FileInfo file ? file.Directory : ((DirectoryInfo)item).Parent;
            }
            return path;
        }
        private static string Hash(string path)
        {
            using var stream = File.OpenRead(path); using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        }
    }
}
