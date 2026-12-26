#nullable enable
#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Dvoroviki.ImpulseRuntime;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace Dvoroviki.HeadquartersDelivery.Tests.PlayMode
{
    /// <summary>Controlled temporary shading/sampling factors, never a product material edit.</summary>
    public sealed class B1HeroCorrection02Uv01DiagnosticTests
    {
        private const string BindingPath =
            "Assets/Dvoroviki/HeadquartersDelivery/HeroContent/B1HeroBinding.asset";
        private const string MaterialPath =
            "Assets/Dvoroviki/HeadquartersDelivery/HeroContent/Materials/B1_Impulse_Skin2_Composite.mat";
        private const string PrefabPath =
            "Assets/Dvoroviki/HeadquartersDelivery/HeroContent/B1HeroFull.prefab";

        [UnityTest]
        public IEnumerator SameMeshPoseCameraMaterialFactorsAtMouthAndNeck()
        {
            string output = RequiredOutput();
            Assert.IsFalse(Directory.Exists(output));
            Directory.CreateDirectory(output);
            string materialSha = HashExact(MaterialPath, 1784);
            string prefabSha = HashExact(PrefabPath, 73348);
            Assert.AreEqual("0a0153b21eec2763b523b2439fbaef8804252b85fd1e53719975c0cdb1da764e",
                materialSha);
            Assert.AreEqual("3dad12763b26a35ca8757b723a5aff878bb8b26e64e7c0bd6df2de5260493524",
                prefabSha);
            ImpulseNeutralBinding binding = AssetDatabase.LoadAssetAtPath<ImpulseNeutralBinding>(
                BindingPath) ?? throw new InvalidDataException("B1 hero binding missing.");
            Assert.IsTrue(binding.TryValidate(out string reason), reason);
            Material baseMaterial = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath) ??
                throw new InvalidDataException("Pinned B1 skin material missing.");
            Assert.AreEqual("Assets/Dvoroviki/HeadquartersDelivery/HeroContent/Inputs/" +
                "Skin2Correction01/skin2_albedo.png",
                AssetDatabase.GetAssetPath(baseMaterial.GetTexture("_BaseMap")));
            var views = new[]
            {
                new View("front", new Vector3(0f, .89f, 2.8f),
                    new Vector3(0f, .89f, 0f)),
                new View("threequarter", new Vector3(.65f, 1.02f, 2.5f),
                    new Vector3(0f, .89f, 0f))
            };
            var factors = new[]
            {
                Factor.Baseline, Factor.AmbientOnly, Factor.FlatBase,
                Factor.FlatBaseAmbient, Factor.FlatBodyAmbient
            };
            var frames = new Dictionary<string, Color32[]>(StringComparer.Ordinal);
            foreach (Factor factor in factors)
            {
                GameObject model = UnityEngine.Object.Instantiate(binding.NeutralPrefab!);
                model.name = "B1Uv01TemporaryDiagnostic";
                model.transform.position = Vector3.zero;
                model.SetActive(true);
                SetLayer(model.transform);
                var ownedMaterials = new List<Material>();
                try
                {
                    ApplyFactor(model, binding.HairRootPath, baseMaterial, factor,
                        ownedMaterials);
                    foreach (View view in views)
                    {
                        string key = factor + "-" + view.Name;
                        frames.Add(key, Capture(model, view,
                            Path.Combine(output, key + ".png")));
                    }
                }
                finally
                {
                    model.SetActive(false);
                    UnityEngine.Object.Destroy(model);
                    foreach (Material material in ownedMaterials)
                        UnityEngine.Object.Destroy(material);
                }
                yield return null;
            }
            Assert.AreEqual(materialSha, HashExact(MaterialPath, 1784));
            Assert.AreEqual(prefabSha, HashExact(PrefabPath, 73348));
            WriteNew(Path.Combine(output, "factor-contract.json"),
                "{\"state\":\"BOUNDED_UV01_DIAGNOSTIC_NOT_ART_FIX\"," +
                "\"same_mesh_pose_camera\":true," +
                "\"protected_material_sha256\":\"" + materialSha + "\"," +
                "\"factors\":[\"Baseline\",\"AmbientOnly\",\"FlatBase\"," +
                "\"FlatBaseAmbient\",\"FlatBodyAmbient\"]," +
                "\"views\":[\"front\",\"threequarter\"]," +
                "\"baseline_ambient_front_changed\":" + Changed(frames,
                    "Baseline-front", "AmbientOnly-front") + "," +
                "\"baseline_flatbase_front_changed\":" + Changed(frames,
                    "Baseline-front", "FlatBase-front") + "," +
                "\"flatbase_flatbody_front_changed\":" + Changed(frames,
                    "FlatBaseAmbient-front", "FlatBodyAmbient-front") + "," +
                "\"diagnostic_materials_destroyed\":true," +
                "\"owner_art_accepted\":false}");
        }

        private static void ApplyFactor(GameObject model, string hairPath,
            Material baseMaterial, Factor factor, List<Material> owned)
        {
            bool ambientOnly = factor == Factor.AmbientOnly ||
                factor == Factor.FlatBaseAmbient || factor == Factor.FlatBodyAmbient;
            Transform hair = model.transform.Find(hairPath) ??
                throw new InvalidDataException("Approved hair subtree missing.");
            int baseCount = 0;
            var block = new MaterialPropertyBlock();
            foreach (MeshRenderer renderer in model.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (renderer.name == "Neutral_Impulse_Base") baseCount++;
                renderer.GetPropertyBlock(block);
                block.SetFloat("_PreviewLightingEnabled", 1f);
                block.SetVector("_PreviewKeyDirection",
                    new Vector4(.15f, .55f, 1f, 0f).normalized);
                block.SetColor("_PreviewKeyColor", ambientOnly ? Color.black :
                    new Color(.9f, .9f, .9f, 1f));
                block.SetFloat("_PreviewAmbient", ambientOnly ? 1f : .42f);
                renderer.SetPropertyBlock(block);
                Material[] slots = renderer.sharedMaterials;
                if (factor == Factor.FlatBodyAmbient && !renderer.transform.IsChildOf(hair))
                {
                    for (int index = 0; index < slots.Length; index++)
                    {
                        Material flat = new Material(baseMaterial.shader)
                            { name = "B1Uv01FlatBodyTemporary" };
                        ConfigureFlat(flat);
                        slots[index] = flat;
                        owned.Add(flat);
                    }
                    renderer.sharedMaterials = slots;
                }
                else if (renderer.name == "Neutral_Impulse_Base")
                {
                    if (factor == Factor.FlatBase || factor == Factor.FlatBaseAmbient)
                    {
                        Material flat = new Material(slots[0])
                            { name = "B1Uv01FlatBaseTemporary" };
                        ConfigureFlat(flat);
                        slots[0] = flat;
                        renderer.sharedMaterials = slots;
                        owned.Add(flat);
                    }
                }
            }
            if (factor == Factor.FlatBodyAmbient)
            {
                // Base was replaced in the all-body branch, not omitted.
                Assert.IsNotEmpty(owned);
            }
            Assert.AreEqual(1, baseCount);
        }

        private static void ConfigureFlat(Material material)
        {
            material.SetColor("_BaseColor", new Color(.75f, .75f, .75f, 1f));
            material.SetFloat("_UseBaseMap", 0f);
            material.SetFloat("_UseRoughnessMap", 0f);
            material.SetFloat("_UseORMMap", 0f);
            material.SetFloat("_UseNormalMap", 0f);
            material.SetFloat("_HairMode", 0f);
            material.SetFloat("_Roughness", 1f);
        }

        private static void SetLayer(Transform node)
        {
            node.gameObject.layer = 30;
            for (int index = 0; index < node.childCount; index++)
                SetLayer(node.GetChild(index));
        }

        private static Color32[] Capture(GameObject model, View view, string path)
        {
            var cameraObject = new GameObject("B1Uv01DiagnosticCamera", typeof(Camera));
            Camera camera = cameraObject.GetComponent<Camera>();
            var target = new RenderTexture(512, 768, 24, RenderTextureFormat.ARGB32);
            Texture2D? pixels = null;
            RenderTexture? previous = RenderTexture.active;
            try
            {
                camera.enabled = false;
                camera.cullingMask = 1 << 30;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(.02f, .04f, .06f);
                camera.allowHDR = false;
                camera.allowMSAA = false;
                camera.orthographic = true;
                camera.orthographicSize = .28f;
                camera.nearClipPlane = .01f;
                camera.farClipPlane = 20f;
                camera.transform.position = view.Camera;
                camera.transform.LookAt(view.Focus, Vector3.up);
                camera.targetTexture = target;
                Assert.IsTrue(target.Create());
                camera.Render();
                RenderTexture.active = target;
                pixels = new Texture2D(512, 768, TextureFormat.RGB24, false);
                pixels.ReadPixels(new Rect(0, 0, 512, 768), 0, 0);
                pixels.Apply(false, false);
                Color32[] colors = pixels.GetPixels32();
                WriteNew(path, pixels.EncodeToPNG());
                Assert.Greater(colors.Select(c => c.r * 65536 + c.g * 256 + c.b)
                    .Distinct().Count(), 12);
                return colors;
            }
            finally
            {
                RenderTexture.active = previous;
                camera.targetTexture = null;
                target.Release();
                UnityEngine.Object.Destroy(target);
                UnityEngine.Object.Destroy(cameraObject);
                if (pixels != null) UnityEngine.Object.Destroy(pixels);
            }
        }

        private static int Changed(Dictionary<string, Color32[]> frames,
            string before, string after)
        {
            Color32[] a = frames[before], b = frames[after];
            Assert.AreEqual(a.Length, b.Length);
            int changed = 0;
            for (int index = 0; index < a.Length; index++)
                if (a[index].r != b[index].r || a[index].g != b[index].g ||
                    a[index].b != b[index].b) changed++;
            return changed;
        }

        private static string HashExact(string assetPath, int bytes)
        {
            string path = Path.GetFullPath(Path.Combine(Application.dataPath,
                assetPath.Substring(7).Replace('/', Path.DirectorySeparatorChar)));
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (stream.Length != bytes) throw new InvalidDataException("Protected B1 asset length drift.");
            using SHA256 hash = SHA256.Create();
            return BitConverter.ToString(hash.ComputeHash(stream)).Replace("-", string.Empty)
                .ToLowerInvariant();
        }

        private static string RequiredOutput()
        {
            string? value = Environment.GetEnvironmentVariable("DV_B1_HERO_CORRECTION02_DIAG_ROOT");
            string project = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            string expected = Path.Combine(project, "builds", "DV-B1-HERO001", "correction02",
                "uv01-diagnostic-attempt01");
            if (string.IsNullOrWhiteSpace(value) || !Path.IsPathFullyQualified(value) ||
                !string.Equals(Path.GetFullPath(value), expected, StringComparison.OrdinalIgnoreCase))
                throw new IOException("Exact fresh UV01 diagnostic output required.");
            return expected;
        }

        private static void WriteNew(string path, string value) =>
            WriteNew(path, new UTF8Encoding(false, true).GetBytes(value + "\n"));
        private static void WriteNew(string path, byte[] bytes)
        {
            using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            file.Write(bytes, 0, bytes.Length);
            file.Flush(true);
        }

        private enum Factor
        { Baseline, AmbientOnly, FlatBase, FlatBaseAmbient, FlatBodyAmbient }
        private readonly struct View
        {
            public View(string name, Vector3 camera, Vector3 focus)
            { Name = name; Camera = camera; Focus = focus; }
            public string Name { get; }
            public Vector3 Camera { get; }
            public Vector3 Focus { get; }
        }
    }
}
#endif
