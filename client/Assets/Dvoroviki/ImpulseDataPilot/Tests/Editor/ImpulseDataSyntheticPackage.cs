#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using UnityEngine;

namespace Dvoroviki.ImpulseDataPilot.Tests.Editor
{
    // Small numeric data written by the test, not an implementation of native fan math.
    internal sealed class ImpulseDataSyntheticPackage : IDisposable
    {
        private const string SourceCommit =
            "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
        private const string SourceContractSha =
            "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
        private readonly Dictionary<string, byte[]> raw =
            new Dictionary<string, byte[]>(StringComparer.Ordinal);
        private readonly string temporaryParent;

        public ImpulseDataSyntheticPackage(bool indexed = false, bool triangles = true)
        {
            temporaryParent = Path.GetFullPath(Path.GetTempPath());
            Root = Path.Combine(temporaryParent,
                "dv-data-pilot-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(Root, "blocks"));
            Manifest.native_to_unity_basis_row_major = new double[] {
                1, 0, 0, 0, 0, 1, 0, 0,
                0, 0, 1, 0, 0, 0, 0, 1
            };
            Manifest.basis_sha256 = Sha(BasisBytes(
                Manifest.native_to_unity_basis_row_major));
            Add("positions", "float32x3", Floats(
                0.1f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 0f), 3);
            Add("corners", "uint32", UInts(0, 1, 2), 3);
            if (triangles) Add("triangles", "uint32", UInts(0, 1, 2), 3);
            if (indexed)
            {
                Add("normals", "float32x3", Floats(
                    0f, 0f, 1f, 1f, 0f, 0f), 2);
                Add("normal_indices", "uint32", UInts(0, 1, 0), 3);
            }
            else Add("normals", "float32x3", Floats(
                0f, 0f, 1f, 0f, 0f, 1f, 0f, 0f, 1f), 3);
            Manifest.topology = new SyntheticTopology {
                vertex_count = 3, corner_count = 3,
                corner_vertex_block = "corners",
                triangle_corner_block = triangles ? "triangles" : string.Empty
            };
            Manifest.topology_ready = triangles;
            Manifest.snapshots = new[] { new SyntheticSnapshot {
                id = "S0-pre", action = "SyntheticIdle", frame = 1,
                subframe = 0d, expression = 0, intensity = 0d,
                stage = "pre", positions_block = "positions",
                normal_encoding = indexed ? "indexed_f32" : "direct_f32",
                normals_block = "normals",
                normal_indices_block = indexed ? "normal_indices" : string.Empty,
                triangle_corner_block = string.Empty
            } };
            WriteAll();
        }

        public string Root { get; }
        public SyntheticManifest Manifest { get; } = new SyntheticManifest();
        public ImpulseDataExpectedPins Pins { get; private set; }

        public SyntheticBlock Block(string id)
        {
            foreach (SyntheticBlock block in Manifest.blocks)
                if (block.id == id) return block;
            throw new ArgumentException("Unknown synthetic block: " + id);
        }
        public string BlockPath(string id) =>
            Path.Combine(Root, "blocks", id + ".bin.gz");

        public void ReplaceRaw(string id, byte[] bytes)
        {
            raw[id] = bytes;
            WriteBlock(Block(id));
            RewriteManifest();
        }

        public void SetBasis(double[] values)
        {
            if (values == null || values.Length != 16)
                throw new ArgumentException("Synthetic basis must contain 16 doubles.");
            Manifest.native_to_unity_basis_row_major = (double[])values.Clone();
            Manifest.basis_sha256 = Sha(BasisBytes(values));
            RewriteManifest();
        }

        public void RewriteManifest()
        {
            WriteManifestJson(JsonUtility.ToJson(Manifest));
        }

        public void RewriteWithMaliciousNestedReadiness(bool omitRoot)
        {
            if (Manifest.topology_ready)
                throw new InvalidOperationException("Use a root-not-ready synthetic fixture.");
            string json = JsonUtility.ToJson(Manifest);
            const string rootFlag = "\"topology_ready\":false,";
            if (omitRoot)
            {
                if (!json.Contains(rootFlag)) throw new InvalidDataException("Root flag missing.");
                json = json.Replace(rootFlag, string.Empty);
            }
            const string topologyStart = "\"topology\":{";
            if (!json.Contains(topologyStart)) throw new InvalidDataException("Topology missing.");
            json = json.Replace(topologyStart,
                "\"topology\":{\"topology_ready\":true,");
            WriteManifestJson(json);
        }

        private void WriteManifestJson(string json)
        {
            byte[] bytes = System.Text.Encoding.UTF8.GetBytes(json);
            File.WriteAllBytes(Path.Combine(Root, "manifest.json"), bytes);
            Pins = new ImpulseDataExpectedPins(Sha(bytes), SourceCommit,
                SourceContractSha);
        }

        private void Add(string id, string kind, byte[] bytes, long count)
        {
            raw.Add(id, bytes);
            var block = new SyntheticBlock { id = id, kind = kind, count = count,
                relative_path = "blocks/" + id + ".bin.gz" };
            var all = new List<SyntheticBlock>(Manifest.blocks) { block };
            Manifest.blocks = all.ToArray();
        }

        private void WriteAll()
        {
            foreach (SyntheticBlock block in Manifest.blocks) WriteBlock(block);
            RewriteManifest();
        }

        private void WriteBlock(SyntheticBlock block)
        {
            byte[] bytes = raw[block.id];
            byte[] stored;
            using (var memory = new MemoryStream())
            {
                using (var gzip = new GZipStream(memory,
                    System.IO.Compression.CompressionLevel.Optimal, true))
                    gzip.Write(bytes, 0, bytes.Length);
                stored = memory.ToArray();
            }
            block.raw_bytes = bytes.Length;
            block.raw_sha256 = Sha(bytes);
            block.stored_bytes = stored.Length;
            block.stored_sha256 = Sha(stored);
            File.WriteAllBytes(BlockPath(block.id), stored);
        }

        public static byte[] Floats(params float[] values)
        {
            using var memory = new MemoryStream();
            using (var writer = new BinaryWriter(memory, System.Text.Encoding.UTF8, true))
                foreach (float value in values) writer.Write(value);
            return memory.ToArray();
        }
        public static byte[] UInts(params uint[] values)
        {
            using var memory = new MemoryStream();
            using (var writer = new BinaryWriter(memory, System.Text.Encoding.UTF8, true))
                foreach (uint value in values) writer.Write(value);
            return memory.ToArray();
        }
        private static byte[] BasisBytes(double[] values)
        {
            using var memory = new MemoryStream();
            foreach (double value in values)
            {
                byte[] encoded = BitConverter.GetBytes(value);
                if (!BitConverter.IsLittleEndian) Array.Reverse(encoded);
                memory.Write(encoded, 0, encoded.Length);
            }
            return memory.ToArray();
        }
        public static string Sha(byte[] bytes)
        {
            using var digest = SHA256.Create();
            return BitConverter.ToString(digest.ComputeHash(bytes)).Replace("-", "")
                .ToLowerInvariant();
        }

        public void Dispose()
        {
            string expectedPrefix = temporaryParent.TrimEnd(Path.DirectorySeparatorChar) +
                Path.DirectorySeparatorChar + "dv-data-pilot-";
            if (!Root.StartsWith(expectedPrefix, StringComparison.OrdinalIgnoreCase) ||
                Path.GetFileName(Root).Length != "dv-data-pilot-".Length + 32)
                throw new IOException("Refusing to remove a non-owned fixture directory.");
            if (Directory.Exists(Root))
            {
                if ((new DirectoryInfo(Root).Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Refusing to follow a fixture directory reparse point.");
                Directory.Delete(Root, true);
            }
        }

        [Serializable] internal sealed class SyntheticManifest
        {
            public string schema = "DV-IMPULSE-DATA-PILOT-001";
            public bool data_only = true;
            public bool topology_ready;
            public string mesh_id = "Impulse_Base";
            public string coordinate_space = "native_mesh_local";
            public string source_commit = SourceCommit;
            public string source_contract_sha256 = SourceContractSha;
            public double[] native_to_unity_basis_row_major = Array.Empty<double>();
            public string basis_sha256 = string.Empty;
            public SyntheticBlock[] blocks = Array.Empty<SyntheticBlock>();
            public SyntheticTopology topology = new SyntheticTopology();
            public SyntheticSnapshot[] snapshots = Array.Empty<SyntheticSnapshot>();
        }
        [Serializable] internal sealed class SyntheticBlock
        {
            public string id = string.Empty, relative_path = string.Empty;
            public string kind = string.Empty, compression = "gzip";
            public long count, raw_bytes, stored_bytes;
            public string raw_sha256 = string.Empty, stored_sha256 = string.Empty;
        }
        [Serializable] internal sealed class SyntheticTopology
        {
            public int vertex_count, corner_count;
            public string corner_vertex_block = string.Empty;
            public string triangle_corner_block = string.Empty;
        }
        [Serializable] internal sealed class SyntheticSnapshot
        {
            public string id = string.Empty, action = string.Empty, stage = string.Empty;
            public int frame, expression;
            public double subframe, intensity;
            public string positions_block = string.Empty, normal_encoding = string.Empty;
            public string normals_block = string.Empty, normal_indices_block = string.Empty;
            public string triangle_corner_block = string.Empty;
        }
    }
}
