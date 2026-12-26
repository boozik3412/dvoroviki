#nullable enable
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.Content;
using Dvoroviki.R1.Presentation;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
namespace Dvoroviki.R1.Tests
{
    public sealed class PuzzleAdaptation22PlayflowTests
    {
        private sealed class Protector : IPayloadProtector
        {
            public bool FailAdaptation;
            public int Reads,Writes;
            public byte[] Protect(byte[] bytes)
            { Writes++;if(FailAdaptation&&JObject.Parse(System.Text.Encoding.UTF8.GetString(bytes)).Property("types")!=null)throw new IOException("Synthetic adaptation write failure");return (byte[])bytes.Clone(); }
            public byte[] Unprotect(byte[] bytes){Reads++;return (byte[])bytes.Clone();}
        }
        private static FieldInfo Field(string name)=>typeof(R1Panel).GetField(name,BindingFlags.Instance|BindingFlags.NonPublic)!;
        private static JObject? Records(R1LocalProfile local,string name)=>(JObject?)typeof(R1LocalProfile).GetMethod("ReadFeatureRecord",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(local,new object[]{name});
        private static string Root()=>Path.Combine(Application.temporaryCachePath,"puzzle-adaptation22-ui",Guid.NewGuid().ToString("N"));
        private sealed class Fixture : IDisposable
        {
            public readonly GameObject Host=new GameObject("PuzzleAdaptation22Flow");
            public readonly R1Panel Panel;
            public readonly Protector Protector=new Protector();
            public R1LocalProfile Local;
            private const string CaptureOutput="X:/Workspace/Source/Дворовики/reports/DV-PLAYABLE-C08/BETA01/puzzle-adaptation22/pc22/ui01";
            private GameObject? cameraHost;
            private Camera? captureCamera;
            private RenderTexture? captureTarget;
            public Fixture(string path,string slot="A",bool capture=false)
            { Panel=Host.AddComponent<R1Panel>();Panel.Configure(Path.Combine(path,"legacy"),path,()=>{});Local=new R1LocalProfile(path,slot,Protector);Field("local").SetValue(Panel,Local);Field("slot").SetValue(Panel,slot);if(capture)EnableCapture(); }
            public bool Has(string name)=>Host.GetComponentsInChildren<Transform>(false).Any(x=>x.name==name);
            public Button Button(string name)=>Host.GetComponentsInChildren<Button>(false).Single(x=>x.name==name);
            public void Click(string name){var button=Button(name);Assert.IsTrue(button.IsInteractable(),name);button.onClick.Invoke();}
            public void Open(string id)
            {
                R1Puzzle item=Panel.Catalogue.Puzzles.Single(x=>x.Id==id);Panel.Open("puzzles",Local.Slot,1);
                if(Has("PuzzleTypes"))Click("PuzzleTypes");Click("PuzzleType-"+item.Type);
                if(Has("PuzzleDifficulties"))Click("PuzzleDifficulties");Click("PuzzleDifficulty-"+item.Difficulty);Click(id);
            }
            public void Correct(string id)
            {
                R1Puzzle item=Panel.Catalogue.Puzzles.Single(x=>x.Id==id);
                JObject solution=(JObject)JObject.Parse(Resources.Load<TextAsset>("R1Content/puzzles/"+id).text)["author_solution"]!;
                if(item.Route!=null)foreach(string command in solution["commands"]!.Values<string>())Click("Route"+command);
                else if(item.Energy!=null)
                    foreach(JToken pair in solution["edges"]!)
                    { string a=(string)pair[0]!,b=(string)pair[1]!;var edge=item.Energy.Edges.Single(e=>e.A==a&&e.B==b||e.A==b&&e.B==a);Click("Edge"+edge.A+edge.B); }
                else foreach(string card in solution["order"]!.Values<string>())Click("Sequence"+card);
                Click("CheckPuzzle");
            }
            public PuzzleAdaptation22Snapshot Snapshot()=>new PuzzleAdaptation22Store(Local,Panel.Catalogue.Puzzles).Synchronize();
            public void Offline(){Assert.IsNull(Panel.ServerProfile);Assert.IsNull(Panel.Match);Assert.IsNull(Field("api").GetValue(Panel));Assert.IsNull(Field("credentials").GetValue(Panel));Assert.IsFalse(Directory.Exists(Local.QueueRoot));}
            private void EnableCapture()
            {
                // Existing beta21 full Canvas camera/RenderTexture pattern, configured before gameplay.
                Assert.IsTrue(Directory.Exists(CaptureOutput),"Fresh runtime owner must claim capture root before Start.");
                cameraHost=new GameObject("PuzzleAdaptation22FullCanvasCamera");
                captureCamera=cameraHost.AddComponent<Camera>();captureCamera.orthographic=true;
                captureCamera.orthographicSize=457.5f;captureCamera.nearClipPlane=.01f;captureCamera.farClipPlane=10;
                captureCamera.clearFlags=CameraClearFlags.SolidColor;captureCamera.backgroundColor=new Color32(12,33,63,255);
                captureTarget=new RenderTexture(412,915,24,RenderTextureFormat.ARGB32);captureTarget.Create();captureCamera.targetTexture=captureTarget;
                Canvas canvas=Host.GetComponentsInChildren<Canvas>(true).Single();
                canvas.renderMode=RenderMode.ScreenSpaceCamera;canvas.worldCamera=captureCamera;canvas.planeDistance=1;
                CanvasScaler scaler=canvas.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ConstantPixelSize;scaler.scaleFactor=412f/360f;
            }
            public IEnumerator Capture(string file,params string[] visible)
            {
                // Preserve the viewport left by the real action: no Reveal/scroll/relayout correction here.
                for(int i=0;i<5;i++)yield return null;
                Offline();Assert.IsFalse(Panel.Busy);Assert.AreEqual(string.Empty,Panel.LastErrorCode);
                Assert.IsNotNull(captureCamera);Assert.IsNotNull(captureTarget);
                ScrollRect scroll=Host.GetComponentInChildren<ScrollRect>(true);
                foreach(string name in visible)
                {
                    Button button=Button(name);Assert.IsTrue(button.IsInteractable(),name);
                    var corners=new Vector3[4];((RectTransform)button.transform).GetWorldCorners(corners);
                    foreach(Vector3 corner in corners)
                        Assert.IsTrue(RectTransformUtility.RectangleContainsScreenPoint(scroll.viewport,
                            RectTransformUtility.WorldToScreenPoint(captureCamera,corner),captureCamera),name+" must fit the production viewport");
                    Text label=button.GetComponentInChildren<Text>();
                    Assert.LessOrEqual(label.preferredHeight,label.rectTransform.rect.height+2,name+" complete text must fit");
                }
                RenderTexture? previous=RenderTexture.active;var pixels=new Texture2D(412,915,TextureFormat.RGB24,false);
                try
                {
                    RenderTexture.active=captureTarget;pixels.ReadPixels(new Rect(0,0,412,915),0,0);pixels.Apply();
                    Assert.Greater(pixels.GetPixels32().Select(c=>((int)c.r<<16)|((int)c.g<<8)|c.b).Distinct().Take(65).Count(),64);
                    byte[] bytes=pixels.EncodeToPNG();string path=Path.Combine(CaptureOutput,file);
                    using(var stream=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))stream.Write(bytes,0,bytes.Length);
                    string metadata=JsonConvert.SerializeObject(new {file,width=412,height=915,text_percent=100,page=Panel.CurrentPage,visible,
                        selected_type=Field("puzzleTypeFilter").GetValue(Panel),selected_level=Field("puzzleDifficultyFilter").GetValue(Panel),bytes=bytes.Length,
                        source="production full Canvas camera RenderTexture/ReadPixels",viewport_moved_by_capture=false,synthetic_local_profile=true,api=false,phone=false},Formatting.Indented);
                    using(var stream=new FileStream(path+".json",FileMode.CreateNew,FileAccess.Write,FileShare.None))
                    using(var writer=new StreamWriter(stream))writer.Write(metadata);
                }
                finally {RenderTexture.active=previous;UnityEngine.Object.Destroy(pixels);}
            }
            public void Dispose()
            {
                UnityEngine.Object.DestroyImmediate(Host);
                if(captureCamera!=null)captureCamera.targetTexture=null;
                if(captureTarget!=null){captureTarget.Release();UnityEngine.Object.DestroyImmediate(captureTarget);}
                if(cameraHost!=null)UnityEngine.Object.DestroyImmediate(cameraHost);
            }
        }
        private static IEnumerator Idle(Fixture f)
        { DateTime end=DateTime.UtcNow.AddSeconds(10);while(f.Panel.Busy){Assert.Less(DateTime.UtcNow,end);yield return null;}yield return null;Assert.AreEqual(string.Empty,f.Panel.LastErrorCode); }
        [UnityTest] public IEnumerator ThreeFirstHintSolutionsOfferHarderAndAcceptanceRestoresSelectedLevel()
        {
            string path=Root();
            using(var f=new Fixture(path,capture:true))
            {
                foreach(string id in new[]{"PUZ-001","PUZ-002","PUZ-003"})
                {
                    f.Open(id);yield return Idle(f);if(id=="PUZ-002"){f.Click("Hint");yield return Idle(f);}
                    f.Correct(id);yield return Idle(f);Assert.IsTrue(f.Local.PuzzleSolved(id));
                    Assert.AreEqual(id=="PUZ-003",f.Has("AdaptationAccept22-route"));f.Offline();
                }
                yield return f.Capture("01-optional-difficulty-offer.png","AdaptationAccept22-route","AdaptationDecline22-route");
                JObject puzzles=(JObject)Records(f.Local,"puzzles")!.DeepClone();f.Click("AdaptationAccept22-route");yield return Idle(f);
                Assert.AreEqual("puzzles",f.Panel.CurrentPage);Assert.AreEqual("practice",Field("puzzleDifficultyFilter").GetValue(f.Panel));
                Assert.IsTrue(f.Has("PuzzleDifficulties"));Assert.IsFalse(f.Has("AdaptationAccept22-route"));
                Assert.IsTrue(JToken.DeepEquals(puzzles,Records(f.Local,"puzzles")),"Accept must not start/solve any next puzzle.");
                yield return f.Capture("02-accepted-practice-level.png","PuzzleDifficulties","PUZ-005");
            }
            using(var f=new Fixture(path))
            {
                f.Panel.Open("puzzles","A",1);f.Click("PuzzleType-route");yield return Idle(f);
                Assert.AreEqual("practice",Field("puzzleDifficultyFilter").GetValue(f.Panel));
                f.Click("PuzzleDifficulties");f.Click("PuzzleDifficulty-intro");yield return Idle(f);
                Assert.AreEqual("intro",f.Snapshot().For("route").Selected);f.Offline();
            }
        }
        [UnityTest] public IEnumerator AvailableHelpIsNotViewedAndTwoViewedCompletionsOfferOptionalSimpler()
        {
            using(var f=new Fixture(Root()))
            {
                foreach(string id in new[]{"PUZ-017","PUZ-019","PUZ-020"})
                {
                    f.Open(id);yield return Idle(f);
                    for(int i=0;i<3;i++){f.Click("CheckPuzzle");yield return Idle(f);}
                    Assert.IsTrue(f.Has("Walkthrough"));
                    if(id!="PUZ-017")
                    {
                        f.Click("Walkthrough");yield return Idle(f);
                        Assert.IsTrue(PuzzleAdaptation22Facts.ReadViewed((JObject)Records(f.Local,"puzzles")![id]!));
                    }
                    f.Correct(id);yield return Idle(f);Assert.IsTrue(f.Local.PuzzleSolved(id));
                    if(id=="PUZ-017")Assert.AreEqual(0,f.Snapshot().For("energy_network").Explained);
                    if(id=="PUZ-019")Assert.IsFalse(f.Has("AdaptationAccept22-energy_network"));
                }
                var offer=f.Snapshot().For("energy_network").Offer!;Assert.AreEqual("simpler",offer.Direction);Assert.AreEqual("intro",offer.To);
                Assert.IsTrue(f.Has("AdaptationDecline22-energy_network"));f.Click("AdaptationDecline22-energy_network");yield return Idle(f);
                Assert.AreEqual("practice",Field("puzzleDifficultyFilter").GetValue(f.Panel));Assert.IsNull(f.Snapshot().For("energy_network").Offer);f.Offline();
            }
        }
        [UnityTest] public IEnumerator PendingProposalSurvivesRecreationAndStaleDecisionCannotTouchOtherProfile()
        {
            string path=Root();
            using(var f=new Fixture(path))
            {
                foreach(string id in new[]{"PUZ-025","PUZ-026","PUZ-027"}){f.Open(id);yield return Idle(f);f.Correct(id);yield return Idle(f);}
                Assert.IsTrue(f.Has("AdaptationAccept22-lyuma_sequence"));
            }
            using(var f=new Fixture(path))
            {
                f.Panel.Open("puzzles","A",1);yield return Idle(f);Assert.IsTrue(f.Has("AdaptationAccept22-lyuma_sequence"));
                var stale=f.Button("AdaptationAccept22-lyuma_sequence").onClick;string file=Path.Combine(path,"slot-A",PuzzleAdaptation22Store.RecordName+R1PlatformSecurity.ProtectedExtension);byte[] original=File.ReadAllBytes(file);
                f.Local=new R1LocalProfile(path,"B",f.Protector);Field("local").SetValue(f.Panel,f.Local);Field("slot").SetValue(f.Panel,"B");f.Panel.Open("puzzles","B",1);yield return Idle(f);
                stale.Invoke();yield return Idle(f);Assert.That(File.ReadAllBytes(file),Is.EqualTo(original));Assert.IsNull(Records(f.Local,PuzzleAdaptation22Store.RecordName));f.Offline();
            }
            using(var f=new Fixture(path))
            {
                f.Panel.Open("puzzles","A",1);f.Click("AdaptationDecline22-lyuma_sequence");yield return Idle(f);Assert.IsNull(f.Snapshot().For("lyuma_sequence").Offer);
                f.Open("PUZ-027");yield return Idle(f);f.Click("CheckPuzzle");yield return Idle(f);Assert.IsFalse(f.Has("AdaptationAccept22-lyuma_sequence"));
            }
        }
        [UnityTest] public IEnumerator StaleManualTypeAndLevelCannotReadOrWriteReplacementContext()
        {
            foreach(bool level in new[]{false,true})
            foreach(string replacement in new[]{"view","profile","same-slot-owner","slot","type"})
            {
                string path=Root();
                using(var f=new Fixture(path))
                {
                    new PuzzleAdaptation22Store(f.Local,f.Panel.Catalogue.Puzzles).Choose("route","intro");
                    var other=new R1LocalProfile(path,"B",f.Protector);
                    new PuzzleAdaptation22Store(other,f.Panel.Catalogue.Puzzles).Choose("energy_network","intro");
                    f.Panel.Open("puzzles","A",1);
                    if(level){f.Click("PuzzleType-route");f.Click("PuzzleDifficulties");}
                    var stale=f.Button(level?"PuzzleDifficulty-practice":"PuzzleType-route").onClick;
                    if(replacement=="view")f.Panel.Open("puzzles","A",1);
                    else if(replacement=="profile")
                    { f.Local=other;Field("local").SetValue(f.Panel,other);Field("slot").SetValue(f.Panel,"B"); }
                    else if(replacement=="same-slot-owner")
                    { f.Local=new R1LocalProfile(path,"A",f.Protector);Field("local").SetValue(f.Panel,f.Local); }
                    else if(replacement=="slot")Field("slot").SetValue(f.Panel,"B");
                    else Field("puzzleTypeFilter").SetValue(f.Panel,"energy_network");
                    string a=Path.Combine(path,"slot-A",PuzzleAdaptation22Store.RecordName+R1PlatformSecurity.ProtectedExtension);
                    string b=Path.Combine(path,"slot-B",PuzzleAdaptation22Store.RecordName+R1PlatformSecurity.ProtectedExtension);
                    byte[] aBefore=File.ReadAllBytes(a),bBefore=File.ReadAllBytes(b);
                    object? type=Field("puzzleTypeFilter").GetValue(f.Panel),difficulty=Field("puzzleDifficultyFilter").GetValue(f.Panel);
                    int reads=f.Protector.Reads,writes=f.Protector.Writes;
                    stale.Invoke();yield return Idle(f);
                    string context=(level?"level":"type")+"/"+replacement;
                    Assert.AreEqual(reads,f.Protector.Reads,context+" must reject before protected reads");
                    Assert.AreEqual(writes,f.Protector.Writes,context+" must reject before protected writes");
                    Assert.AreEqual(type,Field("puzzleTypeFilter").GetValue(f.Panel),context);
                    Assert.AreEqual(difficulty,Field("puzzleDifficultyFilter").GetValue(f.Panel),context);
                    Assert.That(File.ReadAllBytes(a),Is.EqualTo(aBefore),context+" profile A");
                    Assert.That(File.ReadAllBytes(b),Is.EqualTo(bBefore),context+" profile B");f.Offline();
                    // A newly rendered callback still permits an intentional manual change.
                    Field("slot").SetValue(f.Panel,f.Local.Slot);f.Panel.Open("puzzles",f.Local.Slot,1);
                    if(f.Has("PuzzleTypes"))f.Click("PuzzleTypes");f.Click("PuzzleType-route");
                    if(f.Has("PuzzleDifficulties"))f.Click("PuzzleDifficulties");f.Click("PuzzleDifficulty-practice");
                    yield return Idle(f);Assert.AreEqual("practice",f.Snapshot().For("route").Selected);
                }
            }
        }
        [UnityTest] public IEnumerator AuxiliaryWriteFailureDoesNotUndoSolutionOrRemoveManualChoice()
        {
            using(var f=new Fixture(Root()))
            {
                f.Open("PUZ-001");yield return Idle(f);f.Protector.FailAdaptation=true;
                f.Correct("PUZ-001");yield return Idle(f);Assert.IsTrue(f.Local.PuzzleSolved("PUZ-001"));Assert.IsTrue(f.Has("PuzzleReview"));
                Assert.IsTrue(f.Host.GetComponentsInChildren<Text>(false).Any(x=>x.text.Contains("Не удалось сохранить подбор")));
                f.Panel.Open("puzzles","A",1);if(f.Has("PuzzleTypes"))f.Click("PuzzleTypes");f.Click("PuzzleType-route");
                if(f.Has("PuzzleDifficulties"))f.Click("PuzzleDifficulties");f.Click("PuzzleDifficulty-practice");yield return Idle(f);
                Assert.AreEqual("practice",Field("puzzleDifficultyFilter").GetValue(f.Panel));f.Offline();
                f.Protector.FailAdaptation=false;f.Click("PuzzleDifficulties");f.Click("PuzzleDifficulty-practice");yield return Idle(f);
                var state=f.Snapshot();Assert.AreEqual(1,state.Seen);Assert.AreEqual(1,state.For("route").Good);Assert.AreEqual("practice",state.For("route").Selected);
            }
        }
    }
}
