using System;
using System.Globalization;
using UnityEngine;

namespace Dvoroviki.ReceiptPrototype.Client
{
    public interface IReceiptJournalStore
    {
        string Read(Guid profileId);
        void Write(Guid profileId, string json);
    }

    public sealed class ReceiptView
    {
        internal ReceiptView(string phase, string ticketId, string eventId, string receiptId,
            long revision, long walletSparks, string lastError)
        {
            Phase = phase;
            TicketId = ticketId;
            EventId = eventId;
            ReceiptId = receiptId;
            Revision = revision;
            WalletSparks = walletSparks;
            LastError = lastError;
        }

        public string Phase { get; }
        public string TicketId { get; }
        public string EventId { get; }
        public string ReceiptId { get; }
        public long Revision { get; }
        public long WalletSparks { get; }
        public string LastError { get; }
    }

    public sealed class ReceiptDelivery
    {
        public static readonly Guid ProfileA = Guid.Parse("00000000-0000-4000-8000-000000000001");
        public static readonly Guid ProfileB = Guid.Parse("00000000-0000-4000-8000-000000000002");
        private const int JournalVersion = 2;
        private const int MaximumJsonLength = 32768;
        private readonly IReceiptJournalStore store;

        public ReceiptDelivery(IReceiptJournalStore store)
        {
            this.store = store ?? throw new ArgumentNullException(nameof(store));
        }

        public void SaveTicket(Guid profileId, string ticketJson)
        {
            Journal journal = Load(profileId);
            if (journal.phase != "empty" && journal.phase != "acknowledged")
                throw new InvalidOperationException("A ticket or completion is already active for this profile.");
            RequireShape(() => ReceiptJsonSchema.ValidateTicket(ticketJson, profileId));
            Ticket ticket = Parse<Ticket>(ticketJson);
            if (!IsId(ticket.ticket_id) || ticket.profile_id != profileId.ToString("D") ||
                ticket.kind != "puzzle_completed" || !IsPuzzle(ticket.content_id) ||
                string.IsNullOrWhiteSpace(ticket.content_version) || string.IsNullOrWhiteSpace(ticket.balance_version) ||
                string.IsNullOrWhiteSpace(ticket.day_key) ||
                !DateTimeOffset.TryParse(ticket.issued_at, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset issued) ||
                !DateTimeOffset.TryParse(ticket.expires_at, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset expires) ||
                expires <= issued || ticket.bound_hero_ids == null || ticket.bound_hero_ids.Length == 0 ||
                !IsId(ticket.active_hero_id) || Array.IndexOf(ticket.bound_hero_ids, ticket.active_hero_id) < 0)
                throw new InvalidOperationException("Ticket is not bound to the captured synthetic profile.");
            foreach (string hero in ticket.bound_hero_ids)
                if (!IsId(hero)) throw new InvalidOperationException("Ticket hero is invalid.");
            journal.ticket = ticket;
            journal.phase = "ticket_ready";
            journal.request_json = string.Empty;
            journal.event_id = string.Empty;
            journal.receipt_json = string.Empty;
            journal.last_error = string.Empty;
            Save(profileId, journal);
        }

        public void QueuePuzzle(Guid profileId, string puzzleId, string[] commands, Guid eventId, DateTimeOffset occurredAt)
        {
            Journal journal = Load(profileId);
            if (journal.phase != "ticket_ready" || journal.ticket == null ||
                puzzleId != journal.ticket.content_id || !IsPuzzle(puzzleId) || eventId == Guid.Empty ||
                commands == null || commands.Length == 0 || commands.Length > 12)
                throw new InvalidOperationException("Completion does not match the saved ticket.");
            foreach (string command in commands)
                if (command != "U" && command != "R" && command != "D" && command != "L")
                    throw new InvalidOperationException("Completion command is invalid.");
            var request = new CompletionRequest
            {
                schema_version = 1,
                event_id = eventId.ToString("D"),
                profile_id = profileId.ToString("D"),
                kind = "puzzle_completed",
                authorization_id = journal.ticket.ticket_id,
                occurred_at = occurredAt.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture),
                payload = new PuzzlePayload { puzzle_id = puzzleId, commands = (string[])commands.Clone() }
            };
            journal.request_json = JsonUtility.ToJson(request);
            journal.event_id = request.event_id;
            journal.phase = "pending_send";
            Save(profileId, journal);
        }

        public string PendingRequest(Guid profileId)
        {
            Journal journal = Load(profileId);
            return journal.phase == "pending_send" ? journal.request_json : null;
        }

        public void AcceptReceipt(Guid profileId, string receiptJson)
        {
            Journal journal = Load(profileId);
            if (journal.phase != "pending_send" || journal.ticket == null)
                throw new InvalidOperationException("No pending completion for this profile.");
            RequireShape(() => ReceiptJsonSchema.ValidateReceipt(
                receiptJson, JsonUtility.ToJson(journal.ticket), journal.event_id));
            Receipt receipt = Parse<Receipt>(receiptJson);
            if (!IsId(receipt.receipt_id) || receipt.event_id != journal.event_id || receipt.status != "accepted" ||
                receipt.balance_version != journal.ticket.balance_version ||
                receipt.content_version != journal.ticket.content_version || receipt.day_key != journal.ticket.day_key ||
                receipt.state_revision < 1 || receipt.xp_delta < 0 || receipt.sparks_delta < 0 ||
                receipt.expedition_delta != 0 || receipt.trust_delta != 0 || receipt.hero_xp_deltas == null ||
                receipt.reasons == null)
                throw new InvalidOperationException("Receipt does not match the saved event and ticket.");
            long heroXp = 0;
            foreach (HeroDelta hero in receipt.hero_xp_deltas)
            {
                if (hero == null || Array.IndexOf(journal.ticket.bound_hero_ids, hero.hero_id) < 0 ||
                    hero.xp_delta < 0 || hero.total_xp < 0 || hero.level < 1)
                    throw new InvalidOperationException("Receipt contains an unbound hero.");
                heroXp = checked(heroXp + hero.xp_delta);
            }
            if (heroXp != receipt.xp_delta) throw new InvalidOperationException("Receipt hero XP does not reconcile.");
            journal.receipt_json = receiptJson;
            journal.phase = "needs_state";
            Save(profileId, journal); // Receipt and needs_state are one durable journal write.
        }

        public void AcceptState(Guid profileId, string stateJson)
        {
            Journal journal = Load(profileId);
            if (journal.phase != "needs_state" || string.IsNullOrEmpty(journal.receipt_json))
                throw new InvalidOperationException("No receipt needs reconciliation.");
            Receipt receipt = Parse<Receipt>(journal.receipt_json);
            RequireShape(() => ReceiptJsonSchema.ValidateState(
                stateJson, profileId, receipt.state_revision, journal.ticket.bound_hero_ids));
            ProfileState incoming = Parse<ProfileState>(stateJson);
            if (incoming.profile_id != profileId.ToString("D") ||
                incoming.revision < receipt.state_revision || incoming.wallet_sparks < 0)
                throw new InvalidOperationException("State is foreign or older than the receipt.");
            if (!string.IsNullOrEmpty(journal.state_json))
            {
                ProfileState prior = Parse<ProfileState>(journal.state_json);
                if (incoming.revision < prior.revision)
                    throw new InvalidOperationException("Server state must not roll back a newer cached revision.");
            }
            journal.state_json = stateJson;
            journal.phase = "state_reconciled";
            Save(profileId, journal);
        }

        public void Acknowledge(Guid profileId)
        {
            Journal journal = Load(profileId);
            if (journal.phase != "state_reconciled") throw new InvalidOperationException("Server state is not persisted.");
            journal.phase = "acknowledged";
            journal.request_json = string.Empty;
            Save(profileId, journal);
        }

        public void RecordError(Guid profileId, int statusCode, string code)
        {
            Journal journal = Load(profileId);
            if (journal.phase != "pending_send") throw new InvalidOperationException("No pending event to reject.");
            if (statusCode == 503) return;
            if ((statusCode != 400 && statusCode != 403 && statusCode != 409) || string.IsNullOrWhiteSpace(code))
                throw new InvalidOperationException("Unexpected completion error.");
            journal.phase = "terminal_error";
            journal.last_error = code;
            Save(profileId, journal); // Keep the original request for investigation, never rewrite it.
        }

        public ReceiptView View(Guid profileId)
        {
            Journal journal = Load(profileId);
            ProfileState state = string.IsNullOrEmpty(journal.state_json) ? null : Parse<ProfileState>(journal.state_json);
            Receipt receipt = string.IsNullOrEmpty(journal.receipt_json) ? null : Parse<Receipt>(journal.receipt_json);
            return new ReceiptView(journal.phase, journal.ticket?.ticket_id ?? string.Empty,
                journal.event_id ?? string.Empty, receipt?.receipt_id ?? string.Empty,
                state?.revision ?? 0, state?.wallet_sparks ?? 0, journal.last_error ?? string.Empty);
        }

        private Journal Load(Guid profileId)
        {
            RequireSynthetic(profileId);
            string json = store.Read(profileId);
            if (string.IsNullOrEmpty(json))
                return new Journal { schema_version = JournalVersion, profile_id = profileId.ToString("D"), phase = "empty" };
            RequireShape(() => ReceiptJsonSchema.ValidateJournal(json, profileId));
            Journal journal = Parse<Journal>(json);
            if (journal.schema_version != JournalVersion || journal.profile_id != profileId.ToString("D") ||
                (journal.phase != "empty" && journal.phase != "ticket_ready" && journal.phase != "pending_send" &&
                 journal.phase != "needs_state" && journal.phase != "state_reconciled" &&
                 journal.phase != "acknowledged" && journal.phase != "terminal_error") ||
                (journal.phase != "empty" && journal.ticket == null) ||
                ((journal.phase == "pending_send" || journal.phase == "needs_state" ||
                  journal.phase == "state_reconciled" || journal.phase == "terminal_error") &&
                 (string.IsNullOrEmpty(journal.event_id) || string.IsNullOrEmpty(journal.request_json))) ||
                ((journal.phase == "needs_state" || journal.phase == "state_reconciled" ||
                  journal.phase == "acknowledged") && string.IsNullOrEmpty(journal.receipt_json)))
                throw new InvalidOperationException("Local receipt journal is unsupported or corrupt.");
            return journal;
        }

        private void Save(Guid profileId, Journal journal)
        {
            string json = JsonUtility.ToJson(journal);
            RequireShape(() => ReceiptJsonSchema.ValidateJournal(json, profileId));
            store.Write(profileId, json);
        }

        private static void RequireShape(Action check)
        {
            try { check(); }
            catch (Exception error) when (error is FormatException || error is OverflowException)
            {
                throw new InvalidOperationException("Receipt JSON shape or binding is invalid.", error);
            }
        }

        private static T Parse<T>(string json)
        {
            if (string.IsNullOrWhiteSpace(json) || json.Length > MaximumJsonLength || json[0] != '{')
                throw new InvalidOperationException("JSON is missing or too large.");
            try
            {
                T value = JsonUtility.FromJson<T>(json);
                if (value == null) throw new InvalidOperationException("JSON object is missing.");
                return value;
            }
            catch (Exception error) when (error is ArgumentException || error is FormatException)
            {
                throw new InvalidOperationException("JSON is invalid.", error);
            }
        }

        private static bool IsId(string value) => Guid.TryParse(value, out Guid id) && id != Guid.Empty;
        private static bool IsPuzzle(string value) => value != null && value.Length == 7 &&
            value.StartsWith("PUZ-", StringComparison.Ordinal) && value[4] == '0' && value[5] == '0' &&
            value[6] >= '1' && value[6] <= '6';

        private static void RequireSynthetic(Guid profileId)
        {
            if (profileId != ProfileA && profileId != ProfileB)
                throw new InvalidOperationException("Only the two INTERNAL synthetic profiles are supported.");
        }

        [Serializable] private sealed class Journal
        {
            public int schema_version;
            public string profile_id;
            public string phase;
            public Ticket ticket;
            public string event_id;
            public string request_json;
            public string receipt_json;
            public string state_json;
            public string last_error;
        }

        [Serializable] private sealed class Ticket
        {
            public string ticket_id, profile_id, kind, content_id, content_version, balance_version, day_key;
            public string issued_at, expires_at, active_hero_id;
            public string[] bound_hero_ids;
        }

        [Serializable] private sealed class PuzzlePayload
        {
            public string puzzle_id;
            public string[] commands;
        }

        [Serializable] private sealed class CompletionRequest
        {
            public int schema_version;
            public string event_id, profile_id, kind, authorization_id, occurred_at;
            public PuzzlePayload payload;
        }

        [Serializable] private sealed class HeroDelta
        {
            public string hero_id;
            public long xp_delta, total_xp;
            public int level;
        }

        [Serializable] private sealed class Receipt
        {
            public string receipt_id, event_id, status, balance_version, content_version, day_key;
            public long xp_delta, sparks_delta, expedition_delta, trust_delta, state_revision;
            public HeroDelta[] hero_xp_deltas;
            public string[] reasons;
        }

        [Serializable] private sealed class ProfileState
        {
            public string profile_id;
            public long revision, wallet_sparks;
        }
    }
}
