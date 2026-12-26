#if UNITY_EDITOR
#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.Content;
using Dvoroviki.R1.InternalChannel01;
using Dvoroviki.R1.Presentation;
using Dvoroviki.R1.Wire;
using Newtonsoft.Json;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Dvoroviki.R1.Tests
{
    // Actual controller, codec, transport and protected journal; synthetic stores and in-process handler only.
    public sealed class Offline37ContinuationTests
    {
        private const string Key="11111111-1111-4111-8111-111111111111";
        private static readonly Uri Endpoint=new Uri("http://127.0.0.1:18314");
        private static readonly DateTimeOffset SyntheticNow=DateTimeOffset.Parse("2026-11-24T00:00:00Z");
        private static FieldInfo Field(string name)=>typeof(R1Panel).GetField(name,BindingFlags.Instance|BindingFlags.NonPublic)!;
        private static object? Call(R1Panel panel,string name,params object[] args)=>typeof(R1Panel).GetMethod(name,BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(panel,args);
        private sealed class Protector : IPayloadProtector
        {
            public bool Fail;
            public byte[] Protect(byte[] bytes){if(Fail)throw new IOException("synthetic storage unavailable");return (byte[])bytes.Clone();}
            public byte[] Unprotect(byte[] bytes)=>(byte[])bytes.Clone();
        }
        private sealed class Authority : IInternalChannelOperatorAuthority
        {
            public string Failure="";
            public VerifiedOperatorSnapshot VerifyCurrent(string descriptor,string backend)
            {
                if(Failure.Length!=0)throw new ChannelFault(Failure);
                DateTimeOffset until=SyntheticNow.AddMinutes(5);
                return new VerifiedOperatorSnapshot { CandidateSha256=new string('a',64),CandidateGrantSha256=new string('b',64),
                    TransportLeaseSha256=new string('c',64),BackendGrantSha256=new string('d',64),
                    CandidateExpiresUtc=until,TransportExpiresUtc=until,BackendExpiresUtc=until,
                    Evidence=new OperatorEvidence { AndroidCandidateGrantVerified=true,TransportLeaseVerified=true,BackendGrantVerified=true,
                        ChannelId=InternalChannelContractV1.ChannelId,ServerManifestSha256=InternalChannelContractV1.Manifest,ExpiresUtc=until } };
            }
        }
        private sealed class Transport : HttpMessageHandler
        {
            public readonly TaskCompletionSource<HttpResponseMessage> Profile=new TaskCompletionSource<HttpResponseMessage>();
            public readonly TaskCompletionSource<HttpResponseMessage> Ticket=new TaskCompletionSource<HttpResponseMessage>();
            public readonly TaskCompletionSource<HttpResponseMessage> Completion=new TaskCompletionSource<HttpResponseMessage>();
            public bool DeferCompletion;
            public int Requests,Gets,Posts,Completions;
            public string Failure="channel_unavailable";
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
            {
                Requests++;
                switch(request.RequestUri!.AbsolutePath)
                {
                    case "/v1/profile":Gets++;return Profile.Task;
                    case "/v1/tickets":Posts++;return Ticket.Task;
                    case "/v1/completions":Completions++;return DeferCompletion?Completion.Task:Task.FromResult(Error(Failure));
                    case "/health/live":return Task.FromResult(Error(Failure));
                    default:throw new InvalidOperationException("Unexpected synthetic request");
                }
            }
        }
        private static HttpResponseMessage Reply(object body,HttpStatusCode code=HttpStatusCode.OK)=>new HttpResponseMessage(code) {
            Content=new StringContent(JsonConvert.SerializeObject(body),Encoding.UTF8,"application/json") };
        private static HttpResponseMessage Error(string code)=>Reply(new Dvoroviki.R1.Wire.Error {
            code=code,message_key="r1.error."+code,retryable=code=="channel_unavailable",request_id="37000000-0000-4000-8000-000000000001"
        },HttpStatusCode.ServiceUnavailable);
        private static ProfileState Profile()=>new ProfileState {
            profile_key=Key,revision=1,active_hero_id="55555555-5555-4555-8555-555555555555",
            heroes=new[]{new Hero{hero_id="55555555-5555-4555-8555-555555555555",archetype="impulse",level=1,stage=1}},
            equipped_item_ids=Array.Empty<string>(),inventory=Array.Empty<string>(),policy_gates=Array.Empty<string>(),pending_receipts=Array.Empty<Receipt>() };
        private sealed class Fixture : IDisposable
        {
            public readonly GameObject Root=new GameObject("Offline37Synthetic");
            public readonly string Storage=Path.Combine(Application.temporaryCachePath,"offline37",Guid.NewGuid().ToString("N"));
            public readonly R1Panel Panel;
            public readonly R1LocalProfile Local;
            public readonly Protector Protection=new Protector();
            public readonly Authority Authority=new Authority();
            public readonly Transport Handler=new Transport();
            public readonly WireCodec Codec=new WireCodec(Resources.Load<TextAsset>(WireContractPin.ResourceName).bytes);
            public R1HttpApi Api;
            public int Closed;
            public Fixture()
            {
                Panel=Root.AddComponent<R1Panel>();Panel.Configure(Storage,Storage,()=>Closed++);
                Local=new R1LocalProfile(Storage,"A",Protection);Local.Bind(Profile(),Endpoint);
                Field("local").SetValue(Panel,Local);
                Api=new R1HttpApi(Endpoint,true,Codec,Handler);Field("api").SetValue(Panel,Api);
            }
            public void Lease()
            {
                var lease=new InternalChannelLease(Resources.Load<TextAsset>("InternalChannel01/channel-v1").bytes,new string('a',64),Authority,true,true,()=>SyntheticNow);
                Field("internalChannel").SetValue(Panel,lease);
                ((InternalChannelFlow)Field("channelFlow").GetValue(Panel)!).BeginConnection("A");
            }
            public void Login()
            {
                Field("credentials").SetValue(Panel,R1Credentials.FromSession(new Session { access_token="offline37-synthetic",
                    token_type="Bearer",purpose="profile_login",profile_key=Key,fixture_only=true,age_policy_state="unknown",
                    expires_utc=DateTimeOffset.UtcNow.AddMinutes(5).ToString("o") },Endpoint));
                Field("PreferLocalContent").SetValue(Panel,false);
            }
            public Button Button(string name)=>Root.GetComponentsInChildren<Button>(false).Single(x=>x.name==name);
            public void Click(string name){Button b=Button(name);Assert.IsTrue(b.IsInteractable(),name);b.onClick.Invoke();}
            public Dictionary<string,byte[]> Snapshot()=>Directory.GetFiles(Storage,"*",SearchOption.AllDirectories).ToDictionary(x=>x,File.ReadAllBytes);
            public void SameFiles(Dictionary<string,byte[]> before)
            {var after=Snapshot();Assert.That(after.Keys,Is.EquivalentTo(before.Keys));foreach(var item in before)Assert.That(after[item.Key],Is.EqualTo(item.Value),item.Key);}
            public void Dispose(){Api.Dispose();UnityEngine.Object.DestroyImmediate(Root);}
        }
        private static IEnumerator Done(Task task)
        {
            for(int frames=0;!task.IsCompleted;frames++){Assert.Less(frames,300,"bounded synthetic response");yield return null;}
        }
        [TestCase("channel_expired")]
        [TestCase("channel_revoked")]
        [TestCase("channel_disabled")]
        [TestCase("channel_unavailable")]
        [TestCase("completion_unknown")]
        [TestCase("PRIVATE_UNTRUSTED_CODE")]
        public async Task ProducerErrorSurvivesActualCodecAndTransportWithoutAutomaticRetry(string code)
        {
            var codec=new WireCodec(Resources.Load<TextAsset>(WireContractPin.ResourceName).bytes);
            var handler=new Transport{Failure=code};using var api=new R1HttpApi(Endpoint,true,codec,handler);
            R1ApiException? failure=null;
            try{await api.GetAsync<MutationResult>("/health/live",null,CancellationToken.None);}
            catch(R1ApiException error){failure=error;}
            Assert.IsNotNull(failure);Assert.AreEqual(code=="PRIVATE_UNTRUSTED_CODE"?"server_error":code,failure!.Code);
            Assert.AreEqual(503,failure.HttpStatus);Assert.AreEqual(1,handler.Requests);Assert.AreEqual(0,handler.Posts+handler.Completions);
        }
        [UnityTest] public IEnumerator ExpiryKeepsReadingPositionBookmarkAndExitToHome()
        {
            using var f=new Fixture();var story=f.Panel.Catalogue.Stories[0];
            f.Local.SaveReading(story.Id,story.Family,story.Presentations[0].Id,1,false);
            f.Panel.Open("stories","A",1);f.Click("ContinueStory20");f.Lease();
            var before=f.Snapshot();f.Authority.Failure="channel_expired";
            Call(f.Panel,"TickInternalChannel");
            Assert.AreEqual("story-page",f.Panel.CurrentPage);Assert.AreEqual(1,Field("storyPage").GetValue(f.Panel));
            Assert.AreEqual("channel_expired",f.Panel.LastErrorCode);f.SameFiles(before);
            f.Click("StoryNext");Assert.AreEqual(2,Field("storyPage").GetValue(f.Panel));
            f.Click("Back");Assert.IsFalse(f.Panel.IsOpen);Assert.AreEqual(1,f.Closed);
            f.Panel.Open("stories","A",1);f.Click("ContinueStory20");Assert.AreEqual(2,Field("storyPage").GetValue(f.Panel));
            Assert.IsNull(f.Panel.ServerProfile);yield return null;
        }
        [UnityTest] public IEnumerator RevocationKeepsUnsavedDraftAndRebindsEditingCallbacks()
        {
            using var f=new Fixture();R1Puzzle puzzle=f.Panel.Catalogue.Puzzles.First(x=>x.Type=="route");
            f.Local.SavePuzzle(puzzle.Id,"{\"commands\":[\"R\"]}",false);
            f.Lease();f.Panel.Open("puzzles","A",1);f.Click("ContinuePuzzle20");
            f.Protection.Fail=true;f.Click("RouteD");Button stale=f.Button("RouteR");
            Assert.IsTrue((bool)Call(f.Panel,"PuzzleDraftUnsaved23")!);var before=f.Snapshot();
            f.Authority.Failure="operator_generation_changed";Call(f.Panel,"TickInternalChannel");
            Assert.AreEqual("puzzle",f.Panel.CurrentPage);Assert.AreEqual("operator_generation_changed",f.Panel.LastErrorCode);
            Assert.That((List<string>)Field("route").GetValue(f.Panel)!,Is.EqualTo(new[]{"R","D"}));
            Assert.IsTrue((bool)Call(f.Panel,"PuzzleDraftUnsaved23")!);f.SameFiles(before);
            stale.onClick.Invoke();Assert.AreEqual(2,((List<string>)Field("route").GetValue(f.Panel)!).Count);
            f.Protection.Fail=false;f.Click("RouteR");Assert.IsFalse((bool)Call(f.Panel,"PuzzleDraftUnsaved23")!);
            f.Click("Back");f.Panel.Open("puzzles","A",1);f.Click("ContinuePuzzle20");
            Assert.That((List<string>)Field("route").GetValue(f.Panel)!,Is.EqualTo(new[]{"R","D","R"}));yield return null;
        }
        [UnityTest] public IEnumerator NavigatingDuringProfileReplyCannotIssueTicketForReplacementView()
        {
            using var f=new Fixture();f.Panel.Open("stories","A",1);f.Login();
            Task pending=(Task)Call(f.Panel,"StartTicket","story",f.Panel.Catalogue.Stories[0].Id,"7_9")!;
            Assert.AreEqual(1,f.Handler.Gets);Call(f.Panel,"ShowPuzzles");
            f.Handler.Profile.SetResult(Reply(Profile()));yield return Done(pending);
            Assert.IsTrue(pending.IsCanceled);Assert.AreEqual(0,f.Handler.Posts);
            Assert.AreEqual("puzzles",f.Panel.CurrentPage);Assert.IsNull(Field("ticket").GetValue(f.Panel));
        }
        [UnityTest] public IEnumerator LateSuccessfulTicketIsDiscardedAfterSameProfileNavigation()
        {
            using var f=new Fixture();f.Panel.Open("stories","A",1);f.Login();
            string id=f.Panel.Catalogue.Stories[0].Id;
            Task pending=(Task)Call(f.Panel,"StartTicket","story",id,"7_9")!;
            f.Handler.Profile.SetResult(Reply(Profile()));
            for(int frames=0;f.Handler.Posts==0;frames++){Assert.Less(frames,300);yield return null;}
            Call(f.Panel,"ShowPuzzles");
            f.Handler.Ticket.SetResult(Reply(new Ticket{ticket_id="37000000-0000-4000-8000-000000000010",
                kind="story",content_id=id,content_version="r1-v001",rules_version="synthetic-offline37",
                issued_utc=SyntheticNow.ToString("o"),expires_utc=SyntheticNow.AddMinutes(5).ToString("o"),day_key="2026-11-24",revision=1}));
            yield return Done(pending);Assert.IsTrue(pending.IsCanceled);
            Assert.AreEqual("puzzles",f.Panel.CurrentPage);Assert.IsNull(Field("ticket").GetValue(f.Panel));
        }
        [UnityTest] public IEnumerator LateTicketErrorCannotAnnotateReplacementProfileOrUnlockItsOperation()
        {
            using var f=new Fixture();f.Panel.Open("stories","A",1);f.Login();
            var story=f.Panel.Catalogue.Stories[0];
            Task old=(Task)Call(f.Panel,"StartTicket","story",story.Id,"7_9")!;
            Call(f.Panel,"Run",new Func<Task>(()=>old));f.Handler.Profile.SetResult(Reply(Profile()));
            for(int frames=0;f.Handler.Posts==0;frames++){Assert.Less(frames,300);yield return null;}
            Call(f.Panel,"StopInternalChannel",InternalChannelPhase.Local);
            var b=new R1LocalProfile(f.Storage,"B",f.Protection);Field("local").SetValue(f.Panel,b);Field("slot").SetValue(f.Panel,"B");
            f.Panel.Open("puzzles","B",1);var next=new TaskCompletionSource<bool>();Call(f.Panel,"Run",new Func<Task>(()=>next.Task));
            var before=f.Snapshot();f.Handler.Ticket.SetResult(Error("channel_expired"));yield return Done(old);yield return null;
            Assert.IsTrue(old.IsCanceled);
            Assert.AreEqual("puzzles",f.Panel.CurrentPage);Assert.AreSame(b,Field("local").GetValue(f.Panel));
            Assert.IsTrue(f.Panel.Busy);Assert.IsEmpty(f.Panel.LastErrorCode);Assert.IsNull(Field("ticket").GetValue(f.Panel));f.SameFiles(before);
            next.SetResult(true);yield return null;yield return null;Assert.IsFalse(f.Panel.Busy);
        }
        [UnityTest] public IEnumerator LateCompletionCannotReplaceSameProfileViewOrRetireItsQueue()
        {
            using var f=new Fixture();R1Puzzle puzzle=f.Panel.Catalogue.Puzzles.First(x=>x.Type=="route");
            f.Local.SavePuzzle(puzzle.Id,"{\"commands\":[\"R\"]}",false);
            f.Panel.Open("puzzles","A",1);f.Click("ContinuePuzzle20");f.Login();f.Handler.DeferCompletion=true;
            Field("ticket").SetValue(f.Panel,new Ticket{ticket_id="37000000-0000-4000-8000-000000000010",kind="puzzle",content_id=puzzle.Id,revision=1});
            Task pending=(Task)Call(f.Panel,"SubmitContentOnce","puzzle",puzzle.Id,new RouteCommandsAnswer{commands=new[]{"R"}})!;
            Assert.AreEqual(1,f.Handler.Completions);Call(f.Panel,"ShowStories");var before=f.Snapshot();
            string notice=(string)typeof(R1Panel).GetProperty("feedback",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(f.Panel)!;
            f.Handler.Completion.SetResult(Error("completion_unknown"));yield return Done(pending);
            Assert.IsTrue(pending.IsCanceled);Assert.AreEqual("stories",f.Panel.CurrentPage);f.SameFiles(before);
            Assert.AreEqual(notice,typeof(R1Panel).GetProperty("feedback",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(f.Panel));
            Assert.AreEqual(1,new ProtectedReceiptQueue(f.Local.QueueRoot,Key).Pending().Count());
        }
        [UnityTest] public IEnumerator ProducerRefusalRetainsExactCompletionAndZeroAwardAcrossLocalReentry()
        {
            foreach(string code in new[]{"channel_expired","channel_revoked","channel_disabled","channel_unavailable"})
            {
                using var f=new Fixture();R1Puzzle puzzle=f.Panel.Catalogue.Puzzles.First(x=>x.Type=="route");
                f.Local.SavePuzzle(puzzle.Id,"{\"commands\":[\"R\"]}",false);
                f.Panel.Open("puzzles","A",1);f.Click("ContinuePuzzle20");f.Lease();f.Login();f.Handler.Failure=code;
                Field("ticket").SetValue(f.Panel,new Ticket{ticket_id="37000000-0000-4000-8000-000000000010",kind="puzzle",content_id=puzzle.Id,revision=1});
                Call(f.Panel,"Run",new Func<Task>(()=>(Task)Call(f.Panel,"SubmitContentOnce","puzzle",puzzle.Id,new RouteCommandsAnswer{commands=new[]{"R"}})!));
                for(int frames=0;f.Panel.Busy;frames++){Assert.Less(frames,300);yield return null;}
                Assert.AreEqual(1,f.Handler.Completions);Assert.AreEqual(code,f.Panel.LastErrorCode);Assert.AreEqual("puzzle",f.Panel.CurrentPage);
                var queue=new ProtectedReceiptQueue(f.Local.QueueRoot,Key);var original=queue.Pending().Single();
                var journal=new R1ContentCompletionJournal(f.Local,Key);var intent=journal.Pending("puzzle",puzzle.Id);
                Assert.IsNotNull(intent);Assert.AreEqual(intent!.EventId,original.EventId);Assert.IsNull(intent.Receipt);Assert.IsFalse(intent.Rejected);
                var before=f.Snapshot();f.Click("Back");f.Panel.Open("puzzles","A",1);f.Click("ContinuePuzzle20");
                f.SameFiles(before);Assert.AreEqual(1,f.Handler.Completions);Assert.IsNull(f.Panel.ServerProfile);
                Assert.That(queue.Pending().Single().Payload,Is.EqualTo(original.Payload));
                Assert.AreEqual(0,f.Local.CachedProfile!.sparks); // Existing synthetic snapshot remains unawarded.
            }
        }
    }
}
#endif
