#nullable enable
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.Presentation;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Dvoroviki.R1.Tests
{
    /// <summary>Prepared real uGUI route, no credentials/API/socket/simulation; needs its own PC Unity window.</summary>
    public sealed class AutomaticsDraft20PanelTests
    {
        // Existing CurrentAutomaticsFullCanvasCaptureTests camera/viewport mechanism, scoped to beta20.
        private static IEnumerator Capture20(GameObject host, R1Panel panel, string file, string? reveal, params string[] visible)
        {
#if UNITY_EDITOR
            Assert.AreEqual(UnityEditor.BuildTarget.StandaloneWindows64, UnityEditor.EditorUserBuildSettings.activeBuildTarget);
#endif
            bool auto32Capture = file.StartsWith("auto32-fixture02-", StringComparison.Ordinal);
            bool compactFollowup = auto32Capture || file.StartsWith("compact-budget01-", StringComparison.Ordinal);
            string project = compactFollowup ? "X:/DvorovikiBuilds/dv-ui24-20261113/client24" : "X:/DvorovikiBuilds/dv-beta20-20261111/pc20/client";
            string output = compactFollowup ? "X:/Workspace/Source/Дворовики/reports/DV-PLAYABLE-C08/BETA01/home-finish31/corrective01/combined02/builder-runtime" : "X:/DvorovikiBuilds/dv-beta20-20261111/pc20/capture/run03";
            if (auto32Capture) output = "X:/Workspace/Source/Дворовики/reports/DV-PLAYABLE-C08/BETA01/beta33-home-idle/reference34/corrective02/runtime/program-counters";
            if (compactFollowup)
            {
                Assert.That(Environment.GetCommandLineArgs(), Does.Contain(auto32Capture ? "--beta33-recovery=reference34-corrective02" : "--ui31-builder=corrective01"));
                Assert.That(Environment.GetCommandLineArgs().Where(x => x.StartsWith("--mvp-proof-session=", StringComparison.Ordinal)).ToArray(),
                    Is.EqualTo(new[] { auto32Capture ? "--mvp-proof-session=80d02da5c92b4ed5bfd7a1bb665a33da" : "--mvp-proof-session=72b3834c7d784f80822666338f0499ea" }));
                Assert.IsTrue(Directory.Exists(auto32Capture ? "X:/DvorovikiBuilds/dv-ui24-20261113/native/reference34-corrective02" : "X:/DvorovikiBuilds/dv-ui24-20261113/native/ui31-corrective01"), "Assigned runner must claim this fresh output.");
                Directory.CreateDirectory(output);
            }
            Assert.AreEqual(project + "/Assets", Application.dataPath.Replace('\\', '/'));
            Assert.IsTrue(Directory.Exists(output), "Runner must exclusively claim the fresh output directory.");
            string destination = Path.Combine(output, file);
            Assert.IsFalse(File.Exists(destination));
            Canvas canvas = host.GetComponentsInChildren<Canvas>(true).Single();
            var beforePortrait = host.GetComponentsInChildren<Text>(true)
                .Where(value => compactFollowup && (value.name == "Budget" || value.name == "ModuleCount29"))
                .Select(value => new { name = value.name, text = value.text, font = value.fontSize,
                    lines = value.cachedTextGenerator.lineCount, active = value.isActiveAndEnabled, culled = value.canvasRenderer.cull,
                    vertices = value.canvasRenderer.GetMesh()?.vertexCount ?? 0,
                    width = value.rectTransform.rect.width, height = value.rectTransform.rect.height }).ToArray();
            Rect beforeCanvas = ((RectTransform)canvas.transform).rect;
            if (compactFollowup) TestContext.WriteLine($"Budget pre-portrait nativeScreen={Screen.width}x{Screen.height} canvas={beforeCanvas.width:R}x{beforeCanvas.height:R} " + Newtonsoft.Json.JsonConvert.SerializeObject(beforePortrait));
            CanvasScaler scaler = canvas.GetComponent<CanvasScaler>();
            RenderMode oldMode = canvas.renderMode; Camera? oldCamera = canvas.worldCamera;
            float oldDistance = canvas.planeDistance, oldScale = scaler.scaleFactor;
            CanvasScaler.ScaleMode oldScaleMode = scaler.uiScaleMode;
            ScrollRect originalScroll = host.GetComponentInChildren<ScrollRect>(true);
            float oldScrollPosition = originalScroll.verticalNormalizedPosition;
            var cameraHost = new GameObject("Beta20FullCanvasCamera"); Camera camera = cameraHost.AddComponent<Camera>();
            var target = new RenderTexture(412, 915, 24, RenderTextureFormat.ARGB32);
            try
            {
                camera.orthographic = true; camera.orthographicSize = 457.5f; camera.aspect = 412f / 915; camera.nearClipPlane = .01f; camera.farClipPlane = 10;
                camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color32(12, 33, 63, 255);
                target.Create(); camera.targetTexture = target;
                canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = 1;
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize; scaler.scaleFactor = 412f / 360f;
                for (int i = 0; i < 5; i++) yield return null;
                Assert.IsFalse(panel.Busy); Assert.AreEqual(string.Empty, panel.LastErrorCode);
                ScrollRect scroll = host.GetComponentInChildren<ScrollRect>(true);
                Canvas.ForceUpdateCanvases(); LayoutRebuilder.ForceRebuildLayoutImmediate(scroll.content);
                Transform Find(string name) => host.GetComponentsInChildren<Transform>(false).Single(x => x.name == name);
                if (reveal == null) scroll.verticalNormalizedPosition = 1;
                else
                {
                    Transform selected = Find(reveal);
                    if (selected.IsChildOf(scroll.content))
                    {
                    typeof(R1Panel).GetMethod("Reveal", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(panel, new object[] { selected });
                    var corners = new Vector3[4]; ((RectTransform)selected).GetWorldCorners(corners);
                    float y = -scroll.content.InverseTransformPoint(corners[1]).y;
                    scroll.content.anchoredPosition = new Vector2(0, Mathf.Clamp(y - 12, 0, Mathf.Max(0, scroll.content.rect.height - scroll.viewport.rect.height)));
                    }
                }
                for (int i = 0; i < 5; i++) yield return null;
                foreach (string name in visible)
                {
                    Transform element = Find(name);
                    Vector2 point = RectTransformUtility.WorldToScreenPoint(camera, element.position);
                    Assert.IsTrue(RectTransformUtility.RectangleContainsScreenPoint(element.IsChildOf(scroll.content) ? scroll.viewport : (RectTransform)canvas.transform, point, camera), name + " must be visible in its actual fixed or scroll region");
                    RawImage? stage = element.GetComponent<RawImage>();
                    if (stage != null)
                    {
                        Assert.IsTrue(stage.isActiveAndEnabled, name + " actual preview must be active");
                        Assert.Greater(stage.color.a, 0, name + " must not be transparent");
                        Assert.IsFalse(stage.canvasRenderer.cull, name + " must not be culled");
                        Assert.IsInstanceOf<RenderTexture>(stage.texture);
                        RenderTexture preview = (RenderTexture)stage.texture;
                        Assert.IsTrue(preview.IsCreated(), name + " production RenderTexture must be created");
                        Assert.Greater(preview.width, 0); Assert.Greater(preview.height, 0);
                        var corners = new Vector3[4]; stage.rectTransform.GetWorldCorners(corners);
                        foreach (Vector3 corner in corners)
                            Assert.IsTrue(RectTransformUtility.RectangleContainsScreenPoint(scroll.viewport,
                                RectTransformUtility.WorldToScreenPoint(camera, corner), camera), name + " whole preview must fit viewport");
                        Assert.GreaterOrEqual(stage.rectTransform.rect.width, 199.5f, name + " must match the selected builder viewport rather than a hidden/tiny preview");
                        Assert.Greater(stage.rectTransform.rect.height, 100, name + " must not be a hidden/tiny preview");
                    }
                }
                RenderTexture? previous = RenderTexture.active;
                var pixels = new Texture2D(412, 915, TextureFormat.RGB24, false);
                try
                {
                    if (compactFollowup) camera.Render();
                    var renderedMetrics = host.GetComponentsInChildren<Text>(false)
                        .Where(value => compactFollowup && (value.name == "Budget" || value.name == "ModuleCount29"))
                        .Select(value => new { name = value.name, text = value.text, font = value.fontSize,
                            lines = value.cachedTextGenerator.lineCount, active = value.isActiveAndEnabled, culled = value.canvasRenderer.cull,
                            vertices = value.canvasRenderer.GetMesh()?.vertexCount ?? 0,
                            width = value.rectTransform.rect.width, height = value.rectTransform.rect.height,
                            preferred_width = value.preferredWidth, preferred_height = value.preferredHeight }).ToArray();
                    RenderTexture.active = target; pixels.ReadPixels(new Rect(0, 0, 412, 915), 0, 0); pixels.Apply();
                    Assert.Greater(pixels.GetPixels32().Select(c => ((int)c.r << 16) | ((int)c.g << 8) | c.b).Distinct().Take(65).Count(), 64);
                    byte[] bytes = pixels.EncodeToPNG();
                    using (var stream = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None)) stream.Write(bytes, 0, bytes.Length);
                    string metadata = Newtonsoft.Json.JsonConvert.SerializeObject(new { file, width = 412, height = 915,
                        page = panel.CurrentPage, visible, bytes = bytes.Length,
                        actual_global_scale = (float)Field("scale").GetValue(panel)!,
                        actual_canvas_width = ((RectTransform)canvas.transform).rect.width,
                        actual_canvas_height = ((RectTransform)canvas.transform).rect.height, source = "production full Canvas camera RenderTexture/ReadPixels",
                        native_screen_width = Screen.width, native_screen_height = Screen.height,
                        before_portrait_canvas_width = beforeCanvas.width, before_portrait_canvas_height = beforeCanvas.height,
                        budget_before_portrait = beforePortrait, budget_after_portrait_render = renderedMetrics,
                        auto32_counter_row = host.GetComponentsInChildren<RectTransform>(false)
                            .Where(rect => rect.name == "Auto32CounterRow" || rect.name == "Budget" || rect.name == "ModuleCount29")
                            .Select(rect => { var points = new Vector3[4]; rect.GetWorldCorners(points);
                                RectTransform parent = (RectTransform)host.GetComponentsInChildren<Transform>(false).Single(node=>node.name=="SafeArea");
                                Vector3 lo = parent.InverseTransformPoint(points[0]), hi = parent.InverseTransformPoint(points[2]);
                                return new { name = rect.name, parent = rect.parent.name, min_x = lo.x, min_y = lo.y, max_x = hi.x, max_y = hi.y,
                                    width = rect.rect.width, height = rect.rect.height, coordinate_system = "actual SafeArea local logical units" }; }).ToArray(),
                        budget_robot_rects = host.GetComponentsInChildren<RectTransform>(false)
                            .Where(rect => compactFollowup && (rect.name == "AutomaticsBudget" || rect.name == "AutomaticsLive3D"))
                            .Select(rect => { var corners = new Vector3[4]; rect.GetWorldCorners(corners);
                                RectTransform stage = (RectTransform)rect.parent;
                                Vector3 lo = stage.InverseTransformPoint(corners[0]), hi = stage.InverseTransformPoint(corners[2]);
                                return new { name = rect.name, min_x = lo.x, min_y = lo.y, max_x = hi.x, max_y = hi.y,
                                    width = rect.rect.width, height = rect.rect.height, stage_height = stage.rect.height,
                                    stage_min_x = stage.rect.xMin, stage_max_x = stage.rect.xMax, stage_min_y = stage.rect.yMin, stage_max_y = stage.rect.yMax,
                                    roundtrip_margin_logical = .0001f }; }).ToArray(),
                        synthetic_local_profile = true, real_match = false, phone = false }, Newtonsoft.Json.Formatting.Indented);
                    using (var stream = new FileStream(destination + ".json", FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    using (var writer = new StreamWriter(stream)) writer.Write(metadata);
                    if (compactFollowup)
                    {
                        Assert.That(target.width, Is.EqualTo(412)); Assert.That(target.height, Is.EqualTo(915));
                        Rect logical = ((RectTransform)canvas.transform).rect;
                        Assert.That(logical.width, Is.EqualTo(360).Within(.5f));
                        Assert.That(logical.height, Is.EqualTo(915f * 360 / 412).Within(.5f));
                        float textScale = (float)Field("scale").GetValue(panel)!;
                        Transform budget=host.GetComponentsInChildren<Transform>(false).Single(x=>x.name=="AutomaticsBudget");
                        RawImage model=host.GetComponentsInChildren<RawImage>(false).Single(x=>x.name=="AutomaticsLive3D");
                        RectTransform stageRoot=(RectTransform)model.transform.parent;
                        bool isAuto32=budget.Find("Auto32CounterRow")!=null;
                        Assert.That(stageRoot.rect.height,Is.GreaterThanOrEqualTo(isAuto32?288:textScale>1.25f?366:210));
                        Assert.That(model.rectTransform.rect.width,Is.EqualTo(isAuto32?stageRoot.rect.width:textScale>1.25f?328:200).Within(1));
                        Assert.That(model.rectTransform.rect.height,Is.GreaterThanOrEqualTo(isAuto32?288:textScale>1.25f?190:136));
                        var budgetCorners=new Vector3[4];var modelCorners=new Vector3[4];((RectTransform)budget).GetWorldCorners(budgetCorners);model.rectTransform.GetWorldCorners(modelCorners);
                        Vector3 budgetMin=stageRoot.InverseTransformPoint(budgetCorners[0]),budgetMax=stageRoot.InverseTransformPoint(budgetCorners[2]);
                        Vector3 modelMin=stageRoot.InverseTransformPoint(modelCorners[0]),modelMax=stageRoot.InverseTransformPoint(modelCorners[2]);
                        TestContext.WriteLine($"Builder actualrect scale={textScale:R} stageH={stageRoot.rect.height:R} budget=({budgetMin.x:R},{budgetMin.y:R})..({budgetMax.x:R},{budgetMax.y:R}) robot=({modelMin.x:R},{modelMin.y:R})..({modelMax.x:R},{modelMax.y:R}) verticalGap={budgetMin.y-modelMax.y:R}");
                        Assert.IsFalse(Rect.MinMaxRect(budgetMin.x,budgetMin.y,budgetMax.x,budgetMax.y).Overlaps(Rect.MinMaxRect(modelMin.x,modelMin.y,modelMax.x,modelMax.y)),"Actual counters must not cover the true robot viewport.");
                        if(isAuto32)
                        {
                            foreach(Vector3 corner in modelCorners)
                            {
                                Vector3 local=stageRoot.InverseTransformPoint(corner);
                                Assert.That(local.x,Is.InRange(stageRoot.rect.xMin-.0001f,stageRoot.rect.xMax+.0001f),"The full Auto32 robot viewport must fit the closed stage X bounds.");
                                Assert.That(local.y,Is.InRange(stageRoot.rect.yMin-.0001f,stageRoot.rect.yMax+.0001f),"The full Auto32 robot viewport must fit the closed stage Y bounds.");
                            }
                        }
                        else
                        {
                            Assert.GreaterOrEqual(stageRoot.rect.yMax-modelMin.y,model.rectTransform.rect.height);
                            Assert.GreaterOrEqual(stageRoot.rect.height+1,stageRoot.rect.yMax-modelMin.y,"The complete unchanged robot viewport must fit the reflowed stage.");
                            if(modelMin.x<budgetMax.x && modelMax.x>budgetMin.x)
                                Assert.GreaterOrEqual(budgetMin.y-modelMax.y,3.9f,"Measured text may reflow, but the counter/robot gutter stays visible.");
                        }
                        var actualBlueprint=(Dvoroviki.R1.Wire.AutomaticsBlueprint)Field("draft20Blueprint").GetValue(panel)!;
                        var actualCheck=R1AutomaticsProgram.Check(actualBlueprint);
                        Text budgetValue=budget.GetComponentsInChildren<Text>(false).Single(x=>x.name=="Budget");
                        Text moduleValue=budget.GetComponentsInChildren<Text>(false).Single(x=>x.name=="ModuleCount29");
                        bool auto32Counters=budget.Find("Auto32CounterRow")!=null;
                        Assert.AreEqual((actualCheck.KnownBudget?actualCheck.Spent.ToString(System.Globalization.CultureInfo.InvariantCulture):"—")+" / 10",budgetValue.text.Replace('\u00a0',' '));
                        Assert.AreEqual((actualBlueprint.modules?.Length??0)+" / 4",moduleValue.text.Replace('\u00a0',' '));
                        foreach(Text value in new[]{budgetValue,moduleValue})
                        {
                            TestContext.WriteLine($"Budget rendered actualRT={target.width}x{target.height} canvas={((RectTransform)canvas.transform).rect.width:R}x{((RectTransform)canvas.transform).rect.height:R} scale={textScale:R} {value.name} text={value.text} cull={value.canvasRenderer.cull} active={value.isActiveAndEnabled} lines={value.cachedTextGenerator.lineCount} mesh={value.canvasRenderer.GetMesh()?.vertexCount ?? 0}");
                            Assert.IsTrue(value.isActiveAndEnabled); Assert.IsFalse(value.canvasRenderer.cull, "Measure a rendered visible metric, not a clipped Text cache.");
                            Assert.Greater(value.canvasRenderer.GetMesh()?.vertexCount ?? 0, 0, "Actual portrait render must contain the metric glyph mesh.");
                            Assert.AreEqual(Mathf.RoundToInt((auto32Counters?14:20)*textScale),value.fontSize);Assert.IsFalse(value.resizeTextForBestFit);
                            Assert.AreEqual(HorizontalWrapMode.Overflow,value.horizontalOverflow);Assert.AreEqual(1,value.cachedTextGenerator.lineCount);
                            Assert.LessOrEqual(value.preferredWidth,value.rectTransform.rect.width+1);Assert.LessOrEqual(value.preferredHeight,value.rectTransform.rect.height+1);
                            var corners=new Vector3[4];
                            if (!auto32Counters)
                            {
                                Transform row=value.transform.parent;Text title=row.GetComponentsInChildren<Text>(false).Single(x=>x!=value);
                                Assert.AreEqual(Mathf.RoundToInt(12*textScale),title.fontSize);Assert.LessOrEqual(title.preferredWidth,title.rectTransform.rect.width+1);
                                title.rectTransform.GetWorldCorners(corners);float titleRight=row.InverseTransformPoint(corners[2]).x;
                                value.rectTransform.GetWorldCorners(corners);float valueLeft=row.InverseTransformPoint(corners[1]).x;
                                Assert.GreaterOrEqual(valueLeft-titleRight,5.9f,"Metric title and whole value must not overlap.");
                            }
                            else
                            {
                                Assert.AreEqual("Auto32CounterRow",value.transform.parent.name);
                                Assert.AreEqual(2,value.transform.parent.GetComponentsInChildren<Text>(false).Length,"The compact row contains two values, not obsolete title/value pairs.");
                                var rowCorners=new Vector3[4];value.rectTransform.GetWorldCorners(rowCorners);
                                RectTransform row=(RectTransform)value.transform.parent;
                                foreach(Vector3 corner in rowCorners)
                                {
                                    Vector3 local=row.InverseTransformPoint(corner);
                                    Assert.That(local.x,Is.InRange(row.rect.xMin-.0001f,row.rect.xMax+.0001f));
                                    Assert.That(local.y,Is.InRange(row.rect.yMin-.0001f,row.rect.yMax+.0001f));
                                }
                                budgetValue.rectTransform.GetWorldCorners(rowCorners);Vector3 firstMin=row.InverseTransformPoint(rowCorners[0]),firstMax=row.InverseTransformPoint(rowCorners[2]);
                                moduleValue.rectTransform.GetWorldCorners(rowCorners);Vector3 secondMin=row.InverseTransformPoint(rowCorners[0]),secondMax=row.InverseTransformPoint(rowCorners[2]);
                                Assert.IsFalse(Rect.MinMaxRect(firstMin.x,firstMin.y,firstMax.x,firstMax.y).Overlaps(Rect.MinMaxRect(secondMin.x,secondMin.y,secondMax.x,secondMax.y)),"The two actual counter value boxes must not overlap.");
                            }
                            RectTransform stage=(RectTransform)budget.parent;((RectTransform)budget).GetWorldCorners(corners);
                            // Rect.Contains is half-open at xMax/yMax; an exactly edge-aligned counter is valid.
                            // This is only logical-coordinate roundtrip noise, not a pixel-sized layout tolerance.
                            const float roundtripMargin = .0001f;
                            foreach(Vector3 point in corners)
                            {
                                Vector3 local = stage.InverseTransformPoint(point);
                                Assert.That(local.x,Is.InRange(stage.rect.xMin-roundtripMargin,stage.rect.xMax+roundtripMargin),"Measured budget must remain inside the closed owned stage X bounds.");
                                Assert.That(local.y,Is.InRange(stage.rect.yMin-roundtripMargin,stage.rect.yMax+roundtripMargin),"Measured budget must remain inside the closed owned stage Y bounds.");
                            }
                            TestContext.WriteLine($"Budget compact scale={textScale:R} {value.name}={value.text} font={value.fontSize} preferredWidth={value.preferredWidth:R} allocatedWidth={value.rectTransform.rect.width:R} lines={value.cachedTextGenerator.lineCount}");
                        }
                    }
                }
                finally { RenderTexture.active = previous; UnityEngine.Object.Destroy(pixels); }
            }
            finally
            {
                canvas.renderMode = oldMode; canvas.worldCamera = oldCamera; canvas.planeDistance = oldDistance;
                scaler.uiScaleMode = oldScaleMode; scaler.scaleFactor = oldScale;
                if (compactFollowup)
                {
                    Canvas.ForceUpdateCanvases();
                    Method("Layout").Invoke(panel, null);
                    Canvas.ForceUpdateCanvases(); originalScroll.verticalNormalizedPosition = oldScrollPosition;
                }
                camera.targetTexture = null; target.Release(); UnityEngine.Object.Destroy(target); UnityEngine.Object.Destroy(cameraHost);
            }
        }
        private GameObject? root;
        private string scratch = string.Empty;
        private sealed class FixtureProtector : IPayloadProtector
        {
            public bool FailWrites;
            public byte[] Protect(byte[] bytes)
            { if (FailWrites) throw new IOException("Auto32 synthetic local write refused."); return (byte[])bytes.Clone(); }
            public byte[] Unprotect(byte[] bytes) => (byte[])bytes.Clone();
        }
        private static FieldInfo Field(string name) => typeof(R1Panel).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!;
        private static MethodInfo Method(string name) => typeof(R1Panel).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!;
        private R1LocalProfile Local(string slot = "A") => new R1LocalProfile(scratch, slot, new FixtureProtector());
        private R1Panel Panel()
        {
            root = new GameObject("AutomaticsDraft20UI");
            R1Panel panel = root.AddComponent<R1Panel>();
            Method("BuildCanvas").Invoke(panel, null);
            Field("local").SetValue(panel, Local()); Field("slot").SetValue(panel, "A");
            Method("ShowC08Games").Invoke(panel, null);
            return panel;
        }
        private Button Button(string name) => root!.GetComponentsInChildren<Button>(false).Single(button => button.name == name);
        [SetUp] public void Setup() => scratch = Path.Combine(Path.GetFullPath(Path.Combine(Application.dataPath, "..")),
            "Draft20TestScratch", Guid.NewGuid().ToString("N"));
        [TearDown] public void Cleanup() { if (root != null) UnityEngine.Object.Destroy(root); }

        [UnityTest] public IEnumerator WorkshopTopPreviewFullCanvasCaptureOnly()
        {
            // Fixture arrangement only: no module/card edit, save, swap, match or
            // recreation. The two existing gameplay PASS are reused, not rerun.
            R1Panel panel = Panel();
            Assert.That(Field("api").GetValue(panel), Is.Null);
            Assert.That(Field("credentials").GetValue(panel), Is.Null);
            Assert.That(Field("match").GetValue(panel), Is.Null);
            Button("AutomaticsLocalDraft").onClick.Invoke();
            Assert.That(panel.CurrentPage, Is.EqualTo("auto-local-draft20"));
            Assert.That(Field("autoWorkshop").GetValue(panel), Is.InstanceOf<AutomaticsWorkshopView>());
            RawImage preview = root!.GetComponentsInChildren<RawImage>(false).Single(image => image.name == "AutomaticsLive3D");
            Assert.That(preview.isActiveAndEnabled, Is.True);
            Assert.That(preview.texture, Is.InstanceOf<RenderTexture>());
            Assert.That(((RenderTexture)preview.texture).IsCreated(), Is.True);
            yield return Capture20(root!, panel, "07-robot-modules.png", "AutomaticsBudget", "AutomaticsBudget", "AutomaticsLive3D");
            Assert.That(new AutomaticsDraft20Store(Local()).Load().State, Is.EqualTo(AutomaticsDraft20State.Empty),
                "Capture-only route must not create or rewrite a saved draft");
            Assert.That(Field("api").GetValue(panel), Is.Null);
            Assert.That(Field("credentials").GetValue(panel), Is.Null);
            Assert.That(Field("match").GetValue(panel), Is.Null);
        }

        [UnityTest] public IEnumerator GamesOpensOfflineWorkshopAndRecreatedPanelRestoresEditedRobotAndCardOrder()
        {
            R1Panel panel = Panel();
            Assert.That(Field("api").GetValue(panel), Is.Null); Assert.That(Field("credentials").GetValue(panel), Is.Null);
            yield return Capture20(root!,panel,"06-games-workshop-entry.png","AutomaticsLocalDraft","AutomaticsLocalDraft");
            Button("AutomaticsLocalDraft").onClick.Invoke();
            Assert.That(panel.CurrentPage, Is.EqualTo("auto-local-draft20"));
            yield return null; Button("Auto32Modules").onClick.Invoke(); yield return null;
            Button("Draft20Module-repair").onClick.Invoke();
            Button("Draft20Module-dash").onClick.Invoke();
            yield return Capture20(root!,panel,"07-robot-modules.png","Draft20Module-dash","Draft20Module-dash");
            Button("Auto32Close").onClick.Invoke(); yield return null;
            Button("Auto32Program").onClick.Invoke(); yield return null;
            Button("Draft20Card-0").onClick.Invoke();
            Button("Draft20Condition-energy_at_least").onClick.Invoke();
            Button("AutoThreshold-5").onClick.Invoke();
            Button("Draft20Action-dash").onClick.Invoke();
            Button("Draft20CardDone").onClick.Invoke();
            Button("Draft20Swap").onClick.Invoke();
            Button("Draft20Save").onClick.Invoke();
            yield return Capture20(root!,panel,"08-program-cards.png","Draft20Card-0","Draft20Card-0","Draft20Card-1");
            Button("Draft20Games").onClick.Invoke();
            Assert.That(panel.CurrentPage, Is.EqualTo("games"));
            UnityEngine.Object.Destroy(root); yield return null;
            panel = Panel(); Button("AutomaticsLocalDraft").onClick.Invoke();
            yield return Capture20(root!,panel,"09-workshop-reopened.png","Draft20Card-0","Draft20Card-0","Draft20Card-1");
            var saved = new AutomaticsDraft20Store(Local()).Load();
            Assert.That(saved.Blueprint!.modules, Does.Contain("dash"));
            Assert.That(saved.Blueprint.modules, Does.Not.Contain("repair"));
            Assert.That(saved.Blueprint.cards[0].action, Is.EqualTo("move"));
            Assert.That(saved.Blueprint.cards[1].action, Is.EqualTo("dash"));
            Assert.That(saved.Blueprint.cards[1].threshold, Is.EqualTo(5));
            Assert.That(Field("api").GetValue(panel), Is.Null); Assert.That(Field("credentials").GetValue(panel), Is.Null);
            Assert.That(Field("match").GetValue(panel), Is.Null);
            Assert.That(root!.GetComponentsInChildren<Button>(false).Any(button => button.name == "ApplyAutomaticsDraft20"), Is.False);
        }

        [UnityTest] public IEnumerator Finish26ModuleRowsAndProgramWrapKeepRealSaveStateAtBothTextScales()
        {
            string scaleRoot = scratch;
            foreach (float textScale in new[] { 1f, 1.5f })
            {
                scratch = Path.Combine(scaleRoot, "scale-" + Mathf.RoundToInt(textScale * 100));
                R1Panel panel = Panel(); Field("scale").SetValue(panel, textScale);
                Button("AutomaticsLocalDraft").onClick.Invoke();
                for (int i = 0; i < 5; i++) yield return null;
                Canvas.ForceUpdateCanvases();
                RectTransform content = root!.GetComponentInChildren<ScrollRect>().content;
                yield return Capture20(root!, panel, "compact-budget01-budget-" + Mathf.RoundToInt(textScale * 100) + ".png",
                    "AutomaticsBudget", "AutomaticsBudget", "AutomaticsLive3D");
                Button("Auto32Modules").onClick.Invoke(); yield return null;
                string[] modules = R1AutomaticsProgram.Actions;
                foreach (string module in modules)
                {
                    Button button = Button("Draft20Module-" + module);
                    Assert.That(button.transform.parent.name, Does.StartWith("Auto26LocalModulesRow"));
                    Assert.LessOrEqual(button.transform.parent.GetComponentsInChildren<Button>(false).Length, textScale > 1.25f ? 1 : 2);
                    Text label = button.transform.Find("Label").GetComponent<Text>();
                    Assert.LessOrEqual(label.preferredHeight, label.rectTransform.rect.height + 2, module);
                    Assert.IsNotNull(button.GetComponent<AutomaticsPressFeedback26>());
                }
                Assert.IsFalse(Button("Draft20Module-move").IsInteractable());
                Assert.IsFalse(Button("Draft20Module-impulse").IsInteractable());
                Button("Auto32Close").onClick.Invoke(); yield return null;
                Button("Auto32Program").onClick.Invoke(); yield return null;
                for (int i = 0; i < 2; i++)
                {
                    Button card = Button("Draft20Card-" + i); Assert.AreEqual("Auto32CommandGroup", card.transform.parent.name);
                    Text label = card.transform.Find("Label").GetComponent<Text>();
                    Assert.That(label.text, Does.Contain("<size=" + Mathf.RoundToInt(11 * textScale) + ">")
                        .And.Contain("<size=" + Mathf.RoundToInt(15 * textScale) + "><b><color=#145AD1>→ "));
                    Assert.LessOrEqual(label.preferredHeight, label.rectTransform.rect.height + 2);
                    Assert.AreEqual((i + 1).ToString(), card.transform.Find("ProgramOrder07").GetComponent<Text>().text);
                }
                Assert.AreEqual("СОХРАНИТЬ ЧЕРНОВИК", Button("Draft20Save").transform.Find("Label").GetComponent<Text>().text);
                Assert.That(new AutomaticsDraft20Store(Local()).Load().State, Is.EqualTo(AutomaticsDraft20State.Empty));
                Assert.Less(content.Find("AutomaticsLive3DFrame").GetSiblingIndex(), content.Find("Auto26LocalModulesRow0").GetSiblingIndex());
                Assert.AreEqual("SafeArea", root!.GetComponentsInChildren<Transform>(false).Single(x => x.name == "AutomaticsBudget").parent.name);
                Assert.AreEqual("AutomaticsFooter28", Button("Draft20Save").transform.parent.name);
                Assert.IsFalse(Button("Draft20Save").transform.IsChildOf(content));
                Button("Draft20Save").onClick.Invoke();yield return null;yield return null;
                Assert.AreEqual("СОХРАНЕНО",Button("Draft20Save").transform.Find("Label").GetComponent<Text>().text);
                Assert.AreEqual("Черновик сохранён",root.GetComponentsInChildren<Text>(false).Single(x=>x.name=="AutoSaveState31").text);
                Assert.That(new AutomaticsDraft20Store(Local()).Load().State,Is.EqualTo(AutomaticsDraft20State.Loaded));
                Method("RenderAutomaticsDraft20").Invoke(panel,null);yield return null;yield return null;
                Method("ApplyAutomaticsFinish26").Invoke(panel,null);yield return null;
                Assert.AreEqual("СОХРАНЕНО",Button("Draft20Save").transform.Find("Label").GetComponent<Text>().text,"Rerender and repeated presentation of the safe-root footer retain the authoritative saved state.");
                UnityEngine.Object.Destroy(root); root = null; yield return null;
            }
        }

        [UnityTest] public IEnumerator OldLocalWorkshopCallbackCannotEditReplacementProfile()
        {
            R1Panel panel = Panel(); Button("AutomaticsLocalDraft").onClick.Invoke();
            yield return null; Button("Auto32Modules").onClick.Invoke(); yield return null;
            Button old = Button("Draft20Module-repair");
            Field("local").SetValue(panel, Local("B")); Field("slot").SetValue(panel, "B");
            old.onClick.Invoke(); yield return null;
            Assert.That(new AutomaticsDraft20Store(Local()).Load().State, Is.EqualTo(AutomaticsDraft20State.Empty));
            Assert.That(new AutomaticsDraft20Store(Local("B")).Load().State, Is.EqualTo(AutomaticsDraft20State.Empty));
            Method("ShowAutomaticsDraft20").Invoke(panel, null);
            Button("Draft20Save").onClick.Invoke();
            Assert.That(new AutomaticsDraft20Store(Local("B")).Load().State, Is.EqualTo(AutomaticsDraft20State.Loaded));
            Assert.That(new AutomaticsDraft20Store(Local()).Load().State, Is.EqualTo(AutomaticsDraft20State.Empty));
        }

        [UnityTest] public IEnumerator RobotFocus32ContextPointsRevealExistingFlowsAndKeepDraftGuards()
        {
            const string output = "X:/Workspace/Source/Дворовики/reports/DV-PLAYABLE-C08/BETA01/beta33-home-idle/reference34/corrective02/runtime/program";
            Assert.AreEqual("X:/DvorovikiBuilds/dv-ui24-20261113/client24/Assets", Application.dataPath.Replace('\\', '/'));
#if UNITY_EDITOR
            Assert.AreEqual(UnityEditor.BuildTarget.StandaloneWindows64, UnityEditor.EditorUserBuildSettings.activeBuildTarget);
#endif
            Assert.That(Environment.GetCommandLineArgs(), Does.Contain("--beta33-recovery=reference34-corrective02"));
            Assert.That(Environment.GetCommandLineArgs().Where(x => x.StartsWith("--mvp-proof-session=", StringComparison.Ordinal)).ToArray(),
                Is.EqualTo(new[] { "--mvp-proof-session=80d02da5c92b4ed5bfd7a1bb665a33da" }));
            Assert.IsTrue(Directory.Exists("X:/DvorovikiBuilds/dv-ui24-20261113/native/reference34-corrective02"));
            Assert.IsFalse(Directory.Exists(output), "Fresh output only; retain previous failure evidence.");
            Directory.CreateDirectory(output);
            string caseRoot = scratch;
            foreach (int width in new[] { 360 })
            foreach (float global in new[] { 1f, 1.5f })
            {
                scratch = Path.Combine(caseRoot, "focus32-" + width + "-" + Mathf.RoundToInt(global * 100));
                var runtimeWarnings06 = new System.Collections.Generic.List<string>();
                Application.LogCallback warningHandler06 = (message, stack, kind) =>
                {
                    if (kind == LogType.Warning || kind == LogType.Error || kind == LogType.Exception || kind == LogType.Assert)
                        runtimeWarnings06.Add(kind + ": " + message + "\n" + stack);
                };
                Application.logMessageReceived += warningHandler06;
                R1Panel panel = Panel(); Field("scale").SetValue(panel, global);
                var saveProtector = new FixtureProtector();
                Field("local").SetValue(panel, new R1LocalProfile(scratch, "A", saveProtector));
                string captureFolder = Path.Combine(output, width + "-text" + Mathf.RoundToInt(global * 100));
                Directory.CreateDirectory(captureFolder); int captures = 0;
                Canvas canvas = root!.GetComponentInChildren<Canvas>(true);
                var cameraHost = new GameObject("Focus32Portrait", typeof(Camera)); cameraHost.transform.SetParent(root.transform, false);
                Camera camera = cameraHost.GetComponent<Camera>(); int height = width == 412 ? 915 : 780;
                var texture = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
                try
                {
                    texture.Create(); camera.targetTexture = texture; camera.orthographic = true; camera.orthographicSize = height / 2f;
                    camera.aspect = width / (float)height; camera.nearClipPlane = .01f; camera.farClipPlane = 10;
                    canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = 1;
                    CanvasScaler scaler = canvas.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize; scaler.scaleFactor = width / 360f;
                    // Existing owned Canvas/camera/ReadPixels pattern; capture never scrolls or repairs layout.
                    object RectData(Rect v) => new { x = v.x, y = v.y, width = v.width, height = v.height };
                    Rect ScreenRect(RectTransform rect)
                    {
                        var corners = new Vector3[4]; rect.GetWorldCorners(corners);
                        Vector2 lo = RectTransformUtility.WorldToScreenPoint(camera, corners[0]);
                        Vector2 hi = RectTransformUtility.WorldToScreenPoint(camera, corners[2]);
                        return Rect.MinMaxRect(lo.x, lo.y, hi.x, hi.y);
                    }
                    void Capture32(string name, params string[] visible)
                    {
                        camera.Render(); RenderTexture? previous = RenderTexture.active;
                        var pixels = new Texture2D(width, height, TextureFormat.RGB24, false);
                        try
                        {
                            RenderTexture.active = texture; pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0); pixels.Apply();
                            byte[] bytes = pixels.EncodeToPNG();
                            using (var file = new FileStream(Path.Combine(captureFolder, name + ".png"), FileMode.CreateNew)) file.Write(bytes, 0, bytes.Length);
                            RectTransform safe = (RectTransform)Field("safeRoot").GetValue(panel)!;
                            var controls = root.GetComponentsInChildren<RectTransform>(false).Where(x => visible.Contains(x.name)).ToArray();
                            RawImage live = root.GetComponentsInChildren<RawImage>(false).Single(x => x.name == "AutomaticsLive3D");
                            ScrollRect body = (ScrollRect)Field("scroll").GetValue(panel)!;
                            RectTransform footer = root.GetComponentsInChildren<RectTransform>(false).Single(x => x.name == "AutomaticsFooter28");
                            var regions = root.GetComponentsInChildren<RectTransform>(false).Where(x =>
                                x.name == "AutomaticsFooter28" || x.name == "Auto32CommandGroup" || x.name == "Auto32Sections").ToArray();
                            string metadata = Newtonsoft.Json.JsonConvert.SerializeObject(new {
                                frame = name, physical_RT = new { width, height }, global,
                                actual_global = (float)Field("scale").GetValue(panel)!, canvas_scale = canvas.scaleFactor,
                                scaler_mode = scaler.uiScaleMode.ToString(), reference_resolution = new { x = scaler.referenceResolution.x, y = scaler.referenceResolution.y },
                                canvas_logical = RectData(((RectTransform)canvas.transform).rect), safe_logical = RectData(safe.rect),
                                screen = new { Screen.width, Screen.height }, screen_safe = RectData(Screen.safeArea),
                                production_width360_mapping_retained = true, physical_width_is_not_logical_width = true,
                                actual_robot_RT = live.texture is RenderTexture rt && rt.IsCreated(), robot_bounds = RectData(ScreenRect(live.rectTransform)),
                                controls = controls.Select(x => {
                                    LayoutElement? layout = x.GetComponent<LayoutElement>(); Image? face = x.GetComponent<Image>();
                                    return new { name = x.name, instance = x.GetInstanceID(), parent = x.parent.name,
                                        active = x.gameObject.activeInHierarchy, bounds = RectData(ScreenRect(x)), local_rect = RectData(x.rect),
                                        anchor_min = new { x = x.anchorMin.x, y = x.anchorMin.y }, anchor_max = new { x = x.anchorMax.x, y = x.anchorMax.y },
                                        pivot = new { x = x.pivot.x, y = x.pivot.y }, size_delta = new { x = x.sizeDelta.x, y = x.sizeDelta.y },
                                        offset_min = new { x = x.offsetMin.x, y = x.offsetMin.y }, offset_max = new { x = x.offsetMax.x, y = x.offsetMax.y },
                                        local_scale = new { x = x.localScale.x, y = x.localScale.y, z = x.localScale.z },
                                        layout = layout == null ? null : new { layout.minWidth, layout.preferredWidth, layout.minHeight, layout.preferredHeight, layout.ignoreLayout },
                                        face_enabled = face != null && face.enabled, face_alpha = face == null ? (float?)null : face.color.a }; }),
                                body_viewport_screen = RectData(ScreenRect(body.viewport)), body_viewport_local = RectData(body.viewport.rect),
                                body_content_local = RectData(body.content.rect),
                                body_scroll_offset = new { x = body.content.anchoredPosition.x, y = body.content.anchoredPosition.y },
                                layout_regions = regions.Select(x => {
                                    var corners = new Vector3[4]; x.GetWorldCorners(corners);
                                    Vector3 lo = safe.InverseTransformPoint(corners[0]), hi = safe.InverseTransformPoint(corners[2]);
                                    return new { name = x.name, screen = RectData(ScreenRect(x)),
                                        safe_local = RectData(Rect.MinMaxRect(lo.x, lo.y, hi.x, hi.y)) }; }),
                                captions = root.GetComponentsInChildren<Text>(false).Where(x => x.name == "AutoSaveState31" || x.transform.parent.name == "Draft20Save" || x.transform.parent.name == "Draft20Games")
                                    .Select(x => new { name = x.name, text = x.text, size = x.fontSize, preferredHeight = x.preferredHeight, rect = RectData(x.rectTransform.rect) }),
                                synthetic_local = true, network = false, device = false, art = "PENDING", capture_moves_viewport = false
                            }, Newtonsoft.Json.Formatting.Indented);
                            using (var file = new FileStream(Path.Combine(captureFolder, name + ".json"), FileMode.CreateNew))
                            using (var writer = new StreamWriter(file, new System.Text.UTF8Encoding(false))) writer.Write(metadata);
                            captures++;
                            Assert.Greater(pixels.GetPixels32().Select(c => ((int)c.r << 16) | ((int)c.g << 8) | c.b).Distinct().Take(65).Count(), 64);
                            Assert.AreEqual(visible.Length, controls.Length, "Required current controls must be active exactly once.");
                            Assert.AreEqual(global, (float)Field("scale").GetValue(panel)!);
                            foreach (RectTransform control in controls)
                            {
                                Rect bounds = ScreenRect(control);
                                ScrollRect? ownerScroll = control.GetComponentsInParent<ScrollRect>().FirstOrDefault(x => control.IsChildOf(x.content));
                                Rect allowed = ownerScroll != null ? ScreenRect(ownerScroll.viewport) : ScreenRect(safe);
                                Assert.Greater(bounds.width, 0); Assert.Greater(bounds.height, 0);
                                Assert.GreaterOrEqual(bounds.xMin + 2, allowed.xMin, control.name);
                                Assert.LessOrEqual(bounds.xMax - 2, allowed.xMax, control.name);
                                Assert.GreaterOrEqual(bounds.yMin + 2, allowed.yMin, control.name);
                                Assert.LessOrEqual(bounds.yMax - 2, allowed.yMax, control.name);
                                if (name == "01-collapsed" && (control.name == "Auto32Modules" || control.name == "Auto32Program" ||
                                    control.name == "Draft20Card-0" || control.name == "Draft20Card-1"))
                                    Assert.IsFalse(bounds.Overlaps(ScreenRect(footer)), control.name + " must not be covered by the fixed footer.");
                                if (control.name == "Draft20Games" && (int)Field("auto32Reveal").GetValue(panel)! == 2)
                                    Assert.AreEqual("Auto32Drawer", control.parent.name, "Bind the current original Games root, not an inactive previous-generation root.");
                                Text? label = control.GetComponent<Text>() ?? control.GetComponentInChildren<Text>();
                                if (label != null) Assert.LessOrEqual(label.preferredHeight, label.rectTransform.rect.height + 2, control.name + " text clips.");
                                if (control.name == "Draft20Games" && (int)Field("auto32Reveal").GetValue(panel)! == 2)
                                {
                                    ScrollRect programScroll34 = control.parent.GetComponentInChildren<ScrollRect>();
                                    Assert.IsFalse(control.IsChildOf(programScroll34.viewport), "Return must be outside the program scroll mask.");
                                    Assert.IsTrue(Button("Draft20Games").IsInteractable());
                                    Assert.That(control.rect.width, Is.EqualTo(safe.rect.width - 24).Within(1));
                                    Assert.GreaterOrEqual(control.rect.height, global > 1.25f ? 56 : 44);
                                    Assert.Greater(programScroll34.viewport.rect.height, 0);
                                    Assert.GreaterOrEqual(ScreenRect(programScroll34.viewport).yMin, bounds.yMax + 4, "Program body must end above the fixed return.");
                                    Assert.GreaterOrEqual(bounds.yMin, ScreenRect(footer).yMax + 4, "Fixed return must not cover Save/status.");
                                    Assert.IsNotNull(label); Text fixedLabel34 = label!; Assert.IsFalse(fixedLabel34.resizeTextForBestFit);
                                    Assert.AreEqual((bool)Field("draft20Unsaved").GetValue(panel)! ?
                                        "К играм · несохранённые изменения не останутся" : "К играм · черновик остаётся", fixedLabel34.text);
                                    Assert.IsFalse(fixedLabel34.canvasRenderer.cull); Mesh ink34 = fixedLabel34.canvasRenderer.GetMesh(); Assert.IsNotNull(ink34);
                                    int painted34 = 0; Vector3[] vertices34 = ink34.vertices; int[] triangles34 = ink34.triangles;
                                    for (int triangle34 = 0; triangle34 + 2 < triangles34.Length; triangle34 += 3)
                                    {
                                        Vector3 a34 = vertices34[triangles34[triangle34]], b34 = vertices34[triangles34[triangle34 + 1]], c34 = vertices34[triangles34[triangle34 + 2]];
                                        if (Vector3.Cross(b34 - a34, c34 - a34).sqrMagnitude < .00000001f) continue;
                                        for (int corner34 = 0; corner34 < 3; corner34++)
                                        {
                                            Vector3 local34 = control.InverseTransformPoint(fixedLabel34.transform.TransformPoint(vertices34[triangles34[triangle34 + corner34]]));
                                            Assert.That(local34.x, Is.InRange(control.rect.xMin - 1f, control.rect.xMax + 1f));
                                            Assert.That(local34.y, Is.InRange(control.rect.yMin - 1f, control.rect.yMax + 1f)); painted34++;
                                        }
                                    }
                                    Assert.Greater(painted34, 4, "The full fixed return must have actual visible glyph geometry.");
                                }
                            }
                        }
                        finally { RenderTexture.active = previous; UnityEngine.Object.Destroy(pixels); }
                    }
                    Button("AutomaticsLocalDraft").onClick.Invoke(); for (int i = 0; i < 5; i++) yield return null;
                    Canvas.ForceUpdateCanvases(); camera.Render();
                    Capture32("01-collapsed", "Auto32Point-move", "Auto32Point-impulse", "Auto32Point-shield", "Auto32Point-repair",
                        "Draft20Card-0", "Draft20Card-1", "Auto32Modules", "Auto32Program", "Draft20Save", "AutoSaveState31");
                    Assert.AreEqual("auto-local-draft20", panel.CurrentPage);
                    Button[] points = root.GetComponentsInChildren<Button>(false).Where(x => x.name.StartsWith("Auto32Point-", StringComparison.Ordinal)).ToArray();
                    Assert.AreEqual(4, points.Length); Assert.IsFalse(root.GetComponentsInChildren<Button>(false).Any(x => x.name == "Draft20Module-repair"));
                    RawImage robot = root.GetComponentsInChildren<RawImage>(false).Single(x => x.name == "AutomaticsLive3D");
                    Assert.IsInstanceOf<RenderTexture>(robot.texture); Assert.IsTrue(((RenderTexture)robot.texture).IsCreated());
                    Assert.GreaterOrEqual(robot.rectTransform.rect.height, 288); Assert.GreaterOrEqual(robot.rectTransform.rect.width, 300);
                    float robotWidth = robot.rectTransform.rect.width, robotHeight = robot.rectTransform.rect.height;
                    Assert.AreEqual(2, root.GetComponentsInChildren<Button>(false).Count(x => x.name == "Draft20Card-0" || x.name == "Draft20Card-1"));
                    ScrollRect mainScroll = root.GetComponentInChildren<ScrollRect>();
                    Transform stageRoot = robot.transform.parent; Assert.AreEqual(mainScroll.content,stageRoot.parent);
                    foreach(string name in new[]{"Auto32CommandGroup","Auto32Sections"})
                    {
                        RectTransform group=root.GetComponentsInChildren<RectTransform>(false).Single(x=>x.name==name);
                        var corners=new Vector3[4];group.GetWorldCorners(corners);
                        TestContext.WriteLine($"Focus32 collapsed actualgroup={name} viewportHeight={mainScroll.viewport.rect.height:R} contentHeight={mainScroll.content.rect.height:R} minY={mainScroll.viewport.InverseTransformPoint(corners[0]).y:R} maxY={mainScroll.viewport.InverseTransformPoint(corners[2]).y:R}");
                        foreach(Vector3 corner in corners)
                        {
                            Vector3 local=mainScroll.viewport.InverseTransformPoint(corner);Rect allowed=mainScroll.viewport.rect;
                            Assert.That(local.x,Is.InRange(allowed.xMin-.0001f,allowed.xMax+.0001f),"The complete collapsed group fits the actual body width.");
                            Assert.That(local.y,Is.InRange(allowed.yMin-.0001f,allowed.yMax+.0001f),"The final footer must not clip the collapsed commands or group buttons.");
                        }
                    }
                    foreach (var rect in points.Select(x=>(RectTransform)x.transform))
                    {
                        var corners = new Vector3[4];rect.GetWorldCorners(corners);
                        foreach (Vector3 corner in corners)
                        {
                            Vector3 local = stageRoot.InverseTransformPoint(corner);Rect stageRect=((RectTransform)stageRoot).rect;
                            Assert.That(local.x,Is.InRange(stageRect.xMin-.0001f,stageRect.xMax+.0001f));Assert.That(local.y,Is.InRange(stageRect.yMin-.0001f,stageRect.yMax+.0001f));
                        }
                    }
                    Assert.IsFalse(root.GetComponentsInChildren<Transform>(false).Any(x=>x.name=="Auto32Drawer"));
                    var before = (Dvoroviki.R1.Wire.AutomaticsBlueprint)Field("draft20Blueprint").GetValue(panel)!;
                    string original = Newtonsoft.Json.JsonConvert.SerializeObject(before);
                    // These are the actual rendered Auto32 counters in this same feature scenario, not a separate legacy budget run.
                    if (width == 412)
                        yield return Capture20(root, panel, "auto32-fixture02-counters-" + Mathf.RoundToInt(global * 100) + ".png",
                            "AutomaticsLive3D", "AutomaticsBudget", "AutomaticsLive3D");
                    Canvas.ForceUpdateCanvases(); camera.Render();
                    RectTransform safe=(RectTransform)Field("safeRoot").GetValue(panel)!;
                    RectTransform budget=root.GetComponentsInChildren<RectTransform>(false).Single(x=>x.name=="AutomaticsBudget");
                    RectTransform counterRow=budget.Find("Auto32CounterRow").GetComponent<RectTransform>();
                    Text budgetValue=counterRow.GetComponentsInChildren<Text>(false).Single(x=>x.name=="Budget");
                    Text moduleValue=counterRow.GetComponentsInChildren<Text>(false).Single(x=>x.name=="ModuleCount29");
                    var check=R1AutomaticsProgram.Check(before);
                    Assert.AreEqual((check.KnownBudget?check.Spent.ToString(System.Globalization.CultureInfo.InvariantCulture):"—")+" / 10",budgetValue.text.Replace('\u00a0',' '));
                    Assert.AreEqual((before.modules?.Length??0)+" / 4",moduleValue.text.Replace('\u00a0',' '));
                    Assert.AreEqual(2,counterRow.GetComponentsInChildren<Text>(false).Length);
                    foreach(Text value in new[]{budgetValue,moduleValue})
                    {
                        TestContext.WriteLine($"Focus32 counter physicalRT={texture.width}x{texture.height} global={global:R} name={value.name} text={value.text} font={value.fontSize} lines={value.cachedTextGenerator.lineCount} cull={value.canvasRenderer.cull} glyphVertices={value.canvasRenderer.GetMesh()?.vertexCount??0} width={value.rectTransform.rect.width:R} preferredWidth={value.preferredWidth:R} height={value.rectTransform.rect.height:R} preferredHeight={value.preferredHeight:R}");
                        Assert.AreEqual(Mathf.RoundToInt(14*global),value.fontSize);Assert.IsFalse(value.resizeTextForBestFit);
                        Assert.IsTrue(value.isActiveAndEnabled);Assert.IsFalse(value.canvasRenderer.cull);Assert.Greater(value.canvasRenderer.GetMesh()?.vertexCount??0,0);
                        Assert.AreEqual(1,value.cachedTextGenerator.lineCount);Assert.LessOrEqual(value.preferredWidth,value.rectTransform.rect.width+1);Assert.LessOrEqual(value.preferredHeight,value.rectTransform.rect.height+1);
                        var corners=new Vector3[4];value.rectTransform.GetWorldCorners(corners);
                        foreach(Vector3 point in corners)
                        {
                            Vector3 rowPoint=counterRow.InverseTransformPoint(point),safePoint=safe.InverseTransformPoint(point);
                            Assert.That(rowPoint.x,Is.InRange(counterRow.rect.xMin-.0001f,counterRow.rect.xMax+.0001f));Assert.That(rowPoint.y,Is.InRange(counterRow.rect.yMin-.0001f,counterRow.rect.yMax+.0001f));
                            Assert.That(safePoint.x,Is.InRange(safe.rect.xMin-.0001f,safe.rect.xMax+.0001f));Assert.That(safePoint.y,Is.InRange(safe.rect.yMin-.0001f,safe.rect.yMax+.0001f));
                        }
                    }
                    var valueCorners=new Vector3[4];budgetValue.rectTransform.GetWorldCorners(valueCorners);
                    Vector3 aMin=safe.InverseTransformPoint(valueCorners[0]),aMax=safe.InverseTransformPoint(valueCorners[2]);
                    moduleValue.rectTransform.GetWorldCorners(valueCorners);Vector3 bMin=safe.InverseTransformPoint(valueCorners[0]),bMax=safe.InverseTransformPoint(valueCorners[2]);
                    budget.GetWorldCorners(valueCorners);Vector3 budgetMin=safe.InverseTransformPoint(valueCorners[0]),budgetMax=safe.InverseTransformPoint(valueCorners[2]);
                    robot.rectTransform.GetWorldCorners(valueCorners);Vector3 robotMin=safe.InverseTransformPoint(valueCorners[0]),robotMax=safe.InverseTransformPoint(valueCorners[2]);
                    TestContext.WriteLine($"Focus32 counter boxes safe-local first=({aMin.x:R},{aMin.y:R})..({aMax.x:R},{aMax.y:R}) second=({bMin.x:R},{bMin.y:R})..({bMax.x:R},{bMax.y:R}) budget=({budgetMin.x:R},{budgetMin.y:R})..({budgetMax.x:R},{budgetMax.y:R}) robot=({robotMin.x:R},{robotMin.y:R})..({robotMax.x:R},{robotMax.y:R})");
                    Assert.IsFalse(Rect.MinMaxRect(aMin.x,aMin.y,aMax.x,aMax.y).Overlaps(Rect.MinMaxRect(bMin.x,bMin.y,bMax.x,bMax.y)),"Two rendered Auto32 counter values do not overlap.");
                    Assert.IsFalse(Rect.MinMaxRect(budgetMin.x,budgetMin.y,budgetMax.x,budgetMax.y).Overlaps(Rect.MinMaxRect(robotMin.x,robotMin.y,robotMax.x,robotMax.y)),"The fixed counter row never covers the actual robot viewport.");
                    foreach (Button point in points)
                    {
                        RectTransform rect = (RectTransform)point.transform;
                        Assert.GreaterOrEqual(rect.rect.width, 44); Assert.GreaterOrEqual(rect.rect.height, 44); Assert.IsTrue(point.IsInteractable());
                        string module = point.name.Substring("Auto32Point-".Length);
                        Assert.AreEqual(R1AutomaticsProgram.BudgetCosts[module].ToString(System.Globalization.CultureInfo.InvariantCulture), point.transform.Find("Label").GetComponent<Text>().text);
                        point.onClick.Invoke(); yield return null;
                        Assert.IsTrue(root.GetComponentsInChildren<Button>(false).Any(x => x.name == "Draft20Module-" + module));
                        RectTransform drawer=root.GetComponentsInChildren<RectTransform>(false).Single(x=>x.name=="Auto32Drawer");
                        Assert.LessOrEqual(drawer.rect.height, .72f*((RectTransform)drawer.parent).rect.height);
                        ScrollRect panelScroll=drawer.GetComponentInChildren<ScrollRect>();Assert.IsFalse(panelScroll.horizontal);
                        Assert.AreEqual(1,drawer.GetComponentsInChildren<Text>(false).Count(x=>x.text=="Модули"),"The drawer header is the only Modules heading.");
                        Transform selected=root.GetComponentsInChildren<Button>(false).Single(x=>x.name=="Draft20Module-"+module).transform;
                        Assert.IsTrue(RectTransformUtility.RectangleContainsScreenPoint(panelScroll.viewport,RectTransformUtility.WorldToScreenPoint(camera,selected.position),camera),"The selected existing module is actually in the drawer viewport.");
                        var focusable=(System.Collections.Generic.List<Button>)Field("visibleButtons").GetValue(panel)!;
                        Assert.IsFalse(focusable.Any(x=>x!=null && x.name.StartsWith("Auto32Point-",StringComparison.Ordinal)),"Background context points cannot take modal keyboard focus.");
                        Assert.AreEqual(original, Newtonsoft.Json.JsonConvert.SerializeObject(Field("draft20Blueprint").GetValue(panel)));
                        Assert.AreEqual(AutomaticsDraft20State.Empty, new AutomaticsDraft20Store(Local()).Load().State, "Context selection never installs/removes/saves a module.");
                        Assert.IsFalse(Button("Draft20Module-move").IsInteractable()); Assert.IsFalse(Button("Draft20Module-impulse").IsInteractable());
                        if (module == "repair") { yield return null; yield return null; Capture32("02-context-repair", "Auto32Close", "Draft20Module-repair"); }
                        Button("Auto32Close").onClick.Invoke(); yield return null;
                    }
                    Button("Auto32Modules").onClick.Invoke(); yield return null;
                    Button fifth=Button("Draft20Module-dash");
                    Assert.IsTrue(fifth.gameObject.activeInHierarchy,"The fifth module is visible independently of installation affordability.");
                    Assert.AreEqual(4,before.modules.Length);Assert.AreEqual(10,R1AutomaticsProgram.Check(before).Spent);
                    TestContext.WriteLine($"Focus32 beforeoptionalremoval modules={before.modules.Length} budget={R1AutomaticsProgram.Check(before).Spent} dashInteractable={fifth.IsInteractable()}; visibility and scroll reachability do not imply valid installation.");
                    ScrollRect modulesScroll=root.GetComponentsInChildren<ScrollRect>(false).Single(x=>x.name=="Auto32DrawerViewport");
                    modulesScroll.verticalNormalizedPosition=0;Canvas.ForceUpdateCanvases();
                    Assert.IsTrue(RectTransformUtility.RectangleContainsScreenPoint(modulesScroll.viewport,RectTransformUtility.WorldToScreenPoint(camera,Button("Draft20Module-dash").transform.position),camera));
                    Assert.IsTrue(Button("Draft20Module-repair").IsInteractable(),"Closing/reopening a view must restore the original optional removal guard.");
                    Button("Draft20Module-repair").onClick.Invoke(); yield return null; yield return null;
                    var saved = new AutomaticsDraft20Store(Local()).Load();
                    Assert.AreEqual(AutomaticsDraft20State.Loaded, saved.State); Assert.IsFalse(saved.Blueprint!.modules.Contains("repair"));
                    Assert.AreEqual(3,saved.Blueprint.modules.Length);Assert.AreEqual(7,R1AutomaticsProgram.Check(saved.Blueprint).Spent);
                    Assert.LessOrEqual(R1AutomaticsProgram.BudgetCosts["dash"]+R1AutomaticsProgram.Check(saved.Blueprint).Spent,10);
                    Assert.IsTrue(Button("Draft20Module-dash").IsInteractable(),"After removing Repair the original flow has both capacity and budget for Dash.");
                    Assert.IsFalse(Button("Draft20Module-move").IsInteractable());Assert.IsFalse(Button("Draft20Module-impulse").IsInteractable());
                    Button("Auto32Close").onClick.Invoke(); yield return null;
                    Button("Auto32Program").onClick.Invoke(); yield return null;
                    Assert.IsTrue(Button("Draft20Card-0").IsInteractable()); Assert.IsTrue(Button("Draft20Swap").IsInteractable());
                    yield return null; yield return null; Capture32("04-program", "Auto32Close", "Draft20Card-0", "Draft20Card-1", "Draft20Games", "Draft20Save");
                    string first = saved.Blueprint.cards[0].action, second = saved.Blueprint.cards[1].action;
                    Button("Draft20Swap").onClick.Invoke(); yield return null; yield return null;
                    saved = new AutomaticsDraft20Store(Local()).Load();
                    Assert.AreEqual(second, saved.Blueprint!.cards[0].action); Assert.AreEqual(first, saved.Blueprint.cards[1].action);
                    Button("Draft20Card-0").onClick.Invoke(); yield return null; Assert.AreEqual("auto-local-card20", panel.CurrentPage);
                    Button("Draft20CardDone").onClick.Invoke(); yield return null; yield return null;
                    Button? closeAfterEditor = root.GetComponentsInChildren<Button>(false).SingleOrDefault(x => x.name == "Auto32Close");
                    if (closeAfterEditor != null) { closeAfterEditor.onClick.Invoke(); yield return null; yield return null; }
                    Button("Draft20Save").onClick.Invoke(); yield return null; yield return null;
                    Assert.AreEqual("СОХРАНЕНО", Button("Draft20Save").transform.Find("Label").GetComponent<Text>().text);
                    Assert.AreEqual("Черновик сохранён", root.GetComponentsInChildren<Text>(false).Single(x => x.name == "AutoSaveState31").text);
                    string record = Path.Combine(scratch, "slot-A", AutomaticsDraft20Store.RecordName + R1PlatformSecurity.ProtectedExtension);
                    byte[] confirmed = File.ReadAllBytes(record);
                    saveProtector.FailWrites = true;
                    Button("Auto32Modules").onClick.Invoke(); yield return null;
                    Button("Draft20Module-shield").onClick.Invoke(); yield return null; yield return null;
                    Button("Auto32Close").onClick.Invoke(); yield return null; yield return null;
                    Button("Draft20Save").onClick.Invoke(); for (int i = 0; i < 5; i++) yield return null;
                    Assert.AreEqual("ПОВТОРИТЬ", Button("Draft20Save").transform.Find("Label").GetComponent<Text>().text);
                    Assert.IsTrue((bool)Field("draft20Unsaved").GetValue(panel)!);
                    Assert.That(File.ReadAllBytes(record), Is.EqualTo(confirmed));
                    string[] recoveryNames06 = { "Draft20ReopenSaved", "Draft20Games" };
                    string[] recoveryCopy06 = {
                        "Открыть сохранённый вариант · несохранённые изменения заменятся",
                        "К играм · несохранённые изменения не останутся" };
                    var recoveryRects06 = new Rect[2];
                    for (int action06 = 0; action06 < recoveryNames06.Length; action06++)
                    {
                        Button recovery06 = Button(recoveryNames06[action06]);
                        Assert.IsTrue(recovery06.IsInteractable());
                        Assert.AreSame(mainScroll.content, recovery06.transform.parent);
                        Assert.IsFalse(root.GetComponentsInChildren<Transform>(false).Any(x => x.name == "Auto32Drawer"));
                        Method("Reveal").Invoke(panel, new object[] { recovery06.transform });
                        for (int settle06 = 0; settle06 < 5; settle06++) yield return null;
                        Canvas.ForceUpdateCanvases(); camera.Render();
                        Text caption06 = recovery06.transform.Find("Label").GetComponent<Text>();
                        RectTransform hit06 = (RectTransform)recovery06.transform;
                        Assert.AreEqual(recoveryCopy06[action06], caption06.text);
                        Assert.IsFalse(caption06.resizeTextForBestFit);
                        Assert.That(hit06.rect.width, Is.EqualTo(safe.rect.width - 24f).Within(1f));
                        Assert.GreaterOrEqual(hit06.rect.height, 48f);
                        Assert.LessOrEqual(caption06.preferredHeight, caption06.rectTransform.rect.height + 1f);
                        Mesh ink06 = caption06.canvasRenderer.GetMesh(); Assert.IsNotNull(ink06);
                        Vector3[] inkPoints06 = ink06.vertices; int[] inkTriangles06 = ink06.triangles;
                        int painted06 = 0;
                        for (int triangle06 = 0; triangle06 + 2 < inkTriangles06.Length; triangle06 += 3)
                        {
                            Vector3 a06 = inkPoints06[inkTriangles06[triangle06]], b06 = inkPoints06[inkTriangles06[triangle06 + 1]], c06 = inkPoints06[inkTriangles06[triangle06 + 2]];
                            if (Vector3.Cross(b06 - a06, c06 - a06).sqrMagnitude < .00000001f) continue;
                            for (int corner06 = 0; corner06 < 3; corner06++)
                            {
                                Vector3 local06 = hit06.InverseTransformPoint(caption06.transform.TransformPoint(inkPoints06[inkTriangles06[triangle06 + corner06]]));
                                Assert.That(local06.x, Is.InRange(hit06.rect.xMin - 1f, hit06.rect.xMax + 1f));
                                Assert.That(local06.y, Is.InRange(hit06.rect.yMin - 1f, hit06.rect.yMax + 1f));
                                painted06++;
                            }
                        }
                        Assert.Greater(painted06, 4);
                        Rect bounds06 = ScreenRect(hit06);
                        Assert.IsFalse(bounds06.Overlaps(ScreenRect((RectTransform)Button("Draft20Save").transform.parent)));
                        Assert.IsFalse(bounds06.Overlaps(ScreenRect(root.GetComponentsInChildren<Text>(false).Single(x => x.name == "AutoSaveState31").rectTransform)));
                        var corners06 = new Vector3[4]; hit06.GetWorldCorners(corners06);
                        Vector3 low06 = mainScroll.content.InverseTransformPoint(corners06[0]), high06 = mainScroll.content.InverseTransformPoint(corners06[2]);
                        recoveryRects06[action06] = Rect.MinMaxRect(low06.x, low06.y, high06.x, high06.y);
                        Capture32(action06 == 0 ? "05-failed-reopen-readable" : "06-failed-leave-readable", recoveryNames06[action06], "Draft20Save", "AutoSaveState31");
                        TestContext.WriteLine("Recovery06 " + Newtonsoft.Json.JsonConvert.SerializeObject(new {
                            name = recovery06.name, full_caption = caption06.text, font_size = caption06.fontSize,
                            preferred_height = caption06.preferredHeight, allocated_height = caption06.rectTransform.rect.height,
                            hit = RectData(hit06.rect), screen = RectData(bounds06), painted_vertices = painted06,
                            old_record_unchanged = File.ReadAllBytes(record).SequenceEqual(confirmed) }));
                    }
                    Assert.IsFalse(recoveryRects06[0].Overlaps(recoveryRects06[1]), "Recovery choices remain separate original main-flow controls.");
                    Assert.That(File.ReadAllBytes(record), Is.EqualTo(confirmed));
                    saveProtector.FailWrites = false;
                    Button("Draft20Save").onClick.Invoke(); for (int i = 0; i < 5; i++) yield return null;
                    Assert.AreEqual("СОХРАНЕНО", Button("Draft20Save").transform.Find("Label").GetComponent<Text>().text);
                    string restored = Newtonsoft.Json.JsonConvert.SerializeObject(new AutomaticsDraft20Store(Local()).Load().Blueprint);
                    Button("Auto32Program").onClick.Invoke(); yield return null; yield return null;
                    for (int settle34 = 0; settle34 < 5; settle34++) yield return null;
                    ScrollRect program34 = root.GetComponentsInChildren<ScrollRect>(false).Single(x => x.name == "Auto32DrawerViewport");
                    Button return34 = Button("Draft20Games"); Rect returnBeforeScroll34 = ScreenRect((RectTransform)return34.transform);
                    Assert.Greater(program34.content.rect.height, program34.viewport.rect.height + 1, "Use the original long first-always warning/program, not an empty scroll fixture.");
                    float topOffset34 = 0;
                    byte[] beforeReturn34 = File.ReadAllBytes(record);
                    foreach (float scrollPosition34 in new[] { 1f, 0f })
                    {
                        program34.verticalNormalizedPosition = scrollPosition34;
                        for (int settle34 = 0; settle34 < 5; settle34++) yield return null;
                        if (scrollPosition34 == 1) topOffset34 = program34.content.anchoredPosition.y;
                        else Assert.Greater(Mathf.Abs(program34.content.anchoredPosition.y - topOffset34), 1, "The real program body must actually move while return stays fixed.");
                        Rect afterScroll34 = ScreenRect((RectTransform)return34.transform);
                        Assert.That(afterScroll34.xMin, Is.EqualTo(returnBeforeScroll34.xMin).Within(.1f));
                        Assert.That(afterScroll34.yMin, Is.EqualTo(returnBeforeScroll34.yMin).Within(.1f), "Return must stay fixed when long program content scrolls.");
                        Assert.That(File.ReadAllBytes(record), Is.EqualTo(beforeReturn34), "Viewing/scrolling never edits the stored draft.");
                        Capture32(scrollPosition34 == 1 ? "07-fixed-return-top" : "08-fixed-return-bottom", "Auto32Close", "Draft20Games", "Draft20Save", "AutoSaveState31");
                    }
                    Button("Draft20Games").onClick.Invoke(); yield return null;
                    Assert.AreEqual("games", panel.CurrentPage); Assert.That(File.ReadAllBytes(record), Is.EqualTo(beforeReturn34));
                    Button("AutomaticsLocalDraft").onClick.Invoke(); for (int i = 0; i < 5; i++) yield return null;
                    Assert.AreEqual(restored, Newtonsoft.Json.JsonConvert.SerializeObject(Field("draft20Blueprint").GetValue(panel)));
                    Assert.AreEqual(7, captures);
                    byte[] retriedRecord06 = File.ReadAllBytes(record);
                    Assert.That(retriedRecord06, Is.Not.EqualTo(confirmed));
                    saveProtector.FailWrites = true;
                    Button("Auto32Modules").onClick.Invoke(); yield return null;
                    Button("Draft20Module-repair").onClick.Invoke(); yield return null; yield return null;
                    Button("Auto32Close").onClick.Invoke(); yield return null; yield return null;
                    Button("Draft20Save").onClick.Invoke(); for (int i = 0; i < 5; i++) yield return null;
                    Assert.IsTrue((bool)Field("draft20Unsaved").GetValue(panel)!);
                    Assert.That(File.ReadAllBytes(record), Is.EqualTo(retriedRecord06));
                    Button("Draft20ReopenSaved").onClick.Invoke(); for (int i = 0; i < 5; i++) yield return null;
                    Assert.IsFalse((bool)Field("draft20Unsaved").GetValue(panel)!);
                    Assert.AreEqual(restored, Newtonsoft.Json.JsonConvert.SerializeObject(Field("draft20Blueprint").GetValue(panel)));
                    Assert.That(File.ReadAllBytes(record), Is.EqualTo(retriedRecord06));
                    Button("Auto32Modules").onClick.Invoke(); yield return null;
                    Button("Draft20Module-repair").onClick.Invoke(); yield return null; yield return null;
                    Button("Auto32Close").onClick.Invoke(); yield return null; yield return null;
                    Button("Draft20Save").onClick.Invoke(); for (int i = 0; i < 5; i++) yield return null;
                    var staleReopen06 = Button("Draft20ReopenSaved").onClick;
                    string unsavedBeforeClose34 = Newtonsoft.Json.JsonConvert.SerializeObject(Field("draft20Blueprint").GetValue(panel));
                    Button("Auto32Program").onClick.Invoke(); for (int settle34 = 0; settle34 < 5; settle34++) yield return null;
                    Assert.AreEqual(recoveryCopy06[1], Button("Draft20Games").transform.Find("Label").GetComponent<Text>().text);
                    Button("Auto32Close").onClick.Invoke(); for (int settle34 = 0; settle34 < 5; settle34++) yield return null;
                    Assert.IsTrue((bool)Field("draft20Unsaved").GetValue(panel)!);
                    Assert.AreEqual(unsavedBeforeClose34, Newtonsoft.Json.JsonConvert.SerializeObject(Field("draft20Blueprint").GetValue(panel)), "Closing Program cancels navigation without discarding screen edits.");
                    Assert.That(File.ReadAllBytes(record), Is.EqualTo(retriedRecord06));
                    Button("Auto32Program").onClick.Invoke(); for (int settle34 = 0; settle34 < 5; settle34++) yield return null;
                    Capture32("09-fixed-unsaved-return", "Auto32Close", "Draft20Games", "Draft20Save", "AutoSaveState31");
                    Field("busy").SetValue(panel, true);
                    Button("Draft20Games").onClick.Invoke();
                    Assert.AreEqual("auto-local-draft20", panel.CurrentPage, "The unchanged handler must retain its busy/pending fence.");
                    Assert.AreEqual(unsavedBeforeClose34, Newtonsoft.Json.JsonConvert.SerializeObject(Field("draft20Blueprint").GetValue(panel)));
                    Assert.That(File.ReadAllBytes(record), Is.EqualTo(retriedRecord06));
                    Field("busy").SetValue(panel, false);
                    Button("Draft20Games").onClick.Invoke(); yield return null;
                    Assert.AreEqual("games", panel.CurrentPage);
                    Assert.AreEqual(8, captures);
                    Assert.That(File.ReadAllBytes(record), Is.EqualTo(retriedRecord06));
                    saveProtector.FailWrites = false;
                    Button("AutomaticsLocalDraft").onClick.Invoke(); for (int i = 0; i < 5; i++) yield return null;
                    Assert.AreEqual(restored, Newtonsoft.Json.JsonConvert.SerializeObject(Field("draft20Blueprint").GetValue(panel)));
                    var stale = Button("Auto32Point-shield").onClick;
                    Field("local").SetValue(panel, Local("B")); Field("slot").SetValue(panel, "B");
                    stale.Invoke(); staleReopen06.Invoke(); yield return null;
                    Assert.That(File.ReadAllBytes(record), Is.EqualTo(retriedRecord06));
                    Assert.AreEqual(AutomaticsDraft20State.Empty, new AutomaticsDraft20Store(Local("B")).Load().State);
                    Assert.IsNull(Field("api").GetValue(panel)); Assert.IsNull(Field("credentials").GetValue(panel)); Assert.IsNull(Field("match").GetValue(panel));
                    Rect actualSafe = ((RectTransform)Field("safeRoot").GetValue(panel)!).rect;
                    TestContext.WriteLine($"Focus32 physicalRT={texture.width}x{texture.height} canvasLogical={((RectTransform)canvas.transform).rect.width:R}x{((RectTransform)canvas.transform).rect.height:R} safeLogical=({actualSafe.x:R},{actualSafe.y:R},{actualSafe.width:R},{actualSafe.height:R}) canvasScale={canvas.scaleFactor:R} referenceWidth={scaler.referenceResolution.x:R} Screen={Screen.width}x{Screen.height} ScreenSafe=({Screen.safeArea.x:R},{Screen.safeArea.y:R},{Screen.safeArea.width:R},{Screen.safeArea.height:R}) global={global:R} robot={robotWidth:R}x{robotHeight:R} points=4 contextReadOnly=true actualEditSave=true staleProfileGuard=true. Three physical RT widths are not three logical profiles.");
                }
                finally
                {
                    camera.targetTexture = null; canvas.worldCamera = null; texture.Release(); UnityEngine.Object.DestroyImmediate(texture);
                    UnityEngine.Object.DestroyImmediate(root); root = null;
                    Application.logMessageReceived -= warningHandler06;
                    TestContext.WriteLine("Recovery06 runtime diagnostics: " + string.Join("\n", runtimeWarnings06));
                    Assert.IsEmpty(runtimeWarnings06, string.Join("\n", runtimeWarnings06));
                }
            }
        }
    }
}
