#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.Rendering;

namespace Dvoroviki.ImpulseRuntime.Editor
{
    public static partial class ImpulseNeutralFullCornerProof
    {
        public const string Repair30ContractSha = "d5e181089fb83baa3d847b28ba17c9bdc84ce877dc08688a1530aa66663c7ca7";
        public const string Repair30Schema = "HOME29_REPAIR30_CANONICAL_1";
        [Serializable] public sealed class Repair30Pin
        {
            public string path = string.Empty, sha256 = string.Empty;
            public long bytes;
        }
        [Serializable] public sealed class Repair30CanonicalInputs
        {
            // Exact late-bound copies under the isolated Art/Home29/Repair30 bundle.
            public Repair30Pin Contract = new Repair30Pin(), Manifest = new Repair30Pin(),
                Arrays = new Repair30Pin(), Triangulation = new Repair30Pin(),
                NormalManifest = new Repair30Pin(), NormalStream = new Repair30Pin(),
                Mapping = new Repair30Pin(), Delivery = new Repair30Pin(), Fbx = new Repair30Pin(),
                HairMask = new Repair30Pin(), HairMaskProvenance = new Repair30Pin(), Disposition = new Repair30Pin(),
                TriangleMap = new Repair30Pin(), TriangleProof = new Repair30Pin(), TriangleAuthority = new Repair30Pin();
            public string ExpectedSourceRoot = string.Empty, ExpectedImportedRoot = string.Empty;
            public Matrix4x4 SourceWorldToUnityWorld;
        }
        [Serializable] public sealed class Repair30Correspondence
        {
            public string schema = "C08_REPAIR30_ACTUAL_UNITY_CORNERS_1";
            public string contract_sha256 = Repair30ContractSha;
            public Repair30MeshCorrespondence[] meshes = Array.Empty<Repair30MeshCorrespondence>();
        }
        [Serializable] public sealed class Repair30MeshCorrespondence
        {
            public int id;
            public string name = string.Empty;
            public Repair30SubmeshCorrespondence[] submeshes = Array.Empty<Repair30SubmeshCorrespondence>();
            public float maximum_position_error_m, maximum_world_normal_readback_error;
        }
        [Serializable] public sealed class Repair30SubmeshCorrespondence
        { public int[] canonical_corners = Array.Empty<int>(); }
        [Serializable] private sealed class R30HairMask
        {
            public string schema = string.Empty, producer_contract_sha256 = string.Empty, source_name = string.Empty, dtype = string.Empty;
            public int contract_revision, canonical_mesh_id, corners, components;
            public Repair30Pin accepted_source_npz = new Repair30Pin(), actual_canonical_npz = new Repair30Pin(), mask = new Repair30Pin();
            public R30IdentityArray[] identity_arrays = Array.Empty<R30IdentityArray>();
        }
        [Serializable] private sealed class R30IdentityArray
        { public string array = string.Empty, sha256 = string.Empty; public long bytes; }
        [Serializable] private sealed class R30Contract
        { public string schema = string.Empty, normal_space = string.Empty; public int contract_revision; }
        [Serializable] private sealed class R30Delivery
        {
            public string schema = string.Empty, state = string.Empty;
            public int contract_revision;
            public Repair30Pin root_disposition = new Repair30Pin(), export_triangle_map = new Repair30Pin(),
                export_triangle_proof = new Repair30Pin(), export_representation_authority = new Repair30Pin();
            public Repair30Pin contract = new Repair30Pin(), fbx = new Repair30Pin(),
                mesh_manifest = new Repair30Pin(), canonical_arrays = new Repair30Pin(), triangulation = new Repair30Pin(),
                normal_stream = new Repair30Pin(), repair_mapping = new Repair30Pin();
        }
        [Serializable] private sealed class R30TriangleTransport
        {
            public string schema = string.Empty;
            public int contract_revision;
            public Repair30Pin canonical_contract = new Repair30Pin(), exported_fbx = new Repair30Pin(),
                canonical_manifest = new Repair30Pin(), canonical_arrays = new Repair30Pin(), canonical_triangulation = new Repair30Pin();
            public R30TransportRow[] rows = Array.Empty<R30TransportRow>();
            public R30TransportConvention array_convention = new R30TransportConvention();
        }
        [Serializable] private sealed class R30TransportConvention
        {
            public string export_triangle_t_to_canonical_triangle = string.Empty,
                export_triangle_t_to_canonical_polygon = string.Empty,
                export_corner_3t_plus_k_to_canonical_corner = string.Empty,
                export_corner_3t_plus_k_to_canonical_vertex = string.Empty, export_triangle_t_to_material = string.Empty;
        }
        [Serializable] private sealed class R30TransportRow
        {
            public int id, triangles, triangle_corners, canonical_polygons, canonical_corners;
            public long FBX_geometry_id, FBX_model_id;
            public string name = string.Empty, source_name = string.Empty, positions_normals_all_UVs_materials = string.Empty,
                winding = string.Empty, triangle_coverage = string.Empty;
        }
        [Serializable] private sealed class R30TriangleProof
        {
            public string state = string.Empty, protected_tree_hash = string.Empty;
            public int models, triangles;
            public Repair30Pin fbx = new Repair30Pin(), export_triangle_map = new Repair30Pin();
            public R30TransportRow[] meshes = Array.Empty<R30TransportRow>();
        }
        [Serializable] private sealed class R30Manifest
        {
            public string schema = string.Empty, normal_space = string.Empty, root = string.Empty;
            public int contract_revision;
            public Repair30Pin contract = new Repair30Pin(), canonical_arrays = new Repair30Pin(), repair_mapping = new Repair30Pin();
            public R30Mesh[] meshes = Array.Empty<R30Mesh>();
        }
        [Serializable] private sealed class R30Mesh
        {
            public int id, vertices, loops, polygons, triangles;
            public string name = string.Empty, source_name = string.Empty, parent = string.Empty;
            public string[] uv_layers = Array.Empty<string>(), materials = Array.Empty<string>();
            public float[] matrix_world_row_major_16 = Array.Empty<float>();
        }
        [Serializable] private sealed class R30Normals
        {
            public string schema = string.Empty, normal_space = string.Empty;
            public int contract_revision;
            public Repair30Pin contract = new Repair30Pin(), canonical_arrays = new Repair30Pin(),
                mesh_manifest = new Repair30Pin(), repair_mapping = new Repair30Pin(), stream = new Repair30Pin();
            public R30NormalRow[] meshes = Array.Empty<R30NormalRow>();
        }
        [Serializable] private sealed class R30NormalRow
        { public int id, corners; public long offset_bytes, bytes; public string name = string.Empty, sha256 = string.Empty; }
        [Serializable] private sealed class R30Mapping
        {
            public string schema = string.Empty;
            public int contract_revision, old_vertex_count, new_vertex_count;
            public int[] protected_normal_source_corner_by_new_corner = Array.Empty<int>();
            public int[] new_patch_polygon_ids = Array.Empty<int>(), fixed_boundary_vertex_ids = Array.Empty<int>();
            public R30Range[] vertex_identity_ranges = Array.Empty<R30Range>(),
                polygon_identity_ranges = Array.Empty<R30Range>(), corner_identity_ranges = Array.Empty<R30Range>();
            public R30Corner[] new_corner_lineage = Array.Empty<R30Corner>();
        }
        [Serializable] private sealed class R30Range { public int old_start, new_start, count; }
        [Serializable] private sealed class R30Corner
        {
            public int new_corner_id, new_polygon_id, new_vertex_id, source_polygon_id;
            public int[] source_corner_ids = Array.Empty<int>(), source_vertex_ids = Array.Empty<int>();
            public double[] barycentric = Array.Empty<double>();
            public double plane_error_m;
        }

        // Caller pins actual FBX and producer READY before entering; this method verifies
        // the canonical sidecars and derives correspondence from the actual imported mesh.
        public static IReadOnlyDictionary<string, Mesh> BuildRepair30Canonical(GameObject raw,
            Repair30CanonicalInputs input, IReadOnlyDictionary<Material, string> importedIdentities, string evidenceDirectory, out Repair30Correspondence correspondence, bool armfix31 = false)
        {
            if (raw == null || input == null || !BitConverter.IsLittleEndian)
                throw new ArgumentException("Repair30 canonical input missing.");
            foreach (Repair30Pin pin in new[] { input.Contract, input.Manifest, input.Arrays,
                input.Triangulation, input.NormalManifest, input.NormalStream, input.Mapping, input.Delivery, input.Fbx, input.HairMask, input.HairMaskProvenance, input.Disposition }) R30VerifyPin(pin, armfix31);
            if (input.Contract.sha256 != Repair30ContractSha || string.IsNullOrWhiteSpace(input.ExpectedSourceRoot) ||
                string.IsNullOrWhiteSpace(input.ExpectedImportedRoot) || raw.name != input.ExpectedImportedRoot)
                throw new InvalidDataException("Repair30 contract/root binding differs.");
            R30Delivery delivery = R30Json<R30Delivery>(input.Delivery.path);
            if (delivery == null || delivery.schema != "HOME29_REPAIR30_DELIVERY_1" || delivery.contract_revision != 1 ||
                (armfix31 ? delivery.state != "ARMFIX31_POSE_EXPORTED_CURRENT_VISUAL_AND_NORMAL_CONSUMER_REQUIRED" :
                    delivery.state != "GEOMETRY_VALID_CANONICAL_NORMAL_RESTORE_REQUIRED" &&
                    delivery.state != "CANONICAL_TRIANGLE_EXPORT_VALID_CURRENT_CONSUMER_REQUIRED"))
                throw new InvalidDataException("Actual Repair30 delivery is missing.");
            if (armfix31 && (input.Disposition.sha256 != "059a99a21b162b9c4eafded74eebccea50d545ac481b9d41070d54a462cd4e30" ||
                input.TriangleAuthority.sha256 != input.Disposition.sha256 ||
                input.Fbx.sha256 != "b1d50f92007fb70270f506f1c62749859c51f843d3619927c91073665f4d3ea9"))
                throw new InvalidDataException("Armfix31 current pose/method authority differs.");
            R30SamePin(delivery.root_disposition, input.Disposition);
            R30SamePin(delivery.contract, input.Contract); R30SamePin(delivery.fbx, input.Fbx);
            R30SamePin(delivery.mesh_manifest, input.Manifest); R30SamePin(delivery.canonical_arrays, input.Arrays);
            R30SamePin(delivery.triangulation, input.Triangulation); R30SamePin(delivery.normal_stream, input.NormalManifest);
            R30SamePin(delivery.repair_mapping, input.Mapping);
            R30Contract contract = JsonUtility.FromJson<R30Contract>(File.ReadAllText(input.Contract.path));
            R30Manifest manifest = R30Json<R30Manifest>(input.Manifest.path);
            R30Normals normals = R30Json<R30Normals>(input.NormalManifest.path);
            R30Mapping mapping = R30Json<R30Mapping>(input.Mapping.path);
            if (contract == null || contract.schema != Repair30Schema || contract.contract_revision != 1 ||
                contract.normal_space != "SOURCE_OBJECT_LOCAL" || manifest == null ||
                manifest.schema != "HOME29_REPAIR30_MANIFEST_1" || manifest.contract_revision != 1 ||
                manifest.normal_space != contract.normal_space || manifest.root != input.ExpectedSourceRoot ||
                normals == null || normals.schema != "HOME29_REPAIR30_NORMAL_STREAM_1" ||
                normals.contract_revision != 1 || normals.normal_space != contract.normal_space ||
                mapping == null || mapping.schema != "HOME29_REPAIR30_MAPPING_1" || mapping.contract_revision != 1 ||
                manifest.meshes.Length != 26 || normals.meshes.Length != manifest.meshes.Length)
                throw new InvalidDataException("Repair30 schema/revision differs.");
            if (armfix31 || delivery.state == "CANONICAL_TRIANGLE_EXPORT_VALID_CURRENT_CONSUMER_REQUIRED")
                R30ValidateTriangleTransport(input, delivery, manifest, armfix31);
            R30SamePin(manifest.contract, input.Contract); R30SamePin(manifest.canonical_arrays, input.Arrays);
            R30SamePin(manifest.repair_mapping, input.Mapping); R30SamePin(normals.contract, input.Contract);
            R30SamePin(normals.canonical_arrays, input.Arrays); R30SamePin(normals.mesh_manifest, input.Manifest);
            R30SamePin(normals.repair_mapping, input.Mapping); R30SamePin(normals.stream, input.NormalStream);
            R30Matrix(input.SourceWorldToUnityWorld);
            MeshRenderer[] renderers = raw.GetComponentsInChildren<MeshRenderer>(true);
            if (renderers.Length != manifest.meshes.Length) throw new InvalidDataException("Repair30 mesh inventory differs.");
            var prepared = new Dictionary<string, Mesh>(StringComparer.Ordinal);
            var ids = new HashSet<int>(); long streamOffset = 0; int bodyCount = 0;
            correspondence = new Repair30Correspondence { meshes = new Repair30MeshCorrespondence[manifest.meshes.Length] };
            try
            {
                using (ZipArchive arrays = ZipFile.OpenRead(input.Arrays.path))
                using (ZipArchive triangles = ZipFile.OpenRead(input.Triangulation.path))
                using (FileStream stream = File.OpenRead(input.NormalStream.path))
                for (int i = 0; i < manifest.meshes.Length; i++)
                {
                    R30Mesh row = manifest.meshes[i]; R30NormalRow normalRow = normals.meshes[i];
                    if (row == null || normalRow == null || row.id < 0 || !ids.Add(row.id) ||
                        prepared.ContainsKey(row.name) || row.vertices <= 0 || row.loops <= 0 || row.polygons <= 0 || row.triangles <= 0 ||
                        row.uv_layers.Length < 1 || row.uv_layers.Length > 2 || row.materials.Length == 0 ||
                        normalRow.id != row.id || normalRow.name != row.name || normalRow.corners != row.loops ||
                        normalRow.offset_bytes != streamOffset || normalRow.bytes != checked((long)row.loops * 12))
                        throw new InvalidDataException("Repair30 mesh/normal cardinality differs.");
                    byte[] normalBytes = R30Npy(arrays, row.id + "_normals.npy", "<f4", row.loops, 3);
                    byte[] streamBytes = new byte[normalBytes.Length]; int filled = 0;
                    while (filled < streamBytes.Length)
                    { int n = stream.Read(streamBytes, filled, streamBytes.Length - filled); if (n == 0) throw new EndOfStreamException(); filled += n; }
                    for (int b = 0; b < normalBytes.Length; b++)
                        if (normalBytes[b] != streamBytes[b]) throw new InvalidDataException("Canonical NPZ/normal stream differs.");
                    using (var sha = SHA256.Create())
                        if (BitConverter.ToString(sha.ComputeHash(streamBytes)).Replace("-", "").ToLowerInvariant() != normalRow.sha256)
                            throw new InvalidDataException("Normal stream row pin differs.");
                    streamOffset += normalRow.bytes;
                    if (row.source_name == "Impulse_Base") { R30ValidateMapping(mapping, row); bodyCount++; }
                    MeshRenderer renderer = UniqueRenderer(renderers, row.name);
                    byte[]? restoredMask = row.source_name == "HAIR_Reference_Mesh" ? R30ReadAcceptedHairMask(arrays, row, input) : null;
                    prepared.Add(row.name, R30Adapt(arrays, triangles, row, normalBytes, renderer,
                        input.SourceWorldToUnityWorld, restoredMask, importedIdentities, evidenceDirectory, out correspondence.meshes[i]));
                }
                if (streamOffset != input.NormalStream.bytes || bodyCount != 1)
                    throw new InvalidDataException("Repair30 stream/body inventory differs.");
                return prepared;
            }
            catch { foreach (Mesh mesh in prepared.Values) UnityEngine.Object.DestroyImmediate(mesh); throw; }
        }

        private static void R30ValidateTriangleTransport(Repair30CanonicalInputs input, R30Delivery delivery, R30Manifest manifest, bool armfix31 = false)
        {
            R30VerifyPin(input.TriangleMap, armfix31); R30VerifyPin(input.TriangleProof, armfix31); R30VerifyPin(input.TriangleAuthority, armfix31);
            R30SamePin(delivery.export_triangle_map, input.TriangleMap);
            R30SamePin(delivery.export_triangle_proof, input.TriangleProof);
            R30SamePin(delivery.export_representation_authority, input.TriangleAuthority);
            R30TriangleTransport transport = R30Json<R30TriangleTransport>(input.TriangleMap.path);
            R30TriangleProof proof = JsonUtility.FromJson<R30TriangleProof>(File.ReadAllText(input.TriangleProof.path));
            if (transport == null || transport.schema != "HOME29_REPAIR30_TRIANGLE_TRANSPORT_1" || transport.contract_revision != 1 ||
                transport.rows == null || transport.rows.Length != manifest.meshes.Length || transport.array_convention == null ||
                proof == null || proof.state != "ACTUAL_SERIALIZED_CANONICAL_TRIANGLES_AND_ATTRIBUTES_EXACT" ||
                proof.models != manifest.meshes.Length || proof.meshes == null || proof.meshes.Length != manifest.meshes.Length ||
                !ImpulseNeutralBinding.IsLowerSha256(proof.protected_tree_hash))
                throw new InvalidDataException("Actual triangle transport proof is incomplete.");
            R30SamePin(transport.canonical_contract, input.Contract); R30SamePin(transport.exported_fbx, input.Fbx);
            R30SamePin(transport.canonical_manifest, input.Manifest); R30SamePin(transport.canonical_arrays, input.Arrays);
            R30SamePin(transport.canonical_triangulation, input.Triangulation); R30SamePin(proof.fbx, input.Fbx);
            R30SamePin(proof.export_triangle_map, input.TriangleMap);
            R30TransportConvention convention = transport.array_convention;
            if (convention.export_triangle_t_to_canonical_triangle != "IDENTITY_0_TO_T_MINUS1" ||
                convention.export_triangle_t_to_canonical_polygon != "triangle_polygons[t]" ||
                convention.export_corner_3t_plus_k_to_canonical_corner != "triangle_corners[t,k]" ||
                convention.export_corner_3t_plus_k_to_canonical_vertex != "triangle_vertices[t,k]" ||
                convention.export_triangle_t_to_material != "triangle_materials[t]; semantic name from canonical_manifest.meshes[id].materials")
                throw new InvalidDataException("Triangle transport convention differs from preserved canonical arrays.");
            var geometryIds = new HashSet<long>(); var modelIds = new HashSet<long>(); var ids = new HashSet<int>();
            int total = 0;
            for (int i = 0; i < manifest.meshes.Length; i++)
            {
                R30Mesh canonical = manifest.meshes[i]; R30TransportRow map = transport.rows[i], measured = proof.meshes[i];
                if (canonical == null || map == null || measured == null || !ids.Add(canonical.id) ||
                    map.id != canonical.id || measured.id != canonical.id || map.name != canonical.name || measured.name != canonical.name ||
                    map.source_name != canonical.source_name || map.canonical_polygons != canonical.polygons || map.canonical_corners != canonical.loops ||
                    map.FBX_geometry_id == 0 || map.FBX_model_id == 0 || !geometryIds.Add(map.FBX_geometry_id) || !modelIds.Add(map.FBX_model_id))
                    throw new InvalidDataException("Triangle transport object/canonical identity differs.");
                foreach (R30TransportRow row in new[] { map, measured })
                    if (row.triangles != canonical.triangles || row.triangle_corners != checked(canonical.triangles * 3) ||
                        row.positions_normals_all_UVs_materials != "EXACT" || row.winding != "EXACT_CANONICAL_ORDER" ||
                        row.triangle_coverage != "BIJECTIVE_IDENTITY_0_TO_T_MINUS1")
                        throw new InvalidDataException("Serialized triangle/attribute/winding coverage is not exact: " + canonical.name);
                total = checked(total + canonical.triangles);
            }
            if (total != proof.triangles) throw new InvalidDataException("Current FBX triangle total differs.");
            // This validates pinned producer evidence only. The existing actual Unity triangle,
            // normal/UV/material, persisted geometry and shader gates below are still mandatory.
        }

        private static byte[] R30ReadAcceptedHairMask(ZipArchive arrays, R30Mesh row, Repair30CanonicalInputs input)
        {
            R30HairMask proof = R30Json<R30HairMask>(input.HairMaskProvenance.path);
            if (proof == null || proof.schema != "C08_REPAIR30_ACCEPTED_HAIR_MASK_1" || proof.contract_revision != 1 ||
                proof.producer_contract_sha256 != Repair30ContractSha || proof.source_name != row.source_name ||
                proof.canonical_mesh_id != row.id || proof.corners != row.loops || proof.components != 2 || proof.dtype != "<f4" ||
                row.uv_layers.Length != 1 || proof.accepted_source_npz.sha256 != "d095ce480a62dee789b9f628441c28b5982b9e9b6025d8f541eace3beb6d1c15")
                throw new InvalidDataException("Accepted hair mask provenance differs.");
            R30SamePin(proof.actual_canonical_npz, input.Arrays); R30SamePin(proof.mask, input.HairMask);
            var required = new HashSet<string>(StringComparer.Ordinal);
            foreach (string suffix in new[] { "co", "loops", "starts", "sizes", "material_indices", "uv0" }) required.Add(row.id + "_" + suffix + ".npy");
            if (proof.identity_arrays.Length != required.Count) throw new InvalidDataException("Hair identity proof incomplete.");
            foreach (R30IdentityArray item in proof.identity_arrays)
            {
                if (!required.Remove(item.array)) throw new InvalidDataException("Hair identity member duplicated/unexpected.");
                ZipArchiveEntry member = arrays.GetEntry(item.array) ?? throw new InvalidDataException("Hair identity member missing.");
                using (var sha = SHA256.Create()) using (Stream stream = member.Open())
                    if (member.Length != item.bytes || BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant() != item.sha256)
                        throw new InvalidDataException("Actual hair geometry/topology/UV0 differs from accepted mask corner space.");
            }
            byte[] mask = File.ReadAllBytes(input.HairMask.path);
            if (mask.Length != checked(row.loops * 8)) throw new InvalidDataException("Accepted hair mask size differs.");
            return mask;
        }

        private static T R30Json<T>(string path)
        {
            string text = File.ReadAllText(path);
            if (Regex.Matches(text, "\"contract_revision\"\\s*:").Count != 1 ||
                !Regex.IsMatch(text, "\"contract_revision\"\\s*:\\s*1\\s*[,}]"))
                throw new InvalidDataException("Producer revision must be JSON integer 1, not a coerced string.");
            return JsonUtility.FromJson<T>(text);
        }

        private static void R30VerifyPin(Repair30Pin pin, bool armfix31 = false)
        {
            if (pin == null || !ImpulseNeutralBinding.IsLowerSha256(pin.sha256) || pin.bytes <= 0 ||
                !Path.IsPathRooted(pin.path)) throw new InvalidDataException("Repair30 file pin missing.");
            string bundle = Path.GetFullPath(Path.Combine(Application.dataPath, (armfix31 ? ImpulseNeutralProductionPrefab.Armfix31Root : ImpulseNeutralProductionPrefab.Repair30Root).Substring(7)));
            string path = Path.GetFullPath(pin.path);
            if (!path.StartsWith(bundle + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new IOException("Repair30 input leaves isolated bundle.");
            FileInfo file = new FileInfo(path);
            if (!file.Exists || file.Length != pin.bytes || (file.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Repair30 file missing or changed.");
            for (DirectoryInfo? parent = file.Directory; parent != null; parent = parent.Parent)
                if ((parent.Attributes & FileAttributes.ReparsePoint) != 0) throw new IOException("Repair30 reparse ancestor.");
            if (HashFile(path) != pin.sha256) throw new IOException("Repair30 file digest differs.");
        }
        private static void R30SamePin(Repair30Pin link, Repair30Pin actual)
        {
            // Producer paths name its source bundle; staged copies have the same bytes.
            if (link == null || link.sha256 != actual.sha256 || link.bytes != actual.bytes ||
                Path.GetFileName(link.path) != Path.GetFileName(actual.path))
                throw new InvalidDataException("Repair30 sidecar linkage differs.");
        }
        private static byte[] R30Npy(ZipArchive archive, string name, string dtype, int rows, int components)
        {
            int matches = 0; foreach (ZipArchiveEntry item in archive.Entries) if (item.FullName == name) matches++;
            if (matches != 1) throw new InvalidDataException("Duplicate or absent canonical NPZ member.");
            ZipArchiveEntry entry = archive.GetEntry(name)!;
            using (var reader = new BinaryReader(entry.Open()))
            {
                byte[] magic = reader.ReadBytes(6);
                if (magic.Length != 6 || magic[0] != 0x93 || System.Text.Encoding.ASCII.GetString(magic, 1, 5) != "NUMPY")
                    throw new InvalidDataException("Canonical NPY magic differs.");
                byte major = reader.ReadByte(); reader.ReadByte();
                int length = major == 1 ? reader.ReadUInt16() : major == 2 || major == 3 ? reader.ReadInt32() : -1;
                if (length <= 0 || length > 4096) throw new InvalidDataException("Canonical NPY header size differs.");
                string header = System.Text.Encoding.ASCII.GetString(reader.ReadBytes(length));
                Match shape = Regex.Match(header, @"['"" ]shape['"" ]\s*:\s*\(([^)]*)\)");
                string expected = components == 1 ? rows + "," : rows + "," + components + ",";
                string actual = shape.Success ? Regex.Replace(shape.Groups[1].Value, @"\s", "") : "";
                if (components > 1 && !actual.EndsWith(",", StringComparison.Ordinal)) actual += ",";
                if (!header.Contains("'descr': '" + dtype + "'") || !header.Contains("'fortran_order': False") || actual != expected)
                    throw new InvalidDataException("Canonical NPY exact dtype/shape differs: " + name);
                int count = checked(rows * components * 4); byte[] data = reader.ReadBytes(count);
                if (data.Length != count || reader.Read() != -1) throw new InvalidDataException("Canonical NPY payload differs.");
                return data;
            }
        }
        private static int R30I(byte[] bytes, int i) => BitConverter.ToInt32(bytes, checked(i * 4));
        private static Vector3 R30V3(byte[] bytes, int i) => new Vector3(
            BitConverter.ToSingle(bytes, checked(i * 12)), BitConverter.ToSingle(bytes, checked(i * 12 + 4)), BitConverter.ToSingle(bytes, checked(i * 12 + 8)));
        private static Vector2 R30V2(byte[] bytes, int i) => new Vector2(BitConverter.ToSingle(bytes, checked(i * 8)), BitConverter.ToSingle(bytes, checked(i * 8 + 4)));
        private static bool R30Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
        private static void R30Vector(Vector3 v)
        { if (!R30Finite(v.x) || !R30Finite(v.y) || !R30Finite(v.z)) throw new InvalidDataException("Nonfinite canonical vector."); }
        private static void R30Matrix(Matrix4x4 m)
        {
            for (int i = 0; i < 16; i++) if (!R30Finite(m[i])) throw new InvalidDataException("Nonfinite canonical matrix.");
            if (m.m30 != 0 || m.m31 != 0 || m.m32 != 0 || m.m33 != 1 || !R30Finite(m.determinant) || Mathf.Abs(m.determinant) < 1e-12f)
                throw new InvalidDataException("Canonical matrix is not invertible affine.");
        }
        private static void R30ValidateMapping(R30Mapping map, R30Mesh row)
        {
            if (map.old_vertex_count <= 0 || map.new_vertex_count != row.vertices ||
                map.protected_normal_source_corner_by_new_corner.Length != row.loops)
                throw new InvalidDataException("Repair mapping canonical cardinality differs.");
            foreach (R30Range range in map.vertex_identity_ranges)
                if (range.old_start < 0 || range.new_start < 0 || range.count <= 0 ||
                    (long)range.old_start + range.count > map.old_vertex_count || (long)range.new_start + range.count > row.vertices)
                    throw new InvalidDataException("Repair vertex identity range invalid.");
            var lineage = new HashSet<int>();
            foreach (R30Corner corner in map.new_corner_lineage)
            {
                if (corner.new_corner_id < 0 || corner.new_corner_id >= row.loops || !lineage.Add(corner.new_corner_id) ||
                    corner.new_polygon_id < 0 || corner.new_polygon_id >= row.polygons || corner.new_vertex_id < 0 || corner.new_vertex_id >= row.vertices ||
                    corner.source_polygon_id < 0 || corner.source_corner_ids.Length != 3 || corner.source_vertex_ids.Length != 3 || corner.barycentric.Length != 3 ||
                    double.IsNaN(corner.plane_error_m) || double.IsInfinity(corner.plane_error_m) || corner.plane_error_m < 0)
                    throw new InvalidDataException("Repair corner provenance invalid.");
                double sum = 0; foreach (double value in corner.barycentric)
                { if (double.IsNaN(value) || double.IsInfinity(value)) throw new InvalidDataException("Repair barycentric is nonfinite."); sum += value; }
                if (Math.Abs(sum - 1) > 1e-6) throw new InvalidDataException("Repair barycentric sum differs.");
            }
            for (int c = 0; c < row.loops; c++)
                if (map.protected_normal_source_corner_by_new_corner[c] < -1 ||
                    (map.protected_normal_source_corner_by_new_corner[c] == -1 && !lineage.Contains(c)))
                    throw new InvalidDataException("New canonical corner lacks explicit lineage.");
        }

        private static Mesh R30Adapt(ZipArchive arrays, ZipArchive triangles, R30Mesh row,
            byte[] normalBytes, MeshRenderer renderer, Matrix4x4 basis, byte[]? restoredHairMask, IReadOnlyDictionary<Material, string> importedIdentities, string evidenceDirectory, out Repair30MeshCorrespondence proof)
        {
            Mesh? raw = renderer.GetComponent<MeshFilter>()?.sharedMesh;
            if (raw == null) throw new InvalidDataException("Repair30 imported mesh missing.");
            Matrix4x4 actualMatrix = renderer.transform.localToWorldMatrix; R30Matrix(actualMatrix);
            if (row.matrix_world_row_major_16.Length != 16) throw new InvalidDataException("Source matrix flat16 missing.");
            var sourceMatrix = new Matrix4x4();
            for (int r = 0; r < 4; r++) for (int c = 0; c < 4; c++) sourceMatrix[r, c] = row.matrix_world_row_major_16[r * 4 + c];
            R30Matrix(sourceMatrix);
            Matrix4x4 canonicalWorld = basis * sourceMatrix; R30Matrix(canonicalWorld);
            Matrix4x4 canonicalNormal = canonicalWorld.inverse.transpose;
            Matrix4x4 worldToLocalNormal = actualMatrix.transpose;
            Matrix4x4 readbackNormal = actualMatrix.inverse.transpose;
            byte[] co = R30Npy(arrays, row.id + "_co.npy", "<f4", row.vertices, 3);
            byte[] loops = R30Npy(arrays, row.id + "_loops.npy", "<i4", row.loops, 1);
            byte[] starts = R30Npy(arrays, row.id + "_starts.npy", "<i4", row.polygons, 1);
            byte[] sizes = R30Npy(arrays, row.id + "_sizes.npy", "<i4", row.polygons, 1);
            byte[] materials = R30Npy(arrays, row.id + "_material_indices.npy", "<i4", row.polygons, 1);
            byte[] uv = R30Npy(arrays, row.id + "_uv0.npy", "<f4", row.loops, 2);
            bool hasUv2 = row.uv_layers.Length == 2;
            byte[] uv2 = hasUv2 ? R30Npy(arrays, row.id + "_uv1.npy", "<f4", row.loops, 2) : restoredHairMask ?? Array.Empty<byte>();
            bool outputHasMask = hasUv2 || restoredHairMask != null;
            byte[] tc = R30Npy(triangles, row.id + "_triangle_corners.npy", "<i4", row.triangles, 3);
            byte[] tv = R30Npy(triangles, row.id + "_triangle_vertices.npy", "<i4", row.triangles, 3);
            byte[] tp = R30Npy(triangles, row.id + "_triangle_polygons.npy", "<i4", row.triangles, 1);
            byte[] tm = R30Npy(triangles, row.id + "_triangle_materials.npy", "<i4", row.triangles, 1);
            var cornerPolygon = new int[row.loops]; Array.Fill(cornerPolygon, -1);
            for (int polygon = 0; polygon < row.polygons; polygon++)
            {
                int first = R30I(starts, polygon), count = R30I(sizes, polygon), mat = R30I(materials, polygon);
                if (first < 0 || count < 3 || (long)first + count > row.loops || mat < 0 || mat >= row.materials.Length)
                    throw new InvalidDataException("Canonical polygon ranges/material invalid.");
                for (int c = first; c < first + count; c++)
                { if (cornerPolygon[c] != -1) throw new InvalidDataException("Overlapping canonical polygon ranges."); cornerPolygon[c] = polygon; }
            }
            var positions = new Vector3[row.loops]; var normals = new Vector3[row.loops];
            var tex = new Vector2[row.loops]; var mask = new Vector2[row.loops];
            for (int c = 0; c < row.loops; c++)
            {
                int v = R30I(loops, c); if (v < 0 || v >= row.vertices || cornerPolygon[c] < 0)
                    throw new InvalidDataException("Canonical corner vertex/polygon missing.");
                Vector3 point = R30V3(co, v), n = R30V3(normalBytes, c); R30Vector(point); R30Vector(n);
                if (Mathf.Abs(n.magnitude - 1) > 2e-5f) throw new InvalidDataException("Canonical normal is not a unit direction.");
                positions[c] = canonicalWorld.MultiplyPoint3x4(point);
                Vector3 worldNormal = canonicalNormal.MultiplyVector(n).normalized;
                normals[c] = worldToLocalNormal.MultiplyVector(worldNormal).normalized;
                R30Vector(positions[c]); R30Vector(normals[c]);
                if (MaximumDifference(readbackNormal.MultiplyVector(normals[c]).normalized, worldNormal) > NormalLimit)
                    throw new InvalidDataException("Canonical normal space conversion readback failed.");
                tex[c] = R30V2(uv, c); mask[c] = outputHasMask ? R30V2(uv2, c) : Vector2.zero;
                if (!R30Finite(tex[c].x) || !R30Finite(tex[c].y) || !R30Finite(mask[c].x) || !R30Finite(mask[c].y))
                    throw new InvalidDataException("Canonical UV is nonfinite.");
            }
            var buckets = new Dictionary<(long, long, long), List<int>>();
            var canonicalSeen = new bool[row.loops]; var polygonTriangles = new int[row.polygons];
            for (int t = 0; t < row.triangles; t++)
            {
                int polygon = R30I(tp, t), mat = R30I(tm, t);
                if (polygon < 0 || polygon >= row.polygons || mat != R30I(materials, polygon))
                    throw new InvalidDataException("Canonical triangle polygon/material differs.");
                polygonTriangles[polygon]++;
                for (int k = 0; k < 3; k++)
                {
                    int corner = R30I(tc, t * 3 + k);
                    if (corner < 0 || corner >= row.loops || cornerPolygon[corner] != polygon || R30I(tv, t * 3 + k) != R30I(loops, corner))
                        throw new InvalidDataException("Canonical triangle/corner/vertex linkage differs.");
                    canonicalSeen[corner] = true;
                    var key = R30Cell(positions[corner]);
                    if (!buckets.TryGetValue(key, out List<int>? list)) { list = new List<int>(); buckets.Add(key, list); }
                    list.Add(t);
                }
            }
            for (int p = 0; p < row.polygons; p++) if (polygonTriangles[p] != R30I(sizes, p) - 2)
                throw new InvalidDataException("Canonical triangulation coverage differs.");
            foreach (bool seen in canonicalSeen) if (!seen) throw new InvalidDataException("Canonical corner absent from triangulation.");
            Vector3[] rawPositions = raw.vertices, rawNormals = raw.normals;
            Vector2[] rawUv = raw.uv, rawUv2 = raw.uv2;
            if (rawNormals.Length != rawPositions.Length || rawUv.Length != rawPositions.Length ||
                (hasUv2 && rawUv2.Length != rawPositions.Length)) throw new InvalidDataException("Actual imported channels missing.");
            for (int v = 0; v < rawPositions.Length; v++)
            {
                R30Vector(rawPositions[v]); R30Vector(rawNormals[v]);
                if (!R30Finite(rawUv[v].x) || !R30Finite(rawUv[v].y) ||
                    (hasUv2 && (!R30Finite(rawUv2[v].x) || !R30Finite(rawUv2[v].y))))
                    throw new InvalidDataException("Actual imported UV is nonfinite.");
            }
            Material[] stockMaterials = renderer.sharedMaterials;
            if (stockMaterials.Length != raw.subMeshCount) throw new InvalidDataException("Actual material slot count differs.");
            var materialIds = new int[raw.subMeshCount]; var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (string name in row.materials) if (!names.Add(name)) throw new InvalidDataException("Duplicate canonical material identity.");
            for (int m = 0; m < materialIds.Length; m++)
            {
                string semantic = ImpulseNeutralSourceImporter.Repair30MaterialSemantic(stockMaterials[m], importedIdentities);
                if ((materialIds[m] = Array.IndexOf(row.materials, semantic)) < 0)
                    throw new InvalidDataException("Actual material is not canonical: mesh=" + row.name + " slot=" + m +
                        " actual=" + stockMaterials[m].name + " semantic=" + semantic + " expected=" + string.Join(",", row.materials));
            }
            var world = new Vector3[rawPositions.Length];
            for (int v = 0; v < world.Length; v++) { world[v] = actualMatrix.MultiplyPoint3x4(rawPositions[v]); R30Vector(world[v]); }
            proof = new Repair30MeshCorrespondence { id = row.id, name = row.name,
                submeshes = new Repair30SubmeshCorrespondence[raw.subMeshCount] };
            var newIndices = new int[raw.subMeshCount][];
            // Start with all imported rows, retaining unused rows without claiming canonical coverage.
            var origins = new List<int>(rawPositions.Length); var outputNormals = new List<Vector3>(rawNormals);
            for (int v = 0; v < rawPositions.Length; v++) origins.Add(v);
            var outputMasks = new List<Vector2>(rawPositions.Length);
            for (int v = 0; v < rawPositions.Length; v++) outputMasks.Add(rawUv2.Length == rawPositions.Length ? rawUv2[v] : Vector2.zero);
            var assigned = new bool[rawPositions.Length];
            var split = new Dictionary<(int, Vector3, Vector2), int>();
            var usedTriangles = new bool[row.triangles]; int matchedTotal = 0;
            bool reverse = (actualMatrix.inverse * canonicalWorld).determinant < 0;
            for (int sub = 0; sub < raw.subMeshCount; sub++)
            {
                if (raw.GetTopology(sub) != MeshTopology.Triangles) throw new InvalidDataException("Actual topology is not triangles.");
                int[] indices = raw.GetIndices(sub); if (indices.Length % 3 != 0) throw new InvalidDataException("Actual triangle index count invalid.");
                newIndices[sub] = new int[indices.Length];
                proof.submeshes[sub] = new Repair30SubmeshCorrespondence { canonical_corners = new int[indices.Length] };
                for (int offset = 0; offset < indices.Length; offset += 3)
                {
                    for (int k = 0; k < 3; k++) if (indices[offset + k] < 0 || indices[offset + k] >= world.Length)
                        throw new InvalidDataException("Actual triangle vertex index invalid.");
                    var cell = R30Cell(world[indices[offset]]); var candidates = new HashSet<int>();
                    for (int dx = -1; dx <= 1; dx++) for (int dy = -1; dy <= 1; dy++) for (int dz = -1; dz <= 1; dz++)
                        if (buckets.TryGetValue((cell.Item1 + dx, cell.Item2 + dy, cell.Item3 + dz), out List<int>? list))
                            foreach (int candidate in list) candidates.Add(candidate);
                    int match = -1, rotation = -1, matches = 0;
                    foreach (int t in candidates)
                    {
                        if (R30I(tm, t) != materialIds[sub]) continue;
                        for (int start = 0; start < 3; start++)
                        {
                            bool fits = true;
                            for (int k = 0; k < 3; k++)
                            {
                                int corner = R30I(tc, t * 3 + (start + (reverse ? 3 - k : k)) % 3), v = indices[offset + k];
                                if (MaximumDifference(positions[corner], world[v]) > 2e-7f ||
                                    Mathf.Abs(tex[corner].x - rawUv[v].x) > 2e-7f || Mathf.Abs(tex[corner].y - rawUv[v].y) > 2e-7f ||
                                    (hasUv2 && (Mathf.Abs(mask[corner].x - rawUv2[v].x) > 2e-7f || Mathf.Abs(mask[corner].y - rawUv2[v].y) > 2e-7f))) fits = false;
                            }
                            if (fits) { match = t; rotation = start; matches++; }
                        }
                    }
                    if (matches != 1 || usedTriangles[match])
                    {
                        var witness = new R30FailureWitness { mesh = row.name, submesh = sub, index_offset = offset,
                            matches = matches, candidate_count = candidates.Count, reversed_winding = reverse,
                            actual_matrix = R30Flat(actualMatrix), canonical_matrix = R30Flat(canonicalWorld) };
                        for (int k = 0; k < 3; k++)
                        {
                            int v = indices[offset + k];
                            witness.actual.Add(new R30FailureCorner { vertex = v, local = rawPositions[v], world = world[v],
                                uv0 = rawUv[v], uv2 = hasUv2 ? rawUv2[v] : Vector2.zero });
                        }
                        var orderedCandidates = new List<int>(candidates); orderedCandidates.Sort();
                        foreach (int t in orderedCandidates)
                        {
                            if (witness.candidates.Count == 64) { witness.candidate_list_truncated = true; break; }
                            var candidate = new R30FailureTriangle { triangle = t, polygon = R30I(tp, t),
                                material = R30I(tm, t), already_used = usedTriangles[t] };
                            for (int k = 0; k < 3; k++)
                            {
                                int c = R30I(tc, t * 3 + k), v = R30I(loops, c);
                                candidate.corners.Add(new R30FailureCorner { corner = c, vertex = v,
                                    local = R30V3(co, v), world = positions[c], uv0 = tex[c], uv2 = mask[c] });
                            }
                            witness.candidates.Add(candidate);
                        }
                        Directory.CreateDirectory(evidenceDirectory);
                        using (var file = new StreamWriter(new FileStream(Path.Combine(evidenceDirectory,
                            "first-correspondence-failure.json"), FileMode.CreateNew), new System.Text.UTF8Encoding(false)))
                            file.Write(JsonUtility.ToJson(witness, true));
                        throw new InvalidDataException("Repair30 triangle correspondence absent/ambiguous/duplicated: " + row.name + " sub=" + sub + " offset=" + offset + " matches=" + matches);
                    }
                    usedTriangles[match] = true; matchedTotal++;
                    for (int k = 0; k < 3; k++)
                    {
                        int c = R30I(tc, match * 3 + (rotation + (reverse ? 3 - k : k)) % 3), v = indices[offset + k];
                        proof.submeshes[sub].canonical_corners[offset + k] = c;
                        proof.maximum_position_error_m = Mathf.Max(proof.maximum_position_error_m, MaximumDifference(positions[c], world[v]));
                        if (!split.TryGetValue((v, normals[c], mask[c]), out int target))
                        {
                            if (!assigned[v]) { target = v; assigned[v] = true; outputNormals[v] = normals[c]; outputMasks[v] = mask[c]; }
                            else { target = origins.Count; origins.Add(v); outputNormals.Add(normals[c]); outputMasks.Add(mask[c]); }
                            split.Add((v, normals[c], mask[c]), target);
                        }
                        newIndices[sub][offset + k] = target;
                    }
                }
            }
            if (matchedTotal != row.triangles) throw new InvalidDataException("Actual/canonical full triangle coverage differs.");
            var result = new Mesh { name = row.name + "_Repair30Canonical", indexFormat = IndexFormat.UInt32 };
            try
            {
                var outputPositions = new Vector3[origins.Count]; var outputUv = new Vector2[origins.Count];
                var outputUv2 = outputHasMask || rawUv2.Length == rawPositions.Length ? new Vector2[origins.Count] : Array.Empty<Vector2>();
                Vector4[] rawTangents = raw.tangents; Color[] rawColors = raw.colors;
                var tangents = rawTangents.Length == rawPositions.Length ? new Vector4[origins.Count] : Array.Empty<Vector4>();
                var colors = rawColors.Length == rawPositions.Length ? new Color[origins.Count] : Array.Empty<Color>();
                for (int v = 0; v < origins.Count; v++)
                {
                    int o = origins[v]; outputPositions[v] = rawPositions[o]; outputUv[v] = rawUv[o];
                    if (outputUv2.Length != 0) outputUv2[v] = restoredHairMask != null ? outputMasks[v] : rawUv2[o];
                    if (tangents.Length != 0) tangents[v] = rawTangents[o];
                    if (colors.Length != 0) colors[v] = rawColors[o];
                }
                result.vertices = outputPositions; result.normals = outputNormals.ToArray(); result.uv = outputUv;
                if (outputUv2.Length != 0) result.uv2 = outputUv2;
                if (tangents.Length != 0) result.tangents = tangents;
                if (colors.Length != 0) result.colors = colors;
                result.subMeshCount = raw.subMeshCount;
                for (int sub = 0; sub < newIndices.Length; sub++)
                {
                    int[] original = raw.GetIndices(sub);
                    for (int i = 0; i < original.Length; i++) if (origins[newIndices[sub][i]] != original[i])
                        throw new InvalidDataException("Repair30 normal splitting changed geometry/winding.");
                    result.SetTriangles(newIndices[sub], sub, false);
                }
                result.bounds = raw.bounds;
                Vector3[] readPositions = result.vertices, readNormals = result.normals;
                Vector2[] readMask = result.uv2;
                for (int v = 0; v < outputPositions.Length; v++)
                    if (!readPositions[v].Equals(outputPositions[v]) || !readNormals[v].Equals(outputNormals[v]))
                        throw new InvalidDataException("Repair30 canonical mesh readback differs.");
                for (int sub = 0; sub < newIndices.Length; sub++) for (int i = 0; i < newIndices[sub].Length; i++)
                {
                    int corner = proof.submeshes[sub].canonical_corners[i];
                    if (restoredHairMask != null && !readMask[newIndices[sub][i]].Equals(mask[corner]))
                        throw new InvalidDataException("Restored accepted hair mask readback differs.");
                    Vector3 expectedWorld = canonicalNormal.MultiplyVector(R30V3(normalBytes, corner)).normalized;
                    float error = MaximumDifference(readbackNormal.MultiplyVector(readNormals[newIndices[sub][i]]).normalized, expectedWorld);
                    proof.maximum_world_normal_readback_error = Mathf.Max(proof.maximum_world_normal_readback_error, error);
                    if (error > NormalLimit) throw new InvalidDataException("Repair30 actual normal readback exceeds import limit.");
                }
                return result;
            }
            catch { UnityEngine.Object.DestroyImmediate(result); throw; }
        }
        [Serializable] private sealed class R30FailureCorner
        { public int vertex, corner = -1; public Vector3 local, world; public Vector2 uv0, uv2; }
        [Serializable] private sealed class R30FailureTriangle
        { public int triangle, polygon, material; public bool already_used; public List<R30FailureCorner> corners = new List<R30FailureCorner>(); }
        [Serializable] private sealed class R30FailureWitness
        {
            public string schema = "C08_REPAIR30_FIRST_CORRESPONDENCE_FAILURE_1", mesh = string.Empty;
            public int submesh, index_offset, matches, candidate_count;
            public bool reversed_winding, candidate_list_truncated;
            public float[] actual_matrix = Array.Empty<float>(), canonical_matrix = Array.Empty<float>();
            public List<R30FailureCorner> actual = new List<R30FailureCorner>();
            public List<R30FailureTriangle> candidates = new List<R30FailureTriangle>();
        }
        private static (long, long, long) R30Cell(Vector3 value) =>
            ((long)Math.Floor(value.x / 2e-7), (long)Math.Floor(value.y / 2e-7), (long)Math.Floor(value.z / 2e-7));
    }
}
