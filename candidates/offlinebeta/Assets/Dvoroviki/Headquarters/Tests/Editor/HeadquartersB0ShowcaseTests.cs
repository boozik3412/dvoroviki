#nullable enable
using System;
using System.Collections;
using System.IO;
using System.Security.Cryptography;
using Dvoroviki.Headquarters.Client;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Dvoroviki.Headquarters.Client.Tests.Editor
{
    public sealed class HeadquartersB0ShowcaseTests
    {
        private const string ScenePath = "Assets/Dvoroviki/Headquarters/Scenes/HeadquartersB0.unity";
        private const string V4Path = "Assets/Dvoroviki/Headquarters/Art/ModernCourtyardV4.png";
        private const string RootName = "HeadquartersB0SyntheticRoot";
        private const string FreshCaptureRelative =
            "DV-M1-IMPULSE-NEUTRAL001/UNITY04/hq-pin-captures";
        private const string ApprovedSceneSha256 =
            "2f16582ecec7216c748c4e6bc34bb29a4cab901e625a88d7c9917385e07eab42";

        [UnityTest]
        public IEnumerator SavedSceneShowsNormalHeroCapturesPngAndReopensCare()
        {
            Assert.IsFalse(Application.isPlaying);
            Assert.IsTrue(File.Exists(SceneFilePath()), "The separately built scene must exist before capture.");
            Assert.AreEqual(ApprovedSceneSha256, Sha256(SceneFilePath()),
                "The saved scene must match its accepted pre-PlayMode bytes.");

            Scene saved = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
            Assert.IsTrue(saved.IsValid() && saved.isLoaded);
            Assert.IsTrue(SceneManager.SetActiveScene(saved));
            GameObject editorRoot = FindRoot(saved);
            Assert.IsTrue(editorRoot.activeSelf);
            editorRoot.SetActive(false); // PlayMode fixture must bind before its Awake; never save this edit.
            yield return new EnterPlayMode();

            Assert.IsTrue(Application.isPlaying);
            Scene playScene = SceneManager.GetSceneByPath(ScenePath);
            Assert.IsTrue(playScene.IsValid() && playScene.isLoaded);
            GameObject first = FindRoot(playScene);
            Assert.IsFalse(first.activeSelf);
            Guid nonce = Guid.NewGuid();
            string ownedRoot = OwnedFixtureRoot(nonce);
            Assert.IsFalse(Directory.Exists(ownedRoot), "The owned PlayMode fixture must be fresh.");
            GameObject? reopened = null;
            try
            {
                // EditMode iterator locals can be lost across EnterPlayMode's domain reload.
                string repository = RepositoryPath();
                CreateFreshCaptureRoot(repository);
                string closedPng = CapturePath(repository, "headquarters-s26-closed100.png");
                string carePng = CapturePath(repository, "headquarters-s26-care100.png");
                string morePng = CapturePath(repository, "headquarters-s26-more100.png");
                HeadquartersB0View view = first.GetComponent<HeadquartersB0View>();
                HeadquartersB0Composition composer = first.GetComponent<HeadquartersB0Composition>();
                Assert.IsNotNull(view); Assert.IsNotNull(composer);
                HeadquartersV2Layout layout = HeadquartersV2Layout.For(HeadquartersV2Profile.GalaxyS26Ultra);
                view.ConfigureLayoutSimulation(HeadquartersV2Profile.GalaxyS26Ultra,
                    new Rect(0, layout.SafeTop, layout.Width,
                        layout.Height - layout.SafeTop - layout.SafeBottom), 1f);
                composer.SetOwnedPlayModeFixture(nonce);
                first.SetActive(true);
                yield return null;
                Assert.AreEqual(1, composer.ConfigureAttemptCount);
                Assert.IsTrue(view.IsComposed && view.LayoutFits);

                Sprite v4 = AssetDatabase.LoadAssetAtPath<Sprite>(V4Path);
                Assert.IsNotNull(v4);
                Image background = first.transform.Find("HeadquartersB0Canvas/CourtyardV4").GetComponent<Image>();
                Assert.AreSame(v4, background.sprite, "The saved scene must render the approved V4 Sprite.");
                Button reveal = first.transform.Find("HeadquartersB0Canvas/Reveal").GetComponent<Button>();
                Assert.IsTrue(reveal.gameObject.activeSelf && reveal.interactable);
                reveal.onClick.Invoke();
                yield return null;
                yield return null;
                Transform neutral = first.transform.Find("HeadquartersB0Canvas/NeutralImpulsePreview");
                RawImage neutralImage = neutral.GetComponent<RawImage>();
                Assert.IsTrue(neutral.gameObject.activeSelf && neutralImage.enabled &&
                    neutralImage.texture is RenderTexture,
                    "The saved scene must display the bound production hero after reveal.");
                Assert.IsFalse(first.transform.Find("HeadquartersB0Canvas/TemporaryImpulse")
                    .gameObject.activeSelf);
                Assert.AreEqual(HeadquartersG3Panel.Closed, view.OpenPanel);
                Assert.IsFalse(first.transform.Find("HeadquartersB0Canvas/Care0").gameObject.activeSelf);
                CapturePortraitUnityPng(first, layout, closedPng);
                Debug.Log("G3_SHOWCASE_CLOSED path=" + closedPng + " bytes=" +
                    new FileInfo(closedPng).Length + " sha256=" + Sha256(closedPng));

                Button careLauncher = first.transform.Find("HeadquartersB0Canvas/CareLauncher")
                    .GetComponent<Button>();
                Assert.IsTrue(careLauncher.interactable);
                careLauncher.onClick.Invoke();
                Assert.AreEqual(HeadquartersG3Panel.Care, view.OpenPanel);
                Assert.IsTrue(view.LayoutFits);
                for (int i = 0; i < 4; i++)
                {
                    Button careButton = first.transform.Find("HeadquartersB0Canvas/Care" + i).GetComponent<Button>();
                    Assert.IsTrue(careButton.gameObject.activeInHierarchy, "All four care actions must be visible.");
                    Assert.IsNotEmpty(careButton.GetComponentInChildren<Text>().text);
                }
                Button care = first.transform.Find("HeadquartersB0Canvas/Care0").GetComponent<Button>();
                Assert.IsTrue(care.interactable, "Normal-scale care must be offered before screenshot.");
                CapturePortraitUnityPng(first, layout, carePng);
                Debug.Log("G3_SHOWCASE_CARE path=" + carePng + " bytes=" +
                    new FileInfo(carePng).Length + " sha256=" + Sha256(carePng));

                TextAsset baseline = AssetDatabase.LoadAssetAtPath<TextAsset>(
                    HeadquartersB0Composition.BaselineAssetPath);
                Assert.IsNotNull(baseline);
                Assert.IsTrue(HeadquartersB0Composition.TryBuildRules(baseline.bytes,
                    out HeadquartersRules? rules, out _));
                var provider = new SyntheticProfileProvider();
                var codec = new HeadquartersLocalCodec(provider, rules!);
                var store = new HeadquartersLocalStore(ownedRoot, provider, codec);
                SyntheticProfile profile = provider.Get(SyntheticProfileSlot.A);
                care.onClick.Invoke();
                Assert.AreEqual(HeadquartersG3Panel.Closed, view.OpenPanel);
                StoreLoadResult cared = store.Load(profile.ProfileId);
                Assert.AreEqual(StoreLoadStatus.Found, cared.Status);
                Assert.AreEqual(1, cared.Snapshot!.CareEventCount);
                var heroId = cared.Snapshot.HeroId;
                var eventId = cared.Snapshot.EventLedger[0].EventId;
                Button moreLauncher = first.transform.Find("HeadquartersB0Canvas/MoreLauncher")
                    .GetComponent<Button>();
                Assert.IsTrue(moreLauncher.interactable);
                moreLauncher.onClick.Invoke();
                Assert.AreEqual(HeadquartersG3Panel.More, view.OpenPanel);
                Assert.IsTrue(view.LayoutFits);
                for (int i = 2; i < 4; i++)
                    Assert.IsTrue(first.transform.Find("HeadquartersB0Canvas/Route" + i).gameObject.activeSelf);
                CapturePortraitUnityPng(first, layout, morePng);
                Debug.Log("G3_SHOWCASE_MORE path=" + morePng + " bytes=" +
                    new FileInfo(morePng).Length + " sha256=" + Sha256(morePng));

                UnityEngine.Object.Destroy(first);
                yield return null;
                reopened = new GameObject("B0ShowcaseReopened"); reopened.SetActive(false);
                HeadquartersB0View nextView = reopened.AddComponent<HeadquartersB0View>();
                HeadquartersB0Composition nextComposer = reopened.AddComponent<HeadquartersB0Composition>();
                nextComposer.BindReferences(nextView, baseline, v4);
                nextView.ConfigureLayoutSimulation(HeadquartersV2Profile.GalaxyS26Ultra,
                    new Rect(0, layout.SafeTop, layout.Width,
                        layout.Height - layout.SafeTop - layout.SafeBottom), 1f);
                nextComposer.SetOwnedPlayModeFixture(nonce);
                reopened.SetActive(true);
                yield return null;
                Assert.IsTrue(nextView.IsComposed);
                Assert.AreEqual(HeadquartersG3Panel.Closed, nextView.OpenPanel);
                Assert.IsFalse(reopened.transform.Find("HeadquartersB0Canvas/Reveal").gameObject.activeSelf);
                StoreLoadResult persisted = store.Load(profile.ProfileId);
                Assert.AreEqual(StoreLoadStatus.Found, persisted.Status);
                Assert.AreEqual(heroId, persisted.Snapshot!.HeroId);
                Assert.AreEqual(1, persisted.Snapshot.CareEventCount);
                Assert.AreEqual(eventId, persisted.Snapshot.EventLedger[0].EventId);
            }
            finally
            {
                if (first != null) UnityEngine.Object.Destroy(first);
                if (reopened != null) UnityEngine.Object.Destroy(reopened);
                CleanupOwnedFixture(nonce, ownedRoot);
            }
            yield return new ExitPlayMode();
            Assert.AreEqual(ApprovedSceneSha256, Sha256(SceneFilePath()),
                "Capture must not overwrite the pinned saved scene after ExitPlayMode.");
        }

        private static string RepositoryPath() =>
            Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));

        private static string SceneFilePath() =>
            Path.GetFullPath(Path.Combine(Application.dataPath,
                ScenePath.Substring("Assets/".Length)));

        private static GameObject FindRoot(Scene scene)
        {
            GameObject? found = null;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (root.name != RootName) continue;
                if (found != null) throw new InvalidOperationException("Duplicate saved B0 roots.");
                found = root;
            }
            return found ?? throw new InvalidOperationException("Saved B0 root is missing.");
        }

        private static void CapturePortraitUnityPng(GameObject root, HeadquartersV2Layout layout,
            string capturePath)
        {
            Canvas canvas = root.transform.Find("HeadquartersB0Canvas").GetComponent<Canvas>();
            var cameraObject = new GameObject("B0ShowcaseCaptureCamera", typeof(Camera));
            Camera camera = cameraObject.GetComponent<Camera>();
            var target = new RenderTexture(layout.Width, layout.Height, 24, RenderTextureFormat.ARGB32);
            Texture2D? pixels = null;
            Texture2D? decoded = null;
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
                camera.transform.position = new Vector3(0f, 0f, -10f);
                camera.targetTexture = target;
                target.Create();
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = camera;
                canvas.planeDistance = 1f;
                Canvas.ForceUpdateCanvases();
                Rect canvasRect = ((RectTransform)canvas.transform).rect;
                Assert.That(canvasRect.width, Is.EqualTo(layout.Width).Within(1f));
                Assert.That(canvasRect.height, Is.EqualTo(layout.Height).Within(1f));
                camera.Render();
                RenderTexture.active = target;
                pixels = new Texture2D(layout.Width, layout.Height, TextureFormat.RGB24, false);
                pixels.ReadPixels(new Rect(0, 0, layout.Width, layout.Height), 0, 0);
                pixels.Apply();
                byte[] png = ImageConversion.EncodeToPNG(pixels);
                Assert.Greater(png.Length, 100, "Unity must render a nonempty portrait PNG.");
                using (var file = new FileStream(capturePath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    file.Write(png, 0, png.Length);
                    file.Flush(true);
                }
                decoded = new Texture2D(2, 2);
                Assert.IsTrue(ImageConversion.LoadImage(decoded, File.ReadAllBytes(capturePath)));
                Assert.AreEqual(layout.Width, decoded.width);
                Assert.AreEqual(layout.Height, decoded.height);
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
                if (pixels != null) UnityEngine.Object.Destroy(pixels);
                if (decoded != null) UnityEngine.Object.Destroy(decoded);
            }
        }

        private static void CreateFreshCaptureRoot(string repository)
        {
            string builds = Path.GetFullPath(Path.Combine(repository, "builds"));
            string root = Path.GetFullPath(Path.Combine(builds,
                FreshCaptureRelative.Replace('/', Path.DirectorySeparatorChar)));
            if (!builds.StartsWith(repository + Path.DirectorySeparatorChar,
                    StringComparison.OrdinalIgnoreCase) ||
                !root.StartsWith(builds + Path.DirectorySeparatorChar,
                    StringComparison.OrdinalIgnoreCase) ||
                File.Exists(builds) || File.Exists(root) || Directory.Exists(root))
                throw new IOException("One fresh owned G3 capture directory is required.");
            if (!Directory.Exists(builds)) Directory.CreateDirectory(builds);
            DirectoryInfo? cursor = new DirectoryInfo(root);
            while (cursor != null)
            {
                if (cursor.Exists && (cursor.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Capture directory through a reparse point is forbidden.");
                if (string.Equals(cursor.FullName, repository, StringComparison.OrdinalIgnoreCase)) break;
                cursor = cursor.Parent;
            }
            if (cursor == null) throw new IOException("Capture repository ancestor is missing.");
            DirectoryInfo created = Directory.CreateDirectory(root);
            if ((created.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Fresh capture directory became a reparse point.");
        }

        private static string CapturePath(string repository, string fileName)
        {
            if (fileName != "headquarters-s26-closed100.png" &&
                fileName != "headquarters-s26-care100.png" &&
                fileName != "headquarters-s26-more100.png")
                throw new ArgumentException("Unexpected G3 capture name.", nameof(fileName));
            string builds = Path.GetFullPath(Path.Combine(repository, "builds"));
            string root = Path.GetFullPath(Path.Combine(builds,
                FreshCaptureRelative.Replace('/', Path.DirectorySeparatorChar)));
            if (!root.StartsWith(builds + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                !Directory.Exists(root)) throw new IOException("Fresh owned showcase run root is required.");
            DirectoryInfo? cursor = new DirectoryInfo(root);
            while (cursor != null)
            {
                if (cursor.Exists && (cursor.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Screenshot output through a reparse point is forbidden.");
                if (string.Equals(cursor.FullName, repository, StringComparison.OrdinalIgnoreCase)) break;
                cursor = cursor.Parent;
            }
            if (cursor == null) throw new IOException("Owned screenshot repository ancestor is missing.");
            string capture = Path.Combine(root, fileName);
            if (File.Exists(capture) || Directory.Exists(capture))
                throw new IOException("One fresh screenshot target is required.");
            return capture;
        }

        private static string OwnedFixtureRoot(Guid nonce)
        {
            if (nonce == Guid.Empty ||
                !HeadquartersB0Composition.TryResolveDemoRoot(Application.persistentDataPath,
                    out string demoRoot)) throw new IOException("Synthetic fixture root is unavailable.");
            string parent = Path.GetFullPath(Path.Combine(demoRoot,
                HeadquartersB0Composition.FixtureDirectoryName));
            string owned = Path.GetFullPath(Path.Combine(parent, nonce.ToString("N")));
            if (!owned.StartsWith(parent + Path.DirectorySeparatorChar,
                    StringComparison.OrdinalIgnoreCase)) throw new IOException("Fixture escapes its owned parent.");
            return owned;
        }

        private static void CleanupOwnedFixture(Guid nonce, string ownedRoot)
        {
            string expected = OwnedFixtureRoot(nonce);
            string full = Path.GetFullPath(ownedRoot);
            if (!string.Equals(full, expected, StringComparison.OrdinalIgnoreCase))
                throw new IOException("Only this owned nonce fixture may be removed.");
            if (!Directory.Exists(full)) return;
            DirectoryInfo? cursor = new DirectoryInfo(full);
            string parent = Path.GetDirectoryName(full)!;
            while (cursor != null)
            {
                if (cursor.Exists && (cursor.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Fixture cleanup through a reparse point is forbidden.");
                if (string.Equals(cursor.FullName, parent, StringComparison.OrdinalIgnoreCase)) break;
                cursor = cursor.Parent;
            }
            if (cursor == null) throw new IOException("Owned fixture parent is missing.");
            Directory.Delete(full, true);
        }

        private static string Sha256(string path)
        {
            using (var stream = File.OpenRead(path))
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        }
    }
}
