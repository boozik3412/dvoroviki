#nullable enable
using System;
using System.Collections;
using System.IO;
using System.Security.Cryptography;
using Dvoroviki.Headquarters;
using Dvoroviki.Headquarters.Client;
using Dvoroviki.StoriesPuzzles.Client;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Dvoroviki.StoriesPuzzles.Client.Tests.Editor
{
    public sealed class StoryPuzzleShowcaseTests
    {
        private const string HeadquartersScene = StoriesPuzzlesDuelBridge.HeadquartersScenePath;
        private const string SceneSha = "2dcfa62516c1b2c07c25ef0c69af3f3a2a1220a6d19600deba96f70feaadbdfe";
        private const string RootName = "HeadquartersB0SyntheticRoot";

        [UnityTest]
        public IEnumerator SavedHeadquartersShowsStoryPuzzleAndReturnFromTechnicalDuel()
        {
            Assert.IsFalse(Application.isPlaying);
            Assert.AreEqual(SceneSha, Sha(SceneFilePath()));
            Scene saved = EditorSceneManager.OpenScene(HeadquartersScene, OpenSceneMode.Additive);
            Assert.IsTrue(saved.IsValid() && saved.isLoaded && SceneManager.SetActiveScene(saved));
            GameObject editorRoot = FindRoot(saved);
            editorRoot.SetActive(false); // Runtime fixture binds before Awake; never save this edit.
            yield return new EnterPlayMode();

            Scene playScene = SceneManager.GetSceneByPath(HeadquartersScene);
            Assert.IsTrue(Application.isPlaying && playScene.IsValid() && playScene.isLoaded);
            GameObject first = FindRoot(playScene);
            Assert.IsFalse(first.activeSelf);
            Guid nonce = Guid.NewGuid();
            string ownedRoot = OwnedFixtureRoot(nonce);
            Assert.IsFalse(Directory.Exists(ownedRoot));
            StoriesPuzzlesDuelBridge? bridge = null;
            try
            {
                HeadquartersB0View view = first.GetComponent<HeadquartersB0View>();
                HeadquartersB0Composition composition = first.GetComponent<HeadquartersB0Composition>();
                HeadquartersV2Layout profile = HeadquartersV2Layout.For(HeadquartersV2Profile.GalaxyS26Ultra);
                view.ConfigureLayoutSimulation(HeadquartersV2Profile.GalaxyS26Ultra,
                    new Rect(0f, profile.SafeTop, profile.Width,
                        profile.Height - profile.SafeTop - profile.SafeBottom), 1f);
                composition.SetOwnedPlayModeFixture(nonce);
                first.SetActive(true);
                yield return null;
                Assert.IsTrue(view.IsComposed && view.LayoutFits);
                Assert.AreEqual(1, composition.ConfigureAttemptCount);
                Transform ui = first.transform.Find("HeadquartersB0Canvas");
                Button reveal = ui.Find("Reveal").GetComponent<Button>();
                Assert.IsTrue(reveal.gameObject.activeSelf && reveal.interactable);
                reveal.onClick.Invoke();
                yield return null;
                Button careLauncher = ui.Find("CareLauncher").GetComponent<Button>();
                careLauncher.onClick.Invoke();
                Button care = ui.Find("Care0").GetComponent<Button>();
                Assert.IsTrue(care.interactable);
                care.onClick.Invoke();

                Button more = ui.Find("MoreLauncher").GetComponent<Button>();
                Assert.IsTrue(more.interactable);
                more.onClick.Invoke();
                Button storyRoute = ui.Find("Route2").GetComponent<Button>();
                Assert.IsTrue(storyRoute.gameObject.activeInHierarchy && storyRoute.interactable);
                storyRoute.onClick.Invoke();
                yield return null;
                Transform moduleRoot = first.transform.Find("M3StoriesPuzzles");
                Assert.IsNotNull(moduleRoot);
                StoriesPuzzlesPanel panel = moduleRoot.GetComponent<StoriesPuzzlesPanel>();
                Assert.AreEqual(StoriesPuzzlesScreen.StoryCatalog, panel.Screen);
                string storyCatalogPng = CapturePath("reading002-catalog-100-412x893.png");
                CapturePortrait(first, storyCatalogPng, profile);
                Debug.Log("READING002_CATALOG_100 bytes=" + new FileInfo(storyCatalogPng).Length +
                    " sha=" + Sha(storyCatalogPng));
                view.ConfigureLayoutSimulation(HeadquartersV2Profile.GalaxyS26Ultra,
                    new Rect(0f, profile.SafeTop, profile.Width,
                        profile.Height - profile.SafeTop - profile.SafeBottom), 1.5f);
                yield return null;
                Assert.IsTrue(panel.LayoutFits);
                string storyCatalog150Png = CapturePath("reading002-catalog-150-412x893.png");
                CapturePortrait(first, storyCatalog150Png, profile);
                Debug.Log("READING002_CATALOG_150 bytes=" + new FileInfo(storyCatalog150Png).Length +
                    " sha=" + Sha(storyCatalog150Png));
                view.ConfigureLayoutSimulation(HeadquartersV2Profile.GalaxyS26Ultra,
                    new Rect(0f, profile.SafeTop, profile.Width,
                        profile.Height - profile.SafeTop - profile.SafeBottom), 1f);
                yield return null;
                moduleRoot.Find("StoryCatalog/CatalogSTORY-002").GetComponent<Button>().onClick.Invoke();
                Assert.AreEqual("STORY-002", panel.Session.StoryId);
                Assert.AreEqual(6, panel.Session.PageCount);
                string storyTwoPng = CapturePath("reading002-story002-page-412x893.png");
                CapturePortrait(first, storyTwoPng, profile);
                Debug.Log("READING002_STORY002 bytes=" + new FileInfo(storyTwoPng).Length +
                    " sha=" + Sha(storyTwoPng));
                panel.Session.SetPage(5);
                moduleRoot.Find("StoryPages/StoryNext").GetComponent<Button>().onClick.Invoke();
                moduleRoot.Find("StoryFactual/FactualB").GetComponent<Button>().onClick.Invoke();
                Assert.That(moduleRoot.Find("StoryFactual/FactualExplanationScroll/Viewport/Content/ContentText")
                    .GetComponent<Text>().text, Does.Contain("Проверка по одному действию"));
                string factualPng = CapturePath("reading002-factual-412x893.png");
                CapturePortrait(first, factualPng, profile);
                moduleRoot.Find("StoryFactual/FactualContinue").GetComponent<Button>().onClick.Invoke();
                InputField personal = moduleRoot.Find("StoryPersonal/PersonalAnswer")
                    .GetComponent<InputField>();
                const string sentinel = "PRIVATE_READING002_SHOWCASE_8172";
                personal.text = sentinel;
                moduleRoot.Find("M3Close").GetComponent<Button>().onClick.Invoke();
                Assert.AreEqual(string.Empty, personal.text);
                Assert.AreEqual(StoriesPuzzlesScreen.Closed, panel.Screen);
                more.onClick.Invoke();
                storyRoute.onClick.Invoke();
                Assert.AreEqual(StoriesPuzzlesScreen.StoryCatalog, panel.Screen);
                panel.SelectStory("STORY-002");
                Assert.AreEqual(5, panel.Session.PageIndex, "Unfinished story resumes at page six.");
                moduleRoot.Find("StoryPages/StoryNext").GetComponent<Button>().onClick.Invoke();
                moduleRoot.Find("StoryFactual/FactualA").GetComponent<Button>().onClick.Invoke();
                moduleRoot.Find("StoryFactual/FactualContinue").GetComponent<Button>().onClick.Invoke();
                moduleRoot.Find("StoryPersonal/SkipPersonal").GetComponent<Button>().onClick.Invoke();
                Assert.IsTrue(panel.Session.StoryCompleted);
                Assert.AreEqual(StoriesPuzzlesScreen.StoryCatalog, panel.Screen);
                panel.SelectStory("STORY-002");
                Assert.AreEqual(0, panel.Session.PageIndex, "Completed story starts a local reread.");
                moduleRoot.Find("StoryPages/StoryPrevious").GetComponent<Button>().onClick.Invoke();
                Assert.AreEqual(StoriesPuzzlesScreen.StoryCatalog, panel.Screen);
                panel.SelectStory("STORY-003");
                Assert.AreEqual(5, panel.Session.PageCount);
                view.ConfigureLayoutSimulation(HeadquartersV2Profile.GalaxyS26Ultra,
                    new Rect(0f, profile.SafeTop, profile.Width,
                        profile.Height - profile.SafeTop - profile.SafeBottom), 1.5f);
                yield return null;
                Assert.IsTrue(panel.LayoutFits);
                string storyThreePng = CapturePath("reading002-story003-page-150-412x893.png");
                CapturePortrait(first, storyThreePng, profile);
                Debug.Log("READING002_STORY003_150 bytes=" + new FileInfo(storyThreePng).Length +
                    " sha=" + Sha(storyThreePng));
                view.ConfigureLayoutSimulation(HeadquartersV2Profile.GalaxyS26Ultra,
                    new Rect(0f, profile.SafeTop, profile.Width,
                        profile.Height - profile.SafeTop - profile.SafeBottom), 1f);
                yield return null;
                moduleRoot.Find("M3Close").GetComponent<Button>().onClick.Invoke();
                Assert.AreEqual(StoriesPuzzlesScreen.Closed, panel.Screen);
                more.onClick.Invoke();
                Button puzzleRoute = ui.Find("Route3").GetComponent<Button>();
                Assert.IsTrue(puzzleRoute.gameObject.activeInHierarchy && puzzleRoute.interactable);
                puzzleRoute.onClick.Invoke();
                yield return null;
                Assert.AreEqual(StoriesPuzzlesScreen.PuzzleCatalog, panel.Screen);
                string catalogPng = CapturePath("reading002-puzzle-catalog-412x893.png");
                CapturePortrait(first, catalogPng, profile);
                Debug.Log("PUZZLES002_CATALOG_CAPTURE bytes=" + new FileInfo(catalogPng).Length +
                    " sha=" + Sha(catalogPng));
                view.ConfigureLayoutSimulation(HeadquartersV2Profile.GalaxyS26Ultra,
                    new Rect(0f, profile.SafeTop, profile.Width,
                        profile.Height - profile.SafeTop - profile.SafeBottom), 1.5f);
                yield return null;
                Assert.IsTrue(panel.LayoutFits);
                Assert.GreaterOrEqual(moduleRoot.Find("PuzzleCatalog/CatalogPUZ-001")
                    .GetComponentInChildren<Text>().fontSize, 27);
                string catalog150Png = CapturePath("reading002-puzzle-catalog-150-412x893.png");
                CapturePortrait(first, catalog150Png, profile);
                Debug.Log("PUZZLES002_CATALOG_150_CAPTURE bytes=" + new FileInfo(catalog150Png).Length +
                    " sha=" + Sha(catalog150Png));
                view.ConfigureLayoutSimulation(HeadquartersV2Profile.GalaxyS26Ultra,
                    new Rect(0f, profile.SafeTop, profile.Width,
                        profile.Height - profile.SafeTop - profile.SafeBottom), 1f);
                yield return null;
                Assert.IsTrue(panel.LayoutFits);
                moduleRoot.Find("PuzzleCatalog/CatalogPUZ-001").GetComponent<Button>().onClick.Invoke();
                Assert.AreEqual(StoriesPuzzlesScreen.Puzzle, panel.Screen);
                foreach (char command in "DDRDRR")
                    moduleRoot.Find("PuzzleScreen/Command" + command).GetComponent<Button>().onClick.Invoke();
                moduleRoot.Find("PuzzleScreen/RunPuzzle").GetComponent<Button>().onClick.Invoke();
                Assert.IsTrue(panel.Session.PuzzleSolved);
                string puzzlePng = CapturePath("reading002-puz001-412x893.png");
                CapturePortrait(first, puzzlePng, profile);
                Debug.Log("M3_PUZZLE_CAPTURE bytes=" + new FileInfo(puzzlePng).Length + " sha=" + Sha(puzzlePng));
                moduleRoot.Find("PuzzleScreen/PuzzleBackToCatalog").GetComponent<Button>().onClick.Invoke();
                Assert.AreEqual(StoriesPuzzlesScreen.PuzzleCatalog, panel.Screen);
                moduleRoot.Find("PuzzleCatalog/CatalogPUZ-006").GetComponent<Button>().onClick.Invoke();
                Assert.AreEqual("PUZ-006", panel.Session.PuzzleId);
                foreach (char command in "URRRUU")
                    moduleRoot.Find("PuzzleScreen/Command" + command).GetComponent<Button>().onClick.Invoke();
                moduleRoot.Find("PuzzleScreen/RunPuzzle").GetComponent<Button>().onClick.Invoke();
                Assert.IsTrue(panel.Session.PuzzleSolved);
                string puzzleSixPng = CapturePath("reading002-puz006-412x893.png");
                CapturePortrait(first, puzzleSixPng, profile);
                Debug.Log("PUZZLES002_PUZ006_CAPTURE bytes=" + new FileInfo(puzzleSixPng).Length +
                    " sha=" + Sha(puzzleSixPng));
                moduleRoot.Find("M3Close").GetComponent<Button>().onClick.Invoke();
                Assert.AreEqual(StoriesPuzzlesScreen.Closed, panel.Screen);

                Button arena = ui.Find("Route1").GetComponent<Button>();
                Assert.IsTrue(arena.interactable, "Technical duel is not an earned-unlock gate.");
                arena.onClick.Invoke();
                float deadline = Time.realtimeSinceStartup + 10f;
                do
                {
                    bridge = UnityEngine.Object.FindFirstObjectByType<StoriesPuzzlesDuelBridge>();
                    if (bridge != null && bridge.InDuel) break;
                    yield return null;
                } while (Time.realtimeSinceStartup < deadline);
                Assert.IsNotNull(bridge);
                Assert.IsTrue(bridge!.InDuel);
                Assert.IsFalse(first.activeSelf);
                Assert.IsTrue(SceneManager.GetSceneByPath(StoriesPuzzlesDuelBridge.ChalkScenePath).isLoaded);
                Button returnButton = bridge.transform.Find("M3TechnicalReturnCanvas/ReturnToHQ")
                    .GetComponent<Button>();
                Assert.IsTrue(returnButton.interactable);
                returnButton.onClick.Invoke();
                deadline = Time.realtimeSinceStartup + 10f;
                while (bridge != null && bridge.Transitioning && Time.realtimeSinceStartup < deadline)
                    yield return null;
                Assert.IsTrue(first.activeSelf);
                Assert.IsFalse(bridge!.InDuel);
                Assert.AreEqual(playScene.handle, SceneManager.GetActiveScene().handle);
                Assert.IsTrue(view.IsComposed && view.LayoutFits);
                string returnPng = CapturePath("reading002-return-412x893.png");
                CapturePortrait(first, returnPng, profile);
                Debug.Log("M3_RETURN_CAPTURE bytes=" + new FileInfo(returnPng).Length + " sha=" + Sha(returnPng));

                TextAsset baseline = AssetDatabase.LoadAssetAtPath<TextAsset>(
                    HeadquartersB0Composition.BaselineAssetPath);
                Assert.IsNotNull(baseline);
                Assert.IsTrue(HeadquartersB0Composition.TryBuildRules(baseline.bytes,
                    out HeadquartersRules? rules, out _));
                var provider = new SyntheticProfileProvider();
                var codec = new HeadquartersLocalCodec(provider, rules!);
                var store = new HeadquartersLocalStore(ownedRoot, provider, codec);
                StoreLoadResult savedHero = store.Load(provider.Get(SyntheticProfileSlot.A).ProfileId);
                Assert.AreEqual(StoreLoadStatus.Found, savedHero.Status);
                Assert.AreEqual(1, savedHero.Snapshot!.CareEventCount);
                var local = new StoryPuzzleLocalStore(Path.Combine(ownedRoot, "StoriesPuzzles-local-v1"));
                Assert.IsTrue(local.LoadStory(StoryPuzzleSlot.A, "STORY-002").completed);
                Assert.IsFalse(local.LoadStory(StoryPuzzleSlot.A, "STORY-003").completed);
                Assert.IsFalse(local.LoadStory(StoryPuzzleSlot.B, "STORY-002").completed);
                Assert.That(File.ReadAllText(local.StoryPath(StoryPuzzleSlot.A, "STORY-002")),
                    Does.Not.Contain(sentinel));
                Assert.IsTrue(local.LoadPuzzle(StoryPuzzleSlot.A).solved);
                Assert.IsTrue(local.LoadPuzzle(StoryPuzzleSlot.A, "PUZ-006").solved);
                Assert.IsFalse(local.LoadPuzzle(StoryPuzzleSlot.B).solved);
                Assert.IsFalse(local.LoadPuzzle(StoryPuzzleSlot.B, "PUZ-006").solved);
            }
            finally
            {
                if (bridge != null) UnityEngine.Object.Destroy(bridge.gameObject);
                if (first != null) UnityEngine.Object.Destroy(first);
                CleanupOwnedFixture(nonce, ownedRoot);
            }
            yield return new ExitPlayMode();
            Assert.AreEqual(SceneSha, Sha(SceneFilePath()), "The pinned saved headquarters scene must not change.");
        }

        private static GameObject FindRoot(Scene scene)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
                if (root.name == RootName) return root;
            throw new InvalidOperationException("The saved headquarters root is missing.");
        }

        private static string SceneFilePath() => Path.GetFullPath(Path.Combine(Application.dataPath,
            HeadquartersScene.Substring("Assets/".Length)));
        private static string RepositoryPath() => Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));

        private static string CapturePath(string fileName)
        {
            if (fileName != "reading002-catalog-100-412x893.png" &&
                fileName != "reading002-catalog-150-412x893.png" &&
                fileName != "reading002-story002-page-412x893.png" &&
                fileName != "reading002-factual-412x893.png" &&
                fileName != "reading002-story003-page-150-412x893.png" &&
                fileName != "reading002-puzzle-catalog-412x893.png" &&
                fileName != "reading002-puzzle-catalog-150-412x893.png" &&
                fileName != "reading002-puz001-412x893.png" &&
                fileName != "reading002-puz006-412x893.png" &&
                fileName != "reading002-return-412x893.png")
                throw new ArgumentException("Unexpected capture name.");
            string repository = RepositoryPath();
            string root = Path.GetFullPath(Path.Combine(repository, "reports", "DV-M3-READING002", "actual01"));
            if (!root.StartsWith(repository + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                !Directory.Exists(root)) throw new IOException("Fresh owned M3 result directory is required.");
            DirectoryInfo? cursor = new DirectoryInfo(root);
            while (cursor != null)
            {
                if (cursor.Exists && (cursor.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Capture output through reparse point is forbidden.");
                if (cursor.FullName == repository) break;
                cursor = cursor.Parent;
            }
            if (cursor == null) throw new IOException("Capture repository ancestor is missing.");
            string path = Path.Combine(root, fileName);
            if (File.Exists(path) || Directory.Exists(path)) throw new IOException("Fresh capture target required.");
            return path;
        }

        private static void CapturePortrait(GameObject root, string path, HeadquartersV2Layout profile)
        {
            Canvas[] all = root.GetComponentsInChildren<Canvas>(true);
            var cameraObject = new GameObject("M3CaptureCamera", typeof(Camera));
            Camera camera = cameraObject.GetComponent<Camera>();
            var target = new RenderTexture(profile.Width, profile.Height, 24, RenderTextureFormat.ARGB32);
            Texture2D? pixels = null, decoded = null;
            RenderTexture previousTarget = RenderTexture.active;
            var active = new System.Collections.Generic.List<Canvas>();
            var modes = new System.Collections.Generic.List<RenderMode>();
            var cameras = new System.Collections.Generic.List<Camera>();
            var distances = new System.Collections.Generic.List<float>();
            try
            {
                camera.enabled = false; camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.black; camera.orthographic = true;
                camera.transform.position = new Vector3(0f, 0f, -10f);
                camera.targetTexture = target; target.Create();
                foreach (Canvas canvas in all)
                {
                    if (!canvas.gameObject.activeInHierarchy) continue;
                    active.Add(canvas); modes.Add(canvas.renderMode);
                    cameras.Add(canvas.worldCamera); distances.Add(canvas.planeDistance);
                    canvas.renderMode = RenderMode.ScreenSpaceCamera;
                    canvas.worldCamera = camera; canvas.planeDistance = 1f;
                }
                Assert.GreaterOrEqual(active.Count, 1);
                Canvas.ForceUpdateCanvases(); camera.Render();
                RenderTexture.active = target;
                pixels = new Texture2D(profile.Width, profile.Height, TextureFormat.RGB24, false);
                pixels.ReadPixels(new Rect(0, 0, profile.Width, profile.Height), 0, 0);
                pixels.Apply();
                byte[] png = ImageConversion.EncodeToPNG(pixels);
                Assert.Greater(png.Length, 100);
                using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                { file.Write(png, 0, png.Length); file.Flush(true); }
                decoded = new Texture2D(2, 2);
                Assert.IsTrue(ImageConversion.LoadImage(decoded, File.ReadAllBytes(path)));
                Assert.AreEqual(profile.Width, decoded.width); Assert.AreEqual(profile.Height, decoded.height);
            }
            finally
            {
                for (int i = 0; i < active.Count; i++)
                { active[i].renderMode = modes[i]; active[i].worldCamera = cameras[i]; active[i].planeDistance = distances[i]; }
                RenderTexture.active = previousTarget; camera.targetTexture = null; target.Release();
                UnityEngine.Object.Destroy(target); UnityEngine.Object.Destroy(cameraObject);
                if (pixels != null) UnityEngine.Object.Destroy(pixels);
                if (decoded != null) UnityEngine.Object.Destroy(decoded);
            }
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
            if (Path.GetFullPath(ownedRoot) != expected)
                throw new IOException("Only this nonce-owned fixture may be removed.");
            if (!Directory.Exists(expected)) return;
            DirectoryInfo? cursor = new DirectoryInfo(expected);
            string parent = Path.GetDirectoryName(expected)!;
            while (cursor != null)
            {
                if (cursor.Exists && (cursor.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Fixture cleanup through reparse point is forbidden.");
                if (cursor.FullName == parent) break;
                cursor = cursor.Parent;
            }
            if (cursor == null) throw new IOException("Owned fixture parent is missing.");
            Directory.Delete(expected, true);
        }

        private static string Sha(string path)
        {
            using (var stream = File.OpenRead(path))
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        }
    }
}
