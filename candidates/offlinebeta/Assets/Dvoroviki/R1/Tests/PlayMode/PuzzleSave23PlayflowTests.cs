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
    public sealed class PuzzleSave23PlayflowTests
    {
        private sealed class Protector : IPayloadProtector
        {
            public bool FailWrites,FailReads;
            public int Reads,Writes;
            public byte[] Protect(byte[] value)
            {
                Writes++;
                if(FailWrites && JObject.Parse(System.Text.Encoding.UTF8.GetString(value)).Properties().Any(x=>x.Name.StartsWith("PUZ-",StringComparison.Ordinal)))
                    throw new IOException("DO_NOT_DISPLAY_RAW23");
                return (byte[])value.Clone();
            }
            public byte[] Unprotect(byte[] value)
            { Reads++;if(FailReads)throw new IOException("DO_NOT_DISPLAY_RAW23");return (byte[])value.Clone(); }
        }
        private static FieldInfo Field(string name)=>typeof(R1Panel).GetField(name,BindingFlags.Instance|BindingFlags.NonPublic)!;
        private static object? LocalCall(R1LocalProfile local,string name,params object[] args)=>typeof(R1LocalProfile).GetMethod(name,BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(local,args);
        private static JObject? Record(R1LocalProfile local,string name)=>(JObject?)LocalCall(local,"ReadFeatureRecord",name);
        private static string Root()=>Path.Combine(Application.temporaryCachePath,"puzzle-save23-ui",Guid.NewGuid().ToString("N"));
        private sealed class Fixture : IDisposable
        {
            public readonly string PathRoot=Root();
            public readonly GameObject Host=new GameObject("PuzzleSave23Flow");
            public readonly R1Panel Panel;
            public readonly Protector Protector=new Protector();
            public R1LocalProfile Local;
            public readonly string Id;
            private const string CaptureOutput="X:/Workspace/Source/Дворовики/reports/DV-PLAYABLE-C08/BETA01/puzzle-save23/runtime23/fixed02";
            private GameObject? cameraHost;
            private Camera? captureCamera;
            private RenderTexture? captureTarget;
            public Fixture(string id,bool capture=false)
            {
                Id=id;Panel=Host.AddComponent<R1Panel>();Panel.Configure(Path.Combine(PathRoot,"legacy"),PathRoot,()=>{});
                Local=new R1LocalProfile(PathRoot,"A",Protector);Field("local").SetValue(Panel,Local);Field("slot").SetValue(Panel,"A");
                Local.SavePuzzle(id,Empty(Item),false);if(capture)EnableCapture();
            }
            public R1Puzzle Item=>Panel.Catalogue.Puzzles.Single(x=>x.Id==Id);
            public static string Empty(R1Puzzle p)=>p.Route!=null?"{\"commands\":[]}":p.Energy!=null?"{\"edges\":[]}":"{\"order\":[]}";
            public string SavePath(string slot="A")=>Path.Combine(PathRoot,"slot-"+slot,"puzzles"+R1PlatformSecurity.ProtectedExtension);
            public byte[] SavedBytes()=>File.ReadAllBytes(SavePath());
            public Button Button(string name)=>Host.GetComponentsInChildren<Button>(false).Single(x=>x.name==name);
            public bool Has(string name)=>Host.GetComponentsInChildren<Transform>(false).Any(x=>x.name==name);
            public string Texts()=>string.Join("\n",Host.GetComponentsInChildren<Text>(false).Select(x=>x.text));
            public void Click(string name){var b=Button(name);Assert.IsTrue(b.IsInteractable(),name);b.onClick.Invoke();}
            public void Open()
            {
                Panel.Open("puzzles",Local.Slot,1);if(Has("PuzzleTypes"))Click("PuzzleTypes");Click("PuzzleType-"+Item.Type);
                if(Has("PuzzleDifficulties"))Click("PuzzleDifficulties");Click("PuzzleDifficulty-"+Item.Difficulty);Click(Id);
            }
            public JObject Draft()=>JObject.Parse((string)typeof(R1Panel).GetMethod("PuzzleDraftJson21",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(Panel,null)!);
            public int Count=>((JArray)Draft().Properties().Single().Value).Count;
            public string Edit=>Item.Route!=null?"RouteR":Item.Energy!=null?"Edge"+Item.Energy.Edges[0].A+Item.Energy.Edges[0].B:"Sequence"+Item.Sequence!.Cards[0].Id;
            public string Undo=>Item.Route!=null?"UndoRoute":Item.Energy!=null?Edit:"UndoSequence";
            public void DisplayCount(int expected)
            {
                Assert.AreEqual(expected,Count);
                if(Item.Route!=null)
                {
                    string commands=Host.GetComponentsInChildren<Text>(false).Single(x=>x.text.StartsWith("Команды: ",StringComparison.Ordinal)).text;
                    Assert.AreEqual(expected==0,commands.Contains("пока нет"));if(expected==1)Assert.IsTrue(commands.Contains("1. → Вправо"));
                }
                else if(Item.Energy!=null)Assert.IsTrue(Texts().Contains("связи: "+expected+"/"));
                else Assert.IsTrue(Texts().Contains("выбрано "+expected+"/"));
            }
            public void Dirty()
            {
                Assert.IsTrue(Has("PuzzleSaveRetry23"));Assert.IsTrue(Has("PuzzleReopenSaved23"));
                Assert.IsTrue(Has("PuzzleSaveStatus23"));Assert.IsFalse(Texts().Contains("DO_NOT_DISPLAY_RAW23"));
                Assert.IsFalse(Texts().Contains("Команды сохранены."),"Unsaved route preview must not claim persisted commands.");
                Canvas.ForceUpdateCanvases();Text label=Host.GetComponentsInChildren<Text>(false).Single(x=>x.name=="PuzzleSaveStatus23");
                ScrollRect scroll=Host.GetComponentInChildren<ScrollRect>(true);Camera? camera=Host.GetComponentInChildren<Canvas>(true).worldCamera;
                var corners=new Vector3[4];label.rectTransform.GetWorldCorners(corners);
                Vector3 firstLine=Vector3.Lerp((corners[1]+corners[2])*.5f,(corners[0]+corners[3])*.5f,.01f);
                Assert.IsTrue(RectTransformUtility.RectangleContainsScreenPoint(scroll.viewport,RectTransformUtility.WorldToScreenPoint(camera,firstLine),camera),"Unsaved status first line must be visible.");
            }
            public void Offline()
            {
                Assert.IsNull(Field("api").GetValue(Panel));Assert.IsNull(Field("credentials").GetValue(Panel));Assert.IsNull(Field("ticket").GetValue(Panel));
                Assert.IsNull(Panel.ServerProfile);Assert.IsNull(Panel.Match);Assert.IsFalse(Directory.Exists(Local.QueueRoot));
            }
            private void EnableCapture()
            {
                // Existing beta21 full Canvas camera/RenderTexture pattern, configured before gameplay.
                Assert.IsTrue(Directory.Exists(CaptureOutput),"Fresh runtime owner must claim capture root before Start.");
                cameraHost=new GameObject("PuzzleSave23FullCanvasCamera");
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
                    Transform selected=Host.GetComponentsInChildren<Transform>(false).Single(x=>x.name==name);
                    Button? button=selected.GetComponent<Button>();if(button!=null)Assert.IsTrue(button.IsInteractable(),name);
                    var corners=new Vector3[4];((RectTransform)selected).GetWorldCorners(corners);
                    foreach(Vector3 corner in corners)
                        Assert.IsTrue(RectTransformUtility.RectangleContainsScreenPoint(scroll.viewport,
                            RectTransformUtility.WorldToScreenPoint(captureCamera,corner),captureCamera),name+" must fit the production viewport");
                    Text label=selected.GetComponentInChildren<Text>();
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
                        unsaved=Has("PuzzleSaveRetry23"),visible_draft_count=Count,bytes=bytes.Length,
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
        { DateTime limit=DateTime.UtcNow.AddSeconds(10);while(f.Panel.Busy){Assert.Less(DateTime.UtcNow,limit);yield return null;}yield return null;Assert.AreEqual(string.Empty,f.Panel.LastErrorCode); }
        private static IEnumerator Recovery(string id)
        {
            using(var f=new Fixture(id,capture:id=="PUZ-001"))
            {
                f.Open();yield return Idle(f);f.DisplayCount(0);byte[] before=f.SavedBytes();
                f.Protector.FailWrites=true;Assert.DoesNotThrow(()=>f.Click(f.Edit));yield return Idle(f);
                f.DisplayCount(1);f.Dirty();Assert.That(f.SavedBytes(),Is.EqualTo(before));Assert.IsFalse(f.Local.PuzzleSolved(id));
                if(id=="PUZ-001")yield return f.Capture("01-visible-unsaved-error.png","PuzzleSaveStatus23","PuzzleSaveRetry23","PuzzleReopenSaved23");
                f.Click("PuzzleSaveRetry23");yield return Idle(f);f.Dirty();Assert.That(f.SavedBytes(),Is.EqualTo(before));
                f.Protector.FailWrites=false;f.Click("PuzzleSaveRetry23");yield return Idle(f);
                Assert.IsFalse(f.Has("PuzzleSaveRetry23"));Assert.IsTrue(JToken.DeepEquals(f.Draft(),Record(f.Local,"puzzles")![id]!["answer"]));
                if(id=="PUZ-001")yield return f.Capture("02-successful-retry.png","PuzzleSaveStatus23","RouteDraftRow0");
                before=f.SavedBytes();f.Protector.FailWrites=true;f.Click(f.Undo);yield return Idle(f);f.DisplayCount(0);f.Dirty();Assert.That(f.SavedBytes(),Is.EqualTo(before));
                int writes=f.Protector.Writes;f.Click("PuzzleReopenSaved23");yield return Idle(f);
                f.DisplayCount(1);Assert.IsFalse(f.Has("PuzzleSaveRetry23"));Assert.AreEqual(writes,f.Protector.Writes);Assert.That(f.SavedBytes(),Is.EqualTo(before));
                f.Click(f.Undo);yield return Idle(f);f.DisplayCount(0);f.Dirty();
                f.Click("PuzzleCatalogue");yield return Idle(f);Assert.IsTrue(f.Has("PuzzleReturnUnsaved23"));Assert.IsTrue(f.Texts().Contains("несохранённые правки"));
                f.Click("PuzzleReturnUnsaved23");yield return Idle(f);f.DisplayCount(0);f.Dirty();
                f.Protector.FailWrites=false;f.Click("PuzzleSaveRetry23");yield return Idle(f);f.Click("PuzzleCatalogue");yield return Idle(f);f.Open();yield return Idle(f);
                f.DisplayCount(0);Assert.IsFalse(f.Has("PuzzleSaveRetry23"));Assert.IsFalse(f.Local.PuzzleSolved(id));f.Offline();
                if(f.Item.Energy==null)
                {
                    int attempts=f.Protector.Writes;f.Protector.FailWrites=true;f.Click(f.Undo);yield return Idle(f);
                    Assert.AreEqual(attempts,f.Protector.Writes);Assert.IsFalse(f.Has("PuzzleSaveRetry23"),"Empty undo must not invent unsaved changes.");
                }
            }
            using(var fresh=new Fixture(id))
            {
                LocalCall(fresh.Local,"WriteFeatureRecord","puzzles",new JObject());fresh.Open();yield return Idle(fresh);
                byte[] empty=fresh.SavedBytes();fresh.Protector.FailWrites=true;fresh.Click(fresh.Edit);yield return Idle(fresh);fresh.Dirty();fresh.DisplayCount(1);
                int writes=fresh.Protector.Writes;fresh.Click("PuzzleReopenSaved23");yield return Idle(fresh);
                fresh.DisplayCount(0);Assert.IsFalse(fresh.Has("PuzzleSaveRetry23"));Assert.That(fresh.SavedBytes(),Is.EqualTo(empty));Assert.AreEqual(writes,fresh.Protector.Writes);fresh.Offline();
            }
        }
        [UnityTest] public IEnumerator RouteFailedEditUndoRetryAndExplicitReopen()=>Recovery("PUZ-001");
        [UnityTest] public IEnumerator EnergyFailedEditUndoRetryAndExplicitReopen()=>Recovery("PUZ-013");
        [UnityTest] public IEnumerator SequenceFailedEditUndoRetryAndExplicitReopen()=>Recovery("PUZ-025");
        [UnityTest] public IEnumerator StaleEditingUndoRetryAndReopenRejectBeforeIO()
        {
            foreach(string action in new[]{"route-edit","route-undo","energy-edit","sequence-edit","sequence-undo","retry","reopen"})
            foreach(string replacement in new[]{"view","profile","same-slot-owner","slot","puzzle"})
            {
                string id=action.StartsWith("energy",StringComparison.Ordinal)?"PUZ-013":action.StartsWith("sequence",StringComparison.Ordinal)?"PUZ-025":"PUZ-001";
                using(var f=new Fixture(id))
                {
                    f.Open();yield return Idle(f);
                    if(action.EndsWith("undo",StringComparison.Ordinal))f.Click(f.Edit);
                    if(action=="retry" || action=="reopen"){f.Protector.FailWrites=true;f.Click(f.Edit);f.Protector.FailWrites=false;}
                    string button=action=="retry"?"PuzzleSaveRetry23":action=="reopen"?"PuzzleReopenSaved23":action.EndsWith("undo",StringComparison.Ordinal)?f.Undo:f.Edit;
                    var stale=f.Button(button).onClick;
                    var b=new R1LocalProfile(f.PathRoot,"B",f.Protector);b.SavePuzzle(id,Fixture.Empty(f.Item),false);
                    if(replacement=="view")f.Panel.Open("puzzles","A",1);
                    else if(replacement=="profile"){f.Local=b;Field("local").SetValue(f.Panel,b);Field("slot").SetValue(f.Panel,"B");}
                    else if(replacement=="same-slot-owner"){f.Local=new R1LocalProfile(f.PathRoot,"A",f.Protector);Field("local").SetValue(f.Panel,f.Local);}
                    else if(replacement=="slot")Field("slot").SetValue(f.Panel,"B");
                    else Field("puzzle").SetValue(f.Panel,f.Panel.Catalogue.Puzzles.First(x=>x.Type==f.Item.Type && x.Id!=id));
                    byte[] oldA=f.SavedBytes(),oldB=File.ReadAllBytes(f.SavePath("B"));JObject oldDraft=f.Draft();string oldView=f.Texts();int reads=f.Protector.Reads,writes=f.Protector.Writes;
                    stale.Invoke();yield return Idle(f);string context=action+"/"+replacement;
                    Assert.AreEqual(reads,f.Protector.Reads,context);Assert.AreEqual(writes,f.Protector.Writes,context);
                    Assert.IsTrue(JToken.DeepEquals(oldDraft,f.Draft()),context);Assert.AreEqual(oldView,f.Texts(),context);
                    Assert.That(f.SavedBytes(),Is.EqualTo(oldA),context);Assert.That(File.ReadAllBytes(f.SavePath("B")),Is.EqualTo(oldB),context);f.Offline();
                }
            }
        }
        [UnityTest] public IEnumerator UnsupportedRecordsAndReadFailuresKeepUnsavedDraftAndStoredBytes()
        {
            foreach(string fault in new[]{"future","answer","help","json","read"})
            using(var f=new Fixture("PUZ-001"))
            {
                f.Open();yield return Idle(f);f.Protector.FailWrites=true;f.Click(f.Edit);yield return Idle(f);f.Protector.FailWrites=false;
                JObject records=Record(f.Local,"puzzles")!;
                if(fault=="future")records[f.Id]!["content_version"]="future";
                if(fault=="answer")records[f.Id]!["answer"]=new JObject { ["commands"]=new JArray("INVALID") };
                if(fault=="help")records[f.Id]!["help21"]=new JObject { ["schema"]=99 };
                if(fault!="read")LocalCall(f.Local,"WriteFeatureRecord","puzzles",records);
                if(fault=="json")File.WriteAllText(f.SavePath(),"{invalid",System.Text.Encoding.UTF8);
                byte[] before=f.SavedBytes();JObject draft=f.Draft();int writes=f.Protector.Writes;f.Protector.FailReads=fault=="read";
                Assert.DoesNotThrow(()=>f.Click("PuzzleSaveRetry23"));yield return Idle(f);f.Dirty();
                Assert.DoesNotThrow(()=>f.Click("PuzzleReopenSaved23"));yield return Idle(f);f.Dirty();f.DisplayCount(1);
                Assert.IsTrue(JToken.DeepEquals(draft,f.Draft()));Assert.That(f.SavedBytes(),Is.EqualTo(before));Assert.AreEqual(writes,f.Protector.Writes);f.Protector.FailReads=false;f.Offline();
            }
        }
        [UnityTest] public IEnumerator RecoveryRetainsHelpFirstCompletionPendingAndRewardMetadata()
        {
            using(var f=new Fixture("PUZ-001"))
            {
                string answer=JObject.Parse(Resources.Load<TextAsset>("R1Content/puzzles/"+f.Id).text)["author_solution"]!.ToString(Formatting.None);
                LocalCall(f.Local,"SavePuzzleWithAdaptation22",f.Item,answer,true,PuzzleHelp21.Progress(2,3),true);
                JObject records=Record(f.Local,"puzzles")!;records[f.Id]!["pending_sync"]=new JObject { ["synthetic_marker"]="retain" };records[f.Id]!["reward"]=new JObject { ["synthetic_marker"]="retain" };
                LocalCall(f.Local,"WriteFeatureRecord","puzzles",records);new PuzzleAdaptation22Store(f.Local,f.Panel.Catalogue.Puzzles).Synchronize();
                f.Open();yield return Idle(f);JObject metadata=(JObject)Record(f.Local,"puzzles")![f.Id]!.DeepClone();metadata.Remove("answer");metadata.Remove("resume_order");
                string adaptation=Path.Combine(f.PathRoot,"slot-A",PuzzleAdaptation22Store.RecordName+R1PlatformSecurity.ProtectedExtension);byte[] adaptationBefore=File.ReadAllBytes(adaptation),before=f.SavedBytes();
                f.Protector.FailWrites=true;f.Click("UndoRoute");yield return Idle(f);f.Dirty();Assert.That(f.SavedBytes(),Is.EqualTo(before));
                f.Protector.FailWrites=false;f.Click("PuzzleSaveRetry23");yield return Idle(f);
                JObject after=(JObject)Record(f.Local,"puzzles")![f.Id]!.DeepClone();after.Remove("answer");after.Remove("resume_order");Assert.IsTrue(JToken.DeepEquals(metadata,after));Assert.That(File.ReadAllBytes(adaptation),Is.EqualTo(adaptationBefore));
                f.Protector.FailWrites=true;f.Click("UndoRoute");yield return Idle(f);f.Dirty();f.Protector.FailWrites=false;
                f.Click("HintRead21-2");yield return Idle(f);Assert.IsFalse(f.Has("PuzzleSaveRetry23"));Assert.IsTrue(JToken.DeepEquals(f.Draft(),Record(f.Local,"puzzles")![f.Id]!["answer"]));
                after=(JObject)Record(f.Local,"puzzles")![f.Id]!.DeepClone();after.Remove("answer");after.Remove("resume_order");Assert.IsTrue(JToken.DeepEquals(metadata,after));Assert.IsTrue(f.Local.PuzzleSolved(f.Id));f.Offline();
            }
        }
    }
}
