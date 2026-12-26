#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Dvoroviki.Activity.Client;
using NUnit.Framework;
using UnityEngine;

namespace Dvoroviki.Activity.Client.Tests.Editor
{
    public sealed class MeasuredActivityRecorderTests
    {
        private static readonly long NoonUtc =
            new DateTimeOffset(2026, 10, 6, 12, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();

        [Test]
        public void ManSemF01PreBaselinePositiveEventIsUnattributed()
        {
            Guid nonce = Guid.NewGuid(); string root = OwnedRoot(nonce);
            try
            {
                var source = new FixtureCounterSource();
                var store = new MeasuredActivityStore(root);
                var recorder = new MeasuredActivityRecorder(source, store);
                recorder.Start(SyntheticCarrier.A);
                source.Enqueue(S("android-boot-count:7", 0, 10, 100, NoonUtc));
                Assert.AreEqual(CaptureCode.BaselineStored, recorder.Read().Code);
                source.Enqueue(S("android-boot-count:7", 3, 95, 102, NoonUtc + 2000));
                CaptureResult observed = recorder.Read();
                Debug.Log("MAN_SEM_F01_ACTUAL_RECORDER assembly=" + typeof(MeasuredActivityRecorder).Assembly.FullName +
                    " code=" + observed.Code + " measured=" + observed.Segment!.measured_steps +
                    " unattributed=" + observed.Segment.unattributed_steps + " gap=" + observed.GapReason);
                string? evidence = Environment.GetEnvironmentVariable("DV_MAN_SEM_F01_EVIDENCE_ROOT");
                if (!string.IsNullOrEmpty(evidence))
                {
                    string repository = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
                    string? phase = Environment.GetEnvironmentVariable("DV_MAN_SEM_F01_PHASE");
                    if (phase != "baseline" && phase != "corrected" && phase != "corrective01")
                        throw new IOException("Exact F01 evidence phase required.");
                    string expected = Path.Combine(repository, "reports", "DV-ANDROID001-MANUAL01-F01", phase, "evidence");
                    if (!string.Equals(Path.GetFullPath(evidence), expected, StringComparison.OrdinalIgnoreCase))
                        throw new IOException("F01 evidence escaped owned reports.");
                    Directory.CreateDirectory(expected);
                    File.Copy(store.JournalPath, Path.Combine(expected, "counterexample-journal.json"), false);
                }
                Assert.AreEqual(0, observed.Segment.measured_steps, "A known pre-baseline event cannot be measured.");
                Assert.AreEqual(CaptureCode.Gap, observed.Code);
                Assert.AreEqual(SegmentGapReason.UnknownInterval, observed.GapReason);
                Assert.AreEqual(3, observed.Segment.unattributed_steps);
                Assert.AreEqual(1, observed.Segment.checkpoints.Length);
                Assert.AreEqual(1, source.Stops);
                Assert.AreEqual(string.Empty, store.Load().active_segment_id);
            }
            finally { CleanupOwned(root, nonce); }
        }

        [TestCase(-1L)]
        [TestCase(0L)]
        [TestCase(1L)]
        public void ManSemF01PositiveEventBoundaryUsesOriginalObservation(long offsetNanos)
        {
            Guid nonce = Guid.NewGuid(); string root = OwnedRoot(nonce);
            try
            {
                var source = new FixtureCounterSource();
                var store = new MeasuredActivityStore(root);
                var recorder = new MeasuredActivityRecorder(source, store);
                recorder.Start(SyntheticCarrier.A);
                source.Enqueue(S("android-boot-count:7", 0, 10, 100, NoonUtc));
                recorder.Read();
                source.Enqueue(new CounterSample("android-boot-count:7", 3,
                    100_000_000_000L + offsetNanos, 102_000_000_000L, NoonUtc + 2000));
                CaptureResult read = recorder.Read();
                bool before = offsetNanos < 0;
                Assert.AreEqual(before ? CaptureCode.Gap : CaptureCode.ReadingStored, read.Code);
                Assert.AreEqual(before ? SegmentGapReason.UnknownInterval : SegmentGapReason.None, read.GapReason);
                Assert.AreEqual(before ? 0 : 3, read.Segment!.measured_steps);
                Assert.AreEqual(before ? 3 : 0, read.Segment.unattributed_steps);
                Assert.AreEqual(before ? 1 : 2, read.Segment.checkpoints.Length);
                Assert.AreEqual(100_000_000_000L, read.Segment.checkpoints[0].observed_elapsed_nanos);
                Assert.AreEqual(read.Segment.measured_steps, new MeasuredActivityStore(root).Load().segments[0].measured_steps);
            }
            finally { CleanupOwned(root, nonce); }
        }

        [Test]
        public void ManSemF01CachedOldEventsDoNotMoveBaselineOrBlockLaterPostStartDelta()
        {
            Guid nonce = Guid.NewGuid(); string root = OwnedRoot(nonce);
            try
            {
                var source = new FixtureCounterSource();
                var store = new MeasuredActivityStore(root);
                var recorder = new MeasuredActivityRecorder(source, store);
                recorder.Start(SyntheticCarrier.A);
                source.Enqueue(S("android-boot-count:7", 0, 10, 100, NoonUtc));
                recorder.Read();
                source.Enqueue(S("android-boot-count:7", 0, 10, 120, NoonUtc + 20_000));
                Assert.AreEqual(CaptureCode.NoNewReading, recorder.Read().Code);
                // Event is older than the latest poll and more than10s old, but after Start.
                source.Enqueue(S("android-boot-count:7", 3, 110, 122, NoonUtc + 22_000));
                CaptureResult positive = recorder.Read();
                Assert.AreEqual(CaptureCode.ReadingStored, positive.Code);
                Assert.AreEqual(3, positive.Segment!.measured_steps);
                Assert.AreEqual(0, positive.Segment.unattributed_steps);
                source.Enqueue(S("android-boot-count:7", 3, 110, 160, NoonUtc + 60_000));
                CaptureResult finished = recorder.Finish();
                Assert.AreEqual(CaptureCode.Completed, finished.Code);
                Assert.AreEqual(3, finished.Segment!.measured_steps);
                Assert.AreEqual(2, finished.Segment.checkpoints.Length);
                Assert.AreEqual(100_000_000_000L, finished.Segment.checkpoints[0].observed_elapsed_nanos);
                Assert.AreEqual(NoonUtc + 60_000, finished.Segment.end_utc_ms);
                Assert.AreEqual(1, source.Stops);
                var reopened = new MeasuredActivityRecorder(new FixtureCounterSource(), new MeasuredActivityStore(root));
                Assert.IsFalse(reopened.HasUnclosedPriorSegment);
                Assert.AreEqual(CaptureCode.NoActive, reopened.Read().Code);
            }
            finally { CleanupOwned(root, nonce); }
        }

        [Test]
        public void ManSemF01FinishFailsClosedAndGapSurvivesJournalReopen()
        {
            Guid nonce = Guid.NewGuid(); string root = OwnedRoot(nonce);
            try
            {
                var source = new FixtureCounterSource();
                var store = new MeasuredActivityStore(root);
                var recorder = new MeasuredActivityRecorder(source, store);
                recorder.Start(SyntheticCarrier.A);
                source.Enqueue(S("android-boot-count:7", 0, 10, 100, NoonUtc));
                recorder.Read();
                source.Enqueue(S("android-boot-count:7", 3, 95, 102, NoonUtc + 2000));
                CaptureResult finished = recorder.Finish();
                Assert.AreEqual(CaptureCode.Gap, finished.Code);
                Assert.AreEqual(SegmentGapReason.UnknownInterval, finished.GapReason);
                Assert.AreEqual(0, finished.Segment!.measured_steps);
                Assert.AreEqual(3, finished.Segment.unattributed_steps);
                Assert.AreEqual(NoonUtc, finished.Segment.end_utc_ms);
                Assert.AreEqual(1, source.Stops);
                var reopened = new MeasuredActivityRecorder(new FixtureCounterSource(), new MeasuredActivityStore(root));
                Assert.IsFalse(reopened.HasUnclosedPriorSegment);
                Assert.AreEqual(CaptureCode.NoActive, reopened.Finish().Code);
                Assert.AreEqual(3, reopened.ReadJournal().segments[0].unattributed_steps);
                Assert.AreEqual(CaptureCode.AwaitingBaseline, reopened.Start(SyntheticCarrier.B).Code);
            }
            finally { CleanupOwned(root, nonce); }
        }

        [Test]
        public void ManSemF01LaterUnknownGapKeepsMeasuredAndSeparateUnattributedDelta()
        {
            Guid nonce = Guid.NewGuid(); string root = OwnedRoot(nonce);
            try
            {
                var source = new FixtureCounterSource();
                var store = new MeasuredActivityStore(root);
                var recorder = new MeasuredActivityRecorder(source, store);
                recorder.Start(SyntheticCarrier.A);
                source.Enqueue(S("android-boot-count:7", 0, 10, 100, NoonUtc));
                recorder.Read();
                source.Enqueue(S("android-boot-count:7", 2, 110, 111, NoonUtc + 11_000));
                Assert.AreEqual(2, recorder.Read().Segment!.measured_steps);
                source.Enqueue(S("android-boot-count:7", 7, 500, 501, NoonUtc + 401_000));
                CaptureResult gap = recorder.Read();
                Assert.AreEqual(CaptureCode.Gap, gap.Code);
                Assert.AreEqual(SegmentGapReason.UnknownInterval, gap.GapReason);
                Assert.AreEqual(2, gap.Segment!.measured_steps);
                Assert.AreEqual(5, gap.Segment.unattributed_steps);
                Assert.AreEqual(2, gap.Segment.checkpoints.Length);
                Assert.AreEqual(2, new MeasuredActivityStore(root).Load().segments[0].measured_steps);
            }
            finally { CleanupOwned(root, nonce); }
        }

        [Test]
        public void UnavailableCapabilityCannotCreateSyntheticStepsOrJournal()
        {
            Guid nonce = Guid.NewGuid(); string root = OwnedRoot(nonce);
            try
            {
                var source = new FixtureCounterSource { ProbeStatus = CounterAvailability.PermissionRequired };
                var store = new MeasuredActivityStore(root);
                var recorder = new MeasuredActivityRecorder(source, store);
                Assert.AreEqual(CounterAvailability.PermissionRequired, recorder.Capability());
                Assert.AreEqual(CounterAvailability.PermissionRequired, recorder.RequestPermission());
                Assert.AreEqual(CaptureCode.CapabilityUnavailable, recorder.Start(SyntheticCarrier.A).Code);
                source.ProbeStatus = CounterAvailability.SensorUnavailable;
                Assert.AreEqual(CaptureCode.CapabilityUnavailable, recorder.Start(SyntheticCarrier.A).Code);
                source.ProbeStatus = CounterAvailability.BootUnavailable;
                Assert.AreEqual(CaptureCode.CapabilityUnavailable, recorder.Start(SyntheticCarrier.A).Code);
                Assert.AreEqual(0, source.Starts);
                Assert.IsFalse(File.Exists(store.JournalPath));
                Assert.AreEqual(CounterAvailability.UnsupportedPlatform,
                    new AndroidStepCounterSource().Probe(), "Editor has no production sensor fallback.");
            }
            finally { CleanupOwned(root, nonce); }
        }

        [Test]
        public void BaselinePrecedesPositiveSameBootDeltaAndFinishKeepsRawCheckpoints()
        {
            Guid nonce = Guid.NewGuid(); string root = OwnedRoot(nonce);
            try
            {
                var source = new FixtureCounterSource();
                var store = new MeasuredActivityStore(root);
                var recorder = new MeasuredActivityRecorder(source, store);
                CaptureResult start = recorder.Start(SyntheticCarrier.A);
                Assert.AreEqual(CaptureCode.AwaitingBaseline, start.Code);
                Assert.AreEqual(SegmentPhase.AwaitingBaseline.ToString(), start.Segment!.phase);
                Assert.AreEqual(-1, start.Segment.start_utc_ms);
                Assert.AreEqual(0, start.Segment.measured_steps);
                Assert.AreEqual(CaptureCode.AwaitingBaseline, recorder.Read().Code);
                source.Enqueue(S("android-boot-count:7", 100, 1, 2, NoonUtc));
                CaptureResult baseline = recorder.Read();
                Assert.AreEqual(CaptureCode.BaselineStored, baseline.Code);
                Assert.AreEqual(0, baseline.Segment!.measured_steps);
                Assert.AreEqual(1, baseline.Segment.checkpoints.Length);
                source.Enqueue(S("android-boot-count:7", 105, 61, 62, NoonUtc + 60_000));
                CaptureResult read = recorder.Read();
                Assert.AreEqual(CaptureCode.ReadingStored, read.Code);
                Assert.AreEqual(5, read.Segment!.measured_steps);
                Assert.AreEqual(NoonUtc + 60_000, read.Segment.last_success_utc_ms);
                source.Enqueue(S("android-boot-count:7", 105, 61, 62, NoonUtc + 60_000));
                Assert.AreEqual(CaptureCode.NoNewReading, recorder.Read().Code);
                source.Enqueue(S("android-boot-count:7", 105, 61, 63, NoonUtc + 61_000));
                CaptureResult finish = recorder.Finish();
                Assert.AreEqual(CaptureCode.Completed, finish.Code);
                Assert.AreEqual(5, finish.Segment!.measured_steps);
                Assert.AreEqual(2, finish.Segment.checkpoints.Length);
                Assert.AreEqual(NoonUtc + 61_000, finish.Segment.last_success_utc_ms);
                Assert.AreEqual(1, source.Stops);
                LocalActivityJournal persisted = store.Load();
                Assert.AreEqual(string.Empty, persisted.active_carrier);
                Assert.AreEqual(5, persisted.segments[0].measured_steps);
                string json = File.ReadAllText(store.JournalPath);
                foreach (string forbidden in new[] { "xp", "sparks", "ticket", "lease_id", "reward" })
                    Assert.That(json, Does.Not.Contain(forbidden));
            }
            finally { CleanupOwned(root, nonce); }
        }

        [Test]
        public void BridgeShapedRepeatedPollsDoNotConsumeSensorCheckpointCapacity()
        {
            Guid nonce = Guid.NewGuid(); string root = OwnedRoot(nonce);
            try
            {
                var source = new FixtureCounterSource();
                var store = new MeasuredActivityStore(root);
                var recorder = new MeasuredActivityRecorder(source, store);
                recorder.Start(SyntheticCarrier.A);
                source.Enqueue(S("android-boot-count:7", 100, 1, 2, NoonUtc));
                Assert.AreEqual(CaptureCode.BaselineStored, recorder.Read().Code);
                for (int i = 1; i <= 520; i++)
                {
                    // Java retains boot/counter/eventElapsed, but stamps each poll with a new observation.
                    source.Enqueue(S("android-boot-count:7", 100, 1, 2 + i, NoonUtc + i * 1000L));
                    Assert.AreEqual(CaptureCode.NoNewReading, recorder.Read().Code, "poll " + i);
                }
                LocalStepSegment active = store.Load().segments[0];
                Assert.AreEqual(1, active.checkpoints.Length);
                Assert.AreEqual(0, active.measured_steps);
                Assert.AreEqual(NoonUtc + 520_000, active.last_success_utc_ms);
                source.Enqueue(S("android-boot-count:7", 105, 523, 524, NoonUtc + 522_000));
                CaptureResult useful = recorder.Read();
                Assert.AreEqual(CaptureCode.ReadingStored, useful.Code);
                Assert.AreEqual(5, useful.Segment!.measured_steps);
                Assert.AreEqual(2, useful.Segment.checkpoints.Length);
                source.Enqueue(S("android-boot-count:7", 105, 523, 525, NoonUtc + 523_000));
                CaptureResult completed = recorder.Finish();
                Assert.AreEqual(CaptureCode.Completed, completed.Code);
                Assert.AreEqual(5, completed.Segment!.measured_steps);
                Assert.AreEqual(2, completed.Segment.checkpoints.Length);
                Assert.AreEqual(SegmentGapReason.None.ToString(), completed.Segment.gap_reason);
            }
            finally { CleanupOwned(root, nonce); }
        }

        [Test]
        public void DuplicatePollStillDetectsUnknownElapsedAndClockJump()
        {
            Guid nonce = Guid.NewGuid(); string root = OwnedRoot(nonce);
            try
            {
                var source = new FixtureCounterSource();
                var recorder = new MeasuredActivityRecorder(source, new MeasuredActivityStore(root));
                recorder.Start(SyntheticCarrier.A);
                source.Enqueue(S("android-boot-count:7", 100, 1, 2, NoonUtc));
                recorder.Read();
                source.Enqueue(S("android-boot-count:7", 100, 1, 400, NoonUtc + 398_000));
                CaptureResult longGap = recorder.Read();
                Assert.AreEqual(SegmentGapReason.UnknownInterval, longGap.GapReason);
                Assert.AreEqual(0, longGap.Segment!.measured_steps);
                Assert.AreEqual(1, longGap.Segment.checkpoints.Length);
                recorder.Start(SyntheticCarrier.B);
                source.Enqueue(S("android-boot-count:7", 200, 401, 402, NoonUtc + 400_000));
                recorder.Read();
                source.Enqueue(S("android-boot-count:7", 200, 401, 462, NoonUtc + 4_060_000));
                CaptureResult clockGap = recorder.Read();
                Assert.AreEqual(SegmentGapReason.UtcClockChanged, clockGap.GapReason);
                Assert.AreEqual(0, clockGap.Segment!.measured_steps);
                Assert.AreEqual(1, clockGap.Segment.checkpoints.Length);
            }
            finally { CleanupOwned(root, nonce); }
        }

        [Test]
        public void RebootRegressionAndUnknownIntervalNeverBecomeMeasuredDelta()
        {
            Guid nonce = Guid.NewGuid(); string root = OwnedRoot(nonce);
            try
            {
                var source = new FixtureCounterSource();
                var recorder = new MeasuredActivityRecorder(source, new MeasuredActivityStore(root));
                recorder.Start(SyntheticCarrier.A);
                source.Enqueue(S("android-boot-count:7", 100, 1, 2, NoonUtc));
                recorder.Read();
                source.Enqueue(S("android-boot-count:8", 2, 61, 62, NoonUtc + 60_000));
                CaptureResult boot = recorder.Read();
                Assert.AreEqual(CaptureCode.Gap, boot.Code);
                Assert.AreEqual(SegmentGapReason.BootChanged, boot.GapReason);
                Assert.AreEqual(0, boot.Segment!.measured_steps);
                recorder.Start(SyntheticCarrier.A);
                source.Enqueue(S("android-boot-count:8", 20, 62, 63, NoonUtc + 61_000));
                recorder.Read();
                source.Enqueue(S("android-boot-count:8", 19, 122, 123, NoonUtc + 121_000));
                CaptureResult regression = recorder.Read();
                Assert.AreEqual(SegmentGapReason.CounterRegressed, regression.GapReason);
                Assert.AreEqual(0, regression.Segment!.measured_steps);
                recorder.Start(SyntheticCarrier.A);
                source.Enqueue(S("android-boot-count:8", 30, 124, 125, NoonUtc + 123_000));
                recorder.Read();
                source.Enqueue(S("android-boot-count:8", 35, 500, 501, NoonUtc + 499_000));
                CaptureResult interval = recorder.Read();
                Assert.AreEqual(SegmentGapReason.UnknownInterval, interval.GapReason);
                Assert.AreEqual(0, interval.Segment!.measured_steps);
                Assert.AreEqual(5, interval.Segment.unattributed_steps);
                Assert.AreEqual(3, new MeasuredActivityStore(root).Load().segments.Length);
            }
            finally { CleanupOwned(root, nonce); }
        }

        [Test]
        public void UtcBoundaryAndWallClockJumpRemainUnattributed()
        {
            Guid nonce = Guid.NewGuid(); string root = OwnedRoot(nonce);
            try
            {
                long beforeMidnight = new DateTimeOffset(2026, 10, 6, 23, 59, 30,
                    TimeSpan.Zero).ToUnixTimeMilliseconds();
                var source = new FixtureCounterSource();
                var recorder = new MeasuredActivityRecorder(source, new MeasuredActivityStore(root));
                recorder.Start(SyntheticCarrier.A);
                source.Enqueue(S("android-boot-count:7", 10, 1, 2, beforeMidnight));
                recorder.Read();
                source.Enqueue(S("android-boot-count:7", 13, 61, 62, beforeMidnight + 60_000));
                CaptureResult boundary = recorder.Read();
                Assert.AreEqual(SegmentGapReason.UtcBoundaryAmbiguous, boundary.GapReason);
                Assert.AreEqual(0, boundary.Segment!.measured_steps);
                Assert.AreEqual(3, boundary.Segment.unattributed_steps);
                recorder.Start(SyntheticCarrier.B);
                source.Enqueue(S("android-boot-count:7", 40, 100, 101, NoonUtc));
                recorder.Read();
                source.Enqueue(S("android-boot-count:7", 44, 160, 161, NoonUtc + 3_660_000));
                CaptureResult clock = recorder.Read();
                Assert.AreEqual(SegmentGapReason.UtcClockChanged, clock.GapReason);
                Assert.AreEqual(4, clock.Segment!.unattributed_steps);
                Assert.AreEqual(0, clock.Segment.measured_steps);
            }
            finally { CleanupOwned(root, nonce); }
        }

        [Test]
        public void OneCarrierBlocksSwitchUntilExplicitInterruptedClosure()
        {
            Guid nonce = Guid.NewGuid(); string root = OwnedRoot(nonce);
            try
            {
                var source = new FixtureCounterSource();
                var store = new MeasuredActivityStore(root);
                var first = new MeasuredActivityRecorder(source, store);
                var simultaneous = new MeasuredActivityRecorder(new FixtureCounterSource(), store);
                first.Start(SyntheticCarrier.A);
                Assert.AreEqual(CaptureCode.CarrierBusy,
                    simultaneous.Start(SyntheticCarrier.B).Code, "Stale parallel owner cannot replace A.");
                source.Enqueue(S("android-boot-count:7", 10, 1, 2, NoonUtc));
                first.Read();
                Assert.AreEqual(CaptureCode.CarrierBusy, first.Start(SyntheticCarrier.B).Code);
                var restoredSource = new FixtureCounterSource();
                restoredSource.Enqueue(S("android-boot-count:7", 30, 61, 62, NoonUtc + 60_000));
                var afterRestart = new MeasuredActivityRecorder(restoredSource, store);
                Assert.IsTrue(afterRestart.HasUnclosedPriorSegment);
                Assert.AreEqual(CaptureCode.CarrierBusy, afterRestart.Start(SyntheticCarrier.B).Code);
                Assert.AreEqual(CaptureCode.InterruptedPriorCapture, afterRestart.Read().Code);
                Assert.AreEqual(0, restoredSource.Reads, "A new process cannot consume a prior registration.");
                CaptureResult closed = afterRestart.CloseUnprovenAfterRestart();
                Assert.AreEqual(SegmentGapReason.ProcessRestartUnproven, closed.GapReason);
                Assert.AreEqual(0, closed.Segment!.measured_steps);
                var resumed = new MeasuredActivityRecorder(new FixtureCounterSource(), store);
                Assert.IsFalse(resumed.HasUnclosedPriorSegment);
                Assert.AreEqual(CaptureCode.AwaitingBaseline, resumed.Start(SyntheticCarrier.B).Code);
                LocalActivityJournal journal = store.Load();
                Assert.AreEqual("A", journal.segments[0].synthetic_carrier);
                Assert.AreEqual("B", journal.segments[1].synthetic_carrier);
                Assert.AreEqual("B", journal.active_carrier);
            }
            finally { CleanupOwned(root, nonce); }
        }

        [Test]
        public void MissingBaselinePermissionLossAndEventRegressionCloseExplicitGaps()
        {
            Guid nonce = Guid.NewGuid(); string root = OwnedRoot(nonce);
            try
            {
                var source = new FixtureCounterSource();
                var recorder = new MeasuredActivityRecorder(source, new MeasuredActivityStore(root));
                recorder.Start(SyntheticCarrier.A);
                CaptureResult noBaseline = recorder.Finish();
                Assert.AreEqual(SegmentGapReason.MissingBaseline, noBaseline.GapReason);
                Assert.AreEqual(0, noBaseline.Segment!.measured_steps);
                recorder.Start(SyntheticCarrier.B);
                source.Enqueue(S("android-boot-count:7", 100, 1, 2, NoonUtc));
                recorder.Read();
                source.EnqueueStatus(CounterAvailability.PermissionRequired);
                CaptureResult denied = recorder.Read();
                Assert.AreEqual(SegmentGapReason.PermissionLost, denied.GapReason);
                Assert.AreEqual(0, denied.Segment!.measured_steps);
                recorder.Start(SyntheticCarrier.A);
                source.Enqueue(S("android-boot-count:7", 200, 10, 11, NoonUtc + 10_000));
                recorder.Read();
                source.Enqueue(S("android-boot-count:7", 201, 10, 71, NoonUtc + 70_000));
                CaptureResult regressedTime = recorder.Read();
                Assert.AreEqual(SegmentGapReason.EventTimeRegressed, regressedTime.GapReason);
                Assert.AreEqual(0, regressedTime.Segment!.measured_steps);
                Assert.AreEqual(3, source.Stops);
            }
            finally { CleanupOwned(root, nonce); }
        }

        [Test]
        public void MalformedOrUnknownJournalIsPreservedWithoutEmptyReplacement()
        {
            Guid nonce = Guid.NewGuid(); string root = OwnedRoot(nonce);
            try
            {
                var store = new MeasuredActivityStore(root);
                Directory.CreateDirectory(root);
                foreach (string bad in new[] { "{bad json", "{\"schema_version\":99}", "{}" })
                {
                    File.WriteAllText(store.JournalPath, bad);
                    byte[] original = File.ReadAllBytes(store.JournalPath);
                    Assert.Throws<InvalidDataException>(() => store.Load());
                    Assert.Throws<InvalidDataException>(() => store.Save(new LocalActivityJournal()));
                    CollectionAssert.AreEqual(original, File.ReadAllBytes(store.JournalPath));
                }
            }
            finally { CleanupOwned(root, nonce); }
        }

        [Test]
        public void InterruptedWriteFlushAndAtomicPublishNeverLeaveTruncatedJournal()
        {
            foreach (string stage in new[] { "AfterWriteBeforeFlush", "AfterFlushBeforePublish",
                "BeforeAtomicPublish", "AfterAtomicPublishBeforeVerify" })
            {
                Guid nonce = Guid.NewGuid(); string root = OwnedRoot(nonce);
                try
                {
                    var store = new MeasuredActivityStore(root);
                    store.Save(new LocalActivityJournal { revision = 1 });
                    byte[] oldBytes = File.ReadAllBytes(store.JournalPath);
                    LocalActivityJournal next = store.Load(); next.revision = 2;
                    byte[] newBytes = System.Text.Encoding.UTF8.GetBytes(JsonUtility.ToJson(next));
                    FaultOn(store, stage);
                    Assert.Throws<IOException>(() => store.Save(next), stage);
                    byte[] published = File.ReadAllBytes(store.JournalPath);
                    bool afterPublish = stage == "AfterAtomicPublishBeforeVerify";
                    CollectionAssert.AreEqual(afterPublish ? newBytes : oldBytes, published, stage);
                    Assert.AreEqual(afterPublish ? 2 : 1, store.Load().revision, stage);
                    if (afterPublish)
                    {
                        Assert.AreEqual(1, RecoveryFiles(store).Length);
                        Assert.IsTrue(HasBackupBytes(store, oldBytes));
                    }
                    else
                    {
                        Assert.AreEqual(0, RecoveryFiles(store).Length);
                        FaultOn(store, null);
                        store.Save(next); // Fresh nonce temp ignores an interrupted own temp.
                        CollectionAssert.AreEqual(newBytes, File.ReadAllBytes(store.JournalPath));
                        Assert.AreEqual(1, RecoveryFiles(store).Length);
                        Assert.IsTrue(HasBackupBytes(store, oldBytes));
                    }
                }
                finally { CleanupOwned(root, nonce); }
            }
        }

        [Test]
        public void PreviousRevisionIsRecoverableAndForeignBackupIsNeverOverwritten()
        {
            Guid nonce = Guid.NewGuid(); string root = OwnedRoot(nonce);
            try
            {
                var store = new MeasuredActivityStore(root);
                store.Save(new LocalActivityJournal { revision = 1 });
                byte[] first = File.ReadAllBytes(store.JournalPath);
                store.Save(new LocalActivityJournal { revision = 2 });
                byte[] second = File.ReadAllBytes(store.JournalPath);
                Assert.AreEqual(1, RecoveryFiles(store).Length);
                Assert.IsTrue(HasBackupBytes(store, first));
                store.Save(new LocalActivityJournal { revision = 3 });
                Assert.AreEqual(2, RecoveryFiles(store).Length);
                Assert.IsTrue(HasBackupBytes(store, second));
                byte[] third = File.ReadAllBytes(store.JournalPath);
                var foreignJournal = new LocalActivityJournal { revision = 3, segments =
                    new[] { new LocalStepSegment { segment_id = Guid.NewGuid().ToString("N"),
                        synthetic_carrier = "B", phase = SegmentPhase.Gap.ToString(),
                        gap_reason = SegmentGapReason.MissingBaseline.ToString() } } };
                MeasuredActivityStore.Validate(foreignJournal);
                byte[] foreign = System.Text.Encoding.UTF8.GetBytes(JsonUtility.ToJson(foreignJournal));
                string foreignPath = Path.Combine(root, "measured-segments.local-v1." +
                    Guid.NewGuid().ToString("N") + ".previous.json");
                Assert.IsFalse(File.Exists(foreignPath));
                File.WriteAllBytes(foreignPath, foreign);
                Assert.AreEqual(3, store.Load().revision);
                store.Save(new LocalActivityJournal { revision = 4 });
                Assert.AreEqual(4, store.Load().revision, "Normal saves continue after foreign backup.");
                Assert.AreEqual(4, RecoveryFiles(store).Length);
                Assert.IsTrue(HasBackupBytes(store, third), "The immediately previous revision remains recoverable.");
                CollectionAssert.AreEqual(foreign, File.ReadAllBytes(foreignPath),
                    "Canonical same-revision foreign bytes must remain untouched.");
                Assert.AreEqual(4, new MeasuredActivityStore(root).Load().revision,
                    "A reopened store must read the new current journal.");
            }
            finally { CleanupOwned(root, nonce); }
        }

        [Test]
        public void RecorderReconcilesProvenDiskRevisionAfterFailedCommit()
        {
            foreach (string stage in new[] { "AfterFlushBeforePublish", "AfterAtomicPublishBeforeVerify" })
            {
                Guid nonce = Guid.NewGuid(); string root = OwnedRoot(nonce);
                try
                {
                    var store = new MeasuredActivityStore(root);
                    var source = new FixtureCounterSource();
                    var recorder = new MeasuredActivityRecorder(source, store);
                    recorder.Start(SyntheticCarrier.A);
                    FaultOn(store, stage);
                    source.Enqueue(S("android-boot-count:7", 100, 1, 2, NoonUtc));
                    Assert.Throws<IOException>(() => recorder.Read(), stage);
                    LocalActivityJournal disk = store.Load();
                    Assert.AreEqual(stage == "AfterAtomicPublishBeforeVerify" ? 2 : 1,
                        disk.revision);
                    Assert.AreEqual(stage == "AfterAtomicPublishBeforeVerify" ?
                        SegmentPhase.Measuring.ToString() : SegmentPhase.AwaitingBaseline.ToString(),
                        disk.segments[0].phase);
                    Assert.AreEqual(disk.revision, recorder.ReadJournal().revision);
                    Assert.Throws<InvalidOperationException>(() => recorder.Read(),
                        "Faulted instance must not advertise an uncommitted result.");
                    Assert.AreEqual(1, source.Stops);
                    FaultOn(store, null);
                    var reopened = new MeasuredActivityRecorder(new FixtureCounterSource(), store);
                    Assert.IsTrue(reopened.HasUnclosedPriorSegment);
                    Assert.AreEqual(SegmentGapReason.ProcessRestartUnproven,
                        reopened.CloseUnprovenAfterRestart().GapReason);
                    Assert.AreEqual(0, store.Load().segments[0].measured_steps);
                }
                finally { CleanupOwned(root, nonce); }
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void TimingProvenanceFinishPublishesOnlyAfterProvenCompletedPersist(bool failingObserver)
        {
            Guid nonce = Guid.NewGuid(); string root = OwnedRoot(nonce);
            try
            {
                var source = new FixtureCounterSource();
                var store = new MeasuredActivityStore(root);
                var observations = new List<MeasuredActivityObservation>();
                var recorder = new MeasuredActivityRecorder(source, store, value =>
                {
                    observations.Add(value);
                    Assert.AreEqual(store.Load().revision, value.JournalRevision);
                    if (value.SuccessfulFinal) Assert.AreEqual("Completed", store.Load().segments[0].phase);
                    if (failingObserver) throw new IOException("Synthetic observer write failure");
                });
                recorder.Start(SyntheticCarrier.A);
                source.Enqueue(S("android-boot-count:7", 0, 10, 100, NoonUtc)); recorder.Read();
                source.Enqueue(S("android-boot-count:7", 0, 10, 102, NoonUtc + 2000)); recorder.Read();
                source.Enqueue(S("android-boot-count:7", 0, 10, 160, NoonUtc + 60_000));
                CaptureResult final = recorder.Finish();
                Assert.AreEqual(CaptureCode.Completed, final.Code);
                Assert.AreEqual(1, final.Segment!.checkpoints.Length);
                Assert.AreEqual(0, final.Segment.measured_steps);
                Assert.AreEqual(4, observations.Count);
                Assert.IsTrue(observations[3].SuccessfulFinal);
                Assert.AreEqual(160_000_000_000L, observations[3].Sample!.ObservedElapsedNanos);
                Assert.IsNull(observations[3].Timing, "Legacy sample is NOT_OBSERVED, not zero-filled.");
                Assert.AreEqual(failingObserver, recorder.DiagnosticObserverFailed);
                recorder.Finish();
                Assert.AreEqual(4, observations.Count, "NoActive must not replay the prior Finish sample.");
            }
            finally { CleanupOwned(root, nonce); }
        }

        [TestCase("AfterFlushBeforePublish")]
        [TestCase("AfterAtomicPublishBeforeVerify")]
        public void TimingProvenanceFailedFinalPersistCannotPublishSuccessfulFinish(string stage)
        {
            Guid nonce = Guid.NewGuid(); string root = OwnedRoot(nonce);
            try
            {
                var source = new FixtureCounterSource();
                var store = new MeasuredActivityStore(root);
                var observations = new List<MeasuredActivityObservation>();
                var recorder = new MeasuredActivityRecorder(source, store, observations.Add);
                recorder.Start(SyntheticCarrier.A);
                source.Enqueue(S("android-boot-count:7", 0, 10, 100, NoonUtc)); recorder.Read();
                int seen = 0;
                typeof(MeasuredActivityStore).GetField("faultHook", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .SetValue(store, new Action<string>(point =>
                    { if (point == stage && ++seen == 2) throw new IOException("Final Persist fault"); }));
                source.Enqueue(S("android-boot-count:7", 0, 10, 160, NoonUtc + 60_000));
                Assert.Throws<IOException>(() => recorder.Finish());
                Assert.AreEqual(2, observations.Count);
                Assert.IsFalse(observations.Any(x => x.SuccessfulFinal));
                Assert.AreEqual(stage == "AfterAtomicPublishBeforeVerify" ? "Completed" : "Measuring", store.Load().segments[0].phase);
            }
            finally { CleanupOwned(root, nonce); }
        }

        [TestCase(-1L, false)]
        [TestCase(-1L, true)]
        [TestCase(0L, false)]
        [TestCase(0L, true)]
        [TestCase(1L, false)]
        [TestCase(1L, true)]
        public void TimingProvenanceObserverPreservesF01Boundary(long offset, bool enabled)
        {
            Guid nonce = Guid.NewGuid(); string root = OwnedRoot(nonce);
            try
            {
                var source = new FixtureCounterSource();
                var observations = new List<MeasuredActivityObservation>();
                var recorder = new MeasuredActivityRecorder(source, new MeasuredActivityStore(root), enabled ? observations.Add : (Action<MeasuredActivityObservation>?)null);
                recorder.Start(SyntheticCarrier.A);
                source.Enqueue(S("android-boot-count:7", 0, 10, 100, NoonUtc)); recorder.Read();
                source.Enqueue(new CounterSample("android-boot-count:7", 3, 100_000_000_000L + offset,
                    102_000_000_000L, NoonUtc + 2000));
                CaptureResult result = recorder.Finish();
                Assert.AreEqual(offset < 0 ? CaptureCode.Gap : CaptureCode.Completed, result.Code);
                Assert.AreEqual(offset < 0 ? 0 : 3, result.Segment!.measured_steps);
                Assert.AreEqual(offset < 0 ? 3 : 0, result.Segment.unattributed_steps);
                Assert.AreEqual(enabled && offset >= 0, observations.Any(x => x.SuccessfulFinal));
            }
            finally { CleanupOwned(root, nonce); }
        }

        [TestCase(98_400_000_000L, true)]
        [TestCase(98_400_000_000L, false)]
        [TestCase(98_500_000_000L, true)]
        [TestCase(98_500_000_000L, false)]
        [TestCase(99_000_000_000L, true)]
        [TestCase(99_000_000_000L, false)]
        public void TPQA01ReceiptCannotPrecedeConfirmedRegistration(long receipt, bool accepted)
        {
            CounterTimingProvenance Create() => new CounterTimingProvenance(
                "0123456789abcdef0123456789abcdef", 98_000_000_000L, 98_500_000_000L,
                1, receipt, 10_000_000_000L, accepted, accepted ? "None" : "invalid_values",
                19, "Fixture sensor", "Fixture vendor", 1, 1);
            if (receipt < 98_500_000_000L)
            {
                Assert.Throws<ArgumentException>(() => Create());
                return;
            }
            CounterTimingProvenance timing = Create();
            Assert.AreEqual(receipt, timing.CallbackReceiptElapsedNanos);
            Assert.AreEqual(10_000_000_000L, timing.ReportedEventElapsedNanos,
                "Old on-change event remains raw; this is not an event-age cutoff.");
            var cachedFinish = new CounterSample("android-boot-count:7", 0, 10_000_000_000L,
                160_000_000_000L, NoonUtc + 60_000, timing);
            Assert.AreEqual(0, cachedFinish.Counter);
            Assert.AreEqual(160_000_000_000L, cachedFinish.ObservedElapsedNanos);
        }

        private static void FaultOn(MeasuredActivityStore store, string? stage)
        {
            FieldInfo? hook = typeof(MeasuredActivityStore).GetField("faultHook",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(hook, "The narrow Editor-only IO fault seam must exist.");
            hook!.SetValue(store, stage == null ? null : new Action<string>(point =>
            {
                if (point == stage) throw new IOException("Injected journal boundary: " + stage);
            }));
        }

        private static string[] RecoveryFiles(MeasuredActivityStore store) =>
            Directory.GetFiles(store.Root, "measured-segments.local-v1.*.previous.json");

        private static bool HasBackupBytes(MeasuredActivityStore store, byte[] expected) =>
            RecoveryFiles(store).Any(path => File.ReadAllBytes(path).SequenceEqual(expected));

        private static CounterSample S(string boot, long count, long eventSeconds,
            long observedSeconds, long utcMs) => new CounterSample(boot, count,
            eventSeconds * 1_000_000_000L, observedSeconds * 1_000_000_000L, utcMs);

        private sealed class FixtureCounterSource : IStepCounterSource
        {
            private readonly Queue<CounterRead> queued = new Queue<CounterRead>();
            public CounterAvailability ProbeStatus = CounterAvailability.Ready;
            public int Starts { get; private set; }
            public int Stops { get; private set; }
            public int Reads { get; private set; }
            public void Enqueue(CounterSample sample) =>
                queued.Enqueue(new CounterRead(CounterAvailability.Ready, sample));
            public void EnqueueStatus(CounterAvailability status) =>
                queued.Enqueue(new CounterRead(status));
            public CounterAvailability Probe() => ProbeStatus;
            public CounterAvailability RequestPermission() => ProbeStatus;
            public CounterAvailability Start() { Starts++; return ProbeStatus; }
            public CounterRead Read()
            {
                Reads++;
                return queued.Count == 0 ?
                    new CounterRead(CounterAvailability.AwaitingEvent) : queued.Dequeue();
            }
            public void Stop() { Stops++; }
        }

        private static string OwnedRoot(Guid nonce)
        {
            string repository = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            string parent = Path.GetFullPath(Path.Combine(repository, "reports",
                "DV-T002-MEASURE001", "Fixtures"));
            string? scopedParent = Environment.GetEnvironmentVariable("DV_MAN_SEM_F01_FIXTURE_ROOT");
            if (Environment.GetEnvironmentVariable("DV_TIMING_PROVENANCE_FIXTURES") == "1")
                parent = Path.Combine(repository, "reports", "DV-ANDROID001-TIMING-PROVENANCE001", "Fixtures");
            if (!string.IsNullOrEmpty(scopedParent))
            {
                string expected = Path.Combine(repository, "reports", "DV-ANDROID001-MANUAL01-F01", "Fixtures");
                if (!string.Equals(Path.GetFullPath(scopedParent), expected, StringComparison.OrdinalIgnoreCase))
                    throw new IOException("Exact F01 fixture parent required.");
                parent = expected;
            }
            string path = Path.GetFullPath(Path.Combine(parent, nonce.ToString("N")));
            if (!path.StartsWith(parent + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase)) throw new IOException("Fixture escaped own parent.");
            return path;
        }

        private static void CleanupOwned(string path, Guid nonce)
        {
            if (path != OwnedRoot(nonce)) throw new IOException("Only this nonce-owned fixture may be removed.");
            if (!Directory.Exists(path)) return;
            DirectoryInfo? cursor = new DirectoryInfo(path);
            string parent = Path.GetDirectoryName(path)!;
            while (cursor != null)
            {
                if (cursor.Exists && (cursor.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Fixture cleanup through reparse point is forbidden.");
                if (cursor.FullName == parent) break;
                cursor = cursor.Parent;
            }
            if (cursor == null) throw new IOException("Own fixture parent not found.");
            Directory.Delete(path, true);
        }
    }
}
