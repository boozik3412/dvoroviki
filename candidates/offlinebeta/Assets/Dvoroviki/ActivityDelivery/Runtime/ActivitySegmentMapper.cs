#nullable enable
using System;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Dvoroviki.Activity.Client;
using UnityEngine;

namespace Dvoroviki.ActivityDelivery.Client
{
    public sealed class ActivitySegmentMapping
    {
        internal ActivitySegmentMapping(string originalJson, string wireJson,
            string sourceSha256, string note, string blocker, long measuredSteps)
        {
            OriginalJson = originalJson; WireJson = wireJson; SourceSha256 = sourceSha256;
            Note = note; Blocker = blocker; MeasuredSteps = measuredSteps;
        }
        public string OriginalJson { get; }
        public string WireJson { get; }
        public string SourceSha256 { get; }
        public string Note { get; }
        public string Blocker { get; }
        public long MeasuredSteps { get; }
        public bool CanSend => Blocker.Length == 0;
    }

    /// <summary>Maps only proven local measurements; never invents a checkpoint or step.</summary>
    public static class ActivitySegmentMapper
    {
        private const long MaxUtcMs = 253_402_300_799_999L;
        private const long MaxCounter = 16_777_216L;
        // Conservative INTERNAL bound from the accepted recorder, not a new product cadence.
        private const long MaximumUnprovedTailMs = 120_000L;

        public static ActivitySegmentMapping Map(LocalStepSegment segment, SyntheticCarrier carrier)
        {
            if (segment == null) throw new ArgumentNullException(nameof(segment));
            string original = JsonUtility.ToJson(segment);
            string sourceSha = Sha256(original);
            ActivitySegmentMapping Hold(string reason) =>
                new ActivitySegmentMapping(original, string.Empty, sourceSha,
                    string.Empty, reason, segment.measured_steps);
            if (!Guid.TryParseExact(segment.segment_id, "N", out Guid segmentId) ||
                segmentId == Guid.Empty || segment.synthetic_carrier != carrier.ToString() ||
                segment.source != MeasuredActivityStore.SourceId || segment.checkpoints == null ||
                segment.checkpoints.Length > 512 || segment.measured_steps < 0 ||
                segment.unattributed_steps < 0)
                return Hold("source_identity_invalid");
            if (segment.phase != "Completed" && segment.phase != "Gap")
                return Hold("segment_not_closed");
            if (!Enum.TryParse(segment.gap_reason, out SegmentGapReason reason) ||
                !Enum.IsDefined(typeof(SegmentGapReason), reason) ||
                reason.ToString() != segment.gap_reason ||
                segment.phase == "Completed" && reason != SegmentGapReason.None ||
                segment.phase == "Gap" && reason == SegmentGapReason.None)
                return Hold("gap_reason_invalid");

            if (segment.checkpoints.Length == 0)
            {
                if (segment.phase != "Gap" || reason != SegmentGapReason.MissingBaseline ||
                    segment.boot_id != string.Empty || segment.start_utc_ms != -1 ||
                    segment.end_utc_ms != -1 || segment.last_success_utc_ms != -1 ||
                    segment.measured_steps != 0 || segment.unattributed_steps != 0)
                    return Hold("unbased_gap_not_representable");
                var empty = new WireActivitySegment
                {
                    segment_id = segmentId.ToString("D"), source = segment.source,
                    boot_id = string.Empty, phase = "Gap", gap_reason = "MissingBaseline",
                    start_utc_ms = -1, end_utc_ms = -1,
                    measured_steps = 0, unattributed_steps = 0,
                    checkpoints = Array.Empty<WireActivityCheckpoint>()
                };
                return new ActivitySegmentMapping(original, JsonUtility.ToJson(empty), sourceSha,
                    "exact_missing_baseline", string.Empty, 0);
            }

            if (!ValidBoot(segment.boot_id) || segment.start_utc_ms <= 0 ||
                segment.end_utc_ms <= 0 || segment.end_utc_ms > MaxUtcMs ||
                segment.end_utc_ms != segment.last_success_utc_ms ||
                segment.phase == "Completed" && segment.unattributed_steps != 0)
                return Hold("segment_timestamp_invalid");
            CounterCheckpoint first = segment.checkpoints[0];
            CounterCheckpoint last = segment.checkpoints[segment.checkpoints.Length - 1];
            if (!ValidCheckpoint(first, segment.boot_id) ||
                segment.start_utc_ms != first.observed_utc_ms)
                return Hold("first_checkpoint_invalid");
            var mapped = new WireActivityCheckpoint[segment.checkpoints.Length];
            CounterCheckpoint? previous = null;
            for (int index = 0; index < segment.checkpoints.Length; index++)
            {
                CounterCheckpoint point = segment.checkpoints[index];
                if (!ValidCheckpoint(point, segment.boot_id))
                    return Hold("checkpoint_invalid");
                if (previous != null)
                {
                    if (point.counter < previous.counter ||
                        point.observed_elapsed_nanos <= previous.observed_elapsed_nanos ||
                        point.observed_utc_ms <= previous.observed_utc_ms ||
                        point.event_elapsed_nanos < previous.event_elapsed_nanos ||
                        point.counter > previous.counter &&
                        point.event_elapsed_nanos <= previous.event_elapsed_nanos)
                        return Hold("checkpoint_order_invalid");
                    long elapsedMs = (point.observed_elapsed_nanos -
                        previous.observed_elapsed_nanos) / 1_000_000L;
                    long utcMs = point.observed_utc_ms - previous.observed_utc_ms;
                    if (utcMs > elapsedMs + MaximumUnprovedTailMs ||
                        utcMs + MaximumUnprovedTailMs < elapsedMs)
                        return Hold("utc_elapsed_drift");
                }
                mapped[index] = new WireActivityCheckpoint
                {
                    counter = point.counter,
                    event_elapsed_nanos = point.event_elapsed_nanos,
                    observed_elapsed_nanos = point.observed_elapsed_nanos,
                    observed_utc_ms = point.observed_utc_ms
                };
                previous = point;
            }
            if (segment.measured_steps != last.counter - first.counter ||
                segment.end_utc_ms < last.observed_utc_ms ||
                segment.checkpoints.Length == 1 && segment.measured_steps != 0)
                return Hold("counter_or_end_invalid");
            long unprovedTail = segment.end_utc_ms - last.observed_utc_ms;
            if (unprovedTail > MaximumUnprovedTailMs)
                return Hold("tail_elapsed_not_persisted");
            string note = unprovedTail == 0 ? "exact_checkpoint_end" :
                "trimmed_unpaid_tail:" + segment.end_utc_ms.ToString(CultureInfo.InvariantCulture) +
                ":" + last.observed_utc_ms.ToString(CultureInfo.InvariantCulture);
            var wire = new WireActivitySegment
            {
                segment_id = segmentId.ToString("D"), source = segment.source,
                boot_id = segment.boot_id, phase = segment.phase,
                gap_reason = segment.gap_reason,
                start_utc_ms = first.observed_utc_ms,
                end_utc_ms = last.observed_utc_ms,
                measured_steps = segment.measured_steps,
                unattributed_steps = segment.unattributed_steps,
                checkpoints = mapped
            };
            return new ActivitySegmentMapping(original, JsonUtility.ToJson(wire),
                sourceSha, note, string.Empty, segment.measured_steps);
        }

        private static bool ValidCheckpoint(CounterCheckpoint? point, string boot) =>
            point != null && point.boot_id == boot && point.counter >= 0 &&
            point.counter < MaxCounter && point.event_elapsed_nanos > 0 &&
            point.observed_elapsed_nanos >= point.event_elapsed_nanos &&
            point.observed_utc_ms > 0 && point.observed_utc_ms <= MaxUtcMs;

        private static bool ValidBoot(string? value) =>
            !string.IsNullOrEmpty(value) &&
            value.StartsWith("android-boot-count:", StringComparison.Ordinal) &&
            int.TryParse(value.Substring("android-boot-count:".Length),
                NumberStyles.None, CultureInfo.InvariantCulture, out int count) && count >= 0;

        private static string Sha256(string value)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(value);
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
        }
    }

    [Serializable] internal sealed class WireActivityCheckpoint
    {
        public long counter, event_elapsed_nanos, observed_elapsed_nanos, observed_utc_ms;
    }

    [Serializable] internal sealed class WireActivitySegment
    {
        public string segment_id = string.Empty, source = string.Empty, boot_id = string.Empty;
        public string phase = string.Empty, gap_reason = string.Empty;
        public long start_utc_ms, end_utc_ms, measured_steps, unattributed_steps;
        public WireActivityCheckpoint[] checkpoints = Array.Empty<WireActivityCheckpoint>();
    }
}
