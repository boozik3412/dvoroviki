#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Dvoroviki.ImpulseRuntime.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Dvoroviki.ImpulseRuntime.Tests.Editor
{
    /// <summary>Complete read-only Unity importer buffers, never a fidelity verdict.</summary>
    public sealed class ImpulseNeutralFullSnapshotTests
    {
        private const string FbxPath = ImpulseNeutralImportPolicy.FbxPath;
        private const string FbxSha =
            "e727fea223506682bc6ecfe3e6522467eb2a5dcda058338b4a387128ef9874eb";
        private const string ManifestSha =
            "740c5439cdc74761847188a9e9234d97fbc0b9966df017ee1d2a4a7f2f1c9df3";
        private const string OutputRelative =
            "builds/DV-M1-IMPULSE-NEUTRAL001/UNITY03/snapshot";
        private const string Art = "Assets/Dvoroviki/ImpulseRuntime/Art/";

        [Test]
        public void CaptureAll26ImportedMeshesAndReadBackEveryBuffer()
        {
            Assert.IsTrue(Application.isBatchMode);
            Assert.IsTrue(BitConverter.IsLittleEndian,
                "The frozen snapshot contract is little-endian.");
            string output = RepositoryFile(OutputRelative);
            Assert.IsFalse(Directory.Exists(output) || File.Exists(output),
                "Fresh own snapshot directory required.");
            VerifyRawPins();
            Directory.CreateDirectory(output);
            AssetDatabase.ImportAsset(FbxPath, ImportAssetOptions.ForceSynchronousImport);
            GameObject raw = AssetDatabase.LoadAssetAtPath<GameObject>(FbxPath);
            Assert.IsNotNull(raw);
            Assert.AreEqual(FbxSha, HashFile(AbsoluteAsset(FbxPath)));
            MeshRenderer[] renderers = raw.GetComponentsInChildren<MeshRenderer>(true);
            Assert.AreEqual(26, renderers.Length);
            var snapshot = new Snapshot
            {
                schema_version = 1,
                state = "COMPLETE_ACTUAL_BUFFERS_NOT_FIDELITY_PASS",
                unity_version = Application.unityVersion,
                source_fbx_sha256 = FbxSha,
                source_manifest_sha256 = ManifestSha,
                model_importer = ImporterEvidence(),
                nodes = new[]
                {
                    DescribeNode(raw.transform),
                    DescribeNode(UniqueTransform(raw.transform, "Head")),
                    DescribeNode(UniqueTransform(raw.transform, "HairAttachment"))
                },
                meshes = new MeshRecord[26]
            };
            TextAsset meshManifest = AssetDatabase.LoadAssetAtPath<TextAsset>(
                Art + "mesh_manifest.json");
            Assert.IsNotNull(meshManifest);
            MeshManifest source = JsonUtility.FromJson<MeshManifest>(meshManifest.text);
            Assert.AreEqual(26, source.meshes.Length);
            for (int index = 0; index < source.meshes.Length; index++)
            {
                MeshRow row = source.meshes[index];
                Assert.AreEqual(index, row.id);
                MeshRenderer renderer = UniqueRenderer(renderers, row.name);
                snapshot.meshes[index] = CaptureMesh(renderer, row, output);
                snapshot.actual_vertices += snapshot.meshes[index].vertex_count;
                snapshot.actual_triangles += snapshot.meshes[index].triangle_count;
                Debug.Log("UNITY03_SNAPSHOT_MESH id=" + index + " vertices=" +
                    snapshot.meshes[index].vertex_count + " triangles=" +
                    snapshot.meshes[index].triangle_count + " buffers=" +
                    snapshot.meshes[index].buffers.Length);
            }
            Assert.AreEqual(26, snapshot.meshes.Length);
            snapshot.buffer_count = 0;
            foreach (MeshRecord mesh in snapshot.meshes)
                snapshot.buffer_count += mesh.buffers.Length;
            string manifestPath = Path.Combine(output, "snapshot_manifest.json");
            byte[] manifestBytes = new UTF8Encoding(false).GetBytes(
                JsonUtility.ToJson(snapshot, true) + "\n");
            WriteFreshVerified(manifestPath, manifestBytes);
            Debug.Log("UNITY03_FULL_SNAPSHOT_COMPLETE meshes=26 buffers=" +
                snapshot.buffer_count + " vertices=" + snapshot.actual_vertices +
                " triangles=" + snapshot.actual_triangles + " manifest_sha256=" +
                HashFile(manifestPath) + " output=" + manifestPath);
        }

        private static MeshRecord CaptureMesh(MeshRenderer renderer, MeshRow source,
            string output)
        {
            MeshFilter filter = renderer.GetComponent<MeshFilter>();
            Assert.IsNotNull(filter);
            Mesh? mesh = filter.sharedMesh;
            Assert.IsNotNull(mesh);
            Vector3[] vertices = mesh.vertices;
            Vector3[] normals = mesh.normals;
            Vector2[] uv0 = mesh.uv;
            Vector2[] uv2 = mesh.uv2;
            Assert.AreEqual(vertices.Length, normals.Length);
            Assert.AreEqual(vertices.Length, uv0.Length);
            if (source.id == 0) Assert.AreEqual(vertices.Length, uv2.Length);
            Matrix4x4 model = renderer.transform.localToWorldMatrix;
            Matrix4x4 normalMatrix = model.inverse.transpose;
            var world = new Vector3[vertices.Length];
            var worldNormals = new Vector3[vertices.Length];
            for (int vertex = 0; vertex < vertices.Length; vertex++)
            {
                world[vertex] = model.MultiplyPoint3x4(vertices[vertex]);
                worldNormals[vertex] = normalMatrix.MultiplyVector(normals[vertex]).normalized;
            }
            string prefix = "mesh-" + source.id.ToString("D2") + "-";
            var buffers = new List<BufferRecord>();
            buffers.Add(WriteVectors(output, prefix + "vertices-local.f32", vertices, 3));
            buffers.Add(WriteVectors(output, prefix + "normals-local.f32", normals, 3));
            buffers.Add(WriteVectors(output, prefix + "uv0.f32", uv0, 2));
            buffers.Add(WriteVectors(output, prefix + "uv2.f32", uv2, 2));
            buffers.Add(WriteVectors(output, prefix + "vertices-world.f32", world, 3));
            buffers.Add(WriteVectors(output, prefix + "normals-world.f32", worldNormals, 3));
            var submeshes = new SubmeshRecord[mesh.subMeshCount];
            Material[] importedMaterials = renderer.sharedMaterials;
            long triangles = 0;
            for (int submesh = 0; submesh < mesh.subMeshCount; submesh++)
            {
                int[] indices = mesh.GetIndices(submesh);
                Assert.AreEqual(MeshTopology.Triangles, mesh.GetTopology(submesh));
                Assert.AreEqual(0, indices.Length % 3);
                Material? material = submesh < importedMaterials.Length ?
                    importedMaterials[submesh] : null;
                string materialPath = material == null ? string.Empty :
                    AssetDatabase.GetAssetPath(material);
                BufferRecord indexBuffer = WriteIndices(output,
                    prefix + "submesh-" + submesh.ToString("D2") + "-indices.i32", indices);
                buffers.Add(indexBuffer);
                submeshes[submesh] = new SubmeshRecord
                {
                    index = submesh,
                    topology = "Triangles",
                    index_count = indices.Length,
                    triangle_count = indices.Length / 3,
                    material_name = material == null ? "<missing>" : material.name,
                    material_asset_path = materialPath,
                    material_asset_guid = materialPath.Length == 0 ? string.Empty :
                        AssetDatabase.AssetPathToGUID(materialPath),
                    index_buffer = indexBuffer.file
                };
                triangles += indices.Length / 3;
            }
            Assert.AreEqual(source.triangles, triangles);
            return new MeshRecord
            {
                id = source.id, name = source.name, source_parent = source.parent,
                actual_transform_path = PathFromRoot(renderer.transform),
                vertex_count = vertices.Length, triangle_count = triangles,
                submesh_count = mesh.subMeshCount,
                local_to_world_row_major = MatrixCells(model),
                world_normal_matrix_row_major = MatrixCells(normalMatrix),
                lossy_scale = Cells(renderer.transform.lossyScale),
                determinant = model.determinant,
                bounds_local_center = Cells(mesh.bounds.center),
                bounds_local_size = Cells(mesh.bounds.size),
                submeshes = submeshes, buffers = buffers.ToArray()
            };
        }

        private static BufferRecord WriteVectors(string directory, string name,
            Vector3[] values, int width)
        {
            Assert.AreEqual(3, width);
            return WriteFloatBuffer(directory, name, values.Length, width, writer =>
            {
                foreach (Vector3 value in values)
                { writer.Write(value.x); writer.Write(value.y); writer.Write(value.z); }
            });
        }
        private static BufferRecord WriteVectors(string directory, string name,
            Vector2[] values, int width)
        {
            Assert.AreEqual(2, width);
            return WriteFloatBuffer(directory, name, values.Length, width, writer =>
            {
                foreach (Vector2 value in values)
                { writer.Write(value.x); writer.Write(value.y); }
            });
        }
        private static BufferRecord WriteFloatBuffer(string directory, string name,
            int rows, int width, Action<BinaryWriter> write)
        {
            byte[] serialized;
            using (var memory = new MemoryStream(checked(rows * width * 4)))
            {
                using (var writer = new BinaryWriter(memory, Encoding.UTF8, true)) write(writer);
                serialized = memory.ToArray();
            }
            Assert.AreEqual((long)rows * width * 4, serialized.Length);
            string path = Path.Combine(directory, name);
            WriteFreshVerified(path, serialized);
            return new BufferRecord
            {
                file = name, dtype = "float32", endian = "little", rows = rows,
                components = width, stride_bytes = width * 4, bytes = serialized.Length,
                sha256 = HashFile(path), exact_byte_readback = true
            };
        }
        private static BufferRecord WriteIndices(string directory, string name,
            int[] values)
        {
            byte[] serialized;
            using (var memory = new MemoryStream(checked(values.Length * 4)))
            {
                using (var writer = new BinaryWriter(memory, Encoding.UTF8, true))
                    foreach (int value in values) writer.Write(value);
                serialized = memory.ToArray();
            }
            string path = Path.Combine(directory, name);
            WriteFreshVerified(path, serialized);
            return new BufferRecord
            {
                file = name, dtype = "int32", endian = "little", rows = values.Length,
                components = 1, stride_bytes = 4, bytes = serialized.Length,
                sha256 = HashFile(path), exact_byte_readback = true
            };
        }

        private static void WriteFreshVerified(string path, byte[] expected)
        {
            if (File.Exists(path)) throw new IOException("Fresh snapshot buffer required: " + path);
            using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write,
                FileShare.None))
            { stream.Write(expected, 0, expected.Length); stream.Flush(true); }
            byte[] actual = File.ReadAllBytes(path);
            if (actual.Length != expected.Length)
                throw new IOException("Snapshot byte readback length differs: " + path);
            for (int index = 0; index < expected.Length; index++)
                if (actual[index] != expected[index])
                    throw new IOException("Snapshot byte readback differs: " + path);
        }

        private static void VerifyRawPins()
        {
            string manifestFile = AbsoluteAsset(Art + "neutral_manifest.json");
            Assert.AreEqual(ManifestSha, HashFile(manifestFile));
            Manifest manifest = JsonUtility.FromJson<Manifest>(File.ReadAllText(manifestFile));
            Assert.AreEqual(20, manifest.files.Length);
            const string prefix =
                "art/impulse_model_v001/character_prep_v001/unity_neutral_fix01/bundle/";
            foreach (ManifestFile file in manifest.files)
            {
                Assert.IsTrue(file.path.StartsWith(prefix, StringComparison.Ordinal));
                Assert.IsFalse(file.path.Contains("..") || file.path.Contains("\\"));
                string assetPath = Art + file.path.Substring(prefix.Length);
                string absolute = AbsoluteAsset(assetPath);
                Assert.AreEqual(file.bytes, new FileInfo(absolute).Length);
                Assert.AreEqual(file.sha256, HashFile(absolute));
            }
        }

        private static string[] ImporterEvidence()
        {
            var importer = AssetImporter.GetAtPath(FbxPath) as ModelImporter;
            Assert.IsNotNull(importer);
            string meta = AbsoluteAsset(FbxPath + ".meta");
            string[] keys = { "globalScale:", "useFileUnits:", "useFileScale:",
                "bakeAxisConversion:", "swapUVChannels:", "weldVertices:",
                "normalImportMode:", "generateSecondaryUV:", "meshCompression:" };
            var result = new List<string>
            {
                "importNormals=" + importer!.importNormals,
                "meshCompression=" + importer.meshCompression,
                "generateSecondaryUV=" + importer.generateSecondaryUV,
                "isReadable=" + importer.isReadable,
                "meta_sha256=" + HashFile(meta)
            };
            foreach (string line in File.ReadAllLines(meta))
                foreach (string key in keys)
                    if (line.TrimStart().StartsWith(key, StringComparison.Ordinal))
                    { result.Add(line.Trim()); break; }
            return result.ToArray();
        }

        private static NodeRecord DescribeNode(Transform node)
        {
            Matrix4x4 matrix = node.localToWorldMatrix;
            return new NodeRecord
            {
                name = node.name, path = PathFromRoot(node),
                matrix_world_row_major = MatrixCells(matrix),
                position = Cells(node.position), right = Cells(node.right),
                up = Cells(node.up), forward = Cells(node.forward),
                lossy_scale = Cells(node.lossyScale), determinant = matrix.determinant
            };
        }
        private static Transform UniqueTransform(Transform root, string name)
        {
            Transform? found = null;
            foreach (Transform candidate in root.GetComponentsInChildren<Transform>(true))
                if (candidate.name == name)
                {
                    if (found != null) throw new InvalidDataException("Duplicate imported node: " + name);
                    found = candidate;
                }
            return found ?? throw new InvalidDataException("Missing imported node: " + name);
        }
        private static MeshRenderer UniqueRenderer(MeshRenderer[] renderers, string name)
        {
            MeshRenderer? found = null;
            foreach (MeshRenderer candidate in renderers)
                if (candidate.name == name)
                {
                    if (found != null) throw new InvalidDataException("Duplicate imported mesh: " + name);
                    found = candidate;
                }
            return found ?? throw new InvalidDataException("Missing imported mesh: " + name);
        }
        private static string PathFromRoot(Transform node)
        {
            var names = new Stack<string>();
            for (Transform? cursor = node; cursor != null; cursor = cursor.parent)
                names.Push(cursor.name);
            return string.Join("/", names.ToArray());
        }
        private static float[] Cells(Vector3 value) => new[] { value.x, value.y, value.z };
        private static float[] MatrixCells(Matrix4x4 value)
        {
            var result = new float[16];
            for (int row = 0; row < 4; row++)
                for (int column = 0; column < 4; column++)
                    result[row * 4 + column] = value[row, column];
            return result;
        }
        private static string AbsoluteAsset(string path) => Path.GetFullPath(Path.Combine(
            Application.dataPath, path.Substring("Assets/".Length)));
        private static string RepositoryFile(string relative) => Path.GetFullPath(Path.Combine(
            Application.dataPath, "..", "..", relative.Replace('/', Path.DirectorySeparatorChar)));
        private static string HashFile(string path)
        {
            using (var stream = File.OpenRead(path))
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "")
                    .ToLowerInvariant();
        }

        [Serializable] private sealed class Manifest
        { public ManifestFile[] files = Array.Empty<ManifestFile>(); }
        [Serializable] private sealed class ManifestFile
        { public string path = string.Empty, sha256 = string.Empty; public long bytes; }
        [Serializable] private sealed class MeshManifest
        { public MeshRow[] meshes = Array.Empty<MeshRow>(); }
        [Serializable] private sealed class MeshRow
        { public int id, triangles; public string name = string.Empty, parent = string.Empty; }
        [Serializable] private sealed class Snapshot
        {
            public int schema_version, buffer_count;
            public string state = string.Empty, unity_version = string.Empty,
                source_fbx_sha256 = string.Empty, source_manifest_sha256 = string.Empty;
            public long actual_vertices, actual_triangles;
            public string[] model_importer = Array.Empty<string>();
            public NodeRecord[] nodes = Array.Empty<NodeRecord>();
            public MeshRecord[] meshes = Array.Empty<MeshRecord>();
        }
        [Serializable] private sealed class NodeRecord
        {
            public string name = string.Empty, path = string.Empty;
            public float[] matrix_world_row_major = Array.Empty<float>(),
                position = Array.Empty<float>(), right = Array.Empty<float>(),
                up = Array.Empty<float>(), forward = Array.Empty<float>(),
                lossy_scale = Array.Empty<float>();
            public float determinant;
        }
        [Serializable] private sealed class MeshRecord
        {
            public int id, vertex_count, submesh_count;
            public long triangle_count;
            public string name = string.Empty, source_parent = string.Empty,
                actual_transform_path = string.Empty;
            public float[] local_to_world_row_major = Array.Empty<float>(),
                world_normal_matrix_row_major = Array.Empty<float>(),
                lossy_scale = Array.Empty<float>(),
                bounds_local_center = Array.Empty<float>(),
                bounds_local_size = Array.Empty<float>();
            public float determinant;
            public SubmeshRecord[] submeshes = Array.Empty<SubmeshRecord>();
            public BufferRecord[] buffers = Array.Empty<BufferRecord>();
        }
        [Serializable] private sealed class SubmeshRecord
        {
            public int index, index_count, triangle_count;
            public string topology = string.Empty, material_name = string.Empty,
                material_asset_path = string.Empty, material_asset_guid = string.Empty,
                index_buffer = string.Empty;
        }
        [Serializable] private sealed class BufferRecord
        {
            public string file = string.Empty, dtype = string.Empty,
                endian = string.Empty, sha256 = string.Empty;
            public int rows, components, stride_bytes, bytes;
            public bool exact_byte_readback;
        }
    }
}
