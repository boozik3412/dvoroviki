#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using UnityEngine;
using BigInteger = System.Numerics.BigInteger;

namespace Dvoroviki.ImpulseRuntime.Editor
{
    public static partial class ImpulseNeutralFullCornerProof
    {
        [Serializable] public sealed class Repair30ContactReceipt
        {
            public string schema = "C08_REPAIR30_PERSISTED_CONTACTS_1", state = "NOT_RUN";
            public string persisted_mesh_asset = string.Empty, persisted_mesh_sha256 = string.Empty,
                fbx_sha256 = string.Empty, canonical_npz_sha256 = string.Empty, mapping_sha256 = string.Empty;
            public string representation = "Mesh.vertices float32 and actual Transform.localToWorldMatrix.MultiplyPoint3x4 float32; exact dyadic predicate on resulting float32 values";
            public int patch_triangles, checked_pairs, proximity_pairs, fixed_boundary_vertices, used_canonical_vertices, unused_canonical_vertices_not_claimed;
            public float fixed_boundary_max_canonical_difference_m;
            public float[] source_world_matrix = Array.Empty<float>(), source_world_to_unity_world = Array.Empty<float>(), actual_world_matrix = Array.Empty<float>();
            public string[] snapshots = Array.Empty<string>(), snapshot_sha256 = Array.Empty<string>();
            public List<string> failures = new List<string>(), canonical_contacts = new List<string>(), actual_contacts = new List<string>();
            public List<string> canonical_proximity = new List<string>(), actual_proximity = new List<string>();
        }
        // Same affected entry, after persisted mesh readback and before saving the binding.
        // Expected coordinates are only a comparison baseline. The actual surface below
        // is populated exclusively by persisted Unity vertices through corner identity.
        public static Repair30ContactReceipt VerifyRepair30PersistedContacts(GameObject raw, GameObject saved,
            Repair30CanonicalInputs input, Repair30Correspondence correspondence, string directory, bool armfix31 = false)
        {
            R30VerifyPin(input.Manifest, armfix31); R30VerifyPin(input.Mapping, armfix31); R30VerifyPin(input.Arrays, armfix31); R30VerifyPin(input.Triangulation, armfix31);
            R30Manifest manifest = R30Json<R30Manifest>(input.Manifest.path);
            R30Mapping mapping = R30Json<R30Mapping>(input.Mapping.path);
            R30Mesh? body = null;
            foreach (R30Mesh row in manifest.meshes) if (row.source_name == "Impulse_Base")
            { if (body != null) throw new InvalidDataException("Multiple canonical body identities."); body = row; }
            if (body == null) throw new InvalidDataException("Canonical body absent.");
            Repair30MeshCorrespondence? map = null;
            foreach (var row in correspondence.meshes) if (row.id == body.id && row.name == body.name)
            { if (map != null) throw new InvalidDataException("Duplicate body correspondence."); map = row; }
            if (map == null) throw new InvalidDataException("Actual body correspondence absent.");
            MeshRenderer actualRenderer = UniqueRenderer(saved.GetComponentsInChildren<MeshRenderer>(true), body.name);
            MeshRenderer rawRenderer = UniqueRenderer(raw.GetComponentsInChildren<MeshRenderer>(true), body.name);
            Mesh actualMesh = actualRenderer.GetComponent<MeshFilter>().sharedMesh;
            Mesh rawMesh = rawRenderer.GetComponent<MeshFilter>().sharedMesh;
            Vector3[] local = actualMesh.vertices, rawLocal = rawMesh.vertices;
            Matrix4x4 actualMatrix = actualRenderer.transform.localToWorldMatrix, rawMatrix = rawRenderer.transform.localToWorldMatrix;
            R30Matrix(actualMatrix); R30Matrix(rawMatrix); R30Matrix(input.SourceWorldToUnityWorld);
            var sourceMatrix = new Matrix4x4();
            if (body.matrix_world_row_major_16.Length != 16) throw new InvalidDataException("Source matrix missing.");
            for (int r = 0; r < 4; r++) for (int c = 0; c < 4; c++) sourceMatrix[r, c] = body.matrix_world_row_major_16[r * 4 + c];
            R30Matrix(sourceMatrix);
            string meshAsset = UnityEditor.AssetDatabase.GetAssetPath(actualMesh);
            if (!meshAsset.StartsWith((armfix31 ? ImpulseNeutralProductionPrefab.Armfix31Root : ImpulseNeutralProductionPrefab.Repair30Root) + "/Meshes/", StringComparison.Ordinal))
                throw new InvalidDataException("Contact snapshot is not from a persisted Repair30 mesh asset.");
            var receipt = new Repair30ContactReceipt { persisted_mesh_asset = meshAsset,
                persisted_mesh_sha256 = HashFile(Path.GetFullPath(Path.Combine(Application.dataPath, meshAsset.Substring(7)))),
                fbx_sha256 = input.Fbx.sha256, canonical_npz_sha256 = input.Arrays.sha256, mapping_sha256 = input.Mapping.sha256,
                source_world_matrix = R30Flat(sourceMatrix),
                source_world_to_unity_world = R30Flat(input.SourceWorldToUnityWorld), actual_world_matrix = R30Flat(actualMatrix) };
            var actualWorld = new Vector3[local.Length];
            for (int i = 0; i < local.Length; i++) { R30Vector(local[i]); actualWorld[i] = actualMatrix.MultiplyPoint3x4(local[i]); R30Vector(actualWorld[i]); }
            var indices = new List<int>(); var corners = new List<int>(); var submeshOffsets = new List<int>();
            if (actualMesh.subMeshCount != map.submeshes.Length || rawMesh.subMeshCount != actualMesh.subMeshCount)
                throw new InvalidDataException("Persisted contact submesh coverage differs.");
            for (int sub = 0; sub < actualMesh.subMeshCount; sub++)
            {
                int[] ix = actualMesh.GetIndices(sub); int[] cx = map.submeshes[sub].canonical_corners;
                if (ix.Length != cx.Length || ix.Length % 3 != 0) throw new InvalidDataException("Persisted contact corner layout differs.");
                submeshOffsets.Add(indices.Count); indices.AddRange(ix); corners.AddRange(cx);
            }
            Directory.CreateDirectory(directory);
            R30WriteVectors(Path.Combine(directory, "persisted-body-local.f32"), local);
            R30WriteVectors(Path.Combine(directory, "persisted-body-world.f32"), actualWorld);
            R30WriteInts(Path.Combine(directory, "persisted-body-indices.i32"), indices);
            R30WriteInts(Path.Combine(directory, "persisted-body-canonical-corners.i32"), corners);
            R30WriteInts(Path.Combine(directory, "persisted-body-submesh-offsets.i32"), submeshOffsets);
            receipt.snapshots = new[] { "persisted-body-local.f32", "persisted-body-world.f32", "persisted-body-indices.i32", "persisted-body-canonical-corners.i32", "persisted-body-submesh-offsets.i32" };
            receipt.snapshot_sha256 = new string[receipt.snapshots.Length];
            for (int i = 0; i < receipt.snapshots.Length; i++) receipt.snapshot_sha256[i] = HashFile(Path.Combine(directory, receipt.snapshots[i]));
            try
            {
                using (ZipArchive arrays = ZipFile.OpenRead(input.Arrays.path))
                using (ZipArchive triangulation = ZipFile.OpenRead(input.Triangulation.path))
                {
                    byte[] co = R30Npy(arrays, body.id + "_co.npy", "<f4", body.vertices, 3);
                    byte[] loops = R30Npy(arrays, body.id + "_loops.npy", "<i4", body.loops, 1);
                    byte[] starts = R30Npy(arrays, body.id + "_starts.npy", "<i4", body.polygons, 1);
                    byte[] sizes = R30Npy(arrays, body.id + "_sizes.npy", "<i4", body.polygons, 1);
                    byte[] triangleVertices = R30Npy(triangulation, body.id + "_triangle_vertices.npy", "<i4", body.triangles, 3);
                    byte[] owners = R30Npy(triangulation, body.id + "_triangle_polygons.npy", "<i4", body.triangles, 1);
                    var expected = new Vector3[body.vertices]; var actual = new Vector3[body.vertices];
                    var referenceLocal = new Vector3[body.vertices];
                    var rawByCanonical = new Vector3[body.vertices]; var used = new bool[body.vertices];
                    Matrix4x4 canonicalMatrix = input.SourceWorldToUnityWorld * sourceMatrix;
                    for (int v = 0; v < body.vertices; v++)
                    { referenceLocal[v] = R30V3(co, v); R30Vector(referenceLocal[v]); expected[v] = canonicalMatrix.MultiplyPoint3x4(referenceLocal[v]); R30Vector(expected[v]); }
                    int offset = 0;
                    for (int sub = 0; sub < actualMesh.subMeshCount; sub++)
                    {
                        int[] rawIndices = rawMesh.GetIndices(sub); int count = map.submeshes[sub].canonical_corners.Length;
                        if (rawIndices.Length != count) throw new InvalidDataException("Raw/persisted contact layout differs.");
                        for (int i = 0; i < count; i++)
                        {
                            int corner = corners[offset + i], index = indices[offset + i];
                            if (corner < 0 || corner >= body.loops || index < 0 || index >= actualWorld.Length)
                                throw new InvalidDataException("Actual contact corner index invalid.");
                            int vertex = R30I(loops, corner);
                            Vector3 point = actualWorld[index]; Vector3 rawPoint = rawMatrix.MultiplyPoint3x4(rawLocal[rawIndices[i]]);
                            if (used[vertex] && (!actual[vertex].Equals(point) || !rawByCanonical[vertex].Equals(rawPoint)))
                                throw new InvalidDataException("Actual split corners disagree on canonical vertex placement.");
                            actual[vertex] = point; rawByCanonical[vertex] = rawPoint; used[vertex] = true;
                        }
                        offset += count;
                    }
                    foreach (bool value in used) if (value) receipt.used_canonical_vertices++;
                    receipt.unused_canonical_vertices_not_claimed = body.vertices - receipt.used_canonical_vertices;
                    var patch = new HashSet<int>(mapping.new_patch_polygon_ids);
                    if (patch.Count == 0 || patch.Count != mapping.new_patch_polygon_ids.Length) throw new InvalidDataException("Actual repaired patch IDs missing/duplicated.");
                    foreach (int face in patch) if (face < 0 || face >= body.polygons) throw new InvalidDataException("Repaired patch polygon out of range.");
                    var fixedIds = new HashSet<int>();
                    foreach (int oldId in mapping.fixed_boundary_vertex_ids)
                    {
                        int mapped = -1;
                        foreach (R30Range range in mapping.vertex_identity_ranges)
                            if (oldId >= range.old_start && (long)oldId < (long)range.old_start + range.count)
                            { if (mapped != -1) throw new InvalidDataException("Ambiguous boundary identity."); mapped = range.new_start + oldId - range.old_start; }
                        if (mapped < 0 || mapped >= body.vertices || !used[mapped] || !fixedIds.Add(mapped))
                            throw new InvalidDataException("Fixed boundary has no unique actual imported vertex.");
                        if (!actual[mapped].Equals(rawByCanonical[mapped])) receipt.failures.Add("fixed_boundary_serialization_changed:" + mapped);
                        float error = MaximumDifference(actual[mapped], expected[mapped]);
                        receipt.fixed_boundary_max_canonical_difference_m = Mathf.Max(receipt.fixed_boundary_max_canonical_difference_m, error);
                        if (error > 2e-7f) receipt.failures.Add("fixed_boundary_canonical_position_exceeds_existing_import_limit:" + mapped);
                    }
                    if (fixedIds.Count == 0) throw new InvalidDataException("Fixed boundary empty.");
                    receipt.fixed_boundary_vertices = fixedIds.Count;
                    var faces = new R30ContactTriangle[body.triangles]; var selected = new List<int>();
                    for (int t = 0; t < faces.Length; t++)
                    {
                        int a = R30I(triangleVertices, t * 3), b = R30I(triangleVertices, t * 3 + 1), c = R30I(triangleVertices, t * 3 + 2);
                        if (a < 0 || b < 0 || c < 0 || a >= used.Length || b >= used.Length || c >= used.Length || !used[a] || !used[b] || !used[c])
                            throw new InvalidDataException("Actual contact triangle has an unmapped source row; no expected-coordinate fill allowed.");
                        faces[t] = new R30ContactTriangle(a, b, c, R30I(owners, t), expected, actual);
                        if (patch.Contains(faces[t].Polygon)) selected.Add(t);
                    }
                    receipt.patch_triangles = selected.Count;
                    if (selected.Count == 0) throw new InvalidDataException("Repaired patch has no actual triangles.");
                    foreach (int t in selected)
                    {
                        R30ContactTriangle f = faces[t];
                        R30ExactPoint ra = R30ExactWorld(referenceLocal[f.A], sourceMatrix, input.SourceWorldToUnityWorld),
                            rb = R30ExactWorld(referenceLocal[f.B], sourceMatrix, input.SourceWorldToUnityWorld),
                            rc = R30ExactWorld(referenceLocal[f.C], sourceMatrix, input.SourceWorldToUnityWorld);
                        R30ExactPoint before = R30ExactPoint.Cross(rb - ra, rc - ra);
                        R30ExactPoint after = R30ExactPoint.Cross(R30ExactPoint.From(actual[f.B]) - R30ExactPoint.From(actual[f.A]), R30ExactPoint.From(actual[f.C]) - R30ExactPoint.From(actual[f.A]));
                        if (after.Zero && !before.Zero) receipt.failures.Add("new_exact_degenerate_triangle:" + t);
                        if (!before.Zero && R30ExactPoint.Dot(before, after).Sign <= 0) receipt.failures.Add("new_inverted_triangle:" + t);
                        double oldArea = R30Area(expected[f.A], expected[f.B], expected[f.C]);
                        double newArea = R30Area(actual[f.A], actual[f.B], actual[f.C]);
                        if (oldArea >= 1e-10 && newArea < 1e-10) receipt.failures.Add("new_small_area_triangle:" + t);
                        for (int k = 0; k < 3; k++)
                        {
                            int va = f.Vertex(k), vb = f.Vertex((k + 1) % 3);
                            if (R30Distance(expected[va], expected[vb]) >= 1e-7 && R30Distance(actual[va], actual[vb]) < 1e-7)
                                receipt.failures.Add("new_zero_edge:" + va + ":" + vb);
                        }
                    }
                    // Polygon aggregate inversion/area follows the existing import_contacts law.
                    foreach (int polygon in patch)
                    {
                        int start = R30I(starts, polygon), count = R30I(sizes, polygon);
                        R30ExactPoint before = default, after = default;
                        for (int i = 0; i < count; i++)
                        {
                            int a = R30I(loops, start + i), b = R30I(loops, start + (i + 1) % count);
                            before += R30ExactPoint.Cross(R30ExactWorld(referenceLocal[a], sourceMatrix, input.SourceWorldToUnityWorld),
                                R30ExactWorld(referenceLocal[b], sourceMatrix, input.SourceWorldToUnityWorld));
                            after += R30ExactPoint.Cross(R30ExactPoint.From(actual[a]), R30ExactPoint.From(actual[b]));
                        }
                        if (!before.Zero && R30ExactPoint.Dot(before, after).Sign <= 0) receipt.failures.Add("new_inverted_polygon:" + polygon);
                    }
                    var pairs = new HashSet<(int, int)>();
                    var oldZ = new Dictionary<string, int>(); var newZ = new Dictionary<string, int>();
                    var oldBack = new Dictionary<string, int>(); var newBack = new Dictionary<string, int>();
                    foreach (int a in selected) for (int b = 0; b < faces.Length; b++)
                    {
                        if (a == b || faces[a].Polygon == faces[b].Polygon) continue;
                        var pair = (Math.Min(a, b), Math.Max(a, b));
                        if (!R30NearBoxes(faces[a], faces[b]) || !pairs.Add(pair)) continue;
                        receipt.proximity_pairs++;
                        string polygons = Math.Min(faces[a].Polygon, faces[b].Polygon) + ":" + Math.Max(faces[a].Polygon, faces[b].Polygon);
                        int oldProximity = R30Proximity(faces[a], faces[b], expected), newProximity = R30Proximity(faces[a], faces[b], actual);
                        R30CountProximity(oldProximity, polygons, oldZ, oldBack);
                        R30CountProximity(newProximity, polygons, newZ, newBack);
                        if (oldProximity != 0) receipt.canonical_proximity.Add(pair.Item1 + ":" + pair.Item2 + " polygons=" + polygons + " kind=" + oldProximity);
                        if (newProximity != 0) receipt.actual_proximity.Add(pair.Item1 + ":" + pair.Item2 + " polygons=" + polygons + " kind=" + newProximity);
                        if (!R30Overlap(faces[a].UnionMin, faces[a].UnionMax, faces[b].UnionMin, faces[b].UnionMax)) continue;
                        receipt.checked_pairs++;
                        // An invertible affine transform preserves canonical contact topology.
                        // Do not round the canonical baseline into a collision before comparing.
                        int oldKind = R30Intersection(faces[a], faces[b], referenceLocal), newKind = R30Intersection(faces[a], faces[b], actual);
                        string identity = pair.Item1 + ":" + pair.Item2 + " polygons=" + faces[pair.Item1].Polygon + ":" + faces[pair.Item2].Polygon;
                        if (oldKind != 0) receipt.canonical_contacts.Add(identity + " kind=" + oldKind);
                        if (newKind != 0) receipt.actual_contacts.Add(identity + " kind=" + newKind);
                        if (newKind != 0 && newKind != oldKind) receipt.failures.Add("new_exact_contact:" + identity + " kind=" + newKind);
                    }
                    R30ProximityNonWorsening("z_fighting", oldZ, newZ, receipt.failures);
                    R30ProximityNonWorsening("back_to_back", oldBack, newBack, receipt.failures);
                }
                receipt.state = receipt.failures.Count == 0 ? "PASS_SCOPED_PERSISTED_CONTACT_NON_WORSENING" : "FAIL_PERSISTED_CONTACTS";
            }
            catch (Exception error) { receipt.state = "FAIL_PERSISTED_CONTACTS"; receipt.failures.Add(error.GetType().Name + ": " + error.Message); }
            using (var file = new StreamWriter(new FileStream(Path.Combine(directory, "persisted-contact-result.json"), FileMode.CreateNew), new System.Text.UTF8Encoding(false)))
                file.Write(JsonUtility.ToJson(receipt, true));
            if (receipt.failures.Count != 0) throw new InvalidDataException("Persisted Repair30 geometry gate failed; see preserved snapshot/contact receipt.");
            return receipt;
        }
        // Runs inside the existing affected case, not a separate compiler/probe run.
        public static void VerifyRepair30ExactPredicateCases()
        {
            Vector3[] a = { new Vector3(0, 0, 0), new Vector3(1, 0, 0), new Vector3(0, 1, 0) };
            void Case(string name, Vector3[] b, int expected)
            {
                var points = new Vector3[6]; Array.Copy(a, 0, points, 0, 3); Array.Copy(b, 0, points, 3, 3);
                var ta = new R30ContactTriangle(0, 1, 2, 0, points, points);
                var tb = new R30ContactTriangle(3, 4, 5, 1, points, points);
                if (R30Intersection(ta, tb, points) != expected || R30Intersection(tb, ta, points) != expected)
                    throw new InvalidDataException("Repair30 exact predicate case failed: " + name);
            }
            Case("proper", new[] { new Vector3(.25f, .25f, -1), new Vector3(.25f, .25f, 1), new Vector3(.75f, .25f, 0) }, 1);
            float tiny = 1f / 1073741824f;
            Case("sub_nanometre_proper", new[] { new Vector3(.25f, .25f, -tiny), new Vector3(.25f, .25f, tiny), new Vector3(.75f, .25f, 0) }, 1);
            Case("gap", new[] { new Vector3(2, .25f, -1), new Vector3(2, .25f, 1), new Vector3(3, .25f, 0) }, 0);
            Case("boundary_touch", new[] { new Vector3(1, 0, -1), new Vector3(1, 0, 1), new Vector3(2, 0, 0) }, 0);
            Case("coplanar_area", new[] { new Vector3(.125f, 0, 0), new Vector3(1.125f, 0, 0), new Vector3(.125f, 1, 0) }, 2);
            Case("coplanar_edge", new[] { new Vector3(1, 0, 0), new Vector3(1, 1, 0), new Vector3(0, 1, 0) }, 0);
            Case("zero_area_separate_gate", new[] { Vector3.zero, Vector3.zero, Vector3.right }, 0);
        }

        private readonly struct R30ContactTriangle
        {
            internal readonly int A, B, C, Polygon;
            internal readonly Vector3 UnionMin, UnionMax;
            internal R30ContactTriangle(int a, int b, int c, int polygon, Vector3[] before, Vector3[] after)
            {
                A = a; B = b; C = c; Polygon = polygon;
                UnionMin = Vector3.Min(Vector3.Min(before[a], before[b]), before[c]); UnionMax = Vector3.Max(Vector3.Max(before[a], before[b]), before[c]);
                UnionMin = Vector3.Min(UnionMin, Vector3.Min(Vector3.Min(after[a], after[b]), after[c]));
                UnionMax = Vector3.Max(UnionMax, Vector3.Max(Vector3.Max(after[a], after[b]), after[c]));
            }
            internal int Vertex(int i) => i == 0 ? A : i == 1 ? B : C;
        }
        private static bool R30Overlap(Vector3 a, Vector3 b, Vector3 c, Vector3 d) => a.x <= d.x && b.x >= c.x && a.y <= d.y && b.y >= c.y && a.z <= d.z && b.z >= c.z;
        // Port of pinned palm04_gate_witness.local_contacts + qa_check._point_in_tri:
        // 1 mm nearest range, abs(dot)>=.999, centroid + .6 lerps, both directions,
        // shared canonical vertices excluded only from this proximity classification.
        private const float R30ProximityRange = .001f; // Same float radius passed to Blender BVH.
        private static bool R30NearBoxes(R30ContactTriangle a, R30ContactTriangle b)
        {
            double range = R30ProximityRange;
            return (double)a.UnionMin.x <= b.UnionMax.x + range && (double)a.UnionMax.x + range >= b.UnionMin.x &&
                (double)a.UnionMin.y <= b.UnionMax.y + range && (double)a.UnionMax.y + range >= b.UnionMin.y &&
                (double)a.UnionMin.z <= b.UnionMax.z + range && (double)a.UnionMax.z + range >= b.UnionMin.z;
        }
        private static int R30Proximity(R30ContactTriangle a, R30ContactTriangle b, Vector3[] positions)
        {
            if (a.Polygon == b.Polygon) return 0;
            for (int i = 0; i < 3; i++) for (int j = 0; j < 3; j++) if (a.Vertex(i) == b.Vertex(j)) return 0;
            Vector3 Normal(R30ContactTriangle t, out bool valid)
            {
                Vector3 p = positions[t.A], q = positions[t.B], r = positions[t.C];
                double x = (double)q.x - p.x, y = (double)q.y - p.y, z = (double)q.z - p.z;
                double u = (double)r.x - p.x, v = (double)r.y - p.y, w = (double)r.z - p.z;
                double nx = y * w - z * v, ny = z * u - x * w, nz = x * v - y * u;
                double length = Math.Sqrt(nx * nx + ny * ny + nz * nz); valid = length > 1e-15;
                return valid ? new Vector3((float)(nx / length), (float)(ny / length), (float)(nz / length)) : Vector3.zero;
            }
            Vector3 na = Normal(a, out bool validA), nb = Normal(b, out bool validB);
            if (!validA || !validB) return 0;
            float dot = Vector3.Dot(na, nb); if (Math.Abs((double)dot) < .999) return 0;
            bool Samples(R30ContactTriangle from, R30ContactTriangle to, Vector3 normal)
            {
                Vector3 x = positions[to.A], y = positions[to.B], z = positions[to.C];
                Vector3 center = (positions[from.A] + positions[from.B] + positions[from.C]) / 3f;
                for (int sample = -1; sample < 3; sample++)
                {
                    Vector3 point = sample == -1 ? center : Vector3.LerpUnclamped(center, positions[from.Vertex(sample)], .6f);
                    Vector3 projected = point - normal * Vector3.Dot(normal, point - x);
                    // BVH.find_nearest_range includes edge/vertex nearest points too. Keep
                    // that distance filter before the original tolerant projected-inside test.
                    double distanceSquared = Math.Min(R30PointEdgeDistanceSquared(point, x, y),
                        Math.Min(R30PointEdgeDistanceSquared(point, y, z), R30PointEdgeDistanceSquared(point, z, x)));
                    if (R30PointInTriangle(projected, x, y, z, normal, 0))
                    {
                        double distance = R30Distance(point, projected);
                        distanceSquared = Math.Min(distanceSquared, distance * distance);
                    }
                    if (distanceSquared <= (double)R30ProximityRange * R30ProximityRange && R30PointInTriangle(projected, x, y, z, normal, -1e-9)) return true;
                }
                return false;
            }
            return Samples(a, b, nb) || Samples(b, a, na) ? (dot > 0 ? 1 : 2) : 0;
        }
        private static bool R30PointInTriangle(Vector3 p, Vector3 a, Vector3 b, Vector3 c, Vector3 n, double lower)
        {
            return Vector3.Dot(Vector3.Cross(b - a, p - a), n) >= lower &&
                Vector3.Dot(Vector3.Cross(c - b, p - b), n) >= lower &&
                Vector3.Dot(Vector3.Cross(a - c, p - c), n) >= lower;
        }
        private static double R30PointEdgeDistanceSquared(Vector3 p, Vector3 a, Vector3 b)
        {
            double x = (double)b.x - a.x, y = (double)b.y - a.y, z = (double)b.z - a.z;
            double px = (double)p.x - a.x, py = (double)p.y - a.y, pz = (double)p.z - a.z;
            double length = x * x + y * y + z * z;
            double t = length == 0 ? 0 : Math.Max(0, Math.Min(1, (px * x + py * y + pz * z) / length));
            double dx = px - t * x, dy = py - t * y, dz = pz - t * z;
            return dx * dx + dy * dy + dz * dz;
        }
        private static void R30CountProximity(int kind, string polygonPair, Dictionary<string, int> z, Dictionary<string, int> back)
        {
            if (kind == 0) return; Dictionary<string, int> counts = kind == 1 ? z : back;
            counts.TryGetValue(polygonPair, out int old); counts[polygonPair] = old + 1;
        }
        private static void R30ProximityNonWorsening(string category, Dictionary<string, int> before,
            Dictionary<string, int> after, List<string> failures)
        {
            foreach (var pair in after)
                if (!before.TryGetValue(pair.Key, out int count) || pair.Value > count)
                    failures.Add("import_new_" + category + ":" + pair.Key + " canonical=" + count + " actual=" + pair.Value);
        }
        public static void VerifyRepair30ProximityCases()
        {
            Vector3[] Points(float gap, bool reverse)
            {
                var p = new[] { Vector3.zero, Vector3.right, Vector3.up,
                    new Vector3(0, 0, gap), new Vector3(1, 0, gap), new Vector3(0, 1, gap) };
                if (reverse) { Vector3 temporary = p[4]; p[4] = p[5]; p[5] = temporary; } return p;
            }
            void Case(string name, float gap, bool reverse, int expected)
            {
                Vector3[] p = Points(gap, reverse);
                var a = new R30ContactTriangle(0, 1, 2, 0, p, p); var b = new R30ContactTriangle(3, 4, 5, 1, p, p);
                if (R30Intersection(a, b, p) != 0 || (expected != 0 && !R30NearBoxes(a, b)) ||
                    R30Proximity(a, b, p) != expected || R30Proximity(b, a, p) != expected)
                    throw new InvalidDataException("Repair30 proximity case failed: " + name);
            }
            Case("disjoint_AABB_z_fighting", .0009f, false, 1);
            Case("disjoint_AABB_back_to_back", .0009f, true, 2);
            Case("at_1mm_float_radius", .001f, false, 1);
            Case("outside_1mm", .0011f, false, 0);
            foreach (bool reverse in new[] { false, true })
            {
                Vector3[] beforePoints = Points(.00100005f, reverse), afterPoints = Points(.00099995f, reverse);
                var a = new R30ContactTriangle(0, 1, 2, 0, beforePoints, afterPoints);
                var b = new R30ContactTriangle(3, 4, 5, 1, beforePoints, afterPoints);
                if (!R30NearBoxes(a, b) || R30Overlap(a.UnionMin, a.UnionMax, b.UnionMin, b.UnionMax) ||
                    R30Proximity(a, b, beforePoints) != 0 || R30Proximity(a, b, afterPoints) != (reverse ? 2 : 1))
                    throw new InvalidDataException("Sub-import-limit displacement crossing 1mm proximity boundary was missed.");
            }
            // Original per-polygon aggregation must reject entry into the proximity range,
            // retain an inherited count, and reject an increased count in either category.
            foreach (string category in new[] { "z_fighting", "back_to_back" })
            {
                var failures = new List<string>(); var before = new Dictionary<string, int>();
                var after = new Dictionary<string, int> { { "0:1", 1 } };
                R30ProximityNonWorsening(category, before, after, failures);
                if (failures.Count != 1) throw new InvalidDataException("New proximity not rejected.");
                before["0:1"] = 1; failures.Clear(); R30ProximityNonWorsening(category, before, after, failures);
                if (failures.Count != 0) throw new InvalidDataException("Unchanged proximity mislabeled new.");
                after["0:1"] = 2; R30ProximityNonWorsening(category, before, after, failures);
                if (failures.Count != 1) throw new InvalidDataException("Increased proximity count not rejected.");
            }
            Vector3[] shared = Points(.0009f, false);
            var adjacentA = new R30ContactTriangle(0, 1, 2, 0, shared, shared);
            var adjacentB = new R30ContactTriangle(0, 4, 5, 1, shared, shared);
            if (R30Proximity(adjacentA, adjacentB, shared) != 0) throw new InvalidDataException("Proximity shared-vertex exclusion changed.");
        }

        // Integer specialization of the saved exact Fraction plane-slice/interval diagnosis.
        // Every finite binary32 coordinate is exactly an integer times 2^-149.
        // Products therefore use BigInteger with no epsilon and no division rounding.
        private readonly struct R30ExactPoint
        {
            internal readonly BigInteger X, Y, Z;
            internal R30ExactPoint(BigInteger x, BigInteger y, BigInteger z) { X = x; Y = y; Z = z; }
            internal bool Zero => X.IsZero && Y.IsZero && Z.IsZero;
            internal static R30ExactPoint From(Vector3 p) => new R30ExactPoint(Exact(p.x), Exact(p.y), Exact(p.z));
            internal static BigInteger Exact(float v)
            {
                if (!R30Finite(v)) throw new InvalidDataException("Nonfinite exact predicate coordinate.");
                uint bits = BitConverter.ToUInt32(BitConverter.GetBytes(v), 0); int exponent = (int)((bits >> 23) & 255);
                BigInteger mantissa = bits & 0x7fffff;
                if (exponent != 0) mantissa = (mantissa + (1 << 23)) << (exponent - 1);
                return (bits & 0x80000000) == 0 ? mantissa : -mantissa;
            }
            public static R30ExactPoint operator +(R30ExactPoint a, R30ExactPoint b) => new R30ExactPoint(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
            public static R30ExactPoint operator -(R30ExactPoint a, R30ExactPoint b) => new R30ExactPoint(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
            internal static R30ExactPoint Cross(R30ExactPoint a, R30ExactPoint b) => new R30ExactPoint(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
            internal static BigInteger Dot(R30ExactPoint a, R30ExactPoint b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
            internal BigInteger Axis(int i) => i == 0 ? X : i == 1 ? Y : Z;
        }
        private static R30ExactPoint R30ExactWorld(Vector3 local, Matrix4x4 source, Matrix4x4 basis)
        {
            R30ExactPoint Transform(R30ExactPoint p, Matrix4x4 matrix, int scaleBits)
            {
                BigInteger Coordinate(int row) => R30ExactPoint.Exact(matrix[row, 0]) * p.X +
                    R30ExactPoint.Exact(matrix[row, 1]) * p.Y + R30ExactPoint.Exact(matrix[row, 2]) * p.Z +
                    (R30ExactPoint.Exact(matrix[row, 3]) << scaleBits);
                return new R30ExactPoint(Coordinate(0), Coordinate(1), Coordinate(2));
            }
            return Transform(Transform(R30ExactPoint.From(local), source, 149), basis, 298);
        }

        private readonly struct R30Ratio : IComparable<R30Ratio>
        {
            private readonly BigInteger numerator, denominator;
            internal R30Ratio(BigInteger n, BigInteger d)
            { if (d.IsZero) throw new InvalidDataException("Exact slice denominator is zero."); numerator = d.Sign < 0 ? -n : n; denominator = BigInteger.Abs(d); }
            public int CompareTo(R30Ratio other) => (numerator * other.denominator).CompareTo(other.numerator * denominator);
        }
        private static bool R30Slice(R30ExactPoint[] triangle, R30ExactPoint planePoint,
            R30ExactPoint planeNormal, R30ExactPoint direction, out R30Ratio lo, out R30Ratio hi)
        {
            var distances = new BigInteger[3]; var projected = new BigInteger[3]; bool negative = false, positive = false;
            for (int i = 0; i < 3; i++)
            {
                distances[i] = R30ExactPoint.Dot(planeNormal, triangle[i] - planePoint);
                projected[i] = R30ExactPoint.Dot(direction, triangle[i]);
                negative |= distances[i].Sign < 0; positive |= distances[i].Sign > 0;
            }
            lo = hi = default;
            // A shared edge or point is not proper penetration into both triangle interiors.
            if (!negative || !positive) return false;
            var values = new List<R30Ratio>(3);
            for (int i = 0; i < 3; i++)
            {
                int j = (i + 1) % 3;
                if (distances[i].IsZero) values.Add(new R30Ratio(projected[i], BigInteger.One));
                if (distances[i].Sign * distances[j].Sign < 0)
                    values.Add(new R30Ratio(projected[i] * distances[j] - projected[j] * distances[i], distances[j] - distances[i]));
            }
            if (values.Count < 2) throw new InvalidDataException("Exact interior plane slice has fewer than two endpoints.");
            lo = hi = values[0];
            foreach (R30Ratio value in values) { if (value.CompareTo(lo) < 0) lo = value; if (value.CompareTo(hi) > 0) hi = value; }
            return true;
        }
        private static int R30Intersection(R30ContactTriangle ta, R30ContactTriangle tb, Vector3[] vertices)
        {
            var a = new[] { R30ExactPoint.From(vertices[ta.A]), R30ExactPoint.From(vertices[ta.B]), R30ExactPoint.From(vertices[ta.C]) };
            var b = new[] { R30ExactPoint.From(vertices[tb.A]), R30ExactPoint.From(vertices[tb.B]), R30ExactPoint.From(vertices[tb.C]) };
            R30ExactPoint na = R30ExactPoint.Cross(a[1] - a[0], a[2] - a[0]), nb = R30ExactPoint.Cross(b[1] - b[0], b[2] - b[0]);
            if (na.Zero || nb.Zero) return 0;
            R30ExactPoint direction = R30ExactPoint.Cross(na, nb);
            if (direction.Zero)
                return R30ExactPoint.Dot(na, b[0] - a[0]).IsZero && R30CoplanarArea(a, b, na) ? 2 : 0;
            if (!R30Slice(a, b[0], nb, direction, out R30Ratio alo, out R30Ratio ahi) ||
                !R30Slice(b, a[0], na, direction, out R30Ratio blo, out R30Ratio bhi)) return 0;
            R30Ratio lower = alo.CompareTo(blo) > 0 ? alo : blo, upper = ahi.CompareTo(bhi) < 0 ? ahi : bhi;
            return lower.CompareTo(upper) < 0 ? 1 : 0;
        }
        private static bool R30CoplanarArea(R30ExactPoint[] a, R30ExactPoint[] b, R30ExactPoint normal)
        {
            int drop = !normal.X.IsZero ? 0 : !normal.Y.IsZero ? 1 : 2, x = (drop + 1) % 3, y = (drop + 2) % 3;
            // Exact 2D separating axes of both convex triangles. Strict interval overlap
            // distinguishes positive-area overlap from an allowed shared edge/point.
            foreach (R30ExactPoint[] triangle in new[] { a, b }) for (int i = 0; i < 3; i++)
            {
                R30ExactPoint p = triangle[i], q = triangle[(i + 1) % 3];
                BigInteger nx = q.Axis(y) - p.Axis(y), ny = p.Axis(x) - q.Axis(x);
                if (nx.IsZero && ny.IsZero) continue;
                BigInteger amin = nx * a[0].Axis(x) + ny * a[0].Axis(y), amax = amin;
                BigInteger bmin = nx * b[0].Axis(x) + ny * b[0].Axis(y), bmax = bmin;
                for (int k = 1; k < 3; k++)
                {
                    BigInteger av = nx * a[k].Axis(x) + ny * a[k].Axis(y), bv = nx * b[k].Axis(x) + ny * b[k].Axis(y);
                    amin = BigInteger.Min(amin, av); amax = BigInteger.Max(amax, av);
                    bmin = BigInteger.Min(bmin, bv); bmax = BigInteger.Max(bmax, bv);
                }
                if (amax <= bmin || bmax <= amin) return false;
            }
            return true;
        }
        private static double R30Area(Vector3 a, Vector3 b, Vector3 c)
        {
            double x = (double)b.x - a.x, y = (double)b.y - a.y, z = (double)b.z - a.z;
            double u = (double)c.x - a.x, v = (double)c.y - a.y, w = (double)c.z - a.z;
            double nx = y * w - z * v, ny = z * u - x * w, nz = x * v - y * u;
            return Math.Sqrt(nx * nx + ny * ny + nz * nz) * .5;
        }
        private static double R30Distance(Vector3 a, Vector3 b)
        { double x = (double)a.x - b.x, y = (double)a.y - b.y, z = (double)a.z - b.z; return Math.Sqrt(x * x + y * y + z * z); }
        private static float[] R30Flat(Matrix4x4 matrix)
        { var values = new float[16]; for (int r = 0; r < 4; r++) for (int c = 0; c < 4; c++) values[r * 4 + c] = matrix[r, c]; return values; }
        private static void R30WriteVectors(string path, Vector3[] values)
        { using (var writer = new BinaryWriter(new FileStream(path, FileMode.CreateNew))) foreach (Vector3 v in values) { writer.Write(v.x); writer.Write(v.y); writer.Write(v.z); } }
        private static void R30WriteInts(string path, IEnumerable<int> values)
        { using (var writer = new BinaryWriter(new FileStream(path, FileMode.CreateNew))) foreach (int value in values) writer.Write(value); }
    }
}
