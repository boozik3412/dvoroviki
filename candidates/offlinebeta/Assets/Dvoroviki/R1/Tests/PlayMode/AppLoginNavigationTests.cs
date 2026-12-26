#if UNITY_EDITOR
#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.InternalChannel01;
using Dvoroviki.R1.Presentation;
using Dvoroviki.R1.Wire;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Dvoroviki.R1.Tests
{
    // Real Run/Stop/current-context failure paths and uGUI Back. No actual HTTP, keys or personal stores.
    public sealed class AppLoginNavigationTests
    {
        private static FieldInfo Field(string name) => typeof(R1Panel).GetField(name,BindingFlags.Instance|BindingFlags.NonPublic)!;
        private static object? Call(R1Panel panel,string name,params object[] args) =>
            typeof(R1Panel).GetMethod(name,BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(panel,args);
        private static readonly DateTimeOffset Now=DateTimeOffset.Parse("2026-11-09T00:00:00Z");
        private sealed class Authority : IInternalChannelOperatorAuthority
        {
            public VerifiedOperatorSnapshot VerifyCurrent(string descriptor,string backend)
            {
                DateTimeOffset until=Now.AddMinutes(5);
                return new VerifiedOperatorSnapshot { CandidateSha256=new string('a',64),CandidateGrantSha256=new string('b',64),
                    TransportLeaseSha256=new string('c',64),BackendGrantSha256=new string('d',64),
                    CandidateExpiresUtc=until,TransportExpiresUtc=until,BackendExpiresUtc=until,
                    Evidence=new OperatorEvidence { AndroidCandidateGrantVerified=true,TransportLeaseVerified=true,BackendGrantVerified=true,
                        ChannelId=InternalChannelContractV1.ChannelId,ServerManifestSha256=InternalChannelContractV1.Manifest,ExpiresUtc=until } };
            }
        }
        private sealed class Protector : IPayloadProtector
        { public byte[] Protect(byte[] value)=>(byte[])value.Clone(); public byte[] Unprotect(byte[] value)=>(byte[])value.Clone(); }
        private sealed class NoSend : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token) =>
                throw new InvalidOperationException("Navigation fixture must not send HTTP.");
        }
        private sealed class Fixture : IDisposable
        {
            public readonly GameObject Root=new GameObject("AppLoginNavigationFixture");
            public readonly string Storage=Path.Combine(Application.temporaryCachePath,"app-login-fix01",Guid.NewGuid().ToString("N"));
            public readonly R1Panel Panel;
            public readonly WireCodec Codec=new WireCodec(Resources.Load<TextAsset>(WireContractPin.ResourceName).bytes);
            public readonly Protector Protection=new Protector();
            public R1LocalProfile Local=null!;
            public R1HttpApi Api=null!;
            public InternalChannelLease Lease=null!;
            public int Closed;
            public InternalChannelFlow Flow => (InternalChannelFlow)Field("channelFlow").GetValue(Panel)!;
            public Button Back => (Button)Field("back").GetValue(Panel)!;
            public Fixture()
            {
                Panel=Root.AddComponent<R1Panel>();Call(Panel,"BuildCanvas");
                Field("closed").SetValue(Panel,new Action(()=>Closed++));Field("codec").SetValue(Panel,Codec);
                Attach("A");Call(Panel,"ShowAccount");
            }
            public void Attach(string slot)
            {
                Local=new R1LocalProfile(Storage,slot,Protection);
                Lease=new InternalChannelLease(Resources.Load<TextAsset>("InternalChannel01/channel-v1").bytes,new string('a',64),new Authority(),true,true,()=>Now);
                Api=new R1HttpApi(new Uri(InternalChannelContractV1.Origin),true,Codec,new NoSend(),Lease);
                Field("slot").SetValue(Panel,slot);Field("local").SetValue(Panel,Local);Field("api").SetValue(Panel,Api);Field("internalChannel").SetValue(Panel,Lease);
                Flow.BeginConnection(slot);
            }
            public void Run(Func<Task> action) => Call(Panel,"Run",action);
            public void Stop(InternalChannelPhase reason) => Call(Panel,"StopInternalChannel",reason);
            public void Refuse(Exception error,long generation,R1LocalProfile local,R1HttpApi api,InternalChannelLease lease)
            {
                Type stage=typeof(R1Panel).GetNestedType("ConnectionStage",BindingFlags.NonPublic)!;
                Call(Panel,"RefuseCurrentConnection",error,Enum.Parse(stage,"Health"),generation,local,api,lease);
            }
            public Dictionary<string,byte[]> Snapshot() => Directory.GetFiles(Storage,"*",SearchOption.AllDirectories).ToDictionary(x=>x,File.ReadAllBytes);
            public void Dispose() => UnityEngine.Object.DestroyImmediate(Root); // Retain only these unique synthetic files.
        }

        [UnityTest] public IEnumerator StopRestoresBackAndPreservesPendingFilesForEveryLocalReason()
        {
            foreach(InternalChannelPhase reason in new[]{InternalChannelPhase.Local,InternalChannelPhase.Refused,InternalChannelPhase.Expired})
            {
                using var f=new Fixture();f.Local.SaveReading("story01","family01","presentation01",2,false);
                var queue=new ProtectedReceiptQueue(f.Local.QueueRoot,"11111111-1111-4111-8111-111111111111",f.Protection);
                queue.Enqueue("22222222-2222-4222-8222-222222222222",WireContractPin.Sha256,new byte[]{123,125},ReceiptSubmissionKind.Completion);
                Dictionary<string,byte[]> before=f.Snapshot();var oldLifetime=(CancellationTokenSource)Field("lifetime").GetValue(f.Panel)!;
                var pending=new TaskCompletionSource<bool>();f.Run(()=>pending.Task);Assert.IsTrue(f.Panel.Busy);Assert.IsFalse(f.Back.IsInteractable());
                long old=f.Flow.Generation;f.Stop(reason);
                Assert.IsFalse(f.Panel.Busy);Assert.IsTrue(f.Back.IsInteractable());Assert.IsFalse(f.Flow.IsCurrent(old));Assert.IsTrue(oldLifetime.IsCancellationRequested);
                Dictionary<string,byte[]> after=f.Snapshot();Assert.That(after.Keys,Is.EquivalentTo(before.Keys));
                foreach(var row in before)Assert.That(after[row.Key],Is.EqualTo(row.Value));
                Assert.AreEqual(1,queue.Pending().Count());
                f.Back.onClick.Invoke();Assert.AreEqual(1,f.Closed);Assert.IsFalse(f.Panel.IsOpen);
                pending.SetResult(true);yield return null;yield return null;
                Assert.AreEqual(1,f.Closed);Assert.IsFalse(f.Panel.IsOpen);
            }
        }

        [UnityTest] public IEnumerator OldFailureCannotUnlockReplacementOperation()
        {
            using var f=new Fixture();var old=new TaskCompletionSource<bool>();var next=new TaskCompletionSource<bool>();
            f.Run(()=>old.Task);f.Stop(InternalChannelPhase.Local);f.Attach("B");f.Run(()=>next.Task);
            Assert.IsTrue(f.Panel.Busy);Assert.IsFalse(f.Back.IsInteractable());
            old.SetException(new R1ApiException("network_unavailable",503));yield return null;yield return null;
            Assert.IsTrue(f.Panel.Busy);Assert.IsFalse(f.Back.IsInteractable());Assert.IsEmpty(f.Panel.LastErrorCode);
            next.SetResult(true);yield return null;yield return null;
            Assert.IsFalse(f.Panel.Busy);Assert.IsTrue(f.Back.IsInteractable());
        }

        [UnityTest] public IEnumerator OwnedConnectionFailureRestoresBackAndRetainsTypedCode()
        {
            using var f=new Fixture();long generation=f.Flow.Generation;var error=new R1ApiException("network_unavailable",503);
            LogAssert.Expect(LogType.Warning,"R1_ACTION_REFUSED stage=Health code=network_unavailable http_status=503");
            f.Run(()=>{f.Refuse(error,generation,f.Local,f.Api,f.Lease);return Task.FromException(error);});
            yield return null;yield return null;
            Assert.AreEqual(InternalChannelPhase.Refused,f.Flow.Phase);Assert.AreEqual("network_unavailable",f.Panel.LastErrorCode);
            Assert.IsFalse(f.Panel.Busy);Assert.IsTrue(f.Back.IsInteractable());Assert.IsNull(Field("internalChannel").GetValue(f.Panel));
            f.Back.onClick.Invoke();Assert.AreEqual(1,f.Closed);Assert.IsFalse(f.Panel.IsOpen);
        }

        [UnityTest] public IEnumerator StaleConnectionFailureCannotStopOrAnnotateReplacement()
        {
            using var f=new Fixture();long generation=f.Flow.Generation;var local=f.Local;var api=f.Api;var lease=f.Lease;
            f.Stop(InternalChannelPhase.Local);f.Attach("B");var pending=new TaskCompletionSource<bool>();f.Run(()=>pending.Task);
            f.Refuse(new ChannelFault("channel_expired"),generation,local,api,lease);
            Assert.AreSame(f.Local,Field("local").GetValue(f.Panel));Assert.AreSame(f.Lease,Field("internalChannel").GetValue(f.Panel));
            Assert.AreEqual(InternalChannelPhase.Connecting,f.Flow.Phase);Assert.IsTrue(f.Panel.Busy);Assert.IsFalse(f.Back.IsInteractable());Assert.IsEmpty(f.Panel.LastErrorCode);
            pending.SetResult(true);yield return null;yield return null;
        }

        [Test] public void DiagnosticProjectionRejectsUnknownCodesAndInvalidHttpStatus()
        {
            using var f=new Fixture();
            var cases=new (Exception Error,string Code,int Status)[] {
                (new R1ApiException("network_timeout",0),"network_timeout",0),
                (new R1ApiException("credential_invalid",401),"credential_invalid",401),
                (new R1ApiException("PRIVATE_RESPONSE_MARKER",777),"server_error",0),
                (new ChannelFault("operator_generation_changed"),"operator_generation_changed",0),
                (new ChannelFault("PRIVATE_TOKEN_MARKER"),"channel_inactive",0),
                (new Exception("PRIVATE_EXCEPTION_MESSAGE"),"connection_failed",0) };
            foreach(var item in cases)
            {
                var actual=((string Code,int HttpStatus))Call(f.Panel,"ConnectionFailure",item.Error)!;
                Assert.AreEqual(item.Code,actual.Code);Assert.AreEqual(item.Status,actual.HttpStatus);
                Assert.That(actual.Code,Does.Not.Contain("PRIVATE"));
            }
        }
    }
}
#endif
