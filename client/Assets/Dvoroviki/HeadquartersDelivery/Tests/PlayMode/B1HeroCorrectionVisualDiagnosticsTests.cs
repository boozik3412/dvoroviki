#nullable enable
#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Dvoroviki.ImpulseRuntime;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace Dvoroviki.HeadquartersDelivery.Tests.PlayMode
{
    /// <summary>Controlled stage-translation witness; it does not declare the artifact cause.</summary>
    public sealed class B1HeroCorrectionVisualDiagnosticsTests
    {
        private const string BeforeBinding =
            "Assets/Dvoroviki/ImpulseRuntime/Art/Derived/Impulse_Neutral_Binding.asset";
        private const string Skin2Binding =
            "Assets/Dvoroviki/HeadquartersDelivery/HeroContent/B1HeroBinding.asset";
        private static readonly Vector3 Remote = new Vector3(5000f, 5000f, 5000f);

        [UnityTest]
        public IEnumerator NearAndRemoteUseTheSameGeometryMaterialRelativeCameraAndLight()
        {
            string output = RequiredOutput();
            Assert.IsFalse(Directory.Exists(output));
            ImpulseNeutralBinding before = AssetDatabase.LoadAssetAtPath<ImpulseNeutralBinding>(
                BeforeBinding) ?? throw new InvalidDataException("Accepted before binding is missing.");
            ImpulseNeutralBinding skin2 = AssetDatabase.LoadAssetAtPath<ImpulseNeutralBinding>(
                Skin2Binding) ?? throw new InvalidDataException("Frozen skin2 binding is missing.");
            Assert.IsTrue(before.TryValidate(out string beforeReason), beforeReason);
            Assert.IsTrue(skin2.TryValidate(out string skinReason), skinReason);
            Directory.CreateDirectory(output);
            var views = new[]
            {
                new View("full", 512, 512, new Vector3(.0014f, .4998f, 3f),
                    new Vector3(.0014f, .4998f, 0f), .70f),
                new View("face", 512, 768, new Vector3(0f, .89f, 2.8f),
                    new Vector3(0f, .89f, 0f), .28f),
                new View("face-threequarter", 512, 768, new Vector3(.65f, 1.02f, 2.5f),
                    new Vector3(0f, .89f, 0f), .28f)
            };
            var frames = new Dictionary<string, Color32[]>(StringComparer.Ordinal);
            foreach (ImpulseNeutralBinding binding in new[] { before, skin2 })
            {
                string variant = binding == before ? "before" : "skin2";
                foreach (Vector3 stage in new[] { Vector3.zero, Remote })
                {
                    string position = stage == Vector3.zero ? "near" : "remote";
                    GameObject model = CreateClone(binding.NeutralPrefab!, stage);
                    try
                    {
                        foreach (View view in views)
                        {
                            string key = variant + "-" + position + "-" + view.Name;
                            frames.Add(key, Capture(model, stage, view,
                                Path.Combine(output, key + ".png")));
                        }
                    }
                    finally { model.SetActive(false); UnityEngine.Object.Destroy(model); }
                    yield return null;
                }
            }
            WriteNew(Path.Combine(output, "stage-diagnostic.json"),
                "{\"state\":\"CONTROLLED_TRANSLATION_WITNESS_NOT_CAUSAL_VERDICT\"," +
                "\"stage_near\":[0,0,0],\"stage_remote\":[5000,5000,5000]," +
                "\"same_relative_camera_material_light\":true," +
                "\"key_direction\":[0.15,0.55,1],\"key_color\":0.9," +
                "\"ambient\":0.42," +
                "\"before_full_near_remote_changed\":" + CountChanged(frames,
                    "before-near-full", "before-remote-full") + "," +
                "\"skin2_full_near_remote_changed\":" + CountChanged(frames,
                    "skin2-near-full", "skin2-remote-full") + "," +
                "\"before_face_near_remote_changed\":" + CountChanged(frames,
                    "before-near-face", "before-remote-face") + "," +
                "\"skin2_face_near_remote_changed\":" + CountChanged(frames,
                    "skin2-near-face", "skin2-remote-face") + "," +
                "\"near_face_before_skin2_changed\":" + CountChanged(frames,
                    "before-near-face", "skin2-near-face") + "," +
                "\"remote_face_before_skin2_changed\":" + CountChanged(frames,
                    "before-remote-face", "skin2-remote-face") + "}");
        }

        [UnityTest]
        public IEnumerator OwnedBilinearAndPointCopiesIsolateAtlasFilteringWithoutAssetMutation()
        {
            string output = RequiredFilterOutput();
            Assert.IsFalse(Directory.Exists(output));
            ImpulseNeutralBinding skin2 = AssetDatabase.LoadAssetAtPath<ImpulseNeutralBinding>(
                Skin2Binding) ?? throw new InvalidDataException("Frozen skin2 binding is missing.");
            Assert.IsTrue(skin2.TryValidate(out string reason), reason);
            Directory.CreateDirectory(output);
            GameObject model = CreateClone(skin2.NeutralPrefab!, Vector3.zero);
            Material? ownedMaterial = null;
            RenderTexture? ownedAlbedo = null;
            RenderTexture? ownedRoughness = null;
            var views = new[]
            {
                new View("face", 512, 768, new Vector3(0f, .89f, 2.8f),
                    new Vector3(0f, .89f, 0f), .28f),
                new View("full", 512, 512, new Vector3(.0014f, .4998f, 3f),
                    new Vector3(.0014f, .4998f, 0f), .70f)
            };
            var frames = new Dictionary<string, Color32[]>(StringComparer.Ordinal);
            try
            {
                MeshRenderer? body = null;
                foreach (MeshRenderer renderer in model.GetComponentsInChildren<MeshRenderer>(true))
                    if (renderer.name == "Neutral_Impulse_Base")
                    {
                        if (body != null) throw new InvalidDataException("Duplicate Base renderer.");
                        body = renderer;
                    }
                if (body == null) throw new InvalidDataException("Full Base renderer missing.");
                Material[] slots = body.sharedMaterials;
                Material source = slots[0];
                Texture2D albedo = source.GetTexture("_BaseMap") as Texture2D ??
                    throw new InvalidDataException("Pinned Base albedo missing.");
                Texture2D roughness = source.GetTexture("_RoughnessMap") as Texture2D ??
                    throw new InvalidDataException("Pinned Base roughness missing.");
                foreach (View view in views)
                    frames.Add("direct-" + view.Name, Capture(model, Vector3.zero, view,
                        Path.Combine(output, "direct-" + view.Name + ".png")));
                ownedAlbedo = CopyTexture(albedo, RenderTextureReadWrite.sRGB);
                ownedRoughness = CopyTexture(roughness, RenderTextureReadWrite.Linear);
                ownedMaterial = new Material(source) { name = "OwnedB1FilterDiagnosticMaterial" };
                ownedMaterial.SetTexture("_BaseMap", ownedAlbedo);
                ownedMaterial.SetTexture("_RoughnessMap", ownedRoughness);
                slots[0] = ownedMaterial;
                body.sharedMaterials = slots;
                foreach (View view in views)
                    frames.Add("copied-bilinear-" + view.Name,
                        Capture(model, Vector3.zero, view,
                            Path.Combine(output, "copied-bilinear-" + view.Name + ".png")));
                ownedAlbedo.filterMode = FilterMode.Point;
                ownedRoughness.filterMode = FilterMode.Point;
                foreach (View view in views)
                    frames.Add("copied-point-" + view.Name,
                        Capture(model, Vector3.zero, view,
                            Path.Combine(output, "copied-point-" + view.Name + ".png")));
                WriteNew(Path.Combine(output, "filter-diagnostic.json"),
                    "{\"state\":\"OWNED_TEXTURE_COPY_FILTER_WITNESS_NOT_SOURCE_EDIT\"," +
                    "\"stage\":[0,0,0],\"same_mesh_camera_light\":true," +
                    "\"direct_vs_copied_bilinear_face\":" + CountChanged(frames,
                        "direct-face", "copied-bilinear-face") + "," +
                    "\"copied_bilinear_vs_point_face\":" + CountChanged(frames,
                        "copied-bilinear-face", "copied-point-face") + "," +
                    "\"direct_vs_copied_bilinear_full\":" + CountChanged(frames,
                        "direct-full", "copied-bilinear-full") + "," +
                    "\"copied_bilinear_vs_point_full\":" + CountChanged(frames,
                        "copied-bilinear-full", "copied-point-full") + "}");
            }
            finally
            {
                model.SetActive(false);
                UnityEngine.Object.Destroy(model);
                if (ownedMaterial != null) UnityEngine.Object.Destroy(ownedMaterial);
                if (ownedAlbedo != null) { ownedAlbedo.Release(); UnityEngine.Object.Destroy(ownedAlbedo); }
                if (ownedRoughness != null)
                { ownedRoughness.Release(); UnityEngine.Object.Destroy(ownedRoughness); }
            }
            yield return null;
        }

        private static RenderTexture CopyTexture(Texture2D source,
            RenderTextureReadWrite colorSpace)
        {
            var copy = new RenderTexture(source.width, source.height, 0,
                RenderTextureFormat.ARGB32, colorSpace)
            { filterMode = FilterMode.Bilinear, useMipMap = false, autoGenerateMips = false };
            try
            {
                if (!copy.Create()) throw new InvalidOperationException("Owned diagnostic copy failed.");
                Graphics.Blit(source, copy);
                return copy;
            }
            catch
            {
                copy.Release();
                UnityEngine.Object.Destroy(copy);
                throw;
            }
        }

        private static int CountChanged(Dictionary<string, Color32[]> frames,
            string first, string second)
        {
            Color32[] a = frames[first], b = frames[second];
            Assert.AreEqual(a.Length, b.Length);
            int changed = 0;
            for (int index = 0; index < a.Length; index++)
                if (a[index].r != b[index].r || a[index].g != b[index].g ||
                    a[index].b != b[index].b) changed++;
            return changed;
        }

        private static GameObject CreateClone(GameObject prefab, Vector3 stage)
        {
            GameObject clone = UnityEngine.Object.Instantiate(prefab);
            clone.name = "B1CorrectionStageClone";
            clone.transform.position = stage;
            clone.SetActive(true);
            SetLayer(clone.transform);
            var block = new MaterialPropertyBlock();
            foreach (MeshRenderer renderer in clone.GetComponentsInChildren<MeshRenderer>(true))
            {
                renderer.GetPropertyBlock(block);
                block.SetFloat("_PreviewLightingEnabled", 1f);
                block.SetVector("_PreviewKeyDirection", new Vector4(.15f, .55f, 1f, 0f).normalized);
                block.SetColor("_PreviewKeyColor", new Color(.9f, .9f, .9f, 1f));
                block.SetFloat("_PreviewAmbient", .42f);
                renderer.SetPropertyBlock(block);
            }
            return clone;
        }

        private static void SetLayer(Transform root)
        {
            root.gameObject.layer = 30;
            for (int index = 0; index < root.childCount; index++) SetLayer(root.GetChild(index));
        }

        private static Color32[] Capture(GameObject model, Vector3 stage, View view, string path)
        {
            if (!model.activeInHierarchy || model.transform.position != stage)
                throw new InvalidOperationException("Diagnostic clone escaped its stage.");
            var cameraObject = new GameObject("B1CorrectionDiagnosticCamera", typeof(Camera));
            Camera camera = cameraObject.GetComponent<Camera>();
            var target = new RenderTexture(view.Width, view.Height, 24, RenderTextureFormat.ARGB32);
            Texture2D? pixels = null;
            RenderTexture? prior = RenderTexture.active;
            try
            {
                camera.enabled = false;
                camera.cullingMask = 1 << 30;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(.02f, .04f, .06f);
                camera.allowHDR = false;
                camera.allowMSAA = false;
                camera.orthographic = true;
                camera.orthographicSize = view.HalfHeight;
                camera.nearClipPlane = .01f;
                camera.farClipPlane = 20f;
                camera.transform.position = stage + view.CameraOffset;
                camera.transform.LookAt(stage + view.FocusOffset, Vector3.up);
                camera.targetTexture = target;
                Assert.IsTrue(target.Create());
                camera.Render();
                RenderTexture.active = target;
                pixels = new Texture2D(view.Width, view.Height, TextureFormat.RGB24, false);
                pixels.ReadPixels(new Rect(0, 0, view.Width, view.Height), 0, 0);
                pixels.Apply(false, false);
                Color32[] colors = pixels.GetPixels32();
                WriteNew(path, pixels.EncodeToPNG());
                var unique = new HashSet<int>();
                foreach (Color32 color in colors)
                    unique.Add(color.r * 65536 + color.g * 256 + color.b);
                Assert.Greater(unique.Count, 12, "Diagnostic PNG must show model pixels.");
                return colors;
            }
            finally
            {
                RenderTexture.active = prior;
                camera.targetTexture = null;
                target.Release();
                UnityEngine.Object.Destroy(target);
                UnityEngine.Object.Destroy(cameraObject);
                if (pixels != null) UnityEngine.Object.Destroy(pixels);
            }
        }

        private static string RequiredOutput()
        {
            string? value = Environment.GetEnvironmentVariable("DV_B1_HERO_CORRECTION_DIAGNOSTIC_ROOT");
            string project = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            string expected = Path.Combine(project, "builds", "DV-B1-HERO001", "correction01",
                "primary", "diagnostic-attempt01");
            if (string.IsNullOrWhiteSpace(value) || !Path.IsPathFullyQualified(value) ||
                !string.Equals(Path.GetFullPath(value), expected,
                    StringComparison.OrdinalIgnoreCase))
                throw new IOException("Exact owned B1 diagnostic output required.");
            return expected;
        }

        private static string RequiredFilterOutput()
        {
            string? value = Environment.GetEnvironmentVariable("DV_B1_HERO_CORRECTION_FILTER_ROOT");
            string project = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            string expected = Path.Combine(project, "builds", "DV-B1-HERO001", "correction01",
                "primary", "filter-diagnostic-attempt01");
            if (string.IsNullOrWhiteSpace(value) || !Path.IsPathFullyQualified(value) ||
                !string.Equals(Path.GetFullPath(value), expected,
                    StringComparison.OrdinalIgnoreCase))
                throw new IOException("Exact owned B1 filter diagnostic output required.");
            return expected;
        }

        private static void WriteNew(string path, string value) =>
            WriteNew(path, new System.Text.UTF8Encoding(false, true).GetBytes(value + "\n"));

        private static void WriteNew(string path, byte[] bytes)
        {
            using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            file.Write(bytes, 0, bytes.Length);
            file.Flush(true);
        }

        private readonly struct View
        {
            public View(string name, int width, int height, Vector3 cameraOffset,
                Vector3 focusOffset, float halfHeight)
            { Name = name; Width = width; Height = height; CameraOffset = cameraOffset;
                FocusOffset = focusOffset; HalfHeight = halfHeight; }
            public string Name { get; }
            public int Width { get; }
            public int Height { get; }
            public Vector3 CameraOffset { get; }
            public Vector3 FocusOffset { get; }
            public float HalfHeight { get; }
        }
    }
}
#endif
