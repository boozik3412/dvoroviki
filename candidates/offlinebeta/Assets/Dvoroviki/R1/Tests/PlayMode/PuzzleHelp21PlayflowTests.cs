#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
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
    public sealed class PuzzleHelp21PlayflowTests
    {
        private sealed class Protector : IPayloadProtector
        { public byte[] Protect(byte[] v)=>(byte[])v.Clone();public byte[] Unprotect(byte[] v)=>(byte[])v.Clone(); }
        private static FieldInfo Field(string name)=>typeof(R1Panel).GetField(name,BindingFlags.Instance|BindingFlags.NonPublic)!;
        private static JObject? Records(R1LocalProfile local)=>(JObject?)typeof(R1LocalProfile).GetMethod("ReadFeatureRecord",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(local,new object[]{"puzzles"});
        private static void Seed(R1LocalProfile local,JObject value)=>typeof(R1LocalProfile).GetMethod("WriteFeatureRecord",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(local,new object[]{"puzzles",value});
        private static string Root()=>Path.Combine(Application.temporaryCachePath,"puzzle-help21-ui",Guid.NewGuid().ToString("N"));
        private sealed class Fixture : IDisposable
        {
            public readonly GameObject Host=new GameObject("PuzzleHelp21Flow");
            public readonly R1Panel Panel;
            public R1LocalProfile Local;
            private RenderTexture? portraitTexture29;
            private Camera? portraitCamera29;
            public Fixture(string path,string slot="A",bool portrait=false)
            {
                Panel=Host.AddComponent<R1Panel>();Panel.Configure(Path.Combine(path,"legacy"),path,()=>{});
                Local=new R1LocalProfile(path,slot,new Protector());Field("local").SetValue(Panel,Local);Field("slot").SetValue(Panel,slot);
                if(portrait)
                {
                    var cameraHost=new GameObject("HelpPortraitViewport29",typeof(Camera));cameraHost.transform.SetParent(Host.transform,false);
                    portraitCamera29=cameraHost.GetComponent<Camera>();portraitCamera29.orthographic=true;portraitCamera29.orthographicSize=390;portraitCamera29.aspect=360f/780;
                    portraitCamera29.nearClipPlane=.01f;portraitCamera29.farClipPlane=10;
                    portraitTexture29=new RenderTexture(360,780,24,RenderTextureFormat.ARGB32);portraitTexture29.Create();portraitCamera29.targetTexture=portraitTexture29;
                    Canvas canvas=Host.GetComponentInChildren<Canvas>(true);canvas.renderMode=RenderMode.ScreenSpaceCamera;canvas.worldCamera=portraitCamera29;canvas.planeDistance=1;
                    CanvasScaler scaler=canvas.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ConstantPixelSize;scaler.scaleFactor=1;
                }
            }
            public bool Has(string name)=>Host.GetComponentsInChildren<Transform>(false).Any(x=>x.name==name);
            public Button Button(string name)=>Host.GetComponentsInChildren<Button>(false).Single(x=>x.name==name);
            public void Click(string name){Button b=Button(name);Assert.IsTrue(b.IsInteractable(),name);b.onClick.Invoke();}
            public void OpenCatalogue(string id)
            {
                Panel.Open("puzzles",Local.Slot,1);
                if(Has("PuzzleTypes"))Click("PuzzleTypes");
                Click("PuzzleType-"+Panel.Catalogue.Puzzles.Single(x=>x.Id==id).Type);
                if(Has("PuzzleDifficulties"))Click("PuzzleDifficulties"); // New persisted material choice can bypass the level picker.
                Click("PuzzleDifficulty-intro");Click(id);
            }
            public void Continue(){Panel.Open("puzzles",Local.Slot,1);Click("ContinuePuzzle20");}
            public void Progress(int hints,int mistakes)
            {
                Assert.AreEqual(hints,Field("hintCount").GetValue(Panel));Assert.AreEqual(mistakes,Field("mistakes").GetValue(Panel));
                R1Puzzle item=(R1Puzzle)Field("puzzle").GetValue(Panel)!;PuzzleHelp21 saved=PuzzleHelp21.Read(Records(Local)?[item.Id]);
                Assert.IsTrue(saved.CanSave);Assert.AreEqual(hints,saved.Hints);Assert.AreEqual(mistakes,saved.Mistakes);
                Assert.AreEqual(hints<2,Has("Hint"));Assert.AreEqual(hints>=1,Has("HintRead21-1"));Assert.AreEqual(hints>=2,Has("HintRead21-2"));
                Assert.AreEqual(mistakes>=3,Has("Walkthrough"));
            }
            public void Feedback(string expected)
            {
                Text text=Host.GetComponentsInChildren<Text>(false).Single(x=>x.name=="ContentOutcome");Assert.AreEqual(expected,text.text);
                Canvas.ForceUpdateCanvases();ScrollRect scroll=Host.GetComponentInChildren<ScrollRect>(true);Camera? camera=Host.GetComponentInChildren<Canvas>(true).worldCamera;
                if(portraitTexture29!=null)
                {
                    Rect canvas=((RectTransform)Host.GetComponentInChildren<Canvas>(true).transform).rect;
                    TestContext.WriteLine($"Help actualRT={portraitTexture29.width}x{portraitTexture29.height} nativeScreen={Screen.width}x{Screen.height} actualCanvas={canvas.width:R}x{canvas.height:R} viewport={scroll.viewport.rect.width:R}x{scroll.viewport.rect.height:R} outcomeHeight={text.rectTransform.rect.height:R} preferred={text.preferredHeight:R}");
                    Assert.That(canvas.width,Is.EqualTo(360).Within(.5f));Assert.That(canvas.height,Is.EqualTo(780).Within(.5f));
                }
                var corners=new Vector3[4];text.rectTransform.GetWorldCorners(corners);
                var viewCorners=new Vector3[4];scroll.viewport.GetWorldCorners(viewCorners);
                TestContext.WriteLine($"Help viewport corners=({viewCorners[0].x:R},{viewCorners[0].y:R})..({viewCorners[2].x:R},{viewCorners[2].y:R}) outcome=({corners[0].x:R},{corners[0].y:R})..({corners[2].x:R},{corners[2].y:R})");
                // A long walkthrough may exceed the clip height; its full-block center is not the first visible line.
                if(text.rectTransform.rect.height<=scroll.viewport.rect.height-24)
                    Assert.IsTrue(RectTransformUtility.RectangleContainsScreenPoint(scroll.viewport,RectTransformUtility.WorldToScreenPoint(camera,text.transform.position),camera),"Short help text must be revealed in current viewport.");
                Vector3 firstLine=Vector3.Lerp((corners[1]+corners[2])*.5f,(corners[0]+corners[3])*.5f,.01f);
                Assert.IsTrue(RectTransformUtility.RectangleContainsScreenPoint(scroll.viewport,RectTransformUtility.WorldToScreenPoint(camera,firstLine),camera),"The beginning of help must not be scrolled away.");
                Assert.GreaterOrEqual(text.rectTransform.rect.height+1,text.preferredHeight,"All help text must have allocated height.");
                if(text.rectTransform.rect.height>scroll.viewport.rect.height-24)
                {
                    Assert.IsTrue(scroll.vertical);Assert.Greater(scroll.content.rect.height,scroll.viewport.rect.height);
                    float original=scroll.verticalNormalizedPosition;
                    try
                    {
                        // Exercise the real ScrollRect to reach the last line, after asserting the controller's initial reveal above.
                        float contentBottom=-scroll.content.InverseTransformPoint(corners[0]).y;
                        float target=Mathf.Clamp(contentBottom-scroll.viewport.rect.height+12,0,Mathf.Max(0,scroll.content.rect.height-scroll.viewport.rect.height));
                        float extent=scroll.content.rect.height-scroll.viewport.rect.height;
                        scroll.verticalNormalizedPosition=extent>0?1-target/extent:1;Canvas.ForceUpdateCanvases();
                        text.rectTransform.GetWorldCorners(corners);
                        Vector3 lastLine=Vector3.Lerp((corners[0]+corners[3])*.5f,(corners[1]+corners[2])*.5f,.01f);
                        Assert.IsTrue(RectTransformUtility.RectangleContainsScreenPoint(scroll.viewport,RectTransformUtility.WorldToScreenPoint(camera,lastLine),camera),"The last line of the complete walkthrough must be reachable by scrolling.");
                    }
                    finally{scroll.verticalNormalizedPosition=original;Canvas.ForceUpdateCanvases();}
                }

            }
            public void NoNetwork()
            {
                Assert.IsNull(Field("api").GetValue(Panel));Assert.IsNull(Field("credentials").GetValue(Panel));Assert.IsNull(Field("ticket").GetValue(Panel));
                Assert.IsNull(Panel.ServerProfile);Assert.IsNull(Panel.Match);Assert.IsFalse(Directory.Exists(Local.QueueRoot));
            }
            public void Dispose()
            {
                if(portraitCamera29!=null)portraitCamera29.targetTexture=null;
                UnityEngine.Object.DestroyImmediate(Host);
                if(portraitTexture29!=null){portraitTexture29.Release();UnityEngine.Object.DestroyImmediate(portraitTexture29);}
            }
        }
        private static IEnumerator Idle(Fixture f)
        {
            DateTime end=DateTime.UtcNow.AddSeconds(10);
            while(f.Panel.Busy){Assert.Less(DateTime.UtcNow,end);yield return null;}
            yield return null;Assert.AreEqual(string.Empty,f.Panel.LastErrorCode);
        }
        private static string ExpectedHint23(R1Puzzle item, int index) => item.Id == "PUZ-002" && index == 1 ?
            "Первые две команды могут быть ↑ Вверх, ↑ Вверх. После них герой окажется в (0, 1)" : item.Hints[index];
        private static string Walkthrough(R1Puzzle item) => item.Id == "PUZ-002" ?
            "↑ Вверх → (0, 2). Клетка внутри поля и не закрыта.\n↑ Вверх → (0, 1). Клетка внутри поля и не закрыта.\n↑ Вверх → (0, 0). Клетка внутри поля и не закрыта.\n→ Вправо → (1, 0). Клетка внутри поля и не закрыта.\n→ Вправо → (2, 0). Клетка внутри поля и не закрыта.\n→ Вправо → (3, 0). Это цель: последняя команда привела к Ц." :
            string.Join("\n",item.Walkthrough.Select(text=>(string)typeof(R1Panel).GetMethod("DirectionCopy",BindingFlags.NonPublic|BindingFlags.Static)!.Invoke(null,new object[]{text})!));
        private static IEnumerator Journey(string id,bool portrait=false)
        {
            string path=Root();string savedAnswer;
            using(var f=new Fixture(path,portrait:portrait))
            {
                f.OpenCatalogue(id);yield return Idle(f);
                if(id=="PUZ-001" || id=="PUZ-002")f.Click("RouteR");
                else if(id=="PUZ-013")f.Click("EdgeAB");
                else foreach(string card in new[]{"notice","look","draw"})f.Click("Sequence"+card);
                f.Click("CheckPuzzle");yield return Idle(f);f.Progress(0,1);
                f.Click("Hint");yield return Idle(f);f.Progress(1,1);
                f.Feedback(ExpectedHint23((R1Puzzle)Field("puzzle").GetValue(f.Panel)!,0));f.NoNetwork();
                f.Click("PuzzleCatalogue");f.Panel.Close();
            }
            using(var f=new Fixture(path,portrait:portrait))
            {
                // The ordinary catalogue path must restore exactly the same help as Continue.
                f.OpenCatalogue(id);yield return Idle(f);f.Progress(1,1);
                var item=(R1Puzzle)Field("puzzle").GetValue(f.Panel)!;
                f.Click("HintRead21-1");yield return Idle(f);f.Feedback(ExpectedHint23(item,0));f.Progress(1,1);
                f.Click("Hint");yield return Idle(f);f.Progress(2,1);f.Feedback(ExpectedHint23(item,1));
                f.Click("HintRead21-2");yield return Idle(f);f.Progress(2,1);f.Feedback(ExpectedHint23(item,1));
                f.Click("CheckPuzzle");yield return Idle(f);f.Progress(2,2);
                f.Click("CheckPuzzle");yield return Idle(f);f.Progress(2,3);
                f.Click("Walkthrough");yield return Idle(f);f.Feedback(Walkthrough(item));f.Progress(2,3);
                savedAnswer=f.Local.SavedPuzzleAnswer(id)!;f.Click("PuzzleCatalogue");f.Panel.Close();
            }
            using(var f=new Fixture(path,portrait:portrait))
            {
                f.Continue();yield return Idle(f);f.Progress(2,3);
                Assert.IsTrue(JToken.DeepEquals(JObject.Parse(savedAnswer),JObject.Parse(f.Local.SavedPuzzleAnswer(id)!)));
                var item=(R1Puzzle)Field("puzzle").GetValue(f.Panel)!;
                f.Click("HintRead21-1");yield return Idle(f);f.Feedback(ExpectedHint23(item,0));
                f.Click("HintRead21-2");yield return Idle(f);f.Feedback(ExpectedHint23(item,1));
                f.Click("Walkthrough");yield return Idle(f);f.Feedback(Walkthrough(item));
                if(id=="PUZ-001" || id=="PUZ-002")
                {
                    while(((List<string>)Field("route").GetValue(f.Panel)!).Count>0)f.Click("UndoRoute");
                    foreach(string move in id=="PUZ-002" ? new[]{"U","U","U","R","R","R"} : new[]{"D","D","D","R","R","R"})f.Click("Route"+move);
                }
                else if(id=="PUZ-013")f.Click("EdgeBD");
                else
                {
                    var order=(List<string>)Field("sequence").GetValue(f.Panel)!;
                    while(order.Count>0)f.Click("Sequence"+order[0]);
                    foreach(string card in new[]{"look","notice","draw"})f.Click("Sequence"+card);
                }
                f.Progress(2,3);f.Click("CheckPuzzle");yield return Idle(f);
                Assert.IsTrue(f.Local.PuzzleSolved(id));f.NoNetwork();
                Assert.That(((JObject)Records(f.Local)![id]!).Properties().Select(x=>x.Name),Is.EquivalentTo(new[]{"answer","solved","content_version","resume_order","help21","walkthrough_viewed22","first_solution22"}));
                f.Click("PuzzleReview");yield return Idle(f);f.Progress(2,3);
                f.Click("HintRead21-2");yield return Idle(f);f.Feedback(ExpectedHint23(item,1));f.NoNetwork();
            }
            using(var b=new Fixture(path,"B",portrait))
            { b.OpenCatalogue(id);yield return Idle(b);b.Progress(0,0);Assert.IsFalse(b.Local.PuzzleSolved(id));Assert.IsNull(b.Local.SavedPuzzleAnswer(id));b.NoNetwork(); }
        }
        [UnityTest] public IEnumerator RouteMistakeHelpReopenAndLocalSolve(){yield return Journey("PUZ-002",true);}
        [UnityTest] public IEnumerator EnergyMistakeHelpReopenAndLocalSolve(){yield return Journey("PUZ-013");}
        [UnityTest] public IEnumerator SequenceMistakeHelpReopenAndLocalSolve(){yield return Journey("PUZ-025");}
        [UnityTest] public IEnumerator LegacyAndMalformedRecordsRetainDataAndExplainUnavailableHelp()
        {
            string legacyRoot=Root();
            using(var f=new Fixture(legacyRoot))
            {
                f.Local.SavePuzzle("PUZ-001","{\"commands\":[\"R\"]}",false);var records=Records(f.Local)!;((JObject)records["PUZ-001"]!).Remove("content_version");Seed(f.Local,records);
                f.OpenCatalogue("PUZ-001");yield return Idle(f);f.Progress(0,0);f.Click("Hint");yield return Idle(f);f.Progress(1,0);
            }
            foreach(string corrupt in new[]{"help-version","content-version","answer-shape","root-shape"})
            {
                string root=Root();string file=Path.Combine(root,"slot-A","puzzles"+R1PlatformSecurity.ProtectedExtension);
                using(var f=new Fixture(root))
                {
                    f.Local.SavePuzzle("PUZ-001","{\"commands\":[\"R\"]}",false);var records=Records(f.Local)!;
                    if(corrupt=="help-version")records["PUZ-001"]!["help21"]=new JObject { ["schema"]=99,["hints"]=1,["mistakes"]=3 };
                    else if(corrupt=="content-version")records["PUZ-001"]!["content_version"]="future";
                    else if(corrupt=="answer-shape")records["PUZ-001"]!["answer"]=new JObject { ["wrong"]=true };
                    Seed(f.Local,records);if(corrupt=="root-shape")File.WriteAllText(file,"[]");byte[] original=File.ReadAllBytes(file);
                    f.Panel.Open("puzzles","A",1);Assert.IsFalse(f.Has("ContinuePuzzle20"));f.OpenCatalogue("PUZ-001");yield return Idle(f);
                    Assert.IsTrue(f.Has(corrupt=="help-version"?"PuzzleHelpUnavailableBack21":"PuzzleInvalidBack20"));
                    Assert.That(File.ReadAllBytes(file),Is.EqualTo(original));f.NoNetwork();
                }
            }
        }
        [UnityTest] public IEnumerator StaleHelpAndCheckCallbacksCannotWriteReplacementProfile()
        {
            string path=Root();
            using(var f=new Fixture(path))
            {
                f.OpenCatalogue("PUZ-001");yield return Idle(f);f.Click("RouteR");f.Click("CheckPuzzle");yield return Idle(f);f.Click("Hint");yield return Idle(f);f.Progress(1,1);
                var oldHint=f.Button("Hint").onClick;var oldRead=f.Button("HintRead21-1").onClick;var oldCheck=f.Button("CheckPuzzle").onClick;
                string aFile=Path.Combine(path,"slot-A","puzzles"+R1PlatformSecurity.ProtectedExtension);byte[] original=File.ReadAllBytes(aFile);
                f.Local=new R1LocalProfile(path,"B",new Protector());Field("local").SetValue(f.Panel,f.Local);Field("slot").SetValue(f.Panel,"B");
                f.OpenCatalogue("PUZ-001");yield return Idle(f);
                oldHint.Invoke();oldRead.Invoke();oldCheck.Invoke();yield return Idle(f);
                Assert.That(File.ReadAllBytes(aFile),Is.EqualTo(original));Assert.IsNull(Records(f.Local));f.Progress(0,0);f.NoNetwork();
            }
        }
    }
}
