#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Dvoroviki.HeadquartersDelivery.Client.Editor;
using Dvoroviki.ImpulseRuntime;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Dvoroviki.HeadquartersDelivery.Tests.Editor
{
    public sealed class B1HeroUv01RestorationImportTests
    {
        private const string Root = "Assets/Dvoroviki/HeadquartersDelivery/HeroContent/Inputs/";
        private const string NewRoot = Root + "Uv01Restoration01/";
        private const string Prefab = "Assets/Dvoroviki/HeadquartersDelivery/HeroContent/B1HeroFull.prefab";
        private const string NewAlbedoGuid = "a8fe145064f14289a99eaf43b481fc85";
        private const string NewRoughnessGuid = "d7a88ff4afc64b69a7cf301a028a42bb";

        [Test]
        public void ExactRestorationManifestTexturesAndPreservedHeroImport()
        {
            string output = RequiredOutput("import");
            Assert.IsFalse(Directory.Exists(output));
            Directory.CreateDirectory(output);
            string manifest = HashAsset(NewRoot + "manifest.json");
            Assert.AreEqual(RequiredSha("DV_B1_HERO_UV01_RESTORATION_MANIFEST_SHA"), manifest);
            foreach (string name in new[] { "albedo", "roughness", "mask" })
            {
                string asset = NewRoot + "skin2_" + name + ".png";
                TextureImporter importer = AssetImporter.GetAtPath(asset) as TextureImporter ??
                    throw new InvalidDataException("Restored texture importer missing.");
                Texture2D texture = AssetDatabase.LoadAssetAtPath<Texture2D>(asset) ??
                    throw new InvalidDataException("Restored texture missing.");
                Assert.AreEqual(name == "albedo", importer.sRGBTexture);
                Assert.IsFalse(importer.mipmapEnabled);
                Assert.AreEqual(FilterMode.Bilinear, importer.filterMode);
                Assert.AreEqual(TextureImporterCompression.Uncompressed, importer.textureCompression);
                Assert.AreEqual(2048, texture.width);
                Assert.AreEqual(2048, texture.height);
                Assert.AreEqual(1, texture.mipmapCount);
            }
            Assert.AreEqual("365749ba5bd1883723e6099a017f3bd30e7792b9404c63ad2ee75f57589b4af3",
                HashAsset(NewRoot + "skin2_mask.png"));
            Assert.AreEqual(HashAsset(Root + "Skin2Correction01/skin2_mask.png"),
                HashAsset(NewRoot + "skin2_mask.png"));
            Assert.AreEqual("3dad12763b26a35ca8757b723a5aff878bb8b26e64e7c0bd6df2de5260493524", HashAsset(Prefab));
            Assert.AreEqual("e867156434a2220794dea6dd7b3c7a505f302114d3c7fd9cb78d987c9ce634c6",
                HashAsset(B1HeroSceneBuilder.BindingPath));
            Assert.AreEqual(RequiredSha("DV_B1_HERO_UV01_RESTORATION_MATERIAL_SHA"),
                HashAsset(B1HeroContentInstaller.SkinMaterialPath));
            ImpulseNeutralBinding binding = AssetDatabase.LoadAssetAtPath<ImpulseNeutralBinding>(B1HeroSceneBuilder.BindingPath) ??
                throw new InvalidDataException("Hero binding missing.");
            B1HeroSceneBuilder.ValidateFullHero(binding);
            Material skin = AssetDatabase.LoadAssetAtPath<Material>(B1HeroContentInstaller.SkinMaterialPath) ??
                throw new InvalidDataException("Restored material missing.");
            Assert.AreEqual(NewRoot + "skin2_albedo.png", AssetDatabase.GetAssetPath(skin.GetTexture("_BaseMap")));
            Assert.AreEqual(NewRoot + "skin2_roughness.png", AssetDatabase.GetAssetPath(skin.GetTexture("_RoughnessMap")));
            Assert.AreEqual(NewAlbedoGuid, AssetDatabase.AssetPathToGUID(NewRoot + "skin2_albedo.png"));
            Assert.AreEqual(NewRoughnessGuid, AssetDatabase.AssetPathToGUID(NewRoot + "skin2_roughness.png"));
            VerifyRendererReferences(binding.NeutralPrefab!, skin);
            WriteNew(Path.Combine(output, "import.json"),
                "{\"state\":\"RESTORATION_IMPORT_PASS\",\"manifest_sha256\":\"" + manifest +
                "\",\"mask_exact\":true,\"prefab_binding_exact\":true,\"base_slot0_only\":true}");
        }

        [Test]
        public void ThreeExactRevisionsRecoverAndMixedOrWrongRevisionFailBeforeWrites()
        {
            int attempt = Attempt();
            string output = RequiredOutput("recovery");
            Assert.IsFalse(Directory.Exists(output));
            Directory.CreateDirectory(output);
            string materialHash = HashAsset(B1HeroContentInstaller.SkinMaterialPath);
            Assert.AreEqual(RequiredSha("DV_B1_HERO_UV01_RESTORATION_MATERIAL_SHA"), materialHash);
            var revisions = new[] { B1HeroContentInstaller.SkinRevision.Original,
                B1HeroContentInstaller.SkinRevision.Correction01, B1HeroContentInstaller.SkinRevision.Uv01Restoration01 };
            var inputs = new Dictionary<B1HeroContentInstaller.SkinRevision, B1HeroContentInstaller.PinnedTexture[]>();
            foreach (B1HeroContentInstaller.SkinRevision revision in revisions)
            {
                string input = revision == B1HeroContentInstaller.SkinRevision.Original ? Root :
                    revision == B1HeroContentInstaller.SkinRevision.Correction01 ? Root + "Skin2Correction01/" : NewRoot;
                inputs.Add(revision, new[] { Pin(input + "skin2_albedo.png"), Pin(input + "skin2_roughness.png"), Pin(input + "skin2_mask.png") });
                PrepareRetainedMaterial(revision, attempt);
            }
            B1HeroContentInstaller.PinnedTexture[] old = inputs[B1HeroContentInstaller.SkinRevision.Original];
            B1HeroContentInstaller.PinnedTexture[] corrected = inputs[B1HeroContentInstaller.SkinRevision.Correction01];
            B1HeroContentInstaller.PinnedTexture[] restored = inputs[B1HeroContentInstaller.SkinRevision.Uv01Restoration01];
            Assert.Throws<InvalidDataException>(() => B1HeroContentInstaller.RecoverRestorationScratch(
                restored[0], corrected[1], restored[2], B1HeroContentInstaller.SkinRevision.Uv01Restoration01, attempt));
            Assert.Throws<InvalidDataException>(() => B1HeroContentInstaller.RecoverRestorationScratch(
                restored[0], restored[1], restored[2], B1HeroContentInstaller.SkinRevision.Correction01, attempt));
            Assert.Throws<InvalidDataException>(() => B1HeroContentInstaller.RecoverRestorationScratch(
                old[0], old[1], old[2], B1HeroContentInstaller.SkinRevision.Uv01Restoration01, attempt));
            Assert.Throws<InvalidDataException>(() => B1HeroContentInstaller.RecoverRestorationScratch(
                new B1HeroContentInstaller.PinnedTexture(restored[0].AssetPath, restored[0].Bytes, new string('0', 64)),
                restored[1], restored[2], B1HeroContentInstaller.SkinRevision.Uv01Restoration01, attempt));
            foreach (B1HeroContentInstaller.SkinRevision revision in revisions)
            {
                string root = B1HeroContentInstaller.RestorationScratchRoot(revision, attempt);
                Assert.IsFalse(File.Exists(Absolute(root + "/B1HeroFull.prefab")));
                Assert.IsFalse(File.Exists(Absolute(root + "/B1HeroBinding.asset")));
            }
            foreach (B1HeroContentInstaller.SkinRevision revision in revisions)
            {
                B1HeroContentInstaller.PinnedTexture[] pins = inputs[revision];
                ImpulseNeutralBinding binding = B1HeroContentInstaller.RecoverRestorationScratch(
                    pins[0], pins[1], pins[2], revision, attempt);
                string root = B1HeroContentInstaller.RestorationScratchRoot(revision, attempt);
                Assert.AreEqual(root + "/B1HeroBinding.asset", AssetDatabase.GetAssetPath(binding));
                Assert.IsTrue(binding.TryValidate(out string reason), reason);
                Material skin = AssetDatabase.LoadAssetAtPath<Material>(root + "/B1_Impulse_Skin2_Composite.mat") ??
                    throw new InvalidDataException("Recovered material missing.");
                Assert.AreEqual(pins[0].AssetPath, AssetDatabase.GetAssetPath(skin.GetTexture("_BaseMap")));
                Assert.AreEqual(pins[1].AssetPath, AssetDatabase.GetAssetPath(skin.GetTexture("_RoughnessMap")));
                VerifyRendererReferences(binding.NeutralPrefab!, skin);
            }
            Assert.AreEqual(materialHash, HashAsset(B1HeroContentInstaller.SkinMaterialPath));
            Assert.AreEqual("3dad12763b26a35ca8757b723a5aff878bb8b26e64e7c0bd6df2de5260493524", HashAsset(Prefab));
            Assert.AreEqual("e867156434a2220794dea6dd7b3c7a505f302114d3c7fd9cb78d987c9ce634c6",
                HashAsset(B1HeroSceneBuilder.BindingPath));
            WriteNew(Path.Combine(output, "recovery.json"),
                "{\"state\":\"THREE_EXACT_REVISIONS_RECOVERED\",\"negative_cases\":4,\"source_meshes_preserved\":true,\"accepted_assets_unchanged\":true}");
        }

        private static void VerifyRendererReferences(GameObject hero, Material skin)
        {
            GameObject source = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Dvoroviki/ImpulseRuntime/Art/Derived/Impulse_Neutral_Production.prefab") ??
                throw new InvalidDataException("Accepted source prefab missing.");
            var originals = new Dictionary<string, MeshRenderer>(StringComparer.Ordinal);
            foreach (MeshRenderer renderer in source.GetComponentsInChildren<MeshRenderer>(true)) originals.Add(renderer.name, renderer);
            int count = 0, baseSlots = 0;
            foreach (MeshRenderer renderer in hero.GetComponentsInChildren<MeshRenderer>(true))
            {
                MeshRenderer original = originals[renderer.name];
                Assert.AreSame(original.GetComponent<MeshFilter>().sharedMesh, renderer.GetComponent<MeshFilter>().sharedMesh);
                Material[] slots = renderer.sharedMaterials, previous = original.sharedMaterials;
                Assert.AreEqual(previous.Length, slots.Length);
                for (int slot = 0; slot < slots.Length; slot++)
                    if (renderer.name == "Neutral_Impulse_Base" && slot == 0)
                    { Assert.AreSame(skin, slots[slot]); baseSlots++; }
                    else Assert.AreSame(previous[slot], slots[slot]);
                count++;
            }
            Assert.AreEqual(originals.Count, count);
            Assert.AreEqual(1, baseSlots);
        }

        private static void PrepareRetainedMaterial(B1HeroContentInstaller.SkinRevision revision, int attempt)
        {
            string root = B1HeroContentInstaller.RestorationScratchRoot(revision, attempt);
            string parent = "Assets";
            foreach (string piece in root.Substring(7).Split('/'))
            {
                string next = parent + "/" + piece;
                if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(parent, piece);
                parent = next;
            }
            string path = root + "/B1_Impulse_Skin2_Composite.mat";
            Assert.IsFalse(File.Exists(Absolute(path)));
            string material = File.ReadAllText(Absolute(B1HeroContentInstaller.SkinMaterialPath));
            if (!material.Contains(NewAlbedoGuid) || !material.Contains(NewRoughnessGuid))
                throw new InvalidDataException("Installed restoration references drifted.");
            if (revision != B1HeroContentInstaller.SkinRevision.Uv01Restoration01)
            {
                material = material.Replace(NewAlbedoGuid, revision == B1HeroContentInstaller.SkinRevision.Original ?
                    "975a3bb80a6cf5f48a27966a0427c832" : "d56fbef49aa44f5ca17f91447cebfe16").Replace(NewRoughnessGuid,
                    revision == B1HeroContentInstaller.SkinRevision.Original ? "f468cb952cee4c244bd8bf0a4d424d01" : "08f394e213764640af899df2f518ed80");
            }
            byte[] bytes = new UTF8Encoding(false, true).GetBytes(material);
            using (var sha = SHA256.Create())
            {
                string actual = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", string.Empty).ToLowerInvariant();
                string expected = revision == B1HeroContentInstaller.SkinRevision.Original ?
                    "4898613af2ef2388b3d507a1da94c880e2cf75992335d8e5b1c86d601075461f" :
                    revision == B1HeroContentInstaller.SkinRevision.Correction01 ?
                    "0a0153b21eec2763b523b2439fbaef8804252b85fd1e53719975c0cdb1da764e" : RequiredSha("DV_B1_HERO_UV01_RESTORATION_MATERIAL_SHA");
                Assert.AreEqual(expected, actual);
            }
            using (var stream = new FileStream(Absolute(path), FileMode.CreateNew, FileAccess.Write, FileShare.None))
            { stream.Write(bytes, 0, bytes.Length); stream.Flush(true); }
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<Material>(path));
        }

        private static B1HeroContentInstaller.PinnedTexture Pin(string asset) =>
            new B1HeroContentInstaller.PinnedTexture(asset, new FileInfo(Absolute(asset)).Length, HashAsset(asset));

        private static string HashAsset(string asset)
        {
            using var stream = File.OpenRead(Absolute(asset));
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", string.Empty).ToLowerInvariant();
        }
        private static string Absolute(string asset) => Path.GetFullPath(Path.Combine(Application.dataPath, asset.Substring(7)));
        private static int Attempt()
        {
            string? value = Environment.GetEnvironmentVariable("DV_B1_HERO_UV01_RESTORATION_ATTEMPT");
            if (value != "01" && value != "02" && value != "03") throw new IOException("Exact restoration attempt required.");
            return int.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
        }
        private static string RequiredSha(string name)
        {
            string? value = Environment.GetEnvironmentVariable(name);
            if (!ImpulseNeutralBinding.IsLowerSha256(value)) throw new InvalidDataException("Frozen input SHA required: " + name);
            return value!;
        }
        private static string RequiredOutput(string suffix)
        {
            string? value = Environment.GetEnvironmentVariable("DV_B1_HERO_UV01_RESTORATION_EDITOR_ROOT");
            string expected = Path.Combine(Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..")),
                "builds", "DV-B1-HERO001", "uv01-restoration01", "editor-attempt0" + Attempt());
            if (string.IsNullOrEmpty(value) || !Path.IsPathFullyQualified(value) ||
                !string.Equals(Path.GetFullPath(value), expected, StringComparison.OrdinalIgnoreCase)) throw new IOException("Exact owned Editor output required.");
            return Path.Combine(expected, suffix);
        }
        private static void WriteNew(string path, string text)
        {
            byte[] bytes = new UTF8Encoding(false, true).GetBytes(text + "\n");
            using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            stream.Write(bytes, 0, bytes.Length);
            stream.Flush(true);
        }
    }
}
