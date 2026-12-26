#nullable enable
#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Dvoroviki.ImpulseRuntime;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Dvoroviki.HeadquartersDelivery.Tests.Editor
{
    /// <summary>Read-only, bounded snapshot of the exact static UV01 diagnostic model.</summary>
    public sealed class B1HeroUv01CrosswalkSnapshotTests
    {
        private const string BindingPath =
            "Assets/Dvoroviki/HeadquartersDelivery/HeroContent/B1HeroBinding.asset";
        private const string PrefabPath =
            "Assets/Dvoroviki/HeadquartersDelivery/HeroContent/B1HeroFull.prefab";
        private const long MaximumOutputBytes = 32L * 1024L * 1024L;

        [Test]
        public void ExportFrozenStaticMeshAndCameraFactsWithoutRendering()
        {
            Assert.IsTrue(BitConverter.IsLittleEndian);
            string output = RequiredOutput();
            Assert.IsFalse(Directory.Exists(output), "Snapshot output must be fresh.");
            var pins = new Dictionary<string, Pin>(StringComparer.Ordinal);
            PinAsset(BindingPath, pins);
            PinAsset(PrefabPath, pins);
            Assert.AreEqual("3dad12763b26a35ca8757b723a5aff878bb8b26e64e7c0bd6df2de5260493524",
                pins[PrefabPath].sha256, "Frozen UV01 diagnostic prefab changed.");
            ImpulseNeutralBinding binding = AssetDatabase.LoadAssetAtPath<ImpulseNeutralBinding>(
                BindingPath) ?? throw new InvalidDataException("Accepted binding missing.");
            Assert.IsTrue(binding.TryValidate(out string reason), reason);
            Assert.AreEqual(PrefabPath, AssetDatabase.GetAssetPath(binding.NeutralPrefab));
            const string fbxPath = "Assets/Dvoroviki/ImpulseRuntime/Art/Impulse_Neutral.fbx";
            PinAsset(fbxPath, pins);
            Assert.AreEqual(binding.SourceFbxSha256, pins[fbxPath].sha256,
                "Accepted binding's source FBX pin drifted.");

            GameObject model = UnityEngine.Object.Instantiate(binding.NeutralPrefab!);
            model.name = "B1Uv01CrosswalkReadOnlyClone";
            model.transform.position = Vector3.zero; // Same operation as both saved UV01 captures.
            model.SetActive(true);
            try
            {
                Assert.AreEqual(0, model.GetComponentsInChildren<SkinnedMeshRenderer>(true).Length,
                    "This contract is for a static bake, not an unobserved skinned pose.");
                var selected = new List<MeshRecord>();
                var excluded = new List<string>();
                int baseCount = 0;
                long totalBytes = 0;
                int ordinal = 0;
                Directory.CreateDirectory(output);
                foreach (MeshRenderer renderer in model.GetComponentsInChildren<MeshRenderer>(true))
                {
                    string path = HierarchyPath(model.transform, renderer.transform);
                    if (!Relevant(renderer.name))
                    {
                        excluded.Add(path);
                        continue;
                    }
                    if (renderer.name == "Neutral_Impulse_Base") baseCount++;
                    Mesh mesh = renderer.GetComponent<MeshFilter>()?.sharedMesh ??
                        throw new InvalidDataException("Selected renderer has no mesh: " + path);
                    string meshPath = AssetDatabase.GetAssetPath(mesh);
                    if (string.IsNullOrEmpty(meshPath))
                        throw new InvalidDataException("Selected mesh has no source asset: " + path);
                    PinAsset(meshPath, pins);
                    Material[] materials = renderer.sharedMaterials;
                    Assert.GreaterOrEqual(materials.Length, mesh.subMeshCount, path);
                    var slots = new MaterialRecord[materials.Length];
                    for (int slot = 0; slot < materials.Length; slot++)
                    {
                        Material material = materials[slot] ??
                            throw new InvalidDataException("Null material in " + path);
                        string materialPath = AssetDatabase.GetAssetPath(material);
                        if (string.IsNullOrEmpty(materialPath))
                            throw new InvalidDataException("Material has no asset path: " + path);
                        PinAsset(materialPath, pins);
                        slots[slot] = new MaterialRecord
                        {
                            slot = slot, name = material.name, asset = materialPath,
                            guid = AssetDatabase.AssetPathToGUID(materialPath)
                        };
                    }
                    string fileName = "mesh" + ordinal.ToString("D2") + ".bin";
                    string binaryPath = Path.Combine(output, fileName);
                    int[] indexCounts = ExportBinary(mesh, binaryPath);
                    long bytes = new FileInfo(binaryPath).Length;
                    totalBytes = checked(totalBytes + bytes);
                    Assert.Less(totalBytes, MaximumOutputBytes,
                        "UV01 crosswalk binary exceeds bounded output.");
                    selected.Add(new MeshRecord
                    {
                        path = path,
                        activeInHierarchy = renderer.gameObject.activeInHierarchy,
                        meshName = mesh.name,
                        meshAsset = meshPath,
                        meshGuid = AssetDatabase.AssetPathToGUID(meshPath),
                        binary = fileName,
                        binaryBytes = bytes,
                        binarySha256 = HashFile(binaryPath),
                        vertexCount = mesh.vertexCount,
                        submeshCount = mesh.subMeshCount,
                        indexCounts = indexCounts,
                        indexFormat = mesh.indexFormat.ToString(),
                        blendShapeCount = mesh.blendShapeCount,
                        materials = slots,
                        localToWorldRowMajor = Matrix(renderer.localToWorldMatrix),
                        worldToLocalRowMajor = Matrix(renderer.worldToLocalMatrix),
                        hierarchy = Hierarchy(model.transform, renderer.transform)
                    });
                    ordinal++;
                }
                Assert.AreEqual(1, baseCount, "Exactly one accepted Base is required.");
                Assert.Greater(selected.Count, 2, "Oral occluders were not found.");
                var pinList = new List<Pin>(pins.Values);
                pinList.Sort((a, b) => string.CompareOrdinal(a.asset, b.asset));
                var snapshot = new Snapshot
                {
                    schema = "B1_UV01_UNITY_STATIC_CROSSWALK02_1",
                    state = "READ_ONLY_STATIC_BAKE_NO_RENDER",
                    sourceCapture = "B1HeroUv01RepairMaterialDepthTests and B1HeroUv01RepairNormalUvTests",
                    bindingPath = BindingPath,
                    bindingGuid = AssetDatabase.AssetPathToGUID(BindingPath),
                    prefabPath = PrefabPath,
                    prefabGuid = AssetDatabase.AssetPathToGUID(PrefabPath),
                    modelCloneRootLocalToWorldRowMajor = Matrix(model.transform.localToWorldMatrix),
                    skinningState = "N/A: accepted prefab contains zero SkinnedMeshRenderer and binding validates static-only components; no runtime morph weights inferred",
                    meshBinaryFormat = "little-endian int32 vertexCount, int32 submeshCount, vertexCount float32 XYZ positions, vertexCount float32 XYZ normals, vertexCount float32 UV0, then for each submesh int32 indexCount and indexCount int32 GetIndices indices (baseVertex applied)",
                    meshCoordinateConvention = "Unity mesh local coordinates; localToWorld and worldToLocal matrices row-major m00..m33; camera worldToCamera and projection likewise; no arbitrary fitted transform",
                    models = selected.ToArray(),
                    excludedRendererPaths = excluded.ToArray(),
                    exclusionLimit = "Hair, EyeSurface and RefUpperPosterior meshes excluded; no claim about their occlusion. Base and named mouth cavity, tongue, gums and teeth retained.",
                    views = new[]
                    {
                        CameraView("front", new Vector3(0f, .89f, 2.8f), new Vector3(0f, .89f, 0f)),
                        CameraView("threequarter", new Vector3(.65f, 1.02f, 2.5f), new Vector3(0f, .89f, 0f))
                    },
                    sourcePins = pinList.ToArray()
                };
                string manifest = Path.Combine(output, "snapshot.json");
                WriteNew(manifest, new UTF8Encoding(false, true).GetBytes(
                    JsonUtility.ToJson(snapshot, true) + "\n"));
                totalBytes = checked(totalBytes + new FileInfo(manifest).Length);
                Assert.Less(totalBytes, MaximumOutputBytes, "UV01 total output exceeds 32 MiB.");
                foreach (Pin pin in pinList)
                    Assert.AreEqual(pin.sha256, HashFile(AbsoluteAsset(pin.asset)),
                        "Read-only source changed: " + pin.asset);
                Debug.Log("UV01_CROSSWALK02_STATIC_SNAPSHOT_PASS meshes=" + selected.Count +
                    " excluded=" + excluded.Count + " bytes=" + totalBytes);
            }
            finally
            {
                model.SetActive(false);
                UnityEngine.Object.DestroyImmediate(model);
            }
        }

        private static bool Relevant(string name) =>
            name == "Neutral_Impulse_Base" ||
            name.Contains("Mouth_Cavity", StringComparison.Ordinal) ||
            name.Contains("Tongue", StringComparison.Ordinal) ||
            name.Contains("Gum", StringComparison.Ordinal) ||
            name.Contains("Tooth", StringComparison.Ordinal);

        private static int[] ExportBinary(Mesh mesh, string path)
        {
            Vector3[] vertices = mesh.vertices;
            Vector3[] normals = mesh.normals;
            Vector2[] uv = mesh.uv;
            Assert.AreEqual(mesh.vertexCount, vertices.Length);
            Assert.AreEqual(vertices.Length, normals.Length, mesh.name + " normal count");
            Assert.AreEqual(vertices.Length, uv.Length, mesh.name + " UV0 count");
            var counts = new int[mesh.subMeshCount];
            using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            using var writer = new BinaryWriter(file, Encoding.UTF8, true);
            writer.Write(vertices.Length);
            writer.Write(mesh.subMeshCount);
            foreach (Vector3 point in vertices) { writer.Write(point.x); writer.Write(point.y); writer.Write(point.z); }
            foreach (Vector3 normal in normals) { writer.Write(normal.x); writer.Write(normal.y); writer.Write(normal.z); }
            foreach (Vector2 point in uv) { writer.Write(point.x); writer.Write(point.y); }
            for (int slot = 0; slot < mesh.subMeshCount; slot++)
            {
                Assert.AreEqual(MeshTopology.Triangles, mesh.GetTopology(slot));
                int[] indices = mesh.GetIndices(slot);
                Assert.AreEqual(0, indices.Length % 3);
                counts[slot] = indices.Length;
                writer.Write(indices.Length);
                foreach (int index in indices) writer.Write(index);
            }
            writer.Flush();
            file.Flush(true);
            return counts;
        }

        private static ViewRecord CameraView(string name, Vector3 position, Vector3 focus)
        {
            var holder = new GameObject("B1Uv01CrosswalkCamera", typeof(Camera));
            try
            {
                Camera camera = holder.GetComponent<Camera>();
                camera.enabled = false;
                camera.orthographic = true;
                camera.orthographicSize = .28f;
                camera.nearClipPlane = .01f;
                camera.farClipPlane = 20f;
                camera.aspect = 512f / 768f; // The saved capture target size, no RT created.
                holder.transform.position = position;
                holder.transform.LookAt(focus, Vector3.up);
                return new ViewRecord
                {
                    name = name, position = V3(position), focus = V3(focus),
                    rotationXyzw = Q(holder.transform.rotation),
                    width = 512, height = 768,
                    orthographicHalfHeight = .28f, nearClip = .01f, farClip = 20f,
                    localToWorldRowMajor = Matrix(holder.transform.localToWorldMatrix),
                    worldToCameraRowMajor = Matrix(camera.worldToCameraMatrix),
                    projectionRowMajor = Matrix(camera.projectionMatrix),
                    convention = "CPU Camera matrices for saved LookAt/orthographic rig; pixel origin bottom-left; no RenderTexture, GPU projection or raster result"
                };
            }
            finally { UnityEngine.Object.DestroyImmediate(holder); }
        }

        private static TransformRecord[] Hierarchy(Transform root, Transform leaf)
        {
            var stack = new Stack<Transform>();
            for (Transform? cursor = leaf; cursor != null; cursor = cursor.parent)
            {
                stack.Push(cursor);
                if (cursor == root) break;
            }
            Assert.AreSame(root, stack.Peek());
            var nodes = new List<TransformRecord>();
            while (stack.Count > 0)
            {
                Transform node = stack.Pop();
                nodes.Add(new TransformRecord
                {
                    name = node.name,
                    localPosition = V3(node.localPosition),
                    localRotationXyzw = Q(node.localRotation),
                    localScale = V3(node.localScale),
                    localToWorldRowMajor = Matrix(node.localToWorldMatrix)
                });
            }
            return nodes.ToArray();
        }

        private static string HierarchyPath(Transform root, Transform leaf)
        {
            var names = new Stack<string>();
            for (Transform? cursor = leaf; cursor != null; cursor = cursor.parent)
            {
                names.Push(cursor.name);
                if (cursor == root) break;
            }
            return string.Join("/", names);
        }

        private static float[] V3(Vector3 v) => new[] { v.x, v.y, v.z };
        private static float[] Q(Quaternion q) => new[] { q.x, q.y, q.z, q.w };
        private static float[] Matrix(Matrix4x4 m) => new[]
        {
            m.m00, m.m01, m.m02, m.m03,
            m.m10, m.m11, m.m12, m.m13,
            m.m20, m.m21, m.m22, m.m23,
            m.m30, m.m31, m.m32, m.m33
        };

        private static string RequiredOutput()
        {
            string? value = Environment.GetEnvironmentVariable("DV_B1_HERO_UV01_CROSSWALK02_ROOT");
            string project = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            string expected = Path.Combine(project, "builds", "DV-B1-HERO001", "uv01-crosswalk02",
                "snapshot-attempt01");
            if (string.IsNullOrWhiteSpace(value) || !Path.IsPathFullyQualified(value) ||
                !string.Equals(Path.GetFullPath(value), expected, StringComparison.OrdinalIgnoreCase))
                throw new IOException("Exact fresh UV01 CROSSWALK02 output root required.");
            return expected;
        }

        private static void PinAsset(string asset, Dictionary<string, Pin> pins)
        {
            if (pins.ContainsKey(asset)) return;
            string full = AbsoluteAsset(asset);
            var info = new FileInfo(full);
            if (!info.Exists) throw new FileNotFoundException("Pinned source missing", full);
            pins.Add(asset, new Pin
            {
                asset = asset, guid = AssetDatabase.AssetPathToGUID(asset),
                bytes = info.Length, sha256 = HashFile(full)
            });
        }

        private static string AbsoluteAsset(string asset)
        {
            if (!asset.StartsWith("Assets/", StringComparison.Ordinal) || asset.Contains(".."))
                throw new InvalidDataException("Unsafe asset path: " + asset);
            string root = Path.GetFullPath(Application.dataPath);
            string full = Path.GetFullPath(Path.Combine(root,
                asset.Substring(7).Replace('/', Path.DirectorySeparatorChar)));
            if (!full.StartsWith(root + Path.DirectorySeparatorChar,
                    StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Asset escaped Assets: " + asset);
            return full;
        }

        private static string HashFile(string path)
        {
            using var file = File.OpenRead(path);
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(file)).Replace("-", string.Empty)
                .ToLowerInvariant();
        }

        private static void WriteNew(string path, byte[] bytes)
        {
            using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            file.Write(bytes, 0, bytes.Length);
            file.Flush(true);
        }

        [Serializable] private sealed class Snapshot
        {
            public string schema = string.Empty, state = string.Empty, sourceCapture = string.Empty;
            public string bindingPath = string.Empty, bindingGuid = string.Empty;
            public string prefabPath = string.Empty, prefabGuid = string.Empty;
            public float[] modelCloneRootLocalToWorldRowMajor = Array.Empty<float>();
            public string skinningState = string.Empty, meshBinaryFormat = string.Empty;
            public string meshCoordinateConvention = string.Empty, exclusionLimit = string.Empty;
            public MeshRecord[] models = Array.Empty<MeshRecord>();
            public string[] excludedRendererPaths = Array.Empty<string>();
            public ViewRecord[] views = Array.Empty<ViewRecord>();
            public Pin[] sourcePins = Array.Empty<Pin>();
        }

        [Serializable] private sealed class MeshRecord
        {
            public string path = string.Empty, meshName = string.Empty, meshAsset = string.Empty;
            public string meshGuid = string.Empty, binary = string.Empty, binarySha256 = string.Empty;
            public long binaryBytes;
            public int vertexCount, submeshCount, blendShapeCount;
            public int[] indexCounts = Array.Empty<int>();
            public string indexFormat = string.Empty;
            public bool activeInHierarchy;
            public MaterialRecord[] materials = Array.Empty<MaterialRecord>();
            public float[] localToWorldRowMajor = Array.Empty<float>();
            public float[] worldToLocalRowMajor = Array.Empty<float>();
            public TransformRecord[] hierarchy = Array.Empty<TransformRecord>();
        }

        [Serializable] private sealed class MaterialRecord
        {
            public int slot;
            public string name = string.Empty, asset = string.Empty, guid = string.Empty;
        }

        [Serializable] private sealed class TransformRecord
        {
            public string name = string.Empty;
            public float[] localPosition = Array.Empty<float>();
            public float[] localRotationXyzw = Array.Empty<float>();
            public float[] localScale = Array.Empty<float>();
            public float[] localToWorldRowMajor = Array.Empty<float>();
        }

        [Serializable] private sealed class ViewRecord
        {
            public string name = string.Empty, convention = string.Empty;
            public float[] position = Array.Empty<float>(), focus = Array.Empty<float>();
            public float[] rotationXyzw = Array.Empty<float>();
            public int width, height;
            public float orthographicHalfHeight, nearClip, farClip;
            public float[] localToWorldRowMajor = Array.Empty<float>();
            public float[] worldToCameraRowMajor = Array.Empty<float>();
            public float[] projectionRowMajor = Array.Empty<float>();
        }

        [Serializable] private sealed class Pin
        {
            public string asset = string.Empty, guid = string.Empty, sha256 = string.Empty;
            public long bytes;
        }
    }
}
#endif
