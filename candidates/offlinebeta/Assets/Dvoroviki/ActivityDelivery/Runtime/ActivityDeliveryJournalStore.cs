#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Security;
using System.Security.Cryptography;
using System.Text;
using Dvoroviki.Activity.Client;
using UnityEngine;

namespace Dvoroviki.ActivityDelivery.Client
{
    [Serializable] public sealed class ActivityDeliveryJournal
    {
        public int schema_version = 1;
        public long revision;
        public string phase = "Empty";
        public string profile_id = string.Empty, device_id = string.Empty, carrier = string.Empty;
        public long profile_revision;
        public string region_id = string.Empty;
        public string start_request_json = string.Empty;
        public string lease_json = string.Empty, lease_id = string.Empty, event_id = string.Empty;
        public string segment_id = string.Empty;
        public string source_segment_json = string.Empty, source_segment_sha256 = string.Empty;
        public string wire_segment_json = string.Empty, mapping_note = string.Empty;
        public string request_base64 = string.Empty, request_sha256 = string.Empty;
        public string receipt_json = string.Empty, last_error = string.Empty;
        public int accepted_result_count;
    }

    /// <summary>Separate atomic INTERNAL journal; it never changes the sensor journal.</summary>
    public sealed class ActivityDeliveryJournalStore
    {
        public const string DirectoryName = "ActivityDelivery-INTERNAL";
        public const string FileName = "activity-delivery.local-v1.json";
        private const int MaximumBytes = 1_048_576;
        private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);
        private static readonly object Gate = new object();
        private readonly string root;
        private readonly Func<Guid> nextNonce;

        public ActivityDeliveryJournalStore(string absoluteRoot, Func<Guid>? nonce = null)
        {
            if (string.IsNullOrWhiteSpace(absoluteRoot) || !Path.IsPathFullyQualified(absoluteRoot))
                throw new ArgumentException("Qualified owned delivery root required.", nameof(absoluteRoot));
            root = Path.GetFullPath(absoluteRoot);
            if (Path.GetFileName(root) != DirectoryName ||
                string.Equals(root, Path.GetPathRoot(root), StringComparison.OrdinalIgnoreCase))
                throw new SecurityException("Only the isolated delivery namespace is writable.");
            VerifyNoReparse(root);
            nextNonce = nonce ?? Guid.NewGuid;
        }

        public string Root => root;
        public string JournalPath => Path.Combine(root, FileName);

        public ActivityDeliveryJournal Load()
        {
            lock (Gate) return LoadCore();
        }

        public void Save(ActivityDeliveryJournal next)
        {
            lock (Gate)
            {
                Validate(next);
                ActivityDeliveryJournal current = LoadCore();
                if (next.revision != checked(current.revision + 1))
                    throw new InvalidOperationException("Stale delivery journal revision.");
                VerifyNoReparse(root);
                Directory.CreateDirectory(root);
                VerifyNoReparse(JournalPath);
                bool replacing = File.Exists(JournalPath);
                string backup = replacing ? FreshPath("previous.json") : string.Empty;
                string temp = FreshPath("tmp");
                if (File.Exists(temp) || Directory.Exists(temp) ||
                    replacing && (File.Exists(backup) || Directory.Exists(backup)))
                    throw new IOException("Owned delivery temp or backup path is occupied.");
                byte[] bytes = StrictUtf8.GetBytes(JsonUtility.ToJson(next));
                if (bytes.Length == 0 || bytes.Length > MaximumBytes)
                    throw new InvalidDataException("Delivery journal size is invalid.");
                using (var stream = new FileStream(temp, FileMode.CreateNew,
                    FileAccess.Write, FileShare.None))
                {
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush(true);
                }
                if (!EqualBytes(bytes, File.ReadAllBytes(temp)))
                    throw new InvalidDataException("Flushed delivery temp differs.");
                VerifyNoReparse(JournalPath);
                if (replacing)
                {
                    if (File.Exists(backup) || Directory.Exists(backup))
                        throw new IOException("Delivery backup became occupied before publish.");
                    File.Replace(temp, JournalPath, backup);
                }
                else File.Move(temp, JournalPath);
                if (!EqualBytes(bytes, File.ReadAllBytes(JournalPath)) ||
                    LoadCore().revision != next.revision)
                    throw new InvalidDataException("Published delivery journal differs.");
            }
        }

        private ActivityDeliveryJournal LoadCore()
        {
            VerifyNoReparse(root);
            VerifyNoReparse(JournalPath);
            if (Directory.Exists(root))
                foreach (string temp in Directory.GetFiles(root, FileName + ".*.tmp"))
                    throw new InvalidDataException("Unresolved delivery temp requires review: " +
                        Path.GetFileName(temp));
            if (!File.Exists(JournalPath))
            {
                if (Directory.Exists(root) &&
                    Directory.GetFiles(root, FileName + ".*.previous.json").Length > 0)
                    throw new InvalidDataException("Delivery backup exists without a primary journal.");
                return new ActivityDeliveryJournal();
            }
            ActivityDeliveryJournal journal = ReadJournalFile(JournalPath);
            string[] backups = Directory.GetFiles(root, FileName + ".*.previous.json");
            if (backups.Length > 64)
                throw new InvalidDataException("Delivery backup set is unexpectedly large.");
            foreach (string backup in backups)
            {
                ActivityDeliveryJournal previous = ReadJournalFile(backup);
                if (previous.profile_id != journal.profile_id ||
                    previous.device_id != journal.device_id ||
                    previous.revision >= journal.revision)
                    throw new InvalidDataException("Foreign delivery backup is not trusted.");
            }
            return journal;
        }

        private static ActivityDeliveryJournal ReadJournalFile(string path)
        {
            VerifyNoReparse(path);
            FileInfo file = new FileInfo(path);
            if (file.Length <= 0 || file.Length > MaximumBytes)
                throw new InvalidDataException("Delivery journal size is invalid.");
            string json;
            try { json = StrictUtf8.GetString(File.ReadAllBytes(path)); }
            catch (DecoderFallbackException error)
            { throw new InvalidDataException("Delivery journal UTF-8 is invalid.", error); }
            ActivityDeliveryJournal? journal;
            try { journal = JsonUtility.FromJson<ActivityDeliveryJournal>(json); }
            catch (ArgumentException error)
            { throw new InvalidDataException("Delivery journal JSON is invalid.", error); }
            if (journal == null || !string.Equals(JsonUtility.ToJson(journal), json,
                StringComparison.Ordinal))
                throw new InvalidDataException("Delivery journal has unknown or duplicate fields.");
            Validate(journal);
            return journal;
        }

        public static void Validate(ActivityDeliveryJournal? journal)
        {
            if (journal == null || journal.schema_version != 1 || journal.revision < 0 ||
                !Enum.TryParse(journal.phase, out ActivityDeliveryPhase phase) ||
                !Enum.IsDefined(typeof(ActivityDeliveryPhase), phase) ||
                phase.ToString() != journal.phase || journal.profile_id == null ||
                journal.device_id == null || journal.carrier == null ||
                journal.region_id == null || journal.start_request_json == null ||
                journal.lease_json == null || journal.lease_id == null ||
                journal.event_id == null || journal.segment_id == null ||
                journal.source_segment_json == null || journal.source_segment_sha256 == null ||
                journal.wire_segment_json == null || journal.mapping_note == null ||
                journal.request_base64 == null || journal.request_sha256 == null ||
                journal.receipt_json == null || journal.last_error == null ||
                journal.accepted_result_count < 0 || journal.accepted_result_count > 1)
                throw new InvalidDataException("Delivery journal identity is invalid.");
            if (phase == ActivityDeliveryPhase.Empty)
            {
                if (journal.revision != 0 || journal.profile_id.Length != 0 ||
                    journal.device_id.Length != 0 || journal.carrier.Length != 0 ||
                    journal.profile_revision != 0 || journal.region_id.Length != 0 ||
                    journal.start_request_json.Length != 0 || journal.lease_json.Length != 0 ||
                    journal.lease_id.Length != 0 || journal.event_id.Length != 0 ||
                    journal.segment_id.Length != 0 || journal.source_segment_json.Length != 0 ||
                    journal.source_segment_sha256.Length != 0 ||
                    journal.wire_segment_json.Length != 0 || journal.mapping_note.Length != 0 ||
                    journal.request_base64.Length != 0 || journal.request_sha256.Length != 0 ||
                    journal.receipt_json.Length != 0 || journal.last_error.Length != 0 ||
                    journal.accepted_result_count != 0)
                    throw new InvalidDataException("Empty delivery journal has foreign data.");
                return;
            }
            if (!Guid.TryParseExact(journal.profile_id, "D", out Guid profile) ||
                journal.profile_id != profile.ToString("D") ||
                !Guid.TryParseExact(journal.device_id, "D", out Guid device) ||
                device != ActivityDeliveryFixtures.Device ||
                (journal.carrier != "A" && journal.carrier != "B") ||
                profile != ActivityDeliveryFixtures.ProfileFor(
                    journal.carrier == "A" ? SyntheticCarrier.A : SyntheticCarrier.B) ||
                journal.profile_revision < 1 ||
                journal.region_id != ActivityDeliveryFixtures.Region ||
                journal.start_request_json.Length == 0 || journal.start_request_json.Length > 4096)
                throw new InvalidDataException("Delivery journal has foreign profile or start.");
            SyntheticCarrier carrier = journal.carrier == "A" ? SyntheticCarrier.A :
                SyntheticCarrier.B;
            if (journal.start_request_json != StrictUtf8.GetString(
                ActivityWireCodec.StartBytes(carrier, journal.profile_revision)))
                throw new InvalidDataException("Delivery start bytes differ from the bound request.");
            bool hasLease = phase != ActivityDeliveryPhase.StartPending &&
                phase != ActivityDeliveryPhase.StartUnknown;
            ActivityLeaseContext? savedLease = null;
            bool leaseMatches = hasLease ?
                CanonicalGuid(journal.lease_id) && CanonicalGuid(journal.event_id) &&
                journal.lease_json.Length > 0 &&
                ActivityWireCodec.TryLease(StrictUtf8.GetBytes(journal.lease_json),
                    carrier, journal.profile_revision, out savedLease, out _) &&
                savedLease != null && savedLease.LeaseId.ToString("D") == journal.lease_id :
                journal.lease_id.Length == 0 && journal.event_id.Length == 0 &&
                (phase != ActivityDeliveryPhase.StartPending || journal.lease_json.Length == 0);
            if (!leaseMatches)
                throw new InvalidDataException("Delivery lease identity is incomplete.");
            bool hasSegment = phase == ActivityDeliveryPhase.Capturing ||
                phase == ActivityDeliveryPhase.MappingHeld ||
                phase == ActivityDeliveryPhase.PendingSend ||
                phase == ActivityDeliveryPhase.Acknowledged ||
                phase == ActivityDeliveryPhase.TerminalError;
            Guid segment = Guid.Empty;
            if (hasSegment && (!Guid.TryParseExact(journal.segment_id, "N", out segment) ||
                segment == Guid.Empty) || !hasSegment && journal.segment_id.Length != 0)
                throw new InvalidDataException("Delivery segment identity is incomplete.");
            bool hasSource = phase == ActivityDeliveryPhase.MappingHeld ||
                phase == ActivityDeliveryPhase.PendingSend ||
                phase == ActivityDeliveryPhase.Acknowledged ||
                phase == ActivityDeliveryPhase.TerminalError;
            if (hasSource && (journal.source_segment_json.Length == 0 ||
                    !HashMatches(journal.source_segment_json, journal.source_segment_sha256)) ||
                !hasSource && (journal.source_segment_json.Length != 0 ||
                    journal.source_segment_sha256.Length != 0 || journal.mapping_note.Length != 0))
                throw new InvalidDataException("Delivery source snapshot is incomplete.");
            bool hasRequest = phase == ActivityDeliveryPhase.PendingSend ||
                phase == ActivityDeliveryPhase.Acknowledged ||
                phase == ActivityDeliveryPhase.TerminalError;
            if (hasRequest && (journal.wire_segment_json.Length == 0 ||
                    journal.request_base64.Length == 0 ||
                    !Base64HashMatches(journal.request_base64, journal.request_sha256)) ||
                !hasRequest && (journal.request_base64.Length != 0 ||
                    journal.request_sha256.Length != 0 || journal.wire_segment_json.Length != 0))
                throw new InvalidDataException("Immutable delivery request is incomplete.");
            if (phase == ActivityDeliveryPhase.Acknowledged)
            {
                if (journal.receipt_json.Length == 0 || journal.accepted_result_count != 1)
                    throw new InvalidDataException("Acknowledged delivery has no single receipt.");
            }
            else if (journal.receipt_json.Length != 0 || journal.accepted_result_count != 0)
                throw new InvalidDataException("Unacknowledged delivery claims a result.");
            if ((phase == ActivityDeliveryPhase.MappingHeld ||
                 phase == ActivityDeliveryPhase.StartUnknown ||
                 phase == ActivityDeliveryPhase.CaptureBlocked ||
                 phase == ActivityDeliveryPhase.TerminalError) && journal.last_error.Length == 0)
                throw new InvalidDataException("Held segment needs an explicit blocker.");
        }

        private string FreshPath(string suffix)
        {
            Guid nonce = nextNonce();
            if (nonce == Guid.Empty) throw new InvalidOperationException("Delivery nonce is empty.");
            string path = Path.Combine(root, FileName + "." + nonce.ToString("N") + "." + suffix);
            VerifyNoReparse(path);
            return path;
        }

        internal static string Sha256(string value)
        {
            byte[] bytes = StrictUtf8.GetBytes(value);
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
        }

        internal static string Sha256(byte[] bytes)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
        }

        private static bool HashMatches(string value, string expected) =>
            expected.Length == 64 && string.Equals(Sha256(value), expected,
                StringComparison.Ordinal);

        private static bool CanonicalGuid(string value) =>
            Guid.TryParseExact(value, "D", out Guid parsed) && parsed != Guid.Empty &&
            value == parsed.ToString("D");

        private static bool Base64HashMatches(string value, string expected)
        {
            if (expected.Length != 64) return false;
            try { return string.Equals(Sha256(Convert.FromBase64String(value)), expected,
                StringComparison.Ordinal); }
            catch (FormatException) { return false; }
        }

        private static bool EqualBytes(byte[] first, byte[] second)
        {
            if (first.Length != second.Length) return false;
            for (int index = 0; index < first.Length; index++)
                if (first[index] != second[index]) return false;
            return true;
        }

        private static void VerifyNoReparse(string path)
        {
            FileSystemInfo? cursor = File.Exists(path) ? (FileSystemInfo)new FileInfo(path) :
                new DirectoryInfo(path);
            while (cursor != null)
            {
                if (cursor.Exists && (cursor.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new SecurityException("Delivery journal through reparse point is forbidden.");
                cursor = cursor is DirectoryInfo directory ? directory.Parent :
                    new FileInfo(cursor.FullName).Directory;
            }
        }
    }
}
