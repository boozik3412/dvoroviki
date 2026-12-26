#nullable enable
using System;
using System.Globalization;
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
    public sealed class B1HeroBuildTests
    {
        private const string PublicManifest =
            "Assets/Dvoroviki/HeadquartersDelivery/HeroContent/Inputs/manifest.json";
        private const int PublicManifestBytes = 47536;
        private const string PublicManifestSha =
            "1145ef69c3c6b6ace1336ea61d3f39ab7859787745024766a671965687a22ac6";
        private const string DesignerHandoffSha =
            "6d4901e85d63aff35d1e854413ab408d91a62eb35af86dec0db43032eb999ac6";

        [Test]
        public void PinnedSkinPayloadBuildsFreshFullHeroAndG3Scene()
        {
            string attempt = Environment.GetEnvironmentVariable("DV_B1_HERO001_BUILD_ATTEMPT") ?? "01";
            if (attempt != "01" && attempt != "02")
                throw new InvalidDataException("Only the planned first or corrective build attempt is allowed.");
            string output = RequiredOutput(attempt);
            Assert.IsFalse(Directory.Exists(output));
            string handoffSha = RequiredLowerSha("DV_B1_HERO001_DESIGN_HANDOFF_SHA256");
            Assert.AreEqual(DesignerHandoffSha, handoffSha);
            B1HeroContentInstaller.PinnedTexture albedo = ReadTexture("ALBEDO");
            B1HeroContentInstaller.PinnedTexture roughness = ReadTexture("ROUGHNESS");
            B1HeroContentInstaller.PinnedTexture mask = ReadTexture("MASK");
            VerifyPublicManifest(albedo, roughness, mask);
            Directory.CreateDirectory(output);

            ImpulseNeutralBinding result = B1HeroContentInstaller.InstallFresh(
                albedo, roughness, mask, resumePinnedMaterial: attempt == "02");
            B1HeroSceneBuilder.ValidateFullHero(result);
            B1HeroSceneBuilder.Build();
            ImpulseNeutralBinding? readback = AssetDatabase.LoadAssetAtPath<ImpulseNeutralBinding>(
                B1HeroSceneBuilder.BindingPath);
            Assert.IsNotNull(readback);
            Assert.AreEqual(B1HeroSceneBuilder.BindingPath, AssetDatabase.GetAssetPath(readback));
            B1HeroSceneBuilder.ValidateFullHero(readback);
            Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<SceneAsset>(B1HeroSceneBuilder.ScenePath));
            WriteNew(Path.Combine(output, "build.json"),
                "{\"state\":\"B1_HERO_SCENE_BUILT_FROM_PINNED_SKIN_PAYLOAD\"," +
                "\"attempt\":\"" + attempt + "\"," +
                "\"resumed_exact_partial_material\":" +
                    (attempt == "02" ? "true" : "false") + "," +
                "\"designer_handoff_sha256\":\"" + handoffSha + "\"," +
                "\"public_manifest_sha256\":\"" + PublicManifestSha + "\"," +
                "\"albedo_sha256\":\"" + albedo.Sha256 + "\"," +
                "\"roughness_sha256\":\"" + roughness.Sha256 + "\"," +
                "\"mask_sha256\":\"" + mask.Sha256 + "\"," +
                "\"prefab\":\"" + B1HeroContentInstaller.PrefabPath + "\"," +
                "\"scene\":\"" + B1HeroSceneBuilder.ScenePath + "\"}");
        }

        private static void VerifyPublicManifest(
            B1HeroContentInstaller.PinnedTexture albedo,
            B1HeroContentInstaller.PinnedTexture roughness,
            B1HeroContentInstaller.PinnedTexture mask)
        {
            string path = Path.GetFullPath(Path.Combine(Application.dataPath,
                PublicManifest.Substring(7).Replace('/', Path.DirectorySeparatorChar)));
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (file.Length != PublicManifestBytes)
                throw new InvalidDataException("Frozen B1 manifest byte count changed.");
            var raw = new byte[PublicManifestBytes];
            int cursor = 0;
            while (cursor < raw.Length)
            {
                int count = file.Read(raw, cursor, raw.Length - cursor);
                if (count <= 0) throw new InvalidDataException("Frozen B1 manifest truncated.");
                cursor += count;
            }
            if (file.ReadByte() != -1)
                throw new InvalidDataException("Frozen B1 manifest grew.");
            using SHA256 sha = SHA256.Create();
            string actual = BitConverter.ToString(sha.ComputeHash(raw)).Replace("-", string.Empty)
                .ToLowerInvariant();
            if (actual != PublicManifestSha)
                throw new InvalidDataException("Frozen B1 manifest SHA-256 changed.");
            PayloadManifest? manifest = JsonUtility.FromJson<PayloadManifest>(
                new UTF8Encoding(false, true).GetString(raw));
            if (manifest == null || manifest.schema != "B1_HERO_PBR_PACKAGE_1" ||
                manifest.state != "READY_DATA_FOR_UNITY_SHOW_NOT_OWNER_ACCEPTED" ||
                manifest.textures == null || manifest.textures.Length != 3 ||
                manifest.material_change == null ||
                manifest.material_change.unity_object != "Neutral_Impulse_Base" ||
                manifest.material_change.material_slot != 0 ||
                manifest.material_change.uv_channel != 0 ||
                manifest.material_change.new_material != "B1_Impulse_Skin2_Composite" ||
                manifest.full_hero_reuse == null ||
                manifest.full_hero_reuse.body_mesh_count != 25 ||
                manifest.full_hero_reuse.hair_mesh_count != 1 ||
                manifest.full_hero_reuse.body_triangles != 140681 ||
                manifest.full_hero_reuse.hair_triangles != 1431666 ||
                manifest.full_hero_reuse.prefab == null ||
                manifest.full_hero_reuse.prefab.sha256 !=
                    "767db6213d63e8cc84a66875957296b6bbc02923f680f5fd4e90abf872d4dcf6")
                throw new InvalidDataException("Frozen B1 manifest schema/source mapping changed.");
            VerifyTextureEntry(manifest.textures, "skin2_albedo.png", "sRGB", albedo);
            VerifyTextureEntry(manifest.textures, "skin2_roughness.png", "Linear", roughness);
            VerifyTextureEntry(manifest.textures, "skin2_mask.png", "Linear", mask);
        }

        private static void VerifyTextureEntry(TextureEntry[] entries, string name,
            string colorSpace, B1HeroContentInstaller.PinnedTexture pin)
        {
            string expectedAsset =
                "Assets/Dvoroviki/HeadquartersDelivery/HeroContent/Inputs/" + name;
            TextureEntry? found = null;
            foreach (TextureEntry entry in entries)
                if (entry.path == name)
                {
                    if (found != null) throw new InvalidDataException("Duplicate B1 texture pin.");
                    found = entry;
                }
            if (found == null || pin.AssetPath != expectedAsset ||
                found.bytes != pin.Bytes || found.sha256 != pin.Sha256 ||
                found.color_space != colorSpace || found.width != 2048 ||
                found.height != 2048 || found.uv_channel != 0 ||
                found.channels != "RGB8")
                throw new InvalidDataException("Frozen B1 texture map changed: " + name);
        }

        [Serializable] private sealed class PayloadManifest
        {
            public string schema = string.Empty, state = string.Empty;
            public TextureEntry[] textures = Array.Empty<TextureEntry>();
            public MaterialChange? material_change;
            public HeroReuse? full_hero_reuse;
        }

        [Serializable] private sealed class TextureEntry
        {
            public string path = string.Empty, sha256 = string.Empty,
                color_space = string.Empty, channels = string.Empty;
            public int bytes, width, height, uv_channel;
        }

        [Serializable] private sealed class MaterialChange
        {
            public string unity_object = string.Empty, new_material = string.Empty;
            public int material_slot, uv_channel;
        }

        [Serializable] private sealed class HeroReuse
        {
            public int body_mesh_count, hair_mesh_count, body_triangles, hair_triangles;
            public PrefabPin? prefab;
        }

        [Serializable] private sealed class PrefabPin
        { public string sha256 = string.Empty; }

        private static B1HeroContentInstaller.PinnedTexture ReadTexture(string kind)
        {
            string prefix = "DV_B1_HERO001_" + kind + "_";
            string? path = Environment.GetEnvironmentVariable(prefix + "ASSET_PATH");
            string? bytesText = Environment.GetEnvironmentVariable(prefix + "BYTES");
            if (string.IsNullOrWhiteSpace(path) ||
                !long.TryParse(bytesText, NumberStyles.None, CultureInfo.InvariantCulture,
                    out long bytes) || bytes < 1 || bytes > 128L * 1024L * 1024L)
                throw new InvalidDataException("Pinned B1 texture input is missing: " + kind);
            return new B1HeroContentInstaller.PinnedTexture(path, bytes,
                RequiredLowerSha(prefix + "SHA256"));
        }

        private static string RequiredLowerSha(string name)
        {
            string? sha = Environment.GetEnvironmentVariable(name);
            if (!ImpulseNeutralBinding.IsLowerSha256(sha))
                throw new InvalidDataException("Exact lowercase B1 SHA-256 required: " + name);
            return sha!;
        }

        private static string RequiredOutput(string attempt)
        {
            string? value = Environment.GetEnvironmentVariable("DV_B1_HERO001_BUILD_OUTPUT_ROOT");
            string project = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            string expected = Path.Combine(project, "builds", "DV-B1-HERO001", "setup",
                "attempt" + attempt);
            if (string.IsNullOrWhiteSpace(value) || !Path.IsPathFullyQualified(value) ||
                !string.Equals(Path.GetFullPath(value), expected,
                    StringComparison.OrdinalIgnoreCase))
                throw new IOException("Exact B1 hero setup output is required.");
            return expected;
        }

        private static void WriteNew(string path, string value)
        {
            byte[] bytes = new UTF8Encoding(false, true).GetBytes(value + "\n");
            using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write,
                FileShare.None);
            file.Write(bytes, 0, bytes.Length);
            file.Flush(true);
        }
    }
}
