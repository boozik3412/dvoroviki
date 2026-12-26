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
            long observedElapsedNanos, long observedUtcMs, CounterTimingProvenance? timing = null)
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
            Timing = timing;
        }
        public string BootId { get; }
        public long Counter { get; }
        public long EventElapsedNanos { get; }
        public long ObservedElapsedNanos { get; }
        public long ObservedUtcMs { get; }
        public CounterTimingProvenance? Timing { get; }
    }

    public sealed class CounterRead
    {
        public CounterRead(CounterAvailability availability, CounterSample? sample = null,
            CounterTimingProvenance? timing = null)
        {
            if ((availability == CounterAvailability.Ready) != (sample != null))
                throw new ArgumentException("A ready read must contain exactly one native sample.");
            Availability = availability; Sample = sample;
            Timing = timing ?? sample?.Timing;
        }
        public CounterAvailability Availability { get; }
        public CounterSample? Sample { get; }
        public CounterTimingProvenance? Timing { get; }
    }

    /// <summary>Immutable diagnostic scalars; never serialized into the business journal.</summary>
    public sealed class CounterTimingProvenance
    {
        public CounterTimingProvenance(string registrationId, long registrationBegin,
            long registrationConfirmed, long sequence, long? receipt, long? reportedEvent,
            bool accepted, string rejection, int sensorType, string sensorName,
            string sensorVendor, int sensorVersion, int reportingMode)
        {
            if (!Guid.TryParseExact(registrationId, "N", out _) || registrationBegin <= 0 ||
                registrationConfirmed < registrationBegin || sequence < 0 ||
                sequence == 0 && (receipt.HasValue || reportedEvent.HasValue || accepted || rejection != "None") ||
                // This source confirms registration while holding the same monitor as the callback.
                sequence > 0 && (!receipt.HasValue || receipt.Value < registrationConfirmed) ||
                accepted && (!reportedEvent.HasValue || reportedEvent.Value <= 0 ||
                    rejection != "None") ||
                sequence > 0 && !accepted && rejection == "None" ||
                rejection != "None" && rejection != "wrong_sensor" && rejection != "invalid_values" &&
                    rejection != "invalid_counter" && rejection != "invalid_clock" || sensorType != 19 ||
                sensorVersion < 0 || reportingMode < 0 || reportingMode > 3)
                throw new ArgumentException("Invalid diagnostic timing provenance.");
            RegistrationId = registrationId;
            RegistrationBeginElapsedNanos = registrationBegin;
            RegistrationConfirmedElapsedNanos = registrationConfirmed;
            CallbackSequence = sequence; CallbackReceiptElapsedNanos = receipt;
            ReportedEventElapsedNanos = reportedEvent; CallbackAccepted = accepted;
            Rejection = rejection; SensorType = sensorType;
            SensorName = Bounded(sensorName); SensorVendor = Bounded(sensorVendor);
            SensorVersion = sensorVersion; ReportingMode = reportingMode;
        }
        private static string Bounded(string text)
        {
            if (text == null || text.Length > 128) throw new ArgumentException("Sensor metadata exceeds bound.");
            foreach (char c in text) if (char.IsControl(c)) throw new ArgumentException("Sensor metadata control character.");
            return text;
        }
        public string RegistrationId { get; }
        public long RegistrationBeginElapsedNanos { get; }
        public long RegistrationConfirmedElapsedNanos { get; }
        public long CallbackSequence { get; }
        public long? CallbackReceiptElapsedNanos { get; }
        public long? ReportedEventElapsedNanos { get; }
        public bool CallbackAccepted { get; }
        public string Rejection { get; }
        public int SensorType { get; }
        public string SensorName { get; }
        public string SensorVendor { get; }
        public int SensorVersion { get; }
        public int ReportingMode { get; }
    }

    /// <summary>No mutable LocalActivityJournal/segment/checkpoint crosses the observer boundary.</summary>
    public sealed class MeasuredActivityObservation
    {
        internal MeasuredActivityObservation(string operation, string segmentId, string bootId,
            long revision, string journalSha, string phase, CaptureCode code,
            SegmentGapReason gap, int checkpointCount, CounterSample? sample,
            CounterTimingProvenance? timing, bool fresh, bool successfulFinal)
        {
            Operation = operation; SegmentId = segmentId; BootId = bootId;
            JournalRevision = revision; JournalSha256 = journalSha; Phase = phase;
            Code = code; GapReason = gap; CheckpointCount = checkpointCount;
            Sample = sample; Timing = timing; FreshRead = fresh; SuccessfulFinal = successfulFinal;
        }
        public string Operation { get; }
        public string SegmentId { get; }
        public string BootId { get; }
        public long JournalRevision { get; }
        public string JournalSha256 { get; }
        public string Phase { get; }
        public CaptureCode Code { get; }
        public SegmentGapReason GapReason { get; }
        public int CheckpointCount { get; }
        public CounterSample? Sample { get; }
        public CounterTimingProvenance? Timing { get; }
        public bool FreshRead { get; }
        public bool SuccessfulFinal { get; }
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
