using System;
using System.Buffers;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Dvoroviki.ReceiptPrototype
{
    // INTERNAL prototype proposal. This is not the MEASURE002 export or a canonical device wire format.
    internal static class ActivityPrototypeContract
    {
        internal const int SchemaVersion = 1;
        internal const string AndroidStepCounter = "android.step_counter";
    }

    internal sealed class ActivityStartInput
    {
        internal ActivityStartInput(int schemaVersion, Guid profileId, Guid deviceId,
            string capability, string regionId, long revision)
        {
            SchemaVersion = schemaVersion;
            ProfileId = profileId;
            DeviceId = deviceId;
            Capability = capability;
            RegionId = regionId;
            Revision = revision;
        }

        internal int SchemaVersion { get; }
        internal Guid ProfileId { get; }
        internal Guid DeviceId { get; }
        internal string Capability { get; }
        internal string RegionId { get; }
        internal long Revision { get; }
    }

    internal sealed class ActivityCheckpointInput
    {
        internal ActivityCheckpointInput(long counter, long eventElapsedNanos,
            long observedElapsedNanos, long observedUtcMs)
        {
            Counter = counter;
            EventElapsedNanos = eventElapsedNanos;
            ObservedElapsedNanos = observedElapsedNanos;
            ObservedUtcMs = observedUtcMs;
        }

        internal long Counter { get; }
        internal long EventElapsedNanos { get; }
        internal long ObservedElapsedNanos { get; }
        internal long ObservedUtcMs { get; }
    }

    internal sealed class ActivitySegmentInput
    {
        internal ActivitySegmentInput(Guid segmentId, string source, string bootId,
            string phase, string gapReason, long startUtcMs, long endUtcMs,
            long measuredSteps, long unattributedSteps, ActivityCheckpointInput[] checkpoints)
        {
            SegmentId = segmentId;
            Source = source;
            BootId = bootId;
            Phase = phase;
            GapReason = gapReason;
            StartUtcMs = startUtcMs;
            EndUtcMs = endUtcMs;
            MeasuredSteps = measuredSteps;
            UnattributedSteps = unattributedSteps;
            Checkpoints = (ActivityCheckpointInput[])checkpoints.Clone();
        }

        internal Guid SegmentId { get; }
        internal string Source { get; }
        internal string BootId { get; }
        internal string Phase { get; }
        internal string GapReason { get; }
        internal long StartUtcMs { get; }
        internal long EndUtcMs { get; }
        internal long MeasuredSteps { get; }
        internal long UnattributedSteps { get; }
        internal ActivityCheckpointInput[] Checkpoints { get; }
    }

    internal sealed class ActivityFinishInput
    {
        internal ActivityFinishInput(int schemaVersion, Guid eventId, Guid profileId,
            Guid deviceId, Guid leaseId, ActivitySegmentInput[] segments)
        {
            SchemaVersion = schemaVersion;
            EventId = eventId;
            ProfileId = profileId;
            DeviceId = deviceId;
            LeaseId = leaseId;
            Segments = (ActivitySegmentInput[])segments.Clone();
            PayloadHash = HashPayload();
        }

        internal int SchemaVersion { get; }
        internal Guid EventId { get; }
        internal Guid ProfileId { get; }
        internal Guid DeviceId { get; }
        internal Guid LeaseId { get; }
        internal ActivitySegmentInput[] Segments { get; }
        internal string PayloadHash { get; }

        private string HashPayload()
        {
            var buffer = new ArrayBufferWriter<byte>();
            using (var writer = new Utf8JsonWriter(buffer))
            {
                writer.WriteStartObject();
                writer.WriteNumber("schema_version", SchemaVersion);
                writer.WriteString("profile_id", ProfileId);
                writer.WriteString("device_id", DeviceId);
                writer.WriteString("lease_id", LeaseId);
                writer.WriteStartArray("segments");
                foreach (ActivitySegmentInput segment in Segments)
                {
                    writer.WriteStartObject();
                    writer.WriteString("segment_id", segment.SegmentId);
                    writer.WriteString("source", segment.Source);
                    writer.WriteString("boot_id", segment.BootId);
                    writer.WriteString("phase", segment.Phase);
                    writer.WriteString("gap_reason", segment.GapReason);
                    writer.WriteNumber("start_utc_ms", segment.StartUtcMs);
                    writer.WriteNumber("end_utc_ms", segment.EndUtcMs);
                    writer.WriteNumber("measured_steps", segment.MeasuredSteps);
                    writer.WriteNumber("unattributed_steps", segment.UnattributedSteps);
                    writer.WriteStartArray("checkpoints");
                    foreach (ActivityCheckpointInput point in segment.Checkpoints)
                    {
                        writer.WriteStartObject();
                        writer.WriteNumber("counter", point.Counter);
                        writer.WriteNumber("event_elapsed_nanos", point.EventElapsedNanos);
                        writer.WriteNumber("observed_elapsed_nanos", point.ObservedElapsedNanos);
                        writer.WriteNumber("observed_utc_ms", point.ObservedUtcMs);
                        writer.WriteEndObject();
                    }
                    writer.WriteEndArray();
                    writer.WriteEndObject();
                }
                writer.WriteEndArray();
                writer.WriteEndObject();
            }
            return Convert.ToHexString(SHA256.HashData(buffer.WrittenSpan)).ToLowerInvariant();
        }
    }

    internal sealed class ActivityLeaseResponse
    {
        internal ActivityLeaseResponse(ActivityLeaseRecord lease, DateTimeOffset serverTime)
        {
            LeaseId = lease.Id;
            ProfileId = lease.ProfileId;
            DeviceId = lease.DeviceId;
            RegionId = lease.RegionId;
            IssuedAt = lease.IssuedAt;
            ExpiresAt = lease.ExpiresAt;
            ServerTime = serverTime;
            RulesVersion = lease.RulesSnapshot.Version;
            ProfileRevision = lease.ProfileRevision;
            BoundHeroIds = Array.AsReadOnly((Guid[])lease.HeroIds.Clone());
            ActiveHeroId = lease.HeroIds[lease.ActiveHeroIndex];
        }

        [JsonPropertyName("lease_id")] public Guid LeaseId { get; }
        [JsonPropertyName("profile_id")] public Guid ProfileId { get; }
        [JsonPropertyName("device_id")] public Guid DeviceId { get; }
        [JsonPropertyName("region_id")] public string RegionId { get; }
        [JsonPropertyName("issued_at")] public DateTimeOffset IssuedAt { get; }
        [JsonPropertyName("expires_at")] public DateTimeOffset ExpiresAt { get; }
        [JsonPropertyName("server_time")] public DateTimeOffset ServerTime { get; }
        [JsonPropertyName("rules_version")] public string RulesVersion { get; }
        [JsonPropertyName("profile_revision")] public long ProfileRevision { get; }
        [JsonPropertyName("bound_hero_ids")] public IReadOnlyList<Guid> BoundHeroIds { get; }
        [JsonPropertyName("active_hero_id")] public Guid ActiveHeroId { get; }
    }

    internal sealed class ActivityReceiptResponse
    {
        internal ActivityReceiptResponse(ActivityReceiptRecord receipt)
        {
            ReceiptId = receipt.ReceiptId;
            EventId = receipt.EventId;
            LeaseId = receipt.LeaseId;
            Status = receipt.Status;
            XpDelta = receipt.XpDelta;
            SparksDelta = receipt.SparksDelta;
            ExpeditionDelta = receipt.ExpeditionDelta;
            AcceptedStepsDelta = receipt.AcceptedStepsDelta;
            AcceptedStepsToday = receipt.AcceptedStepsToday;
            RegionProgress = receipt.RegionProgress;
            HeroXpDeltas = Array.AsReadOnly((ActivityHeroDelta[])receipt.HeroDeltas.Clone());
            Reasons = Array.AsReadOnly((string[])receipt.Reasons.Clone());
            BalanceVersion = receipt.BalanceVersion;
            DayKey = receipt.DayKey;
            StateRevision = receipt.StateRevision;
        }

        [JsonPropertyName("receipt_id")] public Guid ReceiptId { get; }
        [JsonPropertyName("event_id")] public Guid EventId { get; }
        [JsonPropertyName("lease_id")] public Guid LeaseId { get; }
        [JsonPropertyName("status")] public string Status { get; }
        [JsonPropertyName("xp_delta")] public long XpDelta { get; }
        [JsonPropertyName("sparks_delta")] public long SparksDelta { get; }
        [JsonPropertyName("expedition_delta")] public long ExpeditionDelta { get; }
        [JsonPropertyName("accepted_steps_delta")] public long AcceptedStepsDelta { get; }
        [JsonPropertyName("accepted_steps_today")] public long AcceptedStepsToday { get; }
        [JsonPropertyName("region_progress")] public long RegionProgress { get; }
        [JsonPropertyName("hero_xp_deltas")] public IReadOnlyList<ActivityHeroDelta> HeroXpDeltas { get; }
        [JsonPropertyName("reasons")] public IReadOnlyList<string> Reasons { get; }
        [JsonPropertyName("balance_version")] public string BalanceVersion { get; }
        [JsonPropertyName("day_key")] public string DayKey { get; }
        [JsonPropertyName("state_revision")] public long StateRevision { get; }
    }
}
