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
    public sealed class B1HeroFinalMaterialImportTests
    {
        private const string Root =
            "Assets/Dvoroviki/HeadquartersDelivery/HeroContent/Inputs/Skin2Correction01/";
        private const string OriginalRoot =
            "Assets/Dvoroviki/HeadquartersDelivery/HeroContent/Inputs/";
        private const string InstalledRoot = OriginalRoot + "Uv01Restoration01/";
        private const string InstalledMaterialSha =
            "229db22247a8b6e6d258dea036583f3d93db910a55cc1beff7f13371e97a2f33";
        private const string Albedo = Root + "skin2_albedo.png";
        private const string Roughness = Root + "skin2_roughness.png";
        private const string Mask = Root + "skin2_mask.png";

        [Test]
        public void RevisionedSkin2PinsImportAndOnlyBaseMaterialSlotChanges()
        {
            string output = RequiredOutput("import-check");
            Assert.IsFalse(Directory.Exists(output));
            Directory.CreateDirectory(output);
            string manifest = HashExact(Root + "manifest.json", 48571);
            string albedo = HashExact(Albedo, 2182633);
            string roughness = HashExact(Roughness, 1194872);
            string mask = HashExact(Mask, 252350);
            string oldAlbedo = HashExact(OriginalRoot + "skin2_albedo.png", 2149954);
            string oldRoughness = HashExact(OriginalRoot + "skin2_roughness.png", 1185399);
            string oldMask = HashExact(OriginalRoot + "skin2_mask.png", 252350);
            Assert.AreEqual("f30ac81ad0bd2780fea0185828cb86ef13832bb04d32d70737dbbb837dd33583", manifest);
            Assert.AreEqual("38ae3931783784a968486dd8982b08d9c1ae2d95873534b9a2f58eac6ae0465a", albedo);
            Assert.AreEqual("eaa147aad7f15d9855690a708547610fafb41c80e1370567bfcbbb92a6ffecc9", roughness);
            Assert.AreEqual("365749ba5bd1883723e6099a017f3bd30e7792b9404c63ad2ee75f57589b4af3", mask);
            Assert.AreEqual(mask, oldMask);
            Assert.AreEqual("a9a224412d9a6636135e54b1433be5dd695b87b247f004c6926a865c7b4e0a73", oldAlbedo);
            Assert.AreEqual("901cb5df5d82a3bfca72cd1836f813239a689cfc10efe4bbcbed1b1368e8118c", oldRoughness);

            Texture2D a = CheckTexture(Albedo, true);
            Texture2D r = CheckTexture(Roughness, false);
            Texture2D m = CheckTexture(Mask, false);
            Assert.AreEqual(2048, a.width);
            Assert.AreEqual(2048, a.height);
            Assert.AreEqual(a.width, r.width);
            Assert.AreEqual(a.height, r.height);
            Assert.AreEqual(a.width, m.width);
            Assert.AreEqual(a.height, m.height);
            Material skin = AssetDatabase.LoadAssetAtPath<Material>(
                B1HeroContentInstaller.SkinMaterialPath) ??
                throw new InvalidDataException("Revisioned B1 skin material is missing.");
            Assert.AreEqual(InstalledRoot + "skin2_albedo.png", AssetDatabase.GetAssetPath(skin.GetTexture("_BaseMap")));
            Assert.AreEqual(InstalledRoot + "skin2_roughness.png", AssetDatabase.GetAssetPath(skin.GetTexture("_RoughnessMap")));
            Assert.AreEqual(1f, skin.GetFloat("_UseBaseMap"));
            Assert.AreEqual(1f, skin.GetFloat("_UseRoughnessMap"));
            ImpulseNeutralBinding binding = AssetDatabase.LoadAssetAtPath<ImpulseNeutralBinding>(
                B1HeroSceneBuilder.BindingPath) ??
                throw new InvalidDataException("B1 hero binding is missing.");
            Assert.IsTrue(binding.TryValidate(out string reason), reason);
            GameObject hero = binding.NeutralPrefab ??
                throw new InvalidDataException("B1 hero prefab is missing.");
            int baseCount = 0;
            foreach (MeshRenderer renderer in hero.GetComponentsInChildren<MeshRenderer>(true))
            {
                Material[] slots = renderer.sharedMaterials;
                if (renderer.name == "Neutral_Impulse_Base")
                {
                    Assert.GreaterOrEqual(slots.Length, 1);
                    Assert.AreSame(skin, slots[0]);
                    for (int index = 1; index < slots.Length; index++)
                        Assert.AreNotSame(skin, slots[index]);
                    baseCount++;
                }
                else foreach (Material slot in slots) Assert.AreNotSame(skin, slot);
            }
            Assert.AreEqual(1, baseCount);
            WriteNew(Path.Combine(output, "import-pins.json"),
                "{\"state\":\"PASS\",\"manifest_sha256\":\"" + manifest +
                "\",\"albedo_sha256\":\"" + albedo +
                "\",\"roughness_sha256\":\"" + roughness +
                "\",\"mask_sha256\":\"" + mask +
                "\",\"old_mask_equal\":true,\"only_base_slot0\":true," +
                "\"mip_count\":1,\"filter\":\"Bilinear\"}");
        }

        [Test]
        public void ExactOldAndRevisedRetainedMaterialsRecoverOnlyInOwnedScratch()
        {
            int attempt = RequiredAttempt();
            string output = RequiredOutput("recovery-check");
            Assert.IsFalse(Directory.Exists(output));
            Directory.CreateDirectory(output);
            Assert.AreEqual("3dad12763b26a35ca8757b723a5aff878bb8b26e64e7c0bd6df2de5260493524",
                HashExact("Assets/Dvoroviki/HeadquartersDelivery/HeroContent/B1HeroFull.prefab", 73348));
            Assert.AreEqual("e867156434a2220794dea6dd7b3c7a505f302114d3c7fd9cb78d987c9ce634c6",
                HashExact(B1HeroSceneBuilder.BindingPath, 751));
            Assert.AreEqual(InstalledMaterialSha,
                HashExact(B1HeroContentInstaller.SkinMaterialPath, 1784));
            var oldA = new B1HeroContentInstaller.PinnedTexture(
                OriginalRoot + "skin2_albedo.png", 2149954,
                "a9a224412d9a6636135e54b1433be5dd695b87b247f004c6926a865c7b4e0a73");
            var oldR = new B1HeroContentInstaller.PinnedTexture(
                OriginalRoot + "skin2_roughness.png", 1185399,
                "901cb5df5d82a3bfca72cd1836f813239a689cfc10efe4bbcbed1b1368e8118c");
            var oldM = new B1HeroContentInstaller.PinnedTexture(
                OriginalRoot + "skin2_mask.png", 252350,
                "365749ba5bd1883723e6099a017f3bd30e7792b9404c63ad2ee75f57589b4af3");
            var newA = new B1HeroContentInstaller.PinnedTexture(Albedo, 2182633,
                "38ae3931783784a968486dd8982b08d9c1ae2d95873534b9a2f58eac6ae0465a");
            var newR = new B1HeroContentInstaller.PinnedTexture(Roughness, 1194872,
                "eaa147aad7f15d9855690a708547610fafb41c80e1370567bfcbbb92a6ffecc9");
            var newM = new B1HeroContentInstaller.PinnedTexture(Mask, 252350,
                "365749ba5bd1883723e6099a017f3bd30e7792b9404c63ad2ee75f57589b4af3");
            PrepareRetainedMaterial(B1HeroContentInstaller.SkinRevision.Original, attempt);
            PrepareRetainedMaterial(B1HeroContentInstaller.SkinRevision.Correction01, attempt);
            string oldRoot = B1HeroContentInstaller.ScratchRoot(
                B1HeroContentInstaller.SkinRevision.Original, attempt);
            string revisedRoot = B1HeroContentInstaller.ScratchRoot(
                B1HeroContentInstaller.SkinRevision.Correction01, attempt);
            foreach (string root in new[] { oldRoot, revisedRoot })
            {
                Assert.IsFalse(File.Exists(Absolute(root + "/B1HeroFull.prefab")));
                Assert.IsFalse(File.Exists(Absolute(root + "/B1HeroBinding.asset")));
            }
            Assert.Throws<InvalidDataException>(() => B1HeroContentInstaller.RecoverScratch(
                oldA, newR, oldM, B1HeroContentInstaller.SkinRevision.Original, attempt));
            Assert.Throws<InvalidDataException>(() => B1HeroContentInstaller.RecoverScratch(
                newA, newR, newM, B1HeroContentInstaller.SkinRevision.Original, attempt));
            Assert.Throws<InvalidDataException>(() => B1HeroContentInstaller.RecoverScratch(
                new B1HeroContentInstaller.PinnedTexture(oldA.AssetPath, oldA.Bytes,
                    new string('0', 64)), oldR, oldM,
                B1HeroContentInstaller.SkinRevision.Original, attempt));
            foreach (string root in new[] { oldRoot, revisedRoot })
            {
                Assert.IsFalse(File.Exists(Absolute(root + "/B1HeroFull.prefab")));
                Assert.IsFalse(File.Exists(Absolute(root + "/B1HeroBinding.asset")));
            }
            VerifyRecovered(B1HeroContentInstaller.RecoverScratch(oldA, oldR, oldM,
                B1HeroContentInstaller.SkinRevision.Original, attempt), oldRoot,
                oldA.AssetPath, oldR.AssetPath);
            VerifyRecovered(B1HeroContentInstaller.RecoverScratch(newA, newR, newM,
                B1HeroContentInstaller.SkinRevision.Correction01, attempt), revisedRoot,
                newA.AssetPath, newR.AssetPath);
            Assert.AreEqual("3dad12763b26a35ca8757b723a5aff878bb8b26e64e7c0bd6df2de5260493524",
                HashExact("Assets/Dvoroviki/HeadquartersDelivery/HeroContent/B1HeroFull.prefab", 73348));
            Assert.AreEqual("e867156434a2220794dea6dd7b3c7a505f302114d3c7fd9cb78d987c9ce634c6",
                HashExact(B1HeroSceneBuilder.BindingPath, 751));
            Assert.AreEqual(InstalledMaterialSha,
                HashExact(B1HeroContentInstaller.SkinMaterialPath, 1784));
            WriteNew(Path.Combine(output, "recovery.json"),
                "{\"state\":\"OLD_AND_REVISED_SCRATCH_RECOVERY_PASS\"," +
                "\"retained_material_only_before_recovery\":true," +
                "\"negative_mixed_or_mutated_cases\":3," +
                "\"scratch_prefabs_and_bindings\":2," +
                "\"accepted_assets_unchanged\":true}");
        }

        private static void VerifyRecovered(ImpulseNeutralBinding binding, string root,
            string albedoPath, string roughnessPath)
        {
            Assert.IsTrue(binding.TryValidate(out string reason), reason);
            Assert.AreEqual(root + "/B1HeroBinding.asset", AssetDatabase.GetAssetPath(binding));
            GameObject hero = binding.NeutralPrefab ??
                throw new InvalidDataException("Scratch recovery prefab missing.");
            Assert.AreEqual(root + "/B1HeroFull.prefab", AssetDatabase.GetAssetPath(hero));
            Material material = AssetDatabase.LoadAssetAtPath<Material>(
                root + "/B1_Impulse_Skin2_Composite.mat") ??
                throw new InvalidDataException("Retained scratch material missing.");
            Assert.AreEqual(albedoPath, AssetDatabase.GetAssetPath(material.GetTexture("_BaseMap")));
            Assert.AreEqual(roughnessPath,
                AssetDatabase.GetAssetPath(material.GetTexture("_RoughnessMap")));
            GameObject source = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Dvoroviki/ImpulseRuntime/Art/Derived/Impulse_Neutral_Production.prefab") ??
                throw new InvalidDataException("Pinned source prefab missing.");
            var sourceRenderers = new Dictionary<string, MeshRenderer>(StringComparer.Ordinal);
            foreach (MeshRenderer renderer in source.GetComponentsInChildren<MeshRenderer>(true))
                sourceRenderers.Add(renderer.name, renderer);
            int baseCount = 0;
            foreach (MeshRenderer renderer in hero.GetComponentsInChildren<MeshRenderer>(true))
            {
                MeshRenderer original = sourceRenderers[renderer.name];
                Assert.AreSame(original.GetComponent<MeshFilter>().sharedMesh,
                    renderer.GetComponent<MeshFilter>().sharedMesh);
                Material[] slots = renderer.sharedMaterials;
                Material[] before = original.sharedMaterials;
                Assert.AreEqual(before.Length, slots.Length);
                for (int index = 0; index < slots.Length; index++)
                    if (renderer.name == "Neutral_Impulse_Base" && index == 0)
                    {
                        Assert.AreSame(material, slots[index]);
                        baseCount++;
                    }
                    else Assert.AreSame(before[index], slots[index]);
            }
            Assert.AreEqual(1, baseCount);
            Assert.AreEqual(sourceRenderers.Count,
                hero.GetComponentsInChildren<MeshRenderer>(true).Length);
        }

        private static void PrepareRetainedMaterial(B1HeroContentInstaller.SkinRevision revision,
            int attempt)
        {
            string root = B1HeroContentInstaller.ScratchRoot(revision, attempt);
            string parent = "Assets/Dvoroviki/HeadquartersDelivery/Tests";
            foreach (string child in new[] { "Fixtures", "Correction02", "attempt0" + attempt,
                revision == B1HeroContentInstaller.SkinRevision.Original ? "old" : "revised" })
            {
                string next = parent + "/" + child;
                if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(parent, child);
                parent = next;
            }
            Assert.AreEqual(root, parent);
            string materialPath = root + "/B1_Impulse_Skin2_Composite.mat";
            Assert.IsFalse(File.Exists(Absolute(materialPath)));
            string serialized = File.ReadAllText(Absolute(B1HeroContentInstaller.SkinMaterialPath));
            if (!serialized.Contains("a8fe145064f14289a99eaf43b481fc85") ||
                !serialized.Contains("d7a88ff4afc64b69a7cf301a028a42bb"))
                throw new InvalidDataException("Installed revisioned material drifted.");
            serialized = serialized.Replace("a8fe145064f14289a99eaf43b481fc85",
                revision == B1HeroContentInstaller.SkinRevision.Original ?
                    "975a3bb80a6cf5f48a27966a0427c832" : "d56fbef49aa44f5ca17f91447cebfe16").Replace(
                "d7a88ff4afc64b69a7cf301a028a42bb", revision == B1HeroContentInstaller.SkinRevision.Original ?
                    "f468cb952cee4c244bd8bf0a4d424d01" : "08f394e213764640af899df2f518ed80");
            byte[] bytes = new UTF8Encoding(false, true).GetBytes(serialized);
            using (SHA256 sha = SHA256.Create())
            {
                string actual = BitConverter.ToString(sha.ComputeHash(bytes))
                    .Replace("-", string.Empty).ToLowerInvariant();
                Assert.AreEqual(revision == B1HeroContentInstaller.SkinRevision.Original ?
                    "4898613af2ef2388b3d507a1da94c880e2cf75992335d8e5b1c86d601075461f" :
                    "0a0153b21eec2763b523b2439fbaef8804252b85fd1e53719975c0cdb1da764e",
                    actual);
            }
            using (var file = new FileStream(Absolute(materialPath), FileMode.CreateNew,
                FileAccess.Write, FileShare.None))
            { file.Write(bytes, 0, bytes.Length); file.Flush(true); }
            AssetDatabase.ImportAsset(materialPath, ImportAssetOptions.ForceSynchronousImport);
            Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<Material>(materialPath));
        }

        private static Texture2D CheckTexture(string path, bool srgb)
        {
            TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter ??
                throw new InvalidDataException("Texture importer missing: " + path);
            Assert.AreEqual(srgb, importer.sRGBTexture);
            Assert.IsFalse(importer.mipmapEnabled);
            Assert.AreEqual(FilterMode.Bilinear, importer.filterMode);
            Texture2D texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path) ??
                throw new InvalidDataException("Texture missing: " + path);
            Assert.AreEqual(1, texture.mipmapCount);
            return texture;
        }

        private static string HashExact(string assetPath, int bytes)
        {
            string path = Path.GetFullPath(Path.Combine(Application.dataPath,
                assetPath.Substring(7).Replace('/', Path.DirectorySeparatorChar)));
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (stream.Length != bytes) throw new InvalidDataException("B1 payload length drift: " + assetPath);
            using SHA256 hash = SHA256.Create();
            return BitConverter.ToString(hash.ComputeHash(stream)).Replace("-", string.Empty)
                .ToLowerInvariant();
        }

        private static string Absolute(string assetPath) => Path.GetFullPath(Path.Combine(
            Application.dataPath, assetPath.Substring(7).Replace('/', Path.DirectorySeparatorChar)));

        private static int RequiredAttempt()
        {
            string? value = Environment.GetEnvironmentVariable("DV_B1_HERO_CORRECTION02_ATTEMPT");
            if (!int.TryParse(value, out int attempt) || attempt < 1 || attempt > 3 ||
                value != "0" + attempt)
                throw new IOException("Exact correction02 Editor attempt (01..03) required.");
            return attempt;
        }

        private static string RequiredOutput(string suffix)
        {
            string? value = Environment.GetEnvironmentVariable("DV_B1_HERO_CORRECTION02_EDITOR_ROOT");
            string project = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            string expected = Path.Combine(project, "builds", "DV-B1-HERO001", "correction02",
                "editor-attempt0" + RequiredAttempt());
            if (string.IsNullOrWhiteSpace(value) || !Path.IsPathFullyQualified(value) ||
                !string.Equals(Path.GetFullPath(value), expected, StringComparison.OrdinalIgnoreCase))
                throw new IOException("Exact fresh final-material import output required.");
            return Path.Combine(expected, suffix);
        }

        private static void WriteNew(string path, string value)
        {
            byte[] bytes = new UTF8Encoding(false, true).GetBytes(value + "\n");
            using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            file.Write(bytes, 0, bytes.Length);
            file.Flush(true);
        }
    }
}
