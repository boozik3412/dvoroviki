#nullable enable
using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Dvoroviki.HeadquartersDelivery.Client.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Dvoroviki.HeadquartersDelivery.Tests.Editor
{
    public sealed class B1HeroCorrectionImportTests
    {
        private const string Albedo =
            "Assets/Dvoroviki/HeadquartersDelivery/HeroContent/Inputs/skin2_albedo.png";
        private const string Roughness =
            "Assets/Dvoroviki/HeadquartersDelivery/HeroContent/Inputs/skin2_roughness.png";

        [Test]
        public void OwnedSkin2ImportDisablesOnlyItsMipChainAndPreservesRawPins()
        {
            string output = RequiredOutput();
            Assert.IsFalse(Directory.Exists(output));
            Directory.CreateDirectory(output);
            string albedoSha = HashExact(Albedo, 2149954);
            string roughnessSha = HashExact(Roughness, 1185399);
            TextureImporter albedo = AssetImporter.GetAtPath(Albedo) as TextureImporter ??
                throw new InvalidDataException("Owned albedo importer is missing.");
            TextureImporter roughness = AssetImporter.GetAtPath(Roughness) as TextureImporter ??
                throw new InvalidDataException("Owned roughness importer is missing.");
            Texture2D a = AssetDatabase.LoadAssetAtPath<Texture2D>(Albedo) ??
                throw new InvalidDataException("Owned albedo texture is missing.");
            Texture2D r = AssetDatabase.LoadAssetAtPath<Texture2D>(Roughness) ??
                throw new InvalidDataException("Owned roughness texture is missing.");
            Material skin = AssetDatabase.LoadAssetAtPath<Material>(
                B1HeroContentInstaller.SkinMaterialPath) ??
                throw new InvalidDataException("Owned skin2 material is missing.");
            WriteNew(Path.Combine(output, "import-observed.json"),
                "{\"albedo_raw_sha256\":\"" + albedoSha + "\"," +
                "\"roughness_raw_sha256\":\"" + roughnessSha + "\"," +
                "\"albedo_mipmaps\":" + Bool(albedo.mipmapEnabled) + "," +
                "\"roughness_mipmaps\":" + Bool(roughness.mipmapEnabled) + "," +
                "\"albedo_mip_count\":" + a.mipmapCount + "," +
                "\"roughness_mip_count\":" + r.mipmapCount + "," +
                "\"albedo_filter\":\"" + albedo.filterMode + "\"," +
                "\"roughness_filter\":\"" + roughness.filterMode + "\"}");
            Assert.AreEqual("a9a224412d9a6636135e54b1433be5dd695b87b247f004c6926a865c7b4e0a73",
                albedoSha);
            Assert.AreEqual("901cb5df5d82a3bfca72cd1836f813239a689cfc10efe4bbcbed1b1368e8118c",
                roughnessSha);
            Assert.IsFalse(albedo.mipmapEnabled);
            Assert.IsFalse(roughness.mipmapEnabled);
            Assert.AreEqual(1, a.mipmapCount);
            Assert.AreEqual(1, r.mipmapCount);
            Assert.AreEqual(FilterMode.Bilinear, albedo.filterMode);
            Assert.AreEqual(FilterMode.Bilinear, roughness.filterMode);
            Assert.AreEqual(Albedo, AssetDatabase.GetAssetPath(skin.GetTexture("_BaseMap")));
            Assert.AreEqual(Roughness,
                AssetDatabase.GetAssetPath(skin.GetTexture("_RoughnessMap")));
            Assert.IsTrue(albedo.sRGBTexture);
            Assert.IsFalse(roughness.sRGBTexture);
        }

        private static string HashExact(string assetPath, int expectedBytes)
        {
            string path = Path.GetFullPath(Path.Combine(Application.dataPath,
                assetPath.Substring(7).Replace('/', Path.DirectorySeparatorChar)));
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (file.Length != expectedBytes)
                throw new InvalidDataException("Pinned B1 input length changed.");
            using SHA256 hash = SHA256.Create();
            var buffer = new byte[64 * 1024];
            int remaining = expectedBytes;
            while (remaining > 0)
            {
                int read = file.Read(buffer, 0, Math.Min(buffer.Length, remaining));
                if (read <= 0) throw new EndOfStreamException("Pinned B1 input truncated.");
                hash.TransformBlock(buffer, 0, read, buffer, 0);
                remaining -= read;
            }
            if (file.ReadByte() != -1)
                throw new InvalidDataException("Pinned B1 input grew.");
            hash.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
            return BitConverter.ToString(hash.Hash!).Replace("-", string.Empty).ToLowerInvariant();
        }

        private static string RequiredOutput()
        {
            string? value = Environment.GetEnvironmentVariable("DV_B1_HERO_CORRECTION_IMPORT_ROOT");
            string project = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            string expected = Path.Combine(project, "builds", "DV-B1-HERO001", "correction01",
                "primary", "import-check-attempt01");
            if (string.IsNullOrWhiteSpace(value) || !Path.IsPathFullyQualified(value) ||
                !string.Equals(Path.GetFullPath(value), expected,
                    StringComparison.OrdinalIgnoreCase))
                throw new IOException("Exact owned B1 import check output required.");
            return expected;
        }

        private static string Bool(bool value) => value ? "true" : "false";
        private static void WriteNew(string path, string text)
        {
            byte[] bytes = new UTF8Encoding(false, true).GetBytes(text + "\n");
            using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            file.Write(bytes, 0, bytes.Length);
            file.Flush(true);
        }
    }
}
