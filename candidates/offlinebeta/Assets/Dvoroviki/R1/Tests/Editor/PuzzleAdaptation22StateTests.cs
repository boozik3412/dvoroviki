#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Security.Cryptography;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.Content;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
#if UNITY_EDITOR
using UnityEngine;
#endif
namespace Dvoroviki.R1.Tests
{
    public sealed class PuzzleAdaptation22StateTests
    {
        private sealed class Protector : IPayloadProtector
        {
            public bool FailAdaptation;
            public byte[] Protect(byte[] bytes)
            {
                if(FailAdaptation && JObject.Parse(System.Text.Encoding.UTF8.GetString(bytes)).Property("types")!=null)throw new IOException("Synthetic adaptation write failure");
                return (byte[])bytes.Clone();
            }
            public byte[] Unprotect(byte[] bytes)=>(byte[])bytes.Clone();
        }
        private static string Root()
        {
#if UNITY_EDITOR
            return Path.Combine(Application.temporaryCachePath,"puzzle-adaptation22",Guid.NewGuid().ToString("N"));
#else
            return Path.Combine(AppContext.BaseDirectory,"..","fixture-save",Guid.NewGuid().ToString("N"));
#endif
        }
        private static byte[] Content(string id)
        {
#if UNITY_EDITOR
            return Resources.Load<TextAsset>("R1Content/puzzles/"+id).bytes;
#else
            return File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"content","puzzles",id+".json"));
#endif
        }
        private static R1Puzzle[] Catalogue()=>Enumerable.Range(1,36).Select(n=>
        { byte[] bytes=Content("PUZ-"+n.ToString("000"));using var sha=SHA256.Create();return R1Puzzle.Parse(bytes,BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","").ToLowerInvariant()); }).ToArray();
        private static string Answer(R1Puzzle item)=>JObject.Parse(System.Text.Encoding.UTF8.GetString(Content(item.Id)))["author_solution"]!.ToString(Formatting.None);
        private static object? Call(R1LocalProfile local,string name,params object[] args)
        {
            try{return typeof(R1LocalProfile).GetMethod(name,BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(local,args);}
            catch(TargetInvocationException error) when(error.InnerException!=null){ExceptionDispatchInfo.Capture(error.InnerException).Throw();throw;}
        }
        private static JObject? Feature(R1LocalProfile local,string name)=>(JObject?)Call(local,"ReadFeatureRecord",name);
        private static JObject PuzzleRecord(R1LocalProfile local,string id)=>(JObject)Feature(local,"puzzles")![id]!;
        private static void Complete(R1LocalProfile local,R1Puzzle item,int hints=0,bool viewed=false,int mistakes=0)
        {
            string answer=Answer(item);Assert.AreEqual(AnswerKind.Solved,item.Evaluate(answer).Kind);
            Call(local,"SavePuzzleWithAdaptation22",item,answer,true,PuzzleHelp21.Progress(hints,mistakes),viewed);
        }
        private static string StatePath(string root,string slot="A")=>Path.Combine(root,"slot-"+slot,PuzzleAdaptation22Store.RecordName+R1PlatformSecurity.ProtectedExtension);

        [Test] public void ThreeNewFirstHintSolutionsOfferAdjacentHarderIndependentlyPerType()
        {
            var catalog=Catalogue();var local=new R1LocalProfile(Root(),"A",new Protector());var store=new PuzzleAdaptation22Store(local,catalog);
            foreach(string type in new[]{"route","energy_network","lyuma_sequence"})
            {
                var items=catalog.Where(p=>p.Type==type&&p.Difficulty=="intro").Take(3).ToArray();
                for(int i=0;i<items.Length;i++)
                {
                    Complete(local,items[i],i==1?1:0);var state=store.Synchronize();
                    if(i<2)Assert.IsNull(state.For(type).Offer);
                    else { Assert.AreEqual("practice",state.For(type).Offer!.To);Assert.AreEqual("harder",state.For(type).Offer!.Direction); }
                }
            }
            Assert.AreEqual(9,store.Synchronize().Seen);
        }
        [Test] public void SecondHintBreaksOnlyNewCompletionStreakAndRepeatsCannotFarm()
        {
            var catalog=Catalogue();var local=new R1LocalProfile(Root(),"A",new Protector());var store=new PuzzleAdaptation22Store(local,catalog);
            R1Puzzle Item(int id)=>catalog.Single(p=>p.Id=="PUZ-"+id.ToString("000"));
            Complete(local,Item(1),1);Assert.AreEqual(1,store.Synchronize().For("route").Good);
            Complete(local,Item(2),2);Assert.AreEqual(0,store.Synchronize().For("route").Good);
            Complete(local,Item(2));Assert.AreEqual(0,store.Synchronize().For("route").Good);
            Complete(local,Item(3));Complete(local,Item(3),2);Assert.AreEqual(1,store.Synchronize().For("route").Good);
            Complete(local,Item(4),1);Assert.AreEqual(2,store.Synchronize().For("route").Good);
            store.Choose("route","practice");Complete(local,Item(5));var state=store.Synchronize();
            Assert.AreEqual("challenge",state.For("route").Offer!.To);Assert.AreEqual(5,state.Seen);
            Assert.AreEqual(0,state.For("energy_network").Good);
        }
        [Test] public void AvailableExplanationDoesNotCountButDistinctViewedCompletionsOfferSimpler()
        {
            var catalog=Catalogue();var local=new R1LocalProfile(Root(),"A",new Protector());var store=new PuzzleAdaptation22Store(local,catalog);store.Choose("energy_network","practice");
            var tasks=catalog.Where(p=>p.Type=="energy_network"&&p.Difficulty=="practice").Take(3).ToArray();
            Complete(local,tasks[0],2,false,3);Assert.AreEqual(0,store.Synchronize().For("energy_network").Explained);
            Complete(local,tasks[1],0,true,3);Assert.AreEqual(1,store.Synchronize().For("energy_network").Explained);
            Complete(local,tasks[1],0,true,3);Assert.AreEqual(1,store.Synchronize().For("energy_network").Explained);
            Complete(local,tasks[2],0,true,3);var offer=store.Synchronize().For("energy_network").Offer!;
            Assert.AreEqual("simpler",offer.Direction);Assert.AreEqual("intro",offer.To);
        }
        [Test] public void DecisionsManualChoiceAndLevelBoundariesRemainPersistentAndOptional()
        {
            var catalog=Catalogue();string root=Root();var local=new R1LocalProfile(root,"A",new Protector());var store=new PuzzleAdaptation22Store(local,catalog);
            foreach(var item in catalog.Where(p=>p.Type=="route"&&p.Difficulty=="intro").Take(3))Complete(local,item);
            var offer=store.Synchronize().For("route").Offer!;Assert.IsNotNull(new PuzzleAdaptation22Store(new R1LocalProfile(root,"A",new Protector()),catalog).Synchronize().For("route").Offer);
            var before=Feature(local,"puzzles")!.DeepClone();var accepted=store.Decide("route",offer.Event,true);Assert.AreEqual("practice",accepted.For("route").Selected);Assert.IsNull(accepted.For("route").Offer);Assert.IsTrue(JToken.DeepEquals(before,Feature(local,"puzzles")));
            Complete(local,catalog.Single(p=>p.Id==offer.Event));Assert.IsNull(store.Synchronize().For("route").Offer);
            store.Choose("route","intro");Assert.AreEqual("intro",new PuzzleAdaptation22Store(new R1LocalProfile(root,"A",new Protector()),catalog).Synchronize().For("route").Selected);
            foreach(var item in catalog.Where(p=>p.Type=="energy_network"&&p.Difficulty=="challenge").Take(3))Complete(local,item);
            Assert.IsNull(store.Synchronize().For("energy_network").Offer);
            foreach(var item in catalog.Where(p=>p.Type=="lyuma_sequence"&&p.Difficulty=="intro").Take(2))Complete(local,item,2,true,3);
            Assert.IsNull(store.Synchronize().For("lyuma_sequence").Offer);
            var sparse=catalog.Where(p=>p.Type=="route"&&p.Difficulty!="practice").ToArray();var other=new R1LocalProfile(Root(),"A",new Protector());var sparseStore=new PuzzleAdaptation22Store(other,sparse);
            foreach(var item in sparse.Where(p=>p.Difficulty=="intro").Take(3))Complete(other,item);
            Assert.IsNull(sparseStore.Synchronize().For("route").Offer);Assert.Throws<ArgumentOutOfRangeException>(()=>sparseStore.Choose("route","practice"));
        }
        [Test] public void CorruptForeignAndFutureRecordsStayByteExactWithoutSilentReset()
        {
            var catalog=Catalogue();Action<JObject>[] mutations={x=>x["schema"]=2,x=>x["slot"]="B",x=>x["content_version"]="future",
                x=>x["types"]!["route"]!["good"]=4,x=>x["types"]!["route"]!["explained"]=-1,x=>x["seen"]=new JArray("UNKNOWN"),
                x=>x["seen"]=new JArray("PUZ-001","PUZ-001"),x=>x["extra"]=true,x=>x["types"]!["route"]!["offer"]=new JObject { ["from"]="intro",["to"]="challenge",["event"]="PUZ-001",["direction"]="harder" }};
            foreach(var mutate in mutations)
            {
                string root=Root();var local=new R1LocalProfile(root,"A",new Protector());var store=new PuzzleAdaptation22Store(local,catalog);store.Choose("route","intro");var bad=Feature(local,PuzzleAdaptation22Store.RecordName)!;mutate(bad);Call(local,"WritePuzzleAdaptation22",bad);byte[] bytes=File.ReadAllBytes(StatePath(root));
                Assert.Throws<InvalidDataException>(()=>store.Synchronize());Assert.Throws<InvalidDataException>(()=>store.Choose("route","practice"));Assert.Throws<InvalidDataException>(()=>store.Decide("route","PUZ-001",true));Assert.That(File.ReadAllBytes(StatePath(root)),Is.EqualTo(bytes));
            }
            var owner=new R1LocalProfile(Root(),"A",new Protector());var item=catalog[0];owner.SavePuzzle(item.Id,Answer(item),false);var puzzles=Feature(owner,"puzzles")!;puzzles[item.Id]![PuzzleAdaptation22Facts.First]=new JObject { ["schema"]=99 };Call(owner,"WriteFeatureRecord","puzzles",puzzles);
            Complete(owner,item);Assert.IsTrue(owner.PuzzleSolved(item.Id));Assert.AreEqual(99,(int)PuzzleRecord(owner,item.Id)[PuzzleAdaptation22Facts.First]!["schema"]!);
            Assert.Throws<InvalidDataException>(()=>new PuzzleAdaptation22Store(owner,catalog).Synchronize());
            foreach(JToken badView in new JToken[]{new JValue(true),new JObject { ["schema"]=2,["content_version"]=LocalContentResume20.ContentVersion,["viewed"]=true },new JObject { ["schema"]=1,["content_version"]="future",["viewed"]=true }})
            {
                var isolated=new R1LocalProfile(Root(),"A",new Protector());isolated.SavePuzzle(item.Id,Answer(item),false);var values=Feature(isolated,"puzzles")!;values[item.Id]![PuzzleAdaptation22Facts.Viewed]=badView.DeepClone();Call(isolated,"WriteFeatureRecord","puzzles",values);
                Complete(isolated,item);Assert.IsTrue(isolated.PuzzleSolved(item.Id));Assert.IsTrue(JToken.DeepEquals(badView,PuzzleRecord(isolated,item.Id)[PuzzleAdaptation22Facts.Viewed]));
                Assert.Throws<InvalidDataException>(()=>new PuzzleAdaptation22Store(isolated,catalog).Synchronize());
            }
        }
        [Test] public void RecommendationWriteFailurePreservesSolveAndPendingFactsReplayExactlyOnce()
        {
            var catalog=Catalogue();string root=Root();var protector=new Protector();var local=new R1LocalProfile(root,"A",protector);var store=new PuzzleAdaptation22Store(local,catalog);store.Choose("route","intro");byte[] before=File.ReadAllBytes(StatePath(root));var item=catalog.Single(p=>p.Id=="PUZ-001");
            protector.FailAdaptation=true;Complete(local,item,1);var first=PuzzleRecord(local,item.Id)[PuzzleAdaptation22Facts.First]!.DeepClone();Assert.Throws<IOException>(()=>store.Synchronize());Assert.IsTrue(local.PuzzleSolved(item.Id));Assert.That(File.ReadAllBytes(StatePath(root)),Is.EqualTo(before));
            Call(local,"SavePuzzleWithHelp21",item.Id,Answer(item),false,PuzzleHelp21.Progress(2,3));Assert.IsTrue(JToken.DeepEquals(first,PuzzleRecord(local,item.Id)[PuzzleAdaptation22Facts.First]));
            protector.FailAdaptation=false;var recovered=store.Synchronize();Assert.AreEqual(1,recovered.Seen);Assert.AreEqual(1,recovered.For("route").Good);Assert.IsFalse(store.Synchronize().SavedChanges);
            Complete(local,catalog.Single(p=>p.Id=="PUZ-002"));Complete(local,catalog.Single(p=>p.Id=="PUZ-003"));var offer=store.Synchronize().For("route").Offer!;before=File.ReadAllBytes(StatePath(root));protector.FailAdaptation=true;
            Assert.Throws<IOException>(()=>store.Decide("route",offer.Event,true));Assert.That(File.ReadAllBytes(StatePath(root)),Is.EqualTo(before));protector.FailAdaptation=false;Assert.AreEqual("practice",store.Decide("route",offer.Event,true).For("route").Selected);
        }
        [Test] public void LegacySolvedAndPostCompletionRereadingDoNotCreateNewEvents()
        {
            var catalog=Catalogue();var local=new R1LocalProfile(Root(),"A",new Protector());var store=new PuzzleAdaptation22Store(local,catalog);var old=catalog.Single(p=>p.Id=="PUZ-001");local.SavePuzzle(old.Id,Answer(old),true);Complete(local,old,0,true,3);Assert.AreEqual(0,store.Synchronize().Seen);
            var fresh=catalog.Single(p=>p.Id=="PUZ-002");Complete(local,fresh);Assert.AreEqual(1,store.Synchronize().Seen);Call(local,"MarkPuzzleWalkthrough22",fresh.Id);Complete(local,fresh,0,true,3);var state=store.Synchronize();Assert.AreEqual(1,state.Seen);Assert.AreEqual(0,state.For("route").Explained);Assert.IsFalse((bool)PuzzleRecord(local,fresh.Id)[PuzzleAdaptation22Facts.First]!["walkthrough"]!);
        }
        [Test] public void ProfileIsolationMinimalStateAndSinglePendingOfferPreventNagging()
        {
            var catalog=Catalogue();string root=Root();var a=new R1LocalProfile(root,"A",new Protector());var store=new PuzzleAdaptation22Store(a,catalog);var tasks=catalog.Where(p=>p.Type=="route"&&p.Difficulty=="practice").Take(3).ToArray();
            Complete(a,tasks[0],0,true,3);Complete(a,tasks[1]);Complete(a,tasks[2],0,true,3);var offer=store.Synchronize().For("route").Offer!;Assert.AreEqual("simpler",offer.Direction,"Single-banner tie choice is explicit and reversible.");byte[] original=File.ReadAllBytes(StatePath(root));
            var b=new R1LocalProfile(root,"B",new Protector());var bStore=new PuzzleAdaptation22Store(b,catalog);Assert.AreEqual(0,bStore.Synchronize().Seen);Complete(b,tasks[0]);Assert.AreEqual(1,bStore.Synchronize().Seen);Assert.That(File.ReadAllBytes(StatePath(root)),Is.EqualTo(original));
            Assert.AreEqual(offer.Event,store.Decide("route","stale-event",true).For("route").Offer!.Event);var declined=store.Decide("route",offer.Event,false);Assert.AreEqual("practice",declined.For("route").Selected);Assert.IsNull(declined.For("route").Offer);Assert.IsNull(store.Synchronize().For("route").Offer);
            var data=Feature(a,PuzzleAdaptation22Store.RecordName)!;Assert.That(data.Properties().Select(x=>x.Name),Is.EquivalentTo(new[]{"schema","slot","content_version","types","seen"}));
            Assert.That(((JObject)PuzzleRecord(a,tasks[0].Id)[PuzzleAdaptation22Facts.First]!).Properties().Select(x=>x.Name),Is.EquivalentTo(new[]{"schema","order","second_hint","walkthrough"}));
            foreach(var local in new[]{a,b}){Assert.IsFalse(Directory.Exists(local.QueueRoot));foreach(string key in new[]{"binding","session","server-state","match"})Assert.IsNull(Feature(local,key));}
        }
    }
}
