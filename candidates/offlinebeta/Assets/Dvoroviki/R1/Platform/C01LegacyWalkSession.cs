#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Dvoroviki.Activity.Client;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.Wire;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Dvoroviki.R1.Platform
{
    /// <summary>One real carrier, native recorder, exact protected lease/finish bytes.
    /// Background is an explicit pause, not an unsupported long-running guarantee.</summary>
    public sealed class C01LegacyWalkSession : IDisposable
    {
        private readonly R1LocalProfile local;
        private readonly R1HttpApi api;
        private readonly WireCodec codec;
        private readonly AndroidStepCounterSource sensor;
        private readonly MeasuredActivityRecorder recorder;
        private JObject? draft;
        private float nextRead;
        private int oldSleepTimeout;
        private bool ownsSleepTimeout;
        public C01LegacyWalkSession(R1LocalProfile local, R1HttpApi api, WireCodec codec)
        {
            this.local = local; this.api = api; this.codec = codec;
            sensor = new AndroidStepCounterSource();
            recorder = new MeasuredActivityRecorder(sensor, new MeasuredActivityStore(local.ActivityRoot));
            draft = local.ReadFeatureRecord("walk");
            if (draft != null && draft["schema"]?.Value<int>() != 1)
                throw new InvalidDataException("Unknown measured-walk version; original draft and sensor journal retained.");
            if (recorder.HasUnclosedPriorSegment)
            {
                recorder.CloseUnprovenAfterRestart();
                if (draft != null) { draft["state"] = "paused"; draft["interruption"] = "ProcessRestartUnproven"; Persist(); }
            }
        }
        public string Slot => local.Slot;
        public string State => draft?["state"]?.Value<string>() ?? "idle";
        public bool IsRecording => State == "recording";
        public CounterAvailability Capability => recorder.Capability();
        public string Interruption => draft?["interruption"]?.Value<string>() ?? string.Empty;
        public long MeasuredSteps => Segments.Sum(segment => segment.measured_steps);
        public string ReceiptStatus => draft?["receipt"]?["status"]?.Value<string>() ?? string.Empty;
        public string ReceiptRewardState => draft?["receipt"]?["reward_state"]?.Value<string>() ?? string.Empty;
        public string ReceiptId => draft?["receipt"]?["receipt_id"]?.Value<string>() ?? string.Empty;
        public bool HasBaseline => Segments.Any(segment => segment.checkpoints.Length > 0);
        public LocalStepSegment[] Segments
        {
            get
            {
                if (draft?["segments"] is not JArray ids) return Array.Empty<LocalStepSegment>();
                string[] selected = ids.Values<string>().Select(value => value!).ToArray();
                return recorder.ReadJournal().segments.Where(segment => selected.Contains(segment.segment_id)).ToArray();
            }
        }
        public CounterAvailability RequestPermission() => recorder.RequestPermission();
        public async Task Start(R1Credentials credentials, IDeviceProof proof, string region, CancellationToken cancel)
        {
            if (IsRecording) return;
            if (State == "pending") throw new InvalidOperationException("An exact pending walk must be reconciled before another start.");
            if (Capability != CounterAvailability.Ready) throw new R1ApiException("capability_unavailable", 0);
            string fingerprint = MvpMigration.Hash(Convert.FromBase64String(proof.PublicKeySpkiBase64));
            if (draft == null || State == "acknowledged")
            {
                ProfileState profile = await api.GetProfileAsync(credentials, cancel);
                ActivityStart start = R1MeasuredWalkAdapter.PrepareStart(Guid.NewGuid(), profile.revision, fingerprint, region, Capability);
                draft = new JObject { ["schema"] = 1, ["slot"] = Slot, ["profile_key"] = credentials.ProfileKey,
                    ["fingerprint"] = fingerprint, ["state"] = "starting", ["segments"] = new JArray(),
                    ["start_request"] = Convert.ToBase64String(codec.Encode(start)) };
                Persist();
            }
            ValidateBinding(credentials, fingerprint);
            if (State == "starting")
            {
                byte[] bytes = Convert.FromBase64String(draft!["start_request"]!.Value<string>()!);
                ActivityLease lease = await api.ReplayAsync<ActivityStart, ActivityLease>("/v1/activity/start", bytes, credentials, cancel);
                draft["lease"] = JObject.FromObject(lease); draft["state"] = "paused"; Persist();
            }
            if (State != "paused") throw new InvalidOperationException("Explicit valid walk state required.");
            ActivityLease current = draft!["lease"]!.ToObject<ActivityLease>()!;
            if (!DateTimeOffset.TryParse(current.expires_utc, out DateTimeOffset expires) || expires <= DateTimeOffset.UtcNow)
                throw new R1ApiException("ticket_expired", 0);
            CaptureResult result = recorder.Start(Slot == "A" ? SyntheticCarrier.A : SyntheticCarrier.B);
            if (result.Segment == null || result.Code != CaptureCode.AwaitingBaseline) throw new R1ApiException("capability_unavailable", 0);
            ((JArray)draft["segments"]!).Add(result.Segment.segment_id); draft["state"] = "recording";
            draft["interruption"] = string.Empty; Persist();
            oldSleepTimeout = Screen.sleepTimeout; Screen.sleepTimeout = SleepTimeout.NeverSleep; ownsSleepTimeout = true;
            nextRead = 0;
        }
        public void Tick()
        {
            if (!IsRecording || Time.realtimeSinceStartup < nextRead) return;
            nextRead = Time.realtimeSinceStartup + .5f;
            CaptureResult result = recorder.Read();
            if (result.Code == CaptureCode.Gap || result.Code == CaptureCode.InterruptedPriorCapture)
            {
                draft!["state"] = "paused"; draft["interruption"] = result.GapReason.ToString(); Persist(); RestoreSleep();
            }
        }
        public void Pause()
        {
            if (!IsRecording) return;
            CaptureResult closed = recorder.Finish();
            draft!["state"] = "paused";
            draft["interruption"] = closed.Code == CaptureCode.Completed ? "BackgroundNotMeasured" : closed.GapReason.ToString();
            Persist(); RestoreSleep();
        }
        public async Task<Receipt> Finish(R1Credentials credentials, IDeviceProof proof, CancellationToken cancel)
        {
            if (draft == null) throw new InvalidOperationException("No measured walk exists.");
            ValidateBinding(credentials, MvpMigration.Hash(Convert.FromBase64String(proof.PublicKeySpkiBase64)));
            if (State == "acknowledged") return draft["receipt"]!.ToObject<Receipt>()!;
            if (IsRecording) Pause();
            if (State != "pending")
            {
                LocalStepSegment[] segments = Segments;
                if (segments.Length == 0 || segments.Any(segment => segment.phase != "Completed" && segment.phase != "Gap"))
                    throw new InvalidDataException("Closed native intervals required; no old or invented steps.");
                ActivityLease lease = draft["lease"]!.ToObject<ActivityLease>()!;
                // Freeze the exact finish even while offline; do not require an
                // HTTP refresh before durably retaining the measured request.
                long revision = Math.Max(lease.revision, local.CachedProfile?.revision ?? lease.revision);
                ActivityFinish finish = R1MeasuredWalkAdapter.PrepareFinish(Guid.NewGuid(), Guid.NewGuid(), revision,
                    lease.lease_id, Slot == "A" ? SyntheticCarrier.A : SyntheticCarrier.B, segments);
                draft["finish_request"] = Convert.ToBase64String(codec.Encode(finish)); draft["finish_event"] = finish.event_id;
                draft["state"] = "pending"; Persist();
            }
            byte[] pending = Convert.FromBase64String(draft["finish_request"]!.Value<string>()!);
            Receipt receipt = await api.ReplayAsync<ActivityFinish, Receipt>("/v1/activity/finish", pending, credentials, cancel);
            if (receipt.event_id != draft["finish_event"]!.Value<string>()) throw new R1ApiException("protocol_error", 0);
            draft["receipt"] = JObject.FromObject(receipt); draft["state"] = "acknowledged"; Persist();
            // The server snapshot is authoritative. Never add the receipt delta locally.
            local.SaveSnapshot(await api.GetProfileAsync(credentials, cancel));
            return receipt;
        }
        private void ValidateBinding(R1Credentials credentials, string fingerprint)
        {
            if (draft?["schema"]?.Value<int>() != 1 || draft["slot"]?.Value<string>() != Slot ||
                draft["profile_key"]?.Value<string>() != credentials.ProfileKey || draft["fingerprint"]?.Value<string>() != fingerprint)
                throw new R1ApiException("forbidden", 403);
        }
        private void Persist() => local.WriteFeatureRecord("walk", draft ?? throw new InvalidOperationException());
        private void RestoreSleep() { if (ownsSleepTimeout) { Screen.sleepTimeout = oldSleepTimeout; ownsSleepTimeout = false; } }
        public void Dispose() { Pause(); sensor.Dispose(); RestoreSleep(); }
    }
}
