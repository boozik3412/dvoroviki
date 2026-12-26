#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Security;
using System.Text;
using UnityEngine;

namespace Dvoroviki.Activity.Client
{
    /// <summary>One synthetic-carrier journal on this device; not a server lease or reward ledger.</summary>
    public sealed class MeasuredActivityStore
    {
        public const int LocalVersion = 1;
        public const string SourceId = "android.step_counter";
        private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);
        private static readonly object Gate = new object();
        private readonly string root;
#if UNITY_EDITOR
        // Editor-only fault seam; no test writer or fallback is compiled into Android Player.
        private Action<string>? faultHook;
#endif

        public MeasuredActivityStore(string absoluteRoot)
        {
            if (string.IsNullOrWhiteSpace(absoluteRoot) || !Path.IsPathFullyQualified(absoluteRoot))
                throw new ArgumentException("Qualified local root required.", nameof(absoluteRoot));
            root = Path.GetFullPath(absoluteRoot);
            if (string.Equals(root, Path.GetPathRoot(root), StringComparison.OrdinalIgnoreCase))
                throw new SecurityException("Filesystem root cannot own a journal.");
            VerifyNoReparse(root);
        }

        public string Root => root;
        public string JournalPath => Path.Combine(root, "measured-segments.local-v1.json");

        public LocalActivityJournal Load()
        { lock (Gate) return LoadCore(); }

        private LocalActivityJournal LoadCore() => LoadCoreAt(JournalPath, true);

        private LocalActivityJournal LoadCoreAt(string path, bool allowMissing)
        {
            VerifyNoReparse(path);
            if (!File.Exists(path))
            {
                if (allowMissing) return new LocalActivityJournal();
                throw new InvalidDataException("Expected local activity journal is missing.");
            }
            FileInfo file = new FileInfo(path);
            if (file.Length <= 0 || file.Length > 1_048_576)
                throw new InvalidDataException("Local activity journal size is invalid.");
            string json;
            try { json = StrictUtf8.GetString(File.ReadAllBytes(path)); }
            catch (DecoderFallbackException error)
            { throw new InvalidDataException("Local activity journal UTF-8 is invalid.", error); }
            LocalActivityJournal? journal;
            try { journal = JsonUtility.FromJson<LocalActivityJournal>(json); }
            catch (ArgumentException error)
            { throw new InvalidDataException("Local activity journal JSON is invalid.", error); }
            if (journal == null || !string.Equals(JsonUtility.ToJson(journal), json, StringComparison.Ordinal))
                throw new InvalidDataException("Local activity journal has unknown, incomplete or duplicate fields.");
            Validate(journal);
            return journal;
        }

        public void Save(LocalActivityJournal journal)
        {
            lock (Gate)
            {
                Validate(journal);
                VerifyNoReparse(root);
                LocalActivityJournal current = LoadCore(); // Corrupt bytes are never overwritten.
                if (journal.revision != checked(current.revision + 1))
                    throw new InvalidOperationException("Stale local activity journal revision.");
                Directory.CreateDirectory(root);
                VerifyNoReparse(JournalPath);
                bool replacing = File.Exists(JournalPath);
                // Never pass an existing (possibly foreign) backup to File.Replace.
                string backup = replacing ? Path.Combine(root, "measured-segments.local-v1." +
                    Guid.NewGuid().ToString("N") + ".previous.json") : string.Empty;
                if (replacing)
                {
                    VerifyNoReparse(backup);
                    if (File.Exists(backup) || Directory.Exists(backup))
                        throw new IOException("Fresh activity recovery path required.");
                }
                byte[] bytes = StrictUtf8.GetBytes(JsonUtility.ToJson(journal));
                if (bytes.Length > 1_048_576)
                    throw new InvalidDataException("Local activity journal is too large.");
                byte[]? oldBytes = replacing ? File.ReadAllBytes(JournalPath) : null;
                string temp = Path.Combine(root, "measured-segments.local-v1." +
                    Guid.NewGuid().ToString("N") + ".tmp");
                VerifyNoReparse(temp);
                using (var stream = new FileStream(temp, FileMode.CreateNew,
                    FileAccess.Write, FileShare.None))
                {
                    stream.Write(bytes, 0, bytes.Length);
                    Fault("AfterWriteBeforeFlush");
                    stream.Flush(true);
                }
                if (!EqualBytes(bytes, File.ReadAllBytes(temp)) ||
                    LoadCoreAt(temp, false).revision != journal.revision)
                    throw new InvalidDataException("Flushed activity journal temp differs from requested revision.");
                Fault("AfterFlushBeforePublish");
                VerifyNoReparse(JournalPath);
                if (replacing)
                {
                    VerifyNoReparse(backup);
                    if (File.Exists(backup) || Directory.Exists(backup))
                        throw new IOException("Recovery path became occupied before publish.");
                }
                Fault("BeforeAtomicPublish");
                if (replacing)
                    File.Replace(temp, JournalPath, backup);
                else
                    File.Move(temp, JournalPath);
                Fault("AfterAtomicPublishBeforeVerify");
                if (!EqualBytes(bytes, File.ReadAllBytes(JournalPath)) ||
                    LoadCore().revision != journal.revision ||
                    replacing && (oldBytes == null ||
                        !EqualBytes(oldBytes, File.ReadAllBytes(backup))))
                    throw new InvalidDataException("Published activity journal or previous version differs.");
            }
        }

        private static bool EqualBytes(byte[] expected, byte[] actual)
        {
            if (expected.Length != actual.Length) return false;
            for (int i = 0; i < expected.Length; i++)
                if (expected[i] != actual[i]) return false;
            return true;
        }

        private void Fault(string point)
        {
#if UNITY_EDITOR
            faultHook?.Invoke(point);
#endif
        }

        public static void Validate(LocalActivityJournal? journal)
        {
            if (journal == null || journal.schema_version != LocalVersion || journal.revision < 0 ||
                journal.source != SourceId || journal.segments == null ||
                journal.segments.Length > 128 || journal.active_segment_id == null ||
                journal.active_carrier == null)
                throw new InvalidDataException("Local activity journal identity is invalid.");
            bool activeNamed = journal.active_segment_id.Length > 0;
            if (activeNamed != (journal.active_carrier.Length > 0) ||
                (activeNamed && !ValidCarrier(journal.active_carrier)))
                throw new InvalidDataException("Local active carrier is inconsistent.");
            var ids = new HashSet<string>(StringComparer.Ordinal);
            int activeCount = 0;
            foreach (LocalStepSegment segment in journal.segments)
            {
                if (segment == null || segment.boot_id == null || segment.phase == null ||
                    segment.gap_reason == null || !Guid.TryParseExact(segment.segment_id, "N", out _) ||
                    !ids.Add(segment.segment_id) || !ValidCarrier(segment.synthetic_carrier) ||
                    segment.source != SourceId || segment.checkpoints == null ||
                    segment.checkpoints.Length > 512 || segment.measured_steps < 0 ||
                    segment.unattributed_steps < 0 ||
                    !Enum.TryParse(segment.phase, out SegmentPhase phase) ||
                    !Enum.IsDefined(typeof(SegmentPhase), phase) ||
                    !Enum.TryParse(segment.gap_reason, out SegmentGapReason gap) ||
                    !Enum.IsDefined(typeof(SegmentGapReason), gap))
                    throw new InvalidDataException("Local segment identity is invalid.");
                bool active = phase == SegmentPhase.AwaitingBaseline || phase == SegmentPhase.Measuring;
                if (active)
                {
                    activeCount++;
                    if (segment.segment_id != journal.active_segment_id ||
                        segment.synthetic_carrier != journal.active_carrier || gap != SegmentGapReason.None ||
                        segment.end_utc_ms != -1)
                        throw new InvalidDataException("Active local segment is inconsistent.");
                }
                else if (segment.segment_id == journal.active_segment_id ||
                    phase == SegmentPhase.Completed && gap != SegmentGapReason.None ||
                    phase == SegmentPhase.Gap && gap == SegmentGapReason.None)
                    throw new InvalidDataException("Closed local segment is inconsistent.");

                if (phase == SegmentPhase.AwaitingBaseline)
                {
                    if (segment.checkpoints.Length != 0 || segment.boot_id.Length != 0 ||
                        segment.start_utc_ms != -1 || segment.last_success_utc_ms != -1 ||
                        segment.measured_steps != 0 || segment.unattributed_steps != 0)
                        throw new InvalidDataException("Baseline-pending segment contains fabricated counts.");
                    continue;
                }
                if (segment.checkpoints.Length == 0)
                {
                    if (phase != SegmentPhase.Gap || gap == SegmentGapReason.None ||
                        segment.boot_id.Length != 0 || segment.start_utc_ms != -1 ||
                        segment.last_success_utc_ms != -1 || segment.end_utc_ms != -1 ||
                        segment.measured_steps != 0 || segment.unattributed_steps != 0)
                        throw new InvalidDataException("Unbased segment claims measured data.");
                    continue;
                }
                CounterCheckpoint? first = segment.checkpoints[0];
                CounterCheckpoint? last = segment.checkpoints[segment.checkpoints.Length - 1];
                if (first == null || last == null || !ValidBootId(segment.boot_id) ||
                    segment.boot_id != first.boot_id ||
                    segment.start_utc_ms != first.observed_utc_ms ||
                    segment.last_success_utc_ms < last.observed_utc_ms ||
                    segment.last_success_utc_ms > 253_402_300_799_999L ||
                    segment.measured_steps != last.counter - first.counter ||
                    phase == SegmentPhase.Completed && segment.end_utc_ms != segment.last_success_utc_ms ||
                    phase == SegmentPhase.Gap && segment.end_utc_ms != segment.last_success_utc_ms ||
                    phase == SegmentPhase.Completed && segment.unattributed_steps != 0 ||
                    phase == SegmentPhase.Gap && gap != SegmentGapReason.UnknownInterval &&
                    gap != SegmentGapReason.UtcClockChanged &&
                    gap != SegmentGapReason.UtcBoundaryAmbiguous &&
                    gap != SegmentGapReason.StorageCapacity && segment.unattributed_steps != 0 ||
                    phase == SegmentPhase.Measuring && gap != SegmentGapReason.None)
                    throw new InvalidDataException("Local segment timestamps are inconsistent.");
                CounterCheckpoint? previous = null;
                foreach (CounterCheckpoint point in segment.checkpoints)
                {
                    if (point == null || point.boot_id != segment.boot_id || point.counter < 0 ||
                        point.counter >= 16_777_216 || point.event_elapsed_nanos <= 0 ||
                        point.observed_elapsed_nanos < point.event_elapsed_nanos ||
                        point.observed_utc_ms <= 0 || point.observed_utc_ms > 253_402_300_799_999L ||
                        previous != null &&
                        (point.observed_elapsed_nanos <= previous.observed_elapsed_nanos ||
                         point.counter < previous.counter ||
                         point.counter > previous.counter &&
                         point.event_elapsed_nanos <= previous.event_elapsed_nanos))
                        throw new InvalidDataException("Local checkpoint is not trusted.");
                    previous = point;
                }
            }
            if (activeCount != (activeNamed ? 1 : 0))
                throw new InvalidDataException("Local journal has ambiguous active carrier.");
        }

        private static bool ValidCarrier(string value) => value == "A" || value == "B";
        private static bool ValidBootId(string value) =>
            value.StartsWith("android-boot-count:", StringComparison.Ordinal) &&
            int.TryParse(value.Substring("android-boot-count:".Length), out int count) && count >= 0;

        private static void VerifyNoReparse(string path)
        {
            FileSystemInfo? cursor = File.Exists(path) ? (FileSystemInfo)new FileInfo(path) :
                new DirectoryInfo(path);
            while (cursor != null)
            {
                if (cursor.Exists && (cursor.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new SecurityException("Activity journal through reparse point is forbidden.");
                cursor = cursor is DirectoryInfo directory ? directory.Parent :
                    new FileInfo(cursor.FullName).Directory;
            }
        }
    }
}
