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
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
namespace Dvoroviki.R1.Tests
{
    public sealed class LocalResume20PlayflowTests
    {
        private sealed class Protector : IPayloadProtector
        { public byte[] Protect(byte[] b)=>(byte[])b.Clone();public byte[] Unprotect(byte[] b)=>(byte[])b.Clone(); }
        private static FieldInfo Field(string name)=>typeof(R1Panel).GetField(name,BindingFlags.NonPublic|BindingFlags.Instance)!;
        private static object? Call(R1Panel panel,string name,params object[] args)=>typeof(R1Panel).GetMethod(name,BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(panel,args);
        private sealed class Fixture : IDisposable
        {
            public readonly GameObject Root=new GameObject("LocalResume20Playflow");
            public readonly R1Panel Panel;
            public readonly R1LocalProfile Local;
            public Fixture(string path,string slot="A")
            {
                Panel=Root.AddComponent<R1Panel>();Panel.Configure(Path.Combine(path,"legacy"),path,()=>{});
                Local=new R1LocalProfile(path,slot,new Protector());Field("local").SetValue(Panel,Local);Field("slot").SetValue(Panel,slot);
            }
            public Button Button(string name)=>Root.GetComponentsInChildren<Button>(false).Single(x=>x.name==name);
            public bool Has(string name)=>Root.GetComponentsInChildren<Transform>(false).Any(x=>x.name==name);
            public void Click(string name){var b=Button(name);Assert.IsTrue(b.IsInteractable(),name);b.onClick.Invoke();}
            public void Open(string page)=>Panel.Open(page,Local.Slot,1);
            public void Dispose()=>UnityEngine.Object.DestroyImmediate(Root); // Only own synthetic namespace retained.
        }
        private static JObject AssertReadingLayout20(GameObject host, R1Panel panel)
        {
            Text body = host.GetComponentsInChildren<Text>(false).Single(x => x.name == "ReadingStoryBody20");
            var current = (R1Story.Presentation)Field("presentation").GetValue(panel)!;
            int pageIndex = (int)Field("storyPage").GetValue(panel)!;
            Assert.AreEqual(current.Pages[pageIndex].Text, body.text, "The full story text must remain intact.");
            Assert.AreEqual(150, Field("readingTextPercent20").GetValue(panel));
            Assert.AreEqual(27, body.fontSize);Assert.IsFalse(body.resizeTextForBestFit);
            Assert.AreEqual(HorizontalWrapMode.Wrap, body.horizontalOverflow);
            Assert.AreEqual(VerticalWrapMode.Overflow, body.verticalOverflow);
            Assert.Greater(body.rectTransform.rect.width, 0);
            Assert.Greater(body.preferredHeight, 0);
            Assert.GreaterOrEqual(body.rectTransform.rect.height + .5f, body.preferredHeight,
                "Reading body must reserve the actual height of every rendered line at current width.");
            ScrollRect scroll = host.GetComponentInChildren<ScrollRect>(true);
            RectTransform content = scroll.content;Assert.IsTrue(scroll.vertical);
            Transform bodyBlock = body.transform.parent;
            Assert.AreEqual("ReadingPaper25", bodyBlock.name);
            Assert.AreEqual(content, bodyBlock.parent);
            var corners = new Vector3[4];body.rectTransform.GetWorldCorners(corners);
            float bodyBottom = content.InverseTransformPoint(corners[0]).y;
            var following = new JArray();
            foreach (Transform child in content)
            {
                if (!child.gameObject.activeSelf || child.GetSiblingIndex() <= bodyBlock.GetSiblingIndex()) continue;
                ((RectTransform)child).GetWorldCorners(corners);
                float top = content.InverseTransformPoint(corners[1]).y;
                float bottom = content.InverseTransformPoint(corners[0]).y;
                Assert.LessOrEqual(top, bodyBottom + .5f, child.name + " must begin below the complete story body.");
                Assert.GreaterOrEqual(bottom + .5f, content.rect.yMin, child.name + " must be reachable inside scroll content.");
                following.Add(new JObject { ["name"] = child.name, ["top"] = top, ["bottom"] = bottom });
            }
            Assert.Greater(following.Count, 0);
            Assert.IsTrue(host.GetComponentsInChildren<Button>(false).Any(x => x.name == "ReadingDecrease29"));
            Assert.IsTrue(host.GetComponentsInChildren<Button>(false).Any(x => x.name == "ReadingIncrease29"));
            Assert.IsFalse(host.GetComponentsInChildren<Button>(false).Any(x => x.name == "ReadingSize100" || x.name == "ReadingSize125" || x.name == "ReadingSize150"));
            return new JObject { ["page"] = panel.CurrentPage, ["text_characters"] = body.text.Length,
                ["font_size"] = body.fontSize, ["body_width"] = body.rectTransform.rect.width,
                ["body_height"] = body.rectTransform.rect.height, ["native_preferred_height"] = body.preferredHeight,
                ["legacy_heading_measure_now"] = (float)Call(panel,"Measure",body.text,body.fontSize)! + 12,
                ["canvas_scale"] = host.GetComponentInChildren<Canvas>(true).scaleFactor,
                ["body_bottom"] = bodyBottom, ["content_height"] = content.rect.height, ["following"] = following };
        }
        // Existing CurrentAutomaticsFullCanvasCaptureTests camera/viewport mechanism, scoped to beta20.
        private static IEnumerator Capture20(GameObject host, R1Panel panel, string file, string? reveal, params string[] visible)
        {
#if UNITY_EDITOR
            Assert.AreEqual(UnityEditor.BuildTarget.StandaloneWindows64, UnityEditor.EditorUserBuildSettings.activeBuildTarget);
#endif
            bool compactFollowup = file.StartsWith("compact01-", StringComparison.Ordinal);
            string project = compactFollowup ? "X:/DvorovikiBuilds/dv-ui24-20261113/client24" : "X:/DvorovikiBuilds/dv-beta20-20261111/pc20/client";
            string output = compactFollowup ? "X:/Workspace/Source/Дворовики/reports/DV-PLAYABLE-C08/BETA01/home-finish26/revision29/compact-followup01/runtime-ui29-compact-followup01" : "X:/DvorovikiBuilds/dv-beta20-20261111/pc20/capture/run04";
            if (compactFollowup)
            {
                Assert.That(Environment.GetCommandLineArgs(), Does.Contain("--ui29-compact=followup01"));
                Assert.That(Environment.GetCommandLineArgs().Where(x => x.StartsWith("--mvp-proof-session=", StringComparison.Ordinal)).ToArray(),
                    Is.EqualTo(new[] { "--mvp-proof-session=8892fda52404470785e5b31a6bcbd61b" }));
                Assert.IsTrue(Directory.Exists("X:/DvorovikiBuilds/dv-ui24-20261113/native/ui29-compact-followup01"), "Assigned runner must claim this fresh output.");
                Directory.CreateDirectory(output);
            }
            Assert.AreEqual(project + "/Assets", Application.dataPath.Replace('\\', '/'));
            Assert.IsTrue(Directory.Exists(output), "Runner must exclusively claim the fresh output directory.");
            string destination = Path.Combine(output, file);
            Assert.IsFalse(File.Exists(destination));
            Canvas canvas = host.GetComponentsInChildren<Canvas>(true).Single();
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
                camera.orthographic = true; camera.orthographicSize = 457.5f; camera.nearClipPlane = .01f; camera.farClipPlane = 10;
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
                    Assert.IsTrue(RectTransformUtility.RectangleContainsScreenPoint(element.IsChildOf(scroll.content)?scroll.viewport:(RectTransform)canvas.transform, point, camera), name + " must be visible in its actual scroll or fixed region");
                    RawImage? stage = element.GetComponent<RawImage>();
                    if (stage != null) { Assert.IsTrue(stage.enabled); Assert.IsInstanceOf<RenderTexture>(stage.texture); Assert.IsTrue(((RenderTexture)stage.texture).IsCreated()); }
                }
                JObject? readingLayout = null;
                if (panel.CurrentPage == "story-page" && !compactFollowup) readingLayout = AssertReadingLayout20(host,panel);
                if (panel.CurrentPage == "story-page" && compactFollowup)
                {
                    Text body = host.GetComponentsInChildren<Text>(false).Single(x => x.name == "ReadingStoryBody20");
                    var presentation = (R1Story.Presentation)Field("presentation").GetValue(panel)!;
                    int page = (int)Field("storyPage").GetValue(panel)!;
                    Assert.AreEqual(presentation.Pages[page].Text, body.text);
                    Assert.AreEqual(Mathf.RoundToInt(18 * (int)Field("readingTextPercent20").GetValue(panel)! / 100f * (float)Field("scale").GetValue(panel)!), body.fontSize);
                    Assert.GreaterOrEqual(body.rectTransform.rect.height + .5f, body.preferredHeight);
                    Assert.IsFalse(host.GetComponentsInChildren<Button>(false).Any(x => x.name == "ReadingSize100" || x.name == "ReadingSize125" || x.name == "ReadingSize150"));
                    readingLayout = new JObject { ["full_text_characters"] = body.text.Length, ["page"] = page,
                        ["body_font"] = body.fontSize, ["body_height"] = body.rectTransform.rect.height, ["preferred_height"] = body.preferredHeight };
                }
                RenderTexture? previous = RenderTexture.active;
                var pixels = new Texture2D(412, 915, TextureFormat.RGB24, false);
                try
                {
                    if (compactFollowup) camera.Render();
                    RenderTexture.active = target; pixels.ReadPixels(new Rect(0, 0, 412, 915), 0, 0); pixels.Apply();
                    Assert.Greater(pixels.GetPixels32().Select(c => ((int)c.r << 16) | ((int)c.g << 8) | c.b).Distinct().Take(65).Count(), 64);
                    byte[] bytes = pixels.EncodeToPNG();
                    using (var stream = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None)) stream.Write(bytes, 0, bytes.Length);
                    string metadata = Newtonsoft.Json.JsonConvert.SerializeObject(new { file, width = 412, height = 915,
                        page = panel.CurrentPage, visible, bytes = bytes.Length,
                        actual_global_scale = (float)Field("scale").GetValue(panel)!,
                        actual_canvas_width = ((RectTransform)canvas.transform).rect.width,
                        actual_canvas_height = ((RectTransform)canvas.transform).rect.height, source = "production full Canvas camera RenderTexture/ReadPixels",
                        synthetic_local_profile = true, real_match = false, phone = false, reading_layout = readingLayout }, Newtonsoft.Json.Formatting.Indented);
                    using (var stream = new FileStream(destination + ".json", FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    using (var writer = new StreamWriter(stream)) writer.Write(metadata);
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
                    Call(panel, "Layout");
                    Canvas.ForceUpdateCanvases(); originalScroll.verticalNormalizedPosition = oldScrollPosition;
                }
                camera.targetTexture = null; target.Release(); UnityEngine.Object.Destroy(target); UnityEngine.Object.Destroy(cameraHost);
            }
        }
        private static string Storage()=>Path.Combine(Application.temporaryCachePath,"local-resume20-ui",Guid.NewGuid().ToString("N"));

        [UnityTest] public IEnumerator ReadingDecrease29KeepsFullPageScrollBookmarkAndIndependentGlobalScale()
        {
            foreach(float global in new[]{1f,1.5f})
            {
                string path=Storage();
                using(var f=new Fixture(path))
                {
                    var story=f.Panel.Catalogue.Stories[0];var presentation=story.Presentations[0];
                    f.Local.SaveReading(story.Id,story.Family,presentation.Id,1,false);
                    f.Panel.Open("stories","A",global);f.Click("ContinueStory20");yield return null;
                    Canvas.ForceUpdateCanvases();yield return null;
                    var body=f.Root.GetComponentsInChildren<Text>(false).Single(x=>x.name=="ReadingStoryBody20");
                    ScrollRect scroll=f.Root.GetComponentInChildren<ScrollRect>(true);scroll.verticalNormalizedPosition=.57f;
                    byte[] bookmark=File.ReadAllBytes(Path.Combine(path,"slot-A","reading"+R1PlatformSecurity.ProtectedExtension));
                    Assert.IsFalse(f.Has("ReadingSize100") || f.Has("ReadingSize125") || f.Has("ReadingSize150"));
                    var controls=f.Root.GetComponentsInChildren<RectTransform>(false).Single(x=>x.name=="ReadingSizeControls29");
                    Text sizeStatus=f.Root.GetComponentsInChildren<Text>(false).Single(x=>x.name=="ReadingSizeStatus29");
                    Assert.AreEqual(controls,sizeStatus.transform.parent);Assert.AreEqual(3,sizeStatus.transform.GetSiblingIndex());
                    Assert.AreEqual(2,controls.GetComponentsInChildren<Button>(false).Length);
                    Assert.LessOrEqual(sizeStatus.preferredHeight,sizeStatus.rectTransform.rect.height+1);
                    Assert.LessOrEqual(sizeStatus.preferredWidth,sizeStatus.rectTransform.rect.width+1);
                    foreach(Button control in controls.GetComponentsInChildren<Button>(false))
                    { Assert.GreaterOrEqual(((RectTransform)control.transform).rect.width,44);Assert.GreaterOrEqual(((RectTransform)control.transform).rect.height,44); }
                    yield return Capture20(f.Root, f.Panel, "compact01-reader-" + Mathf.RoundToInt(global * 100) + "-top.png",
                        "ReadingSizeControls29", "ReadingDecrease29", "ReadingIncrease29");
                    yield return Capture20(f.Root, f.Panel, "compact01-reader-" + Mathf.RoundToInt(global * 100) + "-bottom.png",
                        "Evening", "Evening");
                    Assert.That(scroll.verticalNormalizedPosition, Is.EqualTo(.57f).Within(.01f), "Capture restores the original reading scroll.");
                    string text=body.text;int oldSize=body.fontSize;
                    f.Click("ReadingDecrease29");yield return null;yield return null;
                    Assert.AreSame(body,f.Root.GetComponentsInChildren<Text>(false).Single(x=>x.name=="ReadingStoryBody20"));
                    Assert.AreEqual(text,body.text);Assert.AreEqual(presentation.Pages[1].Text,body.text);
                    Assert.Less(body.fontSize,oldSize);Assert.AreEqual(Mathf.RoundToInt(16*global),body.fontSize);
                    Assert.AreEqual(global,Field("scale").GetValue(f.Panel));Assert.AreEqual(1,Field("storyPage").GetValue(f.Panel));
                    Assert.That(scroll.verticalNormalizedPosition,Is.EqualTo(.57f).Within(.01f));
                    Assert.That(File.ReadAllBytes(Path.Combine(path,"slot-A","reading"+R1PlatformSecurity.ProtectedExtension)),Is.EqualTo(bookmark));
                    Assert.AreEqual(89,f.Local.LoadReadingPreferences20().TextPercent);
                    f.Click("ReadingDecrease29");yield return null;yield return null;
                    Assert.AreEqual(Mathf.RoundToInt(14*global),body.fontSize);Assert.IsFalse(f.Button("ReadingDecrease29").IsInteractable());
                    f.Button("ReadingDecrease29").onClick.Invoke();Assert.AreEqual(78,f.Local.LoadReadingPreferences20().TextPercent);
                    foreach(int expectedPercent in new[]{89,100,111,125,150})
                    {
                        f.Click("ReadingIncrease29");yield return null;yield return null;
                        Assert.AreEqual(expectedPercent,f.Local.LoadReadingPreferences20().TextPercent);
                        Assert.AreEqual((18*expectedPercent/100f).ToString("0.#"),sizeStatus.text);
                        Assert.LessOrEqual(sizeStatus.preferredWidth,sizeStatus.rectTransform.rect.width+1);
                        Assert.AreEqual(Mathf.RoundToInt(18*expectedPercent/100f*global),body.fontSize);
                        Assert.AreEqual(text,body.text);Assert.AreEqual(1,Field("storyPage").GetValue(f.Panel));
                        Assert.That(File.ReadAllBytes(Path.Combine(path,"slot-A","reading"+R1PlatformSecurity.ProtectedExtension)),Is.EqualTo(bookmark));
                    }
                    Assert.IsFalse(f.Button("ReadingIncrease29").IsInteractable());
                    f.Click("Evening");yield return null;yield return null;Assert.IsTrue(f.Local.LoadReadingPreferences20().Evening);
                    Assert.AreEqual(150,f.Local.LoadReadingPreferences20().TextPercent);
                    foreach(int expectedPercent in new[]{125,111,100,89,78})
                    {
                        f.Click("ReadingDecrease29");yield return null;yield return null;
                        Assert.AreEqual(expectedPercent,f.Local.LoadReadingPreferences20().TextPercent);Assert.IsTrue(f.Local.LoadReadingPreferences20().Evening);
                    }
                    f.Click("StoryNext");yield return null;Assert.AreEqual(2,Field("storyPage").GetValue(f.Panel));
                    f.Click("StoryPrevious");yield return null;Assert.AreEqual(1,Field("storyPage").GetValue(f.Panel));
                    Assert.AreEqual(78,Field("readingTextPercent20").GetValue(f.Panel));
                    Button stale=f.Button("ReadingIncrease29");f.Panel.Close();stale.onClick.Invoke();
                    Assert.AreEqual(78,f.Local.LoadReadingPreferences20().TextPercent);
                }
                using(var f=new Fixture(path))
                {
                    f.Panel.Open("stories","A",global);Assert.IsTrue(f.Has("ReadingSize100") && f.Has("ReadingSize125") && f.Has("ReadingSize150"));
                    f.Click("ContinueStory20");yield return null;
                    Assert.AreEqual(78,Field("readingTextPercent20").GetValue(f.Panel));Assert.AreEqual(1,Field("storyPage").GetValue(f.Panel));
                    Assert.AreEqual(Mathf.RoundToInt(14*global),f.Root.GetComponentsInChildren<Text>(false).Single(x=>x.name=="ReadingStoryBody20").fontSize);
                    Assert.IsNull(Field("api").GetValue(f.Panel));Assert.IsFalse(Directory.Exists(f.Local.QueueRoot));
                }
            }
        }

        [UnityTest] public IEnumerator Auto29BackdropIsOneScreenCoverBehindScrollAndSaveWithActualTransparent3D()
        {
            foreach(float global in new[]{1f,1.5f})
            using(var f=new Fixture(Storage()))
            {
                f.Panel.Open("menu","A",global);Call(f.Panel,"ShowAutomaticsDraft20");yield return null;yield return null;
                var canvas=f.Root.GetComponentInChildren<Canvas>(true);
                var backdrop=f.Root.GetComponentsInChildren<RawImage>(false).Single(x=>x.name=="AutomaticsScreenEnvironment29");
                Assert.AreEqual(canvas.transform,backdrop.transform.parent);Assert.IsFalse(backdrop.raycastTarget);
                Assert.AreEqual(Vector2.zero,backdrop.rectTransform.anchorMin);Assert.AreEqual(Vector2.one,backdrop.rectTransform.anchorMax);
                Assert.Less(backdrop.transform.GetSiblingIndex(),canvas.transform.Find("SafeArea").GetSiblingIndex());
                Rect crop=backdrop.uvRect;ScrollRect scroll=f.Root.GetComponentInChildren<ScrollRect>(true);
                scroll.verticalNormalizedPosition=0;yield return null;Assert.AreEqual(crop,backdrop.uvRect);
                Assert.AreEqual("AutomaticsFooter28",f.Button("Draft20Save").transform.parent.name);
                Assert.IsNull(f.Button("Draft20Save").transform.parent.GetComponent<Image>());
                var scene=(AutomaticsWorkshopView)Field("autoWorkshop").GetValue(f.Panel)!;
                var camera=(Camera)typeof(AutomaticsWorkshopView).GetField("view",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(scene)!;
                Assert.AreEqual(0,camera.backgroundColor.a);
                var stage=f.Root.GetComponentsInChildren<RawImage>(false).Single(x=>x.name=="AutomaticsLive3D");
                Assert.IsInstanceOf<RenderTexture>(stage.texture);Assert.AreEqual(0,stage.transform.parent.GetComponent<Image>().color.a);
                var world=(GameObject)typeof(AutomaticsWorkshopView).GetField("world",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(scene)!;
                Assert.IsNotNull(world.transform.Find("ModularRobotA"));Assert.IsNotNull(world.transform.Find("Raised_7x5_ServerBoard"));
                Camera nativeCamera=camera;scene.SetScreenBackdrop29(false);Assert.AreEqual(1,nativeCamera.backgroundColor.a);
                scene.SetScreenBackdrop29(true);Assert.AreEqual(0,nativeCamera.backgroundColor.a);
                // Synthetic presentation composition reuses the real program rows; no fabricated battle or reward.
                Field("page").SetValue(f.Panel,"auto-replay");Call(f.Panel,"Begin","Arena29 synthetic presentation",true);
                Call(f.Panel,"SetAutomaticsStyle",true);
                var labels=(Text[])Call(f.Panel,"AutoProgramRows",R1AutomaticsProgram.Default(),false)!;
                Transform[] rows=labels.Select(x=>x.transform.parent).ToArray();yield return null;yield return null;
                var plate=f.Root.GetComponentsInChildren<Image>(false).Single(x=>x.name=="ArenaProgramPlate29");
                Assert.AreSame(scroll.content,plate.transform.parent);Assert.IsFalse(plate.raycastTarget);
                Assert.AreSame(Resources.Load<Sprite>("UiRevision29/auto/arena-program-transparent"),plate.sprite);
                foreach(Transform row in rows)
                { Assert.AreSame(scroll.content,row.parent);Assert.IsNull(row.GetComponent<Image>().sprite); }
                Assert.Less(rows[0].GetSiblingIndex(),rows[1].GetSiblingIndex());
                var active=new Color32(214,231,255,255);rows[0].GetComponent<Image>().color=active;yield return null;
                Assert.AreEqual(active,(Color32)rows[0].GetComponent<Image>().color);
                var sign=f.Root.GetComponentsInChildren<Image>(false).Single(x=>x.name=="AutoArenaSign29");
                Assert.AreSame(Resources.Load<Sprite>("UiRevision29/auto/arena-sign-reference"),sign.sprite);Assert.IsTrue(sign.preserveAspect);
                Call(f.Panel,"ShowStories");yield return null;Assert.IsTrue(backdrop==null || !backdrop.gameObject.activeInHierarchy);
                Assert.IsNull(Field("api").GetValue(f.Panel));Assert.IsFalse(Directory.Exists(f.Local.QueueRoot));
            }
        }

        [UnityTest] public IEnumerator ContinueStoryRestoresLatestPagePreferencesAndEveningExit()
        {
            string path=Storage();string storyId,presentationId;
            using(var f=new Fixture(path))
            {
                var first=f.Panel.Catalogue.Stories[0];var latest=f.Panel.Catalogue.Stories[1];storyId=latest.Id;presentationId=latest.Presentations[1].Id;
                f.Local.SaveReading(first.Id,first.Family,first.Presentations[0].Id,1,false);
                f.Local.SaveReading(latest.Id,latest.Family,presentationId,1,false);
                f.Open("stories");f.Click("ReadingSize150");f.Click("Evening");f.Panel.Close();
            }
            using(var f=new Fixture(path))
            {
                f.Open("stories");yield return Capture20(f.Root,f.Panel,"01-stories-continue.png","ContinueStory20","ContinueStory20");
                f.Click("ContinueStory20");yield return null;
                Assert.AreEqual("story-page",f.Panel.CurrentPage);Assert.AreEqual(storyId,((R1Story)Field("story").GetValue(f.Panel)!).Id);
                Assert.AreEqual(presentationId,((R1Story.Presentation)Field("presentation").GetValue(f.Panel)!).Id);Assert.AreEqual(1,Field("storyPage").GetValue(f.Panel));
                Assert.AreEqual(150,Field("readingTextPercent20").GetValue(f.Panel));Assert.AreEqual(true,Field("evening").GetValue(f.Panel));
                Assert.IsTrue(f.Root.GetComponentsInChildren<Text>(false).Any(x=>x.name=="ReadingStoryBody20" && x.fontSize==27));
                // Check ordinary production layout before capture changes Canvas mode/scaler/viewport.
                Canvas.ForceUpdateCanvases();
                LayoutRebuilder.ForceRebuildLayoutImmediate(f.Root.GetComponentInChildren<ScrollRect>(true).content);
                yield return null;
                JObject productionLayout = AssertReadingLayout20(f.Root,f.Panel);
                using (var output = new FileStream("X:/DvorovikiBuilds/dv-beta20-20261111/pc20/capture/run04/02-reading-production-layout.json",
                    FileMode.CreateNew,FileAccess.Write,FileShare.None))
                using (var writer = new StreamWriter(output)) writer.Write(productionLayout.ToString());
                yield return Capture20(f.Root,f.Panel,"02-resumed-reading.png",null);
                f.Click("StoryNext");f.Panel.Close();f.Open("stories");f.Click("ContinueStory20");
                Assert.AreEqual(2,Field("storyPage").GetValue(f.Panel));
                Field("personalAnswer").SetValue(f.Panel,"PRIVATE_SYNTHETIC_ANSWER_MUST_NOT_PERSIST");
                Task finish=(Task)Call(f.Panel,"FinishStory")!;while(!finish.IsCompleted)yield return null;if(finish.IsFaulted)throw finish.Exception!;
                Assert.IsTrue(f.Local.StoryCompleted(storyId));Assert.IsTrue(f.Has("UntilTomorrow"));Assert.IsFalse(f.Has("StoryCatalogue"));
                Assert.IsEmpty((string)Field("personalAnswer").GetValue(f.Panel)!);Assert.IsNull(f.Panel.ServerProfile);Assert.IsFalse(Directory.Exists(f.Local.QueueRoot));
                foreach(string file in Directory.GetFiles(Path.Combine(path,"slot-A"),"*",SearchOption.AllDirectories))
                    Assert.That(System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(file)),Does.Not.Contain("PRIVATE_SYNTHETIC_ANSWER"));
                yield return Capture20(f.Root,f.Panel,"03-evening-completed.png","UntilTomorrow","UntilTomorrow");
                f.Click("UntilTomorrow");Assert.IsFalse(f.Panel.IsOpen);
            }
        }
        [UnityTest] public IEnumerator AllPuzzleDraftKindsResumeAndPersistEditsAcrossRecreation()
        {
            foreach(string kind in new[]{"route","energy_network","lyuma_sequence"})
            {
                string path=Storage();string id;string action;
                using(var f=new Fixture(path))
                {
                    R1Puzzle item=f.Panel.Catalogue.Puzzles.First(x=>x.Type==kind);id=item.Id;
                    string answer=kind=="route"?"{\"commands\":[\"R\"]}":kind=="energy_network"?"{\"edges\":[]}":"{\"order\":[]}";
                    f.Local.SavePuzzle(id,answer,false);f.Open("puzzles");f.Click("ContinuePuzzle20");
                    Assert.AreEqual(id,((R1Puzzle)Field("puzzle").GetValue(f.Panel)!).Id);Assert.IsNull(Field("ticket").GetValue(f.Panel));
                    if(kind=="route") { Assert.That((List<string>)Field("route").GetValue(f.Panel)!,Is.EqualTo(new[]{"R"}));action="RouteD"; }
                    else if(kind=="energy_network") { var edge=item.Energy!.Edges[0];action="Edge"+edge.A+edge.B; }
                    else action="Sequence"+item.Sequence!.Cards[0].Id;
                    EnergyDraftGraphic? previousEnergy = null;
                    if(kind=="energy_network")
                    {
                        previousEnergy = f.Root.GetComponentsInChildren<EnergyDraftGraphic>(false).Single();
                        // Check the component directly before Graphic.canvasRenderer can lazily create one.
                        CanvasRenderer renderer = previousEnergy.GetComponent<CanvasRenderer>();
                        Assert.IsNotNull(renderer, "EnergyConnections must have CanvasRenderer at creation.");
                        Assert.IsNotNull(previousEnergy.GetComponentInParent<RectMask2D>());
                        Assert.AreSame(renderer, previousEnergy.canvasRenderer);
                        previousEnergy.enabled = false;
                        Canvas.ForceUpdateCanvases();yield return null;
                        Assert.IsFalse(previousEnergy.isActiveAndEnabled);
                        Assert.AreSame(renderer, previousEnergy.GetComponent<CanvasRenderer>());
                        previousEnergy.enabled = true;
                        previousEnergy.SetAllDirty();Canvas.ForceUpdateCanvases();yield return null;
                        Assert.IsTrue(previousEnergy.isActiveAndEnabled);
                        Assert.AreSame(renderer, previousEnergy.GetComponent<CanvasRenderer>());
                    }
                    f.Click(action);
                    if(kind=="energy_network")
                    {
                        // Production ShowPuzzle disables/destroys the previous graph and rebuilds it.
                        Canvas.ForceUpdateCanvases();yield return null;
                        Assert.IsTrue(previousEnergy == null, "Previous graph must be destroyed after rebuild.");
                        EnergyDraftGraphic rebuilt = f.Root.GetComponentsInChildren<EnergyDraftGraphic>(false).Single();
                        Assert.IsNotNull(rebuilt.GetComponent<CanvasRenderer>());
                        rebuilt.SetAllDirty();Canvas.ForceUpdateCanvases();yield return null;
                    }
                    f.Panel.Close();
                    if(kind=="energy_network")
                    {
                        Canvas.ForceUpdateCanvases();yield return null;
                        Assert.IsEmpty(f.Root.GetComponentsInChildren<EnergyDraftGraphic>(false));
                    }
                }
                using(var f=new Fixture(path))
                {
                    f.Open("puzzles");f.Click("ContinuePuzzle20");yield return null;
                    Assert.AreEqual(id,((R1Puzzle)Field("puzzle").GetValue(f.Panel)!).Id);
                    int count=kind=="route"?((List<string>)Field("route").GetValue(f.Panel)!).Count:kind=="energy_network"?((List<EnergyPuzzle.Edge>)Field("edges").GetValue(f.Panel)!).Count:((List<string>)Field("sequence").GetValue(f.Panel)!).Count;
                    Assert.AreEqual(kind=="route"?2:1,count);Assert.AreEqual(true,Field("localResumePractice20").GetValue(f.Panel));
                    if(kind=="energy_network")
                    {
                        EnergyDraftGraphic restored = f.Root.GetComponentsInChildren<EnergyDraftGraphic>(false).Single();
                        Assert.IsNotNull(restored.GetComponent<CanvasRenderer>(), "Recreated saved graph needs its renderer.");
                        restored.SetAllDirty();Canvas.ForceUpdateCanvases();yield return null;
                    }
                    if(kind=="route") yield return Capture20(f.Root,f.Panel,"04-puzzle-resumed.png","UndoRoute","UndoRoute");
                    Assert.IsNull(Field("api").GetValue(f.Panel));Assert.IsNull(f.Panel.ServerProfile);Assert.IsFalse(Directory.Exists(f.Local.QueueRoot));
                }
                if(kind=="energy_network")
                {
                    // Flush clipping after fixture destruction; errors must remain unhandled test failures.
                    Canvas.ForceUpdateCanvases();yield return null;
                }
            }
        }
        [UnityTest] public IEnumerator InvalidVersionAndForeignSlotDoNotOverwriteOrOfferContinue()
        {
            string path=Storage();string storyId;byte[] before;
            using(var f=new Fixture(path))
            {
                var story=f.Panel.Catalogue.Stories[0];storyId=story.Id;f.Local.SaveReading(story.Id,story.Family,story.Presentations[0].Id,1,false);
                string file=Path.Combine(path,"slot-A","reading"+R1PlatformSecurity.ProtectedExtension);var saved=JObject.Parse(File.ReadAllText(file));saved[story.Id]!["content_version"]="future-version";File.WriteAllText(file,saved.ToString());before=File.ReadAllBytes(file);
                f.Open("stories");Assert.IsFalse(f.Has("ContinueStory20"));f.Click(storyId);Assert.IsTrue(f.Has("StoryInvalidBack20"));
                Assert.That(File.ReadAllBytes(file),Is.EqualTo(before));
                yield return Capture20(f.Root,f.Panel,"05-invalid-version.png",null,"StoryInvalidBack20");f.Click("StoryInvalidBack20");
                f.Panel.Close();
            }
            using(var b=new Fixture(path,"B"))
            {
                b.Open("stories");Assert.IsFalse(b.Has("ContinueStory20"));Assert.AreEqual(false,Field("evening").GetValue(b.Panel));
                Assert.That(File.ReadAllBytes(Path.Combine(path,"slot-A","reading"+R1PlatformSecurity.ProtectedExtension)),Is.EqualTo(before));yield return null;
            }
        }
    }
}
