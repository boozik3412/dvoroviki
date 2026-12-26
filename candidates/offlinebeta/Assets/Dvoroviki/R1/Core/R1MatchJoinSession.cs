#nullable enable
using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Dvoroviki.R1.Wire;
using Newtonsoft.Json.Linq;
namespace Dvoroviki.R1.Client
{
    public sealed class R1MatchJoinSession
    {
        private readonly R1LocalProfile local; private readonly R1HttpApi api; private readonly WireCodec codec; private readonly JObject index;
        public string PendingId => index["pending"]?.Value<string>() ?? "";
        public bool HasPending => PendingId.Length > 0;
        public R1MatchJoinSession(R1LocalProfile local, R1HttpApi api, WireCodec codec)
        {
            this.local = local; this.api = api; this.codec = codec;
            if (local.ProfileKey == null) throw new InvalidOperationException("Original bound profile required for a match join.");
            index = local.ReadFeatureRecord("match-join-c05-index") ?? new JObject { ["schema"] = 1, ["profile_key"] = local.ProfileKey, ["slot"] = local.Slot, ["origin"] = api.Endpoint.AbsoluteUri, ["contract_sha256"] = WireContractPin.Sha256, ["pending"] = "", ["commands"] = new JArray() };
            Validate(index);
        }
        private void Validate(JObject record)
        { if (record["schema"]?.Value<int>() != 1 || record["profile_key"]?.Value<string>() != local.ProfileKey || record["slot"]?.Value<string>() != local.Slot || record["origin"]?.Value<string>() != api.Endpoint.AbsoluteUri || record["contract_sha256"]?.Value<string>() != WireContractPin.Sha256) throw new InvalidDataException("Unknown/binding-mismatched join retained, not reset."); }
        private void Binding(R1Credentials credentials)
        { credentials.ValidateAudience(api.Endpoint, api.InternalFixture); if (credentials.ProfileKey != local.ProfileKey) throw new R1ApiException("forbidden", 403); }
        public async Task<MatchReference> Begin(MatchJoin request, R1Credentials credentials, CancellationToken cancel)
        {
            Binding(credentials); if (HasPending) throw new InvalidOperationException("Recover original pending join before a different room.");
            byte[] bytes = codec.Encode(request); if (!Guid.TryParseExact(request.command_id, "D", out Guid id) || id == Guid.Empty) throw new ArgumentException("Canonical join command required.");
            var commands = index["commands"] as JArray ?? throw new InvalidDataException("Join journal retained."); if (commands.Count >= 1024) throw new IOException("Join journal capacity; history retained.");
            var record = new JObject { ["schema"] = 1, ["profile_key"] = local.ProfileKey, ["slot"] = local.Slot, ["origin"] = api.Endpoint.AbsoluteUri, ["contract_sha256"] = WireContractPin.Sha256, ["command_id"] = request.command_id, ["request"] = Convert.ToBase64String(bytes), ["state"] = "pending" };
            local.WriteFeatureRecord("match-join-c05-command-" + request.command_id, record); commands.Add(request.command_id); index["pending"] = request.command_id; local.WriteFeatureRecord("match-join-c05-index", index);
            return await Retry(credentials, cancel); // Both writes are durable before any HTTP send.
        }
        public async Task<MatchReference> Retry(R1Credentials credentials, CancellationToken cancel)
        {
            Binding(credentials); string id = PendingId; if (!Guid.TryParseExact(id, "D", out _)) throw new InvalidOperationException("No canonical pending join.");
            JObject record = local.ReadFeatureRecord("match-join-c05-command-" + id) ?? throw new InvalidDataException("Missing join retained, not replaced."); Validate(record);
            byte[] bytes = Convert.FromBase64String(record["request"]!.Value<string>()!); codec.ValidatePendingRequest<MatchJoin>(bytes);
            MatchJoin request = JObject.Parse(Encoding.UTF8.GetString(bytes)).ToObject<MatchJoin>()!;
            if (request.command_id != id || record["command_id"]?.Value<string>() != id) throw new InvalidDataException("Exact join command binding mismatch.");
            MatchReference reference;
            if (record["state"]?.Value<string>() == "rejected")
            {
                // Crash after a definitive rejection was stored but before
                // clearing the index must not send an already-terminal action.
                index["pending"] = ""; local.WriteFeatureRecord("match-join-c05-index", index);
                throw new R1ApiException(record["error_code"]?.Value<string>() ?? "protocol_error", record["error_status"]?.Value<int>() ?? 409);
            }
            try
            {
                reference = record["state"]?.Value<string>() == "acknowledged" ? record["response"]!.ToObject<MatchReference>()! : await api.ReplayAsync<MatchJoin, MatchReference>("/v1/matches", bytes, credentials, cancel);
                if (!Guid.TryParseExact(reference.match_id, "D", out Guid match) || match == Guid.Empty || reference.rules_version != request.rules_version || reference.seat < 0 || reference.seat >= request.participants || string.IsNullOrWhiteSpace(reference.room_code)) throw new R1ApiException("protocol_error", 0);
                local.SaveMatch(reference); // MatchReference is durable BEFORE ACK/pending clearance.
                record["response"] = JObject.FromObject(reference); record["state"] = "acknowledged"; local.WriteFeatureRecord("match-join-c05-command-" + id, record);
                index["pending"] = ""; local.WriteFeatureRecord("match-join-c05-index", index); return reference;
            }
            catch (R1ApiException error)
            {
                if (error.HttpStatus >= 400 && error.HttpStatus < 500 && error.HttpStatus != 401)
                { record["state"] = "rejected"; record["error_code"] = error.Code; record["error_status"] = error.HttpStatus; local.WriteFeatureRecord("match-join-c05-command-" + id, record); index["pending"] = ""; local.WriteFeatureRecord("match-join-c05-index", index); }
                throw;
            }
        }
    }
}
