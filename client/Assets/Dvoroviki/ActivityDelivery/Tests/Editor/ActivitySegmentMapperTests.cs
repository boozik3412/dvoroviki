#nullable enable
using System;
using Dvoroviki.Activity.Client;
using NUnit.Framework;

namespace Dvoroviki.ActivityDelivery.Client.Tests.Editor
{
    public sealed class ActivitySegmentMapperTests
    {
        private static readonly long FirstUtc =
            new DateTimeOffset(2026, 9, 12, 8, 1, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();

        [Test]
        public void RepeatedSameSensorEventTrimsOnlyUnpaidTailAndKeepsOriginalSnapshot()
        {
            using var root = new OwnedDeliveryTestRoot();
            var source = new FakeCounterSource();
            var recorder = new MeasuredActivityRecorder(source, new MeasuredActivityStore(root.Measured));
            Assert.AreEqual(CaptureCode.AwaitingBaseline, recorder.Start(SyntheticCarrier.A).Code);
            source.Reads.Enqueue(ActivityTestJson.Sample(100, 1_000_000_000L,
                2_000_000_000L, FirstUtc));
            source.Reads.Enqueue(ActivityTestJson.Sample(600, 121_000_000_000L,
                122_000_000_000L, FirstUtc + 120_000));
            source.Reads.Enqueue(ActivityTestJson.Sample(600, 121_000_000_000L,
                123_000_000_000L, FirstUtc + 121_000));
            recorder.Read(); recorder.Read();
            LocalStepSegment closed = recorder.Finish().Segment!;
            Assert.AreEqual(2, closed.checkpoints.Length);
            Assert.AreEqual(FirstUtc + 121_000, closed.end_utc_ms);
            ActivitySegmentMapping mapped = ActivitySegmentMapper.Map(closed, SyntheticCarrier.A);
            Assert.IsTrue(mapped.CanSend, mapped.Blocker);
            Assert.AreEqual(500, mapped.MeasuredSteps);
            Assert.That(mapped.OriginalJson, Does.Contain("end_utc_ms\":" + (FirstUtc + 121_000)));
            Assert.That(mapped.WireJson, Does.Contain("end_utc_ms\":" + (FirstUtc + 120_000)));
            Assert.That(mapped.Note, Does.StartWith("trimmed_unpaid_tail:"));
            Assert.AreEqual(2, recorder.ReadJournal().segments[0].checkpoints.Length,
                "The mapper must not add a synthetic checkpoint to the accepted recorder.");
            Assert.AreEqual("source_identity_invalid",
                ActivitySegmentMapper.Map(closed, SyntheticCarrier.B).Blocker);
            closed.end_utc_ms += 120_001;
            closed.last_success_utc_ms = closed.end_utc_ms;
            Assert.AreEqual("tail_elapsed_not_persisted",
                ActivitySegmentMapper.Map(closed, SyntheticCarrier.A).Blocker);
        }

        [Test]
        public void RealMissingBaselineAndBootOrUnknownGapsNeverInventPositiveSteps()
        {
            using var baselineRoot = new OwnedDeliveryTestRoot();
            var baselineSource = new FakeCounterSource();
            var missing = new MeasuredActivityRecorder(baselineSource,
                new MeasuredActivityStore(baselineRoot.Measured));
            missing.Start(SyntheticCarrier.A);
            LocalStepSegment noBaseline = missing.Finish().Segment!;
            Assert.AreEqual("MissingBaseline", noBaseline.gap_reason);
            Assert.IsTrue(ActivitySegmentMapper.Map(noBaseline, SyntheticCarrier.A).CanSend);
            Assert.That(ActivitySegmentMapper.Map(noBaseline, SyntheticCarrier.A).WireJson,
                Does.Contain("\"boot_id\":\"\""));
            noBaseline.unattributed_steps = 1;
            Assert.AreEqual("unbased_gap_not_representable",
                ActivitySegmentMapper.Map(noBaseline, SyntheticCarrier.A).Blocker);

            using var bootRoot = new OwnedDeliveryTestRoot();
            var bootSource = new FakeCounterSource();
            var boot = new MeasuredActivityRecorder(bootSource,
                new MeasuredActivityStore(bootRoot.Measured));
            boot.Start(SyntheticCarrier.A);
            bootSource.Reads.Enqueue(ActivityTestJson.Sample(100, 1_000_000_000L,
                2_000_000_000L, FirstUtc));
            bootSource.Reads.Enqueue(ActivityTestJson.Sample(600, 121_000_000_000L,
                122_000_000_000L, FirstUtc + 120_000, "android-boot-count:8"));
            boot.Read();
            LocalStepSegment bootGap = boot.Read().Segment!;
            Assert.AreEqual("BootChanged", bootGap.gap_reason);
            Assert.IsTrue(ActivitySegmentMapper.Map(bootGap, SyntheticCarrier.A).CanSend);
            Assert.AreEqual(0, bootGap.measured_steps);

            using var unknownRoot = new OwnedDeliveryTestRoot();
            var unknownSource = new FakeCounterSource();
            var unknown = new MeasuredActivityRecorder(unknownSource,
                new MeasuredActivityStore(unknownRoot.Measured));
            unknown.Start(SyntheticCarrier.A);
            unknownSource.Reads.Enqueue(ActivityTestJson.Sample(100, 1_000_000_000L,
                2_000_000_000L, FirstUtc));
            unknownSource.Reads.Enqueue(ActivityTestJson.Sample(600, 401_000_000_000L,
                402_000_000_000L, FirstUtc + 400_000));
            unknown.Read();
            LocalStepSegment unknownGap = unknown.Read().Segment!;
            Assert.AreEqual("UnknownInterval", unknownGap.gap_reason);
            Assert.AreEqual(500, unknownGap.unattributed_steps);
            Assert.IsTrue(ActivitySegmentMapper.Map(unknownGap, SyntheticCarrier.A).CanSend);
        }

        [Test]
        public void ActualRecorderClockDriftClosesGapAndUntrustedCheckpointPairIsHeld()
        {
            using var root = new OwnedDeliveryTestRoot();
            var source = new FakeCounterSource();
            var recorder = new MeasuredActivityRecorder(source, new MeasuredActivityStore(root.Measured));
            recorder.Start(SyntheticCarrier.A);
            source.Reads.Enqueue(ActivityTestJson.Sample(100, 1_000_000_000L,
                2_000_000_000L, FirstUtc));
            source.Reads.Enqueue(ActivityTestJson.Sample(600, 121_000_000_000L,
                122_000_000_000L, FirstUtc + 600_000));
            recorder.Read();
            LocalStepSegment gap = recorder.Read().Segment!;
            Assert.AreEqual("UtcClockChanged", gap.gap_reason);
            Assert.AreEqual(0, gap.measured_steps);
            Assert.AreEqual(500, gap.unattributed_steps);
            Assert.IsTrue(ActivitySegmentMapper.Map(gap, SyntheticCarrier.A).CanSend,
                "The server must see an explicit pending gap, never a paid interval.");

            // A fabricated second checkpoint with 480s drift is not sent even if its
            // counters could otherwise claim 500 positive steps.
            gap.phase = "Completed"; gap.gap_reason = "None";
            gap.unattributed_steps = 0; gap.measured_steps = 500;
            gap.checkpoints = new[]
            {
                gap.checkpoints[0],
                new CounterCheckpoint
                {
                    boot_id = gap.boot_id, counter = 600,
                    event_elapsed_nanos = 121_000_000_000L,
                    observed_elapsed_nanos = 122_000_000_000L,
                    observed_utc_ms = FirstUtc + 600_000
                }
            };
            gap.end_utc_ms = FirstUtc + 600_000;
            gap.last_success_utc_ms = gap.end_utc_ms;
            Assert.AreEqual("utc_elapsed_drift",
                ActivitySegmentMapper.Map(gap, SyntheticCarrier.A).Blocker);
        }
    }
}
