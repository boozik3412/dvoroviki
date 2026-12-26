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
        {
            if (raw == null || materials == null || meshManifest == null ||
                adaptedMeshes == null)
                throw new ArgumentNullException(nameof(raw));
            if (AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) != null ||
                File.Exists(AbsolutePrefabPath()))
                throw new IOException("Fresh production neutral prefab target is required.");
            MeshManifest data = JsonUtility.FromJson<MeshManifest>(meshManifest.text);
            if (data == null || data.meshes == null || data.meshes.Length != 26 ||
                data.root != "Impulse_Neutral" || data.head_socket != "Head" ||
                data.hair_attachment != "HairAttachment")
                throw new InvalidDataException("Pinned neutral mesh manifest is incomplete.");
            GameObject instance = UnityEngine.Object.Instantiate(raw);
            instance.name = "Impulse_Neutral_Production";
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
                const string derived = "Assets/Dvoroviki/ImpulseRuntime/Art/Derived";
                if (!AssetDatabase.IsValidFolder(derived) ||
                    AssetDatabase.IsValidFolder(derived + "/Meshes"))
                    throw new IOException("Fresh owned derived mesh folder is required.");
                AssetDatabase.CreateFolder(derived, "Meshes");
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
                    string adaptedPath = derived + "/Meshes/" + entry.name + ".asset";
                    if (AssetDatabase.LoadAssetAtPath<Mesh>(adaptedPath) != null ||
                        File.Exists(Path.GetFullPath(Path.Combine(Application.dataPath,
                            adaptedPath.Substring("Assets/".Length)))))
                        throw new IOException("Derived mesh asset target is occupied.");
                    AssetDatabase.CreateAsset(adapted, adaptedPath);
                    filter!.sharedMesh = adapted;
                    var assigned = new Material[mesh.subMeshCount];
                    for (int index = 0; index < assigned.Length; index++)
                        if (stockSlots[index] == null ||
                            Array.IndexOf(entry.materials, stockSlots[index].name) < 0 ||
                            !materials.TryGetValue(stockSlots[index].name, out assigned[index]) ||
                            assigned[index] == null)
                            throw new InvalidDataException("Pinned neutral material mapping is missing.");
                    renderer.sharedMaterials = assigned;
                }
                if (mapped.Count != renderers.Length ||
                    FindUniqueTransform(instance.transform, data.head_socket) == null ||
                    FindUniqueTransform(instance.transform, data.hair_attachment) == null)
                    throw new InvalidDataException("Head/HairAttachment or mesh coverage is incomplete.");
                GameObject? saved = PrefabUtility.SaveAsPrefabAsset(instance, PrefabPath);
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

        private static string AbsolutePrefabPath() => Path.GetFullPath(Path.Combine(
            Application.dataPath, PrefabPath.Substring("Assets/".Length)));

        [Serializable] private sealed class MeshManifest
        {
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
