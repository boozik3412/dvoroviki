#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace Dvoroviki.ImpulseRuntime.Editor
{
    /// <summary>
    /// Exhaustive polygon-corner/triangle proof for the frozen source. This is
    /// Editor validation, not an asset adapter. Source normals are independently
    /// pinned to the complete 4,696,259-corner float32 stream.
    /// </summary>
    public static partial class ImpulseNeutralFullCornerProof
    {
        private const string NpzPath =
            @"X:\Workspace\Source\Дворовики\reports\DV-ART025\unity_neutral_v001\expected_meshes.npz";
        private const string NpzSha =
            "d095ce480a62dee789b9f628441c28b5982b9e9b6025d8f541eace3beb6d1c15";
        private const string NormalReceiptSha =
            "f7f2493235062f5a5e5c04d4e736b7c9b3ed20f140666fd525b2d37453ccd771";
        private const float NormalLimit = 2e-5f;
        private const string OutputRelative =
            "reports/DV-M1-IMPULSE-NEUTRAL001/UNITY02/full_corner_proof_corrective01.json";

        public static bool Verify(GameObject raw, TextAsset meshManifest,
            out IReadOnlyDictionary<string, Mesh> adaptedMeshes, out string reason)
        {
            if (raw == null || meshManifest == null)
                throw new ArgumentNullException(nameof(raw));
            string receipt = RepositoryFile(
                "reports/DV-M1-IMPULSE-NEUTRAL001/UNITY02/full_normal_source_receipt.json");
            if (HashFile(receipt) != NormalReceiptSha || HashFile(NpzPath) != NpzSha)
                throw new IOException("Complete source normal/NPZ provenance changed.");
            MeshManifest source = JsonUtility.FromJson<MeshManifest>(meshManifest.text);
            if (source == null || source.meshes == null || source.meshes.Length != 26)
                throw new InvalidDataException("Frozen source mesh map is incomplete.");
            MeshRenderer[] renderers = raw.GetComponentsInChildren<MeshRenderer>(true);
            if (renderers.Length != 26)
                throw new InvalidDataException("Unity mesh count differs from frozen26.");
            var result = new ProofResult { schema_version = 1, source_npz_sha256 = NpzSha,
                source_normal_receipt_sha256 = NormalReceiptSha,
                meshes = new MeshProof[source.meshes.Length] };
            var prepared = new Dictionary<string, Mesh>(StringComparer.Ordinal);
            using (ZipArchive archive = ZipFile.OpenRead(NpzPath))
                for (int index = 0; index < source.meshes.Length; index++)
                {
                    MeshRow row = source.meshes[index];
                    MeshRenderer renderer = UniqueRenderer(renderers, row.name);
                    result.meshes[index] = VerifyMesh(archive, row, renderer,
                        out Mesh? adapted);
                    if (adapted != null) prepared.Add(row.name, adapted);
                    result.source_corners += result.meshes[index].source_corners;
                    result.unity_triangle_corners += result.meshes[index].unity_triangle_corners;
                    result.missing_source_corners += result.meshes[index].missing_source_corners;
                    result.unmatched_unity_triangle_corners +=
                        result.meshes[index].unmatched_unity_triangle_corners;
                    result.unmatched_triangles += result.meshes[index].unmatched_triangles;
                    result.ambiguous_triangles += result.meshes[index].ambiguous_triangles;
                    result.polygon_triangle_count_errors +=
                        result.meshes[index].polygon_triangle_count_errors;
                    result.maximum_local_normal_error = Mathf.Max(
                        result.maximum_local_normal_error,
                        result.meshes[index].maximum_local_normal_error);
                    Debug.Log("UNITY_FULL_CORNER_MESH id=" + row.id + " source_corners=" +
                        result.meshes[index].source_corners + " unity_triangle_corners=" +
                        result.meshes[index].unity_triangle_corners + " missing_source=" +
                        result.meshes[index].missing_source_corners + " unmatched_triangles=" +
                        result.meshes[index].unmatched_triangles + " ambiguous_triangles=" +
                        result.meshes[index].ambiguous_triangles);
                }
            bool pass = result.source_corners == 4696259 &&
                result.unmatched_unity_triangle_corners == 0 &&
                result.missing_source_corners == 0 && result.unmatched_triangles == 0 &&
                result.ambiguous_triangles == 0 && result.polygon_triangle_count_errors == 0;
            foreach (MeshProof mesh in result.meshes)
                if (mesh.source_corners_missing_key != 0 ||
                    mesh.normal_assignment_conflicts != 0 || mesh.triangle_count_errors != 0)
                    pass = false;
            if (prepared.Count != 26) pass = false;
            result.verdict = pass ? "PASS_FULL_CORNER_PRODUCTION_NORMAL_ADAPTER" :
                "NOT_READY_FULL_CORNER_PRODUCTION_NORMAL_ADAPTER";
            string output = RepositoryFile(OutputRelative);
            if (File.Exists(output)) throw new IOException("Fresh corner proof output required.");
            byte[] bytes = new UTF8Encoding(false).GetBytes(JsonUtility.ToJson(result) + "\n");
            using (var stream = new FileStream(output, FileMode.CreateNew, FileAccess.Write,
                FileShare.None))
            { stream.Write(bytes, 0, bytes.Length); stream.Flush(true); }
            reason = result.verdict + " source_corners=" + result.source_corners +
                " missing_source=" + result.missing_source_corners +
                " unmatched_unity_corners=" + result.unmatched_unity_triangle_corners +
                " unmatched_triangles=" + result.unmatched_triangles +
                " ambiguous_triangles=" + result.ambiguous_triangles +
                " polygon_triangle_count_errors=" + result.polygon_triangle_count_errors +
                " max_normal_error=" + result.maximum_local_normal_error +
                " proof_sha256=" + HashFile(output);
            if (!pass)
            {
                foreach (Mesh mesh in prepared.Values) UnityEngine.Object.DestroyImmediate(mesh);
                prepared.Clear();
            }
            adaptedMeshes = prepared;
            return pass;
        }

        private static MeshProof VerifyMesh(ZipArchive archive, MeshRow row,
            MeshRenderer renderer, out Mesh? adapted)
        {
            adapted = null;
            MeshFilter filter = renderer.GetComponent<MeshFilter>();
            Mesh? mesh = filter == null ? null : filter.sharedMesh;
            if (mesh == null) throw new InvalidDataException("Imported mesh unavailable: " + row.name);
            byte[] co = ReadNpy(archive, row.id + "_co.npy", "<f4", row.vertices, 3);
            byte[] loops = ReadNpy(archive, row.id + "_loops.npy", "<i4", row.loops, 1);
            byte[] normals = ReadNpy(archive, row.id + "_normals.npy", "<f4", row.loops, 3);
            byte[] uv0 = ReadNpy(archive, row.id + "_uv0.npy", "<f4", row.loops, 2);
            bool hair = row.id == 0;
            byte[]? uv2 = hair ? ReadNpy(archive, row.id + "_uv1.npy", "<f4",
                row.loops, 2) : null;
            byte[] starts = ReadNpy(archive, row.id + "_starts.npy", "<i4",
                row.polygons, 1);
            byte[] sizes = ReadNpy(archive, row.id + "_sizes.npy", "<i4",
                row.polygons, 1);
            byte[] materials = ReadNpy(archive, row.id + "_material_indices.npy",
                "<i4", row.polygons, 1);
            Vector3[] unityPositions = mesh.vertices;
            Vector3[] unityNormals = mesh.normals;
            Vector2[] unityUv0 = mesh.uv;
            Vector2[] unityUv2 = mesh.uv2;
            if (unityNormals.Length != unityPositions.Length ||
                unityUv0.Length != unityPositions.Length ||
                (hair && unityUv2.Length != unityPositions.Length))
                throw new InvalidDataException("Importer discarded a pinned corner channel: " + row.name);
            var proof = new MeshProof { id = row.id, name = row.name,
                source_corners = row.loops, source_polygons = row.polygons,
                source_triangles = row.triangles,
                unity_vertices = unityPositions.Length,
                unity_submeshes = mesh.subMeshCount };
            var sourceKey = new LocalUvKey[row.loops];
            var sourceNormal = new Vector3[row.loops];
            var cornerPolygon = new int[row.loops];
            var sourceNext = new int[row.loops];
            var sourceByKey = new Dictionary<LocalUvKey, int>();
            var polygonStart = new int[row.polygons];
            var polygonSize = new int[row.polygons];
            var polygonMaterial = new int[row.polygons];
            var polygonTriangles = new int[row.polygons];
            for (int polygon = 0; polygon < row.polygons; polygon++)
            {
                int start = BitConverter.ToInt32(starts, polygon * 4);
                int size = BitConverter.ToInt32(sizes, polygon * 4);
                int material = BitConverter.ToInt32(materials, polygon * 4);
                if (start < 0 || size < 3 || start + size > row.loops ||
                    material < 0 || material >= mesh.subMeshCount)
                    throw new InvalidDataException("Frozen polygon row invalid: " + row.name);
                polygonStart[polygon] = start;
                polygonSize[polygon] = size;
                polygonMaterial[polygon] = material;
                for (int corner = start; corner < start + size; corner++)
                    cornerPolygon[corner] = polygon;
            }
            for (int corner = 0; corner < row.loops; corner++)
            {
                int vertex = BitConverter.ToInt32(loops, corner * 4);
                if (vertex < 0 || vertex >= row.vertices)
                    throw new InvalidDataException("Frozen corner vertex out of range.");
                var point = new Vector3(-BitConverter.ToSingle(co, vertex * 12),
                    BitConverter.ToSingle(co, vertex * 12 + 4),
                    BitConverter.ToSingle(co, vertex * 12 + 8));
                var normal = new Vector3(-BitConverter.ToSingle(normals, corner * 12),
                    BitConverter.ToSingle(normals, corner * 12 + 4),
                    BitConverter.ToSingle(normals, corner * 12 + 8));
                Vector2 uv = new Vector2(BitConverter.ToSingle(uv0, corner * 8),
                    BitConverter.ToSingle(uv0, corner * 8 + 4));
                Vector2 mask = hair ? new Vector2(BitConverter.ToSingle(uv2!, corner * 8),
                    BitConverter.ToSingle(uv2!, corner * 8 + 4)) : Vector2.zero;
                LocalUvKey key = new LocalUvKey(point, uv, mask);
                sourceKey[corner] = key;
                sourceNormal[corner] = normal;
                if (sourceByKey.TryGetValue(key, out int first)) sourceNext[corner] = first;
                sourceByKey[key] = corner + 1;
            }
            var unityKey = new LocalUvKey[unityPositions.Length];
            var unityByKey = new Dictionary<LocalUvKey, int>();
            var unityNext = new int[unityPositions.Length];
            for (int vertex = 0; vertex <unityPositions.Length; vertex++)
            {
                LocalUvKey key = new LocalUvKey(unityPositions[vertex], unityUv0[vertex],
                    hair ? unityUv2[vertex] : Vector2.zero);
                unityKey[vertex] = key;
                if (unityByKey.TryGetValue(key, out int first)) unityNext[vertex] = first;
                unityByKey[key] = vertex + 1;
            }
            var sourceSeen = new bool[row.loops];
            var unitySeen = new bool[unityPositions.Length];
            var assigned = new bool[unityPositions.Length];
            var adaptedNormals = (Vector3[])unityNormals.Clone();
            var aliases = new Dictionary<LocalUvKey, List<int>>();
            for (int corner = 0; corner < row.loops; corner++)
            {
                bool matched = false;
                if (!unityByKey.TryGetValue(sourceKey[corner], out int first))
                {
                    bool close = false;
                    for (int vertex = 0; vertex < unityKey.Length; vertex++)
                    {
                        if (!sourceKey[corner].Close(unityKey[vertex])) continue;
                        close = true;
                        if (!aliases.TryGetValue(unityKey[vertex], out List<int>? list))
                        { list = new List<int>(); aliases.Add(unityKey[vertex], list); }
                        list.Add(corner);
                        if (MaximumDifference(sourceNormal[corner], unityNormals[vertex]) <=
                            NormalLimit) matched = true;
                    }
                    if (!close) proof.source_corners_missing_key++;
                    else proof.source_corners_without_exact_key++;
                    if (!matched) proof.source_corners_missing_normal++;
                    continue;
                }
                for (int pointer = first; pointer != 0; pointer = unityNext[pointer - 1])
                {
                    int vertex = pointer - 1;
                    float error = MaximumDifference(sourceNormal[corner], unityNormals[vertex]);
                    if (error > NormalLimit) continue;
                    matched = true;
                    proof.maximum_local_normal_error = Mathf.Max(
                        proof.maximum_local_normal_error, error);
                    break;
                }
                if (!matched) proof.source_corners_missing_normal++;
            }
            long triangleCount = 0;
            for (int submesh = 0; submesh < mesh.subMeshCount; submesh++)
            {
                int[] indices = mesh.GetIndices(submesh);
                if (indices.Length % 3 != 0)
                    throw new InvalidDataException("Unity non-triangle submesh: " + row.name);
                triangleCount += indices.Length / 3;
                for (int triangle = 0; triangle < indices.Length; triangle += 3)
                {
                    int a = indices[triangle], b = indices[triangle + 1],
                        c = indices[triangle + 2];
                    unitySeen[a] = unitySeen[b] = unitySeen[c] = true;
                    int matchedPolygon = -1, matchedA = -1, matchedB = -1, matchedC = -1;
                    int matches = 0;
                    void Consider(int sourceA)
                    {
                        int polygon = cornerPolygon[sourceA];
                        if (polygonMaterial[polygon] != submesh ||
                            !sourceKey[sourceA].Close(unityKey[a])) return;
                        int sourceB = FindCorner(polygonStart[polygon],
                            polygonSize[polygon], sourceKey, unityKey[b], sourceA);
                        if (sourceB < 0) return;
                        int sourceC = FindCorner(polygonStart[polygon],
                            polygonSize[polygon], sourceKey, unityKey[c], sourceA, sourceB);
                        if (sourceC < 0 || matchedPolygon == polygon) return;
                        matches++;
                        matchedPolygon = polygon;
                        matchedA = sourceA; matchedB = sourceB; matchedC = sourceC;
                    }
                    if (sourceByKey.TryGetValue(unityKey[a], out int first))
                        for (int pointer = first; pointer != 0;
                            pointer = sourceNext[pointer - 1]) Consider(pointer - 1);
                    if (aliases.TryGetValue(unityKey[a], out List<int>? aliasCorners))
                        foreach (int corner in aliasCorners) Consider(corner);
                    if (matches == 0) { proof.unmatched_triangles++; continue; }
                    if (matches > 1) { proof.ambiguous_triangles++; continue; }
                    polygonTriangles[matchedPolygon]++;
                    sourceSeen[matchedA] = sourceSeen[matchedB] =
                        sourceSeen[matchedC] = true;
                    void AssignNormal(int vertex, int sourceCorner)
                    {
                        Vector3 frozen = sourceNormal[sourceCorner];
                        float stockError = MaximumDifference(frozen, unityNormals[vertex]);
                        proof.maximum_local_normal_error = Mathf.Max(
                            proof.maximum_local_normal_error, stockError);
                        if (stockError > NormalLimit) proof.stock_corner_normal_failures++;
                        if (assigned[vertex] &&
                            MaximumDifference(adaptedNormals[vertex], frozen) > NormalLimit)
                            proof.normal_assignment_conflicts++;
                        else { adaptedNormals[vertex] = frozen; assigned[vertex] = true; }
                        proof.maximum_local_position_error_m = Mathf.Max(
                            proof.maximum_local_position_error_m,
                            sourceKey[sourceCorner].PositionError(unityKey[vertex]));
                        proof.maximum_uv_error = Mathf.Max(proof.maximum_uv_error,
                            sourceKey[sourceCorner].UvError(unityKey[vertex]));
                    }
                    AssignNormal(a, matchedA);
                    AssignNormal(b, matchedB);
                    AssignNormal(c, matchedC);
                }
                proof.unity_triangle_corners += indices.Length;
            }
            proof.unity_triangles = triangleCount;
            if (triangleCount != row.triangles) proof.triangle_count_errors++;
            for (int polygon = 0; polygon < row.polygons; polygon++)
                if (polygonTriangles[polygon] != polygonSize[polygon] - 2)
                    proof.polygon_triangle_count_errors++;
            foreach (bool found in sourceSeen) if (!found) proof.missing_source_corners++;
            foreach (bool found in unitySeen) if (!found) proof.unused_unity_vertices++;
            proof.unmatched_unity_triangle_corners = proof.unmatched_triangles * 3;
            if (proof.source_corners_missing_key == 0 && proof.unmatched_triangles == 0 &&
                proof.ambiguous_triangles == 0 && proof.missing_source_corners == 0 &&
                proof.polygon_triangle_count_errors == 0 &&
                proof.normal_assignment_conflicts == 0 &&
                proof.maximum_local_position_error_m <= 2e-7f &&
                proof.maximum_uv_error <= 2e-7f)
            {
                adapted = UnityEngine.Object.Instantiate(mesh);
                adapted.name = row.name + "_FrozenCornerNormals";
                adapted.normals = adaptedNormals;
            }
            return proof;
        }

        private static int FindCorner(int start, int size, LocalUvKey[] keys,
            LocalUvKey wanted,
            int excludeA, int excludeB = -1)
        {
            for (int corner = start; corner < start + size; corner++)
                if (corner != excludeA && corner != excludeB && keys[corner].Close(wanted))
                    return corner;
            return -1;
        }

        private static byte[] ReadNpy(ZipArchive archive, string name, string dtype,
            int count, int components)
        {
            ZipArchiveEntry entry = archive.GetEntry(name) ??
                throw new InvalidDataException("Pinned NPZ entry missing: " + name);
            using (Stream stream = entry.Open())
            using (var reader = new BinaryReader(stream))
            {
                byte[] magic = reader.ReadBytes(6);
                if (magic.Length != 6 || magic[0] != 0x93 ||
                    Encoding.ASCII.GetString(magic, 1, 5) != "NUMPY")
                    throw new InvalidDataException("Pinned NPZ magic changed: " + name);
                byte major = reader.ReadByte();
                reader.ReadByte();
                int headerLength = major == 1 ? reader.ReadUInt16() :
                    major == 2 || major == 3 ? reader.ReadInt32() : -1;
                if (headerLength <= 0 || headerLength > 4096)
                    throw new InvalidDataException("Pinned NPZ header changed: " + name);
                string header = Encoding.ASCII.GetString(reader.ReadBytes(headerLength));
                if (!header.Contains("'descr': '" + dtype + "'") ||
                    !header.Contains("'fortran_order': False") ||
                    !header.Contains("'shape': (" + count + ","))
                    throw new InvalidDataException("Pinned NPZ dtype/shape changed: " + name);
                byte[] payload = reader.ReadBytes(checked(count * components * 4));
                if (payload.Length != count * components * 4 || reader.Read() != -1)
                    throw new InvalidDataException("Pinned NPZ payload changed: " + name);
                return payload;
            }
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
        private static float MaximumDifference(Vector3 a, Vector3 b) => Mathf.Max(
            Mathf.Abs(a.x - b.x), Mathf.Abs(a.y - b.y), Mathf.Abs(a.z - b.z));
        private static string RepositoryFile(string relative) => Path.GetFullPath(Path.Combine(
            Application.dataPath, "..", "..", relative.Replace('/', Path.DirectorySeparatorChar)));
        private static string HashFile(string path)
        {
            using (var stream = File.OpenRead(path))
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "")
                    .ToLowerInvariant();
        }

        private readonly struct LocalUvKey : IEquatable<LocalUvKey>
        {
            private readonly float x, y, z, u, v, maskU, maskV;
            public LocalUvKey(Vector3 position, Vector2 uv, Vector2 mask)
            { x = position.x; y = position.y; z = position.z;
                u = uv.x; v = uv.y; maskU = mask.x; maskV = mask.y; }
            public bool Equals(LocalUvKey other) => x == other.x && y == other.y &&
                z == other.z && u == other.u && v == other.v &&
                maskU == other.maskU && maskV == other.maskV;
            public float PositionError(LocalUvKey other) => Mathf.Max(
                Mathf.Abs(x - other.x), Mathf.Abs(y - other.y), Mathf.Abs(z - other.z));
            public float UvError(LocalUvKey other) => Mathf.Max(
                Mathf.Abs(u - other.u), Mathf.Abs(v - other.v),
                Mathf.Abs(maskU - other.maskU), Mathf.Abs(maskV - other.maskV));
            public bool Close(LocalUvKey other) => PositionError(other) <= 2e-7f &&
                UvError(other) <= 2e-7f;
            public override bool Equals(object? value) => value is LocalUvKey other && Equals(other);
            public override int GetHashCode()
            {
                unchecked
                {
                    int hash = 17;
                    hash = hash * 31 + x.GetHashCode(); hash = hash * 31 + y.GetHashCode();
                    hash = hash * 31 + z.GetHashCode(); hash = hash * 31 + u.GetHashCode();
                    hash = hash * 31 + v.GetHashCode(); hash = hash * 31 + maskU.GetHashCode();
                    return hash * 31 + maskV.GetHashCode();
                }
            }
        }
        [Serializable] private sealed class MeshManifest
        { public MeshRow[] meshes = Array.Empty<MeshRow>(); }
        [Serializable] private sealed class MeshRow
        {
            public int id, vertices, loops, polygons, triangles;
            public string name = string.Empty;
        }
        [Serializable] private sealed class ProofResult
        {
            public int schema_version;
            public string verdict = string.Empty, source_npz_sha256 = string.Empty,
                source_normal_receipt_sha256 = string.Empty;
            public long source_corners, unity_triangle_corners;
            public int missing_source_corners, unmatched_unity_triangle_corners,
                unmatched_triangles, ambiguous_triangles,
                polygon_triangle_count_errors;
            public float maximum_local_normal_error;
            public MeshProof[] meshes = Array.Empty<MeshProof>();
        }
        [Serializable] private sealed class MeshProof
        {
            public int id, source_corners, source_polygons, source_triangles,
                unity_vertices, unity_submeshes, missing_source_corners,
                source_corners_missing_key, source_corners_without_exact_key,
                source_corners_missing_normal, stock_corner_normal_failures,
                normal_assignment_conflicts,
                unmatched_unity_triangle_corners, unmatched_triangles,
                ambiguous_triangles, polygon_triangle_count_errors,
                triangle_count_errors, unused_unity_vertices;
            public long unity_triangles, unity_triangle_corners;
            public string name = string.Empty;
            public float maximum_local_normal_error, maximum_local_position_error_m,
                maximum_uv_error;
        }
    }
}
