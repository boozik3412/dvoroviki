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

        [Test]
        public void TimingProvenanceCachedFinishReopensAndExportsStrictGoldenV1V2()
        {
            WithTiming((source, store, timing, recorder) =>
            {
                recorder.Start(SyntheticCarrier.A);
                source.Enqueue(Timed(0, 10, 100, 1, 99)); recorder.Read();
                source.Enqueue(Timed(0, 10, 102, 1, 99)); recorder.Read();
                source.Enqueue(Timed(0, 10, 160, 1, 99)); recorder.Finish();
                Assert.IsFalse(recorder.DiagnosticObserverFailed);
                LocalActivityJournal journal = store.Load();
                byte[] business = File.ReadAllBytes(store.JournalPath);
                var reopened = new MeasuredActivityTimingProvenance(new MeasuredActivityStore(store.Root));
                DiagnosticTimingSnapshot snapshot = reopened.Snapshot(journal);
                Assert.AreEqual("COMPLETE", snapshot.status, snapshot.reason);
                var segment = snapshot.sidecar[0].segments[0];
                Assert.AreEqual(1, segment.checkpoints.Length);
                Assert.AreEqual(1, journal.segments[0].checkpoints.Length);
                Assert.AreEqual(0, journal.segments[0].measured_steps);
                Assert.AreEqual(98_000_000_000L, segment.registration[0].registration_begin_elapsed_ns);
                Assert.AreEqual(98_500_000_000L, segment.registration[0].registration_confirmed_elapsed_ns);
                Assert.AreEqual(99_000_000_000L, segment.final_observation[0].timing[0].callback_receipt_elapsed_ns[0]);
                Assert.AreEqual(10_000_000_000L, segment.final_observation[0].sample[0].event_elapsed_nanos);
                Assert.AreEqual(160_000_000_000L, segment.final_observation[0].sample[0].observed_elapsed_nanos);
                Assert.AreEqual("OBSERVED_FINISH_READ", segment.final_status);
                Assert.AreEqual(NoonUtc + 60_000, journal.segments[0].end_utc_ms);
                string version = "dv-t002-" + Revision + "-diagnostics-arm64";
                string root = Path.Combine(store.Root, "golden");
                string v1 = MeasuredActivityDiagnosticsExport.Export(journal, root, version, NoonUtc + 61_000);
                string v2 = MeasuredActivityDiagnosticsExport.ExportV2(journal, snapshot, root, version, NoonUtc + 61_000);
                string oldJson = File.ReadAllText(v1), json = File.ReadAllText(v2);
                Assert.AreEqual(1, MeasuredActivityDiagnosticsExport.ReadV1(oldJson).diagnostic_schema_version);
                Assert.AreEqual("COMPLETE", MeasuredActivityDiagnosticsExport.ReadV2(json).timing_provenance.status);
                Assert.Throws<InvalidDataException>(() => MeasuredActivityDiagnosticsExport.ReadV1(json));
                Assert.Throws<InvalidDataException>(() => MeasuredActivityDiagnosticsExport.ReadV2(oldJson));
                foreach (string bad in new[] {
                    json.Replace("\"diagnostic_schema_version\": 2", "\"diagnostic_schema_version\": 9"),
                    json.Replace("\"diagnostic_schema_version\": 2", "\"diagnostic_schema_version\": 2,\"unknown\":0"),
                    json.Replace("\"diagnostic_schema_version\": 2", "\"diagnostic_schema_version\": 2,\"diagnostic_schema_version\":2") })
                    Assert.Throws<InvalidDataException>(() => MeasuredActivityDiagnosticsExport.ReadV2(bad));
                Assert.Throws<InvalidDataException>(() => MeasuredActivityDiagnosticsExport.ReadV1(oldJson.Replace(
                    "\"diagnostic_schema_version\": 1", "\"diagnostic_schema_version\": 1,\"unexpected\":0")));
                CollectionAssert.AreEqual(business, File.ReadAllBytes(store.JournalPath));
                Debug.Log("TIMING_PROVENANCE_GOLDEN " + root);
            });
        }

        [Test]
        public void TimingProvenanceCoalescesCallbacksAndCachedPollsWithoutInventingCheckpoints()
        {
            WithTiming((source, store, timing, recorder) =>
            {
                recorder.Start(SyntheticCarrier.A);
                source.Enqueue(Timed(0, 10, 100, 1, 99)); recorder.Read();
                source.Enqueue(Timed(3, 110, 112, 3, 111)); recorder.Read();
                for (int i = 113; i <= 140; i++)
                { source.Enqueue(Timed(3, 110, i, 3, 111)); recorder.Read(); }
                source.Enqueue(Timed(3, 110, 160, 3, 111)); recorder.Finish();
                var snapshot = timing.Snapshot(store.Load());
                Assert.AreEqual("COMPLETE", snapshot.status, snapshot.reason);
                var segment = snapshot.sidecar[0].segments[0];
                Assert.AreEqual(1, segment.unobserved_callbacks);
                Assert.AreEqual(3, segment.highest_callback_sequence);
                Assert.AreEqual(2, segment.checkpoints.Length);
                Assert.AreEqual(3, store.Load().segments[0].measured_steps);
                Assert.Less(new FileInfo(timing.PathName).Length, 16_384);
            });
        }

        [TestCase("invalid_clock", 200L)]
        [TestCase("invalid_clock", -1L)]
        [TestCase("wrong_sensor", 10L)]
        [TestCase("invalid_values", 10L)]
        [TestCase("invalid_counter", 10L)]
        public void TimingProvenanceRejectedCallbacksKeepBoundedReasonWithoutSuccessfulFinish(string reason, long eventSeconds)
        {
            WithTiming((source, store, timing, recorder) =>
            {
                recorder.Start(SyntheticCarrier.A);
                source.Enqueue(Timed(0, 10, 100, 1, 99)); recorder.Read();
                var rejected = new CounterTimingProvenance("0123456789abcdef0123456789abcdef", 98_000_000_000L,
                    98_500_000_000L, 2, 101_000_000_000L, eventSeconds * 1_000_000_000L,
                    false, reason, 19, "Fixture sensor", "Fixture vendor", 1, 1);
                source.Enqueue(new CounterRead(CounterAvailability.InvalidReading, timing: rejected));
                Assert.AreEqual(CaptureCode.Gap, recorder.Finish().Code);
                var segment = timing.Snapshot(store.Load()).sidecar[0].segments[0];
                Assert.AreEqual(reason, segment.last_observation[0].timing[0].rejection);
                Assert.AreEqual(eventSeconds * 1_000_000_000L, segment.last_observation[0].timing[0].reported_event_elapsed_ns[0]);
                Assert.AreEqual(0, segment.last_observation[0].sample.Length);
                Assert.AreEqual("GAP", segment.final_status);
                Assert.AreEqual(0, segment.final_observation.Length);
                Assert.AreEqual(0, store.Load().segments[0].measured_steps);
            });
        }

        [TestCase("repeat")]
        [TestCase("missing_baseline")]
        [TestCase("restart")]
        [TestCase("utc_gap")]
        public void TimingProvenanceUnprovenFinishNeverInventsFinalClock(string scenario)
        {
            WithTiming((source, store, timing, recorder) =>
            {
                recorder.Start(SyntheticCarrier.A);
                if (scenario != "missing_baseline")
                { source.Enqueue(Timed(0, 10, 100, 1, 99)); recorder.Read(); }
                if (scenario == "restart") recorder = new MeasuredActivityRecorder(source, store, timing.Observe);
                if (scenario == "repeat") source.Enqueue(Timed(0, 10, 100, 1, 99));
                if (scenario == "utc_gap") source.Enqueue(new CounterSample("android-boot-count:7", 0, 10_000_000_000L,
                    102_000_000_000L, NoonUtc + 500_000, Timed(0, 10, 102, 1, 99).Timing));
                Assert.AreEqual(CaptureCode.Gap, recorder.Finish().Code);
                var segment = timing.Snapshot(store.Load()).sidecar[0].segments[0];
                Assert.AreEqual(scenario == "restart" ? "UNPROVEN_RESTART" : "GAP", segment.final_status);
                Assert.AreEqual(0, segment.final_observation.Length);
            });
        }

        [TestCase("torn")]
        [TestCase("revision")]
        [TestCase("hash")]
        [TestCase("segment")]
        [TestCase("unknown")]
        [TestCase("oversize")]
        public void TimingProvenanceInvalidOrStaleSidecarRemainsPartialAndPreservesJournal(string problem)
        {
            WithTiming((source, store, timing, recorder) =>
            {
                recorder.Start(SyntheticCarrier.A);
                source.Enqueue(Timed(0, 10, 100, 1, 99)); recorder.Read();
                byte[] before = File.ReadAllBytes(store.JournalPath);
                var document = timing.Snapshot(store.Load()).sidecar[0];
                if (problem == "revision") document.journal_revision++;
                if (problem == "hash") document.journal_sha256 = new string('a', 64);
                if (problem == "segment") document.segments[0].segment_id = new string('b', 32);
                string json = JsonUtility.ToJson(document);
                if (problem == "torn") json = json.Substring(0, json.Length / 2);
                if (problem == "unknown") json = json.Insert(1, "\"unknown\":0,");
                if (problem == "oversize") json = new string(' ', MeasuredActivityTimingProvenance.MaxBytes + 1);
                File.WriteAllText(timing.PathName, json);
                DiagnosticTimingSnapshot snapshot = new MeasuredActivityTimingProvenance(store).Snapshot(store.Load());
                Assert.AreEqual("PARTIAL", snapshot.status);
                Assert.AreNotEqual("MATCHED", snapshot.reason);
                string exported = MeasuredActivityDiagnosticsExport.ExportV2(store.Load(), snapshot,
                    Path.Combine(store.Root, "partial"), "dv-t002-" + Revision + "-diagnostics-arm64", NoonUtc);
                Assert.AreEqual("PARTIAL", MeasuredActivityDiagnosticsExport.ReadV2(File.ReadAllText(exported)).timing_provenance.status);
                CollectionAssert.AreEqual(before, File.ReadAllBytes(store.JournalPath));
                Assert.AreEqual(json, File.ReadAllText(timing.PathName));
            });
        }

        [Test]
        public void TimingProvenanceWriteFailureCannotChangeSuccessfulCaptureAndMissingIsExplicit()
        {
            WithTiming((source, store, timing, recorder) =>
            {
                Assert.AreEqual("MISSING", timing.Snapshot(store.Load()).status);
                Directory.CreateDirectory(timing.PathName); // Own fixture occupying only the sidecar destination.
                recorder.Start(SyntheticCarrier.A);
                source.Enqueue(Timed(0, 10, 100, 1, 99)); recorder.Read();
                source.Enqueue(Timed(0, 10, 160, 1, 99));
                Assert.AreEqual(CaptureCode.Completed, recorder.Finish().Code);
                Assert.IsTrue(recorder.DiagnosticObserverFailed);
                Assert.AreEqual(0, store.Load().segments[0].measured_steps);
                Assert.AreEqual("PARTIAL", timing.Snapshot(store.Load(), recorder.DiagnosticObserverFailed).status);
            });
        }

        [Test]
        public void TimingProvenanceLegacySampleHasNoInventedNativeTimes()
        {
            WithTiming((source, store, timing, recorder) =>
            {
                recorder.Start(SyntheticCarrier.A);
                source.Enqueue(S(0, 10, 100, NoonUtc)); recorder.Read();
                source.Enqueue(S(0, 10, 160, NoonUtc + 60_000)); recorder.Finish();
                var snapshot = timing.Snapshot(store.Load());
                Assert.AreEqual("PARTIAL", snapshot.status);
                Assert.AreEqual("NOT_OBSERVED", snapshot.reason);
                Assert.AreEqual("NOT_OBSERVED", snapshot.sidecar[0].segments[0].final_observation[0].native_status);
                Assert.AreEqual(0, snapshot.sidecar[0].segments[0].final_observation[0].timing.Length);
            });
        }

        [TestCase(98_400_000_000L)]
        [TestCase(98_500_000_000L)]
        [TestCase(99_000_000_000L)]
        public void TPQA01ActualReaderAndSidecarEnforceReceiptOrderWithoutRewritingRaw(long receipt)
        {
            WithTiming((source, store, timing, recorder) =>
            {
                recorder.Start(SyntheticCarrier.A);
                source.Enqueue(Timed(0, 10, 100, 1, 99)); recorder.Read();
                source.Enqueue(Timed(0, 10, 102, 1, 99)); recorder.Read();
                source.Enqueue(Timed(0, 10, 160, 1, 99)); recorder.Finish();
                byte[] journalBytes = File.ReadAllBytes(store.JournalPath);
                DiagnosticTimingSnapshot snapshot = timing.Snapshot(store.Load());
                Assert.AreEqual("COMPLETE", snapshot.status, snapshot.reason);
                foreach (DiagnosticNativeTiming value in CorrectionTimings(snapshot.sidecar[0].segments[0]))
                    value.callback_receipt_elapsed_ns[0] = receipt;
                var envelope = new MeasuredActivityDiagnosticsExportV2
                {
                    app_version = "dv-t002-" + Revision + "-diagnostics-arm64", app_commit = Revision,
                    exported_utc_ms = NoonUtc + 61_000, journal = store.Load(), timing_provenance = snapshot
                };
                string raw = JsonUtility.ToJson(envelope);
                string sidecar = JsonUtility.ToJson(snapshot.sidecar[0]);
                File.WriteAllText(Path.Combine(store.Root, "receipt-boundary.diagnostic-v2.json"), raw);
                File.WriteAllText(timing.PathName, sidecar); // Deliberately authored corrupt/good fixture only.
                if (receipt < 98_500_000_000L)
                {
                    Assert.Throws<ArgumentException>(() => MeasuredActivityDiagnosticsExport.ReadV2(raw));
                    DiagnosticTimingSnapshot rejected = new MeasuredActivityTimingProvenance(store).Snapshot(store.Load());
                    Assert.AreEqual("PARTIAL", rejected.status);
                    Assert.AreEqual("INVALID_SIDECAR", rejected.reason);
                }
                else
                {
                    var read = MeasuredActivityDiagnosticsExport.ReadV2(raw);
                    Assert.AreEqual("COMPLETE", new MeasuredActivityTimingProvenance(store).Snapshot(store.Load()).status);
                    var final = read.timing_provenance.sidecar[0].segments[0].final_observation[0];
                    Assert.AreEqual(receipt, final.timing[0].callback_receipt_elapsed_ns[0]);
                    Assert.AreEqual(10_000_000_000L, final.sample[0].event_elapsed_nanos);
                    Assert.AreEqual(160_000_000_000L, final.sample[0].observed_elapsed_nanos);
                    Assert.AreEqual(1, read.journal.segments[0].checkpoints.Length);
                    Assert.AreEqual(0, read.journal.segments[0].measured_steps);
                }
                Assert.AreEqual(sidecar, File.ReadAllText(timing.PathName));
                CollectionAssert.AreEqual(journalBytes, File.ReadAllBytes(store.JournalPath));
            }, correction: true);
        }

        [TestCase("Датчик шагов")]
        [TestCase("Sensor \"quoted\" \\ / path")]
        [TestCase("e\u0301 / \U0001F43E")]
        public void TPQA01ActualUnityCanonicalSensorStringsRetainRoundTripAndRejectAlternateKeys(string sensorName)
        {
            WithTiming((source, store, timing, recorder) =>
            {
                recorder.Start(SyntheticCarrier.A);
                source.Enqueue(Timed(0, 10, 100, 1, 99)); recorder.Read();
                source.Enqueue(Timed(0, 10, 160, 1, 99)); recorder.Finish();
                var snapshot = timing.Snapshot(store.Load());
                foreach (DiagnosticNativeTiming value in CorrectionTimings(snapshot.sidecar[0].segments[0]))
                    value.sensor_name = sensorName;
                string path = MeasuredActivityDiagnosticsExport.ExportV2(store.Load(), snapshot,
                    Path.Combine(store.Root, "canonical"), "dv-t002-" + Revision + "-diagnostics-arm64", NoonUtc + 61_000);
                string raw = File.ReadAllText(path);
                var parsed = MeasuredActivityDiagnosticsExport.ReadV2(raw);
                Assert.AreEqual(sensorName, parsed.timing_provenance.sidecar[0].segments[0].registration[0].sensor_name);
                string alternate = raw.Replace("\"sensor_name\"", "\"\\u0073ensor_name\"");
                Assert.AreNotEqual(raw, alternate);
                Assert.Throws<InvalidDataException>(() => MeasuredActivityDiagnosticsExport.ReadV2(alternate));
                File.WriteAllText(Path.Combine(store.Root, "noncanonical-key.json"), alternate);
            }, correction: true);
        }

        private static IEnumerable<DiagnosticNativeTiming> CorrectionTimings(DiagnosticSegmentTiming segment)
        {
            foreach (var value in segment.registration) yield return value;
            foreach (var point in segment.checkpoints)
                foreach (var value in point.observation.timing) yield return value;
            foreach (var group in new[] { segment.last_observation, segment.last_successful_read, segment.final_observation })
                foreach (var observation in group)
                    foreach (var value in observation.timing) yield return value;
        }

        private static CounterSample Timed(long count, long eventSeconds, long readSeconds, long sequence, long receiptSeconds) =>
            new CounterSample("android-boot-count:7", count, eventSeconds * 1_000_000_000L, readSeconds * 1_000_000_000L,
                NoonUtc + (readSeconds - 100) * 1000, new CounterTimingProvenance("0123456789abcdef0123456789abcdef",
                    98_000_000_000L, 98_500_000_000L, sequence, receiptSeconds * 1_000_000_000L,
                    eventSeconds * 1_000_000_000L, true, "None", 19, "Fixture sensor", "Fixture vendor", 1, 1));

        private static void WithTiming(Action<FixtureSource, MeasuredActivityStore, MeasuredActivityTimingProvenance,
            MeasuredActivityRecorder> check, bool correction = false)
        {
            string root = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "reports",
                "DV-ANDROID001-TIMING-PROVENANCE001", correction ? "correction01/Fixtures" : "Fixtures",
                Guid.NewGuid().ToString("N")));
            var source = new FixtureSource();
            var store = new MeasuredActivityStore(root);
            var timing = new MeasuredActivityTimingProvenance(store);
            var recorder = new MeasuredActivityRecorder(source, store, timing.Observe);
            check(source, store, timing, recorder); // Retained exact fixtures, including failed writes and golden exports.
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
            public void Enqueue(CounterRead read) => readings.Enqueue(read);
            public CounterAvailability Probe() => Status;
            public CounterAvailability RequestPermission() { Requests++; return Status; }
            public CounterAvailability Start() { Starts++; return Status; }
            public CounterRead Read() => readings.Count == 0 ?
                new CounterRead(CounterAvailability.AwaitingEvent) : readings.Dequeue();
            public void Stop() { }
        }
    }
}
