#nullable enable
using System;
using Dvoroviki.ImpulseRuntime.Editor;
using NUnit.Framework;
using UnityEngine;

namespace Dvoroviki.ImpulseRuntime.Tests.Editor
{
    public sealed class ImpulseNeutralImportContractTests
    {
        private const string FbxPath =
            "Assets/Dvoroviki/ImpulseRuntime/Art/Impulse_Neutral.fbx";
        private const string BindingPath =
            "Assets/Dvoroviki/ImpulseRuntime/Art/Impulse_Neutral.asset";
        private const string ProductionPath =
            "Assets/Dvoroviki/ImpulseRuntime/Art/Impulse_Neutral_Production.prefab";

        [Test]
        public void ImportRequestRequiresFreshOwnedPathsAndEveryExactPin()
        {
            ImpulseNeutralImportRequest request = Request();
            Assert.IsTrue(ImpulseNeutralSourceImporter.TryValidateRequest(request, out _));

            request.FbxAssetPath = "Assets/Dvoroviki/Resources/Impulse_Neutral.fbx";
            Assert.IsFalse(ImpulseNeutralSourceImporter.TryValidateRequest(request, out _));
            request.FbxAssetPath = FbxPath;
            request.FilePins[0].Sha256 = new string('A', 64);
            Assert.IsFalse(ImpulseNeutralSourceImporter.TryValidateRequest(request, out _));
            request.FilePins[0].Sha256 = new string('a', 64);
            request.FilePins[1].AssetPath = FbxPath;
            Assert.IsFalse(ImpulseNeutralSourceImporter.TryValidateRequest(request, out _));
            request.FilePins[1].AssetPath =
                "Assets/Dvoroviki/ImpulseRuntime/Art/Textures/neutral.png";
            request.BindingAssetPath =
                "Assets/Dvoroviki/ImpulseRuntime/Art/../foreign.asset";
            Assert.IsFalse(ImpulseNeutralSourceImporter.TryValidateRequest(request, out _));
            request.BindingAssetPath = BindingPath;
            request.FilePins[1].AssetPath =
                "Assets/Dvoroviki/ImpulseRuntime/Art/.tripo/private.json";
            Assert.IsFalse(ImpulseNeutralSourceImporter.TryValidateRequest(request, out _),
                "Provider-private paths must not become a neutral input pin.");
            request.FilePins[1].AssetPath =
                "Assets/Dvoroviki/ImpulseRuntime/Art/corner_normals.f32";
            Assert.IsTrue(ImpulseNeutralSourceImporter.TryValidateRequest(request, out _));
        }

        [Test]
        public void StaticBodyAndHairAreRequiredAndForeignComponentsFailClosed()
        {
            GameObject root = new GameObject("NeutralFixture");
            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cube);
            GameObject hair = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ImpulseNeutralBinding binding = ScriptableObject.CreateInstance<ImpulseNeutralBinding>();
            try
            {
                body.name = "Body"; hair.name = "Hair";
                UnityEngine.Object.DestroyImmediate(body.GetComponent<Collider>());
                UnityEngine.Object.DestroyImmediate(hair.GetComponent<Collider>());
                body.transform.SetParent(root.transform, false);
                hair.transform.SetParent(root.transform, false);
                binding.Configure(root, new string('a', 64), "Body", "Hair", Vector3.forward);
                Assert.IsTrue(binding.TryValidate(out string reason), reason);
                Assert.AreEqual("Body", binding.BodyRootPath);
                Assert.AreEqual("Hair", binding.HairRootPath);

                Camera foreign = root.AddComponent<Camera>();
                Assert.IsFalse(binding.TryValidate(out reason));
                Assert.AreEqual("non_static_component", reason);
                UnityEngine.Object.DestroyImmediate(foreign);
                hair.transform.SetParent(body.transform, false);
                Assert.IsFalse(binding.TryValidate(out reason));
                Assert.AreEqual("body_hair_separation", reason);
                binding.Configure(root, new string('a', 64), ".", "Body/Hair", Vector3.forward);
                Assert.IsTrue(binding.TryValidate(out reason),
                    "A unique Head/HairAttachment subtree can remain nested in the approved FBX.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(binding);
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static ImpulseNeutralImportRequest Request() => new ImpulseNeutralImportRequest
        {
            FbxAssetPath = FbxPath,
            ProductionPrefabAssetPath = ProductionPath,
            BindingAssetPath = BindingPath,
            BodyRootPath = "Body",
            HairRootPath = "Hair",
            FilePins = new[]
            {
                new ImpulseNeutralFilePin { AssetPath = FbxPath, Sha256 = new string('a', 64) },
                new ImpulseNeutralFilePin
                {
                    AssetPath = "Assets/Dvoroviki/ImpulseRuntime/Art/Textures/neutral.png",
                    Sha256 = new string('b', 64)
                }
            }
        };
    }
}
