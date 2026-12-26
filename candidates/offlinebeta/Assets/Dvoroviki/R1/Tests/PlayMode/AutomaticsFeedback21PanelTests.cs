#nullable enable
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.Presentation;
using Dvoroviki.R1.Wire;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Dvoroviki.R1.Tests
{
    /// <summary>Changed real uGUI route. Prepared only; requires a fresh, exact PC resource binding.</summary>
    public sealed class AutomaticsFeedback21PanelTests
    {
        // Same full production Canvas/camera/RenderTexture mechanism as beta20.
        // The coordinator must claim this fresh output root before the Editor
        // starts. A retry needs a newly bound root, never an overwritten image.
        private const string Output = "X:/Workspace/Project/Sources/dv-android001-offline-ui-run01-preflight/reports/DV-ANDROID001/AUTOMATICS-FEEDBACK21/pc01/run02";
        private GameObject? root, cameraHost;
        private Camera camera = null!;
        private RenderTexture target = null!;
        private string scratch = string.Empty;
        private readonly FixtureProtector protector = new FixtureProtector();

        private sealed class FixtureProtector : IPayloadProtector
        {
            public bool FailWrites;
            public int WriteAttempts;
            public byte[] Protect(byte[] bytes)
            {
                WriteAttempts++;
                if (FailWrites) throw new IOException("Synthetic local write refused.");
                return (byte[])bytes.Clone();
            }
            public byte[] Unprotect(byte[] bytes) => (byte[])bytes.Clone();
        }

        private static FieldInfo Field(string name) => typeof(R1Panel).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!;
        private static MethodInfo Method(string name) => typeof(R1Panel).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!;
        private R1LocalProfile Local(string slot = "A") => new R1LocalProfile(scratch, slot, protector);
        private AutomaticsBlueprint Stored(string slot = "A") => new AutomaticsDraft20Store(Local(slot)).Load().Blueprint!;
        private Button Button(string name) => root!.GetComponentsInChildren<Button>(false).Single(button => button.name == name);
        private string Caption(string name) => Button(name).GetComponentInChildren<Text>().text;
        private void Click(string name) => Button(name).onClick.Invoke();
        private void ArrangeVisible(R1Panel panel, string name)
        {
            Transform selected = Button(name).transform;
            Method("Reveal").Invoke(panel, new object[] { selected });
            // Same pre-interaction top-corner navigation as accepted Capture20.
            // Shared Reveal positions the pivot; a mid-list centre pivot can
            // leave the upper half outside the viewport. Capture itself never
            // changes the viewport, especially after an explicit Save click.
            ScrollRect scroll = root!.GetComponentInChildren<ScrollRect>(true);
            var corners = new Vector3[4]; ((RectTransform)selected).GetWorldCorners(corners);
            float y = -scroll.content.InverseTransformPoint(corners[1]).y;
            scroll.content.anchoredPosition = new Vector2(0, Mathf.Clamp(y - 12, 0,
                Mathf.Max(0, scroll.content.rect.height - scroll.viewport.rect.height)));
        }
        private static JObject? Feature(R1LocalProfile profile) => (JObject?)typeof(R1LocalProfile)
            .GetMethod("ReadFeatureRecord", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(profile, new object[] { AutomaticsDraft20Store.RecordName });

        [SetUp] public void Setup()
        {
#if UNITY_EDITOR
            Assert.AreEqual(UnityEditor.BuildTarget.StandaloneWindows64, UnityEditor.EditorUserBuildSettings.activeBuildTarget);
#endif
            Assert.IsTrue(Directory.Exists(Output), "Fresh resource owner must claim the exact output root before Start.");
            scratch = Path.Combine(Output, "fixture-" + Guid.NewGuid().ToString("N"));
            Assert.IsFalse(Directory.Exists(scratch));
            protector.FailWrites = false; protector.WriteAttempts = 0;
            cameraHost = new GameObject("AutomaticsFeedback21FullCanvasCamera");
            camera = cameraHost.AddComponent<Camera>(); camera.orthographic = true;
            camera.orthographicSize = 457.5f; camera.nearClipPlane = .01f; camera.farClipPlane = 10;
            camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color32(12, 33, 63, 255);
            target = new RenderTexture(412, 915, 24, RenderTextureFormat.ARGB32);
            target.Create(); camera.targetTexture = target;
        }

        private R1Panel Panel()
        {
            root = new GameObject("AutomaticsFeedback21UI");
            R1Panel panel = root.AddComponent<R1Panel>();
            Method("BuildCanvas").Invoke(panel, null);
            Field("local").SetValue(panel, Local()); Field("slot").SetValue(panel, "A");
            Field("scale").SetValue(panel, 1.5f);
            Canvas canvas = root.GetComponentsInChildren<Canvas>(true).Single();
            canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = 1;
            CanvasScaler scaler = canvas.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize; scaler.scaleFactor = 412f / 360f;
            Canvas.ForceUpdateCanvases(); Method("Layout").Invoke(panel, null);
            Method("ShowC08Games").Invoke(panel, null);
            return panel;
        }

        [TearDown] public void Cleanup()
        {
            if (root != null) UnityEngine.Object.Destroy(root);
            if (camera != null) camera.targetTexture = null;
            if (target != null) { target.Release(); UnityEngine.Object.Destroy(target); }
            if (cameraHost != null) UnityEngine.Object.Destroy(cameraHost);
            // Retain synthetic fixture records and failure receipts; no recursive deletion.
        }

        private void AssertOffline(R1Panel panel)
        {
            Assert.IsFalse(panel.Busy); Assert.AreEqual(string.Empty, panel.LastErrorCode);
            foreach (string name in new[] { "api", "credentials", "match" }) Assert.IsNull(Field(name).GetValue(panel), name);
            Assert.IsFalse(root!.GetComponentsInChildren<Button>(false).Any(x => x.name == "ApplyAutomaticsDraft20"));
        }

        private void AssertFullyVisible(string name)
        {
            ScrollRect scroll = root!.GetComponentInChildren<ScrollRect>(true);
            var rect = (RectTransform)Button(name).transform;
            var corners = new Vector3[4]; rect.GetWorldCorners(corners);
            foreach (Vector3 corner in corners)
                Assert.IsTrue(RectTransformUtility.RectangleContainsScreenPoint(scroll.viewport,
                    RectTransformUtility.WorldToScreenPoint(camera, corner), camera), name + " whole button must fit current viewport; corner=" +
                    RectTransformUtility.WorldToScreenPoint(camera, corner) + "; viewport=" + scroll.viewport.rect +
                    "; button=" + rect.rect + "; scroll=" + scroll.content.anchoredPosition);
            Text label = Button(name).GetComponentInChildren<Text>();
            Assert.LessOrEqual(label.preferredHeight, label.rectTransform.rect.height + 2,
                name + " complete measured text must fit at150%");
        }

        private IEnumerator Capture(R1Panel panel, string file, params string[] visible)
        {
            // No Reveal, scroll reset, camera-mode change or re-layout correction
            // here: capture the viewport left by the production click callback.
            for (int i = 0; i < 5; i++) yield return null;
            AssertOffline(panel);
            foreach (string name in visible) AssertFullyVisible(name);
            RenderTexture? previous = RenderTexture.active;
            var pixels = new Texture2D(412, 915, TextureFormat.RGB24, false);
            try
            {
                RenderTexture.active = target; pixels.ReadPixels(new Rect(0, 0, 412, 915), 0, 0); pixels.Apply();
                Assert.Greater(pixels.GetPixels32().Select(c => ((int)c.r << 16) | ((int)c.g << 8) | c.b).Distinct().Take(65).Count(), 64);
                byte[] bytes = pixels.EncodeToPNG(); string path = Path.Combine(Output, file);
                using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None)) stream.Write(bytes, 0, bytes.Length);
                string metadata = JsonConvert.SerializeObject(new { file, width = 412, height = 915, text_percent = 150,
                    page = panel.CurrentPage, visible, bytes = bytes.Length, source = "production full Canvas camera RenderTexture/ReadPixels",
                    viewport_moved_by_capture = false, synthetic_local_profile = true, api = false, phone = false }, Formatting.Indented);
                using (var stream = new FileStream(path + ".json", FileMode.CreateNew, FileAccess.Write, FileShare.None))
                using (var writer = new StreamWriter(stream)) writer.Write(metadata);
            }
            finally { RenderTexture.active = previous; UnityEngine.Object.Destroy(pixels); }
        }

        [UnityTest] public IEnumerator ExplicitSaveVisibleAt150AndManualOrderRestoresAfterReopen()
        {
            R1Panel panel = Panel(); yield return null; Click("AutomaticsLocalDraft"); yield return null;
            Click("Draft20Module-repair"); Click("Draft20Module-dash");
            Click("Draft20Card-0"); Click("Draft20Condition-energy_at_least");
            Click("AutoThreshold-5"); Click("Draft20Action-dash"); Click("Draft20CardDone");
            Assert.AreEqual("СОХРАНИТЬ ЧЕРНОВИК", Caption("Draft20Save"), "Autosave is not an explicit-click receipt.");
            Click("Draft20Swap");
            Assert.AreEqual("always", Stored().cards[0].condition);
            Assert.That(Caption("Draft20Card-1"), Does.Contain("Не выполняется").And.Contain("первая карточка «Всегда»"));
            Assert.That(Caption("Draft20Swap"), Does.Contain("Поставить карточку 2 первой"));
            yield return null;
            ArrangeVisible(panel, "Draft20Card-1");
            yield return Capture(panel, "01-second-card-and-manual-action.png", "Draft20Card-1", "Draft20Swap");
            Assert.AreEqual("always", Stored().cards[0].condition, "Viewing the explanation must not reorder anything.");
            Click("Draft20Swap");
            Assert.AreEqual("energy_at_least", Stored().cards[0].condition);
            Assert.That(Caption("Draft20Card-1"), Does.Not.Contain("Не выполняется"));
            Assert.AreEqual("1 ↔ 2 · поменять порядок", Caption("Draft20Swap"));
            yield return null;
            ArrangeVisible(panel, "Draft20Save"); int writes = protector.WriteAttempts;
            Click("Draft20Save");
            Assert.AreEqual(writes + 1, protector.WriteAttempts, "Explicit click must actually request storage, even after autosave.");
            Assert.That(Caption("Draft20Save"), Does.Contain("Сохранено по кнопке"));
            yield return Capture(panel, "02-explicit-save-success-current-viewport.png", "Draft20Save");
            Click("Draft20Games"); UnityEngine.Object.Destroy(root); root = null; yield return null;
            panel = Panel(); yield return null; Click("AutomaticsLocalDraft"); yield return null;
            Assert.AreEqual("СОХРАНИТЬ ЧЕРНОВИК", Caption("Draft20Save"), "A reopened record is not a new explicit Save result.");
            AutomaticsBlueprint saved = Stored();
            Assert.That(saved.modules, Does.Contain("dash").And.Not.Contain("repair"));
            Assert.AreEqual("energy_at_least", saved.cards[0].condition); Assert.AreEqual(5, saved.cards[0].threshold);
            Assert.AreEqual("dash", saved.cards[0].action); Assert.AreEqual("always", saved.cards[1].condition);
            Assert.AreEqual("move", saved.cards[1].action);
            ArrangeVisible(panel, "Draft20Card-0");
            yield return Capture(panel, "03-reopened-program.png", "Draft20Card-0", "Draft20Card-1");
        }

        [UnityTest] public IEnumerator FailedExplicitSaveKeepsOldRecordAndScreenEditsAndRetrySucceeds()
        {
            R1Panel panel = Panel(); yield return null; Click("AutomaticsLocalDraft"); Click("Draft20Save"); yield return null;
            JObject original = (JObject)Feature(Local())!.DeepClone();
            string path = Path.Combine(scratch, "slot-A", AutomaticsDraft20Store.RecordName + R1PlatformSecurity.ProtectedExtension);
            byte[] originalBytes = File.ReadAllBytes(path);
            protector.FailWrites = true; Click("Draft20Module-repair");
            Assert.IsTrue((bool)Field("draft20Unsaved").GetValue(panel)!);
            Assert.AreEqual("СОХРАНИТЬ ЧЕРНОВИК", Caption("Draft20Save"), "A failed autosave must not inherit the old explicit success.");
            ArrangeVisible(panel, "Draft20Save"); Click("Draft20Save");
            Assert.That(Caption("Draft20Save"), Does.Contain("Не удалось сохранить").And.Not.Contain("Сохранено по кнопке"));
            Assert.IsTrue((bool)Field("draft20Unsaved").GetValue(panel)!);
            Assert.That(((AutomaticsBlueprint)Field("draft20Blueprint").GetValue(panel)!).modules, Does.Not.Contain("repair"));
            Assert.IsTrue(JToken.DeepEquals(original, Feature(Local())), "Previous stored record must survive the write failure.");
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(originalBytes));
            yield return Capture(panel, "04-explicit-save-failure-current-viewport.png", "Draft20Save");
            protector.FailWrites = false; Click("Draft20Save");
            Assert.That(Caption("Draft20Save"), Does.Contain("Сохранено по кнопке").And.Not.Contain("Не удалось сохранить"));
            Assert.IsFalse((bool)Field("draft20Unsaved").GetValue(panel)!);
            Assert.That(Stored().modules, Does.Not.Contain("repair"));
            yield return Capture(panel, "05-retry-success-current-viewport.png", "Draft20Save");
            Click("Draft20Games"); Click("AutomaticsLocalDraft");
            Assert.That(Stored().modules, Does.Not.Contain("repair")); AssertOffline(panel);
        }

        [UnityTest] public IEnumerator StaleSaveAndSwapCannotWriteOrConfirmAfterProfileOrViewChange()
        {
            R1Panel panel = Panel(); yield return null; Click("AutomaticsLocalDraft");
            Button oldSave = Button("Draft20Save"), oldSwap = Button("Draft20Swap");
            Field("local").SetValue(panel, Local("B")); Field("slot").SetValue(panel, "B");
            int attempts = protector.WriteAttempts; oldSave.onClick.Invoke(); oldSwap.onClick.Invoke(); yield return null;
            Assert.AreEqual(attempts, protector.WriteAttempts);
            Assert.AreEqual(AutomaticsDraft20State.Empty, new AutomaticsDraft20Store(Local()).Load().State);
            Assert.AreEqual(AutomaticsDraft20State.Empty, new AutomaticsDraft20Store(Local("B")).Load().State);
            Method("ShowAutomaticsDraft20").Invoke(panel, null);
            oldSave.onClick.Invoke(); oldSwap.onClick.Invoke();
            Assert.AreEqual(attempts, protector.WriteAttempts);
            Assert.AreEqual("СОХРАНИТЬ ЧЕРНОВИК", Caption("Draft20Save"));
            Button departedSave = Button("Draft20Save"), departedSwap = Button("Draft20Swap");
            Click("Draft20Games"); departedSave.onClick.Invoke(); departedSwap.onClick.Invoke(); yield return null;
            Assert.AreEqual(attempts, protector.WriteAttempts); Assert.AreEqual("games", panel.CurrentPage);
            Assert.AreEqual(AutomaticsDraft20State.Empty, new AutomaticsDraft20Store(Local("B")).Load().State);
            AssertOffline(panel);
        }

        [UnityTest] public IEnumerator AutosaveDoesNotRetainOrInventExplicitSaveConfirmation()
        {
            R1Panel panel = Panel(); yield return null; Click("AutomaticsLocalDraft"); Click("Draft20Module-repair");
            Assert.AreEqual("СОХРАНИТЬ ЧЕРНОВИК", Caption("Draft20Save"));
            Click("Draft20Save"); Assert.That(Caption("Draft20Save"), Does.Contain("Сохранено по кнопке"));
            Click("Draft20Module-dash");
            Assert.AreEqual("СОХРАНИТЬ ЧЕРНОВИК", Caption("Draft20Save"));
            Assert.IsFalse((bool)Field("draft20Unsaved").GetValue(panel)!);
            Click("Draft20Games"); Click("AutomaticsLocalDraft"); yield return null;
            Assert.AreEqual("СОХРАНИТЬ ЧЕРНОВИК", Caption("Draft20Save"));
            Assert.That(Stored().modules, Does.Contain("dash")); AssertOffline(panel);
        }
    }
}
