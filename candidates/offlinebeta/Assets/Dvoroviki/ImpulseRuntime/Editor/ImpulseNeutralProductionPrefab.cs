#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Dvoroviki.ImpulseRuntime.Editor
{
    /// <summary>Own static material overrides; raw FBX transforms and meshes remain untouched.</summary>
    public static class ImpulseNeutralProductionPrefab
    {
        public const string PrefabPath =
            "Assets/Dvoroviki/ImpulseRuntime/Art/Derived/Impulse_Neutral_Production.prefab";
        public const string BindingPath =
            "Assets/Dvoroviki/ImpulseRuntime/Art/Derived/Impulse_Neutral_Binding.asset";

        public static GameObject CreateFresh(GameObject raw,
            IReadOnlyDictionary<string, Material> materials, TextAsset meshManifest,
            IReadOnlyDictionary<string, Mesh> adaptedMeshes)
            => CreateFreshCore(raw, materials, meshManifest, adaptedMeshes,
                PrefabPath, "Assets/Dvoroviki/ImpulseRuntime/Art/Derived",
                "Impulse_Neutral", "Impulse_Neutral_Production", null, null);

        public const string Repair30Root = "Assets/Dvoroviki/ImpulseRuntime/Art/Home29/Repair30";
        public const string Repair30PrefabPath = Repair30Root + "/Impulse_Home29_Invite.prefab";
        public const string Repair30BindingPath = Repair30Root + "/Impulse_Home29_Binding.asset";
        public const string Armfix31Root = "Assets/Dvoroviki/ImpulseRuntime/Art/Home31/Armfix31";
        public const string Armfix31PrefabPath = Armfix31Root + "/Impulse_Armfix31_Invite.prefab";
        public const string Armfix31BindingPath = Armfix31Root + "/Impulse_Armfix31_Binding.asset";

        // Materials are selected by actual mesh/slot, so body composite skin does not
        // silently replace eye materials sharing the same original Blender material.
        public static GameObject CreateRepair30(GameObject raw, TextAsset meshManifest,
            IReadOnlyDictionary<string, Mesh> adaptedMeshes,
            IReadOnlyDictionary<string, Material[]> materialsByMesh,
            string expectedSourceRoot, string expectedImportedRoot, IReadOnlyDictionary<Material, string> importedIdentities, bool armfix31 = false)
        {
            if (raw == null || materialsByMesh == null)
                throw new ArgumentNullException(nameof(raw));
            // Both names come from the reviewed, pinned source-to-import mapping.
            // Unity may name its model root after the FBX filename rather than Blender's root.
            if (string.IsNullOrWhiteSpace(expectedSourceRoot) ||
                string.IsNullOrWhiteSpace(expectedImportedRoot) ||
                !string.Equals(raw.name, expectedImportedRoot, StringComparison.Ordinal))
                throw new InvalidDataException("Repair30 source/import root mapping is missing or differs.");
            return CreateFreshCore(raw, new Dictionary<string, Material>(), meshManifest,
                adaptedMeshes, armfix31 ? Armfix31PrefabPath : Repair30PrefabPath, armfix31 ? Armfix31Root : Repair30Root, expectedSourceRoot,
                armfix31 ? "Impulse_Armfix31_Invite" : "Impulse_Home29_Invite", materialsByMesh, importedIdentities);
        }

        private static GameObject CreateFreshCore(GameObject raw,
            IReadOnlyDictionary<string, Material> materials, TextAsset meshManifest,
            IReadOnlyDictionary<string, Mesh> adaptedMeshes, string prefabPath,
            string derived, string manifestRoot, string instanceName,
            IReadOnlyDictionary<string, Material[]>? materialsByMesh, IReadOnlyDictionary<Material, string>? importedIdentities)
        {
            if (raw == null || materials == null || meshManifest == null ||
                adaptedMeshes == null)
                throw new ArgumentNullException(nameof(raw));
            if (AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) != null ||
                File.Exists(AbsolutePrefabPath(prefabPath)))
                throw new IOException("Fresh production neutral prefab target is required.");
            MeshManifest data = JsonUtility.FromJson<MeshManifest>(meshManifest.text);
            if (data == null || data.meshes == null || data.meshes.Length != 26 ||
                data.root != manifestRoot || (materialsByMesh == null &&
                (data.head_socket != "Head" || data.hair_attachment != "HairAttachment")) ||
                (materialsByMesh != null && (data.schema != "HOME29_REPAIR30_MANIFEST_1" || data.contract_revision != 1)))
                throw new InvalidDataException("Pinned neutral mesh manifest is incomplete.");
            GameObject instance = UnityEngine.Object.Instantiate(raw);
            instance.name = instanceName;
            try
            {
                // Static evaluated preview only. Never bake a SkinnedMeshRenderer via LBS.
                foreach (Animator animator in instance.GetComponentsInChildren<Animator>(true))
                    UnityEngine.Object.DestroyImmediate(animator);
                if (instance.GetComponentsInChildren<SkinnedMeshRenderer>(true).Length != 0 ||
                    instance.GetComponentsInChildren<Animation>(true).Length != 0)
                    throw new InvalidDataException("Dynamic FBX components cannot become static LBS.");
                MeshRenderer[] renderers = instance.GetComponentsInChildren<MeshRenderer>(true);
                if (renderers.Length != data.meshes.Length ||
                    adaptedMeshes.Count != data.meshes.Length)
                    throw new InvalidDataException("Imported mesh renderer count differs from frozen26.");
                if (!AssetDatabase.IsValidFolder(derived) ||
                    AssetDatabase.IsValidFolder(derived + "/Meshes"))
                    throw new IOException("Fresh owned derived mesh folder is required.");
                AssetDatabase.CreateFolder(derived, "Meshes");
                if (materialsByMesh != null && materialsByMesh.Count != data.meshes.Length)
                    throw new InvalidDataException("Repair30 per-mesh materials are incomplete.");
                var mapped = new HashSet<MeshRenderer>();
                foreach (MeshManifestEntry entry in data.meshes)
                {
                    if (entry == null || entry.materials == null || entry.materials.Length == 0)
                        throw new InvalidDataException("Frozen mesh material assignment is missing.");
                    MeshRenderer renderer = FindUniqueRenderer(renderers, entry.name);
                    MeshFilter? filter = renderer.GetComponent<MeshFilter>();
                    Mesh? mesh = filter == null ? null : filter.sharedMesh;
                    Material[] stockSlots = renderer.sharedMaterials;
                    if (mesh == null || stockSlots.Length < mesh.subMeshCount ||
                        !mapped.Add(renderer) ||
                        new HashSet<string>(entry.materials, StringComparer.Ordinal).Count !=
                            entry.materials.Length)
                        throw new InvalidDataException("Imported submesh/material slot identity differs.");
                    if (!adaptedMeshes.TryGetValue(entry.name, out Mesh adapted) ||
                        adapted == null || adapted.vertexCount < mesh.vertexCount ||
                        adapted.subMeshCount != mesh.subMeshCount)
                        throw new InvalidDataException("Proven source-normal mesh override missing.");
                    if (string.IsNullOrWhiteSpace(entry.name) || entry.name == "." ||
                        entry.name == ".." || entry.name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                        throw new InvalidDataException("Unsafe derived mesh asset name.");
                    string adaptedPath = derived + "/Meshes/" + entry.name + ".asset";
                    if (AssetDatabase.LoadAssetAtPath<Mesh>(adaptedPath) != null ||
                        File.Exists(Path.GetFullPath(Path.Combine(Application.dataPath,
                            adaptedPath.Substring("Assets/".Length)))))
                        throw new IOException("Derived mesh asset target is occupied.");
                    AssetDatabase.CreateAsset(adapted, adaptedPath);
                    filter!.sharedMesh = adapted;
                    var assigned = new Material[mesh.subMeshCount];
                    Material[]? selected = null;
                    if (materialsByMesh != null &&
                        (!materialsByMesh.TryGetValue(entry.name, out selected) ||
                         selected == null || selected.Length != assigned.Length))
                        throw new InvalidDataException("Repair30 mesh material slots are incomplete.");
                    for (int index = 0; index < assigned.Length; index++)
                    {
                        if (stockSlots[index] == null) throw new InvalidDataException("Pinned source material is null.");
                        string semantic = materialsByMesh == null ? stockSlots[index].name :
                            ImpulseNeutralSourceImporter.Repair30MaterialSemantic(stockSlots[index], importedIdentities ??
                                throw new InvalidDataException("Repair30 prefab material identity map absent."));
                        if (Array.IndexOf(entry.materials, semantic) < 0)
                            throw new InvalidDataException("Pinned source material identity is missing: mesh=" + entry.name +
                                " slot=" + index + " actual=" + stockSlots[index].name + " semantic=" + semantic);
                        if (selected != null) assigned[index] = selected[index];
                        else if (!materials.TryGetValue(stockSlots[index].name, out assigned[index]))
                            throw new InvalidDataException("Pinned neutral material mapping is missing.");
                        if (assigned[index] == null || (selected != null &&
                            (assigned[index].shader == null || !assigned[index].shader.name.StartsWith(
                                "Dvoroviki/ImpulseNeutral", StringComparison.Ordinal))))
                            throw new InvalidDataException("Verified production material is missing.");
                    }
                    renderer.sharedMaterials = assigned;
                }
                if (mapped.Count != renderers.Length ||
                    FindUniqueTransform(instance.transform, materialsByMesh == null ? data.head_socket : "Head") == null ||
                    FindUniqueTransform(instance.transform, materialsByMesh == null ? data.hair_attachment : "HairAttachment") == null)
                    throw new InvalidDataException("Head/HairAttachment or mesh coverage is incomplete.");
                GameObject? saved = PrefabUtility.SaveAsPrefabAsset(instance, prefabPath);
                if (saved == null)
                    throw new IOException("Unity did not persist the owned production prefab.");
                AssetDatabase.SaveAssets();
                foreach (MeshRenderer renderer in saved.GetComponentsInChildren<MeshRenderer>(true))
                {
                    MeshFilter? filter = renderer.GetComponent<MeshFilter>();
                    if (filter == null || filter.sharedMesh == null ||
                        !AssetDatabase.GetAssetPath(filter.sharedMesh).StartsWith(
                            derived + "/Meshes/", StringComparison.Ordinal))
                        throw new IOException("Saved production prefab lost its proven mesh override.");
                }
                return saved;
            }
            finally { UnityEngine.Object.DestroyImmediate(instance); }
        }

        public static string UniquePathFromRoot(Transform root, string exactName)
        {
            Transform? found = FindUniqueTransform(root, exactName);
            if (found == null || found == root)
                throw new InvalidDataException("Unique frozen attachment was not imported: " + exactName);
            var parts = new Stack<string>();
            Transform? cursor = found;
            while (cursor != null && cursor != root)
            { parts.Push(cursor.name); cursor = cursor.parent; }
            if (cursor != root) throw new InvalidDataException("Attachment escapes the prefab root.");
            return string.Join("/", parts.ToArray());
        }

        private static MeshRenderer FindUniqueRenderer(MeshRenderer[] renderers, string name)
        {
            MeshRenderer? found = null;
            foreach (MeshRenderer candidate in renderers)
                if (string.Equals(candidate.name, name, StringComparison.Ordinal))
                {
                    if (found != null) throw new InvalidDataException("Duplicate frozen mesh name: " + name);
                    found = candidate;
                }
            return found ?? throw new InvalidDataException("Frozen mesh was not imported: " + name);
        }

        private static Transform? FindUniqueTransform(Transform root, string name)
        {
            Transform? found = null;
            foreach (Transform candidate in root.GetComponentsInChildren<Transform>(true))
                if (string.Equals(candidate.name, name, StringComparison.Ordinal))
                {
                    if (found != null)
                        throw new InvalidDataException("Duplicate attachment name: " + name);
                    found = candidate;
                }
            return found;
        }

        private static string AbsolutePrefabPath(string path) => Path.GetFullPath(Path.Combine(
            Application.dataPath, path.Substring("Assets/".Length)));

        [Serializable] private sealed class MeshManifest
        {
            public string schema = string.Empty;
            public int contract_revision;
            public string root = string.Empty, head_socket = string.Empty,
                hair_attachment = string.Empty;
            public MeshManifestEntry[] meshes = Array.Empty<MeshManifestEntry>();
        }
        [Serializable] private sealed class MeshManifestEntry
        {
            public string name = string.Empty;
            public string[] materials = Array.Empty<string>();
        }
    }
}
