#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Dvoroviki.Activity.Client;
using UnityEngine;

namespace Dvoroviki.Activity.Diagnostics
{
    // Arrays of length 0/1 express absent observations without zero-filled timestamps.
    [Serializable] public sealed class DiagnosticNativeTiming
    {
        public string registration_id = string.Empty;
        public long registration_begin_elapsed_ns;
        public long registration_confirmed_elapsed_ns;
        public long callback_sequence;
        public long[] callback_receipt_elapsed_ns = Array.Empty<long>();
        public long[] reported_event_elapsed_ns = Array.Empty<long>();
        public bool callback_accepted;
        public string rejection = "None";
        public int sensor_type;
        public string sensor_name = string.Empty;
        public string sensor_vendor = string.Empty;
        public int sensor_version;
        public int reporting_mode;

        internal static DiagnosticNativeTiming From(CounterTimingProvenance value) => new DiagnosticNativeTiming
        {
            registration_id = value.RegistrationId,
            registration_begin_elapsed_ns = value.RegistrationBeginElapsedNanos,
            registration_confirmed_elapsed_ns = value.RegistrationConfirmedElapsedNanos,
            callback_sequence = value.CallbackSequence,
            callback_receipt_elapsed_ns = value.CallbackReceiptElapsedNanos.HasValue ?
                new[] { value.CallbackReceiptElapsedNanos.Value } : Array.Empty<long>(),
            reported_event_elapsed_ns = value.ReportedEventElapsedNanos.HasValue ?
                new[] { value.ReportedEventElapsedNanos.Value } : Array.Empty<long>(),
            callback_accepted = value.CallbackAccepted, rejection = value.Rejection,
            sensor_type = value.SensorType, sensor_name = value.SensorName,
            sensor_vendor = value.SensorVendor, sensor_version = value.SensorVersion,
            reporting_mode = value.ReportingMode
        };

        internal CounterTimingProvenance Validate()
        {
            if (callback_receipt_elapsed_ns == null || callback_receipt_elapsed_ns.Length > 1 ||
                reported_event_elapsed_ns == null || reported_event_elapsed_ns.Length > 1)
                throw new InvalidDataException("Invalid optional clock fields.");
            return new CounterTimingProvenance(registration_id, registration_begin_elapsed_ns,
                registration_confirmed_elapsed_ns, callback_sequence,
                callback_receipt_elapsed_ns.Length == 0 ? (long?)null : callback_receipt_elapsed_ns[0],
                reported_event_elapsed_ns.Length == 0 ? (long?)null : reported_event_elapsed_ns[0],
                callback_accepted, rejection, sensor_type, sensor_name, sensor_vendor, sensor_version, reporting_mode);
        }
        internal static void Require(bool valid)
        { if (!valid) throw new InvalidDataException("Invalid timing provenance contract."); }
    }

    [Serializable] public sealed class DiagnosticObservation
    {
        public string operation = string.Empty;
        public string capture_code = string.Empty;
        public bool accepted_read;
        public string native_status = "NOT_OBSERVED";
        public CounterCheckpoint[] sample = Array.Empty<CounterCheckpoint>();
        public DiagnosticNativeTiming[] timing = Array.Empty<DiagnosticNativeTiming>();

        internal static DiagnosticObservation From(MeasuredActivityObservation value) => new DiagnosticObservation
        {
            operation = value.Operation, capture_code = value.Code.ToString(), accepted_read = value.FreshRead,
            native_status = value.Timing == null ? "NOT_OBSERVED" : "OBSERVED",
            sample = value.Sample == null ? Array.Empty<CounterCheckpoint>() : new[] { CounterCheckpoint.From(value.Sample) },
            timing = value.Timing == null ? Array.Empty<DiagnosticNativeTiming>() : new[] { DiagnosticNativeTiming.From(value.Timing) }
        };
    }

    [Serializable] public sealed class DiagnosticCheckpointReference
    {
        public int checkpoint_index;
        public DiagnosticObservation observation = new DiagnosticObservation();
    }

    [Serializable] public sealed class DiagnosticSegmentTiming
    {
        public string segment_id = string.Empty;
        public string boot_id = string.Empty;
        public string phase = string.Empty;
        public DiagnosticNativeTiming[] registration = Array.Empty<DiagnosticNativeTiming>();
        public long highest_callback_sequence;
        public long unobserved_callbacks;
        public DiagnosticCheckpointReference[] checkpoints = Array.Empty<DiagnosticCheckpointReference>();
        public DiagnosticObservation[] last_observation = Array.Empty<DiagnosticObservation>();
        public DiagnosticObservation[] last_successful_read = Array.Empty<DiagnosticObservation>();
        public string final_status = "MISSING";
        public DiagnosticObservation[] final_observation = Array.Empty<DiagnosticObservation>();
    }

    [Serializable] public sealed class DiagnosticTimingDocument
    {
        public int local_provenance_schema_version = 1;
        public long journal_revision;
        public string journal_sha256 = string.Empty;
        public bool observation_failure;
        public DiagnosticSegmentTiming[] segments = Array.Empty<DiagnosticSegmentTiming>();
    }

    [Serializable] public sealed class DiagnosticTimingSnapshot
    {
        public string status = "MISSING";
        public string reason = "NO_SIDECAR";
        public DiagnosticTimingDocument[] sidecar = Array.Empty<DiagnosticTimingDocument>();
    }

    /// <summary>Supplementary bounded file; never atomic with or authoritative over journal1.</summary>
    public sealed class MeasuredActivityTimingProvenance
    {
        public const int MaxBytes = 1_048_576;
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
        private readonly MeasuredActivityStore store;
        public bool Failed { get; private set; }
        public string PathName => Path.Combine(store.Root, "measured-timing.local-v1.json");

        public MeasuredActivityTimingProvenance(MeasuredActivityStore store)
        { this.store = store ?? throw new ArgumentNullException(nameof(store)); }

        public void Observe(MeasuredActivityObservation value)
        {
            try { SaveObservation(value); }
            catch (Exception) { Failed = true; throw; }
        }

        private void SaveObservation(MeasuredActivityObservation value)
        {
            LocalActivityJournal journal = store.Load();
            DiagnosticNativeTiming.Require(value.JournalRevision == journal.revision &&
                value.JournalSha256 == JournalSha(journal));
            MeasuredActivityDiagnosticsExport.VerifyNoReparse(PathName);
            DiagnosticTimingDocument document = File.Exists(PathName) ? ReadFile() : new DiagnosticTimingDocument();
            DiagnosticNativeTiming.Require(document.journal_revision <= journal.revision);
            long expectedAdvance = value.SuccessfulFinal ? 2 :
                value.FreshRead || value.Code == CaptureCode.Gap ||
                value.Operation == "Start" && value.Code == CaptureCode.AwaitingBaseline ? 1 : 0;
            if (document.journal_revision != journal.revision - expectedAdvance ||
                document.journal_revision == journal.revision && document.journal_sha256 != value.JournalSha256)
                document.observation_failure = true;
            DiagnosticSegmentTiming? segment = Array.Find(document.segments, x => x.segment_id == value.SegmentId);
            if (segment == null)
            {
                segment = new DiagnosticSegmentTiming { segment_id = value.SegmentId };
                var items = new List<DiagnosticSegmentTiming>(document.segments) { segment };
                DiagnosticNativeTiming.Require(items.Count <= 128);
                document.segments = items.ToArray();
            }
            segment.boot_id = value.BootId;
            segment.phase = value.Phase;
            DiagnosticObservation observation = DiagnosticObservation.From(value);
            segment.last_observation = new[] { observation };
            if (value.Timing != null)
            {
                if (segment.registration.Length == 0) segment.registration = observation.timing;
                DiagnosticNativeTiming.Require(segment.registration[0].registration_id == value.Timing.RegistrationId);
                long sequence = value.Timing.CallbackSequence;
                DiagnosticNativeTiming.Require(sequence >= segment.highest_callback_sequence);
                if (sequence > segment.highest_callback_sequence)
                    segment.unobserved_callbacks += sequence - segment.highest_callback_sequence - 1;
                segment.highest_callback_sequence = sequence;
            }
            if (value.FreshRead)
            {
                segment.last_successful_read = new[] { observation };
                LocalStepSegment business = Array.Find(journal.segments, x => x.segment_id == value.SegmentId)!;
                if (business == null || value.Sample == null) throw new InvalidDataException("Missing accepted business sample.");
                int index = value.CheckpointCount - 1;
                // Finish may append a real checkpoint in its internal Read. Cached Finish does not.
                if (index >= 0 && Same(business.checkpoints[index], observation.sample[0]) &&
                    !Array.Exists(segment.checkpoints, x => x.checkpoint_index == index))
                {
                    var points = new List<DiagnosticCheckpointReference>(segment.checkpoints)
                    { new DiagnosticCheckpointReference { checkpoint_index = index, observation = observation } };
                    DiagnosticNativeTiming.Require(points.Count <= 512);
                    segment.checkpoints = points.ToArray();
                }
            }
            segment.final_status = value.SuccessfulFinal ? "OBSERVED_FINISH_READ" :
                value.GapReason == SegmentGapReason.ProcessRestartUnproven ? "UNPROVEN_RESTART" :
                value.Phase == "Gap" ? "GAP" : segment.final_status;
            if (value.SuccessfulFinal) segment.final_observation = new[] { observation };
            document.journal_revision = journal.revision;
            document.journal_sha256 = value.JournalSha256;
            document.observation_failure |= Failed;
            Validate(document);
            string json = JsonUtility.ToJson(document);
            byte[] bytes = Utf8.GetBytes(json);
            if (bytes.Length > MaxBytes) throw new InvalidDataException("Timing sidecar exceeds 1 MiB.");
            string temp = PathName + "." + Guid.NewGuid().ToString("N") + ".tmp";
            MeasuredActivityDiagnosticsExport.VerifyNoReparse(temp);
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            { stream.Write(bytes, 0, bytes.Length); stream.Flush(true); }
            DiagnosticNativeTiming.Require(File.ReadAllBytes(temp).SequenceEqual(bytes));
            MeasuredActivityDiagnosticsExport.VerifyNoReparse(PathName);
            if (File.Exists(PathName)) File.Replace(temp, PathName, null);
            else File.Move(temp, PathName);
            DiagnosticNativeTiming.Require(File.ReadAllBytes(PathName).SequenceEqual(bytes));
        }

        public DiagnosticTimingSnapshot Snapshot(LocalActivityJournal journal, bool observerFailed = false)
        {
            try
            {
                MeasuredActivityDiagnosticsExport.VerifyNoReparse(PathName);
                if (!File.Exists(PathName)) return new DiagnosticTimingSnapshot
                { status = Failed || observerFailed ? "PARTIAL" : "MISSING",
                    reason = Failed || observerFailed ? "OBSERVER_FAILURE" : "NO_SIDECAR" };
                DiagnosticTimingDocument document = ReadFile();
                string reason = BindingReason(document, journal);
                if (Failed || observerFailed || document.observation_failure) reason = "OBSERVER_FAILURE";
                return new DiagnosticTimingSnapshot { status = reason == "MATCHED" ? "COMPLETE" : "PARTIAL",
                    reason = reason, sidecar = new[] { document } };
            }
            catch (Exception) { return new DiagnosticTimingSnapshot { status = "PARTIAL", reason = "INVALID_SIDECAR" }; }
        }

        private DiagnosticTimingDocument ReadFile()
        {
            using var stream = new FileStream(PathName, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (stream.Length <= 0 || stream.Length > MaxBytes) throw new InvalidDataException("Invalid sidecar size.");
            byte[] bytes = new byte[(int)stream.Length];
            int count = 0;
            while (count < bytes.Length)
            {
                int read = stream.Read(bytes, count, bytes.Length - count);
                if (read == 0) throw new EndOfStreamException();
                count += read;
            }
            var document = StrictRead<DiagnosticTimingDocument>(Utf8.GetString(bytes), MaxBytes);
            Validate(document);
            return document;
        }

        public static string JournalSha(LocalActivityJournal journal)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(Utf8.GetBytes(JsonUtility.ToJson(journal))))
                .Replace("-", "").ToLowerInvariant();
        }

        // Same strict round-trip rule as journal1, permitting only presentation whitespace.
        // Unknown/missing/duplicate fields and alternate scalar encodings cannot disappear unnoticed.
        public static T StrictRead<T>(string json, int maxBytes) where T : class
        {
            if (json == null || Utf8.GetByteCount(json) > maxBytes) throw new InvalidDataException("JSON size limit.");
            T result = JsonUtility.FromJson<T>(json);
            if (result == null || Compact(json) != JsonUtility.ToJson(result))
                throw new InvalidDataException("Unknown, duplicate, missing or noncanonical JSON fields.");
            return result;
        }

        private static string Compact(string json)
        {
            var text = new StringBuilder(json.Length);
            bool quoted = false, escaped = false;
            foreach (char c in json)
            {
                if (quoted)
                {
                    text.Append(c);
                    if (escaped) escaped = false;
                    else if (c == '\\') escaped = true;
                    else if (c == '"') quoted = false;
                }
                else if (c == '"') { quoted = true; text.Append(c); }
                else if (c != ' ' && c != '\r' && c != '\n' && c != '\t') text.Append(c);
            }
            if (quoted || escaped) throw new InvalidDataException("Unclosed JSON string.");
            return text.ToString();
        }

        internal static void Validate(DiagnosticTimingDocument document)
        {
            if (!(document.local_provenance_schema_version == 1 &&
                document.journal_revision >= 0 && document.journal_sha256 != null &&
                document.journal_sha256.Length == 64 && document.journal_sha256.All(c =>
                    c >= '0' && c <= '9' || c >= 'a' && c <= 'f') &&
                document.segments != null && document.segments.Length <= 128))
                throw new InvalidDataException("Invalid timing document.");
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (DiagnosticSegmentTiming segment in document.segments)
            {
                if (!(segment != null && Guid.TryParseExact(segment.segment_id, "N", out _) &&
                    ids.Add(segment.segment_id) && segment.boot_id != null &&
                    Enum.TryParse(segment.phase, out SegmentPhase phase) && Enum.IsDefined(typeof(SegmentPhase), phase) && phase.ToString() == segment.phase &&
                    segment.registration != null && segment.registration.Length <= 1 &&
                    segment.highest_callback_sequence >= 0 && segment.unobserved_callbacks >= 0 &&
                    segment.unobserved_callbacks <= segment.highest_callback_sequence &&
                    segment.checkpoints != null && segment.checkpoints.Length <= 512 &&
                    segment.last_observation != null && segment.last_observation.Length <= 1 &&
                    segment.last_successful_read != null && segment.last_successful_read.Length <= 1 &&
                    segment.final_observation != null && segment.final_observation.Length <= 1 &&
                    (segment.final_status == "MISSING" || segment.final_status == "OBSERVED_FINISH_READ" ||
                     segment.final_status == "GAP" || segment.final_status == "UNPROVEN_RESTART")))
                    throw new InvalidDataException("Invalid timing segment.");
                foreach (DiagnosticNativeTiming timing in segment.registration) timing.Validate();
                int previous = -1;
                foreach (DiagnosticCheckpointReference point in segment.checkpoints)
                {
                    if (point == null || point.checkpoint_index <= previous || point.checkpoint_index >= 512)
                        throw new InvalidDataException("Invalid diagnostic checkpoint index.");
                    previous = point.checkpoint_index;
                    ValidateObservation(point.observation, segment);
                    DiagnosticNativeTiming.Require(point.observation.accepted_read);
                }
                foreach (var observation in segment.last_observation) ValidateObservation(observation, segment);
                foreach (var observation in segment.last_successful_read)
                { ValidateObservation(observation, segment); DiagnosticNativeTiming.Require(observation.accepted_read); }
                DiagnosticNativeTiming.Require((segment.final_status == "OBSERVED_FINISH_READ") == (segment.final_observation.Length == 1));
                foreach (var observation in segment.final_observation)
                {
                    ValidateObservation(observation, segment);
                    DiagnosticNativeTiming.Require(segment.phase == "Completed" && observation.operation == "Finish" &&
                        observation.capture_code == "Completed" && observation.accepted_read);
                }
            }
        }

        private static void ValidateObservation(DiagnosticObservation observation, DiagnosticSegmentTiming segment)
        {
            if (!(observation != null &&
                (observation.operation == "Start" || observation.operation == "Read" ||
                 observation.operation == "Finish" || observation.operation == "Restart") &&
                Enum.TryParse(observation.capture_code, out CaptureCode code) && Enum.IsDefined(typeof(CaptureCode), code) && code.ToString() == observation.capture_code &&
                observation.sample != null && observation.sample.Length <= 1 &&
                observation.timing != null && observation.timing.Length <= 1 &&
                observation.native_status == (observation.timing.Length == 0 ? "NOT_OBSERVED" : "OBSERVED") &&
                (!observation.accepted_read || observation.sample.Length == 1)))
                throw new InvalidDataException("Invalid diagnostic observation.");
            foreach (CounterCheckpoint sample in observation.sample)
            {
                _ = new CounterSample(sample.boot_id, sample.counter, sample.event_elapsed_nanos,
                    sample.observed_elapsed_nanos, sample.observed_utc_ms);
                if (observation.accepted_read) DiagnosticNativeTiming.Require(sample.boot_id == segment.boot_id);
            }
            foreach (DiagnosticNativeTiming timing in observation.timing)
            {
                timing.Validate();
                DiagnosticNativeTiming.Require(segment.registration.Length == 1 &&
                    SameRegistration(segment.registration[0], timing) && timing.callback_sequence <= segment.highest_callback_sequence);
                if (observation.accepted_read)
                {
                    CounterCheckpoint sample = observation.sample[0];
                    DiagnosticNativeTiming.Require(timing.callback_accepted && timing.reported_event_elapsed_ns[0] == sample.event_elapsed_nanos &&
                        timing.callback_receipt_elapsed_ns[0] <= sample.observed_elapsed_nanos &&
                        timing.registration_confirmed_elapsed_ns <= sample.observed_elapsed_nanos);
                }
            }
        }

        private static bool SameRegistration(DiagnosticNativeTiming left, DiagnosticNativeTiming right) =>
            left.registration_id == right.registration_id && left.registration_begin_elapsed_ns == right.registration_begin_elapsed_ns &&
            left.registration_confirmed_elapsed_ns == right.registration_confirmed_elapsed_ns && left.sensor_type == right.sensor_type &&
            left.sensor_name == right.sensor_name && left.sensor_vendor == right.sensor_vendor &&
            left.sensor_version == right.sensor_version && left.reporting_mode == right.reporting_mode;

        internal static string BindingReason(DiagnosticTimingDocument document, LocalActivityJournal journal)
        {
            if (document.journal_revision != journal.revision || document.journal_sha256 != JournalSha(journal)) return "JOURNAL_MISMATCH";
            if (document.segments.Length != journal.segments.Length) return "MISSING_SEGMENTS";
            foreach (DiagnosticSegmentTiming segment in document.segments)
            {
                LocalStepSegment? business = Array.Find(journal.segments, x => x.segment_id == segment.segment_id);
                if (business == null || business.boot_id != segment.boot_id || business.phase != segment.phase) return "SEGMENT_MISMATCH";
                if (segment.registration.Length != 1) return "NOT_OBSERVED";
                if (segment.checkpoints.Length != business.checkpoints.Length) return "MISSING_CHECKPOINTS";
                for (int i = 0; i < segment.checkpoints.Length; i++)
                {
                    var point = segment.checkpoints[i];
                    if (point.checkpoint_index != i || point.observation.sample.Length != 1 ||
                        !Same(point.observation.sample[0], business.checkpoints[i])) return "CHECKPOINT_MISMATCH";
                    if (point.observation.timing.Length != 1) return "NOT_OBSERVED";
                }
                if (business.checkpoints.Length > 0)
                {
                    if (segment.last_successful_read.Length != 1) return "MISSING_LAST_READ";
                    var last = segment.last_successful_read[0];
                    if (last.timing.Length != 1) return "NOT_OBSERVED";
                    var point = last.sample[0];
                    var checkpoint = business.checkpoints[business.checkpoints.Length - 1];
                    if (point.observed_utc_ms != business.last_success_utc_ms || point.counter != checkpoint.counter ||
                        point.event_elapsed_nanos != checkpoint.event_elapsed_nanos ||
                        point.observed_elapsed_nanos < checkpoint.observed_elapsed_nanos) return "LAST_READ_MISMATCH";
                }
                if (business.phase == "Completed")
                {
                    if (segment.final_status != "OBSERVED_FINISH_READ") return "MISSING_FINAL";
                    if (segment.final_observation[0].timing.Length != 1) return "NOT_OBSERVED";
                    if (JsonUtility.ToJson(segment.final_observation[0]) != JsonUtility.ToJson(segment.last_successful_read[0])) return "FINAL_MISMATCH";
                }
                else if (segment.final_observation.Length != 0) return "FINAL_MISMATCH";
            }
            return document.observation_failure ? "OBSERVER_FAILURE" : "MATCHED";
        }

        private static bool Same(CounterCheckpoint a, CounterCheckpoint b) => a.boot_id == b.boot_id &&
            a.counter == b.counter && a.event_elapsed_nanos == b.event_elapsed_nanos &&
            a.observed_elapsed_nanos == b.observed_elapsed_nanos && a.observed_utc_ms == b.observed_utc_ms;
    }
}
