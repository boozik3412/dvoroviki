#nullable enable
#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Dvoroviki.ExpeditionEvents.Client.Tests.PlayMode
{
    public sealed class ExpeditionEventFlowTests
    {
        private const string ScenePath =
            "Assets/Dvoroviki/ExpeditionEvents/Scenes/ExpeditionEventDemo.unity";
        private const string RootName = "ExpeditionEventTechnicalRoot";
        private static Scene loadedScene;
        private static GameObject? ownedRoot;

        [UnityTest]
        public IEnumerator CataloguePanelsEquivalentRepliesAndBackUseRealButtons()
        {
            Guid nonce = Guid.NewGuid();
            try
            {
                yield return LoadDemo(nonce, 5000, true, 0, false);
                GameObject root = ActiveRoot();
                ExpeditionEventDemoRoot demo = root.GetComponent<ExpeditionEventDemoRoot>();
                ExpeditionEventCard[] cards = demo.Reader.Cards;
                Assert.That(demo.VisibleStatus, Does.Contain("5000 накопленного взвешенного"));
                for (int index = 0; index < cards.Length; index++)
                {
                    Button node = Button(root, "ExpeditionEventCanvas/Panel/Node" + index);
                    Assert.IsTrue(node.interactable);
                    node.onClick.Invoke();
                    Assert.AreEqual(TechnicalEventPage.Panel1, demo.Reader.Page);
                    Assert.AreEqual(cards[index].Panels[0], demo.VisibleBody);
                    for (int panel = 1; panel < 3; panel++)
                    {
                        Button(root, "ExpeditionEventCanvas/Panel/Next").onClick.Invoke();
                        Assert.AreEqual(cards[index].Panels[panel], demo.VisibleBody);
                    }
                    Button(root, "ExpeditionEventCanvas/Panel/Next").onClick.Invoke();
                    Assert.AreEqual(TechnicalEventPage.Choices, demo.Reader.Page);
                    Assert.AreEqual(cards[index].Replies[0], Button(root,
                        "ExpeditionEventCanvas/Panel/Reply0").GetComponentInChildren<Text>().text);
                    Assert.AreEqual(cards[index].Replies[1], Button(root,
                        "ExpeditionEventCanvas/Panel/Reply1").GetComponentInChildren<Text>().text);
                    Button(root, "ExpeditionEventCanvas/Panel/Reply" + (index % 2)).onClick.Invoke();
                    Assert.AreEqual(TechnicalEventPage.Result, demo.Reader.Page);
                    Assert.That(demo.VisibleBody, Does.Contain(cards[index].Outcome));
                    foreach (string category in cards[index].Categories)
                        Assert.That(demo.VisibleBody, Does.Contain(category));
                    if (cards[index].HasFragment)
                        Assert.That(demo.VisibleBody, Does.Contain(cards[index].Fragment));
                    Assert.That(demo.VisibleStatus, Does.Contain("НЕТ ВЫДАЧИ"));
                    Assert.AreEqual(0, demo.Reader.FindGrants);
                    Button(root, "ExpeditionEventCanvas/Panel/Back").onClick.Invoke();
                    Assert.AreEqual(TechnicalEventPage.Catalogue, demo.Reader.Page);
                }
                Button(root, "ExpeditionEventCanvas/Panel/Node3").onClick.Invoke();
                for (int i = 0; i < 3; i++) Button(root, "ExpeditionEventCanvas/Panel/Next").onClick.Invoke();
                Button(root, "ExpeditionEventCanvas/Panel/Reply0").onClick.Invoke();
                Assert.That(demo.VisibleBody, Does.Contain(cards[3].Fragment));
                Assert.AreEqual(0, demo.Reader.XpGranted);
                Assert.AreEqual(0, demo.Reader.SparksGranted);
            }
            finally { CleanupOwned(nonce); }
        }

        [UnityTest]
        public IEnumerator SyntheticABReopenAndUnknownInputsNeverCrossOrAward()
        {
            Guid nonce = Guid.NewGuid();
            try
            {
                yield return LoadDemo(nonce, 500, true, 5000, false);
                GameObject root = ActiveRoot();
                ExpeditionEventDemoRoot demo = root.GetComponent<ExpeditionEventDemoRoot>();
                Assert.IsTrue(Button(root, "ExpeditionEventCanvas/Panel/Node0").interactable);
                Assert.IsFalse(Button(root, "ExpeditionEventCanvas/Panel/Node1").interactable);
                Button(root, "ExpeditionEventCanvas/Panel/Node0").onClick.Invoke();
                Button(root, "ExpeditionEventCanvas/Panel/Next").onClick.Invoke();
                Assert.AreEqual(TechnicalEventPage.Panel2, demo.Reader.Page);
                demo.SelectSlotForFixture(TechnicalEventSlot.B);
                Assert.AreEqual(TechnicalEventPage.Catalogue, demo.Reader.Page);
                for (int i = 0; i < 4; i++)
                    Assert.IsFalse(Button(root, "ExpeditionEventCanvas/Panel/Node" + i).interactable);
                demo.SelectSlotForFixture(TechnicalEventSlot.A);
                Assert.AreEqual(TechnicalEventPage.Panel2, demo.Reader.Page);
                Assert.AreEqual(500, demo.Reader.WeightedProgress);
                string bookmark = demo.BookmarkPathForFixture(TechnicalEventSlot.A);
                byte[] beforeUnconfirmed = File.ReadAllBytes(bookmark);
                demo.SetSyntheticSnapshotForFixture(TechnicalEventSlot.A, 5000, false);
                Assert.AreEqual(TechnicalEventPage.Catalogue, demo.Reader.Page);
                Assert.IsFalse(Button(root, "ExpeditionEventCanvas/Panel/Node0").interactable);
                Assert.That(demo.VisibleStatus, Does.Contain("НЕ ПОДТВЕРЖДЕНО"));
                CollectionAssert.AreEqual(beforeUnconfirmed, File.ReadAllBytes(bookmark));
                Assert.AreEqual(0, demo.Reader.FindGrants);

                yield return LoadDemo(nonce, 500, true, 0, true, reopen: true);
                root = ActiveRoot(); demo = root.GetComponent<ExpeditionEventDemoRoot>();
                Assert.AreEqual(TechnicalEventPage.Panel2, demo.Reader.Page);
                Assert.AreEqual("EVENT-001", demo.Reader.CurrentCard!.SourceId);
                Assert.IsFalse(demo.Reader.WasSeen(TechnicalEventSlot.A, 0));
                Assert.IsFalse(demo.Reader.CanOpen(1));
                Assert.AreEqual(0, demo.Reader.FindGrants);
                Assert.AreEqual(0, demo.Reader.XpGranted);
                Assert.AreEqual(0, demo.Reader.SparksGranted);
                byte[] corrupt = (byte[])Resources.Load<TextAsset>(
                    ExpeditionEventCatalog.ResourcePrefix + "event500").bytes.Clone();
                corrupt[0] ^= 1;
                Assert.Throws<InvalidDataException>(() => ExpeditionEventCatalog.ReadPinned("event500", corrupt));
                Assert.Throws<InvalidDataException>(() => ExpeditionEventCatalog.ReadPinned("unknown", corrupt));
            }
            finally { CleanupOwned(nonce); }
        }

        [UnityTest]
        public IEnumerator VisibleLockedChoiceAndFullFragmentAt100And150Captures()
        {
            Assert.AreNotEqual(GraphicsDeviceType.Null, SystemInfo.graphicsDeviceType,
                "Actual Unity graphics are required for offscreen UI capture.");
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
                    yield return LoadDemo(nonce, 0, false, 0, false);
                    GameObject root = ActiveRoot();
                    ExpeditionEventDemoRoot demo = root.GetComponent<ExpeditionEventDemoRoot>();
                    Assert.IsFalse(Button(root, "ExpeditionEventCanvas/Panel/Node0").interactable);
                    Assert.That(demo.VisibleStatus, Does.Contain("НЕ ПОДТВЕРЖДЕНО"));
                    yield return null;
                    Capture(root, captures, "catalogue100_locked.png");

                    demo.SetSyntheticSnapshotForFixture(TechnicalEventSlot.A, 500, true);
                    Assert.IsTrue(Button(root, "ExpeditionEventCanvas/Panel/Node0").interactable);
                    Button(root, "ExpeditionEventCanvas/Panel/Node0").onClick.Invoke();
                    for (int i = 0; i < 3; i++) Button(root, "ExpeditionEventCanvas/Panel/Next").onClick.Invoke();
                    Assert.AreEqual(TechnicalEventPage.Choices, demo.Reader.Page);
                    Assert.AreEqual("EVENT-001", demo.Reader.CurrentCard!.SourceId);
                    yield return null;
                    Capture(root, captures, "event001_choice100.png");

                    Button(root, "ExpeditionEventCanvas/Panel/Back").onClick.Invoke();
                    demo.SetSyntheticSnapshotForFixture(TechnicalEventSlot.A, 5000, true);
                    Button(root, "ExpeditionEventCanvas/Panel/Node3").onClick.Invoke();
                    for (int i = 0; i < 3; i++) Button(root, "ExpeditionEventCanvas/Panel/Next").onClick.Invoke();
                    Button(root, "ExpeditionEventCanvas/Panel/Reply1").onClick.Invoke();
                    demo.SetTextScaleForFixture(1.5f);
                    string fragment = demo.Reader.CurrentCard!.Fragment;
                    Assert.That(demo.VisibleBody, Does.Contain(fragment));
                    for (int i = 0; i < 6; i++)
                        Button(root, "ExpeditionEventCanvas/Panel/ScrollDown").onClick.Invoke();
                    Assert.That(demo.ScrollPosition, Is.LessThanOrEqualTo(.01f));
                    Assert.IsTrue(Button(root, "ExpeditionEventCanvas/Panel/Back").interactable);
                    yield return null;
                    Capture(root, captures, "event5000_fragment150.png");
                    Assert.AreEqual(3, Directory.GetFiles(captures, "*.png").Length);
                }
            }
            finally { CleanupOwned(nonce); }
        }

        private static IEnumerator LoadDemo(Guid nonce, long a, bool aConfirmed, long b,
            bool bConfirmed, bool reopen = false)
        {
            Scene scene = EditorSceneManager.LoadSceneInPlayMode(ScenePath,
                new LoadSceneParameters(LoadSceneMode.Single));
            for (int frame = 0; frame < 120; frame++)
            {
                yield return null;
                if (scene.IsValid() && scene.isLoaded) break;
            }
            Assert.IsTrue(scene.IsValid() && scene.isLoaded);
            GameObject[] roots = scene.GetRootGameObjects();
            Assert.AreEqual(1, roots.Length);
            GameObject root = roots[0];
            Assert.IsFalse(root.activeInHierarchy);
            Assert.AreEqual(RootName, root.name);
            ExpeditionEventDemoRoot demo = root.GetComponent<ExpeditionEventDemoRoot>();
            Assert.IsNotNull(demo);
            demo.SetOwnedFixture(nonce, a, aConfirmed, b, bConfirmed, reopen);
            loadedScene = scene; ownedRoot = root;
            root.SetActive(true);
            yield return null;
            Assert.IsTrue(scene.IsValid() && scene.isLoaded);
            if (root == null || !demo.IsReady)
                throw new InvalidOperationException("The owned event root did not compose.");
        }

        private static GameObject ActiveRoot()
        {
            Scene scene = loadedScene;
            GameObject? root = ownedRoot;
            if (!scene.IsValid() || !scene.isLoaded || root == null ||
                root.scene.handle != scene.handle || root.name != RootName ||
                !root.activeInHierarchy || root.GetComponent<ExpeditionEventDemoRoot>() == null)
                throw new InvalidOperationException("Retained event root lost its identity.");
            int matching = 0;
            foreach (GameObject candidate in scene.GetRootGameObjects())
                if (candidate.name == RootName)
                {
                    matching++;
                    if (candidate != root) throw new InvalidOperationException("Foreign event root name.");
                }
            if (matching != 1) throw new InvalidOperationException("Owned event root is not unique.");
            return root;
        }

        private static Button Button(GameObject root, string path)
        {
            Transform found = root.transform.Find(path);
            Assert.IsNotNull(found, path);
            Button button = found.GetComponent<Button>();
            Assert.IsNotNull(button, path);
            return button;
        }

        private static string FreshCaptureRoot()
        {
            string? requested = Environment.GetEnvironmentVariable("DV_EVENT_CONSUMER001_CAPTURE_ROOT");
            if (string.IsNullOrWhiteSpace(requested) || !Path.IsPathFullyQualified(requested))
                throw new InvalidOperationException("Exact owned event capture root required.");
            string repository = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            string parent = Path.GetFullPath(Path.Combine(repository,
                "builds", "DV-M3-EVENT-CONSUMER001", "run01", "capture"));
            string first = Path.GetFullPath(Path.Combine(parent, "attempt01"));
            string corrective = Path.GetFullPath(Path.Combine(parent, "attempt02"));
            string root = Path.GetFullPath(requested);
            if (!string.Equals(root, first, StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(root, corrective, StringComparison.OrdinalIgnoreCase) ||
                File.Exists(root) || Directory.Exists(root))
                throw new IOException("Fresh authorized event capture root required.");
            DirectoryInfo? cursor = new DirectoryInfo(Path.GetDirectoryName(root)!);
            while (cursor != null)
            {
                if (cursor.Exists && (cursor.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Event capture path crosses a reparse point.");
                cursor = cursor.Parent;
            }
            return root;
        }

        private static void Capture(GameObject root, string directory, string name)
        {
            if (name != "catalogue100_locked.png" && name != "event001_choice100.png" &&
                name != "event5000_fragment150.png") throw new ArgumentException("Unknown event capture name.");
            string path = Path.Combine(directory, name);
            if (File.Exists(path) || Directory.Exists(path)) throw new IOException("Fresh event capture required.");
            Canvas canvas = root.transform.Find("ExpeditionEventCanvas").GetComponent<Canvas>();
            Assert.IsTrue(canvas.gameObject.activeInHierarchy);
            var cameraObject = new GameObject("OwnedEventCaptureCamera", typeof(Camera));
            Camera camera = cameraObject.GetComponent<Camera>();
            var target = new RenderTexture(412, 893, 24, RenderTextureFormat.ARGB32);
            Texture2D? pixels = null, decoded = null;
            RenderTexture previousTarget = RenderTexture.active;
            RenderMode previousMode = canvas.renderMode;
            Camera previousCamera = canvas.worldCamera;
            float previousDistance = canvas.planeDistance;
            try
            {
                camera.enabled = false; camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.black; camera.orthographic = true;
                camera.transform.position = new Vector3(0f, 0f, -10f);
                camera.targetTexture = target; target.Create(); Assert.IsTrue(target.IsCreated());
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = camera; canvas.planeDistance = 1f;
                Canvas.ForceUpdateCanvases(); camera.Render();
                RenderTexture.active = target;
                pixels = new Texture2D(412, 893, TextureFormat.RGB24, false);
                pixels.ReadPixels(new Rect(0, 0, 412, 893), 0, 0); pixels.Apply(false);
                byte[] png = ImageConversion.EncodeToPNG(pixels);
                Assert.Greater(png.Length, 500);
                using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                { file.Write(png, 0, png.Length); file.Flush(true); }
                decoded = new Texture2D(2, 2);
                Assert.IsTrue(ImageConversion.LoadImage(decoded, File.ReadAllBytes(path)));
                Assert.AreEqual(412, decoded.width); Assert.AreEqual(893, decoded.height);
                using var sha = SHA256.Create();
                Debug.Log("DV_EVENT_CONSUMER001_CAPTURE kind=actual_unity_ui_offscreen_rt path=" + path +
                    " width=412 height=893 bytes=" + png.Length + " sha256=" +
                    BitConverter.ToString(sha.ComputeHash(png)).Replace("-", "").ToLowerInvariant());
            }
            finally
            {
                canvas.renderMode = previousMode; canvas.worldCamera = previousCamera;
                canvas.planeDistance = previousDistance;
                RenderTexture.active = previousTarget; camera.targetTexture = null; target.Release();
                UnityEngine.Object.Destroy(target); UnityEngine.Object.Destroy(cameraObject);
                if (pixels != null) UnityEngine.Object.Destroy(pixels);
                if (decoded != null) UnityEngine.Object.Destroy(decoded);
            }
        }

        private static void CleanupOwned(Guid nonce)
        {
            string temporary = Path.GetFullPath(Application.temporaryCachePath);
            string name = "DV-EVENT-CONSUMER001-" + nonce.ToString("N");
            string child = Path.GetFullPath(Path.Combine(temporary, name));
            if (!child.StartsWith(temporary + Path.DirectorySeparatorChar,
                    StringComparison.OrdinalIgnoreCase) || Path.GetFileName(child) != name)
                throw new IOException("Only this event fixture may be cleaned.");
            if (!Directory.Exists(child)) return;
            DirectoryInfo? cursor = new DirectoryInfo(child);
            while (cursor != null)
            {
                if (cursor.Exists && (cursor.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Event fixture cleanup crosses a reparse point.");
                if (string.Equals(cursor.FullName, temporary,
                        StringComparison.OrdinalIgnoreCase)) break;
                cursor = cursor.Parent;
            }
            if (cursor == null) throw new IOException("Event fixture cleanup escaped temporary cache.");
            Directory.Delete(child, true);
        }

        private sealed class OwnedGameViewSize : IDisposable
        {
            private readonly EditorWindow window;
            private readonly PropertyInfo selected;
            private readonly object group;
            private readonly MethodInfo getSize, removeSize, setMainSize;
            private readonly int originalIndex, addedIndex;
            private readonly object? addedSize;
            private readonly Vector2 originalSize;

            private OwnedGameViewSize(EditorWindow window, PropertyInfo selected, object group,
                MethodInfo getSize, MethodInfo removeSize, MethodInfo setMainSize,
                int originalIndex, int addedIndex, object? addedSize, Vector2 originalSize)
            { this.window = window; this.selected = selected; this.group = group;
                this.getSize = getSize; this.removeSize = removeSize; this.setMainSize = setMainSize;
                this.originalIndex = originalIndex; this.addedIndex = addedIndex;
                this.addedSize = addedSize; this.originalSize = originalSize; }

            public static OwnedGameViewSize Select(int width, int height)
            {
                System.Reflection.Assembly editor = typeof(EditorWindow).Assembly;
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
                object group = sizesType.GetMethod("GetGroup", all)!.Invoke(sizes, new[] { groupKind })!;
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
                object? added = null; int addedIndex = -1;
                if (index < 0)
                {
                    added = Activator.CreateInstance(sizeType, Enum.Parse(kindType,
                        "FixedResolution"), width, height, "DV-M3-EVENT001 412x893")!;
                    group.GetType().GetMethod("AddCustomSize", all)!.Invoke(group, new[] { added });
                    addedIndex = (int)total.Invoke(group, null)! - 1; index = addedIndex;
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
