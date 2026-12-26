using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Dvoroviki.ReceiptPrototype
{
    internal sealed class ActivityLeaseRecord
    {
        internal ActivityLeaseRecord(Guid id, Guid profileId, Guid deviceId, string regionId,
            long profileRevision, DateTimeOffset issuedAt, DateTimeOffset expiresAt,
            Guid[] heroIds, int activeHeroIndex, BalanceRulesSnapshot rulesSnapshot,
            Guid? completedEventId = null)
        {
            if (id == Guid.Empty || profileId == Guid.Empty || deviceId == Guid.Empty ||
                string.IsNullOrWhiteSpace(regionId) || profileRevision < 1 ||
                expiresAt <= issuedAt || heroIds == null || heroIds.Length < 1 ||
                heroIds.Length > 3 || activeHeroIndex < 0 || activeHeroIndex >= heroIds.Length)
                throw new ArgumentException("Invalid activity lease identity.");
            Id = id;
            ProfileId = profileId;
            DeviceId = deviceId;
            RegionId = regionId;
            ProfileRevision = profileRevision;
            IssuedAt = issuedAt.ToUniversalTime();
            ExpiresAt = expiresAt.ToUniversalTime();
            HeroIds = (Guid[])heroIds.Clone();
            ActiveHeroIndex = activeHeroIndex;
            RulesSnapshot = rulesSnapshot ?? throw new ArgumentNullException(nameof(rulesSnapshot));
            CompletedEventId = completedEventId;
        }

        internal Guid Id { get; }
        internal Guid ProfileId { get; }
        internal Guid DeviceId { get; }
        internal string RegionId { get; }
        internal long ProfileRevision { get; }
        internal DateTimeOffset IssuedAt { get; }
        internal DateTimeOffset ExpiresAt { get; }
        internal Guid[] HeroIds { get; }
        internal int ActiveHeroIndex { get; }
        internal BalanceRulesSnapshot RulesSnapshot { get; }
        internal Guid? CompletedEventId { get; }

        internal ActivityLeaseRecord Complete(Guid eventId) => new ActivityLeaseRecord(
            Id, ProfileId, DeviceId, RegionId, ProfileRevision, IssuedAt, ExpiresAt,
            HeroIds, ActiveHeroIndex, RulesSnapshot, eventId);
    }

    internal sealed class ActivityHeroDelta
    {
        [JsonConstructor]
        public ActivityHeroDelta(Guid heroId, long xpDelta, long totalXp, int level)
        {
            if (heroId == Guid.Empty || xpDelta < 0 || totalXp < 0 || level < 1)
                throw new ArgumentException("Invalid activity hero delta.");
            HeroId = heroId;
            XpDelta = xpDelta;
            TotalXp = totalXp;
            Level = level;
        }

        [JsonPropertyName("hero_id")] public Guid HeroId { get; }
        [JsonPropertyName("xp_delta")] public long XpDelta { get; }
        [JsonPropertyName("total_xp")] public long TotalXp { get; }
        [JsonPropertyName("level")] public int Level { get; }
    }

    internal sealed class ActivityReceiptRecord
    {
        [JsonConstructor]
        public ActivityReceiptRecord(Guid receiptId, Guid profileId, Guid deviceId,
            Guid leaseId, Guid eventId, string status, long xpDelta, long sparksDelta,
            long expeditionDelta, long acceptedStepsDelta, long acceptedStepsToday,
            long regionProgress, ActivityHeroDelta[] heroDeltas, string[] reasons,
            string balanceVersion, string dayKey, long stateRevision)
        {
            if (receiptId == Guid.Empty || profileId == Guid.Empty || deviceId == Guid.Empty ||
                leaseId == Guid.Empty || eventId == Guid.Empty ||
                (status != "accepted" && status != "pending_review") ||
                xpDelta < 0 || sparksDelta < 0 || expeditionDelta < 0 ||
                acceptedStepsDelta < 0 || acceptedStepsToday < 0 || regionProgress < 0 ||
                stateRevision < 2 || heroDeltas == null || reasons == null ||
                reasons.Length == 0 || string.IsNullOrWhiteSpace(balanceVersion) ||
                string.IsNullOrWhiteSpace(dayKey) ||
                status == "pending_review" &&
                (xpDelta != 0 || sparksDelta != 0 || expeditionDelta != 0 || acceptedStepsDelta != 0))
                throw new ArgumentException("Invalid activity receipt identity or reward.");
            ReceiptId = receiptId;
            ProfileId = profileId;
            DeviceId = deviceId;
            LeaseId = leaseId;
            EventId = eventId;
            Status = status;
            XpDelta = xpDelta;
            SparksDelta = sparksDelta;
            ExpeditionDelta = expeditionDelta;
            AcceptedStepsDelta = acceptedStepsDelta;
            AcceptedStepsToday = acceptedStepsToday;
            RegionProgress = regionProgress;
            HeroDeltas = (ActivityHeroDelta[])heroDeltas.Clone();
            Reasons = (string[])reasons.Clone();
            BalanceVersion = balanceVersion;
            DayKey = dayKey;
            StateRevision = stateRevision;
        }

        [JsonPropertyName("receipt_id")] public Guid ReceiptId { get; }
        [JsonPropertyName("profile_id")] public Guid ProfileId { get; }
        [JsonPropertyName("device_id")] public Guid DeviceId { get; }
        [JsonPropertyName("lease_id")] public Guid LeaseId { get; }
        [JsonPropertyName("event_id")] public Guid EventId { get; }
        [JsonPropertyName("status")] public string Status { get; }
        [JsonPropertyName("xp_delta")] public long XpDelta { get; }
        [JsonPropertyName("sparks_delta")] public long SparksDelta { get; }
        [JsonPropertyName("expedition_delta")] public long ExpeditionDelta { get; }
        [JsonPropertyName("accepted_steps_delta")] public long AcceptedStepsDelta { get; }
        [JsonPropertyName("accepted_steps_today")] public long AcceptedStepsToday { get; }
        [JsonPropertyName("region_progress")] public long RegionProgress { get; }
        [JsonPropertyName("hero_deltas")] public ActivityHeroDelta[] HeroDeltas { get; }
        [JsonPropertyName("reasons")] public string[] Reasons { get; }
        [JsonPropertyName("balance_version")] public string BalanceVersion { get; }
        [JsonPropertyName("day_key")] public string DayKey { get; }
        [JsonPropertyName("state_revision")] public long StateRevision { get; }
    }

    internal sealed class ActivityIntervalRecord
    {
        [JsonConstructor]
        public ActivityIntervalRecord(Guid segmentId, Guid profileId, Guid deviceId, Guid leaseId,
            Guid receiptId, string source, string bootId, long startUtcMs, long endUtcMs)
        {
            if (segmentId == Guid.Empty || profileId == Guid.Empty || deviceId == Guid.Empty ||
                leaseId == Guid.Empty ||
                receiptId == Guid.Empty || string.IsNullOrWhiteSpace(source) ||
                string.IsNullOrWhiteSpace(bootId) || startUtcMs <= 0 || endUtcMs <= startUtcMs)
                throw new ArgumentException("Invalid activity interval.");
            SegmentId = segmentId;
            ProfileId = profileId;
            DeviceId = deviceId;
            LeaseId = leaseId;
            ReceiptId = receiptId;
            Source = source;
            BootId = bootId;
            StartUtcMs = startUtcMs;
            EndUtcMs = endUtcMs;
        }

        [JsonPropertyName("segment_id")] public Guid SegmentId { get; }
        [JsonPropertyName("profile_id")] public Guid ProfileId { get; }
        [JsonPropertyName("device_id")] public Guid DeviceId { get; }
        [JsonPropertyName("lease_id")] public Guid LeaseId { get; }
        [JsonPropertyName("receipt_id")] public Guid ReceiptId { get; }
        [JsonPropertyName("source")] public string Source { get; }
        [JsonPropertyName("boot_id")] public string BootId { get; }
        [JsonPropertyName("start_utc_ms")] public long StartUtcMs { get; }
        [JsonPropertyName("end_utc_ms")] public long EndUtcMs { get; }

        internal bool Overlaps(ActivityIntervalRecord other) =>
            StartUtcMs < other.EndUtcMs && EndUtcMs > other.StartUtcMs;
    }

    internal sealed class ActivityStateDocument
    {
        public ActivityStateDocument() { }

        [JsonPropertyName("days")] public Dictionary<string, long> Days { get; set; } =
            new Dictionary<string, long>(StringComparer.Ordinal);
        [JsonPropertyName("regions")] public Dictionary<string, long> Regions { get; set; } =
            new Dictionary<string, long>(StringComparer.Ordinal);
        [JsonPropertyName("intervals")] public List<ActivityIntervalRecord> Intervals { get; set; } =
            new List<ActivityIntervalRecord>();

        internal ActivityStateDocument Clone() => new ActivityStateDocument
        {
            Days = new Dictionary<string, long>(Days, StringComparer.Ordinal),
            Regions = new Dictionary<string, long>(Regions, StringComparer.Ordinal),
            Intervals = new List<ActivityIntervalRecord>(Intervals)
        };

        internal void Validate()
        {
            if (Days == null || Regions == null || Intervals == null)
                throw new InvalidOperationException("Persisted activity state is incomplete.");
            foreach (KeyValuePair<string, long> item in Days)
                if (string.IsNullOrWhiteSpace(item.Key) || item.Value < 0)
                    throw new InvalidOperationException("Persisted activity day is invalid.");
            foreach (KeyValuePair<string, long> item in Regions)
                if (string.IsNullOrWhiteSpace(item.Key) || item.Value < 0)
                    throw new InvalidOperationException("Persisted activity region is invalid.");
            var ids = new HashSet<Guid>();
            foreach (ActivityIntervalRecord interval in Intervals)
                if (interval == null || !ids.Add(interval.SegmentId))
                    throw new InvalidOperationException("Persisted activity interval is invalid.");
        }
    }

    internal sealed class ActivityMutation
    {
        internal ActivityMutation(ProfileRecord profile, ActivityStateDocument state,
            ActivityLeaseRecord lease, ActivityReceiptRecord receipt)
        {
            Profile = profile;
            State = state;
            Lease = lease;
            Receipt = receipt;
        }

        internal ProfileRecord Profile { get; }
        internal ActivityStateDocument State { get; }
        internal ActivityLeaseRecord Lease { get; }
        internal ActivityReceiptRecord Receipt { get; }
    }
}
