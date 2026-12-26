#nullable enable
#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using Dvoroviki.Activity.Client;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Dvoroviki.Activity.Diagnostics.Tests.PlayMode
{
    public sealed class MeasuredActivityDiagnosticsShowcaseTests
    {
        private const string ScenePath =
            "Assets/Dvoroviki/Activity/Diagnostics/Scenes/MeasuredActivityDiagnostics.unity";
        private const long NoonUtc = 1_780_660_800_000L;

        [UnityTest]
        public IEnumerator SavedViewShowsHonestProductionAndLabeledFixtureAt100And150()
        {
            string captureRoot = ResolveFreshCaptureRoot();
            Directory.CreateDirectory(captureRoot);
            Assert.AreNotEqual(GraphicsDeviceType.Null, SystemInfo.graphicsDeviceType,
                "Actual graphics are required; a headless synthetic render is not visual evidence.");
            EditorSceneManager.LoadSceneInPlayMode(ScenePath,
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            MeasuredActivityDiagnosticsView view =
                UnityEngine.Object.FindFirstObjectByType<MeasuredActivityDiagnosticsView>();
            Assert.IsNotNull(view, "The committed scene must load its production view.");
            Assert.IsTrue(view.EditorProductionUnsupportedForTest,
                "Editor must visibly report UnsupportedPlatform, not invent sensor readings.");

            using (OwnedGameViewSize size = OwnedGameViewSize.Select(412, 893))
            {
            for (int frame = 0; frame < 120 &&
                 (Screen.width != 412 || Screen.height != 893); frame++) yield return null;
            Assert.AreEqual(412, Screen.width, "Capture must use the requested portrait width.");
            Assert.AreEqual(893, Screen.height, "Capture must use the requested portrait height.");

            yield return Capture(captureRoot, "production-100-top.png");
            view.SetEditorScrollForTest(10000f);
            yield return null;
            yield return Capture(captureRoot, "production-100-bottom.png");
            view.SetEditorScrollForTest(0f);
            view.ConfigureEditorTextScaleForTest(1.5f);
            yield return null;
            yield return Capture(captureRoot, "production-150-top.png");
            yield return null;
            yield return Capture(captureRoot, "production-150-top-repeat.png");
            view.SetEditorScrollForTest(10000f);
            yield return null;
            yield return Capture(captureRoot, "production-150-bottom.png");
            yield return null;
            yield return Capture(captureRoot, "production-150-bottom-repeat.png");
            view.SetEditorScrollForTest(0f);
            view.ConfigureEditorTextScaleForTest(1f);
            yield return null;
            yield return Capture(captureRoot, "production-100-return-top.png");

            string journalRoot = Path.Combine(captureRoot,
                "fixture-journal-" + Guid.NewGuid().ToString("N"));
            var source = new FixtureSource();
            var store = new MeasuredActivityStore(journalRoot);
            var fixture = new MeasuredActivityDiagnosticsSession(
                new MeasuredActivityRecorder(source, store));
            Assert.AreEqual(CaptureCode.AwaitingBaseline, fixture.Start().Code);
            view.ConfigureEditorTextScaleForTest(1f);
            view.ConfigureEditorFixturePreviewForTest(fixture,
                "СИНТЕТИЧЕСКИЙ ТЕСТ · ожидание baseline, измерено 0");
            view.SetEditorScrollForTest(0f);
            yield return null;
            yield return Capture(captureRoot, "fixture-baseline-100-top.png");

            source.Enqueue(S(100, 1, 2, NoonUtc));
            Assert.AreEqual(CaptureCode.BaselineStored, fixture.Read().Code);
            source.Enqueue(S(106, 62, 63, NoonUtc + 61_000));
            Assert.AreEqual(CaptureCode.ReadingStored, fixture.Read().Code);
            source.Enqueue(S(110, 500, 501, NoonUtc + 499_000));
            CaptureResult gap = fixture.Read();
            Assert.AreEqual(SegmentGapReason.UnknownInterval, gap.GapReason);
            Assert.AreEqual(6, gap.Segment!.measured_steps);
            Assert.AreEqual(4, gap.Segment.unattributed_steps);
            view.ConfigureEditorFixturePreviewForTest(fixture,
                "СИНТЕТИЧЕСКИЙ ТЕСТ · baseline/измерено/разрыв; не Android-шаги");
            view.ConfigureEditorTextScaleForTest(1.5f);
            view.SetEditorScrollForTest(0f);
            yield return null;
            yield return Capture(captureRoot, "fixture-gap-150-top.png");
            yield return null;
            yield return Capture(captureRoot, "fixture-gap-150-top-repeat.png");
            view.SetEditorScrollForTest(10000f);
            yield return null;
            yield return Capture(captureRoot, "fixture-gap-150-bottom.png");
            Assert.AreEqual(11, Directory.GetFiles(captureRoot, "*.png").Length);
            }
        }

        private static IEnumerator Capture(string root, string name)
        {
            string path = Path.Combine(root, name);
            Assert.IsFalse(File.Exists(path), "Evidence image path must be fresh.");
            yield return new WaitForEndOfFrame(); // After cameras and OnGUI, before presentation.
            var pixels = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
            byte[] png;
            try
            {
                pixels.ReadPixels(new Rect(0, 0, Screen.width, Screen.height), 0, 0);
                pixels.Apply(false);
                png = pixels.EncodeToPNG();
            }
            finally { UnityEngine.Object.Destroy(pixels); }
            using (var stream = new FileStream(path, FileMode.CreateNew,
                FileAccess.Write, FileShare.None))
            {
                stream.Write(png, 0, png.Length);
                stream.Flush(true);
            }
            Assert.Greater(png.Length, 500, "Capture is unexpectedly small.");
            Assert.AreEqual(0x89, png[0]); Assert.AreEqual(0x50, png[1]);
            int width = ReadBigEndian(png, 16);
            int height = ReadBigEndian(png, 20);
            Assert.AreEqual(412, width); Assert.AreEqual(893, height);
            using (SHA256 hasher = SHA256.Create())
            {
                string sha = BitConverter.ToString(hasher.ComputeHash(png))
                    .Replace("-", string.Empty).ToLowerInvariant();
                Debug.Log("DV_MEASURE002_CAPTURE kind=post-OnGUI-framebuffer path=" + path +
                    " width=" + width + " height=" + height + " bytes=" + png.Length +
                    " sha256=" + sha + " fixture=" + name.StartsWith("fixture-", StringComparison.Ordinal));
            }
        }

        private static int ReadBigEndian(byte[] bytes, int offset) =>
            (bytes[offset] << 24) | (bytes[offset + 1] << 16) |
            (bytes[offset + 2] << 8) | bytes[offset + 3];

        private static CounterSample S(long counter, long eventSeconds,
            long observedSeconds, long utcMs) => new CounterSample("android-boot-count:7",
                counter, eventSeconds * 1_000_000_000L,
                observedSeconds * 1_000_000_000L, utcMs);

        private static string ResolveFreshCaptureRoot()
        {
            string? requested = Environment.GetEnvironmentVariable("DV_MEASURE002_CAPTURE_ROOT");
            if (string.IsNullOrWhiteSpace(requested) || !Path.IsPathFullyQualified(requested))
                throw new InvalidOperationException("Exact owned capture root is required.");
            string repository = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            string parent = Path.Combine(repository, "reports", "DV-T002-MEASURE002");
            string root = Path.GetFullPath(requested);
            string relative = Path.GetRelativePath(parent, root).Replace('\\', '/');
            if (!System.Text.RegularExpressions.Regex.IsMatch(relative,
                    @"^actual[0-9]{2}/captures$", System.Text.RegularExpressions.RegexOptions.CultureInvariant) ||
                Directory.Exists(root) || File.Exists(root))
                throw new InvalidOperationException("Fresh capture root must be own actualNN/captures.");
            FileSystemInfo? cursor = new DirectoryInfo(Path.GetDirectoryName(root)!);
            while (cursor != null)
            {
                if (cursor.Exists && (cursor.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Capture path crosses a reparse point.");
                cursor = cursor is DirectoryInfo directory ? directory.Parent :
                    new FileInfo(cursor.FullName).Directory;
            }
            return root;
        }

        private sealed class OwnedGameViewSize : IDisposable
        {
            private readonly EditorWindow window;
            private readonly PropertyInfo selectedIndex;
            private readonly object group;
            private readonly MethodInfo getSize;
            private readonly MethodInfo removeSize;
            private readonly int originalIndex;
            private readonly int addedIndex;
            private readonly object? addedSize;
            private readonly MethodInfo setMainSize;
            private readonly Vector2 originalSize;

            private OwnedGameViewSize(EditorWindow window, PropertyInfo selectedIndex,
                object group, MethodInfo getSize, MethodInfo removeSize,
                int originalIndex, int addedIndex, object? addedSize,
                MethodInfo setMainSize, Vector2 originalSize)
            {
                this.window = window; this.selectedIndex = selectedIndex;
                this.group = group; this.getSize = getSize; this.removeSize = removeSize;
                this.originalIndex = originalIndex; this.addedIndex = addedIndex;
                this.addedSize = addedSize; this.setMainSize = setMainSize;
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
                MethodInfo totalCount = group.GetType().GetMethod("GetTotalCount", all)!;
                MethodInfo getSize = group.GetType().GetMethod("GetGameViewSize", all)!;
                MethodInfo remove = group.GetType().GetMethod("RemoveCustomSize", all)!;
                int count = (int)totalCount.Invoke(group, null)!;
                int index = -1;
                for (int candidate = 0; candidate < count; candidate++)
                {
                    object size = getSize.Invoke(group, new object[] { candidate })!;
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
                    object fixedKind = Enum.Parse(kindType, "FixedResolution");
                    added = Activator.CreateInstance(sizeType, fixedKind, width, height,
                        "DV-MEASURE002 owned 412x893")!;
                    group.GetType().GetMethod("AddCustomSize", all)!
                        .Invoke(group, new[] { added });
                    addedIndex = (int)totalCount.Invoke(group, null)! - 1;
                    index = addedIndex;
                }
                MethodInfo getMainSize = viewType.GetMethod("GetSizeOfMainGameView", all)!;
                Vector2 originalSize = (Vector2)getMainSize.Invoke(null, null)!;
                MethodInfo setMainSize = viewType.GetMethod("SetMainPlayModeViewSize", all)!;
                selected.SetValue(window, index);
                setMainSize.Invoke(window, new object[] { new Vector2(width, height) });
                window.Repaint();
                return new OwnedGameViewSize(window, selected, group, getSize, remove,
                    original, addedIndex, added, setMainSize, originalSize);
            }

            public void Dispose()
            {
                selectedIndex.SetValue(window, originalIndex);
                setMainSize.Invoke(window, new object[] { originalSize });
                if (addedSize != null && addedIndex >= 0 &&
                    ReferenceEquals(getSize.Invoke(group, new object[] { addedIndex }), addedSize))
                    removeSize.Invoke(group, new object[] { addedIndex });
                window.Repaint();
            }
        }

        private sealed class FixtureSource : IStepCounterSource
        {
            private readonly Queue<CounterRead> readings = new Queue<CounterRead>();
            public void Enqueue(CounterSample sample) =>
                readings.Enqueue(new CounterRead(CounterAvailability.Ready, sample));
            public CounterAvailability Probe() => CounterAvailability.Ready;
            public CounterAvailability RequestPermission() => CounterAvailability.Ready;
            public CounterAvailability Start() => CounterAvailability.Ready;
            public CounterRead Read() => readings.Count == 0 ?
                new CounterRead(CounterAvailability.AwaitingEvent) : readings.Dequeue();
            public void Stop() { }
        }
    }
}
#endif
