#nullable enable
using System;
using System.Collections;
using System.IO;
using Dvoroviki.Activity.Client;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Dvoroviki.Activity.Diagnostics.Tests.PlayMode
{
    public sealed class MeasuredActivityDiagnosticsPlayModeTests
    {
        [UnityTest]
        public IEnumerator PermissionReturnAndBaselineRemainDistinctAcrossFrames()
        {
            string parent = Path.GetFullPath(Path.Combine(Application.dataPath,
                "..", "..", "reports", "DV-T002-MEASURE002", "Fixtures"));
            string root = Path.GetFullPath(Path.Combine(parent, Guid.NewGuid().ToString("N")));
            Assert.That(root.StartsWith(parent + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase));
            try
            {
                var source = new FrameSource();
                var store = new MeasuredActivityStore(root);
                var session = new MeasuredActivityDiagnosticsSession(
                    new MeasuredActivityRecorder(source, store));
                Assert.AreEqual(CounterAvailability.PermissionRequired, session.RequestPermission());
                yield return null;
                Assert.AreEqual(CaptureCode.CapabilityUnavailable, session.Start().Code);
                source.Allowed = true;
                yield return null;
                Assert.AreEqual(CounterAvailability.Ready, session.RefreshCapability());
                Assert.AreEqual(CaptureCode.AwaitingBaseline, session.Start().Code);
                Assert.AreEqual(0, store.Load().segments[0].measured_steps);
                source.HasSample = true;
                yield return null;
                Assert.AreEqual(CaptureCode.BaselineStored, session.Read().Code);
                Assert.AreEqual(SegmentPhase.Measuring.ToString(), store.Load().segments[0].phase);
                Assert.AreEqual(0, store.Load().segments[0].measured_steps);
            }
            finally
            {
                if (Directory.Exists(root))
                {
                    DirectoryInfo? cursor = new DirectoryInfo(root);
                    while (cursor != null && cursor.FullName != parent)
                    {
                        if (cursor.Exists && (cursor.Attributes & FileAttributes.ReparsePoint) != 0)
                            throw new IOException("Fixture cleanup through reparse point is forbidden.");
                        cursor = cursor.Parent;
                    }
                    if (cursor == null) throw new IOException("Own fixture parent not found.");
                    Directory.Delete(root, true);
                }
            }
        }

        private sealed class FrameSource : IStepCounterSource
        {
            public bool Allowed;
            public bool HasSample;
            public CounterAvailability Probe() => Allowed ? CounterAvailability.Ready :
                CounterAvailability.PermissionRequired;
            public CounterAvailability RequestPermission() => Probe();
            public CounterAvailability Start() => Probe();
            public CounterRead Read() => HasSample ? new CounterRead(CounterAvailability.Ready,
                new CounterSample("android-boot-count:7", 100, 1_000_000_000L,
                    2_000_000_000L, 1_780_660_800_000L)) :
                new CounterRead(CounterAvailability.AwaitingEvent);
            public void Stop() { }
        }
    }
}
