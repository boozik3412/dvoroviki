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
    /// <summary>Measurements only. A passing test does not mean fidelity passed.</summary>
    public sealed class ImpulseNeutralUnityDiagnosticTests
    {
        private const string Art = "Assets/Dvoroviki/ImpulseRuntime/Art/";
        private const string ManifestSha =
            "740c5439cdc74761847188a9e9234d97fbc0b9966df017ee1d2a4a7f2f1c9df3";
        private const string ExpectedSha =
            "42f139a29e7b6960353f4e75d0f2e84252ea9e56d1b9886c6d8f3cd66925267a";
        private const float PositionLimit = 2e-7f;
        private const float UvLimit = 2e-7f;
        private const float NormalLimit = 2e-5f;

        [Test]
        public void MeasurePinnedUnityImportAll1664CornersWithoutProductionMutation()
        {
            Assert.IsTrue(Application.isBatchMode);
            string expectedFile = RepositoryFile(
                "reports/DV-M1-IMPULSE-NEUTRAL001/UNITY02/diagnostic_expected_reflected.json");
            Assert.AreEqual(ExpectedSha, HashFile(expectedFile));
            ExpectedSet expected = JsonUtility.FromJson<ExpectedSet>(File.ReadAllText(expectedFile));
            Assert.AreEqual(26, expected.meshes.Length);
            Assert.AreEqual(1664, expected.sample_count);
            GameObject raw = VerifyAndImportRaw();
            MeshRenderer[] renderers = raw.GetComponentsInChildren<MeshRenderer>(true);
            Assert.AreEqual(26, renderers.Length);
            var result = new DiagnosticResult
            {
                schema_version = 1,
                verdict = "REFLECTED_DIAGNOSTIC_COMPLETE_ONLY_NOT_FIDELITY_PASS",
                expected_sha256 = ExpectedSha,
                source_fbx_sha256 =
                    "e727fea223506682bc6ecfe3e6522467eb2a5dcda058338b4a387128ef9874eb",
                importer = ImporterEvidence(),
                nodes = new[]
                {
                    DescribeNode(raw.transform),
                    DescribeNode(UniqueTransform(raw.transform, "Head")),
                    DescribeNode(UniqueTransform(raw.transform, "HairAttachment"))
                },
                meshes = new MeshResult[expected.meshes.Length]
            };
            int seen = 0;
            for (int index = 0; index < expected.meshes.Length; index++)
            {
                ExpectedMesh row = expected.meshes[index];
                MeshRenderer renderer = UniqueRenderer(renderers, row.name);
                result.meshes[index] = MeasureMesh(row, renderer);
                seen += result.meshes[index].samples.Length;
                Debug.Log("UNITY_DIAGNOSTIC_MESH id=" + row.id + " name=" + row.name +
                    " samples=" + row.samples.Length +
                    " position_matches=" + result.meshes[index].position_sample_matches +
                    " uv_matches=" + result.meshes[index].uv_sample_matches +
                    " normal_matches=" + result.meshes[index].normal_sample_matches +
                    " joint_matches=" + result.meshes[index].joint_sample_matches);
            }
            Assert.AreEqual(1664, seen);
            result.sample_count = seen;
            string output = RepositoryFile(
                "reports/DV-M1-IMPULSE-NEUTRAL001/UNITY02/unity_diagnostic_reflected.json");
            Assert.IsFalse(File.Exists(output), "Fresh diagnostic output is required.");
            byte[] bytes = new UTF8Encoding(false).GetBytes(JsonUtility.ToJson(result, false) + "\n");
            using (var stream = new FileStream(output, FileMode.CreateNew, FileAccess.Write,
                FileShare.None))
            { stream.Write(bytes, 0, bytes.Length); stream.Flush(true); }
            Assert.Greater(new FileInfo(output).Length, 100000);
            Debug.Log("UNITY_DIAGNOSTIC_COMPLETE_ONLY samples=" + seen + " bytes=" +
                bytes.Length + " sha256=" + HashFile(output) + " output=" + output);
        }

        private static GameObject VerifyAndImportRaw()
        {
            string manifestFile = AbsoluteAsset(Art + "neutral_manifest.json");
            Assert.AreEqual(ManifestSha, HashFile(manifestFile));
            Manifest manifest = JsonUtility.FromJson<Manifest>(File.ReadAllText(manifestFile));
            Assert.AreEqual(20, manifest.files.Length);
            const string prefix =
                "art/impulse_model_v001/character_prep_v001/unity_neutral_fix01/bundle/";
            var pins = new List<ImpulseNeutralFilePin>();
            foreach (ManifestFile file in manifest.files)
            {
                Assert.IsTrue(file.path.StartsWith(prefix, StringComparison.Ordinal));
                Assert.IsFalse(file.path.Contains(".."));
                string asset = Art + file.path.Substring(prefix.Length);
                Assert.AreEqual(file.bytes, new FileInfo(AbsoluteAsset(asset)).Length);
                pins.Add(new ImpulseNeutralFilePin { AssetPath = asset, Sha256 = file.sha256 });
            }
            pins.Add(new ImpulseNeutralFilePin
            { AssetPath = Art + "neutral_manifest.json", Sha256 = ManifestSha });
            var request = new ImpulseNeutralImportRequest
            {
                FbxAssetPath = ImpulseNeutralImportPolicy.FbxPath,
                ProductionPrefabAssetPath = ImpulseNeutralProductionPrefab.PrefabPath,
                BindingAssetPath = ImpulseNeutralProductionPrefab.BindingPath,
                BodyRootPath = ".", HairRootPath = "HairAttachment",
                ViewDirection = Vector3.forward, FilePins = pins.ToArray()
            };
            return ImpulseNeutralSourceImporter.VerifyAndImportRaw(request);
        }

        private static MeshResult MeasureMesh(ExpectedMesh row, MeshRenderer renderer)
        {
            MeshFilter filter = renderer.GetComponent<MeshFilter>();
            Assert.IsNotNull(filter);
            Mesh mesh = filter.sharedMesh;
            Assert.IsNotNull(mesh);
            Vector3[] local = mesh.vertices;
            Vector3[] rawNormals = mesh.normals;
            Vector2[] uv0 = mesh.uv;
            Vector2[] uv2 = mesh.uv2;
            Matrix4x4 matrix = renderer.transform.localToWorldMatrix;
            Matrix4x4 normalMatrix = matrix.inverse.transpose;
            var world = new Vector3[local.Length];
            var worldNormals = new Vector3[local.Length];
            bool normalsComplete = rawNormals.Length == local.Length;
            bool uv0Complete = uv0.Length == local.Length;
            bool uv2Complete = uv2.Length == local.Length;
            for (int vertex = 0; vertex < local.Length; vertex++)
            {
                world[vertex] = matrix.MultiplyPoint3x4(local[vertex]);
                if (normalsComplete)
                    worldNormals[vertex] = normalMatrix.MultiplyVector(rawNormals[vertex]).normalized;
            }
            var firstSubmesh = new int[local.Length];
            var firstTriangle = new int[local.Length];
            var firstCorner = new int[local.Length];
            for (int vertex = 0; vertex < local.Length; vertex++) firstSubmesh[vertex] = -1;
            long triangles = 0;
            for (int submesh = 0; submesh < mesh.subMeshCount; submesh++)
            {
                int[] indices = mesh.GetIndices(submesh);
                triangles += indices.Length / 3;
                for (int index = 0; index < indices.Length; index++)
                {
                    int vertex = indices[index];
                    if (firstSubmesh[vertex] != -1) continue;
                    firstSubmesh[vertex] = submesh;
                    firstTriangle[vertex] = index / 3;
                    firstCorner[vertex] = index % 3;
                }
            }
            var result = new MeshResult
            {
                id = row.id, name = row.name, parent = row.source_parent,
                source_vertices = row.source_vertex_count,
                source_triangles = row.source_triangles,
                unity_vertices = local.Length, unity_triangles = triangles,
                unity_submeshes = mesh.subMeshCount,
                source_matrix_world_row_major = row.source_matrix_world_row_major,
                unity_matrix_world_row_major = MatrixCells(matrix),
                unity_normal_matrix_row_major = MatrixCells(normalMatrix),
                unity_bounds_local_center = Cells(mesh.bounds.center),
                unity_bounds_local_size = Cells(mesh.bounds.size),
                normals_complete = normalsComplete,
                uv0_complete = uv0Complete,
                uv2_complete = uv2Complete,
                samples = new SampleResult[row.samples.Length]
            };
            for (int sampleIndex = 0; sampleIndex < row.samples.Length; sampleIndex++)
            {
                ExpectedCorner source = row.samples[sampleIndex];
                var point = new Vector3(source.px, source.py, source.pz);
                var normal = new Vector3(source.nx, source.ny, source.nz);
                var tex0 = new Vector2(source.u0, source.v0);
                var tex2 = new Vector2(source.u1, source.v1);
                var measured = new SampleResult
                {
                    source_corner = source.corner,
                    source_vertex = source.source_vertex,
                    expected_source_local = new[] { source.source_lx, source.source_ly,
                        source.source_lz },
                    expected_source_local_normal = new[] { source.source_lnx,
                        source.source_lny, source.source_lnz },
                    expected_world_unity_candidate = Cells(point),
                    expected_world_normal_unity_candidate = Cells(normal),
                    expected_uv0 = Cells(tex0),
                    expected_uv2 = Cells(tex2),
                    has_uv2 = source.has_uv1,
                    nearest_position_error_m = float.MaxValue,
                    nearest_uv_error = float.MaxValue,
                    nearest_normal_error = float.MaxValue,
                    nearest_position_vertex = -1,
                    nearest_uv_vertex = -1,
                    nearest_normal_vertex = -1
                };
                for (int vertex = 0; vertex < local.Length; vertex++)
                {
                    float positionError = Difference(world[vertex], point);
                    if (positionError < measured.nearest_position_error_m)
                    {
                        measured.nearest_position_error_m = positionError;
                        measured.nearest_position_vertex = vertex;
                    }
                    float uvError = uv0Complete ? Difference(uv0[vertex], tex0) : float.MaxValue;
                    if (source.has_uv1)
                        uvError = uv2Complete ? Mathf.Max(uvError,
                            Difference(uv2[vertex], tex2)) : float.MaxValue;
                    if (uvError < measured.nearest_uv_error)
                    {
                        measured.nearest_uv_error = uvError;
                        measured.nearest_uv_vertex = vertex;
                    }
                    float normalError = normalsComplete ? Difference(worldNormals[vertex], normal)
                        : float.MaxValue;
                    if (normalError < measured.nearest_normal_error)
                    {
                        measured.nearest_normal_error = normalError;
                        measured.nearest_normal_vertex = vertex;
                    }
                    bool positionMatch = positionError <= PositionLimit;
                    bool uvMatch = uvError <= UvLimit;
                    bool normalMatch = normalError <= NormalLimit;
                    if (positionMatch) measured.position_vertex_matches++;
                    if (uvMatch) measured.uv_vertex_matches++;
                    if (normalMatch) measured.normal_vertex_matches++;
                    if (positionMatch && uvMatch) measured.position_uv_vertex_matches++;
                    if (positionMatch && normalMatch) measured.position_normal_vertex_matches++;
                    if (positionMatch && uvMatch && normalMatch) measured.joint_vertex_matches++;
                }
                int nearest = measured.nearest_position_vertex;
                if (nearest >= 0)
                {
                    measured.actual_nearest_local = Cells(local[nearest]);
                    measured.actual_nearest_world = Cells(world[nearest]);
                    measured.actual_nearest_raw_normal = normalsComplete ?
                        Cells(rawNormals[nearest]) : Array.Empty<float>();
                    measured.actual_nearest_world_normal = normalsComplete ?
                        Cells(worldNormals[nearest]) : Array.Empty<float>();
                    measured.actual_nearest_uv0 = uv0Complete ?
                        Cells(uv0[nearest]) : Array.Empty<float>();
                    measured.actual_nearest_uv2 = uv2Complete ?
                        Cells(uv2[nearest]) : Array.Empty<float>();
                    measured.first_incident_submesh = firstSubmesh[nearest];
                    measured.first_incident_triangle = firstTriangle[nearest];
                    measured.first_incident_triangle_corner = firstCorner[nearest];
                }
                if (measured.position_vertex_matches > 0) result.position_sample_matches++;
                if (measured.uv_vertex_matches > 0) result.uv_sample_matches++;
                if (measured.normal_vertex_matches > 0) result.normal_sample_matches++;
                if (measured.position_uv_vertex_matches > 0) result.position_uv_sample_matches++;
                if (measured.joint_vertex_matches > 0) result.joint_sample_matches++;
                if (measured.position_uv_vertex_matches > 1) result.ambiguous_position_uv_samples++;
                result.samples[sampleIndex] = measured;
            }
            return result;
        }

        private static string[] ImporterEvidence()
        {
            var importer = AssetImporter.GetAtPath(ImpulseNeutralImportPolicy.FbxPath) as ModelImporter;
            Assert.IsNotNull(importer);
            string meta = AbsoluteAsset(ImpulseNeutralImportPolicy.FbxPath + ".meta");
            string[] keys = { "globalScale:", "useFileUnits:", "useFileScale:",
                "bakeAxisConversion:", "swapUVChannels:", "weldVertices:",
                "normalImportMode:", "generateSecondaryUV:", "meshCompression:" };
            var values = new List<string>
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
                    { values.Add(line.Trim()); break; }
            return values.ToArray();
        }

        private static NodeResult DescribeNode(Transform node)
        {
            Matrix4x4 matrix = node.localToWorldMatrix;
            return new NodeResult
            {
                name = node.name, matrix_world_row_major = MatrixCells(matrix),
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
                    if (found != null) throw new InvalidDataException("Duplicate node: " + name);
                    found = candidate;
                }
            return found ?? throw new InvalidDataException("Missing node: " + name);
        }

        private static MeshRenderer UniqueRenderer(MeshRenderer[] renderers, string name)
        {
            MeshRenderer? found = null;
            foreach (MeshRenderer candidate in renderers)
                if (candidate.name == name)
                {
                    if (found != null) throw new InvalidDataException("Duplicate mesh: " + name);
                    found = candidate;
                }
            return found ?? throw new InvalidDataException("Missing mesh: " + name);
        }

        private static float Difference(Vector3 a, Vector3 b) => Mathf.Max(
            Mathf.Abs(a.x - b.x), Mathf.Abs(a.y - b.y), Mathf.Abs(a.z - b.z));
        private static float Difference(Vector2 a, Vector2 b) => Mathf.Max(
            Mathf.Abs(a.x - b.x), Mathf.Abs(a.y - b.y));
        private static float[] Cells(Vector3 value) => new[] { value.x, value.y, value.z };
        private static float[] Cells(Vector2 value) => new[] { value.x, value.y };
        private static float[] MatrixCells(Matrix4x4 matrix)
        {
            var cells = new float[16];
            for (int row = 0; row < 4; row++)
                for (int column = 0; column < 4; column++)
                    cells[row * 4 + column] = matrix[row, column];
            return cells;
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
        [Serializable] private sealed class ExpectedSet
        { public ExpectedMesh[] meshes = Array.Empty<ExpectedMesh>(); public int sample_count; }
        [Serializable] private sealed class ExpectedMesh
        {
            public int id, source_vertex_count, source_triangles;
            public string name = string.Empty, source_parent = string.Empty;
            public float[] source_matrix_world_row_major = Array.Empty<float>();
            public ExpectedCorner[] samples = Array.Empty<ExpectedCorner>();
        }
        [Serializable] private sealed class ExpectedCorner
        {
            public int corner, source_vertex;
            public float px, py, pz, nx, ny, nz, u0, v0, u1, v1;
            public float source_lx, source_ly, source_lz;
            public float source_lnx, source_lny, source_lnz;
            public bool has_uv1;
        }
        [Serializable] private sealed class DiagnosticResult
        {
            public int schema_version, sample_count;
            public string verdict = string.Empty, expected_sha256 = string.Empty,
                source_fbx_sha256 = string.Empty;
            public string[] importer = Array.Empty<string>();
            public NodeResult[] nodes = Array.Empty<NodeResult>();
            public MeshResult[] meshes = Array.Empty<MeshResult>();
        }
        [Serializable] private sealed class NodeResult
        {
            public string name = string.Empty;
            public float[] matrix_world_row_major = Array.Empty<float>();
            public float[] position = Array.Empty<float>(), right = Array.Empty<float>(),
                up = Array.Empty<float>(), forward = Array.Empty<float>(),
                lossy_scale = Array.Empty<float>();
            public float determinant;
        }
        [Serializable] private sealed class MeshResult
        {
            public int id, source_vertices, source_triangles, unity_vertices, unity_submeshes;
            public long unity_triangles;
            public string name = string.Empty, parent = string.Empty;
            public bool normals_complete, uv0_complete, uv2_complete;
            public int position_sample_matches, uv_sample_matches, normal_sample_matches,
                position_uv_sample_matches, joint_sample_matches,
                ambiguous_position_uv_samples;
            public float[] source_matrix_world_row_major = Array.Empty<float>(),
                unity_matrix_world_row_major = Array.Empty<float>(),
                unity_normal_matrix_row_major = Array.Empty<float>(),
                unity_bounds_local_center = Array.Empty<float>(),
                unity_bounds_local_size = Array.Empty<float>();
            public SampleResult[] samples = Array.Empty<SampleResult>();
        }
        [Serializable] private sealed class SampleResult
        {
            public int source_corner, source_vertex, nearest_position_vertex,
                nearest_uv_vertex, nearest_normal_vertex;
            public float nearest_position_error_m, nearest_uv_error, nearest_normal_error;
            public int position_vertex_matches, uv_vertex_matches, normal_vertex_matches,
                position_uv_vertex_matches, position_normal_vertex_matches,
                joint_vertex_matches, first_incident_submesh,
                first_incident_triangle, first_incident_triangle_corner;
            public bool has_uv2;
            public float[] expected_source_local = Array.Empty<float>(),
                expected_source_local_normal = Array.Empty<float>(),
                expected_world_unity_candidate = Array.Empty<float>(),
                expected_world_normal_unity_candidate = Array.Empty<float>(),
                expected_uv0 = Array.Empty<float>(), expected_uv2 = Array.Empty<float>(),
                actual_nearest_local = Array.Empty<float>(),
                actual_nearest_world = Array.Empty<float>(),
                actual_nearest_raw_normal = Array.Empty<float>(),
                actual_nearest_world_normal = Array.Empty<float>(),
                actual_nearest_uv0 = Array.Empty<float>(),
                actual_nearest_uv2 = Array.Empty<float>();
        }
    }
}
