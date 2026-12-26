#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Text;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.Content;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
#if UNITY_EDITOR
using UnityEngine;
#endif
namespace Dvoroviki.R1.Tests
{
    public sealed class LocalResume20StateTests
    {
        private sealed class Protector : IPayloadProtector
        { public byte[] Protect(byte[] v)=>(byte[])v.Clone();public byte[] Unprotect(byte[] v)=>(byte[])v.Clone(); }
        private static string Root()
        {
#if UNITY_EDITOR
            return Path.Combine(Application.temporaryCachePath,"local-resume20",Guid.NewGuid().ToString("N"));
#else
            return Path.Combine(AppContext.BaseDirectory,"..","fixture-save",Guid.NewGuid().ToString("N"));
#endif
        }
        private static byte[] Content(string name)
        {
#if UNITY_EDITOR
            return Resources.Load<TextAsset>("R1Content/"+name).bytes;
#else
            return File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"content",name+".json"));
#endif
        }
        // Invoke the same runtime hash implementation without widening its production visibility.
        private static string ContentHash(byte[] bytes) => (string)typeof(MvpMigration)
            .GetMethod("Hash",BindingFlags.Static|BindingFlags.NonPublic)!.Invoke(null,new object[]{bytes})!;
        private static R1Story Story() { byte[] b=Content("stories/STORY-001");return R1Story.Parse(b,ContentHash(b)); }
        private static R1Puzzle Puzzle(string id) { byte[] b=Content("puzzles/"+id);return R1Puzzle.Parse(b,ContentHash(b)); }
        private static JObject? Record(R1LocalProfile local,string name) => (JObject?)typeof(R1LocalProfile)
            .GetMethod("ReadFeatureRecord",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(local,new object[]{name});
        private static JObject Mark(R1Story story,int page=1) => new JObject { ["family"]=story.Family,["presentation"]=story.Presentations[0].Id,
            ["completed"]=false,["page"]=page,["content_version"]=LocalContentResume20.ContentVersion };
        private static void PutSynthetic(string root,string name,JObject value) =>
            File.WriteAllText(Path.Combine(root,"slot-A",name+R1PlatformSecurity.ProtectedExtension),value.ToString(),new UTF8Encoding(false));

        [Test] public void PreferencesPersistPerSlotAcrossStoreRecreation()
        {
            string root=Root();var a=new R1LocalProfile(root,"A",new Protector());var b=new R1LocalProfile(root,"B",new Protector());
            a.SaveReadingPreferences20(150,true);b.SaveReadingPreferences20(125,false);
            var againA=new R1LocalProfile(root,"A",new Protector()).LoadReadingPreferences20();
            var againB=new R1LocalProfile(root,"B",new Protector()).LoadReadingPreferences20();
            Assert.AreEqual(150,againA.TextPercent);Assert.IsTrue(againA.Evening);Assert.AreEqual(125,againB.TextPercent);Assert.IsFalse(againB.Evening);
            Assert.Throws<ArgumentOutOfRangeException>(()=>a.SaveReadingPreferences20(999,true));
            Assert.AreEqual(150,a.LoadReadingPreferences20().TextPercent);
        }
        [Test] public void FuturePreferencesCannotOverwriteOriginalRecord()
        {
            string root=Root();var local=new R1LocalProfile(root,"A",new Protector());local.SaveReadingPreferences20(125,true);
            var unknown=new JObject { ["schema"]=2,["text_percent"]=125,["evening"]=true };PutSynthetic(root,"reading-preferences20",unknown);
            string file=Path.Combine(root,"slot-A","reading-preferences20"+R1PlatformSecurity.ProtectedExtension);byte[] before=File.ReadAllBytes(file);
            Assert.IsFalse(local.LoadReadingPreferences20().CanSave);Assert.Throws<InvalidDataException>(()=>local.SaveReadingPreferences20(100,false));
            Assert.That(File.ReadAllBytes(file),Is.EqualTo(before));
            unknown["schema"]=new JValue(BigInteger.Parse("99999999999999999999999999999"));
            Assert.IsFalse(ReadingPreferences20.Read(unknown).CanSave);
        }
        [TestCase(78)] [TestCase(89)] [TestCase(111)]
        public void SmallerReadingPreferencesPersistWithoutChangingBookmarkOrOtherSlot(int percent)
        {
            string root=Root();var a=new R1LocalProfile(root,"A",new Protector());var b=new R1LocalProfile(root,"B",new Protector());
            R1Story story=Story();a.SaveReading(story.Id,story.Family,story.Presentations[0].Id,1,false);
            b.SaveReadingPreferences20(150,false);
            string bookmark=Path.Combine(root,"slot-A","reading"+R1PlatformSecurity.ProtectedExtension);byte[] before=File.ReadAllBytes(bookmark);
            a.SaveReadingPreferences20(percent,true);
            var again=new R1LocalProfile(root,"A",new Protector()).LoadReadingPreferences20();
            Assert.AreEqual(percent,again.TextPercent);Assert.IsTrue(again.Evening);Assert.IsTrue(again.CanSave);
            Assert.AreEqual(150,b.LoadReadingPreferences20().TextPercent);Assert.IsFalse(b.LoadReadingPreferences20().Evening);
            Assert.That(File.ReadAllBytes(bookmark),Is.EqualTo(before));Assert.IsFalse(Directory.Exists(a.QueueRoot));
            foreach(int invalid in new[]{0,77,79,88,90,110,112,151,999})
            {
                Assert.Throws<ArgumentOutOfRangeException>(()=>a.SaveReadingPreferences20(invalid,false));
                var malformed=ReadingPreferences20.Create(percent,true);malformed["text_percent"]=invalid;
                Assert.IsFalse(ReadingPreferences20.Read(malformed).CanSave);
            }
            Assert.AreEqual(percent,a.LoadReadingPreferences20().TextPercent);
        }
        [Test] public void LatestSaveOrderAndCompletedFlagsSurviveEdits()
        {
            var local=new R1LocalProfile(Root(),"A",new Protector());R1Story s=Story();
            local.SaveReading(s.Id,s.Family,s.Presentations[0].Id,1,true);
            long first=LocalContentResume20.Order(Record(local,"reading")![s.Id]);
            local.SaveReading(s.Id,s.Family,s.Presentations[1].Id,0,false);
            Assert.Greater(LocalContentResume20.Order(Record(local,"reading")![s.Id]),first);Assert.IsTrue(local.StoryCompleted(s.Id));
            local.SavePuzzle("PUZ-001","{\"commands\":[\"R\"]}",true);local.SavePuzzle("PUZ-013","{\"edges\":[]}",false);
            var all=Record(local,"puzzles")!;Assert.Greater(LocalContentResume20.Order(all["PUZ-013"]),LocalContentResume20.Order(all["PUZ-001"]));
            local.SavePuzzle("PUZ-001","{\"commands\":[]}",false);Assert.IsTrue(local.PuzzleSolved("PUZ-001"));
            Assert.Greater(LocalContentResume20.Order(Record(local,"puzzles")!["PUZ-001"]),LocalContentResume20.Order(all["PUZ-013"]));
            Assert.That(Record(local,"reading")![s.Id]!.Children<JProperty>().Select(x=>x.Name),Is.EquivalentTo(new[]{"family","presentation","page","completed","content_version","resume_order"}));
        }
        [Test] public void StoryVersionAndPageAreValidatedWithoutMutatingBookmark()
        {
            var s=Story();var v=Mark(s);string before=v.ToString();var ready=LocalContentResume20.Story(s,v);
            Assert.AreEqual(LocalResumeState20.Ready,ready.State);Assert.AreEqual(1,ready.Page);Assert.AreEqual(before,v.ToString());
            v["content_version"]="future";Assert.AreEqual(LocalResumeState20.Incompatible,LocalContentResume20.Story(s,v).State);
            v=Mark(s);v["presentation"]="removed-presentation";Assert.AreEqual(LocalResumeState20.Incompatible,LocalContentResume20.Story(s,v).State);
            v=Mark(s,999);Assert.AreEqual(LocalResumeState20.Invalid,LocalContentResume20.Story(s,v).State);
            v["page"]=new JValue(BigInteger.Parse("99999999999999999999999999999"));Assert.AreEqual(LocalResumeState20.Invalid,LocalContentResume20.Story(s,v).State);
            Assert.AreEqual(0,LocalContentResume20.Order(new JValue("malformed")));
        }
        [Test] public void PartialPuzzleDraftsRemainResumableAndBadVersionsDoNot()
        {
            var examples=new[]{("PUZ-001",JObject.Parse("{\"commands\":[\"R\"]}")),("PUZ-013",JObject.Parse("{\"edges\":[]}")),("PUZ-025",JObject.Parse("{\"order\":[]}"))};
            foreach(var pair in examples)
            {
                var item=Puzzle(pair.Item1);var v=new JObject { ["answer"]=pair.Item2,["solved"]=false,["content_version"]=LocalContentResume20.ContentVersion };
                Assert.AreEqual(LocalResumeState20.Ready,LocalContentResume20.Puzzle(item,v).State);
                v["content_version"]="old";Assert.AreEqual(LocalResumeState20.Incompatible,LocalContentResume20.Puzzle(item,v).State);
                v["content_version"]=LocalContentResume20.ContentVersion;v["answer"]=new JObject { ["wrong"]=true };
                Assert.AreEqual(LocalResumeState20.Invalid,LocalContentResume20.Puzzle(item,v).State);
            }
        }
        [Test] public void ObsoletePuzzleRecordAndLocalOnlyFileSetArePreserved()
        {
            string root=Root();var local=new R1LocalProfile(root,"A",new Protector());local.SavePuzzle("PUZ-001","{\"commands\":[\"R\"]}",false);
            var record=Record(local,"puzzles")!;record["PUZ-001"]!["content_version"]="older";PutSynthetic(root,"puzzles",record);
            string file=Path.Combine(root,"slot-A","puzzles"+R1PlatformSecurity.ProtectedExtension);byte[] before=File.ReadAllBytes(file);
            Assert.Throws<InvalidDataException>(()=>local.SavePuzzle("PUZ-001","{\"commands\":[]}",false));Assert.That(File.ReadAllBytes(file),Is.EqualTo(before));
            local.SaveReadingPreferences20(100,false);
            Assert.IsNull(Record(local,"binding"));Assert.IsNull(Record(local,"session"));Assert.IsNull(Record(local,"server-state"));Assert.IsFalse(Directory.Exists(local.QueueRoot));
            Assert.IsNull(new R1LocalProfile(root,"B",new Protector()).SavedPuzzleAnswer("PUZ-001"));
        }
    }
}
