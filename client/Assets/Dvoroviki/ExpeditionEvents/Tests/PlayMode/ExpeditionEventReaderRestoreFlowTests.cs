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
    public sealed class ExpeditionEventReaderRestoreFlowTests
    {
        private const string ScenePath =
            "Assets/Dvoroviki/ExpeditionEvents/Scenes/ExpeditionEventDemo.unity";
        private const string RootName = "ExpeditionEventTechnicalRoot";
        private static Scene loadedScene;
        private static GameObject? retainedRoot;

        [UnityTest]
        public IEnumerator ButtonFlowRestoresSeparateAandBChoicePanelAndScrollAfterReopen()
        {
            Guid nonce = Guid.NewGuid();
            try
            {
                yield return LoadDemo(nonce, 5000, true, 1500, true);
                GameObject root = Root();
                ExpeditionEventDemoRoot demo = root.GetComponent<ExpeditionEventDemoRoot>();
                Assert.IsTrue(Button(root, "Node3").interactable);
                Button(root, "Node3").onClick.Invoke();
                for (int i = 0; i < 3; i++) Button(root, "Next").onClick.Invoke();
                Button(root, "Reply1").onClick.Invoke();
                Assert.AreEqual(TechnicalEventPage.Result, demo.Reader.Page);
                Button(root, "ScrollDown").onClick.Invoke();
                Button(root, "ScrollDown").onClick.Invoke();
                for (int i = 0; i < 16 && demo.ScrollPosition > .001f; i++)
                    Button(root, "ScrollDown").onClick.Invoke();
                float aScroll = demo.ScrollPosition;
                Assert.That(aScroll, Is.LessThanOrEqualTo(.001f));
                string aPath = demo.BookmarkPathForFixture(TechnicalEventSlot.A);
                Assert.IsTrue(File.Exists(aPath));
                byte[] atClamp = File.ReadAllBytes(aPath);
                long revisionAtClamp = demo.Reader.ExportBookmark(TechnicalEventSlot.A).Revision;
                for (int i = 0; i < 70; i++) Button(root, "ScrollDown").onClick.Invoke();
                Assert.AreEqual(revisionAtClamp, demo.Reader.ExportBookmark(TechnicalEventSlot.A).Revision);
                CollectionAssert.AreEqual(atClamp, File.ReadAllBytes(aPath));
                demo.SelectSlotForFixture(TechnicalEventSlot.B);
                Assert.AreEqual(TechnicalEventPage.Catalogue, demo.Reader.Page);
                Assert.IsTrue(Button(root, "Node1").interactable);
                Button(root, "Node1").onClick.Invoke();
                Button(root, "Next").onClick.Invoke();
                Assert.AreEqual(TechnicalEventPage.Panel2, demo.Reader.Page);
                string bPath = demo.BookmarkPathForFixture(TechnicalEventSlot.B);
                Assert.IsTrue(File.Exists(bPath)); Assert.AreNotEqual(aPath, bPath);

                yield return LoadDemo(nonce, 5000, true, 1500, true, reopen: true);
                root = Root(); demo = root.GetComponent<ExpeditionEventDemoRoot>();
                Assert.AreEqual(TechnicalEventPage.Result, demo.Reader.Page);
                Assert.AreEqual("DV-CONTENT002-E5000", demo.Reader.CurrentCard!.SourceId);
                Assert.AreEqual(1, demo.Reader.ReplyIndex);
                Assert.That(demo.ScrollPosition, Is.EqualTo(aScroll).Within(.0001f));
                Assert.That(demo.VisibleBody, Does.Contain(demo.Reader.CurrentCard.Fragment));
                demo.SelectSlotForFixture(TechnicalEventSlot.B);
                Assert.AreEqual(TechnicalEventPage.Panel2, demo.Reader.Page);
                Assert.AreEqual("DV-CONTENT002-E1500", demo.Reader.CurrentCard!.SourceId);
                Assert.AreEqual(0, demo.Reader.XpGranted);
                Assert.AreEqual(0, demo.Reader.SparksGranted);
                Assert.AreEqual(0, demo.Reader.FindGrants);
            }
            finally { Cleanup(nonce); }
        }

        [UnityTest]
        public IEnumerator CorruptReadAndInterruptedSaveShowHonestUiWithoutChangingPriorBytes()
        {
            Assert.AreNotEqual(GraphicsDeviceType.Null, SystemInfo.graphicsDeviceType,
                "Actual Unity graphics are required for two error-state UI captures.");
            string captures = FreshCaptureRoot();
            Directory.CreateDirectory(captures);
            Guid corruptNonce = Guid.NewGuid();
            Guid faultNonce = Guid.NewGuid();
            try
            {
                using (OwnedGameViewSize size = OwnedGameViewSize.Select(412, 893))
                {
                for (int frame = 0; frame < 120 &&
                     (Screen.width != 412 || Screen.height != 893); frame++) yield return null;
                Assert.AreEqual(412, Screen.width); Assert.AreEqual(893, Screen.height);
                yield return LoadDemo(corruptNonce, 500, true, 0, true);
                GameObject root = Root();
                ExpeditionEventDemoRoot demo = root.GetComponent<ExpeditionEventDemoRoot>();
                Assert.IsTrue(Button(root, "Node0").interactable);
                Button(root, "Node0").onClick.Invoke();
                string corruptPath = demo.BookmarkPathForFixture(TechnicalEventSlot.A);
                Assert.IsTrue(File.Exists(corruptPath));
                if ((File.GetAttributes(corruptPath) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Only an owned regular bookmark may be corrupted.");
                File.WriteAllText(corruptPath, "{\"corrupt\":true}");
                byte[] corruptBytes = File.ReadAllBytes(corruptPath);
                yield return LoadDemo(corruptNonce, 500, true, 0, true, reopen: true);
                root = Root(); demo = root.GetComponent<ExpeditionEventDemoRoot>();
                Assert.That(demo.VisibleStatus, Does.Contain("Сохранение нельзя прочитать"));
                Assert.IsFalse(Button(root, "Node0").interactable);
                string refusedLabel = Button(root, "Node0").GetComponentInChildren<Text>(true).text;
                Assert.That(refusedLabel, Does.Contain("НЕДОСТУПНО"));
                Assert.That(refusedLabel, Does.Not.Contain("ОТКРЫТЬ"));
                Assert.AreEqual(TechnicalEventPage.Catalogue, demo.Reader.Page);
                CollectionAssert.AreEqual(corruptBytes, File.ReadAllBytes(corruptPath));
                demo.SetTextScaleForFixture(1.5f);
                Assert.That(demo.VisibleStatus, Does.Contain("ТЕСТ A"));
                yield return null;
                Capture(root, captures, "reader_read_error_fix01_150.png");
                demo.SelectSlotForFixture(TechnicalEventSlot.B);
                Assert.That(demo.VisibleStatus, Does.Not.Contain("Сохранение нельзя прочитать"));
                Assert.AreEqual(0, demo.Reader.FindGrants);

                yield return LoadDemo(faultNonce, 500, true, 0, false);
                root = Root(); demo = root.GetComponent<ExpeditionEventDemoRoot>();
                Assert.IsTrue(Button(root, "Node0").interactable);
                Button(root, "Node0").onClick.Invoke();
                string validPath = demo.BookmarkPathForFixture(TechnicalEventSlot.A);
                byte[] oldBytes = File.ReadAllBytes(validPath);
                demo.SetStoreFaultForFixture(point =>
                {
                    if (point == "AfterFlushBeforePublish") throw new IOException("Owned injected save stop.");
                });
                Button(root, "Next").onClick.Invoke();
                Assert.That(demo.VisibleStatus, Does.Contain("Позиция не сохранена"));
                CollectionAssert.AreEqual(oldBytes, File.ReadAllBytes(validPath));
                Assert.AreEqual(0, Directory.GetFiles(demo.OwnedRoot, "*.tmp").Length);
                demo.SetTextScaleForFixture(1.5f);
                Assert.That(demo.VisibleStatus, Does.Contain("ТЕСТ A"));
                yield return null;
                yield return LoadDemo(faultNonce, 500, true, 0, false, reopen: true);
                demo = Root().GetComponent<ExpeditionEventDemoRoot>();
                Assert.AreEqual(TechnicalEventPage.Panel1, demo.Reader.Page);
                Assert.AreEqual(0, demo.Reader.FindGrants);
                Assert.AreEqual(0, demo.Reader.XpGranted);
                Assert.AreEqual(1, Directory.GetFiles(captures, "*.png").Length);
                }
            }
            finally
            {
                Cleanup(corruptNonce);
                Cleanup(faultNonce);
            }
        }

        [UnityTest]
        public IEnumerator SlotBButtonSaveRefusalKeepsAErrorVisibleAndPreservesBothFilesAfterReopen()
        {
            Guid nonce = Guid.NewGuid();
            try
            {
                yield return LoadDemo(nonce, 500, true, 500, true);
                GameObject root = Root();
                ExpeditionEventDemoRoot demo = root.GetComponent<ExpeditionEventDemoRoot>();
                Button(root, "Node0").onClick.Invoke();
                Button(root, "Back").onClick.Invoke();
                string aPath = demo.BookmarkPathForFixture(TechnicalEventSlot.A);
                Assert.IsTrue(File.Exists(aPath));
                Button(root, "SlotB").onClick.Invoke();
                Assert.AreEqual(TechnicalEventSlot.B, demo.Reader.Slot);
                Button(root, "Node0").onClick.Invoke();
                Button(root, "Back").onClick.Invoke();
                string bPath = demo.BookmarkPathForFixture(TechnicalEventSlot.B);
                Assert.IsTrue(File.Exists(bPath));
                Button(root, "SlotA").onClick.Invoke();
                Assert.AreEqual(TechnicalEventSlot.A, demo.Reader.Slot);
                byte[] aBefore = File.ReadAllBytes(aPath);
                byte[] bBefore = File.ReadAllBytes(bPath);
                int aBackups = Directory.GetFiles(demo.OwnedRoot,
                    Path.GetFileName(aPath) + ".*.previous.json").Length;
                demo.SetStoreFaultForFixture(point =>
                {
                    if (point == "AfterFlushBeforePublish") throw new IOException("Owned slot-switch stop.");
                });
                Assert.IsTrue(Button(root, "SlotB").gameObject.activeInHierarchy);
                Assert.IsTrue(Button(root, "SlotB").interactable);
                Button(root, "SlotB").onClick.Invoke();
                yield return null; // Both Render calls must leave the failed A state visible.
                Assert.AreEqual(TechnicalEventSlot.A, demo.Reader.Slot);
                Assert.That(demo.VisibleStatus, Does.Contain("ТЕСТ A · Позиция не сохранена"));
                CollectionAssert.AreEqual(aBefore, File.ReadAllBytes(aPath));
                CollectionAssert.AreEqual(bBefore, File.ReadAllBytes(bPath));
                Assert.AreEqual(aBackups, Directory.GetFiles(demo.OwnedRoot,
                    Path.GetFileName(aPath) + ".*.previous.json").Length);
                Assert.AreEqual(0, Directory.GetFiles(demo.OwnedRoot, "*.tmp").Length);

                yield return LoadDemo(nonce, 500, true, 500, true, reopen: true);
                root = Root(); demo = root.GetComponent<ExpeditionEventDemoRoot>();
                Assert.AreEqual(TechnicalEventSlot.A, demo.Reader.Slot);
                Assert.AreEqual(TechnicalEventPage.Catalogue, demo.Reader.Page);
                CollectionAssert.AreEqual(aBefore, File.ReadAllBytes(aPath));
                CollectionAssert.AreEqual(bBefore, File.ReadAllBytes(bPath));
                demo.SelectSlotForFixture(TechnicalEventSlot.B);
                Assert.AreEqual(TechnicalEventSlot.B, demo.Reader.Slot);
                Assert.AreEqual(TechnicalEventPage.Catalogue, demo.Reader.Page);
                Assert.AreEqual(0, demo.Reader.FindGrants);
                Assert.AreEqual(0, demo.Reader.XpGranted);
            }
            finally { Cleanup(nonce); }
        }

        private static IEnumerator LoadDemo(Guid nonce, long a, bool aConfirmed,
            long b, bool bConfirmed, bool reopen = false)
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
            Assert.IsFalse(root.activeInHierarchy); Assert.AreEqual(RootName, root.name);
            ExpeditionEventDemoRoot demo = root.GetComponent<ExpeditionEventDemoRoot>();
            Assert.IsNotNull(demo);
            demo.SetOwnedFixture(nonce, a, aConfirmed, b, bConfirmed, reopen);
            loadedScene = scene; retainedRoot = root; root.SetActive(true);
            yield return null;
            if (!scene.IsValid() || !scene.isLoaded || root == null || !demo.IsReady)
                throw new InvalidOperationException("Owned reader scene did not compose.");
        }

        private static GameObject Root()
        {
            GameObject? root = retainedRoot;
            if (!loadedScene.IsValid() || !loadedScene.isLoaded || root == null ||
                root.scene.handle != loadedScene.handle || root.name != RootName ||
                root.GetComponent<ExpeditionEventDemoRoot>() == null)
                throw new InvalidOperationException("Retained reader root lost its identity.");
            int matching = 0;
            foreach (GameObject candidate in loadedScene.GetRootGameObjects())
                if (candidate.name == RootName)
                {
                    matching++;
                    if (candidate != root) throw new InvalidOperationException("Foreign reader root name.");
                }
            if (matching != 1) throw new InvalidOperationException("Owned reader root is not unique.");
            return root;
        }

        private static Button Button(GameObject root, string name)
        {
            Transform found = root.transform.Find("ExpeditionEventCanvas/Panel/" + name);
            Assert.IsNotNull(found, name);
            Button button = found.GetComponent<Button>();
            Assert.IsNotNull(button, name);
            return button;
        }

        private static string FreshCaptureRoot()
        {
            string? requested = Environment.GetEnvironmentVariable("DV_EVENT_READER002_FIX01_CAPTURE_ROOT");
            if (string.IsNullOrWhiteSpace(requested) || !Path.IsPathFullyQualified(requested))
                throw new InvalidOperationException("Exact reader error capture root required.");
            string repository = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            string parent = Path.GetFullPath(Path.Combine(repository, "builds",
                "DV-M3-EVENT-READER002-FIX01", "runtime01", "capture"));
            string root = Path.GetFullPath(requested);
            bool allowed = false;
            foreach (string attempt in new[] { "attempt01", "attempt02", "attempt03" })
                if (string.Equals(root, Path.GetFullPath(Path.Combine(parent, attempt)),
                        StringComparison.OrdinalIgnoreCase)) allowed = true;
            if (!allowed || File.Exists(root) || Directory.Exists(root))
                throw new IOException("Fresh authorized reader capture root required.");
            DirectoryInfo? cursor = new DirectoryInfo(Path.GetDirectoryName(root)!);
            while (cursor != null)
            {
                if (cursor.Exists && (cursor.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Reader capture path crosses a reparse point.");
                cursor = cursor.Parent;
            }
            return root;
        }

        private static void Capture(GameObject root, string directory, string name)
        {
            if (name != "reader_read_error_fix01_150.png")
                throw new ArgumentException("Unexpected reader error capture name.");
            string path = Path.Combine(directory, name);
            if (File.Exists(path) || Directory.Exists(path))
                throw new IOException("Fresh reader error PNG target required.");
            Canvas canvas = root.transform.Find("ExpeditionEventCanvas").GetComponent<Canvas>();
            Assert.IsTrue(canvas.gameObject.activeInHierarchy);
            var cameraObject = new GameObject("OwnedReaderErrorCamera", typeof(Camera));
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
                using (var file = new FileStream(path, FileMode.CreateNew,
                    FileAccess.Write, FileShare.None))
                { file.Write(png, 0, png.Length); file.Flush(true); }
                decoded = new Texture2D(2, 2);
                Assert.IsTrue(ImageConversion.LoadImage(decoded, File.ReadAllBytes(path)));
                Assert.AreEqual(412, decoded.width); Assert.AreEqual(893, decoded.height);
                using var sha = SHA256.Create();
                Debug.Log("DV_EVENT_READER002_FIX01_CAPTURE kind=actual_unity_ui_offscreen_rt path=" +
                    path + " width=412 height=893 bytes=" + png.Length + " sha256=" +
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

        private static void Cleanup(Guid nonce)
        {
            string temporary = Path.GetFullPath(Application.temporaryCachePath);
            string name = "DV-EVENT-CONSUMER001-" + nonce.ToString("N");
            string child = Path.GetFullPath(Path.Combine(temporary, name));
            if (!child.StartsWith(temporary + Path.DirectorySeparatorChar,
                    StringComparison.OrdinalIgnoreCase) || Path.GetFileName(child) != name)
                throw new IOException("Only this reader fixture may be cleaned.");
            if (!Directory.Exists(child)) return;
            DirectoryInfo? cursor = new DirectoryInfo(child);
            while (cursor != null)
            {
                if (cursor.Exists && (cursor.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Reader fixture cleanup crosses a reparse point.");
                if (string.Equals(cursor.FullName, temporary,
                        StringComparison.OrdinalIgnoreCase)) break;
                cursor = cursor.Parent;
            }
            if (cursor == null) throw new IOException("Reader fixture cleanup escaped temp root.");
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
                        "FixedResolution"), width, height, "DV-M3-READER002 412x893")!;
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
