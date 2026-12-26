#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Dvoroviki.Headquarters.Client
{
    public enum HeadquartersCodecFailure
    {
        None, InvalidJson, UnsupportedSchema, ForeignProfile,
        AssignmentMismatch, InvalidSnapshot, SizeLimit
    }

    /// <summary>
    /// Complete schema 2 codec, using only netstandard2.1 BCL. The size bound is
    /// a local demo I/O limit, not a ledger truncation or a gameplay limit.
    /// Validation of domain invariants remains in the accepted HeadquartersHost.
    /// </summary>
    public sealed class HeadquartersLocalCodec
    {
        public const int MaximumBytes = 1048576;
        private const string UtcFormat = "yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'";
        private static readonly UTF8Encoding utf8 = new UTF8Encoding(false, true);
        private readonly SyntheticProfileProvider profiles;
        private readonly HeadquartersRules rules;

        public HeadquartersLocalCodec(SyntheticProfileProvider profiles, HeadquartersRules rules)
        {
            this.profiles = profiles ?? throw new ArgumentNullException(nameof(profiles));
            this.rules = rules ?? throw new ArgumentNullException(nameof(rules));
        }

        public bool TryEncode(ProfileId expectedProfile, HeadquartersSnapshot snapshot,
            out byte[] bytes, out HeadquartersCodecFailure failure)
        {
            bytes = Array.Empty<byte>();
            failure = Validate(expectedProfile, snapshot);
            if (failure != HeadquartersCodecFailure.None) return false;
            try
            {
                string text = WriteSnapshot(snapshot);
                if (text.Length > MaximumBytes || utf8.GetByteCount(text) > MaximumBytes)
                {
                    failure = HeadquartersCodecFailure.SizeLimit;
                    return false;
                }
                bytes = utf8.GetBytes(text);
                return true;
            }
            catch (EncoderFallbackException)
            {
                failure = HeadquartersCodecFailure.InvalidSnapshot;
                return false;
            }
        }

        public bool TryDecode(ProfileId expectedProfile, byte[] bytes,
            out HeadquartersSnapshot? snapshot, out HeadquartersCodecFailure failure)
        {
            snapshot = null;
            failure = HeadquartersCodecFailure.InvalidJson;
            if (!profiles.TryGet(expectedProfile, out _))
            {
                failure = HeadquartersCodecFailure.ForeignProfile;
                return false;
            }
            if (bytes == null) return false;
            if (bytes.Length > MaximumBytes)
            {
                failure = HeadquartersCodecFailure.SizeLimit;
                return false;
            }
            try
            {
                JsonNode root = new Parser(utf8.GetString(bytes)).Read();
                Exact(root, "schemaVersion", "profileId", "assignmentId", "heroId", "archetype",
                    "bondState", "totalXp", "level", "heroTrust", "walletSparks", "cosmeticIds",
                    "needs", "revision", "lastObservedAtUtc", "eventLedger", "dailyCounters",
                    "careEventCount", "observationCount", "decayAnchorUtc");
                int schema = Int(root, "schemaVersion");
                if (schema != HeadquartersSnapshot.CurrentSchemaVersion)
                {
                    failure = HeadquartersCodecFailure.UnsupportedSchema;
                    return false;
                }
                var ledger = new List<PersistedCareEvent>();
                foreach (JsonNode entry in Items(Field(root, "eventLedger")))
                {
                    Exact(entry, "profileId", "heroId", "eventId", "kind", "occurredAtUtc", "receipt");
                    JsonNode receipt = Field(entry, "receipt");
                    Exact(receipt, "kind", "reaction", "needs", "trustDelta", "xpDelta",
                        "sparksDelta", "expeditionProgressDelta", "appliedRevision");
                    ledger.Add(new PersistedCareEvent(
                        new ProfileId(Text(entry, "profileId")), new HeroId(Text(entry, "heroId")),
                        new CareEventId(Text(entry, "eventId")), EnumValue<CareKind>(entry, "kind"),
                        Utc(entry, "occurredAtUtc"), new CareReceipt(
                            EnumValue<CareKind>(receipt, "kind"), EnumValue<CareReactionCue>(receipt, "reaction"),
                            Needs(Field(receipt, "needs")), Int(receipt, "trustDelta"), Number(receipt, "xpDelta"),
                            Number(receipt, "sparksDelta"), Number(receipt, "expeditionProgressDelta"),
                            Number(receipt, "appliedRevision"))));
                }
                var counters = new List<DailyTrustCounter>();
                foreach (JsonNode entry in Items(Field(root, "dailyCounters")))
                {
                    Exact(entry, "profileId", "day", "careTrustAwarded", "totalSyntheticTrustAwarded", "paidCareKinds");
                    var kinds = new List<CareKind>();
                    foreach (JsonNode kind in Items(Field(entry, "paidCareKinds")))
                        kinds.Add(EnumText<CareKind>(String(kind)));
                    if (!DateTime.TryParseExact(Text(entry, "day"), "yyyy-MM-dd", CultureInfo.InvariantCulture,
                        DateTimeStyles.None, out DateTime day)) throw new FormatException();
                    counters.Add(new DailyTrustCounter(new ProfileId(Text(entry, "profileId")),
                        new UtcDay(day.Year, day.Month, day.Day), Int(entry, "careTrustAwarded"),
                        Int(entry, "totalSyntheticTrustAwarded"), kinds));
                }
                var cosmetics = new List<string>();
                foreach (JsonNode item in Items(Field(root, "cosmeticIds"))) cosmetics.Add(String(item));
                var candidate = new HeadquartersSnapshot(schema,
                    new ProfileId(Text(root, "profileId")), new AssignmentId(Text(root, "assignmentId")),
                    new HeroId(Text(root, "heroId")), EnumValue<HeroArchetype>(root, "archetype"),
                    EnumValue<HeroBondState>(root, "bondState"), Number(root, "totalXp"), Int(root, "level"),
                    Int(root, "heroTrust"), Number(root, "walletSparks"), cosmetics, Needs(Field(root, "needs")),
                    Number(root, "revision"), Utc(root, "lastObservedAtUtc"), ledger, counters,
                    Number(root, "careEventCount"), Number(root, "observationCount"), Utc(root, "decayAnchorUtc"));
                failure = Validate(expectedProfile, candidate);
                if (failure != HeadquartersCodecFailure.None) return false;
                snapshot = candidate;
                return true;
            }
            catch (Exception error) when (error is FormatException || error is ArgumentException || error is OverflowException)
            {
                return false;
            }
        }

        private HeadquartersCodecFailure Validate(ProfileId expectedProfile, HeadquartersSnapshot? snapshot)
        {
            if (!profiles.TryGet(expectedProfile, out SyntheticProfile? profile) ||
                snapshot == null || snapshot.ProfileId != expectedProfile)
                return HeadquartersCodecFailure.ForeignProfile;
            if (snapshot.SchemaVersion != HeadquartersSnapshot.CurrentSchemaVersion)
                return HeadquartersCodecFailure.UnsupportedSchema;
            if (snapshot.HeroId != profile!.Assignment.HeroId ||
                snapshot.AssignmentId != profile.Assignment.AssignmentId || snapshot.Archetype != HeroArchetype.Impulse)
                return HeadquartersCodecFailure.AssignmentMismatch;
            try
            {
                // Public accepted API: Reload validates the entire domain snapshot without saving.
                HeadquartersResponse response = new HeadquartersHost(expectedProfile,
                    new ValidationStore(snapshot), rules).Reload();
                return response.Succeeded ? HeadquartersCodecFailure.None : HeadquartersCodecFailure.InvalidSnapshot;
            }
            catch (Exception error) when (error is ArgumentException || error is OverflowException)
            {
                return HeadquartersCodecFailure.InvalidSnapshot;
            }
        }

        private sealed class ValidationStore : IHeadquartersStore
        {
            private readonly HeadquartersSnapshot snapshot;
            public ValidationStore(HeadquartersSnapshot snapshot) { this.snapshot = snapshot; }
            public StoreLoadResult Load(ProfileId profileId) => StoreLoadResult.Found(snapshot);
            public StoreSaveStatus TrySave(ProfileId profileId, HeadquartersSnapshot candidate, long expectedRevision) =>
                throw new InvalidOperationException("Codec validation cannot write.");
        }

        private static string WriteSnapshot(HeadquartersSnapshot s)
        {
            var w = new JsonWriter();
            w.BeginObject();
            w.Number("schemaVersion", s.SchemaVersion); w.Text("profileId", s.ProfileId.Value);
            w.Text("assignmentId", s.AssignmentId.Value); w.Text("heroId", s.HeroId.Value);
            w.Text("archetype", s.Archetype.ToString()); w.Text("bondState", s.BondState.ToString());
            w.Number("totalXp", s.TotalXp); w.Number("level", s.Level); w.Number("heroTrust", s.HeroTrust);
            w.Number("walletSparks", s.WalletSparks); w.Name("cosmeticIds"); w.BeginArray();
            foreach (string cosmetic in s.CosmeticIds) w.Value(cosmetic);
            w.EndArray(); w.Name("needs"); WriteNeeds(w, s.Needs); w.Number("revision", s.Revision);
            w.Text("lastObservedAtUtc", s.LastObservedAtUtc.ToString(UtcFormat, CultureInfo.InvariantCulture));
            w.Name("eventLedger"); w.BeginArray();
            foreach (PersistedCareEvent e in s.EventLedger)
            {
                w.BeginObject(); w.Text("profileId", e.ProfileId.Value); w.Text("heroId", e.HeroId.Value);
                w.Text("eventId", e.EventId.Value); w.Text("kind", e.Kind.ToString());
                w.Text("occurredAtUtc", e.OccurredAtUtc.ToString(UtcFormat, CultureInfo.InvariantCulture));
                w.Name("receipt"); w.BeginObject(); w.Text("kind", e.Receipt.Kind.ToString());
                w.Text("reaction", e.Receipt.Reaction.ToString()); w.Name("needs"); WriteNeeds(w, e.Receipt.Needs);
                w.Number("trustDelta", e.Receipt.TrustDelta); w.Number("xpDelta", e.Receipt.XpDelta);
                w.Number("sparksDelta", e.Receipt.SparksDelta); w.Number("expeditionProgressDelta", e.Receipt.ExpeditionProgressDelta);
                w.Number("appliedRevision", e.Receipt.AppliedRevision); w.EndObject(); w.EndObject();
            }
            w.EndArray(); w.Name("dailyCounters"); w.BeginArray();
            foreach (DailyTrustCounter c in s.DailyCounters)
            {
                w.BeginObject(); w.Text("profileId", c.ProfileId.Value); w.Text("day", new DateTime(c.Day.Year, c.Day.Month, c.Day.Day).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
                w.Number("careTrustAwarded", c.CareTrustAwarded); w.Number("totalSyntheticTrustAwarded", c.TotalSyntheticTrustAwarded);
                w.Name("paidCareKinds"); w.BeginArray(); foreach (CareKind kind in c.PaidCareKinds) w.Value(kind.ToString());
                w.EndArray(); w.EndObject();
            }
            w.EndArray(); w.Number("careEventCount", s.CareEventCount!.Value); w.Number("observationCount", s.ObservationCount!.Value);
            w.Text("decayAnchorUtc", s.DecayAnchorUtc!.Value.ToString(UtcFormat, CultureInfo.InvariantCulture));
            w.EndObject(); return w.ToString();
        }

        private static void WriteNeeds(JsonWriter w, NeedState needs)
        {
            w.BeginObject(); w.Number("satiety", needs.Satiety); w.Number("energy", needs.Energy);
            w.Number("mood", needs.Mood); w.EndObject();
        }

        private static void Exact(JsonNode node, params string[] names)
        {
            if (node.Kind != JsonKind.Object || node.Members!.Count != names.Length) throw new FormatException();
            foreach (string name in names) if (!node.Members!.ContainsKey(name)) throw new FormatException();
        }
        private static JsonNode Field(JsonNode node, string name) =>
            node.Kind == JsonKind.Object && node.Members!.TryGetValue(name, out JsonNode? value) ? value : throw new FormatException();
        private static string String(JsonNode node) => node.Kind == JsonKind.String ? node.Text! : throw new FormatException();
        private static string Text(JsonNode node, string name) => String(Field(node, name));
        private static long Number(JsonNode node, string name)
        {
            JsonNode value = Field(node, name);
            return value.Kind == JsonKind.Number ? value.Number : throw new FormatException();
        }
        private static int Int(JsonNode node, string name) => checked((int)Number(node, name));
        private static IReadOnlyList<JsonNode> Items(JsonNode node) =>
            node.Kind == JsonKind.Array ? node.Items! : throw new FormatException();
        private static T EnumValue<T>(JsonNode node, string name) where T : struct, Enum => EnumText<T>(Text(node, name));
        private static T EnumText<T>(string text) where T : struct, Enum =>
            Enum.TryParse(text, false, out T value) && Enum.IsDefined(typeof(T), value) && value.ToString() == text
                ? value : throw new FormatException();
        private static DateTimeOffset Utc(JsonNode node, string name) =>
            DateTimeOffset.TryParseExact(Text(node, name), UtcFormat, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out DateTimeOffset utc)
                ? utc : throw new FormatException();
        private static NeedState Needs(JsonNode node)
        {
            Exact(node, "satiety", "energy", "mood");
            return new NeedState(Int(node, "satiety"), Int(node, "energy"), Int(node, "mood"));
        }

        private enum JsonKind { Object, Array, String, Number }
        private sealed class JsonNode
        {
            public JsonKind Kind { get; set; }
            public Dictionary<string, JsonNode>? Members { get; set; }
            public List<JsonNode>? Items { get; set; }
            public string? Text { get; set; }
            public long Number { get; set; }
        }

        // No float, bool or null appears in schema 2. These tokens are rejected,
        // rather than coerced into a supported field type. All input is bounded.
        private sealed class Parser
        {
            private readonly string text;
            private int index;
            public Parser(string text) { this.text = text; }
            public JsonNode Read()
            {
                JsonNode result = Value(0); White();
                if (index != text.Length) throw new FormatException();
                return result;
            }
            private JsonNode Value(int depth)
            {
                if (depth > 32) throw new FormatException();
                White(); if (index >= text.Length) throw new FormatException();
                char current = text[index];
                if (current == '"') return new JsonNode { Kind = JsonKind.String, Text = ReadString() };
                if (current == '{')
                {
                    index++; var members = new Dictionary<string, JsonNode>(StringComparer.Ordinal);
                    White(); if (Take('}')) return new JsonNode { Kind = JsonKind.Object, Members = members };
                    do
                    {
                        White(); string name = ReadString(); White(); Require(':');
                        if (members.ContainsKey(name)) throw new FormatException();
                        members.Add(name, Value(depth + 1));
                        White(); if (Take('}')) return new JsonNode { Kind = JsonKind.Object, Members = members };
                        Require(',');
                    } while (true);
                }
                if (current == '[')
                {
                    index++; var items = new List<JsonNode>(); White();
                    if (Take(']')) return new JsonNode { Kind = JsonKind.Array, Items = items };
                    do
                    {
                        items.Add(Value(depth + 1)); White();
                        if (Take(']')) return new JsonNode { Kind = JsonKind.Array, Items = items };
                        Require(',');
                    } while (true);
                }
                int start = index; Take('-');
                if (!Take('0'))
                {
                    if (index >= text.Length || text[index] < '1' || text[index] > '9') throw new FormatException();
                    while (index < text.Length && text[index] >= '0' && text[index] <= '9') index++;
                }
                if (!long.TryParse(text.Substring(start, index - start), NumberStyles.AllowLeadingSign,
                    CultureInfo.InvariantCulture, out long number)) throw new FormatException();
                return new JsonNode { Kind = JsonKind.Number, Number = number };
            }
            private string ReadString()
            {
                Require('"'); var result = new StringBuilder(); bool closed = false;
                while (index < text.Length)
                {
                    char value = text[index++];
                    if (value == '"') { closed = true; break; }
                    if (value < 0x20) throw new FormatException();
                    if (value == '\\')
                    {
                        if (index >= text.Length) throw new FormatException();
                        char escape = text[index++];
                        switch (escape)
                        {
                            case '"': value = '"'; break;
                            case '\\': value = '\\'; break;
                            case '/': value = '/'; break;
                            case 'b': value = '\b'; break;
                            case 'f': value = '\f'; break;
                            case 'n': value = '\n'; break;
                            case 'r': value = '\r'; break;
                            case 't': value = '\t'; break;
                            case 'u':
                                if (index + 4 > text.Length || !ushort.TryParse(text.Substring(index, 4),
                                    NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ushort code)) throw new FormatException();
                                index += 4; value = (char)code; break;
                            default: throw new FormatException();
                        }
                    }
                    result.Append(value);
                }
                if (!closed) throw new FormatException();
                string decoded = result.ToString();
                _ = utf8.GetByteCount(decoded); // Reject unpaired escaped UTF-16 surrogates too.
                return decoded;
            }
            private void White()
            {
                while (index < text.Length && (text[index] == ' ' || text[index] == '\r' || text[index] == '\n' || text[index] == '\t')) index++;
            }
            private bool Take(char value)
            {
                if (index >= text.Length || text[index] != value) return false;
                index++; return true;
            }
            private void Require(char value) { if (!Take(value)) throw new FormatException(); }
        }

        private sealed class JsonWriter
        {
            private readonly StringBuilder text = new StringBuilder();
            private readonly Stack<bool> first = new Stack<bool>();
            private bool named;
            private void Before()
            {
                if (named) { named = false; return; }
                if (first.Count == 0) return;
                bool wasFirst = first.Pop(); if (!wasFirst) text.Append(','); first.Push(false);
            }
            public void BeginObject() { Before(); text.Append('{'); first.Push(true); }
            public void EndObject() { text.Append('}'); first.Pop(); }
            public void BeginArray() { Before(); text.Append('['); first.Push(true); }
            public void EndArray() { text.Append(']'); first.Pop(); }
            public void Name(string value) { Before(); Quote(value); text.Append(':'); named = true; }
            public void Text(string name, string value) { Name(name); Value(value); }
            public void Number(string name, long value) { Name(name); Before(); text.Append(value.ToString(CultureInfo.InvariantCulture)); }
            public void Value(string value) { Before(); Quote(value); }
            private void Quote(string value)
            {
                text.Append('"');
                foreach (char character in value)
                {
                    if (character == '"' || character == '\\') { text.Append('\\'); text.Append(character); }
                    else if (character < 0x20) { text.Append("\\u"); text.Append(((int)character).ToString("x4", CultureInfo.InvariantCulture)); }
                    else text.Append(character);
                }
                text.Append('"');
            }
            public override string ToString() => text.ToString();
        }
    }
}
