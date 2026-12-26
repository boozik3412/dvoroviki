#nullable enable
using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Dvoroviki.Activity.Client;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.Wire;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Dvoroviki.R1.Platform
{
    /// <summary>C02 durable native screen-off collection. Unity UI lifecycle is not collection lifecycle.</summary>
    public sealed class R1MeasuredWalkSession : IDisposable
    {
        private readonly R1LocalProfile local;
        private readonly R1HttpApi api;
        private readonly WireCodec codec;
        private readonly C02NativeWalk collector = new C02NativeWalk();
        private C01LegacyWalkSession? legacy;
        private JObject? draft, snapshot;
        private float nextRead;
        private bool disposed;
        private string probeFailure = "";
        public R1MeasuredWalkSession(R1LocalProfile local, R1HttpApi api, WireCodec codec)
        {
            this.local = local; this.api = api; this.codec = codec;
            draft = local.ReadFeatureRecord("walk-c02");
            if (draft != null && (draft["schema"]?.Value<int>() != 2 || draft["slot"]?.Value<string>() != local.Slot))
                throw new InvalidDataException("Unknown C02 walk retained; no reset.");
            JObject? prior = local.ReadFeatureRecord("walk");
            if (prior != null && prior["state"]?.Value<string>() != "acknowledged")
            {
                // Exact old queue/lease is reconciled by its original version. It
                // cannot be adopted as a C02 capture, silently dropped or copied to B.
                if (draft != null && State != "acknowledged") throw new InvalidDataException("Two unresolved walk versions retained.");
                legacy = new C01LegacyWalkSession(local, api, codec);
            }
        }
        public string Slot => local.Slot;
        public string LeaseId => draft?["lease"]?["lease_id"]?.Value<string>() ?? "";
        public bool IsLegacy => legacy != null;
        public string State => legacy?.State ?? draft?["state"]?.Value<string>() ?? "idle";
        public bool IsRecording => legacy?.IsRecording ?? (State == "starting_native" || State == "measuring" || State == "closing");
        public CounterAvailability Capability => collector.Capability;
        public bool NotificationGranted => collector.NotificationGranted;
        public string Interruption => probeFailure.Length > 0 ? probeFailure : legacy?.Interruption ?? draft?["interruption"]?.Value<string>() ?? "";
        public long MeasuredSteps => legacy?.MeasuredSteps ?? snapshot?["measured_steps"]?.Value<long>() ?? draft?["last_measured"]?.Value<long>() ?? 0;
        public bool HasBaseline => legacy?.HasBaseline ?? snapshot?["has_baseline"]?.Value<bool>() ?? draft?["last_baseline"]?.Value<bool>() ?? false;
        public string ReceiptStatus => legacy?.ReceiptStatus ?? draft?["receipt"]?["status"]?.Value<string>() ?? "";
        public string ReceiptRewardState => legacy?.ReceiptRewardState ?? draft?["receipt"]?["reward_state"]?.Value<string>() ?? "";
        public string ReceiptId => legacy?.ReceiptId ?? draft?["receipt"]?["receipt_id"]?.Value<string>() ?? "";
        public CounterAvailability RequestPermission() => collector.RequestActivityPermission();
        public void RequestNotificationPermission() => collector.RequestNotificationPermission();
        public async Task Start(R1Credentials credentials, IDeviceProof proof, string region, CancellationToken cancel)
        {
            ThrowDisposed();
            if (legacy != null) throw new InvalidOperationException("Finish the preserved C01 result first.");
            if (IsRecording) return;
            bool resumeNative = State == "native_start_unconfirmed" || State == "interrupted";
            if (State != "idle" && State != "acknowledged" && State != "starting_lease" && !resumeNative) throw new InvalidOperationException("Reconcile the original native lease before another walk.");
            if (Capability != CounterAvailability.Ready) throw new R1ApiException("capability_unavailable", 0);
            string key = MvpMigration.Hash(Convert.FromBase64String(proof.PublicKeySpkiBase64));
            if (draft == null || State == "acknowledged")
            {
                ProfileState profile = await api.GetProfileAsync(credentials, cancel); local.SaveSnapshot(profile);
                ActivityStart start = R1MeasuredWalkAdapter.PrepareStart(Guid.NewGuid(), profile.revision, key, region, Capability);
                draft = new JObject { ["schema"] = 2, ["slot"] = Slot, ["profile_key"] = credentials.ProfileKey,
                    ["fingerprint"] = key, ["state"] = "starting_lease", ["capture_id"] = Guid.NewGuid().ToString("N"),
                    ["start_request"] = Convert.ToBase64String(codec.Encode(start)) };
                snapshot = null;
                Persist(); // Before first HTTP byte; a lost lease reply is exact-retried.
            }
            Validate(credentials, key);
            byte[] bytes = Convert.FromBase64String(draft!["start_request"]!.Value<string>()!);
            ActivityLease lease = resumeNative ? draft["lease"]!.ToObject<ActivityLease>()! : await api.ReplayAsync<ActivityStart, ActivityLease>("/v1/activity/start", bytes, credentials, cancel);
            if (!DateTimeOffset.TryParse(lease.expires_utc, out DateTimeOffset expires) || expires <= DateTimeOffset.UtcNow)
                throw new R1ApiException("ticket_expired", 0);
            long remaining = Math.Min(86_400_000L, (long)(expires - DateTimeOffset.UtcNow).TotalMilliseconds);
            if (remaining <= 0) throw new R1ApiException("ticket_expired", 0);
            var binding = new JObject { ["schema"] = 2, ["capture_id"] = draft["capture_id"]!.Value<string>(), ["slot"] = Slot,
                ["profile_scope"] = MvpMigration.Hash(Encoding.UTF8.GetBytes(credentials.ProfileKey)), ["lease_id"] = lease.lease_id,
                ["device_key"] = key, ["expires_utc_ms"] = expires.ToUnixTimeMilliseconds(), ["remaining_ms"] = remaining, ["rules_version"] = lease.rules_version };
            draft["lease"] = JObject.FromObject(lease); draft["binding"] = binding; draft["state"] = "starting_native";
            draft["native_requested_utc"] = DateTimeOffset.UtcNow.ToString("o"); Persist();
            try { collector.Start(binding); }
            catch { draft["state"] = "native_start_unconfirmed"; Persist(); throw; }
            nextRead = 0;
        }
        public void Tick()
        {
            if (disposed || legacy != null || draft?["binding"] == null || State == "pending" || State == "acknowledged" || Time.realtimeSinceStartup < nextRead) return;
            nextRead = Time.realtimeSinceStartup + 1f;
            try { ReadNative(false); probeFailure = ""; }
            catch { probeFailure = "NativeJournalUnavailable"; } // Retain state/queue, never turn an unreadable journal into zero steps.
        }
        private JObject ReadNative(bool full)
        {
            JObject value = collector.Snapshot(draft!["capture_id"]!.Value<string>()!, full);
            if (value["state"]?.Value<string>() == "missing")
            {
                // Asynchronous service startup is not a zero-step completed walk.
                if (State != "starting_native" && State != "native_start_unconfirmed") throw new InvalidDataException("Native journal missing; original lease retained.");
                if (State == "starting_native" && DateTimeOffset.TryParse(draft["native_requested_utc"]?.Value<string>(), out DateTimeOffset requested) && DateTimeOffset.UtcNow - requested > TimeSpan.FromSeconds(30))
                { draft["state"] = "native_start_unconfirmed"; Persist(); }
                return value;
            }
            C02NativeWalkMapping.ValidateBinding(value, (JObject)draft["binding"]!); snapshot = value;
            string state = value["state"]?.Value<string>() ?? throw new InvalidDataException("Native state missing.");
            string next = state == "starting" ? "starting_native" : state;
            if (draft["state"]!.Value<string>() != next || draft["last_measured"]?.Value<long>() != value["measured_steps"]?.Value<long>() || draft["last_baseline"]?.Value<bool>() != value["has_baseline"]?.Value<bool>())
            {
                draft["state"] = next; draft["last_measured"] = value["measured_steps"]!.DeepClone(); draft["last_baseline"] = value["has_baseline"]!.DeepClone();
                draft["interruption"] = value["interruption"]?.Value<string>() ?? (state == "interrupted" ? "NativeIntervalInterrupted" : ""); Persist();
            }
            return value;
        }
        public async Task<Receipt> Finish(R1Credentials credentials, IDeviceProof proof, CancellationToken cancel)
        {
            ThrowDisposed();
            if (legacy != null)
            {
                Receipt prior = await legacy.Finish(credentials, proof, cancel);
                legacy.Dispose(); legacy = null; return prior;
            }
            if (draft == null) throw new InvalidOperationException("No bound walk exists.");
            Validate(credentials, MvpMigration.Hash(Convert.FromBase64String(proof.PublicKeySpkiBase64)));
            if (State != "pending" && State != "acknowledged")
            {
                if (draft["binding"] == null) throw new InvalidOperationException("Retry the exact lease start before finishing.");
                JObject value = ReadNative(false);
                if (value["state"]?.Value<string>() == "missing") throw new InvalidDataException("Native startup not yet confirmed; lease retained.");
                if (value["service_alive"]?.Value<bool>() != true) collector.Stop(draft["capture_id"]!.Value<string>()!, "ReconcileAbsentCollector");
                if (value["service_alive"]?.Value<bool>() == true && (State == "starting_native" || State == "measuring" || State == "closing"))
                {
                    collector.Stop(draft["capture_id"]!.Value<string>()!, "UserStop");
                    var wait = System.Diagnostics.Stopwatch.StartNew();
                    do
                    {
                        // Bounded service-drain wait only, never an operator/terminal marker wait.
                        await Task.Delay(250, cancel); value = ReadNative(false);
                        if (State != "starting_native" && State != "measuring" && State != "closing") break;
                    } while (wait.Elapsed.TotalSeconds < 17);
                    if (IsRecording) throw new InvalidOperationException("Native closing retained; retry reads the same journal.");
                }
                value = ReadNative(true);
                Segment[] segments = C02NativeWalkMapping.Map(value, (JObject)draft["binding"]!);
                ActivityLease lease = draft["lease"]!.ToObject<ActivityLease>()!;
                long revision = Math.Max(lease.revision, local.CachedProfile?.revision ?? lease.revision);
                var finish = new ActivityFinish { command_id = Guid.NewGuid().ToString("D"), event_id = Guid.NewGuid().ToString("D"),
                    expected_revision = revision, lease_id = lease.lease_id, segments = segments };
                draft["finish_request"] = Convert.ToBase64String(codec.Encode(finish)); draft["finish_event"] = finish.event_id;
                draft["state"] = "pending"; Persist(); // Exact bytes before network, including an offline stop.
            }
            if (State == "acknowledged")
            {
                local.SaveSnapshot(await api.GetProfileAsync(credentials, cancel));
                return draft["receipt"]!.ToObject<Receipt>()!;
            }
            byte[] pending = Convert.FromBase64String(draft["finish_request"]!.Value<string>()!);
            Receipt receipt = await api.ReplayAsync<ActivityFinish, Receipt>("/v1/activity/finish", pending, credentials, cancel);
            if (receipt.event_id != draft["finish_event"]!.Value<string>()) throw new R1ApiException("protocol_error", 0);
            draft["receipt"] = JObject.FromObject(receipt); draft["state"] = "acknowledged"; Persist();
            local.SaveSnapshot(await api.GetProfileAsync(credentials, cancel)); return receipt; // No local reward arithmetic.
        }
        private void Validate(R1Credentials credentials, string key)
        {
            if (draft?["slot"]?.Value<string>() != Slot || draft["profile_key"]?.Value<string>() != credentials.ProfileKey || draft["fingerprint"]?.Value<string>() != key)
                throw new R1ApiException("forbidden", 403);
        }
        private void Persist() => local.WriteFeatureRecord("walk-c02", draft ?? throw new InvalidOperationException());
        private void ThrowDisposed() { if (disposed) throw new ObjectDisposedException(nameof(R1MeasuredWalkSession)); }
        public void Dispose() { disposed = true; legacy?.Dispose(); } // Never stop a genuine native walk on UI destruction/pause.
    }
}
