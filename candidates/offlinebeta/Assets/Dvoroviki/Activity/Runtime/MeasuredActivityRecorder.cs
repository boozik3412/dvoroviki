#nullable enable
using System;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace Dvoroviki.Activity.Client
{
    /// <summary>Conservative local sensor interval; never awards steps or acts as an online lease.</summary>
    public sealed class MeasuredActivityRecorder
    {
        public const long MaxObservedGapNanos = 300_000_000_000L; // A 5-minute checkpoint, not a background promise.
        private const long MaxUtcDriftMs = 120_000L;
        private readonly IStepCounterSource source;
        private readonly MeasuredActivityStore store;
        private readonly LocalActivityJournal journal;
        private bool faulted;
        private bool restoredUnprovenActive;
        private long lastObservedElapsedNanos = -1;
        private long lastObservedUtcMs = -1;
        private bool lastReadWasFresh;
        private readonly Action<MeasuredActivityObservation>? observer;
        private CounterRead? observedRead;
        private bool notifyingObserver;
        public bool DiagnosticObserverFailed { get; private set; }

        public MeasuredActivityRecorder(IStepCounterSource source, MeasuredActivityStore store,
            Action<MeasuredActivityObservation>? observer = null)
        {
            this.source = source ?? throw new ArgumentNullException(nameof(source));
            this.store = store ?? throw new ArgumentNullException(nameof(store));
            this.observer = observer;
            journal = store.Load(); // Prior registration is never assumed to survive process restart.
            restoredUnprovenActive = journal.active_segment_id.Length > 0;
        }

        public bool HasUnclosedPriorSegment => restoredUnprovenActive;
        public LocalActivityJournal ReadJournal() => store.Load();
        public CounterAvailability Capability() => source.Probe();
        public CounterAvailability RequestPermission() => source.RequestPermission();

        public CaptureResult Start(SyntheticCarrier carrier) => Observe("Start", () => StartCore(carrier));
        public CaptureResult Read() => Observe("Read", ReadCore);
        public CaptureResult Finish() => Observe("Finish", FinishCore);
        public CaptureResult CloseUnprovenAfterRestart() => Observe("Restart", CloseUnprovenCore);

        private CaptureResult StartCore(SyntheticCarrier carrier)
        {
            RequireHealthy();
            if (!Enum.IsDefined(typeof(SyntheticCarrier), carrier))
                throw new ArgumentOutOfRangeException(nameof(carrier));
            if (journal.active_segment_id.Length != 0)
                return Result(CaptureCode.CarrierBusy, CounterAvailability.Ready,
                    SegmentGapReason.None, Active());
            LocalActivityJournal current = store.Load();
            if (current.revision != journal.revision)
            {
                if (current.active_segment_id.Length != 0)
                    return Result(CaptureCode.CarrierBusy, CounterAvailability.Ready,
                        SegmentGapReason.None, null);
                throw new InvalidOperationException("Recreate a stale local activity recorder.");
            }
            CounterAvailability capability = source.Probe();
            if (capability != CounterAvailability.Ready)
                return Result(CaptureCode.CapabilityUnavailable, capability,
                    SegmentGapReason.None, null);
            capability = source.Start();
            if (capability != CounterAvailability.Ready)
                return Result(CaptureCode.CapabilityUnavailable, capability,
                    SegmentGapReason.None, null);
            var segment = new LocalStepSegment
            {
                segment_id = Guid.NewGuid().ToString("N"),
                synthetic_carrier = carrier.ToString(),
                phase = SegmentPhase.AwaitingBaseline.ToString()
            };
            LocalStepSegment[] old = journal.segments;
            var next = new LocalStepSegment[old.Length + 1];
            Array.Copy(old, next, old.Length); next[old.Length] = segment;
            journal.segments = next;
            journal.active_segment_id = segment.segment_id;
            journal.active_carrier = segment.synthetic_carrier;
            Persist(); // On failure Persist reloads the only proven disk state and faults this instance.
            lastObservedElapsedNanos = -1;
            lastObservedUtcMs = -1;
            lastReadWasFresh = false;
            return Result(CaptureCode.AwaitingBaseline, CounterAvailability.Ready,
                SegmentGapReason.None, segment);
        }

        private CaptureResult ReadCore()
        {
            RequireHealthy();
            lastReadWasFresh = false;
            if (restoredUnprovenActive)
                return Result(CaptureCode.InterruptedPriorCapture, CounterAvailability.Ready,
                    SegmentGapReason.ProcessRestartUnproven, Active());
            LocalStepSegment? segment = Active();
            if (segment == null)
                return Result(CaptureCode.NoActive, CounterAvailability.Ready,
                    SegmentGapReason.None, null);
            CounterRead read = source.Read();
            observedRead = read;
            if (read.Availability == CounterAvailability.AwaitingEvent)
            {
                if (segment.phase == SegmentPhase.AwaitingBaseline.ToString())
                    return Result(CaptureCode.AwaitingBaseline, read.Availability,
                        SegmentGapReason.None, segment);
                return CloseGap(segment, SegmentGapReason.UnknownInterval, 0, read.Availability);
            }
            if (read.Availability != CounterAvailability.Ready || read.Sample == null)
                return CloseGap(segment, GapFor(read.Availability), 0, read.Availability);
            CounterSample sample = read.Sample;
            if (segment.phase == SegmentPhase.AwaitingBaseline.ToString())
            {
                segment.boot_id = sample.BootId;
                segment.start_utc_ms = sample.ObservedUtcMs;
                segment.last_success_utc_ms = sample.ObservedUtcMs;
                segment.checkpoints = new[] { CounterCheckpoint.From(sample) };
                segment.phase = SegmentPhase.Measuring.ToString();
                Persist();
                lastObservedElapsedNanos = sample.ObservedElapsedNanos;
                lastObservedUtcMs = sample.ObservedUtcMs;
                lastReadWasFresh = true;
                return Result(CaptureCode.BaselineStored, CounterAvailability.Ready,
                    SegmentGapReason.None, segment);
            }
            CounterCheckpoint last = segment.checkpoints[segment.checkpoints.Length - 1];
            if (sample.BootId != segment.boot_id)
                return CloseGap(segment, SegmentGapReason.BootChanged, 0, CounterAvailability.Ready);
            if (sample.Counter < last.counter)
                return CloseGap(segment, SegmentGapReason.CounterRegressed, 0, CounterAvailability.Ready);
            if (sample.EventElapsedNanos < last.event_elapsed_nanos ||
                sample.Counter > last.counter && sample.EventElapsedNanos <= last.event_elapsed_nanos)
                return CloseGap(segment, SegmentGapReason.EventTimeRegressed, 0, CounterAvailability.Ready);
            bool sameSensorEvent = sample.Counter == last.counter &&
                sample.EventElapsedNanos == last.event_elapsed_nanos;
            if (lastObservedElapsedNanos < 0 || lastObservedUtcMs < 0)
                return CloseGap(segment, SegmentGapReason.UnknownInterval, 0,
                    CounterAvailability.Ready);
            if (sample.ObservedElapsedNanos == lastObservedElapsedNanos &&
                sample.ObservedUtcMs == lastObservedUtcMs && sameSensorEvent)
                return Result(CaptureCode.NoNewReading, CounterAvailability.Ready,
                    SegmentGapReason.None, segment);
            if (sample.ObservedElapsedNanos <= lastObservedElapsedNanos)
                return CloseGap(segment, SegmentGapReason.EventTimeRegressed, 0,
                    CounterAvailability.Ready);
            long delta = sample.Counter - last.counter;
            long elapsedNanos = sample.ObservedElapsedNanos - lastObservedElapsedNanos;
            if (elapsedNanos > MaxObservedGapNanos)
                return CloseGap(segment, SegmentGapReason.UnknownInterval, delta,
                    CounterAvailability.Ready);
            long elapsedMs = elapsedNanos / 1_000_000L;
            long utcMs = sample.ObservedUtcMs - lastObservedUtcMs;
            if (utcMs < 0 || utcMs > elapsedMs + MaxUtcDriftMs ||
                utcMs + MaxUtcDriftMs < elapsedMs)
                return CloseGap(segment, SegmentGapReason.UtcClockChanged, delta,
                    CounterAvailability.Ready);
            if (DateTimeOffset.FromUnixTimeMilliseconds(sample.ObservedUtcMs).UtcDateTime.Date !=
                DateTimeOffset.FromUnixTimeMilliseconds(lastObservedUtcMs).UtcDateTime.Date)
                return CloseGap(segment, SegmentGapReason.UtcBoundaryAmbiguous, delta,
                    CounterAvailability.Ready);
            if (sameSensorEvent)
            {
                segment.last_success_utc_ms = sample.ObservedUtcMs;
                Persist(); // Save the last observation, not an invented new sensor event.
                lastObservedElapsedNanos = sample.ObservedElapsedNanos;
                lastObservedUtcMs = sample.ObservedUtcMs;
                lastReadWasFresh = true;
                return Result(CaptureCode.NoNewReading, CounterAvailability.Ready,
                    SegmentGapReason.None, segment);
            }
            // Cached observations may advance lastObservedElapsedNanos without moving
            // the recorded interval's start. Reject only a positive event known to
            // precede that original baseline observation, not an arbitrary event age.
            if (delta > 0 && sample.EventElapsedNanos < segment.checkpoints[0].observed_elapsed_nanos)
                return CloseGap(segment, SegmentGapReason.UnknownInterval, delta,
                    CounterAvailability.Ready);
            if (segment.checkpoints.Length >= 512)
                return CloseGap(segment, SegmentGapReason.StorageCapacity, delta,
                    CounterAvailability.Ready);
            var points = new CounterCheckpoint[segment.checkpoints.Length + 1];
            Array.Copy(segment.checkpoints, points, segment.checkpoints.Length);
            points[points.Length - 1] = CounterCheckpoint.From(sample);
            segment.checkpoints = points;
            segment.measured_steps += delta;
            segment.last_success_utc_ms = sample.ObservedUtcMs;
            Persist();
            lastObservedElapsedNanos = sample.ObservedElapsedNanos;
            lastObservedUtcMs = sample.ObservedUtcMs;
            lastReadWasFresh = true;
            return Result(CaptureCode.ReadingStored, CounterAvailability.Ready,
                SegmentGapReason.None, segment);
        }

        private CaptureResult FinishCore()
        {
            RequireHealthy();
            if (restoredUnprovenActive) return CloseUnprovenCore();
            LocalStepSegment? segment = Active();
            if (segment == null)
                return Result(CaptureCode.NoActive, CounterAvailability.Ready,
                    SegmentGapReason.None, null);
            if (segment.phase == SegmentPhase.AwaitingBaseline.ToString())
                return CloseGap(segment, SegmentGapReason.MissingBaseline, 0,
                    CounterAvailability.AwaitingEvent);
            CaptureResult finalRead = ReadCore();
            if (finalRead.Code == CaptureCode.Gap) return finalRead;
            segment = Active();
            if (segment == null) return finalRead;
            if (finalRead.Code != CaptureCode.ReadingStored &&
                (finalRead.Code != CaptureCode.NoNewReading || !lastReadWasFresh))
                return CloseGap(segment, SegmentGapReason.UnknownInterval, 0,
                    finalRead.Availability);
            segment.phase = SegmentPhase.Completed.ToString();
            segment.end_utc_ms = segment.last_success_utc_ms;
            journal.active_segment_id = string.Empty;
            journal.active_carrier = string.Empty;
            try { Persist(); }
            finally { source.Stop(); }
            return Result(CaptureCode.Completed, CounterAvailability.Ready,
                SegmentGapReason.None, segment);
        }

        private CaptureResult CloseUnprovenCore()
        {
            RequireHealthy();
            if (!restoredUnprovenActive)
                throw new InvalidOperationException("No prior unproven registration to close.");
            LocalStepSegment? segment = Active();
            if (segment == null)
                return Result(CaptureCode.NoActive, CounterAvailability.Ready,
                    SegmentGapReason.None, null);
            CaptureResult closed = CloseGap(segment, SegmentGapReason.ProcessRestartUnproven, 0,
                CounterAvailability.Ready);
            restoredUnprovenActive = false;
            return closed;
        }

        private CaptureResult CloseGap(LocalStepSegment segment, SegmentGapReason reason,
            long unattributed, CounterAvailability availability)
        {
            segment.phase = SegmentPhase.Gap.ToString();
            segment.gap_reason = reason.ToString();
            segment.end_utc_ms = segment.last_success_utc_ms;
            segment.unattributed_steps = unattributed;
            journal.active_segment_id = string.Empty;
            journal.active_carrier = string.Empty;
            try { Persist(); }
            finally { source.Stop(); }
            return Result(CaptureCode.Gap, availability, reason, segment);
        }

        private LocalStepSegment? Active()
        {
            if (journal.active_segment_id.Length == 0) return null;
            foreach (LocalStepSegment segment in journal.segments)
                if (segment.segment_id == journal.active_segment_id) return segment;
            throw new InvalidOperationException("Validated active segment is missing.");
        }

        private void Persist()
        {
            long previous = journal.revision;
            journal.revision = checked(previous + 1);
            try { store.Save(journal); }
            catch
            {
                faulted = true;
                try
                {
                    LocalActivityJournal proven = store.Load();
                    journal.schema_version = proven.schema_version;
                    journal.revision = proven.revision;
                    journal.source = proven.source;
                    journal.active_segment_id = proven.active_segment_id;
                    journal.active_carrier = proven.active_carrier;
                    journal.segments = proven.segments;
                    restoredUnprovenActive = proven.active_segment_id.Length > 0;
                }
                catch { journal.revision = previous; }
                try { source.Stop(); } catch { /* Preserve the original write failure. */ }
                throw;
            }
        }

        private void RequireHealthy()
        {
            if (faulted) throw new InvalidOperationException("Recreate recorder after a failed local write.");
        }

        private CaptureResult Observe(string operation, Func<CaptureResult> capture)
        {
            if (notifyingObserver) throw new InvalidOperationException("Diagnostic observer cannot reenter capture.");
            observedRead = null;
            // A failed Persist throws before this seam; no success can be published for it.
            CaptureResult result = capture();
            if (observer == null || result.Segment == null) return result;
            try
            {
                notifyingObserver = true;
                string sha;
                using (var hash = SHA256.Create())
                    sha = BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(
                        JsonUtility.ToJson(journal)))).Replace("-", "").ToLowerInvariant();
                LocalStepSegment segment = result.Segment;
                bool fresh = observedRead?.Sample != null && lastReadWasFresh &&
                    (result.Code == CaptureCode.BaselineStored || result.Code == CaptureCode.ReadingStored ||
                     result.Code == CaptureCode.NoNewReading || result.Code == CaptureCode.Completed);
                observer(new MeasuredActivityObservation(operation, segment.segment_id, segment.boot_id,
                    journal.revision, sha, segment.phase, result.Code, result.GapReason,
                    segment.checkpoints.Length, observedRead?.Sample, observedRead?.Timing, fresh,
                    operation == "Finish" && result.Code == CaptureCode.Completed && fresh));
            }
            catch (Exception) { DiagnosticObserverFailed = true; }
            finally { notifyingObserver = false; }
            return result;
        }

        private static SegmentGapReason GapFor(CounterAvailability availability)
        {
            switch (availability)
            {
                case CounterAvailability.PermissionRequired: return SegmentGapReason.PermissionLost;
                case CounterAvailability.SensorUnavailable: return SegmentGapReason.SensorUnavailable;
                case CounterAvailability.BootUnavailable: return SegmentGapReason.BootUnavailable;
                default: return SegmentGapReason.NativeFailure;
            }
        }

        private static CaptureResult Result(CaptureCode code, CounterAvailability availability,
            SegmentGapReason gap, LocalStepSegment? segment) => new CaptureResult(code, availability,
            gap, segment == null ? null : JsonUtility.FromJson<LocalStepSegment>(JsonUtility.ToJson(segment)));
    }
}
