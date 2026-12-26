#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.Content;
using Dvoroviki.R1.Presentation;
using Dvoroviki.R1.Wire;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Dvoroviki.R1.Tests
{
    public sealed class ContentPlayflow03Tests
    {
        private static void Set(object target, string name, object? value) =>
            target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(target, value);
        private static object? Call(object target, string name, params object[] args) =>
            target.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(target, args);

        [UnityTest] public IEnumerator PuzzleDraftLabels39DistinguishReadyAndCompletedAtBothTextSizes()
        {
            const string outputRoot = "X:/Workspace/Source/Дворовики/reports/DV-PLAYABLE-C08/BETA01/local-resume39/runtime02/captures";
            Assert.AreEqual("X:/DvorovikiBuilds/dv-ui24-20261113/client24/Assets", Application.dataPath.Replace('\\', '/'));
#if UNITY_EDITOR
            Assert.AreEqual(UnityEditor.BuildTarget.StandaloneWindows64, UnityEditor.EditorUserBuildSettings.activeBuildTarget);
#endif
            string proof = Environment.GetCommandLineArgs().Single(x => x.StartsWith("--mvp-proof-session=", StringComparison.Ordinal)).Substring("--mvp-proof-session=".Length);
            Assert.That(proof, Does.Match("^[a-f0-9]{32}$"));
            Assert.IsFalse(Directory.Exists(outputRoot), "Never overwrite a prior caption capture.");
            Directory.CreateDirectory(outputRoot);
            foreach (float textScale in new[] { 1f, 1.5f })
            {
                using var f = new Fixture();
                R1Puzzle completed = f.Panel.Catalogue.Puzzles.Single(x => x.Id == "PUZ-001");
                R1Puzzle draft = f.Panel.Catalogue.Puzzles.Single(x => x.Id == "PUZ-003");
                f.Local.SavePuzzle(completed.Id, "{\"commands\":[\"R\"]}", true);
                f.Local.SavePuzzle(draft.Id, "{\"commands\":[\"R\"]}", false);
                JObject records = ReadFeature(f.Local, "puzzles")!;
                string saved = records.ToString(), pending = ReadFeature(f.Local, "content-completions-v1")?.ToString() ?? "<absent>";
                Assert.AreEqual(LocalResumeState20.Ready, LocalContentResume20.Puzzle(draft, records[draft.Id]).State);
                Assert.AreEqual(LocalResumeState20.Completed, LocalContentResume20.Puzzle(completed, records[completed.Id]).State);
                f.Panel.Open("puzzles", "A", textScale);
                var cameraHost = new GameObject("PuzzleLabels39Portrait", typeof(Camera)); cameraHost.transform.SetParent(f.Panel.transform, false);
                Camera camera = cameraHost.GetComponent<Camera>(); camera.orthographic = true; camera.orthographicSize = 390;
                camera.aspect = 360f / 780; camera.nearClipPlane = .01f; camera.farClipPlane = 10;
                var texture = new RenderTexture(360, 780, 24, RenderTextureFormat.ARGB32);
                try
                {
                    texture.Create(); camera.targetTexture = texture;
                    Canvas canvas = f.Panel.GetComponentInChildren<Canvas>(true); canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = 1;
                    CanvasScaler scaler = canvas.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize; scaler.scaleFactor = 1;
                    Call(f.Panel, "Layout"); for (int settle = 0; settle < 5; settle++) yield return null;
                    ScrollRect scroll = f.Panel.GetComponentInChildren<ScrollRect>();
                    if (UnityEngine.EventSystems.EventSystem.current == null)
                    {
                        var events = new GameObject("Labels39FocusEvents", typeof(UnityEngine.EventSystems.EventSystem));
                        events.transform.SetParent(f.Panel.transform, false);
                    }
                    foreach (string state in new[] { "overview-ready", "overview-focus-visible", "overview-focus-above", "catalogue-ready", "catalogue-completed" })
                    {
                        if (state == "catalogue-ready") f.Button("BrowsePuzzleCatalog35").onClick.Invoke();
                        for (int settle = 0; settle < 5; settle++) yield return null;
                        bool overview = state.StartsWith("overview-", StringComparison.Ordinal);
                        string id = overview ? "ContinuePuzzle20" : state == "catalogue-ready" ? draft.Id : completed.Id;
                        Button card = f.Button(id);
                        if (state == "overview-focus-above")
                        {
                            scroll.StopMovement(); scroll.verticalNormalizedPosition = 0;
                            for (int settle = 0; settle < 5; settle++) yield return null;
                        }
                        Canvas.ForceUpdateCanvases();
                        JObject beforeGeometry = RevealGeometry39(scroll, (RectTransform)card.transform);
                        float beforeOffset = scroll.content.anchoredPosition.y;
                        float legacyOffset = Mathf.Clamp(-scroll.content.InverseTransformPoint(card.transform.position).y - 16, 0,
                            Mathf.Max(0, scroll.content.rect.height - scroll.viewport.rect.height));
                        if (state != "overview-ready")
                        {
                            // Same selection + Reveal pair as Update's Tab branch; not a simulated Input key event.
                            UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(card.gameObject);
                            Call(f.Panel, "Reveal", card.transform);
                        }
                        for (int settle = 0; settle < 5; settle++) yield return null;
                        Canvas.ForceUpdateCanvases();
                        Text status = card.GetComponentsInChildren<Text>(false).Single(x => x.name == "BookProgress28");
                        Text title = card.GetComponentsInChildren<Text>(false).Single(x => x.name == "Label");
                        string expected = overview ? "Черновик сохранён" : state == "catalogue-ready" ? "Есть черновик · продолжить" : "Решено · можно попрактиковаться";
                        string file = Path.Combine(outputRoot, "text" + Mathf.RoundToInt(textScale * 100) + "-" + state);
                        RenderTexture? previous = RenderTexture.active; var pixels = new Texture2D(360, 780, TextureFormat.RGB24, false);
                        try
                        {
                            camera.Render(); RenderTexture.active = texture; pixels.ReadPixels(new Rect(0, 0, 360, 780), 0, 0); pixels.Apply();
                            byte[] png = pixels.EncodeToPNG(); using (var stream = new FileStream(file + ".png", FileMode.CreateNew)) stream.Write(png, 0, png.Length);
                            string receipt = Newtonsoft.Json.JsonConvert.SerializeObject(new {
                                state, id, expected, actual = status.text, title = title.text, requested_text_scale = textScale,
                                actual_font_size = status.fontSize, allocated_width = status.rectTransform.rect.width,
                                allocated_height = status.rectTransform.rect.height, preferred_height = status.preferredHeight,
                                canvas_width = ((RectTransform)canvas.transform).rect.width, canvas_height = ((RectTransform)canvas.transform).rect.height,
                                saved_records_unchanged = saved == ReadFeature(f.Local, "puzzles")!.ToString(),
                                pending_commands_unchanged = pending == (ReadFeature(f.Local, "content-completions-v1")?.ToString() ?? "<absent>"),
                                pre_focus = beforeGeometry, post_focus = RevealGeometry39(scroll, (RectTransform)card.transform),
                                caption_geometry = RevealGeometry39(scroll, status.rectTransform),
                                legacy_predicted_offset = legacyOffset,
                                legacy_predicted_top = beforeGeometry["target_top"]!.Value<float>() + legacyOffset - beforeOffset,
                                focus_dispatched = state != "overview-ready", selected_id = UnityEngine.EventSystems.EventSystem.current.currentSelectedGameObject?.name,
                                proof_session = proof, synthetic_local_storage = true, network = false, device = false
                            }, Newtonsoft.Json.Formatting.Indented);
                            using var writer = new StreamWriter(new FileStream(file + ".json", FileMode.CreateNew), new System.Text.UTF8Encoding(false)); writer.Write(receipt);
                        }
                        finally { RenderTexture.active = previous; UnityEngine.Object.Destroy(pixels); }
                        // Check the final styled Text, not only the private caption-returning method.
                        Assert.AreEqual(expected, status.text); Assert.AreEqual(Mathf.RoundToInt(12 * textScale), status.fontSize);
                        Assert.That(((RectTransform)canvas.transform).rect.width, Is.EqualTo(360).Within(.5f));
                        Assert.Greater(status.rectTransform.rect.width, 0); Assert.Greater(status.rectTransform.rect.height, 0);
                        Assert.LessOrEqual(status.preferredHeight, status.rectTransform.rect.height + 2, "Complete caption must fit without shrinking the selected font.");
                        var corners = new Vector3[4]; status.rectTransform.GetWorldCorners(corners);
                        foreach (Vector3 corner in corners) Assert.IsTrue(RectTransformUtility.RectangleContainsScreenPoint(scroll.viewport, RectTransformUtility.WorldToScreenPoint(camera, corner), camera), "Caption must be visible after the existing Reveal action.");
                        Assert.IsTrue(card.IsInteractable()); Assert.GreaterOrEqual(((RectTransform)card.transform).rect.height, 48);
                        Assert.AreEqual(state == "catalogue-completed" ? completed.Title : draft.Title, title.text);
                        if (state == "overview-focus-visible")
                        {
                            Assert.That(scroll.content.anchoredPosition.y, Is.EqualTo(beforeOffset).Within(.01f), "Already visible focus must not scroll the card under the header.");
                            Assert.Greater(beforeGeometry["target_top"]!.Value<float>() + legacyOffset - beforeOffset,
                                beforeGeometry["viewport_top"]!.Value<float>(), "Actual centred-pivot geometry must retain the old overscroll witness.");
                        }
                        if (state == "overview-focus-above")
                            Assert.Greater(beforeGeometry["target_top"]!.Value<float>(), beforeGeometry["viewport_top"]!.Value<float>(), "Exercise a real card above the viewport.");
                        if (state != "overview-ready") Assert.AreSame(card.gameObject, UnityEngine.EventSystems.EventSystem.current.currentSelectedGameObject);
                        Assert.That(scroll.content.anchoredPosition.y, Is.InRange(0f, Mathf.Max(0, scroll.content.rect.height - scroll.viewport.rect.height)));
                        if (overview)
                        {
                            Assert.AreEqual(1, f.Buttons().Count(x => x.name == "ContinuePuzzle20"));
                            Assert.AreEqual("Продолжить", card.GetComponentsInChildren<Text>(false).Single(x => x.name == "BookCardAction28").text);
                        }
                        else Assert.IsFalse(f.Buttons().Any(x => x.name == "ContinuePuzzle20"));
                        Assert.IsFalse(f.Local.PuzzleSolved(draft.Id)); Assert.IsTrue(f.Local.PuzzleSolved(completed.Id));
                        Assert.AreEqual(saved, ReadFeature(f.Local, "puzzles")!.ToString(), "Viewing labels must not mutate saved answers or completion.");
                        Assert.AreEqual(pending, ReadFeature(f.Local, "content-completions-v1")?.ToString() ?? "<absent>", "Viewing labels must not create a reward command.");
                    }
                }
                finally { camera.targetTexture = null; texture.Release(); UnityEngine.Object.DestroyImmediate(texture); }
            }
        }

        private static JObject RevealGeometry39(ScrollRect scroll, RectTransform target)
        {
            var corners = new Vector3[4]; target.GetWorldCorners(corners);
            Vector3[] local = corners.Select(x => scroll.viewport.InverseTransformPoint(x)).ToArray();
            return new JObject {
                ["target_left"] = local.Min(x => x.x), ["target_right"] = local.Max(x => x.x),
                ["target_bottom"] = local.Min(x => x.y), ["target_top"] = local.Max(x => x.y),
                ["viewport_left"] = scroll.viewport.rect.xMin, ["viewport_right"] = scroll.viewport.rect.xMax,
                ["viewport_bottom"] = scroll.viewport.rect.yMin, ["viewport_top"] = scroll.viewport.rect.yMax,
                ["content_height"] = scroll.content.rect.height, ["offset_y"] = scroll.content.anchoredPosition.y,
                ["scroll_limit"] = Mathf.Max(0, scroll.content.rect.height - scroll.viewport.rect.height),
                ["pivot_x"] = target.pivot.x, ["pivot_y"] = target.pivot.y
            };
        }

        [UnityTest] public IEnumerator Reveal39BoundsClampAndOversizedTargets()
        {
            const string output = "X:/Workspace/Source/Дворовики/reports/DV-PLAYABLE-C08/BETA01/local-resume39/runtime02/reveal-bounds.json";
            Assert.IsFalse(File.Exists(output));
            using var f = new Fixture(); f.Panel.Open("puzzles", "A", 1);
            for (int settle = 0; settle < 5; settle++) yield return null;
            ScrollRect scroll = f.Panel.GetComponentInChildren<ScrollRect>();
            // Fixed geometry lives only inside this synthetic fixture. Invoke the real production Reveal.
            Set(f.Panel, "page", "reveal39-fixture");
            scroll.content.GetComponent<VerticalLayoutGroup>().enabled = false;
            scroll.content.GetComponent<ContentSizeFitter>().enabled = false;
            foreach (Transform child in scroll.content) child.gameObject.SetActive(false);
            var host = new GameObject("Reveal39Target", typeof(RectTransform)); host.transform.SetParent(scroll.content, false);
            RectTransform target = host.GetComponent<RectTransform>(); target.anchorMin = target.anchorMax = new Vector2(.5f, 1);
            target.pivot = new Vector2(.5f, .5f);
            var rows = new JArray();
            try
            {
                float height = scroll.viewport.rect.height;
                Assert.Greater(height, 100);
                var cases = new[] {
                    new { Name = "visible-centred", Content = height * 3, Top = 30f, Height = 50f, Offset = 0f, Expected = 0f },
                    new { Name = "below", Content = height * 3, Top = height + 40, Height = 50f, Offset = 0f, Expected = 106f },
                    new { Name = "above", Content = height * 3, Top = 30f, Height = 50f, Offset = 150f, Expected = 14f },
                    new { Name = "oversized", Content = height * 3, Top = 100f, Height = height + 100, Offset = 0f, Expected = 100f },
                    new { Name = "bottom-clamp", Content = height * 3, Top = height * 3 - 50, Height = 50f, Offset = 0f, Expected = height * 2 },
                    new { Name = "content-fits", Content = height / 2, Top = 20f, Height = 50f, Offset = 0f, Expected = 0f }
                };
                foreach (var sample in cases)
                {
                    scroll.StopMovement(); scroll.content.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, sample.Content);
                    scroll.content.anchoredPosition = new Vector2(0, sample.Offset);
                    target.sizeDelta = new Vector2(80, sample.Height); target.anchoredPosition = new Vector2(0, -sample.Top - sample.Height / 2);
                    Canvas.ForceUpdateCanvases(); JObject before = RevealGeometry39(scroll, target);
                    Call(f.Panel, "Reveal", target); Canvas.ForceUpdateCanvases(); JObject after = RevealGeometry39(scroll, target);
                    rows.Add(new JObject { ["case"] = sample.Name, ["before"] = before, ["after"] = after, ["expected_offset"] = sample.Expected });
                    TestContext.WriteLine(rows.Last!.ToString());
                    Assert.That(scroll.content.anchoredPosition.y, Is.EqualTo(sample.Expected).Within(.05f), sample.Name);
                    Assert.That(scroll.content.anchoredPosition.y, Is.InRange(0f, Mathf.Max(0, sample.Content - height)));
                    if (sample.Name == "oversized") Assert.That(after["target_top"]!.Value<float>(), Is.EqualTo(after["viewport_top"]!.Value<float>()).Within(.05f));
                    else
                    {
                        Assert.LessOrEqual(after["target_top"]!.Value<float>(), after["viewport_top"]!.Value<float>() + .05f);
                        Assert.GreaterOrEqual(after["target_bottom"]!.Value<float>(), after["viewport_bottom"]!.Value<float>() - .05f);
                    }
                    float stable = scroll.content.anchoredPosition.y;
                    Call(f.Panel, "Reveal", target); Assert.That(scroll.content.anchoredPosition.y, Is.EqualTo(stable).Within(.05f), "Repeated focus must be stable.");
                }
                // The Back button is outside scroll content and must remain ignored.
                float unchanged = scroll.content.anchoredPosition.y; Call(f.Panel, "Reveal", f.Button("Back").transform);
                Assert.AreEqual(unchanged, scroll.content.anchoredPosition.y);
            }
            finally
            {
                Directory.CreateDirectory(Path.GetDirectoryName(output)!);
                using var writer = new StreamWriter(new FileStream(output, FileMode.CreateNew), new System.Text.UTF8Encoding(false)); writer.Write(rows.ToString());
            }
        }

        [UnityTest] public IEnumerator CatalogueFiltersKeepSolvedAndDraftItemsAvailableAndIgnoreRemovedCards()
        {
            const string outputRoot = "X:/Workspace/Source/Дворовики/reports/DV-PLAYABLE-C08/BETA01/beta33-home-idle/latency35/combined01/runtime/catalog";
            Assert.AreEqual("X:/DvorovikiBuilds/dv-ui24-20261113/client24/Assets", Application.dataPath.Replace('\\', '/'));
#if UNITY_EDITOR
            Assert.AreEqual(UnityEditor.BuildTarget.StandaloneWindows64, UnityEditor.EditorUserBuildSettings.activeBuildTarget);
#endif
            string[] sessions = Environment.GetCommandLineArgs().Where(x => x.StartsWith("--mvp-proof-session=", StringComparison.Ordinal)).ToArray();
            Assert.AreEqual(1, sessions.Length, "The existing combined runner must bind one fresh proof session.");
            string proofSession = sessions.Single().Substring("--mvp-proof-session=".Length);
            Assert.That(proofSession, Does.Match("^[a-f0-9]{32}$"));
            Assert.IsFalse(Directory.Exists(outputRoot), "Fresh capture root only; never overwrite an earlier receipt.");
            Directory.CreateDirectory(outputRoot); int captures35 = 0;
            foreach (float textScale in new[] { 1f, 1.5f })
            {
                using var f = new Fixture();
                R1Puzzle selected = f.Panel.Catalogue.Puzzles.First(x => x.Type == "route" && x.Difficulty == "intro");
                R1Puzzle resumeItem = f.Panel.Catalogue.Puzzles.Single(x => x.Id == "PUZ-003");
                R1Puzzle fourth = f.Panel.Catalogue.Puzzles.Single(x => x.Id == "PUZ-004");
                f.Local.SavePuzzle(selected.Id, "{\"commands\":[\"R\"]}", true);
                f.Local.SavePuzzle(resumeItem.Id, "{\"commands\":[\"R\"]}", false);
                string savedPuzzles = ReadFeature(f.Local, "puzzles")!.ToString();
                f.Panel.Open("puzzles", "A", textScale);
                var cameraHost = new GameObject("Catalogue35Portrait", typeof(Camera)); cameraHost.transform.SetParent(f.Panel.transform, false);
                Camera camera = cameraHost.GetComponent<Camera>(); camera.orthographic = true; camera.orthographicSize = 390;
                camera.aspect = 360f / 780; camera.nearClipPlane = .01f; camera.farClipPlane = 10;
                var texture = new RenderTexture(360, 780, 24, RenderTextureFormat.ARGB32);
                try
                {
                    texture.Create(); camera.targetTexture = texture;
                    Canvas canvas = f.Panel.GetComponentInChildren<Canvas>(true); canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = 1;
                    CanvasScaler scaler = canvas.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize; scaler.scaleFactor = 1;
                    Call(f.Panel, "Layout"); for (int settle = 0; settle < 5; settle++) yield return null;
                    Button type = f.Button("PuzzleType-route"), browse = f.Button("BrowsePuzzleCatalog35");
                    string[] expected = f.Panel.Catalogue.Puzzles.Where(x => x.Type == "route" && x.Difficulty == "intro").Select(x => x.Id).OrderBy(x => x).ToArray();
                    ScrollRect body = f.Panel.GetComponentInChildren<ScrollRect>(); R1Puzzle? opened = null;
                    string folder = Path.Combine(outputRoot, "360x780-text" + Mathf.RoundToInt(textScale * 100)); Directory.CreateDirectory(folder);
                    foreach (string state35 in new[] { "01-overview", "02-full-list", "03-opened-Route4" })
                    {
                        if (state35 == "02-full-list") browse.onClick.Invoke();
                        else if (state35 == "03-opened-Route4")
                        {
                            Call(f.Panel, "Reveal", f.Button(fourth.Id).transform);
                            for (int settle = 0; settle < 5; settle++) yield return null;
                            Assert.IsTrue(RectTransformUtility.RectangleContainsScreenPoint(body.viewport, RectTransformUtility.WorldToScreenPoint(camera, f.Button(fourth.Id).transform.position), camera), "Route4 must be reachable through its real catalogue card.");
                            f.Button(fourth.Id).onClick.Invoke();
                            for (int wait = 0; wait < 300 && (f.Panel.Busy || f.Panel.CurrentPage != "puzzle"); wait++) yield return null;
                        }
                        for (int settle = 0; settle < 5; settle++) yield return null;
                        // Existing project Capture contract: real full Canvas camera/RT/ReadPixels; capture itself never scrolls or repairs layout.
                        RenderTexture? previous = RenderTexture.active; var pixels = new Texture2D(360, 780, TextureFormat.RGB24, false);
                        int colors35 = 0;
                        try
                        {
                            camera.Render(); RenderTexture.active = texture; pixels.ReadPixels(new Rect(0, 0, 360, 780), 0, 0); pixels.Apply();
                            colors35 = pixels.GetPixels32().Select(color => ((int)color.r << 16) | ((int)color.g << 8) | color.b).Distinct().Take(65).Count();
                            byte[] bytes = pixels.EncodeToPNG();
                            using var sha35 = System.Security.Cryptography.SHA256.Create();
                            string imageSha35 = BitConverter.ToString(sha35.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
                            using (var file = new FileStream(Path.Combine(folder, state35 + ".png"), FileMode.CreateNew, FileAccess.Write, FileShare.None)) file.Write(bytes, 0, bytes.Length);
                            Rect canvasRect35 = ((RectTransform)canvas.transform).rect, viewport35 = body.viewport.rect;
                            R1Puzzle? actualOpened35 = (R1Puzzle?)typeof(R1Panel).GetField("puzzle", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(f.Panel);
                            string receipt35 = Newtonsoft.Json.JsonConvert.SerializeObject(new {
                                state = state35, page = f.Panel.CurrentPage, width = 360, height = 780,
                                requested_global_text = textScale, actual_global_text = (float)typeof(R1Panel).GetField("scale", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(f.Panel)!, canvas_scale = canvas.scaleFactor,
                                canvas_logical = new { canvasRect35.x, canvasRect35.y, canvasRect35.width, canvasRect35.height },
                                viewport_local = new { viewport35.x, viewport35.y, viewport35.width, viewport35.height },
                                scroll_offset = new { x = body.content.anchoredPosition.x, y = body.content.anchoredPosition.y },
                                continue_cards = f.Buttons().Count(x => x.name == "ContinuePuzzle20"),
                                current_catalogue = f.Buttons().Where(x => x.name.StartsWith("PUZ-", StringComparison.Ordinal)).Select(x => {
                                    Text label35 = x.GetComponentsInChildren<Text>(false).Single(t => t.name == "Label");
                                    Vector2 screen35 = RectTransformUtility.WorldToScreenPoint(camera, x.transform.position);
                                    return new { id = x.name, title = label35.text, font_size = label35.fontSize, preferred_height = label35.preferredHeight,
                                        allocated_width = label35.rectTransform.rect.width, allocated_height = label35.rectTransform.rect.height,
                                        screen_center = new { x = screen35.x, y = screen35.y }, active = x.gameObject.activeInHierarchy, interactable = x.IsInteractable() }; }),
                                headings = f.Panel.GetComponentsInChildren<Text>(false).Where(x => x.name == "PuzzleCatalogHeading35").Select(x => x.text),
                                opened_id = actualOpened35?.Id, opened_title = actualOpened35?.Title,
                                previous_puzzle_records_unchanged = savedPuzzles == ReadFeature(f.Local, "puzzles")!.ToString(),
                                source = "actual production Canvas/camera/RenderTexture/ReadPixels", bytes = bytes.Length, sha256 = imageSha35,
                                distinct_colors_capped_at65 = colors35, proof_session = proofSession,
                                viewport_moved_by_capture = false, synthetic_local_storage = true, network = false, device = false, visual_acceptance = "PENDING",
                                full_list_may_extend_below_viewport = true, layout_checks = "after writing; see NUnit; no snapshot substitutes for opening the real Route4 card"
                            }, Newtonsoft.Json.Formatting.Indented);
                            using (var file = new FileStream(Path.Combine(folder, state35 + ".json"), FileMode.CreateNew, FileAccess.Write, FileShare.None))
                            using (var writer = new StreamWriter(file, new System.Text.UTF8Encoding(false))) writer.Write(receipt35);
                            captures35++;
                        }
                        finally { RenderTexture.active = previous; UnityEngine.Object.Destroy(pixels); }
                        Assert.Greater(colors35, 64, "Save the actual negative frame too before checking the rendered UI.");
                        Assert.That(((RectTransform)canvas.transform).rect.width, Is.EqualTo(360).Within(.5f));
                        if (state35 == "01-overview")
                        {
                            Assert.IsFalse(f.Buttons().Any(x => x.name.StartsWith("PUZ-", StringComparison.Ordinal)));
                            Assert.AreEqual(1, f.Buttons().Count(x => x.name == "ContinuePuzzle20"), "A last-saved continue card is not the full catalogue.");
                            Assert.AreEqual(resumeItem.Title, f.Button("ContinuePuzzle20").GetComponentsInChildren<Text>(false).Single(x => x.name == "Label").text);
                            Assert.That(browse.transform.Find("Label").GetComponent<Text>().text, Does.Contain("Выбрать другую задачу").And.Contain("Знакомство"));
                        }
                        else if (state35 == "02-full-list")
                        {
                            Assert.IsFalse(f.Buttons().Any(x => x.name == "ContinuePuzzle20"), "The selected full list must not be presented as a single continue card.");
                            Assert.That(expected, Is.EqualTo(new[] { "PUZ-001", "PUZ-002", "PUZ-003", "PUZ-004" }));
                            Assert.That(f.Buttons().Where(x => x.name.StartsWith("PUZ-", StringComparison.Ordinal)).Select(x => x.name).OrderBy(x => x), Is.EqualTo(expected));
                            Text listTitle = f.Panel.GetComponentsInChildren<Text>(false).Single(x => x.name == "PuzzleCatalogHeading35");
                            Assert.That(listTitle.text, Does.Contain("Маршруты Глифа").And.Contain("Знакомство").And.Contain("задач: 4"));
                            Assert.Less(listTitle.transform.GetSiblingIndex(), f.Button(fourth.Id).transform.parent.GetSiblingIndex());
                            foreach (string id in expected)
                            {
                                Button card = f.Button(id); Text label = card.GetComponentsInChildren<Text>(false).Single(x => x.name == "Label");
                                Assert.AreEqual(f.Panel.Catalogue.Puzzles.Single(x => x.Id == id).Title, label.text);
                                Assert.IsTrue(card.IsInteractable()); Assert.LessOrEqual(label.preferredHeight, label.rectTransform.rect.height + 2);
                            }
                            type.onClick.Invoke(); browse.onClick.Invoke(); // Removed views remain inert.
                            Assert.That(f.Buttons().Where(x => x.name.StartsWith("PUZ-", StringComparison.Ordinal)).Select(x => x.name).OrderBy(x => x), Is.EqualTo(expected));
                            Assert.AreEqual(savedPuzzles, ReadFeature(f.Local, "puzzles")!.ToString(), "Browsing must not solve, reset or replace any old draft.");
                        }
                        else
                        {
                            Assert.AreEqual("puzzle", f.Panel.CurrentPage); Assert.IsFalse(f.Panel.Busy);
                            opened = (R1Puzzle)typeof(R1Panel).GetField("puzzle", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(f.Panel)!;
                            Assert.AreEqual(fourth.Id, opened.Id); Assert.AreEqual(fourth.Title, opened.Title); Assert.IsFalse(f.Local.PuzzleSolved(fourth.Id));
                            Assert.AreEqual(savedPuzzles, ReadFeature(f.Local, "puzzles")!.ToString(), "Opening Route4 is not a solution, reward or saved-answer reset.");
                        }
                    }
                    f.Button("PuzzleCatalogue").onClick.Invoke(); for (int settle = 0; settle < 5; settle++) yield return null;
                    Assert.That(f.Buttons().Where(x => x.name.StartsWith("PUZ-", StringComparison.Ordinal)).Select(x => x.name).OrderBy(x => x), Is.EqualTo(expected));
                    f.Button("PuzzleDifficulties").onClick.Invoke(); for (int settle = 0; settle < 5; settle++) yield return null;
                    f.Button("PuzzleDifficulty-practice").onClick.Invoke(); for (int settle = 0; settle < 5; settle++) yield return null;
                    string[] practice = f.Panel.Catalogue.Puzzles.Where(x => x.Type == "route" && x.Difficulty == "practice").Select(x => x.Id).OrderBy(x => x).ToArray();
                    Assert.That(f.Buttons().Where(x => x.name.StartsWith("PUZ-", StringComparison.Ordinal)).Select(x => x.name).OrderBy(x => x), Is.EqualTo(practice));
                    Assert.AreEqual(savedPuzzles, ReadFeature(f.Local, "puzzles")!.ToString());
                    Assert.IsTrue(f.Local.PuzzleSolved(selected.Id)); Assert.That(f.Local.SavedPuzzleAnswer(selected.Id), Does.Contain("R"));
                    TestContext.WriteLine($"Catalogue35 physicalRT={texture.width}x{texture.height} actualCanvas={((RectTransform)canvas.transform).rect.width:R}x{((RectTransform)canvas.transform).rect.height:R} global={textScale:R} routeIntro={string.Join(",", expected)} opened={opened!.Id} oldPuzzleRecordsUnchanged=true");
                }
                finally { camera.targetTexture = null; texture.Release(); UnityEngine.Object.DestroyImmediate(texture); }
            }
            Assert.AreEqual(6, captures35, "Overview/full-list/openedRoute4 at100/150 must have six immutable PNG and matching receipts.");
        }

        [UnityTest] public IEnumerator StoryChoiceContinuesOnlyMatchingBookmarkAndDoesNotChangeOtherPresentationUntilOpened()
        {
            using var f = new Fixture();
            R1Story story = f.Panel.Catalogue.Stories.First(); var presentation = story.Presentations[0];
            f.Local.SaveReading(story.Id, story.Family, presentation.Id, 1, false);
            f.Panel.Open("stories", "A", 1.5f);
            f.Button(story.Id).onClick.Invoke();
            Assert.AreEqual(1, f.Local.ReadingPage(story.Id, presentation.Id, presentation.Pages.Count));
            f.Button(story.Id + "-0").onClick.Invoke();
            for (int i = 0; i < 20 && f.Panel.Busy; i++) yield return null;
            Assert.AreEqual("story-page", f.Panel.CurrentPage);
            Assert.AreEqual(1, f.Local.ReadingPage(story.Id, presentation.Id, presentation.Pages.Count));
            f.Button("ReadingCatalogue").onClick.Invoke();
            f.Button(story.Id).onClick.Invoke();
            f.Button(story.Id + "-1").onClick.Invoke();
            for (int i = 0; i < 20 && f.Panel.Busy; i++) yield return null;
            Assert.AreEqual(0, f.Local.ReadingPage(story.Id, story.Presentations[1].Id, story.Presentations[1].Pages.Count));
            Assert.AreEqual(story.Presentations[1].Id, ReadFeature(f.Local, "reading")![story.Id]!["presentation"]!.Value<string>());
        }

        [UnityTest] public IEnumerator EveningResultHasOneExitThenOrdinaryCatalogueRestoresHeaderAndPendingRecovery()
        {
            using var f = new Fixture();
            R1Story story = f.Panel.Catalogue.Stories.First(); var presentation = story.Presentations[0];
            var journal = new R1ContentCompletionJournal(f.Local, Fixture.ProfileKey);
            var codec = new WireCodec(Resources.Load<TextAsset>(WireContractPin.ResourceName).bytes);
            var pending = journal.GetOrCreate("story", story.Id,
                new Ticket { ticket_id = "22222222-2222-4222-8222-222222222222", kind = "story", content_id = story.Id, revision = 1 },
                id => codec.Encode(new Completion { command_id = id, event_id = id, expected_revision = 1,
                    ticket_id = "22222222-2222-4222-8222-222222222222", kind = "story",
                    answer = new StoryAnswer { answer_id = presentation.FactualOptions.First(x => x.Correct).Id, presented_page_ids = presentation.Pages.Select(x => x.Id).ToArray() } }));
            string before = ReadFeature(f.Local, "content-completions-v1")!.ToString();
            f.Panel.Open("stories", "A", 1);
            Set(f.Panel, "story", story); Set(f.Panel, "presentation", presentation);
            Set(f.Panel, "storyPage", presentation.Pages.Count - 1); Set(f.Panel, "evening", true);
            Set(f.Panel, "factualAnswer", presentation.FactualOptions.First(x => x.Correct).Id);
            ((List<string>)typeof(R1Panel).GetField("presented", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(f.Panel)!)
                .AddRange(presentation.Pages.Select(x => x.Id));
            // No credentials: real FinishStory performs only the existing local bookmark write.
            Task finish = (Task)Call(f.Panel, "FinishStory")!;
            while (!finish.IsCompleted) yield return null;
            if (finish.IsFaulted) throw finish.Exception!;
            Assert.IsTrue(f.Local.StoryCompleted(story.Id));
            Assert.That(f.Buttons().Select(x => x.name), Is.EqualTo(new[] { "UntilTomorrow" }));
            Assert.AreEqual(before, ReadFeature(f.Local, "content-completions-v1")!.ToString());
            f.Button("UntilTomorrow").onClick.Invoke(); Assert.IsFalse(f.Panel.IsOpen);
            f.Panel.Open("stories", "A", 1);
            Assert.IsTrue(f.Button("Back").gameObject.activeInHierarchy);
            // Synthetic session is read-only UI input; no API/authority is constructed or called.
            Set(f.Panel, "credentials", R1Credentials.FromSession(new Session { access_token = "synthetic-ui-only", token_type = "Bearer",
                profile_key = Fixture.ProfileKey, purpose = "profile_login", fixture_only = true, age_policy_state = "unknown", expires_utc = DateTimeOffset.UtcNow.AddMinutes(5).ToString("o") }));
            f.Button(story.Id).onClick.Invoke();
            Assert.IsNotNull(f.Button("Pending-story-" + story.Id));
            Assert.AreEqual(pending.EventId, journal.Pending("story", story.Id)!.EventId);
            Assert.AreEqual(before, ReadFeature(f.Local, "content-completions-v1")!.ToString());
        }

        [UnityTest] public IEnumerator Finish25ReaderKeepsFullTextBookmarkAndOriginalFooterAtBothSizes()
        {
            // Batch mode may ignore Screen.SetResolution (RUN03 stayed640x480). Bind the requested actual portrait Canvas instead.
            var viewportTextures = new List<RenderTexture>();
            try
            {
                foreach (int width in new[] { 360, 412 })
                foreach (float textScale in new[] { 1f, 1.5f })
                {
                    using var f = new Fixture();
                    R1Story item = f.Panel.Catalogue.Stories.First(); var variant = item.Presentations[0];
                    f.Local.SaveReadingPreferences20(100, false);
                    f.Local.SaveReading(item.Id, item.Family, variant.Id, 1, false);
                    f.Panel.Open("stories", "A", textScale);
                    int height = width == 360 ? 780 : 915;
                    var cameraHost = new GameObject("ReaderPortraitViewport29", typeof(Camera));
                    cameraHost.transform.SetParent(f.Panel.transform, false);
                    Camera viewportCamera = cameraHost.GetComponent<Camera>();
                    viewportCamera.orthographic = true; viewportCamera.orthographicSize = height / 2f; viewportCamera.aspect = width / (float)height;
                    viewportCamera.nearClipPlane = .01f; viewportCamera.farClipPlane = 10;
                    var viewportTexture = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
                    viewportTextures.Add(viewportTexture); viewportTexture.Create(); viewportCamera.targetTexture = viewportTexture;
                    Canvas viewportCanvas = f.Panel.GetComponentInChildren<Canvas>(true);
                    viewportCanvas.renderMode = RenderMode.ScreenSpaceCamera; viewportCanvas.worldCamera = viewportCamera; viewportCanvas.planeDistance = 1;
                    CanvasScaler viewportScaler = viewportCanvas.GetComponent<CanvasScaler>();
                    viewportScaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize; viewportScaler.scaleFactor = width / 360f;
                    Call(f.Panel, "Layout"); Canvas.ForceUpdateCanvases();
                    Rect actualCanvas = ((RectTransform)viewportCanvas.transform).rect;
                    TestContext.WriteLine($"Reader actualRT={viewportTexture.width}x{viewportTexture.height} nativeScreen={Screen.width}x{Screen.height} actualCanvas={actualCanvas.width:R}x{actualCanvas.height:R}");
                    Assert.That(actualCanvas.width, Is.EqualTo(360).Within(.5f), "Use the actual requested portrait viewport.");
                    Assert.That(actualCanvas.height, Is.EqualTo(height * 360f / width).Within(.5f));
                    for (int i = 0; i < 5; i++) yield return null;
                    Text card = f.Button("ContinueStory20").GetComponentsInChildren<Text>(false).Single(x => x.name == "Label");
                    Assert.AreEqual(Mathf.RoundToInt(22 * textScale), card.fontSize);
                    Assert.AreEqual(item.Title, card.text);
                    Assert.That(f.Button("ContinueStory20").GetComponentsInChildren<Text>(false).Single(x => x.name == "BookProgress28").text, Does.Not.Contain("без сетевой награды"));
                    Assert.LessOrEqual(card.preferredHeight, card.rectTransform.rect.height + 2);
                    f.Button("ContinueStory20").onClick.Invoke();
                    for (int i = 0; i < 5; i++) yield return null;
                    Canvas.ForceUpdateCanvases();
                    Text body = f.Panel.GetComponentsInChildren<Text>(false).Single(x => x.name == "ReadingStoryBody20");
                    Assert.AreEqual(variant.Pages[1].Text, body.text, "Exact content bytes must survive paper styling.");
                    Assert.IsNull(body.GetComponent<LayoutElement>(), "Keep native Text preferred height.");
                    Assert.AreEqual(Mathf.RoundToInt(18 * textScale), body.fontSize);
                    Assert.AreEqual(1.55f, body.lineSpacing, .001f);
                    Text heading=(Text)typeof(R1Panel).GetField("heading",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(f.Panel)!;
                    Assert.AreEqual(item.Title,heading.text);Assert.AreEqual(Mathf.RoundToInt(18*textScale),heading.fontSize);
                    Assert.IsTrue(heading.gameObject.activeInHierarchy);
                    RectTransform controls=f.Panel.GetComponentsInChildren<RectTransform>(false).Single(x=>x.name=="ReadingSizeControls29");
                    Assert.AreEqual("SafeArea",controls.parent.name);Assert.IsFalse(controls.IsChildOf(f.Panel.GetComponentInChildren<ScrollRect>().content));
                    Assert.AreEqual(2,controls.GetComponentsInChildren<Button>(false).Length);
                    Assert.That(controls.GetComponentsInChildren<Text>(false).Single(x=>x.name=="BookMode28").text,Is.EqualTo("2 / "+variant.Pages.Count));
                    Assert.IsTrue(controls.GetComponentsInChildren<Text>(false).Any(x=>x.name=="ReadingOffline31" && x.text=="Без сети"));
                    Assert.IsFalse(f.Panel.GetComponentsInChildren<Text>(false).Any(x=>x.text.Contains("чтение без сети и награды")));

                    Assert.LessOrEqual(body.preferredHeight, body.rectTransform.rect.height + 2);
                    ScrollRect scroll = f.Panel.GetComponentInChildren<ScrollRect>();
                    Button next = f.Button("StoryNext");
                    Assert.IsFalse(next.transform.IsChildOf(scroll.content));
                    Assert.AreEqual("ReadingPager25", next.transform.parent.name);
                    RectTransform footer = (RectTransform)next.transform.parent.parent;
                    // CalculateRelativeRectTransformBounds includes every scrolling descendant, not the clipping rectangle.
                    var viewCorners = new Vector3[4]; var footerCorners = new Vector3[4];
                    scroll.viewport.GetWorldCorners(viewCorners); footer.GetWorldCorners(footerCorners);
                    Bounds viewBounds = new Bounds(footer.parent.InverseTransformPoint(viewCorners[0]), Vector3.zero);
                    Bounds footerBounds = new Bounds(footer.parent.InverseTransformPoint(footerCorners[0]), Vector3.zero);
                    for (int corner = 1; corner < 4; corner++)
                    {
                        viewBounds.Encapsulate(footer.parent.InverseTransformPoint(viewCorners[corner]));
                        footerBounds.Encapsulate(footer.parent.InverseTransformPoint(footerCorners[corner]));
                    }
                    TestContext.WriteLine($"ReaderFooter actualRT={viewportTexture.width}x{viewportTexture.height} canvas={((RectTransform)viewportCanvas.transform).rect.width:R}x{((RectTransform)viewportCanvas.transform).rect.height:R} scale={textScale:R} viewportMinY={viewBounds.min.y:R} footerMaxY={footerBounds.max.y:R} viewportCorners=({viewCorners[0].x:R},{viewCorners[0].y:R})..({viewCorners[2].x:R},{viewCorners[2].y:R}) footerCorners=({footerCorners[0].x:R},{footerCorners[0].y:R})..({footerCorners[2].x:R},{footerCorners[2].y:R})");
                    Assert.Greater(scroll.viewport.rect.height, 0, "Portrait reader must have a positive clipping height.");
                    Assert.GreaterOrEqual(viewBounds.min.y, footerBounds.max.y + 6, "Footer must not cover story text.");
                    foreach (Button button in footer.GetComponentsInChildren<Button>(false))
                    {
                        Text label = button.transform.Find("Label").GetComponent<Text>();
                        Assert.LessOrEqual(label.preferredHeight, label.rectTransform.rect.height + 2, button.name);
                    }
                    var oldNext = next.onClick;
                    string saved = ReadFeature(f.Local, "reading")!.ToString();
                    f.Button("ReadingCatalogue").onClick.Invoke();
                    for (int i = 0; i < 5; i++) yield return null;
                    oldNext.Invoke();
                    Assert.AreEqual("stories", f.Panel.CurrentPage, "Removed sticky controls retain their stale-view guard.");
                    Assert.AreEqual(saved, ReadFeature(f.Local, "reading")!.ToString());
                    Assert.IsFalse(f.Panel.GetComponentsInChildren<RectTransform>(false).Any(x => x.name == "ReadingFooter25"));
                }
            }
            finally
            {
                foreach (RenderTexture texture in viewportTextures)
                { texture.Release(); UnityEngine.Object.DestroyImmediate(texture); }
            }
        }

        [UnityTest] public IEnumerator Finish25HelpFitsActualControllerOutcomeAndRetainsDirectionControls()
        {
            foreach (float textScale in new[] { 1f, 1.5f })
            {
                using var f = new Fixture();
                R1Puzzle item = f.Panel.Catalogue.Puzzles.First(x => x.Type == "route" && x.Difficulty == "intro");
                f.Panel.Open("puzzles", "A", textScale);
                f.Button("PuzzleType-route").onClick.Invoke();
                f.Button("PuzzleDifficulty-intro").onClick.Invoke();
                f.Button(item.Id).onClick.Invoke();
                for (int i = 0; i < 5 || f.Panel.Busy; i++) { Assert.Less(i, 300); yield return null; }
                f.Button("Hint").onClick.Invoke();
                for (int i = 0; i < 5 || f.Panel.Busy; i++) { Assert.Less(i, 300); yield return null; }
                Assert.AreEqual(1, PuzzleHelp21.Read(ReadFeature(f.Local, "puzzles")![item.Id]).Hints);
                Text outcome = f.Panel.GetComponentsInChildren<Text>(false).Single(x => x.name == "ContentOutcome");
                Assert.IsNotEmpty(outcome.text);
                Assert.AreEqual(Mathf.RoundToInt(18 * textScale), outcome.fontSize);
                Assert.LessOrEqual(outcome.preferredHeight, outcome.rectTransform.rect.height + 2);
                string help = outcome.text;
                f.Button("CheckPuzzle").onClick.Invoke();
                for (int i = 0; i < 5 || f.Panel.Busy; i++) { Assert.Less(i, 300); yield return null; }
                outcome = f.Panel.GetComponentsInChildren<Text>(false).Single(x => x.name == "ContentOutcome");
                Assert.AreNotEqual(help, outcome.text, "Show the controller's new outcome, not cached help.");
                Assert.LessOrEqual(outcome.preferredHeight, outcome.rectTransform.rect.height + 2);
                foreach (string id in new[] { "RouteU", "RouteR", "RouteD", "RouteL", "CheckPuzzle", "HintRead21-1", "PuzzleCatalogue" })
                    Assert.IsTrue(f.Button(id).IsInteractable(), id);
            }
        }

        [UnityTest] public IEnumerator Finish25ProgramHierarchyFitsWithoutInventingExplicitSaveSuccess()
        {
            foreach (float textScale in new[] { 1f, 1.5f })
            {
                using var f = new Fixture(); f.Panel.Open("games", "A", textScale);
                f.Button("AutomaticsLocalDraft").onClick.Invoke();
                for (int i = 0; i < 5; i++) yield return null;
                for (int i = 0; i < 2; i++)
                {
                    Button card = f.Button("Draft20Card-" + i);
                    Text body = card.transform.Find("Label").GetComponent<Text>();
                    Text number = card.transform.Find("ProgramOrder07").GetComponent<Text>();
                    Image badge = card.transform.Find("ProgramOrderBadge07").GetComponent<Image>();
                    Assert.AreEqual((i + 1).ToString(), number.text);
                    Assert.AreEqual(Mathf.RoundToInt(24 * textScale), number.fontSize);
                    Assert.That(body.text, Does.Contain("<size=" + Mathf.RoundToInt(11 * textScale) + ">")
                        .And.Contain("<size=" + Mathf.RoundToInt(17 * textScale) + "><b><color=#145AD1>→ "));
                    Assert.LessOrEqual(body.preferredHeight, body.rectTransform.rect.height + 2);
                    Assert.LessOrEqual(number.preferredHeight, number.rectTransform.rect.height + 2);
                    Assert.IsFalse(badge.raycastTarget); Assert.IsFalse(number.raycastTarget);
                    RectTransform rect = (RectTransform)card.transform;
                    Assert.GreaterOrEqual(rect.rect.height, textScale > 1.25f ? 84 : 57);
                }
                Assert.AreEqual("СОХРАНИТЬ РОБОТА", f.Button("Draft20Save").transform.Find("Label").GetComponent<Text>().text);
            }
        }

        [UnityTest] public IEnumerator Polish28BookShelfKeepsRealContinueArtMapAndCommandGlyphFallback()
        {
            foreach (float textScale in new[] { 1f, 1.5f })
            {
                using var f = new Fixture();
                R1Story other = f.Panel.Catalogue.Stories.First(x => x.Id != "STORY-001");
                f.Local.SaveReading(other.Id, other.Family, other.Presentations[0].Id, 1, false);
                f.Panel.Open("stories", "A", textScale);
                for (int i = 0; i < 5; i++) yield return null;
                Color paper = new Color32(255, 249, 236, 255);
                Assert.AreEqual(paper, f.Panel.GetComponentInChildren<Canvas>().transform.Find("Background").GetComponent<Image>().color);
                Button resume = f.Button("ContinueStory20");
                Assert.IsInstanceOf(textScale>1.25f?typeof(VerticalLayoutGroup):typeof(HorizontalLayoutGroup),resume.GetComponent<HorizontalOrVerticalLayoutGroup>());
                Assert.IsTrue(resume.GetComponentsInChildren<Image>(false).Any(x=>x.name=="BookIllustration28"));
                Assert.That(resume.GetComponentsInChildren<Text>(false).Single(x => x.name == "Label").text, Is.EqualTo(other.Title));
                Assert.IsFalse(resume.GetComponentsInChildren<Image>(false).Any(x => x.sprite != null && x.sprite.name == "book-bridge"));
                foreach (R1Story item in f.Panel.Catalogue.Stories)
                {
                    Button card = f.Button(item.Id); Assert.That(card.transform.parent.name, Does.StartWith("BookShelfRow28-"));
                    Assert.LessOrEqual(card.transform.parent.GetComponentsInChildren<Button>(false).Length, textScale > 1.25f ? 1 : 2);
                    Text title = card.GetComponentsInChildren<Text>(false).Single(x => x.name == "Label");
                    Assert.AreEqual(item.Title, title.text); Assert.AreEqual(Mathf.RoundToInt(16 * textScale), title.fontSize);
                    Assert.AreSame(Resources.Load<Font>("UiPolish28/fonts/Lora-700"), title.font);
                    Assert.LessOrEqual(title.preferredHeight, title.rectTransform.rect.height + 2);
                    Assert.IsNull(card.GetComponent<Image>().sprite, "Book shelf must not retain the rejected heavy frames.");
                }
                Font legacy = (Font)typeof(R1Panel).GetField("font", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(f.Panel)!;
                Assert.AreSame(legacy, Call(f.Panel, "BookFontForText28", "Rubik-700", "↑ Вверх · ● Ц"));
                Assert.AreSame(Resources.Load<Font>("UiPolish28/fonts/Rubik-700"), Call(f.Panel, "BookFontForText28", "Rubik-700", "Продолжить"));
                R1Story first = f.Panel.Catalogue.Stories.Single(x => x.Id == "STORY-001");
                f.Button(first.Id).onClick.Invoke(); f.Button(first.Id + "-0").onClick.Invoke();
                for (int i = 0; i < 5 || f.Panel.Busy; i++) { Assert.Less(i, 300); yield return null; }
                Text body = f.Panel.GetComponentsInChildren<Text>(false).Single(x => x.name == "ReadingStoryBody20");
                Assert.AreEqual(first.Presentations[0].Pages[0].Text, body.text);
                Assert.IsTrue(f.Panel.GetComponentsInChildren<Image>(false).Any(x => x.name == "BookFrontispiece28"));
                f.Button("StoryNext").onClick.Invoke(); for (int i = 0; i < 5; i++) yield return null;
                Assert.IsFalse(f.Panel.GetComponentsInChildren<Image>(false).Any(x => x.name == "BookFrontispiece28"));
            }
        }

        private static Newtonsoft.Json.Linq.JObject? ReadFeature(R1LocalProfile local, string name) =>
            (Newtonsoft.Json.Linq.JObject?)typeof(R1LocalProfile)
                .GetMethod("ReadFeatureRecord", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(local, new object[] { name });

        private sealed class Fixture : IDisposable
        {
            public const string ProfileKey = "11111111-1111-4111-8111-111111111111";
            private readonly GameObject root = new GameObject("ContentPlayflow03Fixture");
            public readonly R1Panel Panel;
            public readonly R1LocalProfile Local;
            public Fixture()
            {
                string path = Path.Combine(Application.temporaryCachePath, "content-playflow03", Guid.NewGuid().ToString("N"));
                Panel = root.AddComponent<R1Panel>(); Panel.Configure(path, path, () => { });
                Local = new R1LocalProfile(path, "A", new Protector());
                Local.Bind(new ProfileState { profile_key = ProfileKey, revision = 1, equipped_item_ids = Array.Empty<string>() }, new Uri("http://127.0.0.1:18314"));
                Set(Panel, "local", Local);
            }
            public Button[] Buttons() => root.GetComponentsInChildren<Button>(false).Where(x => x.gameObject.activeInHierarchy).ToArray();
            public Button Button(string name) => Buttons().Single(x => x.name == name);
            public void Dispose() => UnityEngine.Object.DestroyImmediate(root); // Retain only owned synthetic files for diagnostics.
        }
        private sealed class Protector : IPayloadProtector
        { public byte[] Protect(byte[] bytes) => (byte[])bytes.Clone(); public byte[] Unprotect(byte[] bytes) => (byte[])bytes.Clone(); }
    }
}
