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
    /// <summary>Test-only material-ID and eye-depth passes; product assets are read-only.</summary>
    public sealed class B1HeroUv01RepairMaterialDepthTests
    {
        private const string BindingPath =
            "Assets/Dvoroviki/HeadquartersDelivery/HeroContent/B1HeroBinding.asset";
        private const string MaterialPath =
            "Assets/Dvoroviki/HeadquartersDelivery/HeroContent/Materials/B1_Impulse_Skin2_Composite.mat";
        private const string PrefabPath =
            "Assets/Dvoroviki/HeadquartersDelivery/HeroContent/B1HeroFull.prefab";
        private const string ShaderPath =
            "Assets/Dvoroviki/HeadquartersDelivery/Tests/Fixtures/Uv01Repair01/" +
            "Uv01MaterialIdDepth.shader";
        private const int Width = 512;
        private const int Height = 768;

        [UnityTest]
        public IEnumerator MaterialIdAndRawEyeDepthAtTheTwoSavedCameraPoses()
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
                BindingPath) ?? throw new InvalidDataException("Accepted B1 hero binding missing.");
            Assert.IsTrue(binding.TryValidate(out string reason), reason);
            Shader shader = AssetDatabase.LoadAssetAtPath<Shader>(ShaderPath) ??
                throw new InvalidDataException("Test-only material/depth shader did not import.");
            Assert.IsTrue(shader.isSupported);
            Assert.AreEqual("Hidden/Dvoroviki/Uv01MaterialIdDepth", shader.name);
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
                GameObject baseline = CreateClone(binding.NeutralPrefab!);
                try
                {
                    SetPreviewLight(baseline);
                    CaptureRgb(baseline, view, Path.Combine(output,
                        view.Name + "-normal-color.png"), null);
                }
                finally { baseline.SetActive(false); UnityEngine.Object.Destroy(baseline); }
                yield return null;

                GameObject diagnostic = CreateClone(binding.NeutralPrefab!);
                var owned = new List<Material>();
                try
                {
                    int identified = AssignDiagnosticMaterials(diagnostic, binding.HairRootPath,
                        shader, owned);
                    Assert.Greater(identified, 5);
                    CaptureRgb(diagnostic, view, Path.Combine(output,
                        view.Name + "-material-id.png"), Path.Combine(output,
                        view.Name + "-material-id.rgb24"));
                    foreach (Material material in owned) material.SetFloat("_DepthMode", 1f);
                    DepthSummary depth = CaptureDepth(diagnostic, view,
                        Path.Combine(output, view.Name + "-eye-depth.rgba32f"),
                        Path.Combine(output, view.Name + "-eye-depth-preview.png"));
                    WriteNew(Path.Combine(output, view.Name + "-depth-summary.json"),
                        "{\"view\":\"" + view.Name + "\",\"finite_pixels\":" +
                        depth.FinitePixels + ",\"minimum_eye_depth_m\":" +
                        Number(depth.Minimum) + ",\"maximum_eye_depth_m\":" +
                        Number(depth.Maximum) + "}");
                }
                finally
                {
                    diagnostic.SetActive(false);
                    UnityEngine.Object.Destroy(diagnostic);
                    foreach (Material material in owned) UnityEngine.Object.Destroy(material);
                }
                yield return null;
            }
            Assert.AreEqual(materialSha, HashExact(MaterialPath, 1784));
            Assert.AreEqual(prefabSha, HashExact(PrefabPath, 73348));
            WriteNew(Path.Combine(output, "capture-contract.json"),
                "{\"state\":\"UV01_MATERIAL_ID_AND_EYE_DEPTH_DIAGNOSTIC\"," +
                "\"hypothesis\":\"oral/base material boundary or depth conflict\"," +
                "\"same_mesh_pose_camera\":true," +
                "\"normal_color_uses_accepted_maps\":true," +
                "\"views\":[\"front\",\"threequarter\"]," +
                "\"resolution\":[512,768],\"orthographic_half_height\":0.28," +
                "\"near_clip_m\":0.01,\"far_clip_m\":20.0," +
                "\"depth_raw_format\":\"RGBA32F_LE\"," +
                "\"depth_red_channel\":\"positive_view_space_meters\"," +
                "\"depth_pixel_origin\":\"bottom_left\"," +
                "\"depth_preview_gray_range_m\":[2.0,3.5]," +
                "\"id_raw_format\":\"RGB24\",\"id_pixel_origin\":\"bottom_left\"," +
                "\"id_map\":{\"1\":\"Base.slot0 red\"," +
                "\"2\":\"Base.slot1 green\"," +
                "\"3\":\"Base.slot2 blue\"," +
                "\"4\":\"Base.slot3 yellow\"," +
                "\"5\":\"Mouth_Cavity magenta\"," +
                "\"6\":\"other body cyan\",\"7\":\"hair white\"}," +
                "\"temporary_materials_destroyed\":true," +
                "\"protected_material_sha256\":\"" + materialSha + "\"," +
                "\"protected_prefab_sha256\":\"" + prefabSha + "\"}");
        }

        private static GameObject CreateClone(GameObject prefab)
        {
            GameObject model = UnityEngine.Object.Instantiate(prefab);
            model.name = "B1Uv01RepairOwnedClone";
            model.transform.position = Vector3.zero;
            model.SetActive(true);
            SetLayer(model.transform);
            return model;
        }

        private static int AssignDiagnosticMaterials(GameObject model, string hairPath,
            Shader shader, List<Material> owned)
        {
            Transform hair = model.transform.Find(hairPath) ??
                throw new InvalidDataException("Accepted hair subtree missing.");
            int baseRenderers = 0, mouthRenderers = 0, slotsMade = 0;
            foreach (MeshRenderer renderer in model.GetComponentsInChildren<MeshRenderer>(true))
            {
                Material[] slots = renderer.sharedMaterials;
                if (renderer.name == "Neutral_Impulse_Base")
                { Assert.AreEqual(4, slots.Length); baseRenderers++; }
                if (renderer.name == "Neutral_Impulse_Mouth_Cavity") mouthRenderers++;
                for (int index = 0; index < slots.Length; index++)
                {
                    int id = renderer.name == "Neutral_Impulse_Base" ? index + 1 :
                        renderer.name == "Neutral_Impulse_Mouth_Cavity" ? 5 :
                        renderer.transform.IsChildOf(hair) ? 7 : 6;
                    Material material = new Material(shader)
                        { name = "B1Uv01TestOnlyId" + id };
                    material.SetColor("_IdColor", IdColor(id));
                    material.SetFloat("_DepthMode", 0f);
                    slots[index] = material;
                    owned.Add(material);
                    slotsMade++;
                }
                renderer.sharedMaterials = slots;
            }
            Assert.AreEqual(1, baseRenderers);
            Assert.AreEqual(1, mouthRenderers);
            return slotsMade;
        }

        private static Color IdColor(int id) => id switch
        {
            1 => Color.red,
            2 => Color.green,
            3 => Color.blue,
            4 => Color.yellow,
            5 => Color.magenta,
            6 => Color.cyan,
            7 => Color.white,
            _ => throw new ArgumentOutOfRangeException(nameof(id))
        };

        private static void SetPreviewLight(GameObject model)
        {
            var block = new MaterialPropertyBlock();
            foreach (MeshRenderer renderer in model.GetComponentsInChildren<MeshRenderer>(true))
            {
                renderer.GetPropertyBlock(block);
                block.SetFloat("_PreviewLightingEnabled", 1f);
                block.SetVector("_PreviewKeyDirection",
                    new Vector4(.15f, .55f, 1f, 0f).normalized);
                block.SetColor("_PreviewKeyColor", new Color(.9f, .9f, .9f, 1f));
                block.SetFloat("_PreviewAmbient", .42f);
                renderer.SetPropertyBlock(block);
            }
        }

        private static void SetLayer(Transform root)
        {
            root.gameObject.layer = 30;
            for (int index = 0; index < root.childCount; index++) SetLayer(root.GetChild(index));
        }

        private static void ConfigureCamera(Camera camera, View view, RenderTexture target)
        {
            camera.enabled = false;
            camera.cullingMask = 1 << 30;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            camera.allowHDR = target.format == RenderTextureFormat.ARGBFloat;
            camera.allowMSAA = false;
            camera.orthographic = true;
            camera.orthographicSize = .28f;
            camera.nearClipPlane = .01f;
            camera.farClipPlane = 20f;
            camera.transform.position = view.Camera;
            camera.transform.LookAt(view.Focus, Vector3.up);
            camera.targetTexture = target;
        }

        private static void CaptureRgb(GameObject model, View view,
            string pngPath, string? rawPath)
        {
            var cameraObject = new GameObject("B1Uv01RepairCaptureCamera", typeof(Camera));
            Camera camera = cameraObject.GetComponent<Camera>();
            var target = new RenderTexture(Width, Height, 24,
                RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            Texture2D? pixels = null;
            RenderTexture? previous = RenderTexture.active;
            try
            {
                ConfigureCamera(camera, view, target);
                Assert.IsTrue(target.Create());
                camera.Render();
                RenderTexture.active = target;
                pixels = new Texture2D(Width, Height, TextureFormat.RGB24, false, true);
                pixels.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
                pixels.Apply(false, false);
                WriteNew(pngPath, pixels.EncodeToPNG());
                if (rawPath != null) WriteNew(rawPath, pixels.GetRawTextureData());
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

        private static DepthSummary CaptureDepth(GameObject model, View view,
            string rawPath, string previewPath)
        {
            var cameraObject = new GameObject("B1Uv01RepairDepthCamera", typeof(Camera));
            Camera camera = cameraObject.GetComponent<Camera>();
            var target = new RenderTexture(Width, Height, 24,
                RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            Texture2D? pixels = null, preview = null;
            RenderTexture? previous = RenderTexture.active;
            try
            {
                ConfigureCamera(camera, view, target);
                Assert.IsTrue(target.Create());
                camera.Render();
                RenderTexture.active = target;
                pixels = new Texture2D(Width, Height, TextureFormat.RGBAFloat, false, true);
                pixels.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
                pixels.Apply(false, false);
                byte[] raw = pixels.GetRawTextureData();
                Assert.AreEqual(Width * Height * 16, raw.Length);
                WriteNew(rawPath, raw);
                Color[] values = pixels.GetPixels();
                var grayscale = new Color32[values.Length];
                int count = 0;
                float minimum = float.PositiveInfinity, maximum = float.NegativeInfinity;
                for (int index = 0; index < values.Length; index++)
                {
                    float depth = values[index].r;
                    if (depth > 0f && !float.IsNaN(depth) && !float.IsInfinity(depth))
                    {
                        count++;
                        minimum = Mathf.Min(minimum, depth);
                        maximum = Mathf.Max(maximum, depth);
                        byte gray = (byte)Mathf.RoundToInt(Mathf.Clamp01((depth - 2f) / 1.5f) * 255f);
                        grayscale[index] = new Color32(gray, gray, gray, 255);
                    }
                    else grayscale[index] = new Color32(0, 0, 0, 255);
                }
                Assert.Greater(count, 1000);
                Assert.Greater(minimum, 0f);
                Assert.Greater(maximum, minimum);
                preview = new Texture2D(Width, Height, TextureFormat.RGB24, false, true);
                preview.SetPixels32(grayscale);
                preview.Apply(false, false);
                WriteNew(previewPath, preview.EncodeToPNG());
                return new DepthSummary(count, minimum, maximum);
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
            string? value = Environment.GetEnvironmentVariable("DV_B1_HERO_UV01_REPAIR_ID_ROOT");
            string project = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            string expected = Path.Combine(project, "builds", "DV-B1-HERO001",
                "uv01-repair01", "material-id-attempt01");
            if (string.IsNullOrWhiteSpace(value) || !Path.IsPathFullyQualified(value) ||
                !string.Equals(Path.GetFullPath(value), expected,
                    StringComparison.OrdinalIgnoreCase))
                throw new IOException("Exact fresh UV01 material-ID output required.");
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

        private readonly struct DepthSummary
        {
            public DepthSummary(int finitePixels, float minimum, float maximum)
            { FinitePixels = finitePixels; Minimum = minimum; Maximum = maximum; }
            public int FinitePixels { get; }
            public float Minimum { get; }
            public float Maximum { get; }
        }
    }
}
#endif
