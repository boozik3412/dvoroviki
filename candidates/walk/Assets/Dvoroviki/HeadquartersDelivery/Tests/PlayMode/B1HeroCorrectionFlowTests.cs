#nullable enable
#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Dvoroviki.Headquarters;
using Dvoroviki.Headquarters.Client;
using Dvoroviki.HeadquartersDelivery.Client;
using Dvoroviki.ImpulseRuntime;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Dvoroviki.HeadquartersDelivery.Tests.PlayMode
{
    public sealed class B1HeroCorrectionFlowTests
    {
        private const string HeroScene =
            "Assets/Dvoroviki/HeadquartersDelivery/Scenes/B1Hero.unity";

        [UnityTest]
        public IEnumerator RenderFaultCleansOwnershipThenFallbackCareBAndOwnedUpdateCpu()
        {
            string save = RequiredSave();
            string output = RequiredOutput("fault-care-attempt01");
            Assert.IsFalse(Directory.Exists(save));
            Assert.IsFalse(Directory.Exists(output));
            Directory.CreateDirectory(output);
            Scene scene = LoadScene(HeroScene);
            for (int i = 0; i < 90 && (!scene.IsValid() || !scene.isLoaded); i++)
                yield return null;
            Assert.IsTrue(scene.IsValid() && scene.isLoaded);
            GameObject root = scene.GetRootGameObjects().Single(x => x.name == "B1HeroRoot");
            HeadquartersDeliveryRoot delivery = root.GetComponent<HeadquartersDeliveryRoot>();
            HeadquartersB0View view = root.GetComponent<HeadquartersB0View>();
            Assert.IsTrue(delivery.IsConfigured && delivery.IsHeroScene);
            Assert.AreEqual(save, delivery.SaveRoot);
            SimulatePortrait(view, 1f);
            yield return null;
            Assert.IsTrue(view.NavigationLabelsReadable(),
                "The unchanged G3 navigation words must fit without overlap at 100%.");
            Button(root, "HeadquartersB0Canvas/Profile1").onClick.Invoke();
            Assert.AreEqual(SyntheticProfileSlot.B, view.CurrentProfileSlot);
            Button reveal = Button(root, "HeadquartersB0Canvas/Reveal");
            if (reveal.gameObject.activeSelf) reveal.onClick.Invoke();
            ImpulseNeutralPreviewBridge bridge = root.GetComponentInChildren<
                ImpulseNeutralPreviewBridge>(true);
            Assert.IsNotNull(bridge);
            bridge.HideAndRelease();
            int readyEvents = 0;
            bridge.ReadyChanged += () => readyEvents++;
            bridge.InjectRenderFailureOnceForTests();
            Assert.IsFalse(bridge.Show(true));
            Assert.IsTrue(bridge.HasOwnedRig && bridge.HasOwnedCamera && bridge.HasOwnedTarget,
                "The fault is injected after guarded acquisition, before render publication.");
            for (int i = 0; i < 60 && !bridge.RequiresExplicitRetry; i++) yield return null;
            WriteNew(Path.Combine(output, "render-failure.json"),
                "{\"failure_code\":\"" + bridge.FailureCode + "\"," +
                "\"ready_events\":" + readyEvents + "," +
                "\"rig_owned\":" + Bool(bridge.HasOwnedRig) + "," +
                "\"camera_owned\":" + Bool(bridge.HasOwnedCamera) + "," +
                "\"target_owned\":" + Bool(bridge.HasOwnedTarget) + "}");
            Assert.IsTrue(bridge.RequiresExplicitRetry);
            Assert.AreEqual("preview_render_exception", bridge.FailureCode);
            Assert.AreEqual(1, readyEvents);
            Assert.IsFalse(bridge.IsReady || bridge.HasOwnedRig || bridge.HasOwnedCamera ||
                bridge.HasOwnedTarget);
            Assert.IsTrue(root.transform.Find("HeadquartersB0Canvas/TemporaryImpulse")!
                .gameObject.activeSelf);
            for (int i = 0; i < 2; i++) yield return null;
            Assert.IsFalse(bridge.HasOwnedRig, "No automatic render retry may leak a new clone.");
            Assert.AreEqual(1, readyEvents);

            Assert.IsFalse(bridge.RetryFailedPreview()); // A frame is pending, not yet published.
            for (int i = 0; i < 60 && !bridge.IsReady; i++) yield return null;
            Assert.IsTrue(bridge.IsReady, bridge.FailureCode);
            Assert.AreEqual(string.Empty, bridge.FailureCode);
            Assert.AreEqual(2, readyEvents);
            Assert.IsTrue(bridge.HasOwnedRig && bridge.HasOwnedCamera && bridge.HasOwnedTarget);
            CaptureCanvas(root, Path.Combine(output, "render-retry-success.png"));

            view.ConfigureOwnedUpdateCpuSampling(true);
            var samples = new List<(int frame, double milliseconds)>(60);
            string rawPath = Path.Combine(output, "owned-update-raw.jsonl");
            using (var file = new FileStream(rawPath, FileMode.CreateNew, FileAccess.Write,
                FileShare.None))
            using (var writer = new StreamWriter(file, new UTF8Encoding(false, true))
                { AutoFlush = true })
            {
                for (int index = 0; index < 60; index++)
                {
                    yield return null;
                    int frame = view.LastOwnedUpdateFrameId;
                    double milliseconds = view.LastOwnedUpdateCpuMilliseconds;
                    writer.WriteLine("{\"frame_id\":" + frame +
                        ",\"headquarters_update_cpu_ms\":" + Number(milliseconds) + "}");
                    samples.Add((frame, milliseconds));
                }
            }
            view.ConfigureOwnedUpdateCpuSampling(false);
            double[] ordered = samples.Select(x => x.milliseconds).OrderBy(x => x).ToArray();
            WriteNew(Path.Combine(output, "owned-update-summary.json"),
                "{\"scope\":\"HeadquartersB0View.Update CPU only; no Canvas/GPU/FPS\"," +
                "\"samples\":" + samples.Count + "," +
                "\"first_frame_id\":" + samples[0].frame + "," +
                "\"last_frame_id\":" + samples[samples.Count - 1].frame + "," +
                "\"median_cpu_ms\":" + Number(ordered[ordered.Length / 2]) + "," +
                "\"p95_cpu_ms\":" + Number(ordered[(int)Math.Ceiling(ordered.Length * .95d) - 1]) + "}");
            Assert.AreEqual(60, samples.Count);
            for (int index = 0; index < samples.Count; index++)
            {
                Assert.IsTrue(samples[index].frame > 0);
                Assert.IsTrue(samples[index].milliseconds >= 0d &&
                    !double.IsNaN(samples[index].milliseconds) &&
                    !double.IsInfinity(samples[index].milliseconds));
                if (index > 0) Assert.Greater(samples[index].frame, samples[index - 1].frame);
            }

            SyntheticProfileProvider provider = new SyntheticProfileProvider();
            HeadquartersLocalStore store = Store(save, provider);
            SyntheticProfile a = provider.Get(SyntheticProfileSlot.A);
            SyntheticProfile b = provider.Get(SyntheticProfileSlot.B);
            HeadquartersSnapshot beforeA = Snapshot(store, a);
            HeadquartersSnapshot beforeB = Snapshot(store, b);
            Assert.AreEqual(0, beforeA.CareEventCount);
            Assert.AreEqual(0, beforeB.CareEventCount);
            var bad = ScriptableObject.CreateInstance<ImpulseNeutralBinding>();
            try
            {
                view.SetNeutralPreviewBinding(bad);
                Assert.IsFalse(bridge.IsReady || bridge.HasOwnedRig || bridge.HasOwnedCamera ||
                    bridge.HasOwnedTarget);
                Assert.IsTrue(root.transform.Find("HeadquartersB0Canvas/TemporaryImpulse")!
                    .gameObject.activeSelf);
                Button(root, "HeadquartersB0Canvas/CareLauncher").onClick.Invoke();
                Button action = Button(root, "HeadquartersB0Canvas/Care0");
                Assert.IsTrue(action.interactable);
                action.onClick.Invoke();
                HeadquartersSnapshot afterA = Snapshot(store, a);
                HeadquartersSnapshot afterB = Snapshot(store, b);
                WriteNew(Path.Combine(output, "fallback-care.json"),
                    "{\"state\":\"B_CARE_WHILE_BAD_ART_FALLBACK\"," +
                    "\"a_before\":" + beforeA.CareEventCount + "," +
                    "\"a_after\":" + afterA.CareEventCount + "," +
                    "\"b_before\":" + beforeB.CareEventCount + "," +
                    "\"b_after\":" + afterB.CareEventCount + "," +
                    "\"b_event_count\":" + afterB.EventLedger.Count + "," +
                    "\"b_total_xp\":" + afterB.TotalXp + "," +
                    "\"b_sparks\":" + afterB.WalletSparks + "}");
                Assert.AreEqual(beforeA.CareEventCount, afterA.CareEventCount);
                Assert.AreEqual(1, afterB.CareEventCount);
                Assert.AreEqual(1, afterB.EventLedger.Count);
                Assert.AreEqual(0, afterB.TotalXp);
                Assert.AreEqual(0, afterB.WalletSparks);
                WriteNew(Path.Combine(output, "b-event-id.txt"),
                    afterB.EventLedger[0].EventId.ToString());
                CaptureCanvas(root, Path.Combine(output, "fallback-after-care.png"));
            }
            finally { UnityEngine.Object.Destroy(bad); }
            AsyncOperation unload = SceneManager.UnloadSceneAsync(scene);
            if (unload != null) yield return unload;
            yield return null;
            Assert.IsNull(GameObject.Find("OwnedImpulseNeutralPreviewRig"));
        }

        [UnityTest]
        public IEnumerator ReopenBInSeparateProcessKeepsOneCareEventAndOriginalHero()
        {
            string save = RequiredSave();
            string output = RequiredOutput("reopen-attempt01");
            string first = PreviousOutput();
            Assert.IsTrue(File.Exists(Path.Combine(first, "fallback-care.json")));
            Assert.IsTrue(File.Exists(Path.Combine(first, "b-event-id.txt")));
            Assert.IsTrue(Directory.Exists(save));
            Assert.IsFalse(Directory.Exists(output));
            Directory.CreateDirectory(output);
            Scene scene = LoadScene(HeroScene);
            for (int i = 0; i < 90 && (!scene.IsValid() || !scene.isLoaded); i++) yield return null;
            GameObject root = scene.GetRootGameObjects().Single(x => x.name == "B1HeroRoot");
            HeadquartersB0View view = root.GetComponent<HeadquartersB0View>();
            SimulatePortrait(view, 1f);
            Button(root, "HeadquartersB0Canvas/Profile1").onClick.Invoke();
            for (int i = 0; i < 60 && !root.GetComponentInChildren<
                    ImpulseNeutralPreviewBridge>(true).IsReady; i++) yield return null;
            Assert.AreEqual(SyntheticProfileSlot.B, view.CurrentProfileSlot);
            Assert.IsTrue(root.GetComponentInChildren<ImpulseNeutralPreviewBridge>(true).IsReady);
            SyntheticProfileProvider provider = new SyntheticProfileProvider();
            HeadquartersLocalStore store = Store(save, provider);
            HeadquartersSnapshot a = Snapshot(store, provider.Get(SyntheticProfileSlot.A));
            HeadquartersSnapshot b = Snapshot(store, provider.Get(SyntheticProfileSlot.B));
            string expectedEvent = File.ReadAllText(Path.Combine(first, "b-event-id.txt"),
                new UTF8Encoding(false, true)).Trim();
            WriteNew(Path.Combine(output, "reopen-state.json"),
                "{\"state\":\"SEPARATE_PROCESS_B_REOPEN\"," +
                "\"a_care\":" + a.CareEventCount + "," +
                "\"b_care\":" + b.CareEventCount + "," +
                "\"b_event_count\":" + b.EventLedger.Count + "," +
                "\"b_xp\":" + b.TotalXp + "," +
                "\"b_sparks\":" + b.WalletSparks + "}");
            Assert.AreEqual(0, a.CareEventCount);
            Assert.AreEqual(1, b.CareEventCount);
            Assert.AreEqual(1, b.EventLedger.Count);
            Assert.AreEqual(expectedEvent, b.EventLedger[0].EventId.ToString());
            Assert.AreEqual(0, b.TotalXp);
            Assert.AreEqual(0, b.WalletSparks);
            CaptureCanvas(root, Path.Combine(output, "b-reopened.png"));
            Button(root, "HeadquartersB0Canvas/Profile0").onClick.Invoke();
            Button(root, "HeadquartersB0Canvas/Profile1").onClick.Invoke();
            Assert.AreEqual(1, Snapshot(store, provider.Get(SyntheticProfileSlot.B)).CareEventCount);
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

        private static Button Button(GameObject root, string path)
        {
            Transform? node = root.transform.Find(path);
            Assert.IsNotNull(node, "Missing UI path " + path);
            Button? button = node!.GetComponent<Button>();
            Assert.IsNotNull(button);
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
            string baseline = Path.Combine(Application.dataPath,
                HeadquartersB0Composition.BaselineAssetPath.Substring(7));
            Assert.IsTrue(HeadquartersB0Composition.TryBuildRules(File.ReadAllBytes(baseline),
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
            if (string.IsNullOrWhiteSpace(requested))
                throw new IOException("Exact correction save root required.");
            return HeadquartersDeliveryRoot.ResolveHeroSaveRoot(requested);
        }

        private static string RequiredOutput(string attempt)
        {
            string? requested = Environment.GetEnvironmentVariable("DV_B1_HERO_CORRECTION_OUTPUT_ROOT");
            string project = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            string expected = Path.Combine(project, "builds", "DV-B1-HERO001", "correction01",
                "primary", "runtime", attempt);
            if (string.IsNullOrWhiteSpace(requested) || !Path.IsPathFullyQualified(requested) ||
                !string.Equals(Path.GetFullPath(requested), expected,
                    StringComparison.OrdinalIgnoreCase))
                throw new IOException("Exact correction output root required.");
            return expected;
        }

        private static string PreviousOutput()
        {
            string project = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            return Path.Combine(project, "builds", "DV-B1-HERO001", "correction01",
                "primary", "runtime", "fault-care-attempt01");
        }

        private static void CaptureCanvas(GameObject root, string path)
        {
            Canvas canvas = root.transform.Find("HeadquartersB0Canvas")!.GetComponent<Canvas>();
            HeadquartersV2Layout layout =
                HeadquartersV2Layout.For(HeadquartersV2Profile.GalaxyS26Ultra);
            var cameraObject = new GameObject("B1CorrectionCaptureCamera", typeof(Camera));
            Camera camera = cameraObject.GetComponent<Camera>();
            var target = new RenderTexture(layout.Width, layout.Height, 24,
                RenderTextureFormat.ARGB32);
            Texture2D? pixels = null;
            RenderTexture? prior = RenderTexture.active;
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
                WriteNew(path, pixels.EncodeToPNG());
            }
            finally
            {
                canvas.renderMode = oldMode;
                canvas.worldCamera = oldCamera;
                canvas.planeDistance = oldDistance;
                RenderTexture.active = prior;
                camera.targetTexture = null;
                target.Release();
                UnityEngine.Object.Destroy(target);
                UnityEngine.Object.Destroy(cameraObject);
                if (pixels != null) UnityEngine.Object.Destroy(pixels);
            }
        }

        private static string Bool(bool value) => value ? "true" : "false";
        private static string Number(double value) =>
            double.IsNaN(value) || double.IsInfinity(value) ?
                "\"NOT_AVAILABLE\"" : value.ToString("R", CultureInfo.InvariantCulture);
        private static void WriteNew(string path, string text) =>
            WriteNew(path, new UTF8Encoding(false, true).GetBytes(text + "\n"));
        private static void WriteNew(string path, byte[] bytes)
        {
            using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            file.Write(bytes, 0, bytes.Length);
            file.Flush(true);
        }
    }
}
#endif
