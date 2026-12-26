#nullable enable
using System;
using System.IO;
using System.Security.Cryptography;
using Dvoroviki.Headquarters.Client;
using Dvoroviki.ImpulseRuntime;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Dvoroviki.HeadquartersDelivery.Client.Editor
{
    /// <summary>Copies the accepted G3/V4 route to a fresh Editor scene with verified hero content.</summary>
    public static class B1HeroSceneBuilder
    {
        public const string ScenePath =
            "Assets/Dvoroviki/HeadquartersDelivery/Scenes/B1Hero.unity";
        public const string BindingPath =
            "Assets/Dvoroviki/HeadquartersDelivery/HeroContent/B1HeroBinding.asset";
        public const string HeroContentRoot =
            "Assets/Dvoroviki/HeadquartersDelivery/HeroContent/";
        private const string AcceptedRouteSceneSha =
            "18b281fbef5b5045ad9057731ad4c6ad24467cbefa36d818a40422c3ebe52189";
        private const long AcceptedRouteSceneBytes = 5627;
        private const string AcceptedRouteMetaSha =
            "bbe855a1024de8a930477edcf2e8eea6dc7ac79d22509b371310e7c0d761132c";
        private const long BodyTriangles = 140681;
        private const long HairTriangles = 1431666;

        [MenuItem("Dvoroviki/Headquarters/Build B1 Hero Scene")]
        public static void Build()
        {
            string sourceFile = AbsoluteAssetPath(HeadquartersDeliveryRoot.ScenePath);
            string sourceMeta = AbsoluteAssetPath(HeadquartersDeliveryRoot.ScenePath + ".meta");
            string destination = AbsoluteAssetPath(ScenePath);
            if (File.Exists(destination) || AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null)
                throw new IOException("B1 hero scene already exists; no overwrite.");
            if (new FileInfo(sourceFile).Length != AcceptedRouteSceneBytes ||
                HashFile(sourceFile) != AcceptedRouteSceneSha ||
                HashFile(sourceMeta) != AcceptedRouteMetaSha)
                throw new InvalidDataException("Accepted local route scene changed.");
            Scene alreadyOpen = SceneManager.GetSceneByPath(HeadquartersDeliveryRoot.ScenePath);
            if (alreadyOpen.IsValid() && alreadyOpen.isLoaded)
                throw new InvalidOperationException("Close the source route scene before making a copy.");
            ImpulseNeutralBinding? binding =
                AssetDatabase.LoadAssetAtPath<ImpulseNeutralBinding>(BindingPath);
            ValidateFullHero(binding);

            Scene previous = SceneManager.GetActiveScene();
            Scene copied = EditorSceneManager.OpenScene(HeadquartersDeliveryRoot.ScenePath,
                OpenSceneMode.Additive);
            try
            {
                if (!copied.IsValid() || !copied.isLoaded ||
                    !SceneManager.SetActiveScene(copied))
                    throw new InvalidOperationException("Accepted route scene did not open in isolation.");
                GameObject[] roots = copied.GetRootGameObjects();
                if (roots.Length != 1 || roots[0].name != "B1B3LocalRouteRoot")
                    throw new InvalidDataException("Accepted route root is incomplete.");
                HeadquartersDeliveryRoot? delivery =
                    roots[0].GetComponent<HeadquartersDeliveryRoot>();
                if (delivery == null) throw new InvalidDataException("Delivery root is missing.");
                HeadquartersB0View? view = roots[0].GetComponent<HeadquartersB0View>();
                if (view == null) throw new InvalidDataException("G3 view is missing.");
                delivery.MarkHeroScene();
                view.SetNeutralPreviewBinding(binding);
                roots[0].name = "B1HeroRoot";
                EditorSceneManager.MarkSceneDirty(copied);
                if (!EditorSceneManager.SaveScene(copied, ScenePath, false))
                    throw new IOException("Unity did not save the fresh B1 hero scene.");
                AssetDatabase.ImportAsset(ScenePath);
                if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) == null ||
                    HashFile(sourceFile) != AcceptedRouteSceneSha ||
                    HashFile(sourceMeta) != AcceptedRouteMetaSha)
                    throw new IOException("B1 scene readback or original route changed.");
            }
            finally
            {
                if (previous.IsValid() && previous.isLoaded)
                    SceneManager.SetActiveScene(previous);
                if (copied.IsValid() && copied.isLoaded)
                    EditorSceneManager.CloseScene(copied, true);
            }
        }

        public static void ValidateFullHero(ImpulseNeutralBinding? binding)
        {
            if (binding == null) throw new InvalidDataException("B1 hero binding is missing.");
            if (!binding.TryValidate(out string reason))
                throw new InvalidDataException("B1 hero binding is invalid: " + reason);
            string prefabPath = AssetDatabase.GetAssetPath(binding.NeutralPrefab);
            if (!prefabPath.StartsWith(HeroContentRoot, StringComparison.Ordinal) ||
                !prefabPath.EndsWith(".prefab", StringComparison.Ordinal))
                throw new InvalidDataException("Hero prefab must be owned HeroContent, not the old preview.");
            _ = AbsoluteAssetPath(BindingPath);
            _ = AbsoluteAssetPath(prefabPath);
            _ = B1HeroContentInstaller.ValidateInstalledRevision();
            Material installedSkin = AssetDatabase.LoadAssetAtPath<Material>(B1HeroContentInstaller.SkinMaterialPath) ??
                throw new InvalidDataException("Installed hero skin material missing.");
            Transform root = binding.NeutralPrefab!.transform;
            Transform? hair = root.Find(binding.HairRootPath);
            if (hair == null) throw new InvalidDataException("Approved hair subtree is missing.");
            int bodyMeshes = 0, hairMeshes = 0;
            long bodyTriangles = 0, hairTriangles = 0;
            bool leftEye = false, rightEye = false, teeth = false, tongue = false;
            int baseSkinSlots = 0;
            foreach (MeshRenderer renderer in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                Mesh? mesh = renderer.GetComponent<MeshFilter>()?.sharedMesh;
                if (mesh == null) throw new InvalidDataException("Hero renderer has no mesh.");
                long triangles = 0;
                for (int submesh = 0; submesh < mesh.subMeshCount; submesh++)
                    triangles = checked(triangles + (long)(mesh.GetIndexCount(submesh) / 3));
                if (renderer.transform.IsChildOf(hair))
                { hairMeshes++; hairTriangles = checked(hairTriangles + triangles); }
                else
                {
                    bodyMeshes++; bodyTriangles = checked(bodyTriangles + triangles);
                    string name = renderer.name;
                    if (name == "Neutral_Impulse_Base")
                    {
                        if (renderer.sharedMaterials.Length < 1 || renderer.sharedMaterials[0] != installedSkin)
                            throw new InvalidDataException("Hero Base does not reference the validated skin revision.");
                        baseSkinSlots++;
                    }
                    leftEye |= name.Contains("EyeSurface_L", StringComparison.Ordinal);
                    rightEye |= name.Contains("EyeSurface_R", StringComparison.Ordinal);
                    teeth |= name.Contains("Tooth", StringComparison.Ordinal);
                    tongue |= name.Contains("Tongue", StringComparison.Ordinal);
                }
            }
            if (bodyMeshes != 25 || hairMeshes < 1 || bodyTriangles != BodyTriangles ||
                hairTriangles != HairTriangles || !leftEye || !rightEye || !teeth || !tongue || baseSkinSlots != 1)
                throw new InvalidDataException("Full 25-body-plus-approved-hair hero is incomplete.");
        }

        private static string AbsoluteAssetPath(string assetPath)
        {
            if (!assetPath.StartsWith("Assets/", StringComparison.Ordinal) ||
                assetPath.Contains("..", StringComparison.Ordinal))
                throw new ArgumentException("Only fixed Assets paths allowed.", nameof(assetPath));
            string assets = Path.GetFullPath(Application.dataPath);
            string full = Path.GetFullPath(Path.Combine(assets,
                assetPath.Substring(7).Replace('/', Path.DirectorySeparatorChar)));
            if (!full.StartsWith(assets + Path.DirectorySeparatorChar,
                    StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("B1 asset escaped Unity Assets.");
            FileSystemInfo? cursor = new FileInfo(full);
            while (cursor != null)
            {
                if (cursor.Exists && (cursor.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("B1 asset has a reparse ancestor.");
                cursor = cursor is FileInfo file ? file.Directory : ((DirectoryInfo)cursor).Parent;
            }
            return full;
        }

        private static string HashFile(string path)
        {
            using var file = File.OpenRead(path);
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(file)).Replace("-", string.Empty)
                .ToLowerInvariant();
        }
    }
}
