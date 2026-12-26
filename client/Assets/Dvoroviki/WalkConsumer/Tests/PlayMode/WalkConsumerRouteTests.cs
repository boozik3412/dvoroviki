#nullable enable
#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using Dvoroviki.Activity.Client;
using Dvoroviki.ActivityDelivery.Client;
using Dvoroviki.Headquarters.Client;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Dvoroviki.WalkConsumer.Client.Tests.PlayMode
{
    public sealed class WalkConsumerRouteTests
    {
        private const string ScenePath =
            "Assets/Dvoroviki/WalkConsumer/Scenes/WalkConsumerDemo.unity";
        private const string RootName = "HeadquartersB0SyntheticRoot";
        private static Scene loadedDemoScene;
        private static GameObject? loadedOwnedRoot;

        [UnityTest]
        public IEnumerator UnboundHqDefaultBehaviorAndRouteCareProfileRegression()
        {
            Guid nonce = Guid.NewGuid();
            GameObject? root = null;
            try
            {
                TextAsset baseline = AssetDatabase.LoadAssetAtPath<TextAsset>(
                    HeadquartersB0Composition.BaselineAssetPath);
                Sprite art = AssetDatabase.LoadAssetAtPath<Sprite>(
                    "Assets/Dvoroviki/Headquarters/Art/ModernCourtyardV4.png");
                Assert.IsNotNull(baseline); Assert.IsNotNull(art);
                root = new GameObject("UnboundWalkRegression");
                root.SetActive(false);
                HeadquartersB0View view = root.AddComponent<HeadquartersB0View>();
                HeadquartersB0Composition composer = root.AddComponent<HeadquartersB0Composition>();
                composer.BindReferences(view, baseline, art);
                composer.SetOwnedPlayModeFixture(nonce);
                ApplyPortraitLayout(view, 1f);
                root.SetActive(true);
                yield return null;
                Assert.IsTrue(view.IsComposed);
                Assert.IsTrue(view.LayoutFits);
                Button walk = Button(root, "HeadquartersB0Canvas/Route0");
                Assert.IsFalse(walk.interactable, "Unbound G3 must keep its old disabled walk route.");
                Assert.That(walk.GetComponent<HeadquartersAccessibleName>().Name,
                    Does.Contain("пока недоступно"));
                RevealIfOffered(root);
                Assert.IsTrue(Button(root, "HeadquartersB0Canvas/CareLauncher").interactable);
                view.OpenCare();
                Assert.AreEqual(HeadquartersG3Panel.Care, view.OpenPanel);
                Assert.IsTrue(Button(root, "HeadquartersB0Canvas/Care0").interactable);
                Button(root, "HeadquartersB0Canvas/Care0").onClick.Invoke();
                Assert.AreEqual(HeadquartersG3Panel.Closed, view.OpenPanel);
                Assert.IsTrue(Button(root, "HeadquartersB0Canvas/ProfileCard").interactable);
                Button(root, "HeadquartersB0Canvas/ProfileCard").onClick.Invoke();
                Assert.AreEqual(SyntheticProfileSlot.B, view.CurrentProfileSlot);
                Assert.IsFalse(walk.interactable);
            }
            finally
            {
                if (root != null) UnityEngine.Object.Destroy(root);
                CleanupHq(nonce);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator VisibleG3WalkExplicitStartBaselineReadingOfflineFinishReopenReceiptFlow()
        {
            Guid nonce = Guid.NewGuid();
            try
            {
                yield return LoadDemo(nonce, false);
                GameObject root = ActiveRoot();
                WalkConsumerDemoRoot demo = root.GetComponent<WalkConsumerDemoRoot>();
                HeadquartersB0View view = root.GetComponent<HeadquartersB0View>();
                RevealIfOffered(root);
                Assert.IsTrue(view.LayoutFits);
                Button walk = Button(root, "HeadquartersB0Canvas/Route0");
                Assert.IsTrue(walk.interactable);
                walk.onClick.Invoke();
                Assert.IsTrue(demo.PanelOpen);
                Assert.That(demo.VisibleStatus, Does.Contain("INTERNAL / SYNTHETIC"));
                Assert.AreEqual(0, demo.Transport.StartCalls,
                    "Opening the route must not create a lease.");
                Assert.AreEqual(0, demo.Source.PermissionRequests);
                Assert.AreEqual(0, demo.Source.Starts);
                var start = demo.BeginForFixtureAsync();
                while (!start.IsCompleted) yield return null;
                Assert.AreEqual(ActivityDeliveryPhase.Capturing, start.GetAwaiter().GetResult().Phase);
                Assert.AreEqual(1, demo.Transport.StartCalls);
                demo.Source.EnqueueMeasuredWalk();
                Assert.AreEqual(CaptureCode.BaselineStored, demo.Controller.ReadSensor().Code);
                Assert.AreEqual(CaptureCode.ReadingStored, demo.Controller.ReadSensor().Code);
                demo.Refresh();
                Assert.That(demo.VisibleStatus, Does.Contain("измерение"));
                demo.SetOnlineForFixture(false);
                Assert.AreEqual(ActivityDeliveryPhase.PendingSend, demo.FinishForFixture().Phase);
                Assert.That(demo.VisibleStatus, Does.Contain("Сохранено, ждём связь"));
                Guid eventId = demo.Controller.Snapshot().EventId;
                string saved = new ActivityDeliveryJournalStore(Path.Combine(demo.OwnedRoot,
                    ActivityDeliveryJournalStore.DirectoryName)).Load().request_base64;
                Assert.That(saved, Is.Not.Empty);
                Assert.AreEqual(0, demo.Transport.FinishBodies.Count);
                yield return LoadDemo(nonce, true);
                root = ActiveRoot(); demo = root.GetComponent<WalkConsumerDemoRoot>();
                Assert.AreEqual(ActivityDeliveryPhase.PendingSend, demo.Controller.Snapshot().Phase);
                Assert.AreEqual(eventId, demo.Controller.Snapshot().EventId);
                demo.SetOnlineForFixture(true);
                var uncertain = demo.SyncForFixtureAsync();
                while (!uncertain.IsCompleted) yield return null;
                Assert.AreEqual(ActivityDeliveryPhase.PendingSend,
                    uncertain.GetAwaiter().GetResult().Phase);
                var retry = demo.SyncForFixtureAsync();
                while (!retry.IsCompleted) yield return null;
                WalkConsumerState received = retry.GetAwaiter().GetResult();
                Assert.AreEqual(ActivityDeliveryPhase.Acknowledged, received.Phase);
                Assert.AreEqual("pending_review", received.Receipt!.Status);
                Assert.AreEqual(0, received.Receipt.XpDelta);
                Assert.IsTrue(demo.Transport.SameFinishRequestBytes);
                Assert.AreEqual(saved, new ActivityDeliveryJournalStore(Path.Combine(demo.OwnedRoot,
                    ActivityDeliveryJournalStore.DirectoryName)).Load().request_base64);
                demo.Refresh();
                Assert.That(demo.VisibleStatus, Does.Contain("+0 XP"));
            }
            finally { CleanupWalkAndHq(nonce); }
        }

        [UnityTest]
        public IEnumerator BusyUnknownPendingProfileGuardAndAckIsolation()
        {
            Guid nonce = Guid.NewGuid();
            Guid unknownNonce = Guid.NewGuid();
            try
            {
                yield return LoadDemo(nonce, false);
                GameObject root = ActiveRoot();
                WalkConsumerDemoRoot demo = root.GetComponent<WalkConsumerDemoRoot>();
                RevealIfOffered(root);
                Button(root, "HeadquartersB0Canvas/Route0").onClick.Invoke();
                demo.Transport.HoldStart = true;
                var pendingStart = demo.BeginForFixtureAsync();
                Assert.IsTrue(demo.Controller.IsBusy);
                Assert.ThrowsAsync<InvalidOperationException>(async () =>
                    { await demo.BeginForFixtureAsync(); });
                Assert.AreEqual(1, demo.Transport.StartCalls);
                demo.Transport.ReleaseStart(ActivityDeliveryFixtures.ProfileA);
                while (!pendingStart.IsCompleted) yield return null;
                Assert.AreEqual(ActivityDeliveryPhase.Capturing,
                    pendingStart.GetAwaiter().GetResult().Phase);
                demo.Close();
                Assert.IsFalse(Button(root, "HeadquartersB0Canvas/Profile1").interactable);
                Assert.IsFalse(Button(root, "HeadquartersB0Canvas/ProfileCard").interactable);
                demo.FinishForFixture();
                Assert.IsFalse(Button(root, "HeadquartersB0Canvas/Profile1").interactable);
                demo.SetOnlineForFixture(true);
                var firstSync = demo.SyncForFixtureAsync();
                while (!firstSync.IsCompleted) yield return null;
                Assert.AreEqual(ActivityDeliveryPhase.PendingSend,
                    firstSync.GetAwaiter().GetResult().Phase);
                var secondSync = demo.SyncForFixtureAsync();
                while (!secondSync.IsCompleted) yield return null;
                Assert.AreEqual(ActivityDeliveryPhase.Acknowledged,
                    secondSync.GetAwaiter().GetResult().Phase);
                Assert.IsTrue(Button(root, "HeadquartersB0Canvas/ProfileCard").interactable);
                Button(root, "HeadquartersB0Canvas/ProfileCard").onClick.Invoke();
                Assert.AreEqual(SyntheticProfileSlot.B, demo.Controller.Slot);
                Assert.IsNull(demo.Controller.Snapshot().Receipt);
                Assert.IsFalse(demo.Controller.Snapshot().CanStart);
                Button(root, "HeadquartersB0Canvas/ProfileCard").onClick.Invoke();
                Assert.AreEqual("pending_review", demo.Controller.Snapshot().Receipt!.Status);
                yield return LoadDemo(unknownNonce, false);
                root = ActiveRoot(); demo = root.GetComponent<WalkConsumerDemoRoot>();
                RevealIfOffered(root);
                demo.Transport.UnknownStart = true;
                var unknown = demo.BeginForFixtureAsync();
                while (!unknown.IsCompleted) yield return null;
                Assert.AreEqual(ActivityDeliveryPhase.StartUnknown,
                    unknown.GetAwaiter().GetResult().Phase);
                Assert.AreEqual(0, demo.Source.Starts);
                yield return LoadDemo(unknownNonce, true);
                demo = ActiveRoot().GetComponent<WalkConsumerDemoRoot>();
                Assert.AreEqual(ActivityDeliveryPhase.StartUnknown, demo.Controller.Snapshot().Phase);
                Assert.IsFalse(demo.Controller.Snapshot().CanStart);
                Assert.ThrowsAsync<InvalidOperationException>(async () =>
                    { await demo.BeginForFixtureAsync(); });
                Assert.AreEqual(0, demo.Transport.StartCalls);
            }
            finally
            {
                CleanupWalkAndHq(nonce);
                CleanupWalkAndHq(unknownNonce);
            }
        }

        [UnityTest]
        public IEnumerator TechnicalStatus100And150TextAndSafeAreaCaptures()
        {
            Assert.AreNotEqual(GraphicsDeviceType.Null, SystemInfo.graphicsDeviceType,
                "Actual framebuffer evidence requires graphics.");
            string captures = FreshCaptureRoot();
            Directory.CreateDirectory(captures);
            Guid nonce = Guid.NewGuid();
            try
            {
                using (OwnedGameViewSize size = OwnedGameViewSize.Select(412, 893))
                {
                    for (int frame = 0; frame < 120 &&
                         (Screen.width != 412 || Screen.height != 893); frame++) yield return null;
                    Assert.AreEqual(412, Screen.width); Assert.AreEqual(893, Screen.height);
                    yield return LoadDemo(nonce, false);
                    GameObject root = ActiveRoot();
                    WalkConsumerDemoRoot demo = root.GetComponent<WalkConsumerDemoRoot>();
                    RevealIfOffered(root);
                    Button(root, "HeadquartersB0Canvas/Route0").onClick.Invoke();
                    Assert.IsTrue(demo.PanelOpen);
                    Assert.That(demo.VisibleStatus, Does.Contain("INTERNAL / SYNTHETIC"));
                    CheckSafePanel(root);
                    yield return null;
                    Capture(root, captures, "normal100_walk.png");
                    var start = demo.BeginForFixtureAsync();
                    while (!start.IsCompleted) yield return null;
                    Assert.AreEqual(ActivityDeliveryPhase.Capturing,
                        start.GetAwaiter().GetResult().Phase);
                    demo.Source.EnqueueMeasuredWalk();
                    demo.Controller.ReadSensor(); demo.Controller.ReadSensor();
                    demo.SetOnlineForFixture(false);
                    Assert.AreEqual(ActivityDeliveryPhase.PendingSend,
                        demo.FinishForFixture().Phase);
                    Assert.That(demo.VisibleStatus, Does.Contain("Сохранено, ждём связь"));
                    yield return null;
                    Capture(root, captures, "normal100_saved_pending.png");
                    demo.SetOnlineForFixture(true);
                    var first = demo.SyncForFixtureAsync();
                    while (!first.IsCompleted) yield return null;
                    Assert.AreEqual(ActivityDeliveryPhase.PendingSend,
                        first.GetAwaiter().GetResult().Phase);
                    var second = demo.SyncForFixtureAsync();
                    while (!second.IsCompleted) yield return null;
                    Assert.AreEqual(ActivityDeliveryPhase.Acknowledged,
                        second.GetAwaiter().GetResult().Phase);
                    demo.SetTextScaleForFixture(1.5f);
                    Assert.That(demo.VisibleStatus, Does.Contain("+0 XP · +0 Искр"));
                    CheckSafePanel(root);
                    yield return null;
                    Capture(root, captures, "large150_receipt.png");
                    Assert.AreEqual(3, Directory.GetFiles(captures, "*.png").Length);
                }
            }
            finally { CleanupWalkAndHq(nonce); }
        }

        [UnityTest]
        public IEnumerator Fix01PermissionAndSensorReprobeUsesVisibleButtonWithoutLease()
        {
            Guid permissionNonce = Guid.NewGuid();
            Guid sensorNonce = Guid.NewGuid();
            try
            {
                yield return LoadDemo(permissionNonce, false);
                GameObject root = ActiveRoot();
                WalkConsumerDemoRoot demo = OpenFix01WalkPanel(root);
                demo.Source.Availability = CounterAvailability.PermissionRequired;
                Assert.AreEqual(CounterAvailability.PermissionRequired, demo.Controller.ProbeCapability());
                demo.Refresh();
                Button probe = Fix01Action(root, 0);
                Assert.IsTrue(probe.interactable);
                Assert.IsFalse(Fix01Action(root, 1).interactable);
                Assert.AreEqual(0, demo.Source.PermissionRequests);
                probe.onClick.Invoke();
                Assert.AreEqual(1, demo.Source.PermissionRequests);
                Assert.That(demo.VisibleStatus, Does.Contain("Разрешение запрошено"));
                Assert.IsTrue(probe.interactable);
                probe.onClick.Invoke(); // Still waiting: re-probe, never a second permission request.
                Assert.AreEqual(1, demo.Source.PermissionRequests);
                demo.Source.ApprovePermission(); // Synthetic asynchronous permission callback.
                probe.onClick.Invoke();
                Assert.AreEqual(CounterAvailability.Ready, demo.Controller.Snapshot().Capability);
                Assert.AreEqual(1, demo.Source.PermissionRequests);
                Assert.IsTrue(Fix01Action(root, 1).interactable);
                Assert.That(demo.VisibleStatus, Does.Contain("можно начать"));
                Assert.AreEqual(0, demo.Transport.StartCalls);
                Assert.AreEqual(0, demo.Source.Starts);

                yield return LoadDemo(sensorNonce, false);
                root = ActiveRoot();
                demo = OpenFix01WalkPanel(root);
                demo.Source.Availability = CounterAvailability.SensorUnavailable;
                Assert.AreEqual(CounterAvailability.SensorUnavailable, demo.Controller.ProbeCapability());
                demo.Refresh();
                probe = Fix01Action(root, 0);
                Assert.IsTrue(probe.interactable, "A recoverable sensor needs an explicit re-probe control.");
                Assert.IsFalse(Fix01Action(root, 1).interactable);
                Assert.That(demo.VisibleStatus, Does.Contain("SensorUnavailable"));
                demo.Source.Availability = CounterAvailability.Ready;
                probe.onClick.Invoke();
                Assert.AreEqual(CounterAvailability.Ready, demo.Controller.Snapshot().Capability);
                Assert.AreEqual(0, demo.Source.PermissionRequests);
                Assert.IsTrue(Fix01Action(root, 1).interactable);
                Assert.That(demo.VisibleStatus, Does.Contain("можно начать"));
                Assert.AreEqual(0, demo.Transport.StartCalls);
                Assert.AreEqual(0, demo.Source.Starts);
            }
            finally
            {
                CleanupWalkAndHq(permissionNonce);
                CleanupWalkAndHq(sensorNonce);
            }
        }

        [UnityTest]
        public IEnumerator Fix01ReadCorruptJournalImmediatelyFailsClosed()
        {
            Guid nonce = Guid.NewGuid();
            try
            {
                yield return LoadDemo(nonce, false);
                GameObject root = ActiveRoot();
                WalkConsumerDemoRoot demo = OpenFix01WalkPanel(root);
                var begin = demo.BeginForFixtureAsync();
                while (!begin.IsCompleted) yield return null;
                Assert.AreEqual(ActivityDeliveryPhase.Capturing, begin.GetAwaiter().GetResult().Phase);
                demo.Source.EnqueueMeasuredWalk();
                Assert.IsTrue(Fix01Action(root, 2).interactable);
                Fix01Action(root, 2).onClick.Invoke(); // Successful button callback before corruption.
                Assert.AreEqual(CaptureCode.BaselineStored, demo.Controller.Snapshot().Capture!.Code);
                Assert.That(demo.VisibleStatus, Does.Contain("измерение"));
                Fix01AssertCorruptActionFailsClosed(root, demo, nonce, 2);
            }
            finally { CleanupWalkAndHq(nonce); }
        }

        [UnityTest]
        public IEnumerator Fix01FinishCorruptJournalImmediatelyFailsClosed()
        {
            Guid successNonce = Guid.NewGuid();
            Guid refusedNonce = Guid.NewGuid();
            try
            {
                yield return LoadDemo(successNonce, false);
                GameObject root = ActiveRoot();
                WalkConsumerDemoRoot demo = OpenFix01WalkPanel(root);
                var begin = demo.BeginForFixtureAsync();
                while (!begin.IsCompleted) yield return null;
                Assert.AreEqual(ActivityDeliveryPhase.Capturing, begin.GetAwaiter().GetResult().Phase);
                Assert.IsTrue(Fix01Action(root, 3).interactable);
                Fix01Action(root, 3).onClick.Invoke(); // Successful finish button callback.
                Assert.AreEqual(ActivityDeliveryPhase.PendingSend, demo.Controller.Snapshot().Phase);
                Assert.That(demo.VisibleStatus, Does.Contain("Сохранено"));
                Assert.AreEqual(0, demo.Transport.FinishBodies.Count);

                yield return LoadDemo(refusedNonce, false);
                root = ActiveRoot();
                demo = OpenFix01WalkPanel(root);
                begin = demo.BeginForFixtureAsync();
                while (!begin.IsCompleted) yield return null;
                Assert.AreEqual(ActivityDeliveryPhase.Capturing, begin.GetAwaiter().GetResult().Phase);
                Fix01AssertCorruptActionFailsClosed(root, demo, refusedNonce, 3);
            }
            finally
            {
                CleanupWalkAndHq(successNonce);
                CleanupWalkAndHq(refusedNonce);
            }
        }

        private static IEnumerator LoadDemo(Guid nonce, bool reopen)
        {
            Scene scene = EditorSceneManager.LoadSceneInPlayMode(ScenePath,
                new LoadSceneParameters(LoadSceneMode.Single));
            // The returned handle names the scene being loaded; a path lookup can still
            // resolve the prior scene until Single-mode replacement finishes.
            for (int frame = 0; frame < 120; frame++)
            {
                yield return null;
                if (scene.IsValid() && scene.isLoaded) break;
            }
            Assert.IsTrue(scene.IsValid() && scene.isLoaded);
            GameObject[] roots = scene.GetRootGameObjects();
            Assert.AreEqual(1, roots.Length);
            GameObject root = roots[0];
            Assert.IsFalse(root.activeInHierarchy, "The new scene must be inactive before owned binding.");
            Assert.AreEqual(RootName, root.name);
            HeadquartersB0Composition composition = root.GetComponent<HeadquartersB0Composition>();
            HeadquartersB0View view = root.GetComponent<HeadquartersB0View>();
            WalkConsumerDemoRoot walk = root.GetComponent<WalkConsumerDemoRoot>();
            Assert.IsNotNull(composition); Assert.IsNotNull(view); Assert.IsNotNull(walk);
            LogRootInventory("before_activation", scene, root);
            composition.SetOwnedPlayModeFixture(nonce);
            walk.SetOwnedFixture(nonce, reopen);
            ApplyPortraitLayout(view, 1f);
            loadedDemoScene = scene;
            loadedOwnedRoot = root;
            root.SetActive(true);
            yield return null;
            Assert.IsTrue(scene.IsValid() && scene.isLoaded,
                "The specifically loaded demo scene must survive the next frame.");
            if (root == null) throw new InvalidOperationException("The owned root was destroyed after binding.");
            LogRootInventory("after_activation_frame", scene, root);
            WalkConsumerDemoRoot demo = root.GetComponent<WalkConsumerDemoRoot>();
            Assert.IsTrue(demo.IsReady, "The accepted G3 and new consumer must both compose.");
            Assert.IsTrue(root.GetComponent<HeadquartersB0View>().IsComposed);
        }

        private static GameObject ActiveRoot()
        {
            Scene scene = loadedDemoScene;
            GameObject? owned = loadedOwnedRoot;
            if (!scene.IsValid() || !scene.isLoaded || owned == null)
                throw new InvalidOperationException("The specifically loaded walk root is unavailable.");
            if (owned.scene.handle != scene.handle || owned.name != RootName ||
                !owned.activeInHierarchy || owned.GetComponent<HeadquartersB0Composition>() == null ||
                owned.GetComponent<HeadquartersB0View>() == null ||
                owned.GetComponent<WalkConsumerDemoRoot>() == null)
                throw new InvalidOperationException("The retained walk root lost its owned identity.");
            int matching = 0;
            foreach (GameObject candidate in scene.GetRootGameObjects())
                if (candidate.name == RootName)
                {
                    matching++;
                    if (candidate != owned)
                        throw new InvalidOperationException("A foreign walk root uses the owned name.");
                }
            if (matching != 1) throw new InvalidOperationException("Expected one uniquely named walk root.");
            LogRootInventory("active_lookup", scene, owned);
            return owned;
        }

        private static void LogRootInventory(string stage, Scene scene, GameObject owned)
        {
            foreach (GameObject candidate in scene.GetRootGameObjects())
            {
                Component[] components = candidate.GetComponents<Component>();
                var types = new string[components.Length];
                for (int i = 0; i < components.Length; i++)
                    types[i] = components[i] == null ? "MissingComponent" :
                        components[i].GetType().Name;
                Debug.Log("DV_WALK_ROOT stage=" + stage + " scene_handle=" + scene.handle +
                    " owned_id=" + owned.GetInstanceID() + " name=" + candidate.name +
                    " id=" + candidate.GetInstanceID() + " active=" + candidate.activeInHierarchy +
                    " components=" + string.Join(",", types));
            }
        }

        private static void ApplyPortraitLayout(HeadquartersB0View view, float scale)
        {
            var layout = HeadquartersV2Layout.For(HeadquartersV2Profile.GalaxyS26Ultra);
            view.ConfigureLayoutSimulation(HeadquartersV2Profile.GalaxyS26Ultra,
                new Rect(0, layout.SafeTop, layout.Width,
                    layout.Height - layout.SafeTop - layout.SafeBottom), scale);
        }

        private static Button Button(GameObject root, string path)
        {
            Transform found = root.transform.Find(path);
            Assert.IsNotNull(found, path);
            Button button = found.GetComponent<Button>();
            Assert.IsNotNull(button, path);
            return button;
        }

        private static void RevealIfOffered(GameObject root)
        {
            Button reveal = Button(root, "HeadquartersB0Canvas/Reveal");
            if (reveal.gameObject.activeSelf)
            {
                Assert.IsTrue(reveal.interactable);
                reveal.onClick.Invoke();
            }
        }

        private static void CheckSafePanel(GameObject root)
        {
            RectTransform panel = root.transform.Find("WalkTechnicalCanvas/Panel")
                .GetComponent<RectTransform>();
            Rect safe = Screen.safeArea;
            Assert.That(panel.anchorMin.x, Is.EqualTo(safe.xMin / Screen.width).Within(.001f));
            Assert.That(panel.anchorMin.y, Is.EqualTo(safe.yMin / Screen.height).Within(.001f));
            Assert.That(panel.anchorMax.x, Is.EqualTo(safe.xMax / Screen.width).Within(.001f));
            Assert.That(panel.anchorMax.y, Is.EqualTo(safe.yMax / Screen.height).Within(.001f));
            for (int i = 0; i < 6; i++)
            {
                RectTransform action = root.transform.Find("WalkTechnicalCanvas/Panel/Action" + i)
                    .GetComponent<RectTransform>();
                Assert.GreaterOrEqual(action.anchorMin.x, 0f);
                Assert.LessOrEqual(action.anchorMax.x, 1f);
                Assert.GreaterOrEqual(action.anchorMin.y, 0f);
                Assert.LessOrEqual(action.anchorMax.y, 1f);
            }
        }

        private static string FreshCaptureRoot()
        {
            string? requested = Environment.GetEnvironmentVariable("DV_WALK_CONSUMER001_CAPTURE_ROOT");
            if (string.IsNullOrWhiteSpace(requested) || !Path.IsPathFullyQualified(requested))
                throw new InvalidOperationException("Exact owned walk capture root is required.");
            string repository = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            string captureParent = Path.GetFullPath(Path.Combine(repository, "builds",
                "DV-M2-WALK-CONSUMER001", "run03", "capture"));
            string first = Path.GetFullPath(Path.Combine(captureParent, "attempt01"));
            string corrective = Path.GetFullPath(Path.Combine(captureParent, "attempt02"));
            string root = Path.GetFullPath(requested);
            if (!string.Equals(root, first, StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(root, corrective, StringComparison.OrdinalIgnoreCase) ||
                Directory.Exists(root) || File.Exists(root))
                throw new IOException("Only the fresh authorized walk capture root is allowed.");
            DirectoryInfo? cursor = new DirectoryInfo(Path.GetDirectoryName(root)!);
            while (cursor != null)
            {
                if (cursor.Exists && (cursor.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Capture path crosses a reparse point.");
                cursor = cursor.Parent;
            }
            return root;
        }

        private static void Capture(GameObject root, string directory, string name)
        {
            if (name != "normal100_walk.png" && name != "normal100_saved_pending.png" &&
                name != "large150_receipt.png") throw new ArgumentException("Unknown walk capture name.");
            string path = Path.Combine(directory, name);
            if (File.Exists(path) || Directory.Exists(path))
                throw new IOException("Fresh walk capture file required.");
            LogRootInventory("capture_" + name, loadedDemoScene, root);
            Canvas[] all = root.GetComponentsInChildren<Canvas>(true);
            var cameraObject = new GameObject("WalkConsumerOwnedCaptureCamera", typeof(Camera));
            Camera camera = cameraObject.GetComponent<Camera>();
            var target = new RenderTexture(412, 893, 24, RenderTextureFormat.ARGB32);
            Texture2D? image = null, decoded = null;
            RenderTexture previousTarget = RenderTexture.active;
            var active = new List<Canvas>();
            var modes = new List<RenderMode>();
            var cameras = new List<Camera>();
            var distances = new List<float>();
            try
            {
                camera.enabled = false; camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.black; camera.orthographic = true;
                camera.transform.position = new Vector3(0f, 0f, -10f);
                camera.targetTexture = target; target.Create();
                Assert.IsTrue(target.IsCreated());
                bool hq = false, technical = false;
                foreach (Canvas canvas in all)
                {
                    if (!canvas.gameObject.activeInHierarchy) continue;
                    active.Add(canvas); modes.Add(canvas.renderMode);
                    cameras.Add(canvas.worldCamera); distances.Add(canvas.planeDistance);
                    if (canvas.name == "HeadquartersB0Canvas") hq = true;
                    if (canvas.name == "WalkTechnicalCanvas") technical = true;
                    canvas.renderMode = RenderMode.ScreenSpaceCamera;
                    canvas.worldCamera = camera; canvas.planeDistance = 1f;
                }
                Assert.IsTrue(hq && technical, "Both owned HQ and walk canvases must be active.");
                Canvas.ForceUpdateCanvases(); camera.Render();
                RenderTexture.active = target;
                image = new Texture2D(412, 893, TextureFormat.RGB24, false);
                image.ReadPixels(new Rect(0, 0, 412, 893), 0, 0);
                image.Apply(false);
                byte[] png = ImageConversion.EncodeToPNG(image);
                Assert.Greater(png.Length, 500);
                using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                { stream.Write(png, 0, png.Length); stream.Flush(true); }
                decoded = new Texture2D(2, 2);
                Assert.IsTrue(ImageConversion.LoadImage(decoded, File.ReadAllBytes(path)));
                Assert.AreEqual(412, decoded.width); Assert.AreEqual(893, decoded.height);
                using var sha = SHA256.Create();
                Debug.Log("DV_WALK_CONSUMER001_CAPTURE kind=actual_unity_ui_offscreen_rt path=" +
                    path + " width=412 height=893 bytes=" + png.Length + " sha256=" +
                    BitConverter.ToString(sha.ComputeHash(png)).Replace("-", "").ToLowerInvariant());
            }
            finally
            {
                for (int i = 0; i < active.Count; i++)
                { active[i].renderMode = modes[i]; active[i].worldCamera = cameras[i];
                    active[i].planeDistance = distances[i]; }
                RenderTexture.active = previousTarget; camera.targetTexture = null; target.Release();
                UnityEngine.Object.Destroy(target); UnityEngine.Object.Destroy(cameraObject);
                if (image != null) UnityEngine.Object.Destroy(image);
                if (decoded != null) UnityEngine.Object.Destroy(decoded);
            }
        }

        private static WalkConsumerDemoRoot OpenFix01WalkPanel(GameObject root)
        {
            RevealIfOffered(root);
            Button route = Button(root, "HeadquartersB0Canvas/Route0");
            Assert.IsTrue(route.interactable);
            route.onClick.Invoke();
            WalkConsumerDemoRoot demo = root.GetComponent<WalkConsumerDemoRoot>();
            Assert.IsTrue(demo.PanelOpen);
            Assert.That(demo.VisibleStatus, Does.Contain("INTERNAL / SYNTHETIC"));
            Assert.AreEqual(0, demo.Source.PermissionRequests);
            Assert.AreEqual(0, demo.Transport.StartCalls);
            Assert.AreEqual(0, demo.Source.Starts);
            return demo;
        }

        private static Button Fix01Action(GameObject root, int index) =>
            Button(root, "WalkTechnicalCanvas/Panel/Action" + index);

        private static void Fix01AssertCorruptActionFailsClosed(GameObject root,
            WalkConsumerDemoRoot demo, Guid nonce, int action)
        {
            string headquarters = Fix01HeadquartersRoot(nonce);
            Dictionary<string, byte[]> hqBefore = Fix01Files(headquarters);
            string deliveryRoot = Path.Combine(demo.OwnedRoot,
                ActivityDeliveryJournalStore.DirectoryName);
            var store = new ActivityDeliveryJournalStore(deliveryRoot);
            string journal = store.JournalPath;
            Dictionary<string, byte[]> deliveryBefore = Fix01Files(deliveryRoot);
            Assert.IsTrue(deliveryBefore.ContainsKey(journal));
            if (!journal.StartsWith(demo.OwnedRoot + Path.DirectorySeparatorChar,
                    StringComparison.OrdinalIgnoreCase) ||
                (File.GetAttributes(journal) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Only the exact owned delivery journal may be corrupted.");
            File.WriteAllText(journal, "{\"corrupt\":true}");
            Assert.Throws<InvalidDataException>(() => store.Load(),
                "The exact primary journal must refuse load even with backup files present.");
            Dictionary<string, byte[]> corruptDelivery = Fix01Files(deliveryRoot);
            Assert.AreEqual(deliveryBefore.Count, corruptDelivery.Count);
            foreach (string path in deliveryBefore.Keys)
                if (path != journal)
                    CollectionAssert.AreEqual(deliveryBefore[path], corruptDelivery[path]);
            int startCalls = demo.Transport.StartCalls;
            int sensorStarts = demo.Source.Starts;
            int finishCalls = demo.Transport.FinishBodies.Count;
            Assert.IsTrue(Fix01Action(root, action).interactable);
            Fix01Action(root, action).onClick.Invoke(); // No explicit Refresh after the callback.
            Assert.That(demo.VisibleStatus, Does.Contain("Сохранение нельзя прочитать"));
            Assert.That(demo.VisibleStatus, Does.Contain("Награда не начислена"));
            for (int i = 0; i < 5; i++) Assert.IsFalse(Fix01Action(root, i).interactable);
            Assert.IsTrue(Fix01Action(root, 5).interactable);
            Assert.AreEqual(startCalls, demo.Transport.StartCalls);
            Assert.AreEqual(sensorStarts, demo.Source.Starts);
            Assert.AreEqual(finishCalls, demo.Transport.FinishBodies.Count);
            Fix01AssertFilesUnchanged(headquarters, hqBefore);
            Fix01AssertFilesUnchanged(deliveryRoot, corruptDelivery);
        }

        private static string Fix01HeadquartersRoot(Guid nonce)
        {
            Assert.IsTrue(HeadquartersB0Composition.TryResolveDemoRoot(
                Application.persistentDataPath, out string demoRoot));
            string parent = Path.GetFullPath(Path.Combine(demoRoot,
                HeadquartersB0Composition.FixtureDirectoryName));
            string child = Path.GetFullPath(Path.Combine(parent, nonce.ToString("N")));
            if (!child.StartsWith(parent + Path.DirectorySeparatorChar,
                    StringComparison.OrdinalIgnoreCase) || !Directory.Exists(child))
                throw new IOException("The owned HQ fixture directory is unavailable.");
            return child;
        }

        private static Dictionary<string, byte[]> Fix01Files(string directory)
        {
            var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            foreach (string path in Directory.GetFiles(directory, "*", SearchOption.AllDirectories))
                files.Add(path, File.ReadAllBytes(path));
            return files;
        }

        private static void Fix01AssertFilesUnchanged(string directory,
            Dictionary<string, byte[]> before)
        {
            string[] actual = Directory.GetFiles(directory, "*", SearchOption.AllDirectories);
            CollectionAssert.AreEquivalent(before.Keys, actual);
            foreach (string path in actual) CollectionAssert.AreEqual(before[path], File.ReadAllBytes(path));
        }

        private static void CleanupWalkAndHq(Guid nonce)
        {
            string walk = Path.GetFullPath(Path.Combine(Application.temporaryCachePath,
                "DV-WALK-CONSUMER001-" + nonce.ToString("N")));
            string temporary = Path.GetFullPath(Application.temporaryCachePath);
            Assert.IsTrue(walk.StartsWith(temporary + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase));
            CleanupExact(walk);
            CleanupHq(nonce);
        }

        private static void CleanupHq(Guid nonce)
        {
            Assert.IsTrue(HeadquartersB0Composition.TryResolveDemoRoot(
                Application.persistentDataPath, out string demoRoot));
            string parent = Path.GetFullPath(Path.Combine(demoRoot,
                HeadquartersB0Composition.FixtureDirectoryName));
            string owned = Path.GetFullPath(Path.Combine(parent, nonce.ToString("N")));
            Assert.IsTrue(owned.StartsWith(parent + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase));
            CleanupExact(owned);
        }

        private static void CleanupExact(string owned)
        {
            if (!Directory.Exists(owned)) return;
            string parent = Path.GetDirectoryName(owned)!;
            DirectoryInfo? cursor = new DirectoryInfo(owned);
            while (cursor != null)
            {
                if (cursor.Exists && (cursor.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Refusing cleanup through a reparse ancestor.");
                if (string.Equals(cursor.FullName, parent, StringComparison.OrdinalIgnoreCase)) break;
                cursor = cursor.Parent;
            }
            if (cursor == null || !Guid.TryParseExact(Path.GetFileName(owned), "N", out _) &&
                !Path.GetFileName(owned).StartsWith("DV-WALK-CONSUMER001-", StringComparison.Ordinal))
                throw new IOException("Only an owned fixture directory may be removed.");
            Directory.Delete(owned, true);
        }

        private sealed class OwnedGameViewSize : IDisposable
        {
            private readonly EditorWindow window;
            private readonly PropertyInfo selected;
            private readonly object group;
            private readonly MethodInfo getSize;
            private readonly MethodInfo removeSize;
            private readonly MethodInfo setMainSize;
            private readonly int originalIndex;
            private readonly int addedIndex;
            private readonly object? addedSize;
            private readonly Vector2 originalSize;

            private OwnedGameViewSize(EditorWindow window, PropertyInfo selected, object group,
                MethodInfo getSize, MethodInfo removeSize, MethodInfo setMainSize,
                int originalIndex, int addedIndex, object? addedSize, Vector2 originalSize)
            {
                this.window = window; this.selected = selected; this.group = group;
                this.getSize = getSize; this.removeSize = removeSize;
                this.setMainSize = setMainSize; this.originalIndex = originalIndex;
                this.addedIndex = addedIndex; this.addedSize = addedSize;
                this.originalSize = originalSize;
            }

            public static OwnedGameViewSize Select(int width, int height)
            {
                Assembly editor = typeof(EditorWindow).Assembly;
                Type viewType = editor.GetType("UnityEditor.GameView", true)!;
                Type sizesType = editor.GetType("UnityEditor.GameViewSizes", true)!;
                Type sizeType = editor.GetType("UnityEditor.GameViewSize", true)!;
                Type kindType = editor.GetType("UnityEditor.GameViewSizeType", true)!;
                BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic |
                    BindingFlags.Instance | BindingFlags.Static;
                EditorWindow window = EditorWindow.GetWindow(viewType);
                PropertyInfo selected = viewType.GetProperty("selectedSizeIndex", all)!;
                int original = (int)selected.GetValue(window)!;
                object groupKind = viewType.GetProperty("currentSizeGroupType", all)!
                    .GetGetMethod(true)!.Invoke(window, null)!;
                object sizes = sizesType.BaseType!.GetProperty("instance", all)!
                    .GetGetMethod(true)!.Invoke(null, null)!;
                object group = sizesType.GetMethod("GetGroup", all)!
                    .Invoke(sizes, new[] { groupKind })!;
                MethodInfo total = group.GetType().GetMethod("GetTotalCount", all)!;
                MethodInfo get = group.GetType().GetMethod("GetGameViewSize", all)!;
                MethodInfo remove = group.GetType().GetMethod("RemoveCustomSize", all)!;
                int index = -1;
                for (int candidate = 0; candidate < (int)total.Invoke(group, null)!; candidate++)
                {
                    object size = get.Invoke(group, new object[] { candidate })!;
                    if ((int)sizeType.GetProperty("width", all)!.GetValue(size)! == width &&
                        (int)sizeType.GetProperty("height", all)!.GetValue(size)! == height &&
                        sizeType.GetProperty("sizeType", all)!.GetValue(size)!.ToString() ==
                            "FixedResolution")
                    { index = candidate; break; }
                }
                object? added = null;
                int addedIndex = -1;
                if (index < 0)
                {
                    added = Activator.CreateInstance(sizeType, Enum.Parse(kindType,
                        "FixedResolution"), width, height, "DV-WALK-CONSUMER001 412x893")!;
                    group.GetType().GetMethod("AddCustomSize", all)!.Invoke(group, new[] { added });
                    addedIndex = (int)total.Invoke(group, null)! - 1;
                    index = addedIndex;
                }
                Vector2 originalSize = (Vector2)viewType.GetMethod("GetSizeOfMainGameView", all)!
                    .Invoke(null, null)!;
                MethodInfo setMain = viewType.GetMethod("SetMainPlayModeViewSize", all)!;
                selected.SetValue(window, index);
                setMain.Invoke(window, new object[] { new Vector2(width, height) });
                window.Repaint();
                return new OwnedGameViewSize(window, selected, group, get, remove,
                    setMain, original, addedIndex, added, originalSize);
            }

            public void Dispose()
            {
                selected.SetValue(window, originalIndex);
                setMainSize.Invoke(window, new object[] { originalSize });
                if (addedSize != null && addedIndex >= 0 &&
                    ReferenceEquals(getSize.Invoke(group, new object[] { addedIndex }), addedSize))
                    removeSize.Invoke(group, new object[] { addedIndex });
                window.Repaint();
            }
        }
    }
}
#endif
