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
    /// <summary>Four unchanged-camera color frames and two actual raster receipts; no product mutation.</summary>
    public sealed class B1HeroUv01RestorationVisualTests
    {
        private const string BindingPath = "Assets/Dvoroviki/HeadquartersDelivery/HeroContent/B1HeroBinding.asset";
        private const string MaterialPath = "Assets/Dvoroviki/HeadquartersDelivery/HeroContent/Materials/B1_Impulse_Skin2_Composite.mat";
        private const string InputRoot = "Assets/Dvoroviki/HeadquartersDelivery/HeroContent/Inputs/";
        private const string ShaderPath = "Assets/Dvoroviki/HeadquartersDelivery/Tests/Fixtures/B1HeroUv01RestorationRaster.shader";
        private const int Width = 512, Height = 768;

        [UnityTest]
        public IEnumerator AcceptedNeutralSameCameraPairs() => Run(false);

        [UnityTest]
        public IEnumerator SixSavedRasterCases() => Run(true);

        private static IEnumerator Run(bool rasterOnly)
        {
            string output = RequiredOutput(rasterOnly);
            Assert.IsFalse(Directory.Exists(output));
            Directory.CreateDirectory(output);
            ImpulseNeutralBinding binding = AssetDatabase.LoadAssetAtPath<ImpulseNeutralBinding>(BindingPath) ??
                throw new InvalidDataException("Accepted static binding missing.");
            Assert.IsTrue(binding.TryValidate(out string reason), reason);
            Material restored = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath) ??
                throw new InvalidDataException("Restoration material missing.");
            Assert.AreEqual(InputRoot + "Uv01Restoration01/skin2_albedo.png",
                AssetDatabase.GetAssetPath(restored.GetTexture("_BaseMap")));
            Assert.AreEqual(InputRoot + "Uv01Restoration01/skin2_roughness.png",
                AssetDatabase.GetAssetPath(restored.GetTexture("_RoughnessMap")));
            string materialHash = HashAsset(MaterialPath);
            string prefabHash = HashAsset(AssetDatabase.GetAssetPath(binding.NeutralPrefab));
            string bindingHash = HashAsset(BindingPath);
            Texture2D oldAlbedo = AssetDatabase.LoadAssetAtPath<Texture2D>(
                InputRoot + "Skin2Correction01/skin2_albedo.png") ?? throw new InvalidDataException("Accepted baseline albedo missing.");
            Texture2D oldRoughness = AssetDatabase.LoadAssetAtPath<Texture2D>(
                InputRoot + "Skin2Correction01/skin2_roughness.png") ?? throw new InvalidDataException("Accepted baseline roughness missing.");
            Shader rasterShader = AssetDatabase.LoadAssetAtPath<Shader>(ShaderPath) ??
                throw new InvalidDataException("Owned raster shader missing.");
            Assert.IsTrue(rasterShader.isSupported);
            Assert.IsTrue(SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBFloat));
            var baseline = new Material(restored) { name = "B1Uv01AcceptedBaselineOwned" };
            baseline.SetTexture("_BaseMap", oldAlbedo);
            baseline.SetTexture("_RoughnessMap", oldRoughness);
            var receipts = new List<ViewReceipt>();
            try
            {
                foreach (View view in new[]
                {
                    new View("front", new Vector3(0f, .89f, 2.8f)),
                    new View("threequarter", new Vector3(.65f, 1.02f, 2.5f))
                })
                {
                    GameObject model = Clone(binding.NeutralPrefab!);
                    try
                    {
                        if (rasterOnly)
                        {
                            receipts.Add(CaptureRaster(model, view, rasterShader, output));
                        }
                        else
                        {
                            MeshRenderer body = Base(model);
                            Material[] originalSlots = body.sharedMaterials;
                            Assert.AreEqual(4, originalSlots.Length);
                            Material[] oldSlots = (Material[])originalSlots.Clone();
                            oldSlots[0] = baseline;
                            body.sharedMaterials = oldSlots;
                            byte[] oldPixels = CaptureColor(model, view, output, "accepted", out ViewReceipt facts);
                            body.sharedMaterials = originalSlots;
                            byte[] newPixels = CaptureColor(model, view, output, "restored", out ViewReceipt restoredFacts);
                            CollectionAssert.AreEqual(facts.worldToCameraRowMajor, restoredFacts.worldToCameraRowMajor);
                            CollectionAssert.AreEqual(facts.projectionRowMajor, restoredFacts.projectionRowMajor);
                            int changed = 0, changedMouth = 0;
                            for (int y = 0; y < Height; y++)
                            for (int x = 0; x < Width; x++)
                            {
                                int at = (y * Width + x) * 3;
                                bool difference = oldPixels[at] != newPixels[at] || oldPixels[at + 1] != newPixels[at + 1] ||
                                    oldPixels[at + 2] != newPixels[at + 2];
                                if (!difference) continue;
                                changed++;
                                int yTop = Height - 1 - y;
                                if (x >= 190 && x <= 322 && yTop >= 380 && yTop <= 445) changedMouth++;
                            }
                            Assert.Greater(changed, 0, "Restored source texels must have a visible result.");
                            Assert.AreEqual(0, changedMouth, "Collar restoration changed mouth appearance.");
                            facts.changedColorPixels = changed;
                            facts.changedMouthPixels = changedMouth;
                            receipts.Add(facts);
                        }
                    }
                    finally { model.SetActive(false); UnityEngine.Object.Destroy(model); }
                    yield return null;
                }
            }
            finally { UnityEngine.Object.Destroy(baseline); }
            Assert.AreEqual(materialHash, HashAsset(MaterialPath));
            Assert.AreEqual(prefabHash, HashAsset(AssetDatabase.GetAssetPath(binding.NeutralPrefab)));
            Assert.AreEqual(bindingHash, HashAsset(BindingPath));
            var result = new Result
            {
                state = rasterOnly ? "ACTUAL_SIX_SAVED_RASTER_CASES" : "ACTUAL_SAME_CAMERA_LIGHT_NEUTRAL0_RESTORATION_PAIRS",
                graphicsDeviceType = SystemInfo.graphicsDeviceType.ToString(),
                graphicsDeviceVersion = SystemInfo.graphicsDeviceVersion,
                materialSha256 = materialHash, prefabSha256 = prefabHash,
                keyDirection = new[] { .15f, .55f, 1f }, keyColor = new[] { .9f, .9f, .9f }, ambient = .42f,
                views = receipts.ToArray(),
                scope = rasterOnly ? "Two raw RGBA32F eye-depth/slot/primitive fields; unchanged static bake and captured camera."
                    : "Four original PNGs; same camera/light; static bake matched to pinned source neutral0."
            };
            WriteNew(Path.Combine(output, rasterOnly ? "actual-raster.json" : "actual-pairs.json"),
                Encoding.UTF8.GetBytes(JsonUtility.ToJson(result, true) + "\n"));
        }

        private static byte[] CaptureColor(GameObject model, View view, string output, string revision,
            out ViewReceipt receipt)
        {
            var target = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            Camera camera = CameraFor(view, target);
            Texture2D? pixels = null;
            RenderTexture? previous = RenderTexture.active;
            try
            {
                Assert.IsTrue(target.Create());
                receipt = CameraFacts(camera, target, view);
                camera.Render();
                RenderTexture.active = target;
                pixels = new Texture2D(Width, Height, TextureFormat.RGB24, false, true);
                pixels.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
                pixels.Apply(false, false);
                WriteNew(Path.Combine(output, view.Name + "-" + revision + ".png"), pixels.EncodeToPNG());
                return pixels.GetRawTextureData();
            }
            finally
            {
                RenderTexture.active = previous;
                camera.targetTexture = null;
                target.Release();
                UnityEngine.Object.Destroy(target);
                UnityEngine.Object.Destroy(camera.gameObject);
                if (pixels != null) UnityEngine.Object.Destroy(pixels);
            }
        }

        private static ViewReceipt CaptureRaster(GameObject model, View view, Shader shader, string output)
        {
            var materials = new List<Material>();
            var oldSlots = new Dictionary<MeshRenderer, Material[]>();
            var target = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            Camera camera = CameraFor(view, target);
            Texture2D? pixels = null;
            RenderTexture? previous = RenderTexture.active;
            try
            {
                foreach (MeshRenderer renderer in model.GetComponentsInChildren<MeshRenderer>(true))
                {
                    Assert.IsFalse(renderer.isPartOfStaticBatch);
                    oldSlots.Add(renderer, renderer.sharedMaterials);
                    Material[] slots = renderer.sharedMaterials;
                    for (int slot = 0; slot < slots.Length; slot++)
                    {
                        var material = new Material(shader) { name = "B1Uv01RasterOwned", enableInstancing = false };
                        material.SetFloat("_RasterSlotId", renderer.name == "Neutral_Impulse_Base" ? slot + 1 : 7);
                        materials.Add(material);
                        slots[slot] = material;
                    }
                    renderer.sharedMaterials = slots;
                }
                Assert.IsTrue(target.Create());
                camera.Render();
                RenderTexture.active = target;
                pixels = new Texture2D(Width, Height, TextureFormat.RGBAFloat, false, true);
                pixels.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
                pixels.Apply(false, false);
                byte[] raw = pixels.GetRawTextureData();
                WriteNew(Path.Combine(output, view.Name + "-raster.rgba32f"), raw);
                Color[] values = pixels.GetPixels();
                int[][] locations = view.Name == "front" ?
                    new[] { new[] { 259, 413, 1020 }, new[] { 235, 411, 1565 }, new[] { 252, 413, 971 } } :
                    new[] { new[] { 267, 417, 2463 }, new[] { 260, 416, 2341 }, new[] { 262, 416, 733 }, new[] { 256, 415, 773 } };
                var samples = new List<RasterSample>();
                foreach (int[] location in locations)
                {
                    Color value = values[(Height - 1 - location[1]) * Width + location[0]];
                    int id = Mathf.RoundToInt(value.g), primitive = Mathf.RoundToInt(value.b);
                    Assert.IsTrue(id == 3 || id == 4, "Expected preserved oral material at saved sample.");
                    if (location[0] == 252 && view.Name == "front")
                    {
                        Assert.AreEqual(3, id);
                        Assert.AreEqual(971, primitive, "Primitive ID calibration failed; no inferred triangle receipt.");
                    }
                    samples.Add(new RasterSample
                    {
                        x = location[0], yTop = location[1], eyeDepth = value.r,
                        slot = id - 1, primitive = primitive,
                        savedUvTriangle = location[2], sameSavedTriangle = id == 3 && primitive == location[2]
                    });
                }
                ViewReceipt result = CameraFacts(camera, target, view);
                result.samples = samples.ToArray();
                return result;
            }
            finally
            {
                foreach (KeyValuePair<MeshRenderer, Material[]> pair in oldSlots) pair.Key.sharedMaterials = pair.Value;
                RenderTexture.active = previous;
                camera.targetTexture = null;
                target.Release();
                UnityEngine.Object.Destroy(target);
                UnityEngine.Object.Destroy(camera.gameObject);
                if (pixels != null) UnityEngine.Object.Destroy(pixels);
                foreach (Material material in materials) UnityEngine.Object.Destroy(material);
            }
        }

        private static ViewReceipt CameraFacts(Camera camera, RenderTexture target, View view) =>
            new ViewReceipt
            {
                name = view.Name, width = target.width, height = target.height,
                position = new[] { camera.transform.position.x, camera.transform.position.y, camera.transform.position.z },
                focus = new[] { 0f, .89f, 0f },
                orthographicHalfHeight = camera.orthographicSize,
                nearClip = camera.nearClipPlane, farClip = camera.farClipPlane, aspect = camera.aspect,
                allowMsaa = camera.allowMSAA,
                colorFormat = target.graphicsFormat.ToString(), depthStencilFormat = target.depthStencilFormat.ToString(),
                requestedDepthBits = 24,
                worldToCameraRowMajor = Matrix(camera.worldToCameraMatrix),
                projectionRowMajor = Matrix(camera.projectionMatrix),
                gpuProjectionRowMajor = Matrix(GL.GetGPUProjectionMatrix(camera.projectionMatrix, true))
            };

        private static float[] Matrix(Matrix4x4 m) => new[]
        {
            m.m00, m.m01, m.m02, m.m03, m.m10, m.m11, m.m12, m.m13,
            m.m20, m.m21, m.m22, m.m23, m.m30, m.m31, m.m32, m.m33
        };

        private static Camera CameraFor(View view, RenderTexture target)
        {
            var holder = new GameObject("B1Uv01RestorationCamera", typeof(Camera));
            Camera camera = holder.GetComponent<Camera>();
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
            camera.transform.position = view.Position;
            camera.transform.LookAt(new Vector3(0f, .89f, 0f), Vector3.up);
            camera.targetTexture = target;
            return camera;
        }

        private static GameObject Clone(GameObject prefab)
        {
            GameObject model = UnityEngine.Object.Instantiate(prefab);
            model.transform.position = Vector3.zero;
            model.SetActive(true);
            Layer(model.transform);
            var block = new MaterialPropertyBlock();
            foreach (MeshRenderer renderer in model.GetComponentsInChildren<MeshRenderer>(true))
            {
                renderer.GetPropertyBlock(block);
                block.SetFloat("_PreviewLightingEnabled", 1f);
                block.SetVector("_PreviewKeyDirection", new Vector4(.15f, .55f, 1f, 0f).normalized);
                block.SetColor("_PreviewKeyColor", new Color(.9f, .9f, .9f, 1f));
                block.SetFloat("_PreviewAmbient", .42f);
                renderer.SetPropertyBlock(block);
            }
            return model;
        }

        private static MeshRenderer Base(GameObject model)
        {
            foreach (MeshRenderer renderer in model.GetComponentsInChildren<MeshRenderer>(true))
                if (renderer.name == "Neutral_Impulse_Base") return renderer;
            throw new InvalidDataException("Accepted Base renderer missing.");
        }

        private static void Layer(Transform transform)
        {
            transform.gameObject.layer = 30;
            for (int i = 0; i < transform.childCount; i++) Layer(transform.GetChild(i));
        }

        private static string HashAsset(string asset)
        {
            string path = Path.Combine(Application.dataPath, asset.Substring(7));
            using var stream = File.OpenRead(path);
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", string.Empty).ToLowerInvariant();
        }

        private static string RequiredOutput(bool rasterOnly)
        {
            string? value = Environment.GetEnvironmentVariable(rasterOnly ?
                "DV_B1_HERO_UV01_RESTORATION_RASTER_ROOT" : "DV_B1_HERO_UV01_RESTORATION_VISUAL_ROOT");
            string? attempt = Environment.GetEnvironmentVariable("DV_B1_HERO_UV01_RESTORATION_ATTEMPT");
            if (attempt != "01" && attempt != "02" && attempt != "03") throw new IOException("Exact fresh restoration attempt required.");
            string project = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            string block = Path.Combine(project, "builds", "DV-B1-HERO001", "uv01-restoration01");
            string expected = Path.Combine(block, (rasterOnly ? "raster-attempt" : "visual-attempt") + attempt);
            if (string.IsNullOrEmpty(value) || !Path.IsPathFullyQualified(value) ||
                !string.Equals(Path.GetFullPath(value), expected, StringComparison.OrdinalIgnoreCase))
                throw new IOException("Exact owned visual output required.");
            int existingImages = Directory.Exists(block) ?
                Directory.GetFiles(block, "*.png", SearchOption.AllDirectories).Length +
                Directory.GetFiles(block, "*.rgba32f", SearchOption.AllDirectories).Length : 0;
            if (existingImages + (rasterOnly ? 2 : 4) > 8)
                throw new IOException("Restoration image quota exhausted; preserve existing frames.");
            return expected;
        }

        private static void WriteNew(string path, byte[] bytes)
        {
            using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            stream.Write(bytes, 0, bytes.Length);
            stream.Flush(true);
        }

        private readonly struct View
        {
            public View(string name, Vector3 position) { Name = name; Position = position; }
            public string Name { get; }
            public Vector3 Position { get; }
        }

        [Serializable] private sealed class Result
        {
            public string state = string.Empty, graphicsDeviceType = string.Empty, graphicsDeviceVersion = string.Empty;
            public string materialSha256 = string.Empty, prefabSha256 = string.Empty, scope = string.Empty;
            public float[] keyDirection = Array.Empty<float>(), keyColor = Array.Empty<float>();
            public float ambient;
            public ViewReceipt[] views = Array.Empty<ViewReceipt>();
        }
        [Serializable] private sealed class ViewReceipt
        {
            public string name = string.Empty, colorFormat = string.Empty, depthStencilFormat = string.Empty;
            public int requestedDepthBits, changedColorPixels, changedMouthPixels, width, height;
            public float orthographicHalfHeight, nearClip, farClip, aspect;
            public bool allowMsaa;
            public float[] position = Array.Empty<float>(), focus = Array.Empty<float>();
            public float[] worldToCameraRowMajor = Array.Empty<float>(), projectionRowMajor = Array.Empty<float>();
            public float[] gpuProjectionRowMajor = Array.Empty<float>();
            public RasterSample[] samples = Array.Empty<RasterSample>();
        }
        [Serializable] private sealed class RasterSample
        {
            public int x, yTop, slot, primitive, savedUvTriangle;
            public float eyeDepth;
            public bool sameSavedTriangle;
        }
    }
}
#endif
