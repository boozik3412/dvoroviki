#nullable enable
using System;
using System.Collections;
using System.IO;
using System.Security.Cryptography;
using Dvoroviki.Headquarters;
using Dvoroviki.Headquarters.Client;
using Dvoroviki.ImpulseRuntime.Editor;
using Dvoroviki.Progression;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Dvoroviki.ImpulseRuntime.Tests.Editor
{
    /// <summary>Saved-scene, real-prefab screenshots; no synthetic mesh can satisfy this fixture.</summary>
    public sealed class ImpulseNeutralProductionShowcaseTests
    {
        private const string ScenePath = "Assets/Dvoroviki/Headquarters/Scenes/HeadquartersB0.unity";
        private const string RootName = "HeadquartersB0SyntheticRoot";
        private const string CaptureRelative =
            "builds/DV-M1-IMPULSE-NEUTRAL001/UNITY04/captures-lighting-corrective01";

        [UnityTest]
        public IEnumerator SavedG3ProductionHeroCareProfilesAndReopenCapture()
        {
            Assert.IsFalse(Application.isPlaying);
            Assert.IsTrue(Application.isBatchMode);
            ImpulseNeutralBinding binding = AssetDatabase.LoadAssetAtPath<ImpulseNeutralBinding>(
                ImpulseNeutralProductionPrefab.BindingPath);
            Assert.IsNotNull(binding);
            Assert.IsTrue(binding.TryValidate(out string reason), reason);
            Assert.AreEqual(ImpulseNeutralProductionPrefab.PrefabPath,
                AssetDatabase.GetAssetPath(binding.NeutralPrefab));
            Scene saved = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
            Assert.IsTrue(saved.IsValid() && saved.isLoaded);
            Assert.IsTrue(SceneManager.SetActiveScene(saved));
            GameObject editorRoot = FindRoot(saved);
            var serialized = new SerializedObject(editorRoot.GetComponent<HeadquartersB0View>());
            Assert.AreEqual(ImpulseNeutralProductionPrefab.BindingPath,
                AssetDatabase.GetAssetPath(serialized.FindProperty(
                    "neutralPreviewBinding").objectReferenceValue));
            editorRoot.SetActive(false); // No save: fixture nonce must be set before Awake.
            yield return new EnterPlayMode();

            Scene playScene = SceneManager.GetSceneByPath(ScenePath);
            Assert.IsTrue(playScene.IsValid() && playScene.isLoaded);
            GameObject first = FindRoot(playScene);
            Assert.IsFalse(first.activeSelf);
            // Domain reload may invalidate iterator locals captured before EnterPlayMode.
            binding = AssetDatabase.LoadAssetAtPath<ImpulseNeutralBinding>(
                ImpulseNeutralProductionPrefab.BindingPath);
            Assert.IsNotNull(binding);
            Guid nonce = Guid.NewGuid();
            string ownedRoot = OwnedFixtureRoot(nonce);
            Assert.IsFalse(Directory.Exists(ownedRoot));
            string captures = CreateFreshCaptureDirectory();
            GameObject? reopened = null;
            try
            {
                var view = first.GetComponent<HeadquartersB0View>();
                var composer = first.GetComponent<HeadquartersB0Composition>();
                HeadquartersV2Layout normal = HeadquartersV2Layout.For(
                    HeadquartersV2Profile.GalaxyS26Ultra);
                view.ConfigureLayoutSimulation(HeadquartersV2Profile.GalaxyS26Ultra,
                    new Rect(0, normal.SafeTop, normal.Width,
                        normal.Height - normal.SafeTop - normal.SafeBottom), 1f);
                composer.SetOwnedPlayModeFixture(nonce);
                first.SetActive(true);
                yield return null;
                Assert.IsTrue(view.IsComposed && view.LayoutFits);
                Button(first, "Reveal").onClick.Invoke();
                yield return null;
                yield return null; // Test Runner does not evoke WaitForEndOfFrame in batchmode.
                yield return null;
                AssertProductionBridge(first);
                CapturePortrait(first, normal, captures, "g3-hero-a-100.png");

                view.OpenCare();
                Assert.AreEqual(HeadquartersG3Panel.Care, view.OpenPanel);
                Assert.IsTrue(Button(first, "Care0").interactable);
                CapturePortrait(first, normal, captures, "g3-care-a-100.png");
                Button(first, "Care0").onClick.Invoke();
                yield return null;
                Assert.AreEqual(HeadquartersG3Panel.Closed, view.OpenPanel);
                AssertProductionBridge(first);

                HeadquartersG3Layout large = HeadquartersG3Layout.For(
                    HeadquartersV2Profile.GalaxyS26Ultra, 1.5f);
                view.ConfigureLayoutSimulation(HeadquartersV2Profile.GalaxyS26Ultra,
                    new Rect(0, large.SafeTop, large.Width,
                        large.Height - large.SafeTop - large.SafeBottom), 1.5f);
                yield return null;
                Assert.IsTrue(view.LayoutFits);
                AssertProductionBridge(first);
                CapturePortrait(first, normal, captures, "g3-hero-a-150.png");

                Assert.IsTrue(Button(first, "ProfileCard").interactable);
                Button(first, "ProfileCard").onClick.Invoke();
                yield return null;
                Button revealB = Button(first, "Reveal");
                if (revealB.gameObject.activeSelf) revealB.onClick.Invoke();
                yield return null;
                yield return null;
                yield return null;
                AssertProductionBridge(first);
                CapturePortrait(first, normal, captures, "g3-hero-b-150.png");
                Assert.IsTrue(Button(first, "ProfileCard").interactable);
                Button(first, "ProfileCard").onClick.Invoke();
                yield return null;
                yield return null;
                yield return null;
                AssertProductionBridge(first);

                TextAsset baseline = AssetDatabase.LoadAssetAtPath<TextAsset>(
                    HeadquartersB0Composition.BaselineAssetPath);
                Sprite courtyard = AssetDatabase.LoadAssetAtPath<Sprite>(
                    "Assets/Dvoroviki/Headquarters/Art/ModernCourtyardV4.png");
                Assert.IsNotNull(baseline);
                Assert.IsNotNull(courtyard);
                Assert.IsTrue(HeadquartersB0Composition.TryBuildRules(baseline.bytes,
                    out HeadquartersRules? rules, out _));
                var provider = new SyntheticProfileProvider();
                var store = new HeadquartersLocalStore(ownedRoot, provider,
                    new HeadquartersLocalCodec(provider, rules!));
                StoreLoadResult cared = store.Load(provider.Get(SyntheticProfileSlot.A).ProfileId);
                Assert.AreEqual(StoreLoadStatus.Found, cared.Status);
                Assert.AreEqual(1, cared.Snapshot!.CareEventCount);
                HeroId hero = cared.Snapshot.HeroId;

                UnityEngine.Object.Destroy(first);
                yield return null;
                reopened = new GameObject("ImpulseProductionReopen");
                reopened.SetActive(false);
                var nextView = reopened.AddComponent<HeadquartersB0View>();
                var nextComposer = reopened.AddComponent<HeadquartersB0Composition>();
                nextComposer.BindReferences(nextView, baseline, courtyard);
                nextView.SetNeutralPreviewBinding(binding);
                nextView.ConfigureLayoutSimulation(HeadquartersV2Profile.GalaxyS26Ultra,
                    new Rect(0, normal.SafeTop, normal.Width,
                        normal.Height - normal.SafeTop - normal.SafeBottom), 1f);
                nextComposer.SetOwnedPlayModeFixture(nonce);
                reopened.SetActive(true);
                yield return null;
                yield return null;
                yield return null;
                Assert.IsTrue(nextView.IsComposed && nextView.LayoutFits);
                AssertProductionBridge(reopened);
                StoreLoadResult persisted = store.Load(provider.Get(SyntheticProfileSlot.A).ProfileId);
                Assert.AreEqual(StoreLoadStatus.Found, persisted.Status);
                Assert.AreEqual(hero, persisted.Snapshot!.HeroId);
                Assert.AreEqual(1, persisted.Snapshot.CareEventCount);
                CapturePortrait(reopened, normal, captures, "g3-hero-a-reopen-100.png");
                CaptureNeutralViews(binding.NeutralPrefab!, captures);
                Debug.Log("IMPULSE_PRODUCTION_SHOWCASE_PASS png=9 scene=" + ScenePath +
                    " binding_guid=" + AssetDatabase.AssetPathToGUID(
                        ImpulseNeutralProductionPrefab.BindingPath));
            }
            finally
            {
                if (first != null) UnityEngine.Object.Destroy(first);
                if (reopened != null) UnityEngine.Object.Destroy(reopened);
                CleanupOwnedFixture(nonce, ownedRoot);
            }
            yield return new ExitPlayMode();
            Assert.IsTrue(File.Exists(SceneFilePath()));
        }

        private static void AssertProductionBridge(GameObject root)
        {
            Transform canvas = root.transform.Find("HeadquartersB0Canvas");
            var bridge = canvas.Find("NeutralImpulsePreview")
                .GetComponent<ImpulseNeutralPreviewBridge>();
            Assert.IsTrue(bridge.IsReady, bridge.FailureCode);
            Assert.IsTrue(bridge.HasOwnedRig && bridge.HasOwnedCamera && bridge.HasOwnedTarget);
            Assert.IsFalse(canvas.Find("TemporaryImpulse").gameObject.activeSelf);
            RawImage image = bridge.GetComponent<RawImage>();
            Assert.IsTrue(image.enabled && image.texture is RenderTexture);
            Assert.IsFalse(image.raycastTarget);
        }

        private static Button Button(GameObject root, string name) =>
            root.transform.Find("HeadquartersB0Canvas/" + name).GetComponent<Button>();

        private static void CapturePortrait(GameObject root, HeadquartersV2Layout layout,
            string directory, string file)
        {
            Canvas canvas = root.transform.Find("HeadquartersB0Canvas").GetComponent<Canvas>();
            var cameraObject = new GameObject("ImpulseProductionCaptureCamera", typeof(Camera));
            Camera camera = cameraObject.GetComponent<Camera>();
            var target = new RenderTexture(layout.Width, layout.Height, 24,
                RenderTextureFormat.ARGB32);
            RenderTexture previousTarget = RenderTexture.active;
            RenderMode previousMode = canvas.renderMode;
            Camera previousCamera = canvas.worldCamera;
            float previousDistance = canvas.planeDistance;
            try
            {
                camera.enabled = false;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.black;
                camera.orthographic = true;
                camera.transform.position = new Vector3(0, 0, -10);
                camera.targetTexture = target;
                target.Create();
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = camera;
                canvas.planeDistance = 1f;
                Canvas.ForceUpdateCanvases();
                camera.Render();
                WritePng(target, layout.Width, layout.Height, directory, file);
            }
            finally
            {
                canvas.renderMode = previousMode;
                canvas.worldCamera = previousCamera;
                canvas.planeDistance = previousDistance;
                RenderTexture.active = previousTarget;
                camera.targetTexture = null;
                target.Release();
                UnityEngine.Object.Destroy(target);
                UnityEngine.Object.Destroy(cameraObject);
            }
        }

        private static void CaptureNeutralViews(GameObject prefab, string directory)
        {
            GameObject model = UnityEngine.Object.Instantiate(prefab);
            var cameraObject = new GameObject("ImpulseNeutralViewCamera", typeof(Camera));
            Camera camera = cameraObject.GetComponent<Camera>();
            var lightObject = new GameObject("ImpulseNeutralViewLight", typeof(Light));
            var target = new RenderTexture(512, 512, 24, RenderTextureFormat.ARGB32);
            RenderTexture previous = RenderTexture.active;
            try
            {
                MeshRenderer[] renderers = model.GetComponentsInChildren<MeshRenderer>();
                Assert.AreEqual(26, renderers.Length);
                Bounds bounds = renderers[0].bounds;
                foreach (MeshRenderer renderer in renderers) bounds.Encapsulate(renderer.bounds);
                camera.enabled = false;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(0, 0, 0, 0);
                camera.orthographic = true;
                camera.nearClipPlane = .01f;
                camera.farClipPlane = 10f;
                camera.targetTexture = target;
                target.Create();
                Light light = lightObject.GetComponent<Light>();
                light.type = LightType.Directional;
                light.intensity = 1f;
                Vector3[] directions = { Vector3.forward, Vector3.right,
                    Vector3.back, Vector3.left };
                string[] names = { "front", "right", "back", "left" };
                for (int index = 0; index < directions.Length; index++)
                {
                    camera.transform.position = bounds.center + directions[index] * 3f;
                    camera.transform.LookAt(bounds.center, Vector3.up);
                    Vector3 extents = bounds.extents;
                    Vector3 right = camera.transform.right;
                    Vector3 up = camera.transform.up;
                    float halfWidth = Mathf.Abs(right.x) * extents.x +
                        Mathf.Abs(right.y) * extents.y + Mathf.Abs(right.z) * extents.z;
                    float halfHeight = Mathf.Abs(up.x) * extents.x +
                        Mathf.Abs(up.y) * extents.y + Mathf.Abs(up.z) * extents.z;
                    camera.orthographicSize = Mathf.Max(halfWidth, halfHeight) * 1.12f;
                    Vector3 keyTravel = (-directions[index] + Vector3.down * 0.45f +
                        right * 0.2f).normalized;
                    lightObject.transform.rotation = Quaternion.LookRotation(
                        keyTravel, Vector3.up);
                    var previewProperties = new MaterialPropertyBlock();
                    foreach (MeshRenderer renderer in renderers)
                    {
                        renderer.GetPropertyBlock(previewProperties);
                        previewProperties.SetFloat("_PreviewLightingEnabled", 1f);
                        previewProperties.SetVector("_PreviewKeyDirection", new Vector4(
                            -keyTravel.x, -keyTravel.y, -keyTravel.z, 0f));
                        previewProperties.SetColor("_PreviewKeyColor", Color.white);
                        previewProperties.SetFloat("_PreviewAmbient", 0.5f);
                        renderer.SetPropertyBlock(previewProperties);
                    }
                    camera.Render();
                    WritePng(target, 512, 512, directory,
                        "neutral-" + names[index] + ".png");
                }
            }
            finally
            {
                RenderTexture.active = previous;
                camera.targetTexture = null;
                target.Release();
                UnityEngine.Object.Destroy(target);
                UnityEngine.Object.Destroy(lightObject);
                UnityEngine.Object.Destroy(cameraObject);
                UnityEngine.Object.Destroy(model);
            }
        }

        private static void WritePng(RenderTexture target, int width, int height,
            string directory, string file)
        {
            Assert.IsTrue(file.StartsWith("g3-", StringComparison.Ordinal) ||
                file.StartsWith("neutral-", StringComparison.Ordinal));
            string path = Path.Combine(directory, file);
            Assert.IsFalse(File.Exists(path));
            RenderTexture.active = target;
            var pixels = new Texture2D(width, height, TextureFormat.RGBA32, false);
            try
            {
                pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                pixels.Apply();
                byte[] png = ImageConversion.EncodeToPNG(pixels);
                Assert.Greater(png.Length, 100);
                using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write,
                    FileShare.None))
                { stream.Write(png, 0, png.Length); stream.Flush(true); }
                Debug.Log("IMPULSE_CAPTURE path=" + path + " bytes=" + png.Length +
                    " sha256=" + Sha256(path));
            }
            finally { UnityEngine.Object.Destroy(pixels); }
        }

        private static string CreateFreshCaptureDirectory()
        {
            string repository = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            string path = Path.GetFullPath(Path.Combine(repository,
                CaptureRelative.Replace('/', Path.DirectorySeparatorChar)));
            if (!path.StartsWith(repository + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase) || Directory.Exists(path) || File.Exists(path))
                throw new IOException("Fresh owned capture directory is required.");
            DirectoryInfo? cursor = new DirectoryInfo(Path.GetDirectoryName(path)!);
            while (cursor != null)
            {
                if (cursor.Exists && (cursor.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Capture path traverses a reparse point.");
                if (string.Equals(cursor.FullName, repository, StringComparison.OrdinalIgnoreCase)) break;
                cursor = cursor.Parent;
            }
            if (cursor == null) throw new IOException("Capture path escapes repository.");
            Directory.CreateDirectory(path);
            return path;
        }

        private static string OwnedFixtureRoot(Guid nonce)
        {
            if (!HeadquartersB0Composition.TryResolveDemoRoot(Application.persistentDataPath,
                out string demoRoot)) throw new IOException("Owned fixture root unavailable.");
            return Path.GetFullPath(Path.Combine(demoRoot,
                HeadquartersB0Composition.FixtureDirectoryName, nonce.ToString("N")));
        }

        private static void CleanupOwnedFixture(Guid nonce, string path)
        {
            string expected = OwnedFixtureRoot(nonce);
            string full = Path.GetFullPath(path);
            if (!string.Equals(full, expected, StringComparison.OrdinalIgnoreCase))
                throw new IOException("Only the exact nonce fixture can be cleaned.");
            if (!Directory.Exists(full)) return;
            string parent = Path.GetDirectoryName(full)!;
            DirectoryInfo? cursor = new DirectoryInfo(full);
            while (cursor != null)
            {
                if (cursor.Exists && (cursor.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Fixture path traverses a reparse point.");
                if (string.Equals(cursor.FullName, parent, StringComparison.OrdinalIgnoreCase)) break;
                cursor = cursor.Parent;
            }
            if (cursor == null) throw new IOException("Fixture path escapes its parent.");
            Directory.Delete(full, true);
        }

        private static GameObject FindRoot(Scene scene)
        {
            GameObject? found = null;
            foreach (GameObject root in scene.GetRootGameObjects())
                if (root.name == RootName)
                {
                    if (found != null) throw new InvalidDataException("Duplicate saved G3 root.");
                    found = root;
                }
            return found ?? throw new InvalidDataException("Saved G3 root missing.");
        }

        private static string SceneFilePath() => Path.GetFullPath(Path.Combine(
            Application.dataPath, ScenePath.Substring("Assets/".Length)));

        private static string Sha256(string path)
        {
            using (var stream = File.OpenRead(path))
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "")
                    .ToLowerInvariant();
        }
    }
}
