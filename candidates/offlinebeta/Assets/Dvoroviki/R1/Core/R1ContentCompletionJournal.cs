#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Text;
using Dvoroviki.R1.Wire;
using Dvoroviki.R1.Content;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Dvoroviki.R1.Client
{
    /// <summary>Durable per-profile content intents. Never awards locally or replaces queued bytes.</summary>
    public sealed class R1ContentCompletionJournal
    {
        private const string RecordName = "content-completions-v1";
        private readonly R1LocalProfile local;
        private readonly string profileKey;
        public R1ContentCompletionJournal(R1LocalProfile local, string profileKey)
        {
            this.local = local ?? throw new ArgumentNullException(nameof(local));
            if (string.IsNullOrWhiteSpace(profileKey) || local.ProfileKey != profileKey)
                throw new InvalidDataException("Completion journal profile mismatch.");
            this.profileKey = profileKey;
        }
        public string ProfileKey => profileKey;
        // Exact previous equipment-contract change: Care/Completion/Receipt definitions are unchanged.
        // This is schema compatibility only; API/session/profile/channel Stage guards still decide replay.
        public const string PreviousEquipmentContract = "4ebeb96ee40dee7cc7ad711e58d6314f21bbb9255f620a4faebfea79703916e6";
        public static bool SupportsPendingContract(string hash, ReceiptSubmissionKind kind)
        {
            if (kind != ReceiptSubmissionKind.Care && kind != ReceiptSubmissionKind.Completion) return false;
            return hash == WireContractPin.Sha256 || hash == PreviousEquipmentContract ||
                hash == "7539ddbb54164d65c9c570b36969fc13f2a16816478cd9a6b08d06998ad22ee0" ||
                hash == "91c6ba25940b1e538eedaabf3056809592060daaa8458ff95c7e8848a55987e5" ||
                kind == ReceiptSubmissionKind.Completion && hash == WireContractPin.CompatibleCompletionSha256;
        }
        public bool TryPendingForReplay(ProtectedReceiptQueue queue, string eventId, byte[] originalPayload, out PendingSubmission? pending)
        {
            if (queue.ProfileKey != profileKey) throw new InvalidDataException("Replay queue profile mismatch.");
            Intent? intent = Find(eventId);
            if (intent == null || !intent.Payload.SequenceEqual(originalPayload))
                throw new InvalidDataException("Replay intent/payload mismatch.");
            pending = queue.Pending().SingleOrDefault(p => p.EventId == eventId);
            if (pending == null) return true; // Existing journal-first interrupted enqueue path, no old hash to rewrite.
            if (pending.Kind != ReceiptSubmissionKind.Completion || !pending.Payload.SequenceEqual(originalPayload))
                throw new InvalidDataException("Stored pending type/payload differs.");
            return SupportsPendingContract(pending.ContractHash, pending.Kind);
        }
        public bool HasUnmappedPendingCompletion(ProtectedReceiptQueue queue)
        {
            if (queue.ProfileKey != profileKey) throw new InvalidDataException("Pending queue profile mismatch.");
            return queue.Pending().Any(p => p.Kind == ReceiptSubmissionKind.Completion &&
                (!SupportsPendingContract(p.ContractHash, p.Kind) || Find(p.EventId) == null));
        }
        public static bool IsDefiniteNonCommit(string code) => code=="stale_revision" || code=="delivery_expired";
        public sealed class Intent
        {
            private readonly byte[] payload;
            internal Intent(JObject row)
            {
                EventId = row.Value<string>("event_id") ?? throw new InvalidDataException("Missing event id.");
                payload = Convert.FromBase64String(row.Value<string>("payload") ?? "");
                if (!Guid.TryParse(EventId, out _) || payload.Length == 0 || payload.Length > 1024 * 1024)
                    throw new InvalidDataException("Invalid completion intent.");
                Receipt = row["receipt"]?.ToObject<Receipt>();
                if (Receipt != null && (Receipt.event_id != EventId || string.IsNullOrWhiteSpace(Receipt.receipt_id))) throw new InvalidDataException("Wrong persisted receipt.");
                TerminalCode=row.Value<string>("terminal_code");
                if(TerminalCode!=null && (!IsDefiniteNonCommit(TerminalCode) || Receipt!=null ||
                    !DateTimeOffset.TryParse(row.Value<string>("terminal_utc"),out _)))
                    throw new InvalidDataException("Invalid terminal outcome.");
                if(row["restart_requested"]!=null && (TerminalCode==null || row["restart_requested"]!.Type!=JTokenType.Boolean))
                    throw new InvalidDataException("Invalid recovery authorization.");
            }
            public string EventId { get; }
            public byte[] Payload => (byte[])payload.Clone();
            public Receipt? Receipt { get; }
            public string? TerminalCode { get; }
            public bool Rejected => TerminalCode!=null;
        }
        private JObject Read()
        {
            if (local.ProfileKey != profileKey) throw new InvalidDataException("Completion identity changed.");
            JObject value = local.ReadFeatureRecord(RecordName) ?? new JObject { ["schema"] = 1, ["profile_key"] = profileKey, ["intents"] = new JArray() };
            if (value.Value<int>("schema") != 1 || value.Value<string>("profile_key") != profileKey || !(value["intents"] is JArray rows) || rows.Count > 1024)
                throw new InvalidDataException("Completion journal scope/schema invalid.");
            if (rows.Any(row => !(row is JObject)) || rows.OfType<JObject>().Any(row =>
                (row.Value<string>("kind") != "story" && row.Value<string>("kind") != "puzzle") || string.IsNullOrWhiteSpace(row.Value<string>("content_id")) || string.IsNullOrWhiteSpace(row.Value<string>("ticket_id"))) ||
                rows.OfType<JObject>().Select(row => row.Value<string>("event_id")).Distinct().Count() != rows.Count ||
                rows.OfType<JObject>().Select(row => row.Value<string>("ticket_id")).Distinct().Count() != rows.Count)
                throw new InvalidDataException("Invalid or duplicate journal entries; original record retained.");
            foreach (JObject row in rows) _ = new Intent(row);
            return value;
        }
        private void WriteChecked(JObject value)
        {
            // Stay below the existing R1LocalProfile reader bound; never persist an unreadable journal.
            if (Encoding.UTF8.GetByteCount(value.ToString(Newtonsoft.Json.Formatting.None)) > 1024 * 1024)
                throw new IOException("Completion journal byte limit reached; original record retained.");
            local.WriteFeatureRecord(RecordName, value);
        }
        public Intent? Pending(string kind, string contentId)
        {
            JObject[] rows = ((JArray)Read()["intents"]!).OfType<JObject>().Where(row =>
                row.Value<string>("kind") == kind && row.Value<string>("content_id") == contentId && row["receipt"] == null && row["terminal_code"] == null).ToArray();
            if (rows.Length > 1) throw new InvalidDataException("Multiple unresolved content intents.");
            return rows.Length == 0 ? null : new Intent(rows[0]);
        }
        public Intent GetOrCreate(string kind, string contentId, Ticket ticket, Func<string, byte[]> encode)
        {
            if ((kind != "story" && kind != "puzzle") || ticket.kind != kind || ticket.content_id != contentId || string.IsNullOrWhiteSpace(ticket.ticket_id))
                throw new InvalidDataException("Completion ticket/content mismatch.");
            JObject value = Read();var rows = (JArray)value["intents"]!;
            JObject[] matching = rows.OfType<JObject>().Where(row => row.Value<string>("ticket_id") == ticket.ticket_id).ToArray();
            if (matching.Length > 1) throw new InvalidDataException("Duplicate ticket intent.");
            if (matching.Length == 1)
            {
                if (matching[0].Value<string>("kind") != kind || matching[0].Value<string>("content_id") != contentId)
                    throw new InvalidDataException("Ticket reused for different content.");
                return new Intent(matching[0]);
            }
            Intent? pending = Pending(kind, contentId);if (pending != null) return pending;
            if(NeedsRestart(kind,contentId))throw new InvalidOperationException("Explicit fresh-ticket restart required after confirmed noncommit.");
            if (rows.Count >= 1024) throw new IOException("Completion journal full; prior records retained.");
            string id = Guid.NewGuid().ToString("D");byte[] payload = encode(id);
            var next = new JObject { ["event_id"] = id, ["kind"] = kind, ["content_id"] = contentId, ["ticket_id"] = ticket.ticket_id, ["payload"] = Convert.ToBase64String(payload) };
            var result = new Intent(next);rows.Add(next);
            WriteChecked(value); // Persist BEFORE enqueue/network, so interrupted attempts reuse the same event/bytes.
            return result;
        }
        public Intent? Find(string eventId)
        {
            JObject? row=((JArray)Read()["intents"]!).OfType<JObject>().SingleOrDefault(r=>r.Value<string>("event_id")==eventId);
            return row==null?null:new Intent(row);
        }
        public bool NeedsRestart(string kind,string contentId)
        {
            JObject? row=((JArray)Read()["intents"]!).OfType<JObject>().LastOrDefault(r=>r.Value<string>("kind")==kind && r.Value<string>("content_id")==contentId);
            return row!=null && row["terminal_code"]!=null && row.Value<bool?>("restart_requested")!=true;
        }
        public void AuthorizeRestart(string kind,string contentId)
        {
            JObject value=Read();
            JObject? row=((JArray)value["intents"]!).OfType<JObject>().LastOrDefault(r=>r.Value<string>("kind")==kind && r.Value<string>("content_id")==contentId);
            if(row==null || row["terminal_code"]==null || Pending(kind,contentId)!=null)
                throw new InvalidOperationException("Only a definitive noncommit may authorize a new ticket.");
            row["restart_requested"]=true;WriteChecked(value); // Original event/body/ticket/outcome remain immutable.
        }
        public bool RejectIfOwned(string eventId,byte[] originalPayload,string code)
        {
            if(!IsDefiniteNonCommit(code))throw new InvalidDataException("Unknown transport/error is not a noncommit.");
            JObject value=Read();
            JObject? row=((JArray)value["intents"]!).OfType<JObject>().SingleOrDefault(r=>r.Value<string>("event_id")==eventId);
            if(row==null)return false;
            var intent=new Intent(row);
            if(!intent.Payload.SequenceEqual(originalPayload) || intent.Receipt!=null)
                throw new InvalidDataException("Cannot reject changed or confirmed intent.");
            if(intent.TerminalCode!=null)
            {
                if(intent.TerminalCode!=code)throw new InvalidDataException("Conflicting terminal outcome.");
                return true;
            }
            row["terminal_code"]=code;row["terminal_utc"]=DateTimeOffset.UtcNow.ToString("o");
            WriteChecked(value);return true;
        }
        public void ConfirmIfOwned(string eventId,Receipt receipt)
        {
            Intent? intent=Find(eventId);
            if(intent==null)
            {
                if(receipt.event_id!=eventId)throw new InvalidDataException("Receipt event mismatch.");
                return;
            }
            ConfirmIfOwned(eventId,intent.Payload,receipt);
        }
        public void ConfirmIfOwned(string eventId,byte[] originalPayload,Receipt receipt)
        {
            if(receipt.event_id!=eventId || string.IsNullOrWhiteSpace(receipt.receipt_id) || receipt.receipt_id.Length>128 || receipt.receipt_id.Any(char.IsControl))
                throw new InvalidDataException("Receipt event/id mismatch.");
            JObject value=Read();
            JObject? row=((JArray)value["intents"]!).OfType<JObject>().SingleOrDefault(r=>r.Value<string>("event_id")==eventId);
            if(row==null)return;
            var intent=new Intent(row);
            if(!intent.Payload.SequenceEqual(originalPayload) || intent.Rejected)throw new InvalidDataException("Receipt payload/terminal mismatch.");
            JObject canonical=JObject.FromObject(receipt);
            if(((JArray)value["intents"]!).OfType<JObject>().Any(other=>other!=row && other["receipt"]?["receipt_id"]?.Value<string>()==receipt.receipt_id))
                throw new InvalidDataException("Receipt already belongs to another journal event.");
            if(row["receipt"]!=null)
            {
                if(!JToken.DeepEquals(row["receipt"],canonical))throw new InvalidDataException("Conflicting confirmed receipt.");
                return;
            }
            row["receipt"]=canonical;WriteChecked(value);
        }
        public int RecoverAcknowledged(ProtectedReceiptQueue queue)
        {
            if(queue.ProfileKey!=profileKey)throw new InvalidDataException("Recovery queue profile mismatch.");
            int recovered=0;
            foreach(AcknowledgedSubmission ack in queue.Acknowledged())
            {
                if(ack.Kind!=ReceiptSubmissionKind.Completion)continue;
                Intent? intent=Find(ack.EventId);if(intent==null)continue;
                Receipt receipt=StrictContentJson.Object(Encoding.UTF8.GetString(ack.Receipt)).ToObject<Receipt>()
                    ?? throw new InvalidDataException("Missing stored receipt.");
                if(receipt.event_id!=ack.EventId || receipt.receipt_id!=ack.ReceiptId)
                    throw new InvalidDataException("Stored ACK binding mismatch.");
                ConfirmIfOwned(ack.EventId,ack.Payload,receipt);
                if(intent.Receipt==null)recovered++;
            }
            return recovered; // No network, no reward calculation, no queue deletion.
        }
        public void ConfirmAndAcknowledge(ProtectedReceiptQueue queue,string eventId,byte[] originalPayload,Receipt receipt)
        {
            if(queue.ProfileKey!=profileKey)throw new InvalidDataException("Confirmation queue profile mismatch.");
            if(queue.Acknowledged().Any(ack=>ack.EventId!=eventId && ack.ReceiptId==receipt.receipt_id))
                throw new InvalidDataException("Receipt already belongs to another queue event.");
            PendingSubmission? pending=queue.Pending().SingleOrDefault(p=>p.EventId==eventId);
            if(pending==null)
            {
                AcknowledgedSubmission? ack=queue.Acknowledged().SingleOrDefault(p=>p.EventId==eventId);
                if(ack==null || ack.Kind!=ReceiptSubmissionKind.Completion || !ack.Payload.SequenceEqual(originalPayload) ||
                    ack.ReceiptId!=receipt.receipt_id ||
                    !JToken.DeepEquals(StrictContentJson.Object(Encoding.UTF8.GetString(ack.Receipt)),JObject.FromObject(receipt)))
                    throw new InvalidDataException("Existing ACK differs.");
            }
            else if(pending.Kind!=ReceiptSubmissionKind.Completion || !pending.Payload.SequenceEqual(originalPayload))
                throw new InvalidDataException("Pending payload differs.");
            ConfirmIfOwned(eventId,originalPayload,receipt); // Journal first: a crash leaves replayable queue + durable canonical receipt.
            if(pending!=null)queue.Acknowledge(eventId,receipt.receipt_id,Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(receipt)));
        }
    }
}
