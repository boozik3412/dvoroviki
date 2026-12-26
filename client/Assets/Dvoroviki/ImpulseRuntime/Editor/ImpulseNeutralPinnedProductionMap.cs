#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;

namespace Dvoroviki.ImpulseRuntime.Editor
{
    /// <summary>Only pinned full-corner data may change production vertex channels.</summary>
    public static class ImpulseNeutralPinnedProductionMap
    {
        private const string Snapshot =
            "builds/DV-M1-IMPULSE-NEUTRAL001/UNITY03/snapshot/snapshot_manifest.json";
        private const string SnapshotSha =
            "67d547c17d43793c8cc302388443950de4da5ed11c3cd7a1a1bc0b5384183de2";
        private const string Map =
            "reports/DV-M1-IMPULSE-NEUTRAL001/UNITY03/production_map_manifest.json";
        private const string MapSha =
            "ae2c03a00088a63ee21d07e39520a6e32810d47c9b5dde1b3aff48b0c6f7bf74";
        private const string MapDirectory =
            "reports/DV-M1-IMPULSE-NEUTRAL001/UNITY03/production_map";
        private const string OfflineGate =
            "reports/DV-M1-IMPULSE-NEUTRAL001/UNITY03/offline_gate.json";
        private const string OfflineGateSha =
            "6645b09bd8c947f76165027fc804b752b2abde359c478cc19f6504745542d854";

        public static IReadOnlyDictionary<string, Mesh> BuildVerified(GameObject raw)
        {
            if (raw == null || !BitConverter.IsLittleEndian)
                throw new ArgumentException("Pinned map requires a model and little endian.");
            string snapshotFile = RepositoryFile(Snapshot);
            string mapFile = RepositoryFile(Map);
            if (HashFile(snapshotFile) != SnapshotSha || HashFile(mapFile) != MapSha ||
                HashFile(RepositoryFile(OfflineGate)) != OfflineGateSha)
                throw new IOException("Frozen stock snapshot or offline map changed.");
            SnapshotRecord stock = JsonUtility.FromJson<SnapshotRecord>(File.ReadAllText(snapshotFile));
            MapRecord map = JsonUtility.FromJson<MapRecord>(File.ReadAllText(mapFile));
            if (stock == null || stock.meshes.Length != 26 || map == null ||
                map.meshes.Length != 26 || map.buffer_count != 108 ||
                map.snapshot_manifest_sha256 != SnapshotSha || map.state !=
                "PASS_OFFLINE_FULL_CORNER_PRODUCTION_MAP_NOT_UNITY_RUNTIME")
                throw new InvalidDataException("Full offline map gate is incomplete.");
            MeshRenderer[] renderers = raw.GetComponentsInChildren<MeshRenderer>(true);
            if (renderers.Length != 26) throw new InvalidDataException("Imported mesh count differs.");
            var prepared = new Dictionary<string, Mesh>(StringComparer.Ordinal);
            try
            {
                for (int id = 0; id < 26; id++)
                {
                    SnapshotMesh old = stock.meshes[id];
                    MapMesh recipe = map.meshes[id];
                    if (old.id != id || recipe.id != id || old.name != recipe.name)
                        throw new InvalidDataException("Snapshot/map mesh identity differs.");
                    MeshRenderer renderer = UniqueRenderer(renderers, old.name);
                    Mesh? source = renderer.GetComponent<MeshFilter>()?.sharedMesh;
                    if (source == null) throw new InvalidDataException("Raw mesh missing.");
                    VerifyStock(renderer, source, old);
                    Mesh adapted = BuildMesh(source, old, recipe);
                    prepared.Add(old.name, adapted);
                    Debug.Log("UNITY03_ADAPTED_MESH id=" + id + " old_vertices=" +
                        source.vertexCount + " new_vertices=" + adapted.vertexCount);
                }
                return prepared;
            }
            catch
            {
                foreach (Mesh mesh in prepared.Values) UnityEngine.Object.DestroyImmediate(mesh);
                throw;
            }
        }

        public static void VerifyPersisted(GameObject raw, GameObject production)
        {
            if (production == null) throw new ArgumentNullException(nameof(production));
            IReadOnlyDictionary<string, Mesh> reconstructed = BuildVerified(raw);
            try
            {
                MeshRenderer[] produced = production.GetComponentsInChildren<MeshRenderer>(true);
                MeshRenderer[] original = raw.GetComponentsInChildren<MeshRenderer>(true);
                if (produced.Length != 26 || original.Length != 26)
                    throw new InvalidDataException("Saved production mesh count differs.");
                foreach (MeshRenderer renderer in produced)
                {
                    if (!reconstructed.TryGetValue(renderer.name, out Mesh expected))
                        throw new InvalidDataException("Saved production renderer identity differs.");
                    Mesh? actual = renderer.GetComponent<MeshFilter>()?.sharedMesh;
                    if (actual == null || actual.vertexCount != expected.vertexCount ||
                        actual.subMeshCount != expected.subMeshCount)
                        throw new InvalidDataException("Saved production mesh cardinality differs.");
                    CheckEqual(actual.vertices, expected.vertices, renderer.name + " vertices");
                    CheckEqual(actual.normals, expected.normals, renderer.name + " normals");
                    CheckEqual(actual.uv, expected.uv, renderer.name + " UV0");
                    CheckEqual(actual.uv2, expected.uv2, renderer.name + " UV2");
                    for (int submesh = 0; submesh < actual.subMeshCount; submesh++)
                        CheckEqual(actual.GetIndices(submesh), expected.GetIndices(submesh),
                            renderer.name + " submesh " + submesh);
                    MeshRenderer rawRenderer = UniqueRenderer(original, renderer.name);
                    Matrix4x4 sourceMatrix = rawRenderer.transform.localToWorldMatrix;
                    Matrix4x4 savedMatrix = renderer.transform.localToWorldMatrix;
                    Vector3[] vertices = actual.vertices;
                    float maximumWorldPosition = 0f;
                    foreach (Vector3 point in vertices)
                    {
                        Vector3 sourceWorld = sourceMatrix.MultiplyPoint3x4(point);
                        Vector3 savedWorld = savedMatrix.MultiplyPoint3x4(point);
                        maximumWorldPosition = Mathf.Max(maximumWorldPosition,
                            Mathf.Abs(sourceWorld.x - savedWorld.x),
                            Mathf.Abs(sourceWorld.y - savedWorld.y),
                            Mathf.Abs(sourceWorld.z - savedWorld.z));
                    }
                    if (maximumWorldPosition > 2e-7f)
                        throw new InvalidDataException("Saved mesh placement exceeds 2e-7m.");
                }
            }
            finally
            {
                foreach (Mesh mesh in reconstructed.Values)
                    UnityEngine.Object.DestroyImmediate(mesh);
            }
        }

        private static void CheckEqual<T>(T[] actual, T[] expected, string label)
            where T : IEquatable<T>
        {
            if (actual.Length != expected.Length)
                throw new InvalidDataException("Saved " + label + " count differs.");
            for (int index = 0; index < actual.Length; index++)
                if (!actual[index].Equals(expected[index]))
                    throw new InvalidDataException("Saved " + label + " value differs at " + index);
        }

        private static void VerifyStock(MeshRenderer renderer, Mesh mesh, SnapshotMesh old)
        {
            Vector3[] vertices = mesh.vertices;
            Vector3[] normals = mesh.normals;
            Vector2[] uv0 = mesh.uv;
            Vector2[] uv2 = mesh.uv2;
            Matrix4x4 model = renderer.transform.localToWorldMatrix;
            Matrix4x4 normalMatrix = model.inverse.transpose;
            if (vertices.Length != old.vertex_count || mesh.subMeshCount != old.submesh_count ||
                normals.Length != vertices.Length || uv0.Length != vertices.Length)
                throw new InvalidDataException("Raw snapshot channel cardinality differs.");
            var world = new Vector3[vertices.Length];
            var worldNormals = new Vector3[vertices.Length];
            for (int index = 0; index < vertices.Length; index++)
            {
                world[index] = model.MultiplyPoint3x4(vertices[index]);
                worldNormals[index] = normalMatrix.MultiplyVector(normals[index]).normalized;
            }
            var pins = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (BufferPin pin in old.buffers) pins.Add(pin.file, pin.sha256);
            string prefix = "mesh-" + old.id.ToString("D2") + "-";
            Check(pins, prefix + "vertices-local.f32", Encode(vertices));
            Check(pins, prefix + "normals-local.f32", Encode(normals));
            Check(pins, prefix + "uv0.f32", Encode(uv0));
            Check(pins, prefix + "uv2.f32", Encode(uv2));
            Check(pins, prefix + "vertices-world.f32", Encode(world));
            Check(pins, prefix + "normals-world.f32", Encode(worldNormals));
            long triangles = 0;
            Material[] materialSlots = renderer.sharedMaterials;
            if (materialSlots.Length < mesh.subMeshCount)
                throw new InvalidDataException("Stock material slot count differs.");
            for (int submesh = 0; submesh < mesh.subMeshCount; submesh++)
            {
                int[] indices = mesh.GetIndices(submesh);
                Check(pins, prefix + "submesh-" + submesh.ToString("D2") +
                    "-indices.i32", Encode(indices));
                triangles += indices.Length / 3;
                if (materialSlots[submesh] == null ||
                    materialSlots[submesh].name != old.submeshes[submesh].material_name)
                    throw new InvalidDataException("Stock material identity differs.");
            }
            if (triangles != old.triangle_count)
                throw new InvalidDataException("Stock triangle count differs.");
        }

        private static Mesh BuildMesh(Mesh raw, SnapshotMesh stock, MapMesh map)
        {
            if (map.original_vertex_count != raw.vertexCount ||
                map.triangle_corner_count != stock.triangle_count * 3 ||
                map.actual_to_source_material_slots.Length != raw.subMeshCount)
                throw new InvalidDataException("Map mesh cardinality differs.");
            string prefix = "mesh-" + map.id.ToString("D2") + "-";
            int[] origin = ReadInts(map, prefix + "origin.i32", map.adapted_vertex_count);
            Vector2[] uv0 = ReadVector2(map, prefix + "uv0.f32", origin.Length);
            Vector3[] normal = ReadVector3(map, prefix + "normal-local.f32", origin.Length);
            Vector2[] uv2 = map.id == 0 ? ReadVector2(map, prefix + "uv2.f32",
                origin.Length) : Array.Empty<Vector2>();
            Vector3[] source = raw.vertices;
            Vector4[] sourceTangent = raw.tangents;
            Color[] sourceColor = raw.colors;
            var vertices = new Vector3[origin.Length];
            var tangent = sourceTangent.Length == source.Length ?
                new Vector4[origin.Length] : Array.Empty<Vector4>();
            var colors = sourceColor.Length == source.Length ?
                new Color[origin.Length] : Array.Empty<Color>();
            for (int index = 0; index < origin.Length; index++)
            {
                if (origin[index] < 0 || origin[index] >= source.Length)
                    throw new InvalidDataException("Map origin vertex out of range.");
                vertices[index] = source[origin[index]];
                if (tangent.Length != 0) tangent[index] = sourceTangent[origin[index]];
                if (colors.Length != 0) colors[index] = sourceColor[origin[index]];
            }
            var result = new Mesh { name = map.name + "_PinnedProduction",
                indexFormat = IndexFormat.UInt32 };
            try
            {
                result.vertices = vertices;
                result.normals = normal;
                result.uv = uv0;
                if (uv2.Length != 0) result.uv2 = uv2;
                if (tangent.Length != 0) result.tangents = tangent;
                if (colors.Length != 0) result.colors = colors;
                result.subMeshCount = raw.subMeshCount;
                for (int submesh = 0; submesh < raw.subMeshCount; submesh++)
                {
                    int[] oldIndices = raw.GetIndices(submesh);
                    int[] indices = ReadInts(map, prefix + "submesh-" +
                        submesh.ToString("D2") + "-indices.i32", oldIndices.Length);
                    for (int corner = 0; corner < indices.Length; corner++)
                        if (indices[corner] < 0 || indices[corner] >= origin.Length ||
                            origin[indices[corner]] != oldIndices[corner])
                            throw new InvalidDataException("Production map changed triangle topology.");
                    result.SetTriangles(indices, submesh, false);
                    int[] readIndices = result.GetIndices(submesh);
                    if (readIndices.Length != indices.Length)
                        throw new InvalidDataException("Production index count readback differs.");
                    for (int corner = 0; corner < indices.Length; corner++)
                        if (readIndices[corner] != indices[corner])
                            throw new InvalidDataException("Production winding readback differs.");
                }
                result.bounds = raw.bounds;
                Vector3[] readNormal = result.normals;
                Vector2[] readUv0 = result.uv;
                Vector2[] readUv2 = uv2.Length != 0 ? result.uv2 : Array.Empty<Vector2>();
                for (int vertex = 0; vertex < origin.Length; vertex++)
                    if (readNormal[vertex] != normal[vertex] ||
                        readUv0[vertex] != uv0[vertex] ||
                        (uv2.Length != 0 && readUv2[vertex] != uv2[vertex]))
                        throw new InvalidDataException("Production channel readback differs.");
                return result;
            }
            catch { UnityEngine.Object.DestroyImmediate(result); throw; }
        }

        private static int[] ReadInts(MapMesh map, string name, int count)
        {
            byte[] bytes = ReadPinned(map, name, "int32", count, 1);
            var result = new int[count];
            Buffer.BlockCopy(bytes, 0, result, 0, bytes.Length);
            return result;
        }
        private static Vector2[] ReadVector2(MapMesh map, string name, int count)
        {
            byte[] bytes = ReadPinned(map, name, "float32", count, 2);
            var result = new Vector2[count];
            for (int index = 0; index < count; index++)
                result[index] = new Vector2(BitConverter.ToSingle(bytes, index * 8),
                    BitConverter.ToSingle(bytes, index * 8 + 4));
            return result;
        }
        private static Vector3[] ReadVector3(MapMesh map, string name, int count)
        {
            byte[] bytes = ReadPinned(map, name, "float32", count, 3);
            var result = new Vector3[count];
            for (int index = 0; index < count; index++)
                result[index] = new Vector3(BitConverter.ToSingle(bytes, index * 12),
                    BitConverter.ToSingle(bytes, index * 12 + 4),
                    BitConverter.ToSingle(bytes, index * 12 + 8));
            return result;
        }
        private static byte[] ReadPinned(MapMesh map, string name, string dtype,
            int rows, int components)
        {
            BufferPin? pin = null;
            foreach (BufferPin candidate in map.files)
                if (candidate.file == name)
                {
                    if (pin != null) throw new InvalidDataException("Duplicate production map pin.");
                    pin = candidate;
                }
            if (pin == null || pin.dtype != dtype || pin.endian != "little" ||
                pin.rows != rows || pin.components != components ||
                pin.stride_bytes != components * 4 || !pin.exact_byte_readback ||
                pin.bytes != checked(rows * components * 4))
                throw new InvalidDataException("Production map metadata differs: " + name);
            string directory = RepositoryFile(MapDirectory);
            string path = Path.GetFullPath(Path.Combine(directory, name));
            if (!path.StartsWith(directory + Path.DirectorySeparatorChar,
                    StringComparison.OrdinalIgnoreCase) ||
                (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0 ||
                HashFile(path) != pin.sha256)
                throw new IOException("Production map buffer changed: " + name);
            byte[] bytes = File.ReadAllBytes(path);
            if (bytes.Length != pin.bytes) throw new IOException("Map byte count differs.");
            return bytes;
        }

        private static void Check(Dictionary<string, string> pins, string name, byte[] bytes)
        {
            if (!pins.TryGetValue(name, out string digest) || Hash(bytes) != digest)
                throw new InvalidDataException("Stock buffer differs from snapshot: " + name);
        }
        private static byte[] Encode(Vector3[] values)
        {
            using (var stream = new MemoryStream(values.Length * 12))
            {
                using (var writer = new BinaryWriter(stream, Encoding.UTF8, true))
                    foreach (Vector3 value in values)
                    { writer.Write(value.x); writer.Write(value.y); writer.Write(value.z); }
                return stream.ToArray();
            }
        }
        private static byte[] Encode(Vector2[] values)
        {
            using (var stream = new MemoryStream(values.Length * 8))
            {
                using (var writer = new BinaryWriter(stream, Encoding.UTF8, true))
                    foreach (Vector2 value in values)
                    { writer.Write(value.x); writer.Write(value.y); }
                return stream.ToArray();
            }
        }
        private static byte[] Encode(int[] values)
        {
            using (var stream = new MemoryStream(values.Length * 4))
            {
                using (var writer = new BinaryWriter(stream, Encoding.UTF8, true))
                    foreach (int value in values) writer.Write(value);
                return stream.ToArray();
            }
        }
        private static string Hash(byte[] bytes)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "")
                    .ToLowerInvariant();
        }
        private static string HashFile(string path)
        {
            using (var sha = SHA256.Create())
            using (var file = File.OpenRead(path))
                return BitConverter.ToString(sha.ComputeHash(file)).Replace("-", "")
                    .ToLowerInvariant();
        }
        private static string RepositoryFile(string relative) => Path.GetFullPath(Path.Combine(
            Application.dataPath, "..", "..", relative.Replace('/', Path.DirectorySeparatorChar)));
        private static MeshRenderer UniqueRenderer(MeshRenderer[] renderers, string name)
        {
            MeshRenderer? found = null;
            foreach (MeshRenderer renderer in renderers)
                if (renderer.name == name)
                {
                    if (found != null) throw new InvalidDataException("Duplicate imported mesh.");
                    found = renderer;
                }
            return found ?? throw new InvalidDataException("Missing imported mesh: " + name);
        }

        [Serializable] private sealed class SnapshotRecord
        { public SnapshotMesh[] meshes = Array.Empty<SnapshotMesh>(); }
        [Serializable] private sealed class SnapshotMesh
        {
            public int id, vertex_count, submesh_count;
            public long triangle_count;
            public string name = string.Empty;
            public SnapshotSubmesh[] submeshes = Array.Empty<SnapshotSubmesh>();
            public BufferPin[] buffers = Array.Empty<BufferPin>();
        }
        [Serializable] private sealed class SnapshotSubmesh
        { public string material_name = string.Empty; }
        [Serializable] private sealed class MapRecord
        {
            public string state = string.Empty, snapshot_manifest_sha256 = string.Empty;
            public int buffer_count;
            public MapMesh[] meshes = Array.Empty<MapMesh>();
        }
        [Serializable] private sealed class MapMesh
        {
            public int id, original_vertex_count, adapted_vertex_count,
                triangle_corner_count;
            public string name = string.Empty;
            public int[] actual_to_source_material_slots = Array.Empty<int>();
            public BufferPin[] files = Array.Empty<BufferPin>();
        }
        [Serializable] private sealed class BufferPin
        {
            public string file = string.Empty, dtype = string.Empty,
                endian = string.Empty, sha256 = string.Empty;
            public int rows, components, stride_bytes, bytes;
            public bool exact_byte_readback;
        }
    }
}
