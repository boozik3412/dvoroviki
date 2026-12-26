#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.Content;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Dvoroviki.R1.Wire
{
    public sealed class WireCodec
    {
        private readonly JObject definitions;
        private readonly JArray routes;
        private readonly HashSet<string> errorCodes;
        private readonly HashSet<string> requestTypes = new HashSet<string>(StringComparer.Ordinal) { "ConnectFrame", "MatchCommand" };
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
        private static JsonSerializer Serializer() => JsonSerializer.Create(new JsonSerializerSettings
        {
            TypeNameHandling = TypeNameHandling.None, MetadataPropertyHandling = MetadataPropertyHandling.Ignore,
            DateParseHandling = DateParseHandling.None, MissingMemberHandling = MissingMemberHandling.Ignore,
            NullValueHandling = NullValueHandling.Ignore, MaxDepth = 32, Culture = CultureInfo.InvariantCulture,
            Converters = new List<JsonConverter> { new MembershipConverter() }
        });
        public WireCodec(byte[] canonicalSchema)
        {
            if (MvpMigration.Hash(canonicalSchema) != WireContractPin.Sha256) throw new InvalidDataException("Canonical wire contract pin changed.");
            JObject contract = StrictContentJson.Object(Utf8.GetString(canonicalSchema));
            if (contract["contract_revision"]?.Value<string>() != WireContractPin.Revision) throw new InvalidDataException("Exact E02 consumer revision required.");
            definitions = (JObject)contract["$defs"]!;
            routes = (JArray)contract["http"]!;
            errorCodes = new HashSet<string>(contract["errors"]!["codes"]!.Values<string>().Select(x => x!), StringComparer.Ordinal);
            // The frozen common1.3 root list predates these delivered E02
            // implementation error codes. Keep an explicit bounded whitelist,
            // not arbitrary future/server text, for consumer control flow.
            errorCodes.UnionWith(new[] { "activity_in_progress", "decor_item_invalid", "equipment_slot_incompatible", "expedition_feature_unavailable", "hero_not_owned", "insufficient_sparks", "item_not_owned", "node_already_resolved", "node_not_open", "placement_incompatible", "state_unproven" });
            // OFFLINE37 producer uses the unchanged Error shape; only these bounded codes are additive.
            errorCodes.UnionWith(new[] { "channel_expired", "channel_revoked", "channel_disabled", "channel_unavailable", "completion_unknown" });
            foreach (JToken route in routes)
            {
                string? reference = route["request"]?.Type == JTokenType.Object ? route["request"]!["$ref"]?.Value<string>() : null;
                if (reference != null) requestTypes.Add(reference.Substring("#/$defs/".Length));
            }
        }
        public string KnownErrorCode(string code) => errorCodes.Contains(code) ? code : "server_error";
        public string ValidateRoute(string method, string path, string? requestSchema, string replySchema)
        {
            if (!path.StartsWith("/", StringComparison.Ordinal) || path.StartsWith("//", StringComparison.Ordinal) ||
                path.IndexOfAny(new[] { '\\', '#', '\r', '\n' }) >= 0) throw new ArgumentException("Invalid canonical route.");
            string[] pathParts = path.Split('?')[0].Split('/');
            foreach (JToken route in routes)
            {
                if (route["method"]!.Value<string>() != method) continue;
                string[] template = route["path"]!.Value<string>()!.Split('/');
                if (template.Length != pathParts.Length) continue;
                bool matches = true;
                var pathValues = new JObject();
                for (int i = 0; i < template.Length; i++)
                {
                    bool parameter = template[i].StartsWith("{", StringComparison.Ordinal);
                    if (parameter) pathValues[template[i].Trim('{', '}')] = Uri.UnescapeDataString(pathParts[i]);
                    else if (template[i] != pathParts[i]) { matches = false; break; }
                }
                if (!matches) continue;
                string? expectedRequest = route["request"]?.Type == JTokenType.Object ? route["request"]!["$ref"]!.Value<string>()!.Substring(8) : null;
                string? responseReference = route["response"]?["$ref"]?.Value<string>();
                if (responseReference == null) throw new InvalidDataException("Endpoint response schema is not frozen; no request is sent.");
                string expectedReply = responseReference.Substring(8);
                if (expectedRequest != requestSchema || expectedReply != replySchema) throw new InvalidDataException("Typed request/response does not match the canonical route.");
                Validate(pathValues, (JObject)route["path_parameters"]!, true, "path");
                var query = new JObject();
                if (path.IndexOf('?') >= 0)
                    foreach (string part in path.Substring(path.IndexOf('?') + 1).Split('&'))
                    {
                        string[] pair = part.Split(new[] { '=' }, 2);
                        if (pair.Length != 2) throw new InvalidDataException("Invalid query encoding.");
                        string key = Uri.UnescapeDataString(pair[0]);
                        if (query.Property(key) != null) throw new InvalidDataException("Duplicate query parameter.");
                        query[key] = Uri.UnescapeDataString(pair[1]);
                    }
                Validate(query, (JObject)route["query"]!, true, "query");
                return route["auth"]!.Value<string>()!;
            }
            throw new InvalidDataException("Unregistered canonical endpoint.");
        }
        public byte[] Encode<T>(T request) where T : class
        {
            string schema = typeof(T).Name;
            if (!requestTypes.Contains(schema)) throw new InvalidDataException("Not a registered canonical request.");
            if (request is MatchCommand command) ValidatePayload(command);
            JToken value = JToken.FromObject(request, Serializer());
            Validate(value, Definition(schema), true, schema);
            byte[] bytes = Utf8.GetBytes(value.ToString(Formatting.None));
            if (bytes.Length > (request is MatchCommand || request is ConnectFrame ? 16384 : 2 * 1024 * 1024))
                throw new InvalidDataException("Wire request exceeds frame bounds.");
            return bytes;
        }
        public T Decode<T>(byte[] reply) where T : class
        {
            if (reply.Length > 2 * 1024 * 1024) throw new InvalidDataException("Wire reply exceeds bounds.");
            JObject value = StrictContentJson.Object(Utf8.GetString(reply), 2 * 1024 * 1024);
            Validate(value, Definition(typeof(T).Name), false, typeof(T).Name);
            T decoded = value.ToObject<T>(Serializer()) ?? throw new InvalidDataException("Empty typed reply.");
            if (decoded is Receipt receipt) ValidateReceipt(receipt);
            if (decoded is MatchSnapshot snapshot) ValidateSnapshot(snapshot);
            if (decoded is MatchReply ack) ValidateSnapshot(ack.snapshot);
            return decoded;
        }
        public void ValidatePendingRequest<T>(byte[] bytes) where T : class
        {
            if (!requestTypes.Contains(typeof(T).Name)) throw new InvalidDataException("Unknown queued request type.");
            if (bytes.Length > 2 * 1024 * 1024) throw new InvalidDataException("Queued request exceeds bounds.");
            Validate(StrictContentJson.Object(Utf8.GetString(bytes), 2 * 1024 * 1024), Definition(typeof(T).Name), true, typeof(T).Name);
        }
        private JObject Definition(string name) => definitions[name] as JObject ?? throw new InvalidDataException("Unknown canonical schema.");
        private void Validate(JToken value, JObject schema, bool request, string path)
        {
            if (schema["$ref"] != null)
            {
                string reference = schema["$ref"]!.Value<string>()!;
                if (!reference.StartsWith("#/$defs/", StringComparison.Ordinal)) throw new InvalidDataException("External schema references are forbidden.");
                Validate(value, Definition(reference.Substring(8)), request, path); return;
            }
            if (schema["oneOf"] is JArray alternatives)
            {
                int matches = 0;
                foreach (JObject alternative in alternatives)
                { try { Validate(value, alternative, request, path); matches++; } catch (InvalidDataException) { continue; } }
                if (matches != 1) throw new InvalidDataException("Wire union mismatch at " + path);
                return;
            }
            if (schema["const"] is JToken constant && !JToken.DeepEquals(value, constant)) throw new InvalidDataException("Wire constant mismatch at " + path);
            string[] kinds = schema["type"] is JArray multiple ? multiple.Values<string>().Select(x => x!).ToArray() :
                schema["type"] != null ? new[] { schema["type"]!.Value<string>()! } : Array.Empty<string>();
            bool matchesType = kinds.Length == 0 || kinds.Any(kind => kind == "object" ? value.Type == JTokenType.Object : kind == "array" ? value.Type == JTokenType.Array :
                kind == "string" ? value.Type == JTokenType.String : kind == "integer" ? value.Type == JTokenType.Integer :
                kind == "boolean" ? value.Type == JTokenType.Boolean : kind == "null" && value.Type == JTokenType.Null);
            if (!matchesType) throw new InvalidDataException("Wire field type mismatch at " + path);
            if (value.Type == JTokenType.Null) return;
            bool compatibleVersion = !request && path.EndsWith(".contract_version", StringComparison.Ordinal) && value.Type == JTokenType.String &&
                System.Text.RegularExpressions.Regex.IsMatch(value.Value<string>()!, "^r1-wire-1\\.[0-9]+\\.[0-9]+$");
            if (schema["enum"] is JArray options && !options.Any(x => JToken.DeepEquals(x, value)) && !compatibleVersion)
                throw new InvalidDataException("Unknown wire value/version at " + path);
            if (value is JObject obj)
            {
                JObject properties = schema["properties"] as JObject ?? new JObject();
                foreach (string required in (schema["required"] as JArray ?? new JArray()).Values<string>().Select(x => x!))
                    if (obj.Property(required, StringComparison.Ordinal) == null) throw new InvalidDataException("Missing required wire field at " + path);
                foreach (JProperty property in obj.Properties())
                {
                    if (properties[property.Name] is JObject child) Validate(property.Value, child, request, path + "." + property.Name);
                    else if (request && schema["additionalProperties"]?.Value<bool>() == false) throw new InvalidDataException("Unknown request field at " + path);
                }
            }
            else if (value is JArray array)
            {
                if (schema["maxItems"] != null && array.Count > schema["maxItems"]!.Value<int>() || schema["minItems"] != null && array.Count < schema["minItems"]!.Value<int>())
                    throw new InvalidDataException("Wire array bound at " + path);
                if (schema["items"] is JObject item) foreach (JToken entry in array) Validate(entry, item, request, path + "[]");
            }
            else if (value.Type == JTokenType.Integer)
            {
                decimal number;
                try { number = value.Value<decimal>(); } catch (Exception error) when (error is OverflowException || error is InvalidCastException) { throw new InvalidDataException("Wire integer bound at " + path); }
                if (number > long.MaxValue || number < long.MinValue || schema["minimum"] != null && number < schema["minimum"]!.Value<decimal>() ||
                    schema["maximum"] != null && number > schema["maximum"]!.Value<decimal>()) throw new InvalidDataException("Wire integer bound at " + path);
            }
            else if (value.Type == JTokenType.String)
            {
                string text = value.Value<string>()!;
                if (schema["maxLength"] != null && text.Length > schema["maxLength"]!.Value<int>()) throw new InvalidDataException("Wire string bound at " + path);
                string? format = schema["format"]?.Value<string>();
                if (format == "uuid" && !Guid.TryParseExact(text, "D", out _)) throw new InvalidDataException("Invalid UUID at " + path);
                if (format == "date-time" && !DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out _)) throw new InvalidDataException("Invalid timestamp at " + path);
            }
        }
        private static void ValidatePayload(MatchCommand command)
        {
            bool valid = command.action == "chalk.move" ? command.payload is ChalkMove : command.action == "varezhka.choose" || command.action == "varezhka.signal" ? command.payload is Direction :
                command.action == "support" ? command.payload is Preset :
                command.action == "automatics.submit" ? command.payload is AutomaticSubmission :
                (command.action == "ready" || command.action == "cancel") && command.payload is Empty;
            if (!valid) throw new InvalidDataException("Action and typed payload disagree.");
        }
        private static void ValidateReceipt(Receipt receipt)
        {
            bool zero = receipt.status == "rejected" || receipt.status == "pending_review";
            if (zero && (receipt.xp_delta != 0 || receipt.sparks_delta != 0 || receipt.expedition_delta != 0 || receipt.trust_delta != 0 || receipt.hero_xp.Any(x => x.xp != 0)))
                throw new InvalidDataException("Non-granted receipt cannot grant progress.");
            if (receipt.reward_state != "granted" && (receipt.xp_delta != 0 || receipt.sparks_delta != 0))
                throw new InvalidDataException("Unconfigured or zero reward cannot grant XP/currency.");
            if (receipt.hero_xp.Select(x => x.hero_id).Distinct().Count() != receipt.hero_xp.Length || receipt.hero_xp.Sum(x => x.xp) != receipt.xp_delta)
                throw new InvalidDataException("Receipt XP conservation/binding mismatch.");
        }
        private static void ValidateSnapshot(MatchSnapshot snapshot)
        {
            if (snapshot.seats.Length > 4 || snapshot.seats.Select(x => x.seat).Distinct().Count() != snapshot.seats.Length ||
                !snapshot.seats.Any(x => x.seat == snapshot.self_seat)) throw new InvalidDataException("Invalid participant projection.");
            if (snapshot.chalk != null && (snapshot.chalk.board.Length != 25 || snapshot.chalk.clocks_ms.Length != 2 || snapshot.chalk.current_seat > 1 ||
                snapshot.chalk.winning_line.Any(x => x.row > 4 || x.column > 4))) throw new InvalidDataException("Invalid authoritative board shape.");
            if (snapshot.private_clue != null && (snapshot.mode != "varezhka" || snapshot.varezhka == null || snapshot.varezhka.observer_seat != snapshot.self_seat))
                throw new InvalidDataException("Private clue outside own observer projection.");
        }
    }
}
