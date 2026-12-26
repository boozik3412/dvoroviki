#nullable enable
using System;

namespace Dvoroviki.Activity.Client
{
    public enum SyntheticCarrier { A, B }
    public enum CounterAvailability
    {
        Ready, AwaitingEvent, PermissionRequired, SensorUnavailable,
        BootUnavailable, UnsupportedPlatform, InvalidReading, NativeFailure
    }
    public enum SegmentPhase { AwaitingBaseline, Measuring, Completed, Gap }
    public enum SegmentGapReason
    {
        None, MissingBaseline, PermissionLost, SensorUnavailable, BootUnavailable,
        NativeFailure, BootChanged, CounterRegressed, EventTimeRegressed,
        UnknownInterval, UtcClockChanged, UtcBoundaryAmbiguous,
        ProcessRestartUnproven, StorageCapacity
    }
    public enum CaptureCode
    {
        AwaitingBaseline, BaselineStored, ReadingStored, NoNewReading,
        Completed, Gap, CapabilityUnavailable, CarrierBusy,
        InterruptedPriorCapture, NoActive
    }

    /// <summary>One real native counter observation. UTC is observation time, not each step's wall time.</summary>
    public sealed class CounterSample
    {
        public CounterSample(string bootId, long counter, long eventElapsedNanos,
            long observedElapsedNanos, long observedUtcMs)
        {
            if (string.IsNullOrWhiteSpace(bootId) ||
                !bootId.StartsWith("android-boot-count:", StringComparison.Ordinal) ||
                !int.TryParse(bootId.Substring("android-boot-count:".Length), out int bootCount) ||
                bootCount < 0 ||
                counter < 0 || counter >= 16_777_216 || eventElapsedNanos <= 0 ||
                observedElapsedNanos < eventElapsedNanos || observedUtcMs <= 0 ||
                observedUtcMs > 253_402_300_799_999L)
                throw new ArgumentException("Invalid native step-counter sample.");
            BootId = bootId; Counter = counter; EventElapsedNanos = eventElapsedNanos;
            ObservedElapsedNanos = observedElapsedNanos; ObservedUtcMs = observedUtcMs;
        }
        public string BootId { get; }
        public long Counter { get; }
        public long EventElapsedNanos { get; }
        public long ObservedElapsedNanos { get; }
        public long ObservedUtcMs { get; }
    }

    public sealed class CounterRead
    {
        public CounterRead(CounterAvailability availability, CounterSample? sample = null)
        {
            if ((availability == CounterAvailability.Ready) != (sample != null))
                throw new ArgumentException("A ready read must contain exactly one native sample.");
            Availability = availability; Sample = sample;
        }
        public CounterAvailability Availability { get; }
        public CounterSample? Sample { get; }
    }

    public interface IStepCounterSource
    {
        CounterAvailability Probe();
        CounterAvailability RequestPermission();
        CounterAvailability Start();
        CounterRead Read();
        void Stop();
    }

    [Serializable] public sealed class CounterCheckpoint
    {
        public string boot_id = string.Empty;
        public long counter;
        public long event_elapsed_nanos;
        public long observed_elapsed_nanos;
        public long observed_utc_ms;

        public static CounterCheckpoint From(CounterSample sample) => new CounterCheckpoint
        {
            boot_id = sample.BootId, counter = sample.Counter,
            event_elapsed_nanos = sample.EventElapsedNanos,
            observed_elapsed_nanos = sample.ObservedElapsedNanos,
            observed_utc_ms = sample.ObservedUtcMs
        };
    }

    [Serializable] public sealed class LocalStepSegment
    {
        public string segment_id = string.Empty;
        public string synthetic_carrier = string.Empty;
        public string source = MeasuredActivityStore.SourceId;
        public string phase = SegmentPhase.AwaitingBaseline.ToString();
        public string boot_id = string.Empty;
        public long start_utc_ms = -1;
        public long end_utc_ms = -1;
        public long last_success_utc_ms = -1;
        public long measured_steps;
        public long unattributed_steps;
        public string gap_reason = SegmentGapReason.None.ToString();
        public CounterCheckpoint[] checkpoints = Array.Empty<CounterCheckpoint>();
    }

    [Serializable] public sealed class LocalActivityJournal
    {
        public int schema_version = MeasuredActivityStore.LocalVersion;
        public long revision;
        public string source = MeasuredActivityStore.SourceId;
        public string active_segment_id = string.Empty;
        public string active_carrier = string.Empty;
        public LocalStepSegment[] segments = Array.Empty<LocalStepSegment>();
    }

    public sealed class CaptureResult
    {
        public CaptureResult(CaptureCode code, CounterAvailability availability,
            SegmentGapReason gapReason, LocalStepSegment? segment)
        { Code = code; Availability = availability; GapReason = gapReason; Segment = segment; }
        public CaptureCode Code { get; }
        public CounterAvailability Availability { get; }
        public SegmentGapReason GapReason { get; }
        public LocalStepSegment? Segment { get; }
    }
}
