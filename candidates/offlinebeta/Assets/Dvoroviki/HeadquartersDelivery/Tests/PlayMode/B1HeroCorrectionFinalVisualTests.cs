#nullable enable
#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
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
    public sealed class B1HeroCorrectionFinalVisualTests
    {
        private const string ScenePath =
            "Assets/Dvoroviki/HeadquartersDelivery/Scenes/B1Hero.unity";
        private const string BeforeBinding =
            "Assets/Dvoroviki/ImpulseRuntime/Art/Derived/Impulse_Neutral_Binding.asset";
        private const string Skin2Binding =
            "Assets/Dvoroviki/HeadquartersDelivery/HeroContent/B1HeroBinding.asset";
        private const string AlbedoPath =
            "Assets/Dvoroviki/HeadquartersDelivery/HeroContent/Inputs/skin2_albedo.png";
        private const string RoughnessPath =
            "Assets/Dvoroviki/HeadquartersDelivery/HeroContent/Inputs/skin2_roughness.png";
        private const string OriginalAlbedoPath =
            "Assets/Dvoroviki/ImpulseRuntime/Art/textures/skin_albedo_000.png_68ff1f4cb4.png";

        [UnityTest]
        public IEnumerator ActualHeroAndFullG3LabelsAt100And150ThenPairedPortraits()
        {
            string output = RequiredOutput();
            Assert.IsFalse(Directory.Exists(output));
            Directory.CreateDirectory(output);
            TextureImporter albedo = AssetImporter.GetAtPath(AlbedoPath) as TextureImporter ??
                throw new InvalidDataException("Owned skin2 albedo importer is missing.");
            TextureImporter roughness = AssetImporter.GetAtPath(RoughnessPath) as TextureImporter ??
                throw new InvalidDataException("Owned skin2 roughness importer is missing.");
            TextureImporter original = AssetImporter.GetAtPath(OriginalAlbedoPath) as TextureImporter ??
                throw new InvalidDataException("Accepted original albedo importer is missing.");
            Texture2D albedoTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(AlbedoPath) ??
                throw new InvalidDataException("Owned skin2 albedo did not import.");
            Texture2D roughnessTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(RoughnessPath) ??
                throw new InvalidDataException("Owned skin2 roughness did not import.");
            WriteNew(Path.Combine(output, "import-policy.json"),
                "{\"albedo_mipmaps\":" + Bool(albedo.mipmapEnabled) + "," +
                "\"roughness_mipmaps\":" + Bool(roughness.mipmapEnabled) + "," +
                "\"albedo_mip_count\":" + albedoTexture.mipmapCount + "," +
                "\"roughness_mip_count\":" + roughnessTexture.mipmapCount + "," +
                "\"original_albedo_mipmaps\":" + Bool(original.mipmapEnabled) + "," +
                "\"raw_png_changed\":false}");
            Assert.IsTrue(original.mipmapEnabled);
            Assert.IsFalse(albedo.mipmapEnabled);
            Assert.IsFalse(roughness.mipmapEnabled);
            Assert.AreEqual(1, albedoTexture.mipmapCount);
            Assert.AreEqual(1, roughnessTexture.mipmapCount);

            Scene scene = LoadScene(ScenePath);
            for (int i = 0; i < 90 && (!scene.IsValid() || !scene.isLoaded); i++)
                yield return null;
            GameObject root = scene.GetRootGameObjects().Single(x => x.name == "B1HeroRoot");
            HeadquartersB0View view = root.GetComponent<HeadquartersB0View>();
            ImpulseNeutralPreviewBridge preview = root.GetComponentInChildren<
                ImpulseNeutralPreviewBridge>(true);
            SimulatePortrait(view, HeadquartersV2Profile.GalaxyS26Ultra, 1f);
            Button reveal = Button(root, "HeadquartersB0Canvas/Reveal");
            if (reveal.gameObject.activeSelf) reveal.onClick.Invoke();
            for (int i = 0; i < 90 && !preview.IsReady; i++) yield return null;
            CheckNavigation(root, view, HeadquartersV2Profile.GalaxyS26Ultra, 1f);
            Assert.IsTrue(preview.IsReady, preview.FailureCode);
            CaptureCanvas(root, HeadquartersV2Profile.GalaxyS26Ultra,
                Path.Combine(output, "hq-s26-100.png"));
            SimulatePortrait(view, HeadquartersV2Profile.GalaxyS26Ultra, 1.5f);
            for (int i = 0; i < 90 && !preview.IsReady; i++) yield return null;
            CheckNavigation(root, view, HeadquartersV2Profile.GalaxyS26Ultra, 1.5f);
            Assert.IsTrue(preview.IsReady, preview.FailureCode);
            CaptureCanvas(root, HeadquartersV2Profile.GalaxyS26Ultra,
                Path.Combine(output, "hq-s26-150.png"));
            SimulatePortrait(view, HeadquartersV2Profile.GalaxyA17, 1.5f);
            for (int i = 0; i < 90 && !preview.IsReady; i++) yield return null;
            CheckNavigation(root, view, HeadquartersV2Profile.GalaxyA17, 1.5f);
            Assert.IsTrue(preview.IsReady, preview.FailureCode);
            CaptureCanvas(root, HeadquartersV2Profile.GalaxyA17,
                Path.Combine(output, "hq-a17-150.png"));
            AsyncOperation unload = SceneManager.UnloadSceneAsync(scene);
            if (unload != null) yield return unload;
            yield return null;

            ImpulseNeutralBinding before = AssetDatabase.LoadAssetAtPath<ImpulseNeutralBinding>(
                BeforeBinding) ?? throw new InvalidDataException("Accepted before binding missing.");
            ImpulseNeutralBinding skin2 = AssetDatabase.LoadAssetAtPath<ImpulseNeutralBinding>(
                Skin2Binding) ?? throw new InvalidDataException("Frozen skin2 binding missing.");
            Assert.IsTrue(before.TryValidate(out string beforeReason), beforeReason);
            Assert.IsTrue(skin2.TryValidate(out string skinReason), skinReason);
            var portraits = new[]
            {
                new View("front", new Vector3(0f, .89f, 2.8f),
                    new Vector3(0f, .89f, 0f), .28f),
                new View("threequarter", new Vector3(.65f, 1.02f, 2.5f),
                    new Vector3(0f, .89f, 0f), .28f)
            };
            foreach (ImpulseNeutralBinding binding in new[] { before, skin2 })
            {
                string variant = binding == before ? "before" : "skin2";
                GameObject model = CreateOwnedClone(binding.NeutralPrefab!);
                try
                {
                    foreach (View portrait in portraits)
                        CaptureModel(model, portrait,
                            Path.Combine(output, variant + "-" + portrait.Name + ".png"));
                }
                finally { model.SetActive(false); UnityEngine.Object.Destroy(model); }
                yield return null;
            }
            WriteNew(Path.Combine(output, "capture-contract.json"),
                "{\"state\":\"CORRECTED_RENDER_AND_UNCHANGED_G3_BUTTONS\"," +
                "\"views\":[\"S26-100\",\"S26-150\",\"A17-150\"]," +
                "\"words\":[\"Дом\",\"Приключения\",\"Игры\",\"Друзья\"]," +
                "\"same_portrait_camera_light\":true," +
                "\"portrait_resolution\":[512,768]," +
                "\"front_focus\":[0,0.89,0],\"front_camera\":[0,0.89,2.8]," +
                "\"threequarter_camera\":[0.65,1.02,2.5]," +
                "\"orthographic_half_height\":0.28," +
                "\"key_direction\":[0.15,0.55,1],\"key_color\":0.9," +
                "\"ambient\":0.42," +
                "\"before_source_import_mipmaps\":true," +
                "\"skin2_owned_import_mipmaps\":false," +
                "\"art_approved\":false}");
        }

        private static void CheckNavigation(GameObject root, HeadquartersB0View view,
            HeadquartersV2Profile profile, float scale)
        {
            Assert.IsTrue(view.LayoutFits);
            Assert.IsTrue(view.NavigationLabelsReadable(),
                "All original G3 words must be complete, font-preserved and nonoverlapping.");
            HeadquartersG3Layout layout = HeadquartersG3Layout.For(profile, scale);
            for (int index = 0; index < 4; index++)
            {
                RectTransform button = Button(root,
                    "HeadquartersB0Canvas/Nav" + index).GetComponent<RectTransform>();
                Rect original = layout.NavigationButton(index);
                Assert.AreEqual(original.x, button.anchoredPosition.x, .02f);
                Assert.AreEqual(original.width, button.sizeDelta.x, .02f);
                Assert.AreEqual(original.height, button.sizeDelta.y, .02f);
            }
        }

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

        private static Button Button(GameObject root, string path)
        {
            Transform? node = root.transform.Find(path);
            Assert.IsNotNull(node, "Missing G3 node: " + path);
            Button? button = node!.GetComponent<Button>();
            Assert.IsNotNull(button);
            return button!;
        }

        private static void SimulatePortrait(HeadquartersB0View view,
            HeadquartersV2Profile profile, float scale)
        {
            HeadquartersV2Layout layout = HeadquartersV2Layout.For(profile);
            view.ConfigureLayoutSimulation(profile, new Rect(0, layout.SafeTop,
                layout.Width, layout.Height - layout.SafeTop - layout.SafeBottom), scale);
        }

        private static void CaptureCanvas(GameObject root, HeadquartersV2Profile profile,
            string path)
        {
            Canvas canvas = root.transform.Find("HeadquartersB0Canvas")!.GetComponent<Canvas>();
            HeadquartersV2Layout layout = HeadquartersV2Layout.For(profile);
            var cameraObject = new GameObject("B1CorrectionUiCamera", typeof(Camera));
            Camera camera = cameraObject.GetComponent<Camera>();
            var target = new RenderTexture(layout.Width, layout.Height, 24,
                RenderTextureFormat.ARGB32);
            Texture2D? pixels = null;
            RenderTexture? prior = RenderTexture.active;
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
                pixels = new Texture2D(layout.Width, layout.Height, TextureFormat.RGB24, false);
                pixels.ReadPixels(new Rect(0, 0, layout.Width, layout.Height), 0, 0);
                pixels.Apply(false, false);
                WriteNew(path, pixels.EncodeToPNG());
                Assert.Greater(UniqueColors(pixels), 12);
            }
            finally
            {
                canvas.renderMode = previousMode;
                canvas.worldCamera = previousCamera;
                canvas.planeDistance = previousDistance;
                RenderTexture.active = prior;
                camera.targetTexture = null;
                target.Release();
                UnityEngine.Object.Destroy(target);
                UnityEngine.Object.Destroy(cameraObject);
                if (pixels != null) UnityEngine.Object.Destroy(pixels);
            }
        }

        private static GameObject CreateOwnedClone(GameObject prefab)
        {
            GameObject model = UnityEngine.Object.Instantiate(prefab);
            model.name = "B1CorrectedPortraitClone";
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

        private static void SetLayer(Transform root)
        {
            root.gameObject.layer = 30;
            for (int index = 0; index < root.childCount; index++) SetLayer(root.GetChild(index));
        }

        private static void CaptureModel(GameObject model, View view, string path)
        {
            if (!model.activeInHierarchy || model.transform.position != Vector3.zero)
                throw new InvalidOperationException("Owned portrait clone is not on its stage.");
            var cameraObject = new GameObject("B1CorrectedPortraitCamera", typeof(Camera));
            Camera camera = cameraObject.GetComponent<Camera>();
            var target = new RenderTexture(512, 768, 24, RenderTextureFormat.ARGB32);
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
                camera.transform.position = view.CameraOffset;
                camera.transform.LookAt(view.FocusOffset, Vector3.up);
                camera.targetTexture = target;
                Assert.IsTrue(target.Create());
                camera.Render();
                RenderTexture.active = target;
                pixels = new Texture2D(512, 768, TextureFormat.RGB24, false);
                pixels.ReadPixels(new Rect(0, 0, 512, 768), 0, 0);
                pixels.Apply(false, false);
                WriteNew(path, pixels.EncodeToPNG());
                Assert.Greater(UniqueColors(pixels), 12);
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

        private static int UniqueColors(Texture2D pixels)
        {
            var colors = new HashSet<int>();
            foreach (Color32 value in pixels.GetPixels32())
                colors.Add(value.r * 65536 + value.g * 256 + value.b);
            return colors.Count;
        }

        private static string RequiredOutput()
        {
            string? requested = Environment.GetEnvironmentVariable("DV_B1_HERO_CORRECTION_FINAL_VISUAL_ROOT");
            string project = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            string expected = Path.Combine(project, "builds", "DV-B1-HERO001", "correction01",
                "primary", "final-visual-attempt01");
            if (string.IsNullOrWhiteSpace(requested) || !Path.IsPathFullyQualified(requested) ||
                !string.Equals(Path.GetFullPath(requested), expected,
                    StringComparison.OrdinalIgnoreCase))
                throw new IOException("Exact corrected visual output root required.");
            return expected;
        }

        private static string Bool(bool value) => value ? "true" : "false";
        private static void WriteNew(string path, string text) =>
            WriteNew(path, new System.Text.UTF8Encoding(false, true).GetBytes(text + "\n"));
        private static void WriteNew(string path, byte[] bytes)
        {
            using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            file.Write(bytes, 0, bytes.Length);
            file.Flush(true);
        }

        private readonly struct View
        {
            public View(string name, Vector3 cameraOffset, Vector3 focusOffset,
                float halfHeight)
            { Name = name; CameraOffset = cameraOffset; FocusOffset = focusOffset;
                HalfHeight = halfHeight; }
            public string Name { get; }
            public Vector3 CameraOffset { get; }
            public Vector3 FocusOffset { get; }
            public float HalfHeight { get; }
        }
    }
}
#endif
