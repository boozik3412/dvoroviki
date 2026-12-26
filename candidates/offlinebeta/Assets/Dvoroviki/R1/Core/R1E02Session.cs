#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Dvoroviki.R1.Wire;
using Newtonsoft.Json.Linq;
namespace Dvoroviki.R1.Client
{
    /// <summary>E02 authoritative views and a separate versioned exact-command
    /// journal. Doesnot rewrite legacy queues, grant items or adjust the wallet.</summary>
    public sealed class R1E02Session
    {
        public const string Rules = "r1-expeditions-20261022.1", MappingVersion = "r1-expedition-map-20261022.1";
        private readonly R1LocalProfile local;
        private readonly R1HttpApi api;
        private readonly WireCodec codec;
        private readonly Func<string, byte[]> readFrozen;
        private JObject index;
        public E02State? State { get; private set; }
        public E02Mapping? Mapping { get; private set; }
        public E02Inventory? Inventory { get; private set; }
        public E02DecorCatalogue? Decor { get; private set; }
        public E02Headquarters? Headquarters { get; private set; }
        public E02Event? CurrentEvent { get; private set; }
        public Receipt? LastReceipt { get; private set; }
        public bool Offline { get; private set; }
        public string LastError { get; private set; } = "";
        public string PendingId => index["pending"]?.Value<string>() ?? "";
        public bool HasPending => PendingId.Length > 0;
        public bool Ready { get; private set; }
        public R1E02Session(R1LocalProfile local, R1HttpApi api, WireCodec codec, Func<string, byte[]> readFrozen)
        {
            this.local = local; this.api = api; this.codec = codec; this.readFrozen = readFrozen;
            if (local.ProfileKey == null) throw new InvalidOperationException("Bind the original server profile before E02 state.");
            index = local.ReadFeatureRecord("e02-c04-index") ?? new JObject { ["schema"] = 1, ["slot"] = local.Slot, ["profile_key"] = local.ProfileKey, ["commands"] = new JArray(), ["pending"] = "" };
            if (index["schema"]?.Value<int>() != 1 || index["slot"]?.Value<string>() != local.Slot || index["profile_key"]?.Value<string>() != local.ProfileKey || index["commands"] is not JArray)
                throw new InvalidDataException("Unknown E02 queue retained; no reset.");
            JObject? cache = local.ReadFeatureRecord("e02-c04-cache");
            if (cache != null)
            {
                if (cache["schema"]?.Value<int>() != 1 || cache["profile_key"]?.Value<string>() != local.ProfileKey || cache["contract_sha256"]?.Value<string>() != WireContractPin.Sha256)
                    throw new InvalidDataException("Unknown E02 cache retained; no adoption.");
                State = cache["state"]?.ToObject<E02State>(); Mapping = cache["mapping"]?.ToObject<E02Mapping>(); Inventory = cache["inventory"]?.ToObject<E02Inventory>();
                Decor = cache["decor"]?.ToObject<E02DecorCatalogue>(); Headquarters = cache["headquarters"]?.ToObject<E02Headquarters>();
                CurrentEvent = cache["event"]?.ToObject<E02Event>(); LastReceipt = cache["receipt"]?.ToObject<Receipt>(); Offline = true;
            }
        }
        private void Binding(R1Credentials credentials)
        {
            credentials.ValidateAudience(api.Endpoint, api.InternalFixture);
            if (credentials.ProfileKey != local.ProfileKey) throw new R1ApiException("forbidden", 403);
        }
        public async Task Refresh(R1Credentials credentials, CancellationToken cancel)
        {
            Binding(credentials);
            try
            {
                E02Capabilities capabilities = await api.GetAsync<E02Capabilities>("/v1/expeditions/capabilities", credentials, cancel);
                if (capabilities.rules_version != Rules || capabilities.mapping_version != MappingVersion || capabilities.region_count != 3 || capabilities.node_count != 12 || capabilities.decor_count != 12 || capabilities.numeric_bonus != 0)
                    throw new R1ApiException("upgrade_required", 0);
                Mapping = await api.GetAsync<E02Mapping>("/v1/expeditions/catalogue", credentials, cancel);
                State = await api.GetAsync<E02State>("/v1/expeditions", credentials, cancel);
                Inventory = await api.GetAsync<E02Inventory>("/v1/inventory", credentials, cancel);
                Decor = await api.GetAsync<E02DecorCatalogue>("/v1/decor/catalog", credentials, cancel);
                Headquarters = await api.GetAsync<E02Headquarters>("/v1/headquarters/decor", credentials, cancel);
                if (Mapping.mapping_version != MappingVersion || Mapping.rules_version != Rules || State.mapping_version != MappingVersion || Inventory.mapping_version != MappingVersion || Decor.mapping_version != MappingVersion || Headquarters.mapping_version != MappingVersion || Mapping.nodes.Length != 12 || Decor.items.Length != 12)
                    throw new R1ApiException("protocol_error", 0);
                foreach (E02MapNode node in Mapping.nodes) ValidateSource(node.source_path, node.source_sha256);
                local.SaveSnapshot(await api.GetProfileAsync(credentials, cancel));
                Ready = true; Offline = false; LastError = ""; Cache();
            }
            catch (R1ApiException error) { Offline = IsUncertain(error); LastError = error.Code; throw; }
        }
        private void ValidateSource(string path, string hash)
        {
            if (!path.StartsWith("events/", StringComparison.Ordinal) || !path.EndsWith(".json", StringComparison.Ordinal) || path.Contains('\\') || path.Split('/').Any(part => part == ".." || part == "." || part.Length == 0)) throw new InvalidDataException("Frozen event source path mismatch.");
            if (MvpMigration.Hash(readFrozen(path)) != hash) throw new InvalidDataException("Event bytes differ from the frozen content; no editorial rewrite.");
        }
        private long Revision => local.CachedProfile?.revision ?? throw new InvalidOperationException("Authoritative cached profile required.");
        public Task Open(string nodeId, R1Credentials credentials, CancellationToken cancel) => Begin("node_open", "/v1/expeditions/nodes/" + Id(nodeId) + "/open", new E02NodeOpen { command_id = Guid.NewGuid().ToString("D"), expected_revision = Revision }, credentials, cancel);
        public Task Resolve(string eventId, long choice, R1Credentials credentials, CancellationToken cancel) => Begin("event_resolve", "/v1/expeditions/events/" + Id(eventId) + "/resolve", new E02EventResolve { command_id = Guid.NewGuid().ToString("D"), event_id = Guid.NewGuid().ToString("D"), expected_revision = Revision, reply_order = choice }, credentials, cancel);
        public Task Purchase(string item, R1Credentials credentials, CancellationToken cancel) => Begin("decor_purchase", "/v1/decor/purchases", Item(item), credentials, cancel);
        public Task Place(string item, string placement, R1Credentials credentials, CancellationToken cancel) => Begin("decor_place", "/v1/headquarters/decor/place", new E02Place { command_id = Guid.NewGuid().ToString("D"), event_id = Guid.NewGuid().ToString("D"), expected_revision = Revision, item_id = Id(item), placement = placement }, credentials, cancel);
        public Task Remove(string item, R1Credentials credentials, CancellationToken cancel) => Begin("decor_remove", "/v1/headquarters/decor/remove", Item(item), credentials, cancel);
        private E02ItemMutation Item(string item) => new E02ItemMutation { command_id = Guid.NewGuid().ToString("D"), event_id = Guid.NewGuid().ToString("D"), expected_revision = Revision, item_id = Id(item) };
        public Task Equip(string hero, string? module, string? talisman, R1Credentials credentials, CancellationToken cancel) => Begin("hero_equipment", "/v1/inventory/equip", new E02Equip { command_id = Guid.NewGuid().ToString("D"), event_id = Guid.NewGuid().ToString("D"), expected_revision = Revision, hero_id = Id(hero), module_item_id = module == null ? null : Id(module), talisman_item_id = talisman == null ? null : Id(talisman) }, credentials, cancel);
        private async Task Begin<T>(string kind, string route, T request, R1Credentials credentials, CancellationToken cancel) where T : class
        {
            Binding(credentials); if (!Ready && State == null) throw new InvalidOperationException("Load exact E02 capabilities and state first.");
            if (HasPending) throw new InvalidOperationException("Resolve the original pending E02 request before a different action.");
            byte[] bytes = codec.Encode(request); JObject value = JObject.Parse(Encoding.UTF8.GetString(bytes)); string id = Id(value["command_id"]!.Value<string>()!);
            var commands = (JArray)index["commands"]!; if (commands.Count >= 4096) throw new IOException("E02 journal capacity; existing commands retained.");
            var record = new JObject { ["schema"] = 1, ["profile_key"] = credentials.ProfileKey, ["slot"] = local.Slot, ["command_id"] = id, ["contract_sha256"] = WireContractPin.Sha256,
                ["kind"] = kind, ["route"] = route, ["request_type"] = typeof(T).Name, ["request"] = Convert.ToBase64String(bytes), ["state"] = "pending" };
            local.WriteFeatureRecord("e02-c04-command-" + id, record);
            commands.Add(id); index["pending"] = id; local.WriteFeatureRecord("e02-c04-index", index); // Both durable before first HTTP send.
            await Retry(credentials, cancel);
        }
        public async Task Retry(R1Credentials credentials, CancellationToken cancel)
        {
            Binding(credentials); if (!HasPending) return;
            string id = Id(PendingId); JObject record = local.ReadFeatureRecord("e02-c04-command-" + id) ?? throw new InvalidDataException("Pending command missing; no empty fallback.");
            if (record["schema"]?.Value<int>() != 1 || record["profile_key"]?.Value<string>() != credentials.ProfileKey || record["slot"]?.Value<string>() != local.Slot || record["command_id"]?.Value<string>() != id || record["contract_sha256"]?.Value<string>() != WireContractPin.Sha256)
                throw new InvalidDataException("Pending E02 identity/schema mismatch; retained.");
            if (record["state"]?.Value<string>() == "acknowledged" || record["state"]?.Value<string>() == "rejected")
            {
                string? rejected = record["error_code"]?.Value<string>();
                if (record["state"]!.Value<string>() == "acknowledged")
                {
                    if (record["request_type"]?.Value<string>() == nameof(E02NodeOpen)) { CurrentEvent = record["response"]!.ToObject<E02Event>()!; ValidateEvent(CurrentEvent); }
                    else LastReceipt = record["response"]!.ToObject<Receipt>()!;
                    Cache();
                }
                index["pending"] = ""; local.WriteFeatureRecord("e02-c04-index", index); await Refresh(credentials, cancel); LastError = rejected ?? ""; return;
            }
            byte[] bytes = Convert.FromBase64String(record["request"]!.Value<string>()!); string path = record["route"]!.Value<string>()!;
            JObject payload = JObject.Parse(Encoding.UTF8.GetString(bytes)); if (payload["command_id"]?.Value<string>() != id) throw new InvalidDataException("Exact command binding mismatch.");
            try
            {
                switch (record["request_type"]!.Value<string>())
                {
                    case nameof(E02NodeOpen): CurrentEvent = await api.ReplayAsync<E02NodeOpen, E02Event>(path, bytes, credentials, cancel); ValidateEvent(CurrentEvent); if (path != "/v1/expeditions/nodes/" + CurrentEvent.node_id + "/open") throw new R1ApiException("protocol_error", 0); record["response"] = JObject.FromObject(CurrentEvent); break;
                    case nameof(E02EventResolve): LastReceipt = await api.ReplayAsync<E02EventResolve, Receipt>(path, bytes, credentials, cancel); record["response"] = JObject.FromObject(LastReceipt); break;
                    case nameof(E02ItemMutation): LastReceipt = await api.ReplayAsync<E02ItemMutation, Receipt>(path, bytes, credentials, cancel); record["response"] = JObject.FromObject(LastReceipt); break;
                    case nameof(E02Place): LastReceipt = await api.ReplayAsync<E02Place, Receipt>(path, bytes, credentials, cancel); record["response"] = JObject.FromObject(LastReceipt); break;
                    case nameof(E02Equip): LastReceipt = await api.ReplayAsync<E02Equip, Receipt>(path, bytes, credentials, cancel); record["response"] = JObject.FromObject(LastReceipt); break;
                    default: throw new InvalidDataException("Unknown E02 command kind; no reinterpretation.");
                }
                if (record["request_type"]!.Value<string>() != nameof(E02NodeOpen))
                    await ProveReceipt(record, payload, path, credentials, cancel);
                if (record["request_type"]!.Value<string>() != nameof(E02NodeOpen))
                {
                    E02Operation operation = LastReceipt!.operation!; string expected = record["kind"]!.Value<string>() == "event_resolve" ? "expedition_node" : record["kind"]!.Value<string>()!;
                    if (operation.kind != expected || payload["item_id"] != null && operation.item_id != payload["item_id"]!.Value<string>() || payload["hero_id"] != null && operation.hero_gear?.hero_id != payload["hero_id"]!.Value<string>()) throw new R1ApiException("protocol_error", 0);
                    if (expected == "expedition_node" && path != "/v1/expeditions/events/" + operation.runtime_event_id + "/resolve") throw new R1ApiException("protocol_error", 0);
                }
                record["state"] = "acknowledged"; local.WriteFeatureRecord("e02-c04-command-" + id, record); Cache();
                index["pending"] = ""; local.WriteFeatureRecord("e02-c04-index", index); LastError = "";
            }
            catch (R1ApiException error)
            {
                LastError = error.Code; Offline = IsUncertain(error);
                if (!Offline && error.HttpStatus >= 400 && error.HttpStatus < 500 && error.HttpStatus != 401)
                { record["state"] = "rejected"; record["error_code"] = error.Code; local.WriteFeatureRecord("e02-c04-command-" + id, record); index["pending"] = ""; local.WriteFeatureRecord("e02-c04-index", index); }
                throw; // Unknown commit/auth retry always retains original request bytes/id.
            }
            await Refresh(credentials, cancel); // Authoritative new views, no local wallet/items delta.
        }
        public async Task<E02Event> ReadEvent(string runtimeId, long? choice, R1Credentials credentials, CancellationToken cancel)
        {
            Binding(credentials);
            try
            {
                var value = await api.GetAsync<E02Event>("/v1/expeditions/events/" + Id(runtimeId) + (choice.HasValue ? "?reply_order=" + choice.Value : ""), credentials, cancel);
                if (value.runtime_event_id != runtimeId) throw new R1ApiException("protocol_error", 0); ValidateEvent(value); CurrentEvent = value; Offline = false; if (!HasPending) LastError = ""; Cache(); return value;
            }
            catch (R1ApiException error) { Offline = IsUncertain(error); LastError = error.Code; throw; }
        }
        private async Task ProveReceipt(JObject record, JObject payload, string path, R1Credentials credentials, CancellationToken cancel)
        {
            Receipt receipt = LastReceipt ?? throw new R1ApiException("protocol_error", 0);
            string kind = record["kind"]!.Value<string>()!;
            bool sourceUnique = kind == "decor_purchase" || kind == "event_resolve";
            if (!sourceUnique)
            {
                if (receipt.event_id != payload["event_id"]?.Value<string>() || receipt.operation?.mapping_version != MappingVersion) throw new R1ApiException("protocol_error", 0);
                return;
            }
            // GET is authorized by this exact profile session. Frozen E02 only
            // exposes the receipt to its owner; operation+source+choice are then
            // verified independently. A GET failure is NOT a noncommit POST ACK.
            Receipt canonical;
            try { canonical = await api.GetAsync<Receipt>("/v1/receipts/" + Id(receipt.receipt_id), credentials, cancel); }
            catch (R1ApiException error) when (error.HttpStatus == 0 || error.HttpStatus >= 500 || error.HttpStatus == 401) { throw; }
            catch (R1ApiException) { throw new R1ApiException("protocol_error", 0); }
            if (!JToken.DeepEquals(JObject.FromObject(receipt), JObject.FromObject(canonical)) || receipt.status != "accepted" || receipt.rules_version != Rules || receipt.operation?.mapping_version != MappingVersion)
                throw new R1ApiException("protocol_error", 0);
            E02Operation operation = receipt.operation!; string source;
            if (kind == "decor_purchase")
            {
                string item = Id(payload["item_id"]!.Value<string>()!);
                if (path != "/v1/decor/purchases" || operation.kind != "decor_purchase" || operation.item_id != item) throw new R1ApiException("protocol_error", 0);
                source = "decor_purchase:" + item;
            }
            else
            {
                E02MapNode? node = Mapping?.nodes.SingleOrDefault(x => path == "/v1/expeditions/events/" + x.runtime_event_id + "/resolve");
                if (node == null || operation.kind != "expedition_node" || operation.node_id != node.node_id || operation.region_id != node.region_id || operation.runtime_event_id != node.runtime_event_id || operation.choice_order != payload["reply_order"]?.Value<long>()) throw new R1ApiException("protocol_error", 0);
                source = "expedition_node:" + node.node_id;
            }
            record["terminal_proof"] = new JObject { ["kind"] = "authorized_canonical_source_receipt", ["profile_key"] = credentials.ProfileKey, ["origin"] = api.Endpoint.AbsoluteUri, ["source_key"] = source,
                ["request_event_id"] = payload["event_id"]!.Value<string>(), ["canonical_event_id"] = receipt.event_id, ["receipt_id"] = receipt.receipt_id,
                ["choice_order"] = operation.choice_order, ["canonical_sha256"] = MvpMigration.Hash(Encoding.UTF8.GetBytes(JObject.FromObject(canonical).ToString(Newtonsoft.Json.Formatting.None))) };
        }
        private void ValidateEvent(E02Event value)
        {
            E02MapNode? node = Mapping?.nodes.SingleOrDefault(x => x.runtime_event_id == value.runtime_event_id && x.node_id == value.node_id);
            if (node == null || value.mapping_version != MappingVersion || value.rules_version != Rules || node.source_event_id != value.source_event_id || node.source_sha256 != value.source_sha256)
                throw new R1ApiException("protocol_error", 0);
            ValidateSource(node.source_path, node.source_sha256);
        }
        public Task<E02ActivitySnapshot> ActivitySnapshot(string lease, R1Credentials credentials, CancellationToken cancel)
        { Binding(credentials); return api.GetAsync<E02ActivitySnapshot>("/v1/expeditions/activity/" + Id(lease), credentials, cancel); }
        private void Cache() => local.WriteFeatureRecord("e02-c04-cache", new JObject { ["schema"] = 1, ["profile_key"] = local.ProfileKey, ["contract_sha256"] = WireContractPin.Sha256,
            ["state"] = State == null ? null : JObject.FromObject(State), ["mapping"] = Mapping == null ? null : JObject.FromObject(Mapping), ["inventory"] = Inventory == null ? null : JObject.FromObject(Inventory),
            ["decor"] = Decor == null ? null : JObject.FromObject(Decor), ["headquarters"] = Headquarters == null ? null : JObject.FromObject(Headquarters), ["event"] = CurrentEvent == null ? null : JObject.FromObject(CurrentEvent), ["receipt"] = LastReceipt == null ? null : JObject.FromObject(LastReceipt) });
        private static string Id(string value) { if (!Guid.TryParseExact(value, "D", out Guid id) || id == Guid.Empty) throw new ArgumentException("Canonical E02 identifier required."); return value; }
        private static bool IsUncertain(R1ApiException error) => error.HttpStatus == 0 || error.HttpStatus >= 500 || error.Code == "completion_unknown" || error.Code == "network_timeout" || error.Code == "network_unavailable" || error.Code == "protocol_error";
    }
}
