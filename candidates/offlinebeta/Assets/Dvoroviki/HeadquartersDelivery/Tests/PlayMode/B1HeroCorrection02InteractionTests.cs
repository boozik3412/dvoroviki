#nullable enable
#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Dvoroviki.Headquarters;
using Dvoroviki.Headquarters.Client;
using Dvoroviki.ImpulseRuntime;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Dvoroviki.HeadquartersDelivery.Tests.PlayMode
{
    public sealed class B1HeroCorrection02InteractionTests
    {
        private const string ScenePath =
            "Assets/Dvoroviki/HeadquartersDelivery/Scenes/B1Hero.unity";

        [UnityTest]
        public IEnumerator PlayerRetryAfterRenderFaultAndTwoLaneS26Navigation()
        {
            string output = RequiredOutput();
            Assert.IsFalse(Directory.Exists(output));
            Directory.CreateDirectory(output);
            Scene scene = LoadScene(ScenePath);
            for (int index = 0; index < 90 && (!scene.IsValid() || !scene.isLoaded); index++)
                yield return null;
            Assert.IsTrue(scene.IsValid() && scene.isLoaded);
            AsyncOperation? unload = null;
            try
            {
                GameObject root = scene.GetRootGameObjects().Single(x => x.name == "B1HeroRoot");
                HeadquartersB0View view = root.GetComponent<HeadquartersB0View>();
                ImpulseNeutralPreviewBridge bridge = root.GetComponentInChildren<
                    ImpulseNeutralPreviewBridge>(true);
                Button retry = Button(root, "HeadquartersB0Canvas/Retry");
                Button care = Button(root, "HeadquartersB0Canvas/CareLauncher");
                SimulatePortrait(view, HeadquartersV2Profile.GalaxyS26Ultra, 1.5f);
                Button reveal = Button(root, "HeadquartersB0Canvas/Reveal");
                if (reveal.gameObject.activeSelf) reveal.onClick.Invoke();
                yield return null;
                Assert.AreEqual(SyntheticProfileSlot.A, view.CurrentProfileSlot);
                string originalCaption = root.transform.Find("HeadquartersB0Canvas/HeroCaption")!
                    .GetComponent<Text>().text;
                bool originalCare = care.interactable;
                bridge.HideAndRelease();
                int readyEvents = 0;
                bridge.ReadyChanged += () => readyEvents++;
                bridge.InjectRenderFailureOnceForTests();
                Assert.IsFalse(bridge.Show(true));
                for (int index = 0; index < 60 && !bridge.RequiresExplicitRetry; index++)
                    yield return null;
                Assert.IsTrue(bridge.RequiresExplicitRetry);
                Assert.AreEqual("preview_render_exception", bridge.FailureCode);
                Assert.AreEqual(1, readyEvents);
                Assert.IsFalse(bridge.IsReady || bridge.HasOwnedRig ||
                    bridge.HasOwnedCamera || bridge.HasOwnedTarget);
                Assert.IsTrue(retry.gameObject.activeInHierarchy);
                Assert.IsTrue(retry.interactable);
                Assert.IsTrue(root.transform.Find("HeadquartersB0Canvas/TemporaryImpulse")!
                    .gameObject.activeSelf);
                Assert.AreEqual(SyntheticProfileSlot.A, view.CurrentProfileSlot);
                Assert.AreEqual(originalCaption, root.transform.Find(
                    "HeadquartersB0Canvas/HeroCaption")!.GetComponent<Text>().text);
                Assert.AreEqual(originalCare, care.interactable);

                retry.onClick.Invoke(); // Actual player-facing listener; no direct bridge retry.
                Assert.IsFalse(bridge.RequiresExplicitRetry);
                Assert.IsFalse(retry.gameObject.activeInHierarchy);
                Assert.IsTrue(bridge.HasOwnedRig && bridge.HasOwnedCamera && bridge.HasOwnedTarget);
                RenderTexture pending = OwnedTarget(bridge);
                retry.onClick.Invoke(); // A queued second click must be inert.
                Assert.AreSame(pending, OwnedTarget(bridge));
                Assert.AreEqual(1, readyEvents);
                for (int index = 0; index < 60 && !bridge.IsReady; index++) yield return null;
                Assert.IsTrue(bridge.IsReady, bridge.FailureCode);
                Assert.AreEqual(2, readyEvents);
                Assert.IsFalse(retry.gameObject.activeInHierarchy);
                Assert.IsFalse(root.transform.Find("HeadquartersB0Canvas/TemporaryImpulse")!
                    .gameObject.activeSelf);
                Assert.AreEqual(SyntheticProfileSlot.A, view.CurrentProfileSlot);
                Assert.AreEqual(originalCare, care.interactable);
                Assert.AreSame(pending, OwnedTarget(bridge));
                retry.onClick.Invoke();
                Assert.AreSame(pending, OwnedTarget(bridge));
                Assert.AreEqual(2, readyEvents);

                AssertNavigation(root, view, HeadquartersV2Profile.GalaxyS26Ultra, 1.5f,
                    twoLanes: true);
                HeadquartersV2Layout s26 = HeadquartersV2Layout.For(
                    HeadquartersV2Profile.GalaxyS26Ultra);
                CaptureCanvas(root, s26.Width, s26.Height,
                    Path.Combine(output, "actual-g3-s26-150-two-lanes.png"));
                SimulatePortrait(view, HeadquartersV2Profile.GalaxyA17, 1.5f);
                AssertNavigation(root, view, HeadquartersV2Profile.GalaxyA17, 1.5f,
                    twoLanes: true);
                SimulatePortrait(view, HeadquartersV2Profile.GalaxyS26Ultra, 1f);
                AssertNavigation(root, view, HeadquartersV2Profile.GalaxyS26Ultra, 1f,
                    twoLanes: false);
                WriteNew(Path.Combine(output, "retry-navigation.json"),
                    "{\"state\":\"PLAYER_BUTTON_RETRY_AND_TWO_LANE_S26_PASS\"," +
                    "\"failure_code\":\"preview_render_exception\"," +
                    "\"ready_events_after_one_click\":2," +
                    "\"queued_second_click_inert\":true," +
                    "\"care_and_profile_unchanged\":true," +
                    "\"s26_150_two_lanes\":true," +
                    "\"a17_150_two_lanes\":true," +
                    "\"s26_100_one_lane\":true," +
                    "\"hit_rects_unchanged\":true}");
            }
            finally
            {
                if (scene.IsValid() && scene.isLoaded)
                    unload = SceneManager.UnloadSceneAsync(scene);
            }
            if (unload != null) yield return unload;
        }

        private static void AssertNavigation(GameObject root, HeadquartersB0View view,
            HeadquartersV2Profile profile, float scale, bool twoLanes)
        {
            Assert.IsTrue(view.LayoutFits);
            Assert.IsTrue(view.NavigationLabelsReadable());
            HeadquartersG3Layout layout = HeadquartersG3Layout.For(profile, scale);
            string[] words = { "Дом", "Приключения", "Игры", "Друзья" };
            var vertical = new float[4];
            for (int index = 0; index < 4; index++)
            {
                Button button = Button(root, "HeadquartersB0Canvas/Nav" + index);
                RectTransform rect = button.GetComponent<RectTransform>();
                Rect expected = layout.NavigationButton(index);
                Assert.AreEqual(expected.x, rect.anchoredPosition.x, .02f);
                Assert.AreEqual(expected.width, rect.sizeDelta.x, .02f);
                Assert.AreEqual(expected.height, rect.sizeDelta.y, .02f);
                Assert.IsFalse(button.interactable);
                Text label = button.GetComponentInChildren<Text>(true);
                Assert.AreEqual(words[index], label.text);
                Assert.AreEqual(Mathf.RoundToInt(18f * scale), label.fontSize);
                vertical[index] = label.rectTransform.position.y;
            }
            if (twoLanes)
            {
                Assert.Greater(Mathf.Abs(vertical[1] - vertical[0]), 8f);
                Assert.AreEqual(vertical[0], vertical[2], 2f);
                Assert.AreEqual(vertical[0], vertical[3], 2f);
            }
            else for (int index = 1; index < 4; index++)
                Assert.AreEqual(vertical[0], vertical[index], 2f);
        }

        private static RenderTexture OwnedTarget(ImpulseNeutralPreviewBridge bridge)
        {
            FieldInfo field = typeof(ImpulseNeutralPreviewBridge).GetField("target",
                BindingFlags.Instance | BindingFlags.NonPublic) ??
                throw new InvalidOperationException("Owned target field missing.");
            return field.GetValue(bridge) as RenderTexture ??
                throw new InvalidOperationException("Owned target not retained.");
        }

        private static Button Button(GameObject root, string path) =>
            root.transform.Find(path)?.GetComponent<Button>() ??
            throw new InvalidDataException("B1 button missing: " + path);

        private static void SimulatePortrait(HeadquartersB0View view,
            HeadquartersV2Profile profile, float scale)
        {
            HeadquartersV2Layout layout = HeadquartersV2Layout.For(profile);
            view.ConfigureLayoutSimulation(profile, new Rect(0, layout.SafeTop,
                layout.Width, layout.Height - layout.SafeTop - layout.SafeBottom), scale);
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

        private static void CaptureCanvas(GameObject root, int width, int height, string path)
        {
            Canvas canvas = root.transform.Find("HeadquartersB0Canvas")!.GetComponent<Canvas>();
            var cameraObject = new GameObject("B1Correction02UiCamera", typeof(Camera));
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

        private static string RequiredOutput()
        {
            string? value = Environment.GetEnvironmentVariable("DV_B1_HERO_CORRECTION02_PLAY_ROOT");
            string? attempt = Environment.GetEnvironmentVariable("DV_B1_HERO_CORRECTION02_ATTEMPT");
            if (attempt != "01" && attempt != "02" && attempt != "03")
                throw new IOException("Exact correction02 Play attempt (01..03) required.");
            string project = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            string expected = Path.Combine(project, "builds", "DV-B1-HERO001", "correction02",
                "play-attempt" + attempt);
            if (string.IsNullOrWhiteSpace(value) || !Path.IsPathFullyQualified(value) ||
                !string.Equals(Path.GetFullPath(value), expected, StringComparison.OrdinalIgnoreCase))
                throw new IOException("Exact fresh correction02 Play output required.");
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
    }
}
#endif
