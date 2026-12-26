#nullable enable
#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Dvoroviki.ImpulseRuntime;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace Dvoroviki.HeadquartersDelivery.Tests.PlayMode
{
    /// <summary>Second and last bounded hypothesis: authored normal/UV discontinuities.</summary>
    public sealed class B1HeroUv01RepairNormalUvTests
    {
        private const string BindingPath =
            "Assets/Dvoroviki/HeadquartersDelivery/HeroContent/B1HeroBinding.asset";
        private const string MaterialPath =
            "Assets/Dvoroviki/HeadquartersDelivery/HeroContent/Materials/B1_Impulse_Skin2_Composite.mat";
        private const string PrefabPath =
            "Assets/Dvoroviki/HeadquartersDelivery/HeroContent/B1HeroFull.prefab";
        private const string ShaderPath =
            "Assets/Dvoroviki/HeadquartersDelivery/Tests/Fixtures/Uv01Repair01/Uv01NormalUv.shader";
        private const int Width = 512;
        private const int Height = 768;

        [UnityTest]
        public IEnumerator ProtectedNormalAndUv0FieldsAtSavedCameraPoses()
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
                BindingPath) ?? throw new InvalidDataException("Accepted hero binding missing.");
            Assert.IsTrue(binding.TryValidate(out string reason), reason);
            Shader shader = AssetDatabase.LoadAssetAtPath<Shader>(ShaderPath) ??
                throw new InvalidDataException("Test-only normal/UV shader missing.");
            Assert.IsTrue(shader.isSupported);
            Assert.AreEqual("Hidden/Dvoroviki/Uv01NormalUv", shader.name);
            Assert.IsTrue(SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBFloat));
            Assert.IsTrue(SystemInfo.SupportsTextureFormat(TextureFormat.RGBAFloat));
            Assert.IsTrue(BitConverter.IsLittleEndian);
            var views = new[]
            {
                new View("front", new Vector3(0f, .89f, 2.8f),
                    new Vector3(0f, .89f, 0f)),
                new View("threequarter", new Vector3(.65f, 1.02f, 2.5f),
                    new Vector3(0f, .89f, 0f))
            };
            foreach (View view in views)
            {
                GameObject model = UnityEngine.Object.Instantiate(binding.NeutralPrefab!);
                model.name = "B1Uv01NormalUvOwnedClone";
                model.transform.position = Vector3.zero;
                model.SetActive(true);
                SetLayer(model.transform);
                var owned = new List<Material>();
                try
                {
                    int slots = AssignShader(model, shader, owned);
                    Assert.Greater(slots, 5);
                    FieldSummary normal = Capture(model, view, "normal", output);
                    foreach (Material material in owned)
                        material.SetFloat("_DiagnosticMode", 1f);
                    FieldSummary uv = Capture(model, view, "uv0", output);
                    WriteNew(Path.Combine(output, view.Name + "-field-summary.json"),
                        "{\"view\":\"" + view.Name + "\",\"normal_pixels\":" +
                        normal.CoveredPixels + ",\"normal_x_min\":" + Number(normal.MinX) +
                        ",\"normal_x_max\":" + Number(normal.MaxX) +
                        ",\"uv_pixels\":" + uv.CoveredPixels +
                        ",\"uv_u_min\":" + Number(uv.MinX) +
                        ",\"uv_u_max\":" + Number(uv.MaxX) +
                        ",\"uv_v_min\":" + Number(uv.MinY) +
                        ",\"uv_v_max\":" + Number(uv.MaxY) + "}");
                }
                finally
                {
                    model.SetActive(false);
                    UnityEngine.Object.Destroy(model);
                    foreach (Material material in owned) UnityEngine.Object.Destroy(material);
                }
                yield return null;
            }
            Assert.AreEqual(materialSha, HashExact(MaterialPath, 1784));
            Assert.AreEqual(prefabSha, HashExact(PrefabPath, 73348));
            WriteNew(Path.Combine(output, "capture-contract.json"),
                "{\"state\":\"UV01_PROTECTED_NORMAL_UV0_DIAGNOSTIC_ONLY\"," +
                "\"hypothesis\":\"authored normal or UV0 discontinuity at oral/collar boundary\"," +
                "\"same_mesh_pose_camera_as_material_id\":true," +
                "\"views\":[\"front\",\"threequarter\"]," +
                "\"resolution\":[512,768],\"orthographic_half_height\":0.28," +
                "\"raw_format\":\"RGBA32F_LE\",\"pixel_origin\":\"bottom_left\"," +
                "\"normal_channels\":\"world_xyz\",\"uv0_channels\":\"uv0_xy\"," +
                "\"coverage_alpha\":1," +
                "\"temporary_materials_destroyed\":true," +
                "\"protected_material_sha256\":\"" + materialSha + "\"," +
                "\"protected_prefab_sha256\":\"" + prefabSha + "\"}");
        }

        private static int AssignShader(GameObject model, Shader shader, List<Material> owned)
        {
            int slotsMade = 0;
            foreach (MeshRenderer renderer in model.GetComponentsInChildren<MeshRenderer>(true))
            {
                Material[] slots = renderer.sharedMaterials;
                for (int index = 0; index < slots.Length; index++)
                {
                    Material material = new Material(shader)
                        { name = "B1Uv01NormalUvTestOnly" };
                    material.SetFloat("_DiagnosticMode", 0f);
                    slots[index] = material;
                    owned.Add(material);
                    slotsMade++;
                }
                renderer.sharedMaterials = slots;
            }
            return slotsMade;
        }

        private static FieldSummary Capture(GameObject model, View view,
            string field, string output)
        {
            var cameraObject = new GameObject("B1Uv01NormalUvCamera", typeof(Camera));
            Camera camera = cameraObject.GetComponent<Camera>();
            var target = new RenderTexture(Width, Height, 24,
                RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            Texture2D? pixels = null, preview = null;
            RenderTexture? previous = RenderTexture.active;
            try
            {
                camera.enabled = false;
                camera.cullingMask = 1 << 30;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(0f, 0f, 0f, 0f);
                camera.allowHDR = true;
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
                pixels = new Texture2D(Width, Height, TextureFormat.RGBAFloat, false, true);
                pixels.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
                pixels.Apply(false, false);
                byte[] raw = pixels.GetRawTextureData();
                Assert.AreEqual(Width * Height * 16, raw.Length);
                WriteNew(Path.Combine(output, view.Name + "-" + field + ".rgba32f"), raw);
                Color[] values = pixels.GetPixels();
                var colors = new Color32[values.Length];
                int covered = 0;
                float minX = float.PositiveInfinity, maxX = float.NegativeInfinity;
                float minY = float.PositiveInfinity, maxY = float.NegativeInfinity;
                for (int index = 0; index < values.Length; index++)
                {
                    Color value = values[index];
                    if (value.a > .5f && !float.IsNaN(value.r) &&
                        !float.IsInfinity(value.r) && !float.IsNaN(value.g) &&
                        !float.IsInfinity(value.g))
                    {
                        covered++;
                        minX = Mathf.Min(minX, value.r);
                        maxX = Mathf.Max(maxX, value.r);
                        minY = Mathf.Min(minY, value.g);
                        maxY = Mathf.Max(maxY, value.g);
                        float r = field == "normal" ? value.r * .5f + .5f : value.r;
                        float g = field == "normal" ? value.g * .5f + .5f : value.g;
                        float b = field == "normal" ? value.b * .5f + .5f : 0f;
                        colors[index] = new Color32((byte)Mathf.RoundToInt(Mathf.Clamp01(r) * 255f),
                            (byte)Mathf.RoundToInt(Mathf.Clamp01(g) * 255f),
                            (byte)Mathf.RoundToInt(Mathf.Clamp01(b) * 255f), 255);
                    }
                    else colors[index] = new Color32(0, 0, 0, 255);
                }
                Assert.Greater(covered, 1000);
                Assert.Greater(maxX, minX);
                preview = new Texture2D(Width, Height, TextureFormat.RGB24, false, true);
                preview.SetPixels32(colors);
                preview.Apply(false, false);
                WriteNew(Path.Combine(output, view.Name + "-" + field + "-preview.png"),
                    preview.EncodeToPNG());
                return new FieldSummary(covered, minX, maxX, minY, maxY);
            }
            finally
            {
                RenderTexture.active = previous;
                camera.targetTexture = null;
                target.Release();
                UnityEngine.Object.Destroy(target);
                UnityEngine.Object.Destroy(cameraObject);
                if (pixels != null) UnityEngine.Object.Destroy(pixels);
                if (preview != null) UnityEngine.Object.Destroy(preview);
            }
        }

        private static void SetLayer(Transform root)
        {
            root.gameObject.layer = 30;
            for (int index = 0; index < root.childCount; index++) SetLayer(root.GetChild(index));
        }

        private static string HashExact(string assetPath, int expectedBytes)
        {
            string path = Path.GetFullPath(Path.Combine(Application.dataPath,
                assetPath.Substring(7).Replace('/', Path.DirectorySeparatorChar)));
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (stream.Length != expectedBytes)
                throw new InvalidDataException("Protected B1 asset length drift: " + assetPath);
            using SHA256 hash = SHA256.Create();
            return BitConverter.ToString(hash.ComputeHash(stream)).Replace("-", string.Empty)
                .ToLowerInvariant();
        }

        private static string RequiredOutput()
        {
            string? value = Environment.GetEnvironmentVariable("DV_B1_HERO_UV01_REPAIR_NORMAL_UV_ROOT");
            string project = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            string expected = Path.Combine(project, "builds", "DV-B1-HERO001",
                "uv01-repair01", "normal-uv-attempt01");
            if (string.IsNullOrWhiteSpace(value) || !Path.IsPathFullyQualified(value) ||
                !string.Equals(Path.GetFullPath(value), expected,
                    StringComparison.OrdinalIgnoreCase))
                throw new IOException("Exact fresh UV01 normal/UV output required.");
            return expected;
        }

        private static string Number(float value) =>
            value.ToString("R", System.Globalization.CultureInfo.InvariantCulture);

        private static void WriteNew(string path, string text) =>
            WriteNew(path, new UTF8Encoding(false, true).GetBytes(text + "\n"));
        private static void WriteNew(string path, byte[] bytes)
        {
            using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            file.Write(bytes, 0, bytes.Length);
            file.Flush(true);
        }

        private readonly struct View
        {
            public View(string name, Vector3 camera, Vector3 focus)
            { Name = name; Camera = camera; Focus = focus; }
            public string Name { get; }
            public Vector3 Camera { get; }
            public Vector3 Focus { get; }
        }

        private readonly struct FieldSummary
        {
            public FieldSummary(int coveredPixels, float minX, float maxX, float minY, float maxY)
            { CoveredPixels = coveredPixels; MinX = minX; MaxX = maxX;
                MinY = minY; MaxY = maxY; }
            public int CoveredPixels { get; }
            public float MinX { get; }
            public float MaxX { get; }
            public float MinY { get; }
            public float MaxY { get; }
        }
    }
}
#endif
