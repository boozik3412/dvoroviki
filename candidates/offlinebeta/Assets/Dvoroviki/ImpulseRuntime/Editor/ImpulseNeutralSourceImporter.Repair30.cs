#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Dvoroviki.ImpulseRuntime.Editor
{
    public static partial class ImpulseNeutralSourceImporter
    {
        public const string Repair30EntryAsset = ImpulseNeutralProductionPrefab.Repair30Root + "/consumer-entry.json";
        [Serializable] public sealed class Repair30MaterialSlots
        {
            public string mesh = string.Empty;
            public string[] imported_material_names = Array.Empty<string>(), current_material_asset_paths = Array.Empty<string>();
        }
        [Serializable] public sealed class Repair30ImportedMaterial
        {
            public string semantic_name = string.Empty, imported_name = string.Empty, asset_path = string.Empty,
                asset_sha256 = string.Empty, meta_sha256 = string.Empty, guid = string.Empty;
            public long asset_bytes, meta_bytes;
        }
        [Serializable] public sealed class Repair30Capture
        {
            public string name = string.Empty;
            public Vector3 center, direction, up;
            public float distance, orthographic_size;
        }
        [Serializable] public sealed class Repair30Entry
        {
            public string schema = string.Empty, run_id = string.Empty, fbx_sha256 = string.Empty;
            public ImpulseNeutralFullCornerProof.Repair30CanonicalInputs canonical = new ImpulseNeutralFullCornerProof.Repair30CanonicalInputs();
            public float[] source_world_to_unity_world_row_major_16 = Array.Empty<float>();
            public string expected_hair_path = string.Empty;
            public int capture_width, capture_height;
            public ImpulseNeutralFilePin[] dependency_pins = Array.Empty<ImpulseNeutralFilePin>();
            public Repair30MaterialSlots[] materials = Array.Empty<Repair30MaterialSlots>();
            public Repair30ImportedMaterial[] imported_materials = Array.Empty<Repair30ImportedMaterial>();
            public Repair30Capture[] captures = Array.Empty<Repair30Capture>();
        }
        public static Repair30Entry ReadRepair30Entry(string expectedSha, bool armfix31 = false)
        {
            string path = AbsoluteAssetPath(armfix31 ? ImpulseNeutralProductionPrefab.Armfix31Root + "/consumer-entry.json" : Repair30EntryAsset);
            if (!ImpulseNeutralBinding.IsLowerSha256(expectedSha) || HashFile(path) != expectedSha)
                throw new IOException("Repair30 entry exact binding missing or changed.");
            Repair30Entry entry = JsonUtility.FromJson<Repair30Entry>(File.ReadAllText(path));
            if (entry == null) throw new InvalidDataException("Repair30 entry decode: null object.");
            var invalid = new List<string>();
            if (entry.schema != (armfix31 ? "C08_ARMFIX31_IMPORT_ENTRY_1" : "C08_REPAIR30_IMPORT_ENTRY_3")) invalid.Add("schema=" + entry.schema);
            if (!Guid.TryParseExact(entry.run_id, "N", out _)) invalid.Add("run_id");
            if (entry.canonical == null) invalid.Add("canonical");
            if (entry.source_world_to_unity_world_row_major_16 == null || entry.source_world_to_unity_world_row_major_16.Length != 16)
                invalid.Add("basis_count=" + (entry.source_world_to_unity_world_row_major_16?.Length ?? -1));
            if (!ImpulseNeutralBinding.IsLowerSha256(entry.fbx_sha256)) invalid.Add("fbx_sha256");
            if (entry.materials == null || entry.materials.Length != 26) invalid.Add("materials_count=" + (entry.materials?.Length ?? -1));
            if (entry.imported_materials == null || entry.imported_materials.Length != 9)
                invalid.Add("imported_materials_count=" + (entry.imported_materials?.Length ?? -1));
            if (entry.capture_width < 1 || entry.capture_height < 1 || entry.capture_width > 2048 || entry.capture_height > 2048)
                invalid.Add("capture_size=" + entry.capture_width + "x" + entry.capture_height);
            if (entry.dependency_pins == null || entry.dependency_pins.Length == 0)
                invalid.Add("dependency_pins_count=" + (entry.dependency_pins?.Length ?? -1));
            else
                for (int i = 0; i < entry.dependency_pins.Length; i++)
                    if (entry.dependency_pins[i] == null || string.IsNullOrWhiteSpace(entry.dependency_pins[i].AssetPath) ||
                        !ImpulseNeutralBinding.IsLowerSha256(entry.dependency_pins[i].Sha256)) invalid.Add("dependency_pin[" + i + "]");
            if (entry.captures == null || entry.captures.Length != 2) invalid.Add("captures_count=" + (entry.captures?.Length ?? -1));
            else if (entry.captures[0] == null || entry.captures[1] == null || entry.captures[0].name != "hand" || entry.captures[1].name != "patch")
                invalid.Add("capture_names");
            // Keep aggregate diagnostics, and expose the same non-null proof to compiler flow.
            if (invalid.Count != 0 || entry.dependency_pins == null || entry.materials == null || entry.captures == null ||
                entry.source_world_to_unity_world_row_major_16 == null || entry.canonical == null)
                throw new InvalidDataException("Repair30 entry decode invalid: " + string.Join("; ", invalid));
            Debug.Log("REPAIR30_ENTRY_DECODED schema=" + entry.schema + " dependency_pins=" + entry.dependency_pins.Length +
                " materials=" + entry.materials.Length + " captures=" + entry.captures.Length);
            var basis = new Matrix4x4();
            for (int r = 0; r < 4; r++) for (int c = 0; c < 4; c++) basis[r, c] = entry.source_world_to_unity_world_row_major_16[r * 4 + c];
            entry.canonical.SourceWorldToUnityWorld = basis;
            return entry;
        }
        public static string Repair30EvidenceDirectory(Repair30Entry entry, bool armfix31 = false)
        {
            if (!Guid.TryParseExact(entry.run_id, "N", out _)) throw new IOException("Repair30 run id invalid.");
            return Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", armfix31 ? "Armfix31" : "Repair30", entry.run_id));
        }
        public static ImpulseNeutralBinding ImportRepair30(Repair30Entry entry, bool armfix31 = false)
        {
            // Outer launcher binds this entry and actual producer READY. This is the affected
            // import itself; it is never called from an automatic asset postprocessor.
            string output = Repair30EvidenceDirectory(entry, armfix31);
            if (Directory.Exists(output) || File.Exists(output)) throw new IOException("Repair30 evidence must be fresh.");
            var pins = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (ImpulseNeutralFilePin pin in entry.dependency_pins)
            {
                if (pin == null || !ImpulseNeutralBinding.IsLowerSha256(pin.Sha256) ||
                    !pins.TryAdd(pin.AssetPath, pin.Sha256)) throw new InvalidDataException("Repair30 dependency pin invalid.");
                Repair30Dependency(pin.AssetPath, pin.Sha256);
            }
            var request = new ImpulseNeutralImportRequest {
                FbxAssetPath = armfix31 ? ImpulseNeutralImportPolicy.Armfix31FbxPath : ImpulseNeutralImportPolicy.Repair30FbxPath,
                ProductionPrefabAssetPath = armfix31 ? ImpulseNeutralProductionPrefab.Armfix31PrefabPath : ImpulseNeutralProductionPrefab.Repair30PrefabPath,
                BindingAssetPath = armfix31 ? ImpulseNeutralProductionPrefab.Armfix31BindingPath : ImpulseNeutralProductionPrefab.Repair30BindingPath,
                BodyRootPath = ".", HairRootPath = entry.expected_hair_path, ViewDirection = Vector3.forward,
                FilePins = new[] { new ImpulseNeutralFilePin { AssetPath = armfix31 ? ImpulseNeutralImportPolicy.Armfix31FbxPath : ImpulseNeutralImportPolicy.Repair30FbxPath, Sha256 = entry.fbx_sha256 } }
            };
            if (entry.canonical.Fbx.sha256 != entry.fbx_sha256 ||
                !string.Equals(Path.GetFullPath(entry.canonical.Fbx.path), AbsoluteAssetPath(request.FbxAssetPath), StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Repair30 actual FBX is not bound to canonical delivery.");
            GameObject raw = VerifyAndImportRaw(request);
            ModelImporter importer = AssetImporter.GetAtPath(request.FbxAssetPath) as ModelImporter ?? throw new InvalidDataException("Repair30 model importer absent.");
            if (importer.indexFormat != ModelImporterIndexFormat.UInt32 || importer.weldVertices ||
                importer.animationType != ModelImporterAnimationType.None ||
                importer.importNormals != ModelImporterNormals.Import || importer.meshCompression != ModelImporterMeshCompression.Off ||
                importer.generateSecondaryUV || !importer.isReadable || importer.importAnimation || importer.importCameras || importer.importLights)
                throw new InvalidDataException("Repair30 source-preserving import settings differ.");
            if (ImpulseNeutralProductionPrefab.UniquePathFromRoot(raw.transform, "HairAttachment") != entry.expected_hair_path)
                throw new InvalidDataException("Repair30 imported classification path differs.");
            IReadOnlyDictionary<Material, string> importedIdentities = Repair30ImportedMaterialMap(entry, armfix31);
            var byMesh = new Dictionary<string, Material[]>(StringComparer.Ordinal);
            foreach (Repair30MaterialSlots row in entry.materials)
            {
                if (row == null || row.current_material_asset_paths.Length == 0 ||
                    row.current_material_asset_paths.Length != row.imported_material_names.Length || byMesh.ContainsKey(row.mesh))
                    throw new InvalidDataException("Repair30 material slot map invalid.");
                MeshRenderer? found = null;
                foreach (MeshRenderer renderer in raw.GetComponentsInChildren<MeshRenderer>(true))
                    if (renderer.name == row.mesh) { if (found != null) throw new InvalidDataException("Duplicate mesh."); found = renderer; }
                if (found == null) throw new InvalidDataException("Repair30 imported renderer is missing.");
                // Entry names are pinned producer material identities, not a prediction
                // of Unity's submesh reorder or omission of unused material slots.
                var declared = new Dictionary<string, string>(StringComparer.Ordinal);
                for (int i = 0; i < row.imported_material_names.Length; i++)
                    if (!declared.TryAdd(row.imported_material_names[i], row.current_material_asset_paths[i]))
                        throw new InvalidDataException("Repair30 declared material identity duplicated.");
                Material[] actualSlots = found.sharedMaterials;
                var materials = new Material[actualSlots.Length];
                for (int i = 0; i < materials.Length; i++)
                {
                    string semantic = Repair30MaterialSemantic(actualSlots[i], importedIdentities);
                    if (!declared.TryGetValue(semantic, out string assetPath) || !pins.ContainsKey(assetPath))
                        throw new InvalidDataException("Repair30 material identity is not pinned: mesh=" + row.mesh +
                            " slot=" + i + " actual=" + actualSlots[i].name + " semantic=" + semantic +
                            " expected=" + string.Join(",", row.imported_material_names));
                    materials[i] = AssetDatabase.LoadAssetAtPath<Material>(assetPath) ?? throw new IOException("Current verified material absent.");
                    foreach (string dependency in AssetDatabase.GetDependencies(assetPath, true))
                        if (dependency.StartsWith("Assets/", StringComparison.Ordinal) && !pins.ContainsKey(dependency))
                            throw new InvalidDataException("Unpinned current material dependency: " + dependency);
                }
                byMesh.Add(row.mesh, materials);
            }
            IReadOnlyDictionary<string, Mesh> adapted = ImpulseNeutralFullCornerProof.BuildRepair30Canonical(raw, entry.canonical, importedIdentities, output, out var correspondence, armfix31);
            var beforeSave = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var item in adapted) beforeSave.Add(item.Key, Repair30MeshDigest(item.Value));
            var manifest = new TextAsset(File.ReadAllText(entry.canonical.Manifest.path));
            try
            {
                GameObject saved = ImpulseNeutralProductionPrefab.CreateRepair30(raw, manifest, adapted, byMesh,
                    entry.canonical.ExpectedSourceRoot, entry.canonical.ExpectedImportedRoot, importedIdentities, armfix31);
                // Compare against value hashes captured before persistence, never the same live object.
                foreach (var item in adapted)
                    AssetDatabase.ImportAsset(AssetDatabase.GetAssetPath(item.Value), ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
                AssetDatabase.ImportAsset(request.ProductionPrefabAssetPath, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
                saved = AssetDatabase.LoadAssetAtPath<GameObject>(request.ProductionPrefabAssetPath);
                if (saved == null) throw new IOException("Repair30 persisted prefab unavailable.");
                MeshRenderer[] persistedRenderers = saved.GetComponentsInChildren<MeshRenderer>(true);
                var persistedNames = new string[persistedRenderers.Length];
                for (int i = 0; i < persistedRenderers.Length; i++) persistedNames[i] = persistedRenderers[i].name;
                Repair30RequireRendererInventory(beforeSave.Keys, persistedNames);
                foreach (MeshRenderer renderer in persistedRenderers)
                {
                    Mesh? actual = renderer.GetComponent<MeshFilter>()?.sharedMesh;
                    if (actual == null || !beforeSave.TryGetValue(renderer.name, out string expected) ||
                        Repair30MeshDigest(actual) != expected) throw new InvalidDataException("Repair30 persisted mesh channels differ.");
                    MeshRenderer? original = null;
                    foreach (MeshRenderer source in raw.GetComponentsInChildren<MeshRenderer>(true)) if (source.name == renderer.name) original = source;
                    if (original == null) throw new InvalidDataException("Repair30 saved renderer has no raw identity.");
                    Matrix4x4 before = original.transform.localToWorldMatrix, after = renderer.transform.localToWorldMatrix;
                    foreach (Vector3 point in actual.vertices)
                        if (Vector3.Distance(before.MultiplyPoint3x4(point), after.MultiplyPoint3x4(point)) > 2e-7f)
                            throw new InvalidDataException("Repair30 persisted placement differs.");
                    foreach (Vector3 normal in actual.normals)
                        if (Vector3.Distance(before.inverse.transpose.MultiplyVector(normal).normalized,
                            after.inverse.transpose.MultiplyVector(normal).normalized) > 2e-5f)
                            throw new InvalidDataException("Repair30 persisted normal transform differs.");
                    Material[] expectedMaterials = byMesh[renderer.name], got = renderer.sharedMaterials;
                    if (got.Length != expectedMaterials.Length) throw new InvalidDataException("Repair30 saved material slots differ.");
                    for (int i = 0; i < got.Length; i++) if (got[i] != expectedMaterials[i]) throw new InvalidDataException("Repair30 saved material differs.");
                }
                foreach (ImpulseNeutralFilePin pin in entry.dependency_pins) Repair30Dependency(pin.AssetPath, pin.Sha256);
                Repair30ImportedMaterialMap(entry, armfix31); // Recheck exact observed stock bytes after persistence.
                ImpulseNeutralFullCornerProof.VerifyRepair30PersistedContacts(raw, saved, entry.canonical, correspondence, output, armfix31);
                ImpulseNeutralBinding binding = ImportVerified(request);
                using (var file = new FileStream(Path.Combine(output, "actual-correspondence.json"), FileMode.CreateNew))
                { byte[] data = new UTF8Encoding(false).GetBytes(JsonUtility.ToJson(correspondence)); file.Write(data, 0, data.Length); }
                return binding;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(manifest);
                foreach (Mesh mesh in adapted.Values) if (!AssetDatabase.Contains(mesh)) UnityEngine.Object.DestroyImmediate(mesh);
            }
        }
        private static IReadOnlyDictionary<Material, string> Repair30ImportedMaterialMap(Repair30Entry entry, bool armfix31 = false)
        {
            if (entry.imported_materials == null || entry.imported_materials.Length != 9)
                throw new InvalidDataException("Exact nine imported material identities required.");
            var expected = new HashSet<string>(StringComparer.Ordinal);
            foreach (Repair30MaterialSlots row in entry.materials)
                foreach (string name in row.imported_material_names) expected.Add(name);
            var paths = new HashSet<string>(StringComparer.Ordinal);
            var semantics = new HashSet<string>(StringComparer.Ordinal);
            var result = new Dictionary<Material, string>();
            foreach (Repair30ImportedMaterial row in entry.imported_materials)
            {
                if (row == null || !expected.Contains(row.semantic_name) || !semantics.Add(row.semantic_name) ||
                    !paths.Add(row.asset_path) || !row.asset_path.StartsWith((armfix31 ? ImpulseNeutralProductionPrefab.Armfix31Root : ImpulseNeutralProductionPrefab.Repair30Root) + "/Materials/", StringComparison.Ordinal) ||
                    !row.asset_path.EndsWith(".mat", StringComparison.Ordinal) || string.IsNullOrWhiteSpace(row.imported_name) ||
                    !ImpulseNeutralBinding.IsLowerSha256(row.asset_sha256) || !ImpulseNeutralBinding.IsLowerSha256(row.meta_sha256))
                    throw new InvalidDataException("Repair30 imported material map is incomplete/ambiguous.");
                Repair30Dependency(row.asset_path, row.asset_sha256);
                Repair30Dependency(row.asset_path + ".meta", row.meta_sha256);
                string path = Path.GetFullPath(Path.Combine(Application.dataPath, row.asset_path.Substring(7)));
                if (new FileInfo(path).Length != row.asset_bytes || new FileInfo(path + ".meta").Length != row.meta_bytes ||
                    AssetDatabase.AssetPathToGUID(row.asset_path) != row.guid)
                    throw new InvalidDataException("Repair30 imported material byte/GUID identity differs: " + row.asset_path);
                Material material = AssetDatabase.LoadAssetAtPath<Material>(row.asset_path) ??
                    throw new InvalidDataException("Observed imported material asset missing: " + row.asset_path);
                if (material.name != row.imported_name || !result.TryAdd(material, row.semantic_name))
                    throw new InvalidDataException("Repair30 imported material name/object differs: actual=" + material.name +
                        " expected=" + row.imported_name + " path=" + row.asset_path);
            }
            if (expected.Count != 9 || !semantics.SetEquals(expected))
                throw new InvalidDataException("Repair30 imported materials do not cover producer semantics.");
            return result;
        }
        public static string Repair30MaterialSemantic(Material actual, IReadOnlyDictionary<Material, string> identities)
        {
            if (actual == null || identities == null || !identities.TryGetValue(actual, out string semantic))
                throw new InvalidDataException("Unbound Repair30 material object: name=" + (actual == null ? "<null>" : actual.name) +
                    " path=" + (actual == null ? "<null>" : AssetDatabase.GetAssetPath(actual)));
            return semantic;
        }

        private static void Repair30RequireRendererInventory(IEnumerable<string> expected, IEnumerable<string> actual)
        {
            var expectedNames = new HashSet<string>(StringComparer.Ordinal);
            foreach (string name in expected)
                if (string.IsNullOrWhiteSpace(name) || !expectedNames.Add(name)) throw new InvalidDataException("Expected Repair30 renderer identity is not unique.");
            var actualNames = new HashSet<string>(StringComparer.Ordinal);
            foreach (string name in actual)
                if (string.IsNullOrWhiteSpace(name) || !actualNames.Add(name)) throw new InvalidDataException("Persisted Repair30 renderer identity is not unique.");
            if (expectedNames.Count != 26 || actualNames.Count != 26 || !actualNames.SetEquals(expectedNames))
                throw new InvalidDataException("Persisted Repair30 complete renderer inventory differs.");
        }
        public static void VerifyRepair30RendererInventoryCases()
        {
            var expected = new string[26]; expected[0] = "Impulse_Base";
            for (int i = 1; i < expected.Length; i++) expected[i] = "Part" + i;
            void Case(string name, string[] actual, bool rejected)
            {
                bool threw = false;
                try { Repair30RequireRendererInventory(expected, actual); } catch (InvalidDataException) { threw = true; }
                if (threw != rejected) throw new InvalidDataException("Repair30 renderer inventory case failed: " + name);
            }
            Case("complete", (string[])expected.Clone(), false);
            var reordered = (string[])expected.Clone(); Array.Reverse(reordered); Case("reordered", reordered, false);
            var missing = new string[25]; Array.Copy(expected, missing, 25); Case("missing_nonbody", missing, true);
            var duplicate = (string[])expected.Clone(); duplicate[25] = duplicate[24]; Case("duplicate_nonbody_same_count", duplicate, true);
            var replaced = (string[])expected.Clone(); replaced[25] = "UnexpectedPart"; Case("replaced_nonbody_same_count", replaced, true);
            var extra = new string[27]; Array.Copy(expected, extra, 26); extra[26] = "UnexpectedPart"; Case("extra", extra, true);
        }

        private static string Repair30MeshDigest(Mesh mesh)
        {
            using (var sha = System.Security.Cryptography.SHA256.Create())
            using (var sink = new System.Security.Cryptography.CryptoStream(Stream.Null, sha, System.Security.Cryptography.CryptoStreamMode.Write))
            using (var writer = new BinaryWriter(sink))
            {
                Vector3[] vertices = mesh.vertices, normals = mesh.normals; Vector2[] uv = mesh.uv, uv2 = mesh.uv2;
                Vector4[] tangents = mesh.tangents; Color[] colors = mesh.colors;
                writer.Write(vertices.Length); foreach (Vector3 v in vertices) { writer.Write(v.x); writer.Write(v.y); writer.Write(v.z); }
                writer.Write(normals.Length); foreach (Vector3 v in normals) { writer.Write(v.x); writer.Write(v.y); writer.Write(v.z); }
                writer.Write(uv.Length); foreach (Vector2 v in uv) { writer.Write(v.x); writer.Write(v.y); }
                writer.Write(uv2.Length); foreach (Vector2 v in uv2) { writer.Write(v.x); writer.Write(v.y); }
                writer.Write(tangents.Length); foreach (Vector4 v in tangents) { writer.Write(v.x); writer.Write(v.y); writer.Write(v.z); writer.Write(v.w); }
                writer.Write(colors.Length); foreach (Color v in colors) { writer.Write(v.r); writer.Write(v.g); writer.Write(v.b); writer.Write(v.a); }
                writer.Write(mesh.subMeshCount);
                for (int i = 0; i < mesh.subMeshCount; i++) { int[] indices = mesh.GetIndices(i); writer.Write((int)mesh.GetTopology(i)); writer.Write(indices.Length); foreach (int v in indices) writer.Write(v); }
                writer.Flush(); sink.FlushFinalBlock();
                return BitConverter.ToString(sha.Hash!).Replace("-", "").ToLowerInvariant();
            }
        }
        private static void Repair30Dependency(string assetPath, string sha)
        {
            if (!assetPath.StartsWith("Assets/Dvoroviki/", StringComparison.Ordinal) || assetPath.Contains("..") || assetPath.Contains("\\") ||
                assetPath.Contains("//") || assetPath.IndexOf("/secrets/", StringComparison.OrdinalIgnoreCase) >= 0 ||
                assetPath.IndexOf("/keys/", StringComparison.OrdinalIgnoreCase) >= 0 || assetPath.IndexOf("/.env", StringComparison.OrdinalIgnoreCase) >= 0)
                throw new IOException("Repair30 dependency path is not owned public input.");
            string path = Path.GetFullPath(Path.Combine(Application.dataPath, assetPath.Substring(7)));
            var file = new FileInfo(path);
            if (!file.Exists || (file.Attributes & FileAttributes.ReparsePoint) != 0) throw new IOException("Repair30 dependency absent/reparse.");
            for (DirectoryInfo? dir = file.Directory; dir != null; dir = dir.Parent)
                if ((dir.Attributes & FileAttributes.ReparsePoint) != 0) throw new IOException("Repair30 dependency reparse ancestor.");
            if (HashFile(path) != sha) throw new IOException("Repair30 dependency changed.");
        }
    }
}
