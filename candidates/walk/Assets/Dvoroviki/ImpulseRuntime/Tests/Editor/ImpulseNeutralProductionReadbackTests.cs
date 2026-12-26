#nullable enable
using System;
using System.IO;
using System.Security.Cryptography;
using Dvoroviki.Headquarters.Client;
using Dvoroviki.ImpulseRuntime.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Dvoroviki.ImpulseRuntime.Tests.Editor
{
    /// <summary>Read-only continuation after the production save reached disk.</summary>
    public sealed class ImpulseNeutralProductionReadbackTests
    {
        private const string ScenePath = "Assets/Dvoroviki/Headquarters/Scenes/HeadquartersB0.unity";
        private const string SceneSha =
            "2f16582ecec7216c748c4e6bc34bb29a4cab901e625a88d7c9917385e07eab42";
        private const string FbxSha =
            "e727fea223506682bc6ecfe3e6522467eb2a5dcda058338b4a387128ef9874eb";

        [Test]
        public void SavedPrefabBindingAndG3SceneMatchFullPinnedProductionMap()
        {
            Assert.IsTrue(Application.isBatchMode);
            GameObject raw = AssetDatabase.LoadAssetAtPath<GameObject>(
                ImpulseNeutralImportPolicy.FbxPath);
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                ImpulseNeutralProductionPrefab.PrefabPath);
            ImpulseNeutralBinding binding = AssetDatabase.LoadAssetAtPath<ImpulseNeutralBinding>(
                ImpulseNeutralProductionPrefab.BindingPath);
            Assert.IsNotNull(raw);
            Assert.IsNotNull(prefab);
            Assert.IsNotNull(binding);
            Assert.AreEqual(FbxSha, binding.SourceFbxSha256);
            Assert.IsTrue(binding.TryValidate(out string reason), reason);
            Assert.AreEqual(ImpulseNeutralProductionPrefab.PrefabPath,
                AssetDatabase.GetAssetPath(binding.NeutralPrefab));
            Assert.AreEqual(26, prefab.GetComponentsInChildren<MeshRenderer>(true).Length);
            Assert.AreEqual(26, AssetDatabase.FindAssets("t:Mesh", new[] {
                "Assets/Dvoroviki/ImpulseRuntime/Art/Derived/Meshes" }).Length);
            Assert.AreEqual(9, AssetDatabase.FindAssets("t:Material", new[] {
                ImpulseNeutralMaterialAdapter.DerivedMaterialRoot }).Length);
            ImpulseNeutralPinnedProductionMap.VerifyPersisted(raw, prefab);
            foreach (MeshRenderer renderer in prefab.GetComponentsInChildren<MeshRenderer>(true))
            {
                MeshFilter filter = renderer.GetComponent<MeshFilter>();
                Assert.IsNotNull(filter);
                Assert.IsTrue(AssetDatabase.GetAssetPath(filter.sharedMesh).StartsWith(
                    "Assets/Dvoroviki/ImpulseRuntime/Art/Derived/Meshes/",
                    StringComparison.Ordinal));
                foreach (Material material in renderer.sharedMaterials)
                {
                    Assert.IsNotNull(material);
                    Assert.AreEqual(ImpulseNeutralMaterialAdapter.ShaderName,
                        material.shader.name);
                    Assert.IsTrue(ImpulseNeutralMaterialAdapter.IsKnownMaterial(material.name));
                    Assert.IsTrue(AssetDatabase.GetAssetPath(material).StartsWith(
                        ImpulseNeutralMaterialAdapter.DerivedMaterialRoot + "/",
                        StringComparison.Ordinal));
                }
            }
            Material hair = AssetDatabase.LoadAssetAtPath<Material>(
                ImpulseNeutralMaterialAdapter.DerivedMaterialRoot + "/" +
                ImpulseNeutralMaterialAdapter.HairName + ".mat");
            Assert.IsNotNull(hair);
            Assert.AreEqual(1f, hair.GetFloat("_HairMode"));
            Assert.AreNotEqual(hair.GetColor("_MainHairColor"),
                hair.GetColor("_AccentHairColor"));
            string sceneFile = AbsoluteAsset(ScenePath);
            Assert.AreEqual(SceneSha, HashFile(sceneFile));
            Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            GameObject root = FindRoot(scene);
            var serialized = new SerializedObject(root.GetComponent<HeadquartersB0View>());
            UnityEngine.Object reference = serialized.FindProperty(
                "neutralPreviewBinding").objectReferenceValue;
            Assert.IsNotNull(reference);
            Assert.AreEqual(ImpulseNeutralProductionPrefab.BindingPath,
                AssetDatabase.GetAssetPath(reference));
            string bindingGuid = AssetDatabase.AssetPathToGUID(
                ImpulseNeutralProductionPrefab.BindingPath);
            Assert.IsFalse(string.IsNullOrWhiteSpace(bindingGuid));
            Assert.AreEqual(bindingGuid, AssetDatabase.AssetPathToGUID(
                AssetDatabase.GetAssetPath(reference)));
            Assert.AreEqual(SceneSha, HashFile(sceneFile));
            Debug.Log("IMPULSE_PRODUCTION_READBACK_PASS meshes=26 materials=9 " +
                "binding_guid=" + bindingGuid + " prefab_guid=" +
                AssetDatabase.AssetPathToGUID(ImpulseNeutralProductionPrefab.PrefabPath) +
                " scene_sha=" + SceneSha);
        }

        private static GameObject FindRoot(Scene scene)
        {
            GameObject? found = null;
            foreach (GameObject root in scene.GetRootGameObjects())
                if (root.name == "HeadquartersB0SyntheticRoot")
                {
                    if (found != null) throw new InvalidDataException("Duplicate saved G3 root.");
                    found = root;
                }
            return found ?? throw new InvalidDataException("Saved G3 root missing.");
        }
        private static string AbsoluteAsset(string path) => Path.GetFullPath(Path.Combine(
            Application.dataPath, path.Substring("Assets/".Length)));
        private static string HashFile(string path)
        {
            using (var stream = File.OpenRead(path))
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "")
                    .ToLowerInvariant();
        }
    }
}
