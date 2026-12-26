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
    public sealed class PuzzleSave23BaselineReproTests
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
        private static string Root()=>Path.Combine(Application.temporaryCachePath,"puzzle-save23-baseline-repro",Guid.NewGuid().ToString("N"));
        private sealed class Fixture : IDisposable
        {
            public readonly string PathRoot=Root();
            public readonly GameObject Host=new GameObject("PuzzleSave23Flow");
            public readonly R1Panel Panel;
            public readonly Protector Protector=new Protector();
            public R1LocalProfile Local;
            public readonly string Id;
            public Fixture(string id)
            {
                Id=id;Panel=Host.AddComponent<R1Panel>();Panel.Configure(Path.Combine(PathRoot,"legacy"),PathRoot,()=>{});
                Local=new R1LocalProfile(PathRoot,"A",Protector);Field("local").SetValue(Panel,Local);Field("slot").SetValue(Panel,"A");
                Local.SavePuzzle(id,Empty(Item),false);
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
            public void Dispose()=>UnityEngine.Object.DestroyImmediate(Host);
        }
        private static IEnumerator Idle(Fixture f)
        { DateTime limit=DateTime.UtcNow.AddSeconds(10);while(f.Panel.Busy){Assert.Less(DateTime.UtcNow,limit);yield return null;}yield return null;Assert.AreEqual(string.Empty,f.Panel.LastErrorCode); }
        [UnityTest] public IEnumerator IOExceptionInterruptsRedrawForAllThreeEditors()
        {
            foreach(string id in new[]{"PUZ-001","PUZ-013","PUZ-025"})
            using(var f=new Fixture(id))
            {
                f.Open();yield return Idle(f);string visible=f.Texts();byte[] saved=f.SavedBytes();Assert.AreEqual(0,f.Count);
                f.Protector.FailWrites=true;
                Assert.Throws<IOException>(()=>f.Click(f.Edit),"Frozen pre23 handler must propagate the synthetic write failure.");
                yield return Idle(f);
                Assert.AreEqual(1,f.Count,"List mutation happened before the failed write.");
                Assert.AreEqual(visible,f.Texts(),"Original production view was not redrawn.");
                Assert.That(f.SavedBytes(),Is.EqualTo(saved),"Previous protected record remains intact for this injected failure.");
                Assert.IsFalse(f.Has("PuzzleSaveRetry23"));f.Offline();
            }
        }
    }
}
