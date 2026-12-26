#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using Dvoroviki.Headquarters.Client;
using Dvoroviki.ImpulseRuntime.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Dvoroviki.ImpulseRuntime.Tests.Editor
{
    /// <summary>Actual frozen source and the production path, never a synthetic hero substitute.</summary>
    public sealed class ImpulseNeutralActualImportTests
    {
        private const string Art = "Assets/Dvoroviki/ImpulseRuntime/Art/";
        private const string ScenePath = "Assets/Dvoroviki/Headquarters/Scenes/HeadquartersB0.unity";
        private const string ArtistPrefix =
            "art/impulse_model_v001/character_prep_v001/unity_neutral_fix01/bundle/";
        private const string ManifestSha =
            "740c5439cdc74761847188a9e9234d97fbc0b9966df017ee1d2a4a7f2f1c9df3";
        private const string SamplesSha =
            "42f139a29e7b6960353f4e75d0f2e84252ea9e56d1b9886c6d8f3cd66925267a";
        private const string OriginalSceneSha =
            "2dcfa62516c1b2c07c25ef0c69af3f3a2a1220a6d19600deba96f70feaadbdfe";
        private const float PositionLimit = 2e-7f;
        private const float UvLimit = 2e-7f;
        private const float NormalLimit = 2e-5f;

        [Test]
        public void ImportPinnedBodyHairThenBindProductionPrefabToExistingG3Scene()
        {
            Assert.IsTrue(Application.isBatchMode,
                "Do not overwrite an interactive user's loaded HQ scene.");
            string manifestPath = AbsoluteAsset(Art + "neutral_manifest.json");
            Assert.AreEqual(ManifestSha, Sha256(manifestPath));
            Manifest manifest = JsonUtility.FromJson<Manifest>(File.ReadAllText(manifestPath));
            Assert.IsNotNull(manifest);
            Assert.IsNotNull(manifest.files);
            Assert.AreEqual(20, manifest.files.Length);
            var pins = new List<ImpulseNeutralFilePin>();
            foreach (ManifestFile file in manifest.files)
            {
                Assert.IsTrue(file.path.StartsWith(ArtistPrefix, StringComparison.Ordinal));
                Assert.IsFalse(file.path.Contains(".."));
                string assetPath = Art + file.path.Substring(ArtistPrefix.Length);
                Assert.AreEqual(file.bytes, new FileInfo(AbsoluteAsset(assetPath)).Length);
                pins.Add(new ImpulseNeutralFilePin
                { AssetPath = assetPath, Sha256 = file.sha256 });
            }
            pins.Add(new ImpulseNeutralFilePin
            { AssetPath = Art + "neutral_manifest.json", Sha256 = ManifestSha });
            var request = new ImpulseNeutralImportRequest
            {
                FbxAssetPath = ImpulseNeutralImportPolicy.FbxPath,
                ProductionPrefabAssetPath = ImpulseNeutralProductionPrefab.PrefabPath,
                BindingAssetPath = ImpulseNeutralProductionPrefab.BindingPath,
                BodyRootPath = ".", HairRootPath = "HairAttachment",
                ViewDirection = Vector3.forward,
                FilePins = pins.ToArray()
            };
            Assert.IsTrue(ImpulseNeutralSourceImporter.TryValidateRequest(request, out string reason),
                reason);
            GameObject raw = ImpulseNeutralSourceImporter.VerifyAndImportRaw(request);
            var modelImport = AssetImporter.GetAtPath(request.FbxAssetPath) as ModelImporter;
            Assert.IsNotNull(modelImport);
            Assert.AreEqual(ModelImporterNormals.Import, modelImport!.importNormals);
            Assert.AreEqual(ModelImporterMeshCompression.Off, modelImport.meshCompression);
            Assert.IsFalse(modelImport.generateSecondaryUV);
            Assert.IsTrue(modelImport.isReadable);
            Assert.IsFalse(modelImport.importAnimation);
            var hairColorImport = AssetImporter.GetAtPath(Art +
                "textures/Color_07f59ce418c1_c7c781d4cb.jpg")
                as TextureImporter;
            Assert.IsNotNull(hairColorImport);
            Assert.IsTrue(hairColorImport!.sRGBTexture);
            Assert.AreEqual(8192, hairColorImport.maxTextureSize);
            var ormImport = AssetImporter.GetAtPath(Art +
                "textures/ORM_07f59ce418c1_401c8bcbe6.jpg")
                as TextureImporter;
            Assert.IsNotNull(ormImport);
            Assert.IsFalse(ormImport!.sRGBTexture);

            string samplePath = Path.GetFullPath(Path.Combine(Application.dataPath,
                "..", "..", "reports", "DV-M1-IMPULSE-NEUTRAL001", "UNITY02",
                "diagnostic_expected_reflected.json"));
            Assert.AreEqual(SamplesSha, Sha256(samplePath));
            ExpectedSet expected = JsonUtility.FromJson<ExpectedSet>(File.ReadAllText(samplePath));
            Assert.IsNotNull(expected);
            Assert.AreEqual(26, expected.meshes.Length);
            Assert.AreEqual(1664, expected.sample_count);
            CheckStockMeshes(raw, expected); // Reflected global FBX handedness, all 26 meshes.
            CheckAttachments(raw);

            TextAsset meshManifest = AssetDatabase.LoadAssetAtPath<TextAsset>(Art + "mesh_manifest.json");
            Assert.IsNotNull(meshManifest);
            IReadOnlyDictionary<string, Mesh> adaptedMeshes =
                ImpulseNeutralPinnedProductionMap.BuildVerified(raw);
            IReadOnlyDictionary<string, Material> materials =
                ImpulseNeutralMaterialAdapter.CreateFreshMaterials();
            GameObject production = ImpulseNeutralProductionPrefab.CreateFresh(raw,
                materials, meshManifest, adaptedMeshes);
            request.HairRootPath = ImpulseNeutralProductionPrefab.UniquePathFromRoot(
                production.transform, "HairAttachment");
            ImpulseNeutralBinding binding = ImpulseNeutralSourceImporter.ImportVerified(request);
            Assert.IsTrue(binding.TryValidate(out reason), reason);
            Assert.AreEqual(request.ProductionPrefabAssetPath,
                AssetDatabase.GetAssetPath(binding.NeutralPrefab));
            Assert.IsFalse(string.IsNullOrEmpty(AssetDatabase.AssetPathToGUID(
                request.BindingAssetPath)));

            string sceneFile = AbsoluteAsset(ScenePath);
            Assert.AreEqual(OriginalSceneSha, Sha256(sceneFile));
            Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            GameObject root = FindOneRoot(scene, "HeadquartersB0SyntheticRoot");
            HeadquartersB0View view = root.GetComponent<HeadquartersB0View>();
            Assert.IsNotNull(view);
            view.SetNeutralPreviewBinding(binding);
            EditorUtility.SetDirty(view);
            Assert.IsTrue(EditorSceneManager.SaveScene(scene, ScenePath, false));
            scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            root = FindOneRoot(scene, "HeadquartersB0SyntheticRoot");
            view = root.GetComponent<HeadquartersB0View>();
            var serialized = new SerializedObject(view);
            Assert.AreSame(binding,
                serialized.FindProperty("neutralPreviewBinding").objectReferenceValue);
            Debug.Log("IMPULSE_ACTUAL_IMPORT_PASS meshes=26 sampled_corners=1664 " +
                "source_fbx_sha=" + binding.SourceFbxSha256 +
                " binding_guid=" + AssetDatabase.AssetPathToGUID(request.BindingAssetPath) +
                " scene_sha=" + Sha256(sceneFile));
        }

        private static void CheckStockMeshes(GameObject raw, ExpectedSet expected)
        {
            MeshRenderer[] renderers = raw.GetComponentsInChildren<MeshRenderer>(true);
            Assert.AreEqual(26, renderers.Length, "Frozen mesh renderer cardinality.");
            foreach (ExpectedMesh row in expected.meshes)
            {
                MeshRenderer renderer = FindOneRenderer(renderers, row.name);
                Mesh mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
                Assert.IsNotNull(mesh);
                long triangles = 0;
                for (int submesh = 0; submesh < mesh.subMeshCount; submesh++)
                    triangles += mesh.GetIndexCount(submesh) / 3;
                Assert.AreEqual(row.source_triangles, triangles,
                    row.name + " triangulation/count correspondence");
                Vector3[] vertices = mesh.vertices;
                Vector3[] normals = mesh.normals;
                Vector2[] uv0 = mesh.uv;
                Vector2[] uv1 = mesh.uv2;
                Assert.AreEqual(vertices.Length, normals.Length, row.name + " imported normals");
                Assert.AreEqual(vertices.Length, uv0.Length, row.name + " imported UV0");
                if (row.samples[0].has_uv1)
                    Assert.AreEqual(vertices.Length, uv1.Length, row.name + " reserved UV2");
                Matrix4x4 model = renderer.transform.localToWorldMatrix;
                Matrix4x4 normalMatrix = model.inverse.transpose;
                var world = new Vector3[vertices.Length];
                for (int index = 0; index < world.Length; index++)
                    world[index] = model.MultiplyPoint3x4(vertices[index]);
                float maximumPosition = 0f, maximumUv = 0f, maximumNormal = 0f;
                foreach (ExpectedCorner sample in row.samples)
                {
                    bool matched = false;
                    for (int index = 0; index < world.Length; index++)
                    {
                        float position = MaximumDifference(world[index],
                            new Vector3(sample.px, sample.py, sample.pz));
                        if (position > PositionLimit) continue;
                        float uv = MaximumDifference(uv0[index],
                            new Vector2(sample.u0, sample.v0));
                        if (sample.has_uv1)
                            uv = Mathf.Max(uv, MaximumDifference(uv1[index],
                                new Vector2(sample.u1, sample.v1)));
                        if (uv > UvLimit) continue;
                        Vector3 normal = normalMatrix.MultiplyVector(normals[index]).normalized;
                        float normalError = MaximumDifference(normal,
                            new Vector3(sample.nx, sample.ny, sample.nz));
                        if (normalError > NormalLimit) continue;
                        maximumPosition = Mathf.Max(maximumPosition, position);
                        maximumUv = Mathf.Max(maximumUv, uv);
                        maximumNormal = Mathf.Max(maximumNormal, normalError);
                        matched = true;
                        break;
                    }
                    if (!matched)
                        Assert.Fail("UNITY_STOCK_FIDELITY_NOT_READY mesh=" + row.name +
                            " source_corner=" + sample.corner +
                            " Unity split vertices cannot match position<=2e-7m, UV<=2e-7, " +
                            "normal<=2e-5 in measured global (-x,z,-y) axis conversion.");
                }
                Debug.Log("UNITY_STOCK_MESH_PASS id=" + row.id + " name=" + row.name +
                    " source_vertices=" + row.source_vertex_count +
                    " Unity_vertices=" + vertices.Length + " triangles=" + triangles +
                    " samples=" + row.samples.Length +
                    " max_position_m=" + maximumPosition.ToString("R", CultureInfo.InvariantCulture) +
                    " max_uv=" + maximumUv.ToString("R", CultureInfo.InvariantCulture) +
                    " max_normal=" + maximumNormal.ToString("R", CultureInfo.InvariantCulture));
            }
        }

        private static void CheckAttachments(GameObject raw)
        {
            Transform head = FindOneTransform(raw.transform, "Head");
            Transform hair = FindOneTransform(raw.transform, "HairAttachment");
            // The diagnostic measured one global source-to-Unity handedness map
            // (-x,z,-y); never compare mixed-unit 4x4 fields to metres.
            Vector3 expectedHead = new Vector3(-.003610061714425683f,
                .8224374055862427f, -.009856394492089748f);
            Vector3 expectedHair = new Vector3(-2.3283064365386963e-10f,
                .9460000395774841f, -.003000004217028618f);
            LogAttachment("Head", head);
            LogAttachment("HairAttachment", hair);
            float headError = MaximumDifference(head.position, expectedHead);
            float hairError = MaximumDifference(hair.position, expectedHair);
            Assert.LessOrEqual(headError, PositionLimit,
                "Imported Head world position differs from the pinned source point.");
            Assert.LessOrEqual(hairError, PositionLimit,
                "Imported HairAttachment world position differs from the pinned source point.");
            Debug.Log("UNITY_ATTACHMENTS_POSITION_PASS head_error_m=" +
                headError.ToString("R", CultureInfo.InvariantCulture) +
                " hair_error_m=" + hairError.ToString("R", CultureInfo.InvariantCulture) +
                " axes/handedness/scale=logged_separately_not_accepted");
        }

        private static Transform FindOneTransform(Transform root, string name)
        {
            Transform? found = null;
            foreach (Transform candidate in root.GetComponentsInChildren<Transform>(true))
                if (candidate.name == name)
                {
                    if (found != null)
                        throw new InvalidDataException("Duplicate imported attachment: " + name);
                    found = candidate;
                }
            return found ?? throw new InvalidDataException("Missing imported attachment: " + name);
        }

        private static void LogAttachment(string name, Transform node)
        {
            Matrix4x4 matrix = node.localToWorldMatrix;
            string[] cells = new string[16];
            for (int row = 0; row < 4; row++)
                for (int column = 0; column < 4; column++)
                    cells[row * 4 + column] = matrix[row, column].ToString("R",
                        CultureInfo.InvariantCulture);
            Debug.Log("UNITY_ATTACHMENT_ACTUAL name=" + name + " matrix_row_major=[" +
                string.Join(",", cells) + "] position=" + node.position.ToString("F9") +
                " right=" + node.right.ToString("F9") +
                " up=" + node.up.ToString("F9") +
                " forward=" + node.forward.ToString("F9") +
                " lossy_scale=" + node.lossyScale.ToString("F9") +
                " determinant=" + matrix.determinant.ToString("R", CultureInfo.InvariantCulture));
        }

        private static MeshRenderer FindOneRenderer(MeshRenderer[] renderers, string name)
        {
            MeshRenderer? found = null;
            foreach (MeshRenderer renderer in renderers)
                if (renderer.name == name)
                {
                    if (found != null) throw new InvalidDataException("Duplicate imported mesh: " + name);
                    found = renderer;
                }
            return found ?? throw new InvalidDataException("Missing imported mesh: " + name);
        }

        private static GameObject FindOneRoot(Scene scene, string name)
        {
            GameObject? found = null;
            foreach (GameObject root in scene.GetRootGameObjects())
                if (root.name == name)
                {
                    if (found != null) throw new InvalidDataException("Duplicate HQ root.");
                    found = root;
                }
            return found ?? throw new InvalidDataException("Saved HQ root is missing.");
        }

        private static float MaximumDifference(Vector3 left, Vector3 right) => Mathf.Max(
            Mathf.Abs(left.x - right.x), Mathf.Abs(left.y - right.y),
            Mathf.Abs(left.z - right.z));
        private static float MaximumDifference(Vector2 left, Vector2 right) => Mathf.Max(
            Mathf.Abs(left.x - right.x), Mathf.Abs(left.y - right.y));

        private static string AbsoluteAsset(string path) => Path.GetFullPath(Path.Combine(
            Application.dataPath, path.Substring("Assets/".Length)));
        private static string Sha256(string path)
        {
            using (var stream = File.OpenRead(path))
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        }

        [Serializable] private sealed class Manifest
        {
            public ManifestFile[] files = Array.Empty<ManifestFile>();
        }
        [Serializable] private sealed class ManifestFile
        {
            public string path = string.Empty, sha256 = string.Empty;
            public long bytes;
        }
        [Serializable] private sealed class ExpectedSet
        {
            public ExpectedMesh[] meshes = Array.Empty<ExpectedMesh>();
            public int sample_count;
        }
        [Serializable] private sealed class ExpectedMesh
        {
            public int id, corner_count, source_vertex_count, source_triangles;
            public string name = string.Empty;
            public ExpectedCorner[] samples = Array.Empty<ExpectedCorner>();
        }
        [Serializable] private sealed class ExpectedCorner
        {
            public int corner;
            public float px, py, pz, nx, ny, nz, u0, v0, u1, v1;
            public bool has_uv1;
        }
    }
}
