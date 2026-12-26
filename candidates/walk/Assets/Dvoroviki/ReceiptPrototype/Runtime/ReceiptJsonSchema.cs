#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Dvoroviki.ReceiptPrototype.Client
{
    // Validates the complete INTERNAL Q011 shape before Unity's permissive JsonUtility reads it.
    // No third-party parser or production account fields are introduced into the client.
    public static class ReceiptJsonSchema
    {
        private const int MaximumLength = 65536;
        private const int MaximumDepth = 64;

        public static void ValidateTicket(string json, Guid profileId)
        {
            ReadTicket(Parse(json), profileId);
        }

        public static void ValidateRequest(string json, Guid profileId, string ticketJson, string eventId)
        {
            TicketBinding ticket = ReadTicket(Parse(ticketJson), profileId);
            ReadRequest(Parse(json), profileId, ticket, eventId);
        }

        public static void ValidateReceipt(string json, string ticketJson, string eventId)
        {
            Node ticketNode = Parse(ticketJson);
            Guid profile = GuidField(ticketNode, "profile_id");
            TicketBinding ticket = ReadTicket(ticketNode, profile);
            ReadReceipt(Parse(json), ticket, eventId);
        }

        public static void ValidateState(string json, Guid profileId, long minimumRevision, string[] boundHeroes)
        {
            ReadState(Parse(json), profileId, minimumRevision, boundHeroes);
        }

        public static void ValidateJournal(string json, Guid profileId)
        {
            Node journal = Parse(json);
            ExactFields(journal, "schema_version", "profile_id", "phase", "ticket", "event_id",
                "request_json", "receipt_json", "state_json", "last_error");
            if (IntField(journal, "schema_version") != 2 || GuidField(journal, "profile_id") != profileId)
                throw Invalid("Journal schema or profile differs.");
            string phase = StringField(journal, "phase");
            if (phase != "empty" && phase != "ticket_ready" && phase != "pending_send" &&
                phase != "needs_state" && phase != "state_reconciled" && phase != "acknowledged" &&
                phase != "terminal_error") throw Invalid("Journal phase is unsupported.");
            Node? ticketNode = OptionalField(journal, "ticket");
            TicketBinding? ticket = null;
            if (phase == "empty")
            {
                if (ticketNode != null && ticketNode.Kind != Kind.Null) throw Invalid("Empty journal has a ticket.");
            }
            else
            {
                if (ticketNode == null || ticketNode.Kind != Kind.Object) throw Invalid("Journal ticket is missing.");
                ticket = ReadTicket(ticketNode, profileId);
            }
            Node? eventNode = OptionalField(journal, "event_id");
            string eventId = eventNode == null || eventNode.Kind == Kind.Null ? string.Empty : RequireString(eventNode);
            bool hasEvent = phase == "pending_send" || phase == "needs_state" || phase == "state_reconciled" ||
                phase == "acknowledged" || phase == "terminal_error";
            if (hasEvent && !IsGuid(eventId)) throw Invalid("Journal event id is missing.");
            if (!hasEvent && !string.IsNullOrEmpty(eventId)) throw Invalid("Journal has an event outside completion.");
            Node? requestNode = OptionalField(journal, "request_json");
            string requestJson = requestNode == null || requestNode.Kind == Kind.Null ? string.Empty : RequireString(requestNode);
            if (phase == "pending_send" || phase == "needs_state" || phase == "state_reconciled" || phase == "terminal_error")
            {
                if (string.IsNullOrEmpty(requestJson) || ticket == null) throw Invalid("Pending request is missing.");
                ReadRequest(Parse(requestJson), profileId, ticket, eventId);
            }
            else if (!string.IsNullOrEmpty(requestJson)) throw Invalid("Journal contains an unexpected request.");
            string receiptJson = StringField(journal, "receipt_json");
            bool needsReceipt = phase == "needs_state" || phase == "state_reconciled" || phase == "acknowledged";
            long receiptRevision = 0;
            if (needsReceipt)
            {
                if (ticket == null || string.IsNullOrEmpty(receiptJson))
                    throw Invalid("Committed receipt is missing.");
                receiptRevision = ReadReceipt(Parse(receiptJson), ticket, eventId);
            }
            else if (!string.IsNullOrEmpty(receiptJson))
                throw Invalid("Journal contains a receipt before the accepted phase.");
            Node? stateNode = OptionalField(journal, "state_json");
            string stateJson = stateNode == null || stateNode.Kind == Kind.Null ? string.Empty : RequireString(stateNode);
            bool needsState = phase == "state_reconciled" || phase == "acknowledged";
            if (needsState && string.IsNullOrEmpty(stateJson)) throw Invalid("Reconciled state is missing.");
            if (!string.IsNullOrEmpty(stateJson))
            {
                if (ticket == null) throw Invalid("State has no profile ticket binding.");
                ReadState(Parse(stateJson), profileId, needsState ? receiptRevision : 1, ticket.Heroes);
            }
            Node? errorNode = OptionalField(journal, "last_error");
            string error = errorNode == null || errorNode.Kind == Kind.Null ? string.Empty : RequireString(errorNode);
            if (phase == "terminal_error" && string.IsNullOrWhiteSpace(error)) throw Invalid("Terminal error code is missing.");
        }

        private static TicketBinding ReadTicket(Node root, Guid profileId)
        {
            ExactFields(root, "ticket_id", "profile_id", "kind", "content_id", "content_version",
                "balance_version", "day_key", "issued_at", "expires_at", "bound_hero_ids", "active_hero_id");
            Guid ticketId = GuidField(root, "ticket_id");
            if (GuidField(root, "profile_id") != profileId || StringField(root, "kind") != "puzzle_completed")
                throw Invalid("Ticket profile or kind differs.");
            string puzzle = StringField(root, "content_id");
            if (!IsPuzzle(puzzle)) throw Invalid("Ticket puzzle is unsupported.");
            string contentVersion = Nonempty(StringField(root, "content_version"));
            string balanceVersion = Nonempty(StringField(root, "balance_version"));
            string dayKey = DayKey(StringField(root, "day_key"));
            string issuedText = StringField(root, "issued_at");
            string expiresText = StringField(root, "expires_at");
            if (!DateTimeOffset.TryParse(issuedText, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal,
                    out DateTimeOffset issued) ||
                !DateTimeOffset.TryParse(expiresText, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal,
                    out DateTimeOffset expires) || expires <= issued)
                throw Invalid("Ticket time interval is invalid.");
            Node heroesNode = Field(root, "bound_hero_ids", Kind.Array);
            string[] heroes = UniqueGuids(heroesNode, true);
            string active = GuidField(root, "active_hero_id").ToString("D");
            if (Array.IndexOf(heroes, active) < 0) throw Invalid("Active hero is not in the bound set.");
            return new TicketBinding(profileId, ticketId, puzzle, contentVersion, balanceVersion, dayKey, heroes);
        }

        private static void ReadRequest(Node root, Guid profileId, TicketBinding ticket, string eventId)
        {
            ExactFields(root, "schema_version", "event_id", "profile_id", "kind", "authorization_id", "occurred_at", "payload");
            if (IntField(root, "schema_version") != 1 || GuidField(root, "event_id").ToString("D") != eventId ||
                GuidField(root, "profile_id") != profileId || StringField(root, "kind") != "puzzle_completed" ||
                GuidField(root, "authorization_id") != ticket.TicketId ||
                !DateTimeOffset.TryParse(StringField(root, "occurred_at"), CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal, out _)) throw Invalid("Completion event does not match its ticket.");
            Node payload = Field(root, "payload", Kind.Object);
            ExactFields(payload, "puzzle_id", "commands");
            if (StringField(payload, "puzzle_id") != ticket.Puzzle) throw Invalid("Puzzle payload is unbound.");
            Node commands = Field(payload, "commands", Kind.Array);
            if (commands.Items == null || commands.Items.Count < 1 || commands.Items.Count > 12)
                throw Invalid("Command count is invalid.");
            foreach (Node item in commands.Items)
            {
                string command = RequireString(item);
                if (command != "U" && command != "R" && command != "D" && command != "L")
                    throw Invalid("Puzzle command is unsupported.");
            }
        }

        private static long ReadReceipt(Node root, TicketBinding ticket, string eventId)
        {
            ExactFields(root, "receipt_id", "event_id", "status", "xp_delta", "sparks_delta",
                "expedition_delta", "trust_delta", "hero_xp_deltas", "reasons", "balance_version",
                "content_version", "day_key", "state_revision");
            GuidField(root, "receipt_id");
            if (GuidField(root, "event_id").ToString("D") != eventId ||
                StringField(root, "status") != "accepted" ||
                StringField(root, "balance_version") != ticket.BalanceVersion ||
                StringField(root, "content_version") != ticket.ContentVersion ||
                DayKey(StringField(root, "day_key")) != ticket.DayKey)
                throw Invalid("Receipt is not bound to the accepted event/ticket.");
            long xp = LongField(root, "xp_delta");
            long sparks = LongField(root, "sparks_delta");
            long expedition = LongField(root, "expedition_delta");
            long trust = LongField(root, "trust_delta");
            long revision = LongField(root, "state_revision");
            if (xp < 0 || sparks < 0 || expedition != 0 || trust != 0 || revision < 2)
                throw Invalid("Receipt deltas/revision are invalid.");
            Node deltas = Field(root, "hero_xp_deltas", Kind.Array);
            if (deltas.Items == null || deltas.Items.Count != ticket.Heroes.Length)
                throw Invalid("Receipt does not contain the full bound hero set.");
            var seen = new HashSet<string>(StringComparer.Ordinal);
            long summed = 0;
            foreach (Node hero in deltas.Items)
            {
                ExactFields(hero, "hero_id", "xp_delta", "total_xp", "level");
                string heroId = GuidField(hero, "hero_id").ToString("D");
                if (Array.IndexOf(ticket.Heroes, heroId) < 0 || !seen.Add(heroId) ||
                    LongField(hero, "total_xp") < 0 || IntField(hero, "level") < 1)
                    throw Invalid("Receipt hero delta is foreign, duplicate or malformed.");
                long share = LongField(hero, "xp_delta");
                if (share < 0) throw Invalid("Receipt hero XP is negative.");
                summed = checked(summed + share);
            }
            if (summed != xp) throw Invalid("Receipt hero XP does not sum to the delta.");
            Node reasons = Field(root, "reasons", Kind.Array);
            if (reasons.Items == null || reasons.Items.Count == 0) throw Invalid("Receipt reasons are missing.");
            var uniqueReasons = new HashSet<string>(StringComparer.Ordinal);
            foreach (Node reason in reasons.Items)
                if (!uniqueReasons.Add(Nonempty(RequireString(reason)))) throw Invalid("Receipt reason is duplicate.");
            return revision;
        }

        private static long ReadState(Node root, Guid profileId, long minimumRevision, string[] boundHeroes)
        {
            ExactFields(root, "profile_id", "revision", "wallet_sparks", "heroes",
                "rewarded_puzzles_by_day", "solved_puzzle_ids", "outbox_count");
            if (GuidField(root, "profile_id") != profileId) throw Invalid("State profile differs.");
            long revision = LongField(root, "revision");
            long wallet = LongField(root, "wallet_sparks");
            int outbox = IntField(root, "outbox_count");
            if (revision < minimumRevision || wallet < 0 || outbox < 0)
                throw Invalid("State revision, wallet or outbox is invalid.");
            Node heroes = Field(root, "heroes", Kind.Array);
            if (heroes.Items == null || heroes.Items.Count != boundHeroes.Length)
                throw Invalid("State does not contain the full profile hero set.");
            var uniqueHeroes = new HashSet<string>(StringComparer.Ordinal);
            foreach (Node hero in heroes.Items)
            {
                ExactFields(hero, "hero_id", "total_xp", "level");
                string id = GuidField(hero, "hero_id").ToString("D");
                if (Array.IndexOf(boundHeroes, id) < 0 || !uniqueHeroes.Add(id) ||
                    LongField(hero, "total_xp") < 0 || IntField(hero, "level") < 1)
                    throw Invalid("State hero is foreign, duplicate or malformed.");
            }
            Node quota = Field(root, "rewarded_puzzles_by_day", Kind.Object);
            if (quota.Properties == null) throw Invalid("State quota is missing.");
            foreach (KeyValuePair<string, Node> entry in quota.Properties)
            {
                DayKey(entry.Key);
                if (RequireInt(entry.Value) < 0) throw Invalid("State quota is negative.");
            }
            Node solved = Field(root, "solved_puzzle_ids", Kind.Array);
            if (solved.Items == null) throw Invalid("Solved puzzle set is missing.");
            var uniquePuzzles = new HashSet<string>(StringComparer.Ordinal);
            foreach (Node item in solved.Items)
            {
                string id = RequireString(item);
                if (!IsPuzzle(id) || !uniquePuzzles.Add(id)) throw Invalid("Solved puzzle id is invalid or duplicate.");
            }
            return revision;
        }

        private static string[] UniqueGuids(Node array, bool requireNonempty)
        {
            if (array.Items == null || (requireNonempty && array.Items.Count == 0))
                throw Invalid("Bound hero set is empty.");
            var values = new List<string>();
            var unique = new HashSet<string>(StringComparer.Ordinal);
            foreach (Node item in array.Items)
            {
                string value = ParseGuid(RequireString(item)).ToString("D");
                if (!unique.Add(value)) throw Invalid("Bound hero id is duplicated.");
                values.Add(value);
            }
            return values.ToArray();
        }

        private static Node Field(Node parent, string name, Kind kind)
        {
            Node? value = OptionalField(parent, name);
            if (value == null || value.Kind != kind) throw Invalid("Required JSON field/type differs: " + name);
            return value;
        }
        private static Node? OptionalField(Node parent, string name)
        {
            if (parent.Kind != Kind.Object || parent.Properties == null) throw Invalid("JSON object is required.");
            return parent.Properties.TryGetValue(name, out Node? value) ? value : null;
        }
        private static void ExactFields(Node parent, params string[] names)
        {
            if (parent.Kind != Kind.Object || parent.Properties == null || parent.Properties.Count != names.Length)
                throw Invalid("JSON object has unsupported fields.");
            foreach (string name in names) if (!parent.Properties.ContainsKey(name)) throw Invalid("JSON field is missing: " + name);
        }
        private static string StringField(Node parent, string name) => RequireString(Field(parent, name, Kind.String));
        private static string RequireString(Node node) => node.Kind == Kind.String && node.Text != null
            ? node.Text : throw Invalid("JSON string type is required.");
        private static long LongField(Node parent, string name) => RequireLong(Field(parent, name, Kind.Number));
        private static int IntField(Node parent, string name) => RequireInt(Field(parent, name, Kind.Number));
        private static long RequireLong(Node node) => node.Kind == Kind.Number &&
            long.TryParse(node.Text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long value)
                ? value : throw Invalid("JSON integral Int64 type is required.");
        private static int RequireInt(Node node) => node.Kind == Kind.Number &&
            int.TryParse(node.Text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int value)
                ? value : throw Invalid("JSON integral Int32 type is required.");
        private static Guid GuidField(Node parent, string name) => ParseGuid(StringField(parent, name));
        private static Guid ParseGuid(string text)
        {
            if (!Guid.TryParseExact(text, "D", out Guid value) || value == Guid.Empty ||
                text != value.ToString("D")) throw Invalid("Canonical UUID is required.");
            return value;
        }
        private static bool IsGuid(string text) => Guid.TryParseExact(text, "D", out Guid value) &&
            value != Guid.Empty && text == value.ToString("D");
        private static bool IsPuzzle(string? value) => value != null && value.Length == 7 &&
            value.StartsWith("PUZ-00", StringComparison.Ordinal) && value[6] >= '1' && value[6] <= '6';
        private static string Nonempty(string value) => !string.IsNullOrWhiteSpace(value)
            ? value : throw Invalid("Nonempty JSON string is required.");
        private static string DayKey(string value)
        {
            if (!DateTime.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out _)) throw Invalid("UTC day key is invalid.");
            return value;
        }
        private static FormatException Invalid(string message) => new FormatException(message);

        private sealed class TicketBinding
        {
            internal TicketBinding(Guid profile, Guid ticketId, string puzzle, string contentVersion,
                string balanceVersion, string dayKey, string[] heroes)
            {
                Profile = profile; TicketId = ticketId; Puzzle = puzzle;
                ContentVersion = contentVersion; BalanceVersion = balanceVersion;
                DayKey = dayKey; Heroes = heroes;
            }
            internal Guid Profile { get; }
            internal Guid TicketId { get; }
            internal string Puzzle { get; }
            internal string ContentVersion { get; }
            internal string BalanceVersion { get; }
            internal string DayKey { get; }
            internal string[] Heroes { get; }
        }

        private enum Kind { Object, Array, String, Number, True, False, Null }
        private sealed class Node
        {
            internal Node(Kind kind, string? text = null, Dictionary<string, Node>? properties = null,
                List<Node>? items = null)
            { Kind = kind; Text = text; Properties = properties; Items = items; }
            internal Kind Kind { get; }
            internal string? Text { get; }
            internal Dictionary<string, Node>? Properties { get; }
            internal List<Node>? Items { get; }
        }

        private static Node Parse(string json)
        {
            if (string.IsNullOrWhiteSpace(json) || json.Length > MaximumLength) throw Invalid("JSON is missing or too large.");
            var parser = new Reader(json);
            Node root = parser.ReadValue(0);
            parser.SkipSpace();
            if (!parser.AtEnd || root.Kind != Kind.Object) throw Invalid("JSON root must be one object.");
            return root;
        }

        private sealed class Reader
        {
            private readonly string source;
            private int index;
            internal Reader(string source) { this.source = source; }
            internal bool AtEnd => index == source.Length;
            internal void SkipSpace() { while (index < source.Length && char.IsWhiteSpace(source[index])) index++; }
            private bool Consume(char c) { if (index < source.Length && source[index] == c) { index++; return true; } return false; }
            private void Expect(char c) { if (!Consume(c)) throw Invalid("JSON punctuation is missing."); }
            internal Node ReadValue(int depth)
            {
                if (depth > MaximumDepth) throw Invalid("JSON nesting is too deep.");
                SkipSpace();
                if (index == source.Length) throw Invalid("JSON value is missing.");
                if (Consume('{')) return ReadObject(depth + 1);
                if (Consume('[')) return ReadArray(depth + 1);
                if (source[index] == '"') return new Node(Kind.String, ReadString());
                if (source[index] == '-' || char.IsDigit(source[index])) return new Node(Kind.Number, ReadNumber());
                if (ReadWord("true")) return new Node(Kind.True);
                if (ReadWord("false")) return new Node(Kind.False);
                if (ReadWord("null")) return new Node(Kind.Null);
                throw Invalid("JSON token is invalid.");
            }
            private Node ReadObject(int depth)
            {
                var properties = new Dictionary<string, Node>(StringComparer.Ordinal);
                SkipSpace();
                if (Consume('}')) return new Node(Kind.Object, properties: properties);
                while (true)
                {
                    SkipSpace();
                    string key = ReadString();
                    SkipSpace(); Expect(':');
                    if (!properties.TryAdd(key, ReadValue(depth))) throw Invalid("Duplicate JSON key.");
                    SkipSpace();
                    if (Consume('}')) return new Node(Kind.Object, properties: properties);
                    Expect(',');
                }
            }
            private Node ReadArray(int depth)
            {
                var items = new List<Node>();
                SkipSpace();
                if (Consume(']')) return new Node(Kind.Array, items: items);
                while (true)
                {
                    items.Add(ReadValue(depth));
                    SkipSpace();
                    if (Consume(']')) return new Node(Kind.Array, items: items);
                    Expect(',');
                }
            }
            private string ReadString()
            {
                Expect('"');
                var text = new StringBuilder();
                while (index < source.Length)
                {
                    char c = source[index++];
                    if (c == '"') return text.ToString();
                    if (c < ' ') throw Invalid("Control character in JSON string.");
                    if (c != '\\') { text.Append(c); continue; }
                    if (index == source.Length) throw Invalid("Incomplete JSON escape.");
                    char escaped = source[index++];
                    switch (escaped)
                    {
                        case '"': text.Append('"'); break;
                        case '\\': text.Append('\\'); break;
                        case '/': text.Append('/'); break;
                        case 'b': text.Append('\b'); break;
                        case 'f': text.Append('\f'); break;
                        case 'n': text.Append('\n'); break;
                        case 'r': text.Append('\r'); break;
                        case 't': text.Append('\t'); break;
                        case 'u': text.Append((char)ReadHex4()); break;
                        default: throw Invalid("JSON escape is invalid.");
                    }
                }
                throw Invalid("Unterminated JSON string.");
            }
            private int ReadHex4()
            {
                if (index + 4 > source.Length) throw Invalid("Incomplete JSON Unicode escape.");
                int result = 0;
                for (int count = 0; count < 4; count++)
                {
                    char c = source[index++];
                    int digit = c >= '0' && c <= '9' ? c - '0' :
                        c >= 'a' && c <= 'f' ? c - 'a' + 10 :
                        c >= 'A' && c <= 'F' ? c - 'A' + 10 : -1;
                    if (digit < 0) throw Invalid("JSON Unicode escape has a non-hex digit.");
                    result = result * 16 + digit;
                }
                return result;
            }
            private string ReadNumber()
            {
                int start = index;
                Consume('-');
                if (Consume('0'))
                {
                    if (index < source.Length && char.IsDigit(source[index])) throw Invalid("Leading zero in JSON number.");
                }
                else
                {
                    if (index >= source.Length || source[index] < '1' || source[index] > '9')
                        throw Invalid("JSON number is invalid.");
                    while (index < source.Length && char.IsDigit(source[index])) index++;
                }
                if (Consume('.'))
                {
                    int digits = index;
                    while (index < source.Length && char.IsDigit(source[index])) index++;
                    if (digits == index) throw Invalid("JSON decimal is incomplete.");
                }
                if (index < source.Length && (source[index] == 'e' || source[index] == 'E'))
                {
                    index++;
                    if (index < source.Length && (source[index] == '+' || source[index] == '-')) index++;
                    int digits = index;
                    while (index < source.Length && char.IsDigit(source[index])) index++;
                    if (digits == index) throw Invalid("JSON exponent is incomplete.");
                }
                return source.Substring(start, index - start);
            }
            private bool ReadWord(string word)
            {
                if (index + word.Length > source.Length ||
                    string.CompareOrdinal(source, index, word, 0, word.Length) != 0) return false;
                index += word.Length;
                return true;
            }
        }
    }
}
