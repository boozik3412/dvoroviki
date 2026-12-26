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
    public sealed class PuzzleHelp21StateTests
    {
        private sealed class Protector : IPayloadProtector
        {
            public bool Fail;
            public byte[] Protect(byte[] data) { if(Fail)throw new IOException("synthetic help write failure");return (byte[])data.Clone(); }
            public byte[] Unprotect(byte[] data)=>(byte[])data.Clone();
        }
        private static string Root()
        {
#if UNITY_EDITOR
            return Path.Combine(Application.temporaryCachePath,"puzzle-help21",Guid.NewGuid().ToString("N"));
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
        private static R1Puzzle Puzzle(string id)
        { byte[] data=Content(id);using var sha=SHA256.Create();return R1Puzzle.Parse(data,BitConverter.ToString(sha.ComputeHash(data)).Replace("-","").ToLowerInvariant()); }
        private static object? Invoke(R1LocalProfile local,string name,params object[] args)
        {
            try { return typeof(R1LocalProfile).GetMethod(name,BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(local,args); }
            catch(TargetInvocationException error) when(error.InnerException!=null)
            { ExceptionDispatchInfo.Capture(error.InnerException).Throw();throw; }
        }
        private static JObject? Records(R1LocalProfile local)=>(JObject?)Invoke(local,"ReadFeatureRecord","puzzles");
        private static void Seed(R1LocalProfile local,JObject value)=>Invoke(local,"WriteFeatureRecord","puzzles",value);
        private static PuzzleHelp21 Save(R1LocalProfile local,string id,string answer,bool solved,int hints,int mistakes)=>
            (PuzzleHelp21)Invoke(local,"SavePuzzleWithHelp21",id,answer,solved,PuzzleHelp21.Progress(hints,mistakes))!;
        private static string FilePath(string root,string slot="A")=>Path.Combine(root,"slot-"+slot,"puzzles"+R1PlatformSecurity.ProtectedExtension);
        private const string Route="{\"commands\":[\"R\"]}";

        [Test] public void AllThreeDraftKindsRetainHelpThroughRecreationAndCorrectSolution()
        {
            foreach(string id in new[]{"PUZ-001","PUZ-013","PUZ-025"})
            {
                string root=Root();var local=new R1LocalProfile(root,"A",new Protector());var item=Puzzle(id);
                string wrong=id=="PUZ-001"?Route:id=="PUZ-013"?"{\"edges\":[]}":"{\"order\":[\"notice\",\"look\",\"draw\"]}";
                Assert.AreNotEqual(AnswerKind.Solved,item.Evaluate(wrong).Kind);
                Save(local,id,wrong,false,1,1);local=new R1LocalProfile(root,"A",new Protector());
                var restored=PuzzleHelp21.Read(Records(local)![id]);Assert.AreEqual(1,restored.Hints);Assert.AreEqual(1,restored.Mistakes);
                Save(local,id,wrong,false,2,3);local=new R1LocalProfile(root,"A",new Protector());
                string solution=JObject.Parse(System.Text.Encoding.UTF8.GetString(Content(id)))["author_solution"]!.ToString(Formatting.None);
                Assert.AreEqual(AnswerKind.Solved,item.Evaluate(solution).Kind);
                local.SavePuzzle(id,solution,false);restored=PuzzleHelp21.Read(Records(local)![id]);
                Assert.AreEqual(2,restored.Hints);Assert.IsTrue(restored.WalkthroughAvailable);
                Save(local,id,solution,true,restored.Hints,restored.Mistakes);
                Assert.IsTrue(new R1LocalProfile(root,"A",new Protector()).PuzzleSolved(id));
                Assert.AreEqual(2,PuzzleHelp21.Read(Records(local)![id]).Hints);Assert.IsFalse(Directory.Exists(local.QueueRoot));
            }
        }
        [Test] public void LegacyAndUnownedRecordFieldsSurviveHelpAndDraftChanges()
        {
            string root=Root();var local=new R1LocalProfile(root,"A",new Protector());
            var legacy=new JObject { ["answer"]=JObject.Parse(Route),["solved"]=true,["pending_sync"]=new JObject { ["marker"]="retain" },["reward"]=new JObject { ["server_only"]=true } };
            var other=new JObject { ["opaque"]="untouched" };Seed(local,new JObject { ["PUZ-001"]=legacy.DeepClone(),["other"]=other.DeepClone() });
            byte[] before=File.ReadAllBytes(FilePath(root));var help=PuzzleHelp21.Read(Records(local)!["PUZ-001"]);
            Assert.IsTrue(help.CanSave);Assert.AreEqual(0,help.Hints);Assert.That(File.ReadAllBytes(FilePath(root)),Is.EqualTo(before));
            Save(local,"PUZ-001",Route,false,1,2);local.SavePuzzle("PUZ-001","{\"commands\":[\"D\"]}",false);
            JObject all=Records(local)!;JObject saved=(JObject)all["PUZ-001"]!;
            Assert.IsTrue((bool)saved["solved"]!);Assert.IsTrue(JToken.DeepEquals(saved["pending_sync"],legacy["pending_sync"]));
            Assert.IsTrue(JToken.DeepEquals(saved["reward"],legacy["reward"]));Assert.IsTrue(JToken.DeepEquals(all["other"],other));
            Assert.AreEqual(LocalContentResume20.ContentVersion,(string?)saved["content_version"]);Assert.AreEqual(1,PuzzleHelp21.Read(saved).Hints);
        }
        [Test] public void MalformedHelpAndForeignVersionsCannotOverwriteOriginalBytes()
        {
            var valid=new JObject { ["answer"]=JObject.Parse(Route),["solved"]=false,["content_version"]=LocalContentResume20.ContentVersion,["help21"]=PuzzleHelp21.Progress(1,2).Encode() };
            Action<JObject>[] corrupt={
                x=>x["content_version"]="future",x=>x["help21"]!["schema"]=2,x=>x["help21"]!["hints"]=-1,
                x=>x["help21"]!["hints"]=3,x=>x["help21"]!["mistakes"]=4,x=>x["help21"]!["mistakes"]=1.5,
                x=>x["help21"]!["hints"]="1",x=>x["help21"]!["extra"]=true,x=>x["help21"]=JValue.CreateNull(),
                x=>x.Remove("content_version"),x=>x["solved"]="false",x=>x["answer"]=new JArray()
            };
            foreach(var edit in corrupt)
            {
                string root=Root();var local=new R1LocalProfile(root,"A",new Protector());var value=(JObject)valid.DeepClone();edit(value);
                Seed(local,new JObject { ["PUZ-001"]=value });byte[] before=File.ReadAllBytes(FilePath(root));
                Assert.IsFalse(PuzzleHelp21.Read(value).CanSave);
                Assert.Throws<InvalidDataException>(()=>local.SavePuzzle("PUZ-001",Route,false));
                Assert.Throws<InvalidDataException>(()=>Save(local,"PUZ-001",Route,false,2,3));
                Assert.That(File.ReadAllBytes(FilePath(root)),Is.EqualTo(before));
            }
            Assert.IsFalse(PuzzleHelp21.Read(new JValue("broken")).CanSave);
        }
        [Test] public void ThresholdsSaturateAndStaleProgressNeverRegressesHelp()
        {
            var local=new R1LocalProfile(Root(),"A",new Protector());Save(local,"PUZ-001",Route,false,int.MaxValue,int.MaxValue);
            var stale=Save(local,"PUZ-001",Route,false,0,0);Assert.AreEqual(2,stale.Hints);Assert.AreEqual(3,stale.Mistakes);Assert.IsTrue(stale.WalkthroughAvailable);
            local.SavePuzzle("PUZ-001","{\"commands\":[\"D\"]}",false);var record=Records(local)!["PUZ-001"]!;
            Assert.That(((JObject)record["help21"]!).Properties().Select(x=>x.Name),Is.EquivalentTo(new[]{"schema","hints","mistakes"}));
            Assert.AreEqual(2,PuzzleHelp21.Read(record).Hints);Assert.AreEqual(3,PuzzleHelp21.Read(record).Mistakes);
            Assert.Throws<ArgumentOutOfRangeException>(()=>PuzzleHelp21.Progress(-1,0));
        }
        [Test] public void ProfileIsolationAndLocalSolvedNeverCreateAuthorityOrRewards()
        {
            string root=Root();var a=new R1LocalProfile(root,"A",new Protector());Save(a,"PUZ-001",Route,true,2,3);byte[] before=File.ReadAllBytes(FilePath(root));
            var b=new R1LocalProfile(root,"B",new Protector());Assert.IsNull(b.SavedPuzzleAnswer("PUZ-001"));Assert.IsNull(Records(b));
            Save(b,"PUZ-001","{\"commands\":[\"D\"]}",false,1,1);Assert.That(File.ReadAllBytes(FilePath(root)),Is.EqualTo(before));
            Assert.IsTrue(a.PuzzleSolved("PUZ-001"));Assert.IsFalse(b.PuzzleSolved("PUZ-001"));Assert.AreEqual(1,PuzzleHelp21.Read(Records(b)!["PUZ-001"]).Hints);
            foreach(var local in new[]{a,b})
            {
                Assert.IsFalse(Directory.Exists(local.QueueRoot));
                foreach(string name in new[]{"binding","session","server-state","match"})Assert.IsNull(Invoke(local,"ReadFeatureRecord",name));
                Assert.That(((JObject)Records(local)!["PUZ-001"]!).Properties().Select(x=>x.Name),Is.EquivalentTo(new[]{"answer","solved","content_version","resume_order","help21"}));
            }
        }
        [Test] public void FailedProtectedWriteRetainsPreviousAnswerAndHelp()
        {
            string root=Root();var protector=new Protector();var local=new R1LocalProfile(root,"A",protector);Save(local,"PUZ-001",Route,false,1,1);byte[] before=File.ReadAllBytes(FilePath(root));
            protector.Fail=true;Assert.Throws<IOException>(()=>Save(local,"PUZ-001","{\"commands\":[\"D\"]}",false,2,3));
            Assert.That(File.ReadAllBytes(FilePath(root)),Is.EqualTo(before));var reopened=new R1LocalProfile(root,"A",new Protector());
            Assert.IsTrue(JToken.DeepEquals(JObject.Parse(reopened.SavedPuzzleAnswer("PUZ-001")!),JObject.Parse(Route)));
            var help=PuzzleHelp21.Read(Records(reopened)!["PUZ-001"]);Assert.AreEqual(1,help.Hints);Assert.AreEqual(1,help.Mistakes);
        }
    }
}
