#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using Dvoroviki.Activity.Client;
using NUnit.Framework;
using UnityEngine;

namespace Dvoroviki.Activity.Diagnostics.Tests.Editor
{
    public sealed class MeasuredActivityDiagnosticsTests
    {
        private const string Revision = "0123456789abcdef0123456789abcdef01234567";
        private const long NoonUtc = 1_780_660_800_000L;

        [Test]
        public void PermissionIsAsynchronousAndBaselineIsNotMeasured()
        {
            WithFixture((source, store, session) =>
            {
                source.Status = CounterAvailability.PermissionRequired;
                Assert.AreEqual(CounterAvailability.PermissionRequired, session.RefreshCapability());
                Assert.AreEqual(CounterAvailability.PermissionRequired, session.RequestPermission());
                Assert.AreEqual(1, source.Requests);
                Assert.AreEqual(CaptureCode.CapabilityUnavailable, session.Start().Code);
                Assert.AreEqual(0, store.Load().segments.Length);
                source.Status = CounterAvailability.Ready;
                Assert.AreEqual(CounterAvailability.Ready, session.RefreshCapability());
                Assert.AreEqual(CaptureCode.AwaitingBaseline, session.Start().Code);
                Assert.AreEqual(SegmentPhase.AwaitingBaseline.ToString(),
                    store.Load().segments[0].phase);
                Assert.AreEqual(0, store.Load().segments[0].measured_steps);
                source.Enqueue(S(100, 1, 2, NoonUtc));
                Assert.AreEqual(CaptureCode.BaselineStored, session.Read().Code);
                Assert.AreEqual(0, store.Load().segments[0].measured_steps);
            });
        }

        [Test]
        public void OneCarrierDuplicateActionsAndDuplicateSensorEventDoNotAddCounts()
        {
            WithFixture((source, store, session) =>
            {
                Assert.AreEqual(CaptureCode.AwaitingBaseline, session.Start().Code);
                Assert.IsFalse(session.SelectCarrier(SyntheticCarrier.B));
                Assert.AreEqual(CaptureCode.CarrierBusy, session.Start().Code);
                Assert.AreEqual(1, source.Starts);
                source.Enqueue(S(100, 1, 2, NoonUtc)); session.Read();
                source.Enqueue(S(105, 61, 62, NoonUtc + 60_000));
                Assert.AreEqual(CaptureCode.ReadingStored, session.Read().Code);
                source.Enqueue(S(105, 61, 63, NoonUtc + 61_000));
                Assert.AreEqual(CaptureCode.NoNewReading, session.Read().Code);
                Assert.AreEqual(2, store.Load().segments[0].checkpoints.Length);
                Assert.AreEqual(5, store.Load().segments[0].measured_steps);
                source.Enqueue(S(105, 61, 64, NoonUtc + 62_000));
                Assert.AreEqual(CaptureCode.Completed, session.Finish().Code);
                Assert.AreEqual(CaptureCode.NoActive, session.Finish().Code);
                Assert.IsTrue(session.SelectCarrier(SyntheticCarrier.B));
                Assert.AreEqual(CaptureCode.AwaitingBaseline, session.Start().Code);
                Assert.AreEqual("B", store.Load().active_carrier);
            });
        }

        [Test]
        public void ResumeAfterUnknownIntervalAndRestartRequireExplicitGap()
        {
            WithFixture((source, store, session) =>
            {
                session.Start();
                source.Enqueue(S(100, 1, 2, NoonUtc)); session.Read();
                source.Enqueue(S(108, 401, 402, NoonUtc + 400_000));
                CaptureResult gap = session.Read();
                Assert.AreEqual(SegmentGapReason.UnknownInterval, gap.GapReason);
                Assert.AreEqual(0, gap.Segment!.measured_steps);
                Assert.AreEqual(8, gap.Segment.unattributed_steps);
                session.Start();
                var reopened = new MeasuredActivityDiagnosticsSession(
                    new MeasuredActivityRecorder(new FixtureSource(), store));
                Assert.IsTrue(reopened.HasUnclosedPriorSegment);
                Assert.AreEqual(CaptureCode.CarrierBusy, reopened.Start().Code);
                Assert.AreEqual(SegmentGapReason.ProcessRestartUnproven,
                    reopened.CloseUnprovenAfterRestart().GapReason);
                Assert.AreEqual(0, store.Load().segments[1].measured_steps);
            });
        }

        [Test]
        public void ExportIsFreshPrivateRawAndJournalBytesAreUnchanged()
        {
            WithFixture((source, store, session) =>
            {
                session.Start();
                source.Enqueue(S(100, 1, 2, NoonUtc)); session.Read();
                source.Enqueue(S(104, 61, 62, NoonUtc + 60_000)); session.Read();
                source.Enqueue(S(104, 61, 63, NoonUtc + 61_000)); session.Finish();
                byte[] before = File.ReadAllBytes(store.JournalPath);
                string root = Path.Combine(store.Root, "exports");
                string version = "dv-t002-" + Revision + "-diagnostics-arm64";
                string first = MeasuredActivityDiagnosticsExport.Export(session.Journal, root,
                    version, NoonUtc + 62_000);
                string second = MeasuredActivityDiagnosticsExport.Export(session.Journal, root,
                    version, NoonUtc + 62_000);
                Assert.AreNotEqual(first, second);
                Assert.IsTrue(File.Exists(first)); Assert.IsTrue(File.Exists(second));
                var document = JsonUtility.FromJson<MeasuredActivityDiagnosticsExportDocument>(
                    File.ReadAllText(first));
                Assert.AreEqual(1, document.diagnostic_schema_version);
                Assert.AreEqual(Revision, document.app_commit);
                Assert.AreEqual("android.step_counter", document.journal.source);
                Assert.AreEqual("A", document.journal.segments[0].synthetic_carrier);
                Assert.AreEqual(104, document.journal.segments[0].checkpoints[1].counter);
                Assert.AreEqual(4, document.journal.segments[0].measured_steps);
                CollectionAssert.AreEqual(before, File.ReadAllBytes(store.JournalPath));
                string json = File.ReadAllText(first);
                foreach (string forbidden in new[] { "gps", "latitude", "advertising_id",
                    "account_id", "lease_id", "sparks", "reward" })
                    Assert.That(json, Does.Not.Contain(forbidden));
                Assert.Throws<InvalidOperationException>(() =>
                    MeasuredActivityDiagnosticsExport.Export(session.Journal, root,
                        "unverified", NoonUtc));
            });
        }

        private static CounterSample S(long count, long eventSeconds, long observedSeconds,
            long utcMs) => new CounterSample("android-boot-count:7", count,
                eventSeconds * 1_000_000_000L, observedSeconds * 1_000_000_000L, utcMs);

        private static void WithFixture(Action<FixtureSource, MeasuredActivityStore,
            MeasuredActivityDiagnosticsSession> check)
        {
            string parent = Path.GetFullPath(Path.Combine(Application.dataPath,
                "..", "..", "reports", "DV-T002-MEASURE002", "Fixtures"));
            string root = Path.GetFullPath(Path.Combine(parent, Guid.NewGuid().ToString("N")));
            if (!root.StartsWith(parent + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase)) throw new IOException("Fixture escaped own parent.");
            try
            {
                var source = new FixtureSource();
                var store = new MeasuredActivityStore(root);
                var session = new MeasuredActivityDiagnosticsSession(
                    new MeasuredActivityRecorder(source, store));
                check(source, store, session);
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

        private sealed class FixtureSource : IStepCounterSource
        {
            private readonly Queue<CounterRead> readings = new Queue<CounterRead>();
            public CounterAvailability Status = CounterAvailability.Ready;
            public int Requests;
            public int Starts;
            public void Enqueue(CounterSample sample) =>
                readings.Enqueue(new CounterRead(CounterAvailability.Ready, sample));
            public CounterAvailability Probe() => Status;
            public CounterAvailability RequestPermission() { Requests++; return Status; }
            public CounterAvailability Start() { Starts++; return Status; }
            public CounterRead Read() => readings.Count == 0 ?
                new CounterRead(CounterAvailability.AwaitingEvent) : readings.Dequeue();
            public void Stop() { }
        }
    }
}
