#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.Presentation;
using Dvoroviki.R1.Wire;
using NUnit.Framework;
using UnityEngine;

namespace Dvoroviki.R1.Tests
{
    // Real panel/local-store methods, synthetic files only. NOT_RUN until a permitted Unity test window.
    public sealed class InternalChannelPanelLifecycleTests
    {
        private sealed class FixtureProtector : IPayloadProtector
        {
            public byte[] Protect(byte[] value)=>(byte[])value.Clone();
            public byte[] Unprotect(byte[] value)=>(byte[])value.Clone();
        }
        private static FieldInfo Field(string name)=>typeof(R1Panel).GetField(name,BindingFlags.Instance|BindingFlags.NonPublic)!;
        private static Dictionary<string,byte[]> Snapshot(string root)=>Directory.GetFiles(root,"*",SearchOption.AllDirectories)
            .ToDictionary(path=>path,path=>File.ReadAllBytes(path));

        [Test] public void StopCancelsOldLifetimePreservesFilesAndReturnsLocal()
        {
            string root=Path.Combine(TestContext.CurrentContext.WorkDirectory,"channel-consumer02-fixture-"+Guid.NewGuid().ToString("N"));
            var protector=new FixtureProtector();var local=new R1LocalProfile(root,"A",protector);
            local.SaveReading("story01","family01","presentation01",2,false);
            local.SavePuzzle("puzzle01","{}",false);
            var queue=new ProtectedReceiptQueue(local.QueueRoot,"11111111-1111-4111-8111-111111111111",protector);
            queue.Enqueue("22222222-2222-4222-8222-222222222222",WireContractPin.Sha256,new byte[]{123,125},ReceiptSubmissionKind.Completion);
            Dictionary<string,byte[]> before=Snapshot(root);
            var go=new GameObject("channel-consumer02-fixture");var panel=go.AddComponent<R1Panel>();
            try
            {
                Field("local").SetValue(panel,local);Field("busy").SetValue(panel,true);Field("PreferLocalContent").SetValue(panel,false);
                var lifetime=(CancellationTokenSource)Field("lifetime").GetValue(panel)!;
                var flow=(InternalChannelFlow)Field("channelFlow").GetValue(panel)!;long old=flow.BeginConnection("A");
                typeof(R1Panel).GetMethod("StopInternalChannel",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(panel,new object[]{InternalChannelPhase.Expired});
                Assert.That(lifetime.IsCancellationRequested,Is.True);Assert.That(flow.IsCurrent(old),Is.False);
                Assert.That(panel.Busy,Is.False);Assert.That(Field("PreferLocalContent").GetValue(panel),Is.EqualTo(true));
                Assert.That(Field("local").GetValue(panel),Is.SameAs(local));
                Dictionary<string,byte[]> after=Snapshot(root);Assert.That(after.Keys,Is.EquivalentTo(before.Keys));
                foreach(var row in before)Assert.That(after[row.Key],Is.EqualTo(row.Value));
                Assert.That(queue.Pending().Count(),Is.EqualTo(1));
                local.SaveReading("story01","family01","presentation01",3,true);
                Assert.That(local.StoryCompleted("story01"),Is.True);
                Assert.That(queue.Pending().Count(),Is.EqualTo(1));
            }
            finally { UnityEngine.Object.DestroyImmediate(go); } // Retain only owned fixture files as evidence.
        }
    }
}
