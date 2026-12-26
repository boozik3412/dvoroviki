#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using Dvoroviki.ImpulseRuntime;
using UnityEditor;
using UnityEngine;

namespace Dvoroviki.HeadquartersDelivery.Client.Editor
{
    /// <summary>
    /// One Editor-only static hero derivation. The source meshes and all non-skin materials
    /// remain referenced as accepted assets; only Impulse_Base slot 0 receives skin2.
    /// </summary>
    public static class B1HeroContentInstaller
    {
        public readonly struct PinnedTexture
        {
            public PinnedTexture(string assetPath, long bytes, string sha256)
            { AssetPath = assetPath; Bytes = bytes; Sha256 = sha256; }
            public string AssetPath { get; }
            public long Bytes { get; }
            public string Sha256 { get; }
        }

        public const string PrefabPath =
            "Assets/Dvoroviki/HeadquartersDelivery/HeroContent/B1HeroFull.prefab";
        public const string SkinMaterialPath =
            "Assets/Dvoroviki/HeadquartersDelivery/HeroContent/Materials/" +
            "B1_Impulse_Skin2_Composite.mat";
        private const string SourcePrefabPath =
            "Assets/Dvoroviki/ImpulseRuntime/Art/Derived/Impulse_Neutral_Production.prefab";
        private const string SourceBindingPath =
            "Assets/Dvoroviki/ImpulseRuntime/Art/Derived/Impulse_Neutral_Binding.asset";
        private const string SourceSkinPath =
            "Assets/Dvoroviki/ImpulseRuntime/Art/Derived/Materials/" +
            "Neutral_ART023_Impulse_Base_Skin_And_Neutral_Underlayer.mat";
        private const string SourceFbxSha =
            "e727fea223506682bc6ecfe3e6522467eb2a5dcda058338b4a387128ef9874eb";
        private const string InputRoot =
            "Assets/Dvoroviki/HeadquartersDelivery/HeroContent/Inputs/";
        private const string RevisionRoot = InputRoot + "Skin2Correction01/";
        private const string RestorationRoot = InputRoot + "Uv01Restoration01/";
        private const string ScratchBase =
            "Assets/Dvoroviki/HeadquartersDelivery/Tests/Fixtures/Correction02/";
        private const string RestorationScratchBase =
            "Assets/Dvoroviki/HeadquartersDelivery/Tests/Fixtures/Uv01Restoration01/";
        private const string OriginalMaterialSha =
            "4898613af2ef2388b3d507a1da94c880e2cf75992335d8e5b1c86d601075461f";
        private const string RevisedMaterialSha =
            "0a0153b21eec2763b523b2439fbaef8804252b85fd1e53719975c0cdb1da764e";
        private const string RestoredMaterialSha =
            "229db22247a8b6e6d258dea036583f3d93db910a55cc1beff7f13371e97a2f33";

        public enum SkinRevision { Original, Correction01, Uv01Restoration01 }

        public static string ScratchRoot(SkinRevision revision, int attempt)
        {
            if (attempt < 1 || attempt > 3 ||
                revision != SkinRevision.Original && revision != SkinRevision.Correction01)
                throw new ArgumentOutOfRangeException(nameof(attempt));
            return ScratchBase + "attempt0" + attempt + "/" +
                (revision == SkinRevision.Original ? "old" : "revised");
        }

        public static ImpulseNeutralBinding InstallFresh(PinnedTexture compositeAlbedo,
            PinnedTexture compositeRoughness, PinnedTexture skinOnlyMask,
            bool resumePinnedMaterial = false)
        {
            SkinRevision revision = ResolveRevision(compositeAlbedo, compositeRoughness,
                skinOnlyMask);
            return InstallInto(compositeAlbedo, compositeRoughness, skinOnlyMask,
                revision, resumePinnedMaterial, false, PrefabPath,
                B1HeroSceneBuilder.BindingPath, SkinMaterialPath);
        }

        /// <summary>Exercise only an exact retained material in a fresh, owned test namespace.</summary>
        public static ImpulseNeutralBinding RecoverScratch(PinnedTexture compositeAlbedo,
            PinnedTexture compositeRoughness, PinnedTexture skinOnlyMask,
            SkinRevision expectedRevision, int attempt)
        {
            string root = ScratchRoot(expectedRevision, attempt);
            if (!AssetDatabase.IsValidFolder(root))
                throw new IOException("Owned recovery fixture folder is missing.");
            return InstallInto(compositeAlbedo, compositeRoughness, skinOnlyMask,
                expectedRevision, true, true, root + "/B1HeroFull.prefab",
                root + "/B1HeroBinding.asset", root + "/B1_Impulse_Skin2_Composite.mat");
        }

        public static string RestorationScratchRoot(SkinRevision revision, int attempt)
        {
            if (attempt < 1 || attempt > 3 || revision != SkinRevision.Original &&
                revision != SkinRevision.Correction01 && revision != SkinRevision.Uv01Restoration01)
                throw new ArgumentOutOfRangeException(nameof(attempt));
            string name = revision == SkinRevision.Original ? "original" :
                revision == SkinRevision.Correction01 ? "correction01" : "restoration01";
            return RestorationScratchBase + "attempt0" + attempt + "/" + name;
        }

        /// <summary>New bounded recovery namespace; historical correction02 fixtures stay intact.</summary>
        public static ImpulseNeutralBinding RecoverRestorationScratch(PinnedTexture compositeAlbedo,
            PinnedTexture compositeRoughness, PinnedTexture skinOnlyMask,
            SkinRevision expectedRevision, int attempt)
        {
            string root = RestorationScratchRoot(expectedRevision, attempt);
            if (!AssetDatabase.IsValidFolder(root))
                throw new IOException("Owned restoration recovery fixture folder is missing.");
            return InstallInto(compositeAlbedo, compositeRoughness, skinOnlyMask,
                expectedRevision, true, true, root + "/B1HeroFull.prefab",
                root + "/B1HeroBinding.asset", root + "/B1_Impulse_Skin2_Composite.mat");
        }

        /// <summary>Identify the installed revision by exact files, manifest and material content.</summary>
        public static SkinRevision ValidateInstalledRevision()
        {
            Material material = AssetDatabase.LoadAssetAtPath<Material>(SkinMaterialPath) ??
                throw new InvalidDataException("Installed B1 skin material missing.");
            string albedoPath = AssetDatabase.GetAssetPath(material.GetTexture("_BaseMap"));
            string roughnessPath = AssetDatabase.GetAssetPath(material.GetTexture("_RoughnessMap"));
            string root = albedoPath == InputRoot + "skin2_albedo.png" ? InputRoot :
                albedoPath == RevisionRoot + "skin2_albedo.png" ? RevisionRoot :
                albedoPath == RestorationRoot + "skin2_albedo.png" ? RestorationRoot :
                throw new InvalidDataException("Installed B1 albedo revision is unapproved.");
            if (roughnessPath != root + "skin2_roughness.png")
                throw new InvalidDataException("Installed B1 material mixes revisions.");
            PinnedTexture albedo = ObserveKnownTexture(albedoPath);
            PinnedTexture roughness = ObserveKnownTexture(roughnessPath);
            PinnedTexture mask = ObserveKnownTexture(root + "skin2_mask.png");
            SkinRevision revision = ResolveRevision(albedo, roughness, mask);
            VerifyRevisionManifest(revision);
            VerifyPin(SkinMaterialPath, 1784, ExpectedMaterialSha(revision), 1024 * 1024);
            _ = VerifyTexture(albedo, true, false);
            _ = VerifyTexture(roughness, false, false);
            _ = VerifyTexture(mask, false, revision == SkinRevision.Original);
            return revision;
        }

        private static ImpulseNeutralBinding InstallInto(PinnedTexture compositeAlbedo,
            PinnedTexture compositeRoughness, PinnedTexture skinOnlyMask,
            SkinRevision revision, bool resumePinnedMaterial, bool scratch,
            string prefabPath, string bindingPath, string materialPath)
        {
            if (ResolveRevision(compositeAlbedo, compositeRoughness, skinOnlyMask) != revision)
                throw new InvalidDataException("B1 recovery mixes skin revisions.");
            VerifyRevisionManifest(revision);
            VerifyPin(SourcePrefabPath, 73383,
                "767db6213d63e8cc84a66875957296b6bbc02923f680f5fd4e90abf872d4dcf6",
                1 * 1024 * 1024);
            VerifyPin(SourceBindingPath, 761,
                "3e757bbd01baba2cd6b3ec5844cf773812ff03088b9e7eb683c9e37bf11c3a1e",
                1 * 1024 * 1024);
            VerifyPin(SourceSkinPath, 1648,
                "afeff1d624134b59e84978437f8dbff53baf74d2d6646d215ec4a42866f38c66",
                1 * 1024 * 1024);
            Texture2D albedo = VerifyTexture(compositeAlbedo, true, false);
            Texture2D roughness = VerifyTexture(compositeRoughness, false, false);
            Texture2D mask = VerifyTexture(skinOnlyMask, false,
                revision == SkinRevision.Original);
            if (albedo.width != roughness.width || albedo.height != roughness.height ||
                albedo.width != mask.width || albedo.height != mask.height)
                throw new InvalidDataException("B1 skin composite/roughness/mask atlases differ in size.");
            foreach (string path in new[] { prefabPath, bindingPath })
                if (File.Exists(AbsoluteAssetPath(path)) ||
                    AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(path) != null)
                    throw new IOException("Fresh B1 hero asset target required: " + path);
            if (resumePinnedMaterial)
            {
                if (!scratch)
                {
                    const string folderMeta =
                        "Assets/Dvoroviki/HeadquartersDelivery/HeroContent/Materials.meta";
                    VerifyPin(folderMeta, 172,
                        "bee15321b126aec9c01df3e1412da91b1ab521523e06ddbd433cffb25db0f6ba",
                        1 * 1024 * 1024);
                }
                VerifyPin(materialPath, 1784, ExpectedMaterialSha(revision), 1 * 1024 * 1024);
                if (!scratch)
                    VerifyPin(materialPath + ".meta", 188,
                        "43a6ce9a7c10948c2f5fbf240238d87744d2071c4f7a73378306d0155c3cadbe",
                        1 * 1024 * 1024);
            }
            else if (File.Exists(AbsoluteAssetPath(materialPath)) ||
                AssetDatabase.LoadAssetAtPath<Material>(materialPath) != null)
                throw new IOException("Fresh B1 skin material target is required.");

            GameObject source = AssetDatabase.LoadAssetAtPath<GameObject>(SourcePrefabPath);
            ImpulseNeutralBinding sourceBinding =
                AssetDatabase.LoadAssetAtPath<ImpulseNeutralBinding>(SourceBindingPath);
            Material sourceSkin = AssetDatabase.LoadAssetAtPath<Material>(SourceSkinPath);
            if (source == null || sourceBinding == null || sourceSkin == null)
                throw new InvalidDataException("Accepted static source asset is missing.");
            if (sourceBinding.NeutralPrefab != source ||
                sourceBinding.SourceFbxSha256 != SourceFbxSha)
                throw new InvalidDataException("Accepted static source binding changed.");
            if (!sourceBinding.TryValidate(out string reason))
                throw new InvalidDataException("Accepted static source hero is invalid: " + reason);
            var skinSourceSlots = new HashSet<string>(StringComparer.Ordinal);
            foreach (MeshRenderer renderer in source.GetComponentsInChildren<MeshRenderer>(true))
            {
                Material[] slots = renderer.sharedMaterials;
                for (int index = 0; index < slots.Length; index++)
                    if (slots[index] == sourceSkin)
                        skinSourceSlots.Add(renderer.name + ":" + index);
            }
            if (!skinSourceSlots.SetEquals(new[] { "Neutral_Impulse_Base:0",
                    "Neutral_Impulse_EyeSurface_L:0", "Neutral_Impulse_EyeSurface_R:0" }))
                throw new InvalidDataException("Shared skin/eye source slot mapping changed.");

            string materialsFolder = materialPath.Substring(0, materialPath.LastIndexOf('/'));
            if (!AssetDatabase.IsValidFolder(materialsFolder))
            {
                if (resumePinnedMaterial || scratch)
                    throw new IOException("Pinned partial material folder is missing.");
                string parent = "Assets/Dvoroviki/HeadquartersDelivery/HeroContent";
                if (!AssetDatabase.IsValidFolder(parent))
                    throw new IOException("Owned HeroContent root was not imported.");
                AssetDatabase.CreateFolder(parent, "Materials");
            }
            Material skin;
            if (resumePinnedMaterial)
            {
                skin = AssetDatabase.LoadAssetAtPath<Material>(materialPath) ??
                    throw new InvalidDataException("Pinned partial material did not import.");
                if (skin.name != "B1_Impulse_Skin2_Composite" ||
                    skin.shader != sourceSkin.shader ||
                    AssetDatabase.GetAssetPath(skin.GetTexture("_BaseMap")) !=
                        compositeAlbedo.AssetPath ||
                    AssetDatabase.GetAssetPath(skin.GetTexture("_RoughnessMap")) !=
                        compositeRoughness.AssetPath ||
                    skin.GetFloat("_UseBaseMap") != 1f ||
                    skin.GetFloat("_UseRoughnessMap") != 1f)
                    throw new InvalidDataException("Pinned partial material content changed.");
            }
            else
            {
                skin = new Material(sourceSkin) { name = "B1_Impulse_Skin2_Composite" };
                skin.SetTexture("_BaseMap", albedo);
                skin.SetFloat("_UseBaseMap", 1f);
                skin.SetTexture("_RoughnessMap", roughness);
                skin.SetFloat("_UseRoughnessMap", 1f);
                AssetDatabase.CreateAsset(skin, materialPath);
            }

            GameObject instance = UnityEngine.Object.Instantiate(source);
            instance.name = "B1HeroFull";
            try
            {
                if (PrefabUtility.IsPartOfPrefabInstance(instance))
                    PrefabUtility.UnpackPrefabInstance(instance,
                        PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                var original = new Dictionary<string, MeshRenderer>(StringComparer.Ordinal);
                foreach (MeshRenderer renderer in source.GetComponentsInChildren<MeshRenderer>(true))
                    if (original.ContainsKey(renderer.name))
                        throw new InvalidDataException("Duplicate source hero mesh name.");
                    else original.Add(renderer.name, renderer);
                int skinSlots = 0;
                foreach (MeshRenderer renderer in instance.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (!original.TryGetValue(renderer.name, out MeshRenderer old) ||
                        renderer.GetComponent<MeshFilter>()?.sharedMesh !=
                        old.GetComponent<MeshFilter>()?.sharedMesh)
                        throw new InvalidDataException("Source hero geometry changed while cloning.");
                    Material[] slots = renderer.sharedMaterials;
                    Material[] oldSlots = old.sharedMaterials;
                    if (slots.Length != oldSlots.Length)
                        throw new InvalidDataException("Source hero material slots changed.");
                    for (int index = 0; index < slots.Length; index++)
                    {
                        if (slots[index] != oldSlots[index])
                            throw new InvalidDataException("Source hero material identity changed.");
                        if (renderer.name != "Neutral_Impulse_Base" || index != 0)
                            continue;
                        if (slots[index] != sourceSkin)
                            throw new InvalidDataException("Pinned Impulse_Base skin slot changed.");
                        slots[index] = skin;
                        skinSlots++;
                    }
                    renderer.sharedMaterials = slots;
                }
                if (skinSlots != 1 || original.Count !=
                    instance.GetComponentsInChildren<MeshRenderer>(true).Length)
                    throw new InvalidDataException("Only Impulse_Base skin slot 0 may change.");
                GameObject? saved = PrefabUtility.SaveAsPrefabAsset(instance, prefabPath);
                if (saved == null)
                    throw new IOException("Unity did not save the full static hero prefab.");
                var binding = ScriptableObject.CreateInstance<ImpulseNeutralBinding>();
                binding.name = "B1HeroBinding";
                binding.Configure(saved, SourceFbxSha, ".", "Head/HairAttachment", Vector3.forward);
                AssetDatabase.CreateAsset(binding, bindingPath);
                AssetDatabase.SaveAssets();
                if (scratch)
                {
                    if (!binding.TryValidate(out string scratchReason))
                        throw new InvalidDataException("Scratch recovery hero is invalid: " + scratchReason);
                }
                else B1HeroSceneBuilder.ValidateFullHero(binding);
                VerifyPin(SourcePrefabPath, 73383,
                    "767db6213d63e8cc84a66875957296b6bbc02923f680f5fd4e90abf872d4dcf6",
                    1 * 1024 * 1024);
                return binding;
            }
            finally { UnityEngine.Object.DestroyImmediate(instance); }
        }

        private static SkinRevision ResolveRevision(PinnedTexture albedo,
            PinnedTexture roughness, PinnedTexture mask)
        {
            if (Matches(albedo, InputRoot + "skin2_albedo.png", 2149954,
                    "a9a224412d9a6636135e54b1433be5dd695b87b247f004c6926a865c7b4e0a73") &&
                Matches(roughness, InputRoot + "skin2_roughness.png", 1185399,
                    "901cb5df5d82a3bfca72cd1836f813239a689cfc10efe4bbcbed1b1368e8118c") &&
                Matches(mask, InputRoot + "skin2_mask.png", 252350,
                    "365749ba5bd1883723e6099a017f3bd30e7792b9404c63ad2ee75f57589b4af3"))
                return SkinRevision.Original;
            if (Matches(albedo, RevisionRoot + "skin2_albedo.png", 2182633,
                    "38ae3931783784a968486dd8982b08d9c1ae2d95873534b9a2f58eac6ae0465a") &&
                Matches(roughness, RevisionRoot + "skin2_roughness.png", 1194872,
                    "eaa147aad7f15d9855690a708547610fafb41c80e1370567bfcbbb92a6ffecc9") &&
                Matches(mask, RevisionRoot + "skin2_mask.png", 252350,
                    "365749ba5bd1883723e6099a017f3bd30e7792b9404c63ad2ee75f57589b4af3"))
                return SkinRevision.Correction01;
            if (Matches(albedo, RestorationRoot + "skin2_albedo.png", 2183008,
                    "2eef9029b465ee6e98756859d3d493ced40620f08a854b5a0768ae265bac7843") &&
                Matches(roughness, RestorationRoot + "skin2_roughness.png", 1195032,
                    "9f2084b1d37b1f4685d9070f473a4be88d48650689562022e5a2d4f5630fd10f") &&
                Matches(mask, RestorationRoot + "skin2_mask.png", 252350,
                    "365749ba5bd1883723e6099a017f3bd30e7792b9404c63ad2ee75f57589b4af3"))
                return SkinRevision.Uv01Restoration01;
            throw new InvalidDataException("B1 skin payload is mixed, mutated or unapproved.");
        }

        private static void VerifyRevisionManifest(SkinRevision revision)
        {
            switch (revision)
            {
                case SkinRevision.Original:
                    VerifyPin(InputRoot + "manifest.json", 47536,
                        "1145ef69c3c6b6ace1336ea61d3f39ab7859787745024766a671965687a22ac6", 128 * 1024);
                    break;
                case SkinRevision.Correction01:
                    VerifyPin(RevisionRoot + "manifest.json", 48571,
                        "f30ac81ad0bd2780fea0185828cb86ef13832bb04d32d70737dbbb837dd33583", 128 * 1024);
                    break;
                case SkinRevision.Uv01Restoration01:
                    VerifyPin(RestorationRoot + "manifest.json", 78964,
                        "f1a29f40d362666bc8cce08a885c8b19d2a99521e331cef1ac69d9d9124cd37b", 128 * 1024);
                    break;
                default: throw new InvalidDataException("Unknown B1 revision.");
            }
        }

        private static string ExpectedMaterialSha(SkinRevision revision) => revision switch
        {
            SkinRevision.Original => OriginalMaterialSha,
            SkinRevision.Correction01 => RevisedMaterialSha,
            SkinRevision.Uv01Restoration01 => RestoredMaterialSha,
            _ => throw new InvalidDataException("Unknown B1 retained material revision.")
        };

        private static PinnedTexture ObserveKnownTexture(string asset)
        {
            using var stream = new FileStream(AbsoluteAssetPath(asset), FileMode.Open, FileAccess.Read, FileShare.Read);
            if (stream.Length < 1 || stream.Length > 128 * 1024 * 1024)
                throw new InvalidDataException("B1 texture size outside contract.");
            using var sha = SHA256.Create();
            string hash = BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", string.Empty).ToLowerInvariant();
            return new PinnedTexture(asset, stream.Length, hash);
        }

        private static bool Matches(PinnedTexture pin, string path, long bytes, string sha) =>
            pin.AssetPath == path && pin.Bytes == bytes && pin.Sha256 == sha;

        private static Texture2D VerifyTexture(PinnedTexture pin, bool srgb,
            bool mipmaps)
        {
            if (pin.AssetPath == null || !pin.AssetPath.StartsWith(InputRoot,
                    StringComparison.Ordinal) ||
                !pin.AssetPath.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Skin payload must be an owned PNG input.");
            VerifyPin(pin.AssetPath, pin.Bytes, pin.Sha256, 128 * 1024 * 1024);
            TextureImporter? importer = AssetImporter.GetAtPath(pin.AssetPath) as TextureImporter;
            if (importer == null)
                throw new InvalidDataException("Pinned skin PNG did not import as texture.");
            if (importer.sRGBTexture != srgb || importer.textureCompression !=
                TextureImporterCompression.Uncompressed ||
                importer.mipmapEnabled != mipmaps || importer.filterMode != FilterMode.Bilinear)
                throw new InvalidDataException("Pinned skin texture importer policy changed: " +
                    pin.AssetPath);
            Texture2D texture = AssetDatabase.LoadAssetAtPath<Texture2D>(pin.AssetPath);
            if (texture == null || texture.width < 1 || texture.height < 1 ||
                texture.width > 4096 || texture.height > 4096)
                throw new InvalidDataException("Pinned skin texture dimensions are invalid.");
            return texture;
        }

        private static void VerifyPin(string assetPath, long expectedBytes,
            string expectedSha, long maximumBytes)
        {
            if (expectedBytes < 1 || expectedBytes > maximumBytes ||
                !ImpulseNeutralBinding.IsLowerSha256(expectedSha))
                throw new InvalidDataException("Invalid B1 file pin.");
            string path = AbsoluteAssetPath(assetPath);
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (file.Length != expectedBytes)
                throw new InvalidDataException("B1 input byte count changed: " + assetPath);
            using SHA256 hash = SHA256.Create();
            var buffer = new byte[64 * 1024];
            long remaining = expectedBytes;
            while (remaining > 0)
            {
                int read = file.Read(buffer, 0, (int)Math.Min(buffer.Length, remaining));
                if (read <= 0) throw new InvalidDataException("B1 input truncated: " + assetPath);
                hash.TransformBlock(buffer, 0, read, buffer, 0);
                remaining -= read;
            }
            if (file.ReadByte() != -1)
                throw new InvalidDataException("B1 input grew: " + assetPath);
            hash.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
            string actual = BitConverter.ToString(hash.Hash!).Replace("-", string.Empty)
                .ToLowerInvariant();
            if (actual != expectedSha)
                throw new InvalidDataException("B1 input hash changed: " + assetPath);
        }

        private static string AbsoluteAssetPath(string assetPath)
        {
            if (!assetPath.StartsWith("Assets/Dvoroviki/", StringComparison.Ordinal) ||
                assetPath.Contains("..", StringComparison.Ordinal))
                throw new InvalidDataException("B1 asset path is unsafe.");
            string assets = Path.GetFullPath(Application.dataPath);
            string full = Path.GetFullPath(Path.Combine(assets,
                assetPath.Substring(7).Replace('/', Path.DirectorySeparatorChar)));
            if (!full.StartsWith(assets + Path.DirectorySeparatorChar,
                    StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("B1 asset escaped Unity Assets.");
            FileSystemInfo? cursor = new FileInfo(full);
            while (cursor != null)
            {
                if (cursor.Exists && (cursor.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("B1 asset has a reparse ancestor.");
                cursor = cursor is FileInfo file ? file.Directory : ((DirectoryInfo)cursor).Parent;
            }
            return full;
        }
    }
}
