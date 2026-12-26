#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using Dvoroviki.Arenas.ChalkDuel;
using Dvoroviki.Headquarters;
using Dvoroviki.Headquarters.Client;
using Dvoroviki.HeadquartersDelivery.Client;
using Dvoroviki.ImpulseRuntime;
using Dvoroviki.StoriesPuzzles.Client;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Dvoroviki.HeadquartersDelivery.Tests.PlayMode
{
    public sealed class B1HeroFlowTests
    {
        private const string HeroScene =
            "Assets/Dvoroviki/HeadquartersDelivery/Scenes/B1Hero.unity";
        private const long FullHeroTriangles = 140681 + 1431666;

        [UnityTest]
        public IEnumerator FullHeroCareStoryPuzzleDuelAndProfileSwitch()
        {
            string routeAttempt = Environment.GetEnvironmentVariable("DV_B1_HERO001_ROUTE_ATTEMPT") ??
                "01";
            if (routeAttempt != "01" && routeAttempt != "02" && routeAttempt != "03")
                throw new InvalidDataException("Only planned route attempts are allowed.");
            string save = RequiredSave();
            string output = RequiredOutput("route-attempt" + routeAttempt);
            Assert.IsFalse(Directory.Exists(save));
            Assert.IsFalse(Directory.Exists(output));
            Directory.CreateDirectory(output);
            long managedBefore = GC.GetTotalMemory(true);
            long startupStarted = Stopwatch.GetTimestamp();
            Scene scene = LoadScene(HeroScene);
            for (int i = 0; i < 90 && (!scene.IsValid() || !scene.isLoaded); i++)
                yield return null;
            Assert.IsTrue(scene.IsValid() && scene.isLoaded);
            GameObject root = SceneRoot(scene);
            HeadquartersDeliveryRoot delivery = root.GetComponent<HeadquartersDeliveryRoot>();
            HeadquartersB0View view = root.GetComponent<HeadquartersB0View>();
            Assert.IsTrue(delivery.IsHeroScene && delivery.IsConfigured);
            Assert.AreEqual(save, delivery.SaveRoot);
            SimulatePortrait(view, 1f);
            yield return null;
            Assert.IsTrue(view.LayoutFits);
            Button(root, "HeadquartersB0Canvas/Reveal").onClick.Invoke();
            ImpulseNeutralPreviewBridge preview =
                root.GetComponentInChildren<ImpulseNeutralPreviewBridge>(true);
            for (int i = 0; i < 120 && !preview.IsReady; i++) yield return null;
            Assert.IsTrue(preview.IsReady, preview.FailureCode);
            Assert.AreEqual(FullHeroTriangles, preview.LastModelTriangleCount);
            Assert.IsFalse(root.transform.Find("HeadquartersB0Canvas/TemporaryImpulse")!
                .gameObject.activeSelf);
            double startupMs = ElapsedMilliseconds(startupStarted);
            long managedAfterHero = GC.GetTotalMemory(false);
            CaptureCanvas(root, Path.Combine(output, "hq-a-100.png"));
            GameObject stage = GameObject.Find("OwnedImpulseNeutralPreviewRig") ??
                throw new InvalidOperationException("Rendered hero stage is missing.");
            (long meshBytes, long hairBytes, long materialBytes, long textureBytes) =
                RuntimeFootprint(stage);
            CaptureModel(stage, new Vector3(0.0014f, 0.4998f, 3f),
                new Vector3(0.0014f, 0.4998f, 0f), 0.70f,
                Path.Combine(output, "full-hero.png"));
            CaptureModel(stage, new Vector3(0.008f, 0.806f, 3f),
                new Vector3(0.008f, 0.806f, 0f), 0.23f,
                Path.Combine(output, "face.png"));
            CaptureModel(stage, new Vector3(-0.42f, 0.76f, 3f),
                new Vector3(-0.42f, 0.76f, 0f), 0.13f,
                Path.Combine(output, "left-hand.png"));
            CaptureModel(stage, new Vector3(-2.8f, 1.0f, 0.9f),
                new Vector3(-0.42f, 0.76f, 0f), 0.13f,
                Path.Combine(output, "left-hand-angle2.png"));
            CaptureModel(stage, new Vector3(0.42f, 0.76f, 3f),
                new Vector3(0.42f, 0.76f, 0f), 0.13f,
                Path.Combine(output, "right-hand.png"));
            CaptureModel(stage, new Vector3(2.8f, 1.0f, 0.9f),
                new Vector3(0.42f, 0.76f, 0f), 0.13f,
                Path.Combine(output, "right-hand-angle2.png"));
            var frameIntervals = new List<double>(60);
            for (int frame = 0; frame < 65; frame++)
            {
                yield return null;
                double interval = Time.unscaledDeltaTime * 1000d;
                if (frame >= 5 && interval > 0d && !double.IsNaN(interval) &&
                    !double.IsInfinity(interval)) frameIntervals.Add(interval);
            }
            frameIntervals.Sort();
            double medianFrameInterval = frameIntervals.Count == 0 ? double.NaN :
                frameIntervals[frameIntervals.Count / 2];
            double p95FrameInterval = frameIntervals.Count == 0 ? double.NaN :
                frameIntervals[(int)Math.Ceiling(frameIntervals.Count * .95d) - 1];
            WriteNew(Path.Combine(output, "metrics-base.json"),
                "{\"state\":\"B1_HERO001_EDITOR_STATIC_BASE\"," +
                "\"startup_to_hero_ms\":" + Number(startupMs) + "," +
                "\"last_prepare_ms\":" + Number(preview.LastPrepareMilliseconds) + "," +
                "\"last_render_cpu_call_ms\":" + Number(preview.LastRenderCallMilliseconds) + "," +
                "\"model_triangles\":" + preview.LastModelTriangleCount + "," +
                "\"mesh_runtime_bytes\":" + meshBytes + "," +
                "\"hair_mesh_runtime_bytes\":" + hairBytes + "," +
                "\"material_runtime_bytes\":" + materialBytes + "," +
                "\"texture_runtime_bytes\":" + textureBytes + "," +
                "\"valid_frame_intervals\":" + frameIntervals.Count + "," +
                "\"editor_steady_frame_interval_median_ms\":" +
                    NumberOrUnavailable(medianFrameInterval) + "," +
                "\"editor_steady_frame_interval_p95_ms\":" +
                    NumberOrUnavailable(p95FrameInterval) + "," +
                "\"gpu_timing\":\"NOT_RUN\",\"device_fps\":\"NOT_RUN\"}");
            Assert.Greater(preview.LastPrepareMilliseconds, 0d);
            Assert.Greater(preview.LastRenderCallMilliseconds, 0d);
            Assert.Greater(meshBytes, 0L);
            Assert.Greater(hairBytes, 0L);

            SyntheticProfileProvider provider = new SyntheticProfileProvider();
            HeadquartersLocalStore store = Store(save, provider);
            SyntheticProfile a = provider.Get(SyntheticProfileSlot.A);
            SyntheticProfile b = provider.Get(SyntheticProfileSlot.B);
            var careClickMilliseconds = new double[4];
            for (int i = 0; i < 4; i++)
            {
                Button(root, "HeadquartersB0Canvas/CareLauncher").onClick.Invoke();
                long careStarted = Stopwatch.GetTimestamp();
                Button(root, "HeadquartersB0Canvas/Care" + i).onClick.Invoke();
                careClickMilliseconds[i] = ElapsedMilliseconds(careStarted);
                Assert.AreEqual(i + 1, Snapshot(store, a).CareEventCount);
            }
            HeadquartersSnapshot cared = Snapshot(store, a);
            Assert.AreEqual(4, cared.EventLedger.Count);
            Assert.AreEqual(0, cared.TotalXp);
            Assert.AreEqual(0, cared.WalletSparks);
            Button(root, "HeadquartersB0Canvas/MoreLauncher").onClick.Invoke();
            Button(root, "HeadquartersB0Canvas/Route2").onClick.Invoke();
            Assert.IsFalse(preview.HasOwnedTarget, "Story overlay releases the owned hero target.");
            StoriesPuzzlesPanel panel = root.GetComponentInChildren<StoriesPuzzlesPanel>(true);
            Button(panel.gameObject, "StoryCatalog/CatalogSTORY-001").onClick.Invoke();
            Button(panel.gameObject, "StoryPages/StoryNext").onClick.Invoke();
            Button(panel.gameObject, "StoryPages/StoryNext").onClick.Invoke();
            Assert.AreEqual(2, panel.Session.PageIndex);
            Button(panel.gameObject, "M3Close").onClick.Invoke();
            for (int i = 0; i < 120 && !preview.IsReady; i++) yield return null;
            Assert.IsTrue(preview.IsReady, preview.FailureCode);
            Button(root, "HeadquartersB0Canvas/MoreLauncher").onClick.Invoke();
            Button(root, "HeadquartersB0Canvas/Route3").onClick.Invoke();
            Assert.IsFalse(preview.HasOwnedTarget);
            Button(panel.gameObject, "PuzzleCatalog/CatalogPUZ-001").onClick.Invoke();
            foreach (char command in "DDRDRR")
                Button(panel.gameObject, "PuzzleScreen/Command" + command).onClick.Invoke();
            Button(panel.gameObject, "PuzzleScreen/RunPuzzle").onClick.Invoke();
            Assert.IsTrue(panel.Session.PuzzleSolved);
            Button(panel.gameObject, "M3Close").onClick.Invoke();
            for (int i = 0; i < 120 && !preview.IsReady; i++) yield return null;
            Assert.IsTrue(preview.IsReady, preview.FailureCode);

            Button(root, "HeadquartersB0Canvas/Route1").onClick.Invoke();
            StoriesPuzzlesDuelBridge duelBridge =
                UnityEngine.Object.FindFirstObjectByType<StoriesPuzzlesDuelBridge>();
            Assert.IsNotNull(duelBridge);
            for (int i = 0; i < 120 && !duelBridge.InDuel; i++) yield return null;
            Assert.IsTrue(duelBridge.InDuel);
            Assert.IsFalse(preview.HasOwnedRig);
            Scene duelScene = SceneManager.GetSceneByPath(StoriesPuzzlesDuelBridge.ChalkScenePath);
            ChalkDuelPresenter duel = duelScene.GetRootGameObjects()
                .Single(x => x.name == "ChalkDuelTechnicalRoot")
                .GetComponent<ChalkDuelPresenter>();
            for (int i = 0; i < 30 && !duel.IsInitialized; i++) yield return null;
            Assert.IsTrue(duel.IsInitialized);
            ChalkDuelCellView first = duel.View.Cells.First(x => x.Row == 0 && x.Column == 0);
            first.Button.onClick.Invoke();
            duel.View.ConfirmButton.onClick.Invoke();
            Assert.IsTrue(File.Exists(Path.Combine(save, "chalk-duel-A.json")));
            Button(duelBridge.gameObject, "M3TechnicalReturnCanvas/ReturnToHQ").onClick.Invoke();
            for (int i = 0; i < 120 && duelBridge.InDuel; i++) yield return null;
            for (int i = 0; i < 120 && !preview.IsReady; i++) yield return null;
            Assert.IsFalse(duelBridge.InDuel);
            Assert.IsTrue(preview.IsReady, preview.FailureCode);
            Assert.AreEqual(1, root.GetComponentsInChildren<ImpulseNeutralPreviewBridge>(true).Length);

            GameObject priorProfileStage = GameObject.Find("OwnedImpulseNeutralPreviewRig") ??
                throw new InvalidOperationException("A's owned hero stage is missing after duel return.");
            Button(root, "HeadquartersB0Canvas/Profile1").onClick.Invoke();
            Assert.AreEqual(SyntheticProfileSlot.B, view.CurrentProfileSlot);
            Assert.IsFalse(priorProfileStage.activeSelf,
                "Profile change must disable and release A's owned stage.");
            GameObject? nextProfileStage = GameObject.Find("OwnedImpulseNeutralPreviewRig");
            if (nextProfileStage != null)
                Assert.AreNotSame(priorProfileStage, nextProfileStage);
            Assert.AreEqual(0, Snapshot(store, b).CareEventCount);
            Assert.AreEqual(4, Snapshot(store, a).CareEventCount);
            Assert.IsFalse(File.Exists(Path.Combine(save, "chalk-duel-B.json")));
            Button(root, "HeadquartersB0Canvas/Reveal").onClick.Invoke();
            SimulatePortrait(view, 1.5f);
            for (int i = 0; i < 120 && !preview.IsReady; i++) yield return null;
            Assert.IsTrue(view.LayoutFits);
            Assert.IsTrue(view.FeedbackZonesDoNotOverlap());
            Assert.IsTrue(preview.IsReady, preview.FailureCode);
            CaptureCanvas(root, Path.Combine(output, "hq-b-150.png"));

            var bad = ScriptableObject.CreateInstance<ImpulseNeutralBinding>();
            try
            {
                view.SetNeutralPreviewBinding(bad);
                Assert.IsFalse(preview.IsReady);
                Assert.IsFalse(preview.HasOwnedTarget);
                Assert.IsFalse(preview.HasOwnedRig);
                Assert.IsTrue(root.transform.Find("HeadquartersB0Canvas/TemporaryImpulse")!
                    .gameObject.activeSelf, "Bad art uses a visible fallback, not a fake ready hero.");
                Button(root, "HeadquartersB0Canvas/CareLauncher").onClick.Invoke();
                Assert.IsTrue(Button(root, "HeadquartersB0Canvas/Care0").interactable);
                Button(root, "HeadquartersB0Canvas/CareClose").onClick.Invoke();
                Assert.AreEqual(4, Snapshot(store, a).CareEventCount);
                Assert.AreEqual(0, Snapshot(store, b).CareEventCount);
            }
            finally { UnityEngine.Object.Destroy(bad); }

            WriteNew(Path.Combine(output, "metrics.json"), "{\"state\":\"B1_HERO001_EDITOR_STATIC\"," +
                "\"startup_to_hero_ms\":" + Number(startupMs) + "," +
                "\"last_prepare_ms\":" + Number(preview.LastPrepareMilliseconds) + "," +
                "\"last_render_cpu_call_ms\":" + Number(preview.LastRenderCallMilliseconds) + "," +
                "\"model_triangles\":" + preview.LastModelTriangleCount + "," +
                "\"managed_before_bytes\":" + managedBefore + "," +
                "\"managed_after_hero_bytes\":" + managedAfterHero + "," +
                "\"mesh_runtime_bytes\":" + meshBytes + "," +
                "\"hair_mesh_runtime_bytes\":" + hairBytes + "," +
                "\"material_runtime_bytes\":" + materialBytes + "," +
                "\"texture_runtime_bytes\":" + textureBytes + "," +
                "\"care_click_cpu_ms\":[" + string.Join(",",
                    careClickMilliseconds.Select(Number)) + "]," +
                "\"valid_frame_intervals\":" + frameIntervals.Count + "," +
                "\"editor_steady_frame_interval_median_ms\":" +
                    NumberOrUnavailable(medianFrameInterval) + "," +
                "\"editor_steady_frame_interval_p95_ms\":" +
                    NumberOrUnavailable(p95FrameInterval) + "," +
                "\"steady_update_cpu\":\"NOT_AVAILABLE\"," +
                "\"gpu_timing\":\"NOT_RUN\",\"device_fps\":\"NOT_RUN\"}");
            WriteNew(Path.Combine(output, "stage-one.json"),
                "{\"care_a\":4,\"care_b\":0,\"story_page_a\":2," +
                "\"puzzle_a\":true,\"duel_a_saved\":true,\"bad_art_fallback\":true}");
            AsyncOperation unload = SceneManager.UnloadSceneAsync(scene);
            if (unload != null) yield return unload;
            yield return null;
            Assert.IsFalse(scene.isLoaded);
            Assert.IsNull(GameObject.Find("OwnedImpulseNeutralPreviewRig"));
        }

        [UnityTest]
        public IEnumerator ReopenRestoresAWithoutLeakingIntoB()
        {
            string save = RequiredSave();
            string output = RequiredOutput("reopen-attempt01");
            Assert.IsTrue(File.Exists(Path.Combine(PreviousOutput(), "stage-one.json")));
            Assert.IsTrue(Directory.Exists(save));
            Assert.IsFalse(Directory.Exists(output));
            Directory.CreateDirectory(output);
            Scene scene = LoadScene(HeroScene);
            for (int i = 0; i < 90 && (!scene.IsValid() || !scene.isLoaded); i++) yield return null;
            GameObject root = SceneRoot(scene);
            HeadquartersB0View view = root.GetComponent<HeadquartersB0View>();
            SimulatePortrait(view, 1f);
            ImpulseNeutralPreviewBridge preview =
                root.GetComponentInChildren<ImpulseNeutralPreviewBridge>(true);
            for (int i = 0; i < 120 && !preview.IsReady; i++) yield return null;
            Assert.IsTrue(preview.IsReady, preview.FailureCode);
            Assert.IsFalse(Button(root, "HeadquartersB0Canvas/Reveal").gameObject.activeSelf);
            SyntheticProfileProvider provider = new SyntheticProfileProvider();
            HeadquartersLocalStore store = Store(save, provider);
            SyntheticProfile a = provider.Get(SyntheticProfileSlot.A);
            SyntheticProfile b = provider.Get(SyntheticProfileSlot.B);
            Assert.AreEqual(4, Snapshot(store, a).CareEventCount);
            Assert.AreEqual(0, Snapshot(store, b).CareEventCount);
            Assert.IsTrue(File.Exists(Path.Combine(save, "chalk-duel-A.json")));
            Assert.IsFalse(File.Exists(Path.Combine(save, "chalk-duel-B.json")));
            var reading = new StoryPuzzleLocalStore(Path.Combine(save, "StoriesPuzzles-local-v1"));
            Assert.AreEqual(2, reading.LoadStory(StoryPuzzleSlot.A, "STORY-001").page_index);
            Assert.AreEqual(0, reading.LoadStory(StoryPuzzleSlot.B, "STORY-001").page_index);
            Assert.IsTrue(reading.LoadPuzzle(StoryPuzzleSlot.A, "PUZ-001").solved);
            Assert.IsFalse(reading.LoadPuzzle(StoryPuzzleSlot.B, "PUZ-001").solved);
            CaptureCanvas(root, Path.Combine(output, "hq-a-reopened.png"));
            Button(root, "HeadquartersB0Canvas/Profile1").onClick.Invoke();
            Assert.AreEqual(SyntheticProfileSlot.B, view.CurrentProfileSlot);
            Assert.AreEqual(0, Snapshot(store, b).CareEventCount);
            Assert.AreEqual(4, Snapshot(store, a).CareEventCount);
            WriteNew(Path.Combine(output, "reopen.json"),
                "{\"state\":\"PASS_SEPARATE_EDITOR_PROCESS\"," +
                "\"care_a\":4,\"care_b\":0,\"story_a_page\":2," +
                "\"puzzle_a\":true,\"duel_a_present\":true,\"duel_b_present\":false}");
            AsyncOperation unload = SceneManager.UnloadSceneAsync(scene);
            if (unload != null) yield return unload;
            yield return null;
            Assert.IsNull(GameObject.Find("OwnedImpulseNeutralPreviewRig"));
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

        private static GameObject SceneRoot(Scene scene) => scene.GetRootGameObjects()
            .Single(x => x.name == "B1HeroRoot");

        private static Button Button(GameObject root, string path)
        {
            Transform? child = root.transform.Find(path);
            Assert.IsNotNull(child, "Missing UI path " + path);
            Button? button = child!.GetComponent<Button>();
            Assert.IsNotNull(button, "Missing button " + path);
            return button!;
        }

        private static void SimulatePortrait(HeadquartersB0View view, float scale)
        {
            HeadquartersV2Layout layout =
                HeadquartersV2Layout.For(HeadquartersV2Profile.GalaxyS26Ultra);
            view.ConfigureLayoutSimulation(HeadquartersV2Profile.GalaxyS26Ultra,
                new Rect(0, layout.SafeTop, layout.Width,
                    layout.Height - layout.SafeTop - layout.SafeBottom), scale);
        }

        private static HeadquartersLocalStore Store(string root, SyntheticProfileProvider provider)
        {
            string baselinePath = Path.Combine(Application.dataPath,
                HeadquartersB0Composition.BaselineAssetPath.Substring(7));
            Assert.IsTrue(HeadquartersB0Composition.TryBuildRules(File.ReadAllBytes(baselinePath),
                out HeadquartersRules? rules, out _));
            return new HeadquartersLocalStore(root, provider,
                new HeadquartersLocalCodec(provider, rules!));
        }

        private static HeadquartersSnapshot Snapshot(HeadquartersLocalStore store,
            SyntheticProfile profile)
        {
            StoreLoadResult loaded = store.Load(profile.ProfileId);
            Assert.AreEqual(StoreLoadStatus.Found, loaded.Status);
            Assert.IsNotNull(loaded.Snapshot);
            return loaded.Snapshot!;
        }

        private static string RequiredSave()
        {
            string? requested = Environment.GetEnvironmentVariable(
                HeadquartersDeliveryRoot.HeroSaveRootEnvironment);
            Assert.IsNotNull(requested);
            return HeadquartersDeliveryRoot.ResolveHeroSaveRoot(requested);
        }

        private static string RequiredOutput(string attempt)
        {
            string? requested = Environment.GetEnvironmentVariable("DV_B1_HERO001_OUTPUT_ROOT");
            string project = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            string expected = Path.Combine(project, "builds", "DV-B1-HERO001", "runtime", attempt);
            if (string.IsNullOrWhiteSpace(requested) || !Path.IsPathFullyQualified(requested) ||
                !string.Equals(Path.GetFullPath(requested), expected,
                    StringComparison.OrdinalIgnoreCase))
                throw new IOException("Exact B1 hero output required.");
            return expected;
        }

        private static string PreviousOutput()
        {
            string project = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            return Path.Combine(project, "builds", "DV-B1-HERO001", "runtime", "route-attempt03");
        }

        private static void CaptureCanvas(GameObject root, string path)
        {
            Canvas canvas = root.transform.Find("HeadquartersB0Canvas")!.GetComponent<Canvas>();
            HeadquartersV2Layout layout =
                HeadquartersV2Layout.For(HeadquartersV2Profile.GalaxyS26Ultra);
            var cameraObject = new GameObject("B1HeroCaptureCamera", typeof(Camera));
            Camera camera = cameraObject.GetComponent<Camera>();
            var target = new RenderTexture(layout.Width, layout.Height, 24,
                RenderTextureFormat.ARGB32);
            Texture2D? pixels = null;
            RenderTexture? previous = RenderTexture.active;
            RenderMode oldMode = canvas.renderMode;
            Camera? oldCamera = canvas.worldCamera;
            float oldDistance = canvas.planeDistance;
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
                var colors = new HashSet<int>();
                foreach (Color32 color in pixels.GetPixels32())
                    colors.Add(color.r * 65536 + color.g * 256 + color.b);
                WriteNew(path, pixels.EncodeToPNG());
                Assert.Greater(colors.Count, 12);
            }
            finally
            {
                canvas.renderMode = oldMode;
                canvas.worldCamera = oldCamera;
                canvas.planeDistance = oldDistance;
                RenderTexture.active = previous;
                camera.targetTexture = null;
                target.Release();
                UnityEngine.Object.Destroy(target);
                UnityEngine.Object.Destroy(cameraObject);
                if (pixels != null) UnityEngine.Object.Destroy(pixels);
            }
        }

        private static void CaptureModel(GameObject stage, Vector3 cameraOffset,
            Vector3 focusOffset, float halfHeight, string path)
        {
            var cameraObject = new GameObject("B1HeroCloseupCamera", typeof(Camera));
            Camera camera = cameraObject.GetComponent<Camera>();
            var target = new RenderTexture(512, 512, 24, RenderTextureFormat.ARGB32);
            Texture2D? pixels = null;
            RenderTexture? previous = RenderTexture.active;
            try
            {
                camera.enabled = false;
                camera.cullingMask = 1 << 30;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(0.02f, 0.04f, 0.06f);
                camera.allowHDR = false;
                camera.allowMSAA = false;
                camera.orthographic = true;
                camera.orthographicSize = halfHeight;
                camera.nearClipPlane = 0.01f;
                camera.farClipPlane = 20f;
                camera.transform.position = stage.transform.position + cameraOffset;
                camera.transform.LookAt(stage.transform.position + focusOffset, Vector3.up);
                camera.targetTexture = target;
                Assert.IsTrue(target.Create());
                camera.Render();
                RenderTexture.active = target;
                pixels = new Texture2D(512, 512, TextureFormat.RGB24, false);
                pixels.ReadPixels(new Rect(0, 0, 512, 512), 0, 0);
                pixels.Apply(false, false);
                var colors = new HashSet<int>();
                foreach (Color32 color in pixels.GetPixels32())
                    colors.Add(color.r * 65536 + color.g * 256 + color.b);
                WriteNew(path, pixels.EncodeToPNG());
                Assert.Greater(colors.Count, 12);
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

        private static (long meshBytes, long hairBytes, long materialBytes,
            long textureBytes) RuntimeFootprint(GameObject stage)
        {
            var seenMeshes = new HashSet<Mesh>();
            var seenMaterials = new HashSet<Material>();
            var seenTextures = new HashSet<Texture>();
            long meshBytes = 0, hairBytes = 0, materialBytes = 0, textureBytes = 0;
            foreach (MeshRenderer renderer in stage.GetComponentsInChildren<MeshRenderer>(true))
            {
                Mesh? mesh = renderer.GetComponent<MeshFilter>()?.sharedMesh;
                if (mesh != null && seenMeshes.Add(mesh))
                {
                    long bytes = Profiler.GetRuntimeMemorySizeLong(mesh);
                    meshBytes += bytes;
                    if (renderer.name.Contains("HAIR", StringComparison.Ordinal)) hairBytes += bytes;
                }
                foreach (Material material in renderer.sharedMaterials)
                {
                    if (material == null || !seenMaterials.Add(material)) continue;
                    materialBytes += Profiler.GetRuntimeMemorySizeLong(material);
                    foreach (string property in new[] { "_BaseMap", "_RoughnessMap", "_ORMMap", "_NormalMap" })
                    {
                        Texture? texture = material.HasProperty(property) ?
                            material.GetTexture(property) : null;
                        if (texture != null && seenTextures.Add(texture))
                            textureBytes += Profiler.GetRuntimeMemorySizeLong(texture);
                    }
                }
            }
            return (meshBytes, hairBytes, materialBytes, textureBytes);
        }

        private static void WriteNew(string path, string value) =>
            WriteNew(path, new System.Text.UTF8Encoding(false, true).GetBytes(value + "\n"));

        private static void WriteNew(string path, byte[] bytes)
        {
            using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            file.Write(bytes, 0, bytes.Length);
            file.Flush(true);
        }

        private static double ElapsedMilliseconds(long started) =>
            (Stopwatch.GetTimestamp() - started) * 1000d / Stopwatch.Frequency;

        private static string Number(double value) => value.ToString("R", CultureInfo.InvariantCulture);

        private static string NumberOrUnavailable(double value) =>
            double.IsNaN(value) || double.IsInfinity(value) || value <= 0d ?
                "\"NOT_AVAILABLE\"" : Number(value);
    }
}
