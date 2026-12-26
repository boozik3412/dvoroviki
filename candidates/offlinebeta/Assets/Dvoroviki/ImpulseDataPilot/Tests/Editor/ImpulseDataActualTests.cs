#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using NUnit.Framework;
using UnityEditor.Compilation;
using UnityEngine;
using UnityEngine.Profiling;

namespace Dvoroviki.ImpulseDataPilot.Tests.Editor
{
    public sealed class ImpulseDataActualTests
    {
        private const string ArtistRoot = @"X:\Workspace\Source\Дворовики";
        private const string PackageRoot = ArtistRoot +
            @"\art\impulse_animation_v001\data_pilot001\package";
        private const string ManifestSha =
            "551d293c70fb5b579a8ab5a277ee1cd9d0af3c076759252c522bd64d1e662bbd";
        private const string SourceCommit =
            "1b44ad73e15126158c6c84b3fedaaf2b6047d2d2";
        private const string SourceContractSha =
            "68c68bcc14c5d15e24efd191c823f7d41d9c3a7edc622748ef6209fe98960f38";
        private const string BasisSha =
            "7e1ddd8577fb80d466b5b06bdf01bf5f4f8d666470f461c2dfc0c162b2e33305";
        private const string FreezeSha =
            "b9b14ba85af6b2d9321e969bd203c30052773674fa91334c1801904ddd2354f4";
        private const string ContractRelative =
            "reports/DV-ANIM001/idle004_unity_export/normal_mapper01/fan_source01/proof01/head-capture-contract.json";
        private const string FreezeRelative =
            "reports/DV-ANIM001-DATA-PILOT001/freeze-manifest.json";

        [Test]
        public void AllThirteenActualSnapshotsMatchIndependentNativeArrays()
        {
            string artist = ExactEnv("DV_IMPULSE_DATA_PILOT_REFERENCE_ROOT", ArtistRoot);
            string packageRoot = ExactEnv("DV_IMPULSE_DATA_PILOT_PACKAGE_ROOT", PackageRoot);
            string output = ExactOutputRoot();
            byte[] contractBytes = Pinned(artist, ContractRelative, 33331, SourceContractSha);
            HeadContract head = JsonUtility.FromJson<HeadContract>(
                System.Text.Encoding.UTF8.GetString(contractBytes));
            Assert.AreEqual("ImpulseHeadCaptureContract1", head.schema);
            Assert.AreEqual(13, head.capture_count);
            Assert.AreEqual(354188, head.corners_per_capture);
            Assert.AreEqual(13, head.captures.Length);
            byte[] freezeBytes = Pinned(artist, FreezeRelative, 165552, FreezeSha);
            FreezeManifest freeze = JsonUtility.FromJson<FreezeManifest>(
                System.Text.Encoding.UTF8.GetString(freezeBytes));
            Assert.AreEqual("DataPilot001Freeze1", freeze.schema);
            Assert.AreEqual(625, freeze.file_count);
            Assert.AreEqual(ManifestSha, freeze.selected_manifest_sha256);
            Assert.AreEqual(625, freeze.files.Length);
            byte[] actualManifestBytes = Pinned(packageRoot, "manifest.json", 18829, ManifestSha);
            ActualManifest actualManifest = JsonUtility.FromJson<ActualManifest>(
                System.Text.Encoding.UTF8.GetString(actualManifestBytes));
            Assert.IsTrue(actualManifest.topology_ready);
            Assert.AreEqual(13, actualManifest.snapshots.Length);
            Assert.AreEqual(9, actualManifest.snapshots.Count(x =>
                !string.IsNullOrEmpty(x.triangle_corner_block)));

            var pins = new ImpulseDataExpectedPins(ManifestSha,
                SourceCommit, SourceContractSha);
            long managedBefore = GC.GetTotalMemory(false);
            long unityBytesBefore = Profiler.GetTotalAllocatedMemoryLong();
            var timer = Stopwatch.StartNew();
            Assert.IsTrue(ImpulseDataReader.TryRead(packageRoot, pins,
                out ImpulseDataPackage? package, out ImpulseDataReadError error),
                error.ToString());
            timer.Stop();
            long readMilliseconds = timer.ElapsedMilliseconds;
            long managedAfterRead = GC.GetTotalMemory(false);
            long unityBytesAfterRead = Profiler.GetTotalAllocatedMemoryLong();
            Assert.IsTrue(package!.TopologyReady);
            Assert.AreEqual(86374, package.VertexCount);
            Assert.AreEqual(354188, package.CornerCount);
            CollectionAssert.AreEquivalent(head.captures.Select(x => x.id).ToArray(),
                package.SnapshotIds);

            byte[] topologyBytes = Pinned(artist, head.topology.payload.path,
                head.topology.payload.bytes, head.topology.payload.sha256);
            var records = new List<StageRecord>();
            var triangleHashes = new HashSet<string>(StringComparer.Ordinal);
            long firstDecodeMilliseconds = -1, firstMeshMilliseconds = -1;
            for (int stage = 0; stage < head.captures.Length; stage++)
            {
                HeadCapture source = head.captures[stage];
                timer.Restart();
                Assert.IsTrue(package.TryGetSnapshot(source.id,
                    out ImpulseDataSnapshot? snapshot), source.id);
                timer.Stop();
                if (stage == 0) firstDecodeMilliseconds = timer.ElapsedMilliseconds;
                Assert.IsNotNull(snapshot);
                byte[] sourceBinary = Pinned(artist, source.binary_pin.path,
                    source.binary_pin.bytes, source.binary_pin.sha256);
                byte[] positions = VectorBytes(snapshot!.Positions);
                byte[] normals = VectorBytes(snapshot.CornerNormals);
                CompareSlice(source.id + "/positions", positions, sourceBinary,
                    source.positions);
                CompareSlice(source.id + "/independent_native_normals", normals,
                    sourceBinary, source.independent_native_expected);
                CompareSlice(source.id + "/corner_vertices",
                    IntBytes(snapshot.CornerVertexIndices), topologyBytes,
                    head.topology.blocks.loop_vertices);

                string triangleRelative = "art/impulse_animation_v001/data_pilot001/" +
                    "triangles01/native/attempt01/" + source.id + "-triangles.u32";
                FreezeFile trianglePin = FindFrozen(freeze, triangleRelative);
                byte[] triangles = Pinned(artist, triangleRelative,
                    trianglePin.bytes, trianglePin.sha256);
                byte[] decodedTriangles = IntBytes(snapshot.TriangleCornerIndices);
                Assert.AreEqual(triangles.Length, decodedTriangles.Length,
                    source.id + "/triangles/bytes");
                CollectionAssert.AreEqual(triangles, decodedTriangles,
                    source.id + "/independent_native_triangles");
                triangleHashes.Add(trianglePin.sha256);
                Assert.IsTrue(snapshot.HasExactTriangles, source.id);
                timer.Restart();
                Assert.IsTrue(ImpulseDataPreviewMeshBuilder.TryBuild(snapshot,
                    out Mesh? mesh, out ImpulseDataPreviewStatus previewStatus),
                    source.id + "/" + previewStatus);
                timer.Stop();
                if (stage == 0) firstMeshMilliseconds = timer.ElapsedMilliseconds;
                try
                {
                    Assert.AreEqual(package.CornerCount, mesh!.vertexCount,
                        source.id + "/expanded_corners");
                    Assert.AreEqual(snapshot.TriangleCornerIndices.Length,
                        mesh.triangles.Length, source.id + "/triangle_count");
                    Assert.AreEqual(package.CornerCount, mesh.normals.Length,
                        source.id + "/normal_count");
                }
                finally { if (mesh != null) UnityEngine.Object.DestroyImmediate(mesh); }
                records.Add(new StageRecord { id = source.id,
                    positionsSha256 = Hash(positions),
                    nativeNormalsSha256 = Hash(normals),
                    nativeTrianglesSha256 = Hash(decodedTriangles),
                    corners = snapshot.CornerNormals.Length,
                    triangles = snapshot.TriangleCornerIndices.Length / 3 });
                WriteEvidence(output, new ComparisonEvidence {
                    state = "PARTIAL", stages = records.ToArray(),
                    readMilliseconds = readMilliseconds,
                    firstDecodeMilliseconds = firstDecodeMilliseconds,
                    firstMeshMilliseconds = firstMeshMilliseconds,
                    managedBytesBefore = managedBefore,
                    managedBytesAfterRead = managedAfterRead,
                    unityAllocatedBefore = unityBytesBefore,
                    unityAllocatedAfterRead = unityBytesAfterRead
                });
            }
            Assert.AreEqual(8, triangleHashes.Count, "independent native triangle streams");
            Assert.AreEqual(13, records.Count);
            WriteEvidence(output, new ComparisonEvidence {
                state = "PASS_ALL_13_INDEPENDENT_ARRAYS",
                stages = records.ToArray(), readMilliseconds = readMilliseconds,
                firstDecodeMilliseconds = firstDecodeMilliseconds,
                firstMeshMilliseconds = firstMeshMilliseconds,
                managedBytesBefore = managedBefore,
                managedBytesAfterRead = managedAfterRead,
                unityAllocatedBefore = unityBytesBefore,
                unityAllocatedAfterRead = unityBytesAfterRead
            });
        }

        [Test]
        public void RootFalseOrMissingCannotBeOverriddenByNestedTrue()
        {
            foreach (bool omitRoot in new[] { false, true })
            {
                using var synthetic = new ImpulseDataSyntheticPackage(triangles: true);
                synthetic.Manifest.topology_ready = false;
                synthetic.RewriteWithMaliciousNestedReadiness(omitRoot);
                Assert.IsFalse(ImpulseDataReader.TryRead(synthetic.Root, synthetic.Pins,
                    out ImpulseDataPackage? package, out ImpulseDataReadError error));
                Assert.AreEqual(ImpulseDataReadError.SnapshotInvalid, error,
                    "omitRoot=" + omitRoot);
                Assert.IsNull(package);
            }
        }

        [Test]
        public void ActualPlayerCompilationAndLoadedAssembliesExcludeOldFanRuntime()
        {
            string output = ExactOutputRoot();
            UnityEditor.Compilation.Assembly[] graph =
                CompilationPipeline.GetAssemblies(AssembliesType.Player);
            UnityEditor.Compilation.Assembly? reader = graph.SingleOrDefault(x =>
                x.name == "Dvoroviki.ImpulseDataPilot.Client");
            Assert.IsNotNull(reader, "new reader missing from actual player graph");
            var rows = new List<AssemblyRecord>();
            foreach (UnityEditor.Compilation.Assembly assembly in graph)
            {
                var referenced = assembly.assemblyReferences == null ?
                    Array.Empty<string>() : assembly.assemblyReferences.Select(x => x.name).ToArray();
                string[] compiled = assembly.compiledAssemblyReferences ?? Array.Empty<string>();
                string[] sources = assembly.sourceFiles ?? Array.Empty<string>();
                rows.Add(new AssemblyRecord { name = assembly.name,
                    references = referenced, compiledReferences = compiled,
                    sourceFiles = sources });
                Assert.IsFalse(Forbidden(assembly.name), "player assembly " + assembly.name);
                foreach (string source in sources)
                    Assert.IsFalse(Forbidden(source), "player source " + source);
                foreach (string dependency in referenced.Concat(compiled))
                    Assert.IsFalse(Forbidden(dependency), "player dependency " + dependency);
            }
            string[] loaded = AppDomain.CurrentDomain.GetAssemblies()
                .Select(x => x.GetName().Name ?? string.Empty).OrderBy(x => x).ToArray();
            foreach (string assembly in loaded)
                Assert.IsFalse(Forbidden(assembly), "loaded assembly " + assembly);
            string library = Path.GetFullPath(Path.Combine(Application.dataPath,
                "..", "Library", "ScriptAssemblies"));
            string[] staleDisk = Directory.Exists(library) ?
                Directory.GetFiles(library, "*ImpulseAnimation*.dll", SearchOption.TopDirectoryOnly)
                    .Select(Path.GetFileName).OrderBy(x => x).ToArray() : Array.Empty<string>();
            string[] readerRefs = reader!.assemblyReferences == null ?
                Array.Empty<string>() : reader.assemblyReferences.Select(x => x.name).ToArray();
            string[] readerCompiled = reader.compiledAssemblyReferences ?? Array.Empty<string>();
            foreach (string dependency in readerCompiled)
                Assert.IsFalse(Forbidden(dependency), "new runtime compiled dependency");
            Directory.CreateDirectory(output);
            File.WriteAllText(Path.Combine(output, "assembly-audit.json"),
                JsonUtility.ToJson(new AssemblyEvidence { state = "PASS_EDITOR_GRAPH_ONLY",
                    player = rows.ToArray(), loaded = loaded, staleLibraryFiles = staleDisk,
                    readerReferences = readerRefs,
                    readerCompiledReferences = readerCompiled }, true));
        }

        private static bool Forbidden(string value) =>
            value.IndexOf("ImpulseAnimation", StringComparison.OrdinalIgnoreCase) >= 0 ||
            value.IndexOf("Normals/Fans", StringComparison.OrdinalIgnoreCase) >= 0 ||
            value.IndexOf("Normals\\Fans", StringComparison.OrdinalIgnoreCase) >= 0;

        private static string ExactEnv(string name, string expected)
        {
            string? value = Environment.GetEnvironmentVariable(name);
            if (string.IsNullOrWhiteSpace(value) || !Path.IsPathFullyQualified(value) ||
                !string.Equals(Path.GetFullPath(value), Path.GetFullPath(expected),
                    StringComparison.OrdinalIgnoreCase))
                throw new IOException("Exact frozen input root required: " + name);
            CheckNoReparseParents(value);
            return Path.GetFullPath(value);
        }
        private static string ExactOutputRoot()
        {
            string? value = Environment.GetEnvironmentVariable(
                "DV_IMPULSE_DATA_PILOT_OUTPUT_ROOT");
            string repo = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            if (string.IsNullOrWhiteSpace(value) || !Path.IsPathFullyQualified(value))
                throw new IOException("Owned comparison output root required.");
            string root = Path.GetFullPath(value);
            bool allowed = false;
            foreach (string attempt in new[] { "attempt01", "attempt02", "attempt03" })
                if (string.Equals(root, Path.Combine(repo, "builds",
                    "DV-IMPULSE-DATA-PILOT001", "runtime01", "comparison", attempt),
                    StringComparison.OrdinalIgnoreCase)) allowed = true;
            if (!allowed) throw new IOException("Comparison output escaped grant.");
            CheckNoReparseParents(Path.GetDirectoryName(root)!);
            return root;
        }
        private static byte[] Pinned(string root, string relative, int bytes, string sha)
        {
            if (relative.IndexOf("..", StringComparison.Ordinal) >= 0 ||
                Path.IsPathRooted(relative)) throw new IOException("Reference path escaped.");
            string path = Path.GetFullPath(Path.Combine(root,
                relative.Replace('/', Path.DirectorySeparatorChar)));
            if (!path.StartsWith(Path.GetFullPath(root) + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase)) throw new IOException("Reference path escaped.");
            CheckNoReparseParents(Path.GetDirectoryName(path)!);
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0 ||
                new FileInfo(path).Length != bytes)
                throw new IOException("Pinned numeric input size/path mismatch: " + relative);
            byte[] data = File.ReadAllBytes(path);
            Assert.AreEqual(sha, Hash(data), relative);
            return data;
        }
        private static void CheckNoReparseParents(string path)
        {
            DirectoryInfo? cursor = new DirectoryInfo(path);
            while (cursor != null)
            {
                if (cursor.Exists && (cursor.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Reparse parent in numeric reference input.");
                cursor = cursor.Parent;
            }
        }
        private static FreezeFile FindFrozen(FreezeManifest freeze, string relative)
        {
            foreach (FreezeFile file in freeze.files)
                if (file.path == relative) return file;
            throw new IOException("Missing frozen native numeric pin: " + relative);
        }
        private static void CompareSlice(string label, byte[] actual, byte[] source,
            Slice descriptor)
        {
            Assert.AreEqual(descriptor.bytes, actual.Length, label + "/size");
            Assert.That(descriptor.offset, Is.InRange(0, source.Length - actual.Length),
                label + "/offset");
            using var sha = SHA256.Create();
            string sliceSha = BitConverter.ToString(sha.ComputeHash(source,
                descriptor.offset, descriptor.bytes)).Replace("-", "").ToLowerInvariant();
            Assert.AreEqual(descriptor.sha256, sliceSha, label + "/reference_sha");
            for (int i = 0; i < actual.Length; i++)
                if (actual[i] != source[descriptor.offset + i])
                    Assert.Fail(label + "/byte/" + i + " actual=" + actual[i] +
                        " independent=" + source[descriptor.offset + i]);
        }
        private static byte[] VectorBytes(Vector3[] values)
        {
            using var memory = new MemoryStream(values.Length * 12);
            using (var writer = new BinaryWriter(memory, System.Text.Encoding.UTF8, true))
                foreach (Vector3 v in values)
                { writer.Write(v.x); writer.Write(v.y); writer.Write(v.z); }
            return memory.ToArray();
        }
        private static byte[] IntBytes(int[] values)
        {
            using var memory = new MemoryStream(values.Length * 4);
            using (var writer = new BinaryWriter(memory, System.Text.Encoding.UTF8, true))
                foreach (int value in values) writer.Write((uint)value);
            return memory.ToArray();
        }
        private static string Hash(byte[] bytes)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "")
                .ToLowerInvariant();
        }
        private static void WriteEvidence(string output, ComparisonEvidence value)
        {
            Directory.CreateDirectory(output);
            File.WriteAllText(Path.Combine(output, "actual-comparison.json"),
                JsonUtility.ToJson(value, true));
        }

        [Serializable] private sealed class Pin
        { public string path = string.Empty, sha256 = string.Empty; public int bytes; }
        [Serializable] private sealed class Slice
        { public int bytes, offset; public string sha256 = string.Empty; }
        [Serializable] private sealed class HeadBlocks
        { public Slice loop_vertices = new Slice(); }
        [Serializable] private sealed class HeadTopology
        { public Pin payload = new Pin(); public HeadBlocks blocks = new HeadBlocks(); }
        [Serializable] private sealed class HeadCapture
        {
            public string id = string.Empty;
            public Pin binary_pin = new Pin();
            public Slice positions = new Slice();
            public Slice independent_native_expected = new Slice();
        }
        [Serializable] private sealed class HeadContract
        {
            public string schema = string.Empty;
            public int capture_count, corners_per_capture;
            public HeadTopology topology = new HeadTopology();
            public HeadCapture[] captures = Array.Empty<HeadCapture>();
        }
        [Serializable] private sealed class FreezeFile
        { public string path = string.Empty, sha256 = string.Empty; public int bytes; }
        [Serializable] private sealed class FreezeManifest
        {
            public string schema = string.Empty, selected_manifest_sha256 = string.Empty;
            public int file_count;
            public FreezeFile[] files = Array.Empty<FreezeFile>();
        }
        [Serializable] private sealed class ActualSnapshot
        { public string triangle_corner_block = string.Empty; }
        [Serializable] private sealed class ActualManifest
        {
            public bool topology_ready;
            public ActualSnapshot[] snapshots = Array.Empty<ActualSnapshot>();
        }
        [Serializable] private sealed class StageRecord
        {
            public string id = string.Empty, positionsSha256 = string.Empty;
            public string nativeNormalsSha256 = string.Empty;
            public string nativeTrianglesSha256 = string.Empty;
            public int corners, triangles;
        }
        [Serializable] private sealed class ComparisonEvidence
        {
            public string state = string.Empty;
            public StageRecord[] stages = Array.Empty<StageRecord>();
            public long readMilliseconds, firstDecodeMilliseconds, firstMeshMilliseconds;
            public long managedBytesBefore, managedBytesAfterRead;
            public long unityAllocatedBefore, unityAllocatedAfterRead;
        }
        [Serializable] private sealed class AssemblyRecord
        {
            public string name = string.Empty;
            public string[] references = Array.Empty<string>();
            public string[] compiledReferences = Array.Empty<string>();
            public string[] sourceFiles = Array.Empty<string>();
        }
        [Serializable] private sealed class AssemblyEvidence
        {
            public string state = string.Empty;
            public AssemblyRecord[] player = Array.Empty<AssemblyRecord>();
            public string[] loaded = Array.Empty<string>();
            public string[] staleLibraryFiles = Array.Empty<string>();
            public string[] readerReferences = Array.Empty<string>();
            public string[] readerCompiledReferences = Array.Empty<string>();
        }
    }
}
