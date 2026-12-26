#nullable enable
#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Dvoroviki.Headquarters.Client;
using Dvoroviki.ImpulseRuntime;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Dvoroviki.HeadquartersDelivery.Tests.PlayMode
{
    public sealed class B1HeroFinalMaterialVisualTests
    {
        private const string ScenePath =
            "Assets/Dvoroviki/HeadquartersDelivery/Scenes/B1Hero.unity";
        private const string BindingPath =
            "Assets/Dvoroviki/HeadquartersDelivery/HeroContent/B1HeroBinding.asset";
        private const string OldAlbedo =
            "Assets/Dvoroviki/HeadquartersDelivery/HeroContent/Inputs/skin2_albedo.png";
        private const string OldRoughness =
            "Assets/Dvoroviki/HeadquartersDelivery/HeroContent/Inputs/skin2_roughness.png";
        private const string NewAlbedo =
            "Assets/Dvoroviki/HeadquartersDelivery/HeroContent/Inputs/Skin2Correction01/skin2_albedo.png";
        private const string NewRoughness =
            "Assets/Dvoroviki/HeadquartersDelivery/HeroContent/Inputs/Skin2Correction01/skin2_roughness.png";

        [UnityTest]
        public IEnumerator SameCameraOldAndRevisedSkin2ThenActualG3()
        {
            string output = RequiredOutput();
            Assert.IsFalse(Directory.Exists(output));
            Directory.CreateDirectory(output);
            ImpulseNeutralBinding binding = AssetDatabase.LoadAssetAtPath<ImpulseNeutralBinding>(
                BindingPath) ?? throw new InvalidDataException("B1 hero binding missing.");
            Assert.IsTrue(binding.TryValidate(out string reason), reason);
            foreach (string path in new[] { OldAlbedo, OldRoughness, NewAlbedo, NewRoughness })
            {
                TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter ??
                    throw new InvalidDataException("Comparison importer missing: " + path);
                Assert.IsFalse(importer.mipmapEnabled);
                Assert.AreEqual(FilterMode.Bilinear, importer.filterMode);
            }
            Texture2D oldA = Texture(OldAlbedo);
            Texture2D oldR = Texture(OldRoughness);
            Material? oldMaterial = null;
            var frames = new Dictionary<string, Color32[]>(StringComparer.Ordinal);
            var views = new[]
            {
                new View("front", new Vector3(0f, .89f, 2.8f),
                    new Vector3(0f, .89f, 0f)),
                new View("threequarter", new Vector3(.65f, 1.02f, 2.5f),
                    new Vector3(0f, .89f, 0f))
            };
            try
            {
                foreach (string variant in new[] { "old-skin2", "revised-skin2" })
                {
                    GameObject model = CreateClone(binding.NeutralPrefab!);
                    try
                    {
                        MeshRenderer body = model.GetComponentsInChildren<MeshRenderer>(true)
                            .Single(x => x.name == "Neutral_Impulse_Base");
                        Material[] slots = body.sharedMaterials;
                        Assert.GreaterOrEqual(slots.Length, 1);
                        Assert.AreEqual(NewAlbedo,
                            AssetDatabase.GetAssetPath(slots[0].GetTexture("_BaseMap")));
                        Assert.AreEqual(NewRoughness,
                            AssetDatabase.GetAssetPath(slots[0].GetTexture("_RoughnessMap")));
                        if (variant == "old-skin2")
                        {
                            oldMaterial = new Material(slots[0]) { name = "B1OldSkin2ComparisonOnly" };
                            oldMaterial.SetTexture("_BaseMap", oldA);
                            oldMaterial.SetTexture("_RoughnessMap", oldR);
                            slots[0] = oldMaterial;
                            body.sharedMaterials = slots;
                        }
                        foreach (View view in views)
                        {
                            string key = variant + "-" + view.Name;
                            frames.Add(key, CaptureModel(model, view,
                                Path.Combine(output, key + ".png")));
                        }
                    }
                    finally
                    {
                        model.SetActive(false);
                        UnityEngine.Object.Destroy(model);
                    }
                    yield return null;
                }
            }
            finally { if (oldMaterial != null) UnityEngine.Object.Destroy(oldMaterial); }
            int frontChanged = CountChanged(frames["old-skin2-front"],
                frames["revised-skin2-front"]);
            int quarterChanged = CountChanged(frames["old-skin2-threequarter"],
                frames["revised-skin2-threequarter"]);
            Assert.Greater(frontChanged, 0);
            Assert.Greater(quarterChanged, 0);

            Scene scene = LoadScene(ScenePath);
            for (int i = 0; i < 90 && (!scene.IsValid() || !scene.isLoaded); i++)
                yield return null;
            AsyncOperation? unload = null;
            try
            {
                GameObject root = scene.GetRootGameObjects().Single(x => x.name == "B1HeroRoot");
                HeadquartersB0View view = root.GetComponent<HeadquartersB0View>();
                ImpulseNeutralPreviewBridge preview = root.GetComponentInChildren<
                    ImpulseNeutralPreviewBridge>(true);
                HeadquartersV2Layout layout = HeadquartersV2Layout.For(
                    HeadquartersV2Profile.GalaxyS26Ultra);
                view.ConfigureLayoutSimulation(HeadquartersV2Profile.GalaxyS26Ultra,
                    new Rect(0, layout.SafeTop, layout.Width,
                        layout.Height - layout.SafeTop - layout.SafeBottom), 1.5f);
                Button reveal = root.transform.Find("HeadquartersB0Canvas/Reveal")!
                    .GetComponent<Button>();
                if (reveal.gameObject.activeSelf) reveal.onClick.Invoke();
                for (int i = 0; i < 90 && !preview.IsReady; i++) yield return null;
                Assert.IsTrue(preview.IsReady, preview.FailureCode);
                Assert.IsTrue(view.LayoutFits);
                Assert.IsTrue(view.NavigationLabelsReadable());
                CaptureCanvas(root, layout.Width, layout.Height,
                    Path.Combine(output, "actual-g3-s26-150.png"));
            }
            finally
            {
                if (scene.IsValid() && scene.isLoaded)
                    unload = SceneManager.UnloadSceneAsync(scene);
            }
            if (unload != null) yield return unload;
            WriteNew(Path.Combine(output, "paired-material.json"),
                "{\"state\":\"REAL_UNITY_PAIRED_MATERIAL_SHOW\"," +
                "\"same_geometry_camera_lighting\":true," +
                "\"old_and_revised_import_mipmaps\":false," +
                "\"front_changed_pixels\":" + frontChanged + "," +
                "\"threequarter_changed_pixels\":" + quarterChanged + "," +
                "\"actual_g3_s26_150\":true,\"owner_art_accepted\":false}");
        }

        private static Texture2D Texture(string path) =>
            AssetDatabase.LoadAssetAtPath<Texture2D>(path) ??
            throw new InvalidDataException("Comparison texture missing: " + path);

        private static Scene LoadScene(string path)
        {
            Type manager = Type.GetType(
                "UnityEditor.SceneManagement.EditorSceneManager, UnityEditor.CoreModule", true)!;
            MethodInfo method = manager.GetMethod("LoadSceneInPlayMode",
                BindingFlags.Public | BindingFlags.Static, null,
                new[] { typeof(string), typeof(LoadSceneParameters) }, null)!;
            return (Scene)method.Invoke(null, new object[] { path,
                new LoadSceneParameters(LoadSceneMode.Additive) })!;
        }

        private static GameObject CreateClone(GameObject prefab)
        {
            GameObject model = UnityEngine.Object.Instantiate(prefab);
            model.name = "B1FinalMaterialPortraitClone";
            model.transform.position = Vector3.zero;
            model.SetActive(true);
            SetLayer(model.transform);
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

        private static void SetLayer(Transform node)
        {
            node.gameObject.layer = 30;
            for (int i = 0; i < node.childCount; i++) SetLayer(node.GetChild(i));
        }

        private static Color32[] CaptureModel(GameObject model, View view, string path)
        {
            var cameraObject = new GameObject("B1FinalMaterialCamera", typeof(Camera));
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
                Assert.Greater(colors.Select(c => c.r * 65536 + c.g * 256 + c.b).Distinct().Count(), 12);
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

        private static void CaptureCanvas(GameObject root, int width, int height, string path)
        {
            Canvas canvas = root.transform.Find("HeadquartersB0Canvas")!.GetComponent<Canvas>();
            var cameraObject = new GameObject("B1FinalMaterialUiCamera", typeof(Camera));
            Camera camera = cameraObject.GetComponent<Camera>();
            var target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
            Texture2D? pixels = null;
            RenderTexture? previous = RenderTexture.active;
            RenderMode previousMode = canvas.renderMode;
            Camera? previousCamera = canvas.worldCamera;
            float previousDistance = canvas.planeDistance;
            try
            {
                camera.enabled = false;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.black;
                camera.orthographic = true;
                camera.transform.position = new Vector3(0f, 0f, -10f);
                camera.targetTexture = target;
                Assert.IsTrue(target.Create());
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = camera;
                canvas.planeDistance = 1f;
                Canvas.ForceUpdateCanvases();
                camera.Render();
                RenderTexture.active = target;
                pixels = new Texture2D(width, height, TextureFormat.RGB24, false);
                pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                pixels.Apply(false, false);
                WriteNew(path, pixels.EncodeToPNG());
            }
            finally
            {
                canvas.renderMode = previousMode;
                canvas.worldCamera = previousCamera;
                canvas.planeDistance = previousDistance;
                RenderTexture.active = previous;
                camera.targetTexture = null;
                target.Release();
                UnityEngine.Object.Destroy(target);
                UnityEngine.Object.Destroy(cameraObject);
                if (pixels != null) UnityEngine.Object.Destroy(pixels);
            }
        }

        private static int CountChanged(Color32[] a, Color32[] b)
        {
            Assert.AreEqual(a.Length, b.Length);
            int count = 0;
            for (int i = 0; i < a.Length; i++)
                if (a[i].r != b[i].r || a[i].g != b[i].g || a[i].b != b[i].b) count++;
            return count;
        }

        private static string RequiredOutput()
        {
            string? value = Environment.GetEnvironmentVariable("DV_B1_HERO_FINAL_MATERIAL_VISUAL_ROOT");
            string project = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            string expected = Path.Combine(project, "builds", "DV-B1-HERO001", "correction01",
                "final-material", "visual-attempt01");
            if (string.IsNullOrWhiteSpace(value) || !Path.IsPathFullyQualified(value) ||
                !string.Equals(Path.GetFullPath(value), expected, StringComparison.OrdinalIgnoreCase))
                throw new IOException("Exact fresh final-material visual output required.");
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
