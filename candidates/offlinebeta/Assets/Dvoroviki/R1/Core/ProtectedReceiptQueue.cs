#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Dvoroviki.R1.Client
{
    public enum ReceiptSubmissionKind { Completion = 0, Care = 1 }
    public sealed class PendingSubmission
    {
        private readonly byte[] payload;
        internal PendingSubmission(string eventId, string contractHash, byte[] bytes, ReceiptSubmissionKind kind)
        { EventId = eventId; ContractHash = contractHash; payload = (byte[])bytes.Clone(); Kind = kind; }
        public string EventId { get; }
        public string ContractHash { get; }
        public byte[] Payload => (byte[])payload.Clone();
        public ReceiptSubmissionKind Kind { get; }
    }
    public sealed class AcknowledgedSubmission
    {
        private readonly byte[] payload,receipt;
        internal AcknowledgedSubmission(string eventId,string receiptId,byte[] payload,byte[] receipt,ReceiptSubmissionKind kind)
        { EventId=eventId;ReceiptId=receiptId;this.payload=(byte[])payload.Clone();this.receipt=(byte[])receipt.Clone();Kind=kind; }
        public string EventId { get; }
        public string ReceiptId { get; }
        public ReceiptSubmissionKind Kind { get; }
        public byte[] Payload => (byte[])payload.Clone();
        public byte[] Receipt => (byte[])receipt.Clone();
    }
    public sealed class ProtectedReceiptQueue
    {
        public string ProfileKey => profile;
        public IReadOnlyList<AcknowledgedSubmission> Acknowledged()
        {
            var result=new List<AcknowledgedSubmission>();
            using(Acquire())
                foreach(string path in Directory.GetFiles(root,"*.rq1").OrderBy(x=>x,StringComparer.Ordinal))
                {
                    Record record=Read(path);
                    if(record.ReceiptId.Length!=0)
                        result.Add(new AcknowledgedSubmission(record.EventId,record.ReceiptId,record.Payload,record.Receipt,record.Kind));
                }
            return result.AsReadOnly();
        }
        private const int MaximumPayload = 1024 * 1024;
        private readonly string root, profile;
        private readonly IPayloadProtector protector;
        public ProtectedReceiptQueue(string root, string profileId, IPayloadProtector? protector = null)
        {
            ValidateId(profileId); profile = profileId;
            this.root = MvpMigration.Contained(MvpMigration.SafeRoot(root), PathKey(profileId));
            this.protector = protector ?? R1PlatformSecurity.PayloadProtector(profileId);
        }

        public void Enqueue(string eventId, string contractHash, byte[] payload, ReceiptSubmissionKind kind = ReceiptSubmissionKind.Completion)
        {
            ValidateId(eventId); ValidateId(contractHash); ValidateBytes(payload);
            if (!Enum.IsDefined(typeof(ReceiptSubmissionKind), kind)) throw new ArgumentException("Unknown receipt route; original queue retained.");
            using (Acquire())
            {
                string path = RecordPath(eventId);
                if (File.Exists(path))
                {
                    Record old = Read(path);
                    if (old.EventId != eventId || old.Contract != contractHash || old.Kind != kind || !old.Payload.SequenceEqual(payload))
                        throw new InvalidDataException("duplicate_payload: original event and receipt are preserved.");
                    return;
                }
                string[] existing = Directory.GetFiles(root, "*.rq1");
                if (existing.Length >= 4096 || existing.Sum(x => new FileInfo(x).Length) + payload.Length > 64L * 1024 * 1024)
                    throw new IOException("Protected receipt storage is full; existing records preserved.");
                Write(path, new Record(eventId, contractHash, payload, string.Empty, Array.Empty<byte>(), kind));
            }
        }

        public IReadOnlyList<PendingSubmission> Pending()
        {
            var result = new List<PendingSubmission>();
            using (Acquire())
                foreach (string path in Directory.GetFiles(root, "*.rq1").OrderBy(x => x, StringComparer.Ordinal))
                {
                    Record record = Read(path);
                    if (record.ReceiptId.Length == 0) result.Add(new PendingSubmission(record.EventId, record.Contract, record.Payload, record.Kind));
                }
            return result.AsReadOnly();
        }

        /// <summary>Only a validated server receipt is supplied here; never computes or reapplies a delta.</summary>
        public void Acknowledge(string eventId, string receiptId, byte[] receipt)
        {
            ValidateId(eventId); ValidateId(receiptId); ValidateBytes(receipt);
            using (Acquire())
            {
                string path = RecordPath(eventId); Record record = Read(path);
                if (record.EventId != eventId) throw new InvalidDataException("Wrong event receipt.");
                if (record.ReceiptId.Length != 0)
                {
                    if (record.ReceiptId != receiptId || !record.Receipt.SequenceEqual(receipt)) throw new InvalidDataException("Conflicting receipt; original acknowledgement preserved.");
                    return;
                }
                foreach (string otherPath in Directory.GetFiles(root, "*.rq1"))
                {
                    Record other = Read(otherPath);
                    if (other.ReceiptId == receiptId && other.EventId != eventId) throw new InvalidDataException("Receipt already belongs to another event.");
                }
                Write(path, new Record(eventId, record.Contract, record.Payload, receiptId, receipt, record.Kind));
            }
        }

        private FileStream Acquire()
        {
            MvpMigration.VerifyAncestors(root); Directory.CreateDirectory(root);
            return new FileStream(MvpMigration.Contained(root, "queue.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        private string RecordPath(string eventId) => MvpMigration.Contained(root, PathKey(eventId) + ".rq1");
        // Full 256 bits, encoded compactly; no hash truncation or profile authority in filenames.
        private static string PathKey(string value)
        {
            using (var hash = System.Security.Cryptography.SHA256.Create())
                return Convert.ToBase64String(hash.ComputeHash(Encoding.UTF8.GetBytes(value))).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }
        private Record Read(string path)
        {
            MvpMigration.VerifyAncestors(path);
            long length = new FileInfo(path).Length;
            if (length <= 0 || length > 3 * MaximumPayload) throw new InvalidDataException("Protected record exceeds bounds.");
            byte[] plain = protector.Unprotect(File.ReadAllBytes(path));
            try
            {
                using (var stream = new MemoryStream(plain, false))
                using (var reader = new BinaryReader(stream, new UTF8Encoding(false, true)))
                {
                    int version = reader.ReadInt32();
                    if ((version != 1 && version != 2) || ReadText(reader) != profile) throw new InvalidDataException("Queue schema/profile mismatch; original record retained.");
                    // Existing v1 records were completion-only. Never reinterpret
                    // their bytes as another route or discard unknown versions.
                    ReceiptSubmissionKind kind = version == 1 ? ReceiptSubmissionKind.Completion : (ReceiptSubmissionKind)reader.ReadInt32();
                    if (!Enum.IsDefined(typeof(ReceiptSubmissionKind), kind)) throw new InvalidDataException("Unknown pending receipt route.");
                    string eventId = ReadText(reader), contract = ReadText(reader);
                    byte[] request = ReadBytes(reader, MaximumPayload);
                    string receiptId = ReadText(reader, true);
                    byte[] receipt = ReadBytes(reader, MaximumPayload, true);
                    if (stream.Position != stream.Length || (receiptId.Length == 0) != (receipt.Length == 0) || RecordPath(eventId) != path)
                        throw new InvalidDataException("Invalid receipt record binding.");
                    return new Record(eventId, contract, request, receiptId, receipt, kind);
                }
            }
            finally { Array.Clear(plain, 0, plain.Length); }
        }
        private void Write(string path, Record record)
        {
            byte[] plain;
            using (var stream = new MemoryStream())
            {
                using (var writer = new BinaryWriter(stream, new UTF8Encoding(false, true), true))
                {
                    writer.Write(2); WriteText(writer, profile); writer.Write((int)record.Kind); WriteText(writer, record.EventId); WriteText(writer, record.Contract);
                    WriteBytes(writer, record.Payload); WriteText(writer, record.ReceiptId); WriteBytes(writer, record.Receipt);
                }
                plain = stream.ToArray();
            }
            byte[] encrypted;
            try { encrypted = protector.Protect(plain); }
            finally { Array.Clear(plain, 0, plain.Length); }
            string temp = MvpMigration.Contained(root, "pending-" + Guid.NewGuid().ToString("N") + ".tmp");
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            { stream.Write(encrypted, 0, encrypted.Length); stream.Flush(true); }
            if (File.Exists(path)) File.Replace(temp, path, path + ".pending-backup"); else File.Move(temp, path);
        }
        private static void WriteBytes(BinaryWriter writer, byte[] bytes) { writer.Write(bytes.Length); writer.Write(bytes); }
        private static byte[] ReadBytes(BinaryReader reader, int maximum, bool empty = false)
        {
            int size = reader.ReadInt32();
            if (size < (empty ? 0 : 1) || size > maximum) throw new InvalidDataException("Protected field outside bounds.");
            byte[] value = reader.ReadBytes(size);
            if (value.Length != size) throw new EndOfStreamException("Truncated protected record."); return value;
        }
        private static void WriteText(BinaryWriter writer, string text) => WriteBytes(writer, Encoding.UTF8.GetBytes(text));
        private static string ReadText(BinaryReader reader, bool empty = false)
        {
            string value = new UTF8Encoding(false, true).GetString(ReadBytes(reader, 512, empty));
            if (value.Length != 0 || !empty) ValidateId(value); return value;
        }
        private static void ValidateId(string id)
        { if (string.IsNullOrWhiteSpace(id) || id.Length > 128 || id.Any(char.IsControl)) throw new ArgumentException("Invalid opaque identifier."); }
        private static void ValidateBytes(byte[] bytes)
        { if (bytes == null || bytes.Length == 0 || bytes.Length > MaximumPayload) throw new ArgumentOutOfRangeException(nameof(bytes)); }
        private sealed class Record
        {
            public Record(string id, string contract, byte[] payload, string receiptId, byte[] receipt, ReceiptSubmissionKind kind)
            { EventId = id; Contract = contract; Payload = (byte[])payload.Clone(); ReceiptId = receiptId; Receipt = (byte[])receipt.Clone(); Kind = kind; }
            public ReceiptSubmissionKind Kind { get; }
            public string EventId { get; } public string Contract { get; } public byte[] Payload { get; }
            public string ReceiptId { get; } public byte[] Receipt { get; }
        }
    }
}
