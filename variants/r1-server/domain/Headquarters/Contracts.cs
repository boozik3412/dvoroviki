using System;
using System.Collections.Generic;

namespace Dvoroviki.Headquarters
{
    public readonly struct ProfileId : IEquatable<ProfileId>
    {
        public ProfileId(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) throw new ArgumentException("Profile id is required.", nameof(value));
            Value = value;
        }

        public string Value { get; }
        public bool IsDefined => !string.IsNullOrWhiteSpace(Value);
        public bool Equals(ProfileId other) => string.Equals(Value, other.Value, StringComparison.Ordinal);
        public override bool Equals(object? value) => value is ProfileId other && Equals(other);
        public override int GetHashCode() => Value == null ? 0 : StringComparer.Ordinal.GetHashCode(Value);
        public override string ToString() => Value ?? string.Empty;
        public static bool operator ==(ProfileId left, ProfileId right) => left.Equals(right);
        public static bool operator !=(ProfileId left, ProfileId right) => !left.Equals(right);
    }

    public readonly struct AssignmentId : IEquatable<AssignmentId>
    {
        public AssignmentId(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) throw new ArgumentException("Assignment id is required.", nameof(value));
            Value = value;
        }

        public string Value { get; }
        public bool IsDefined => !string.IsNullOrWhiteSpace(Value);
        public bool Equals(AssignmentId other) => string.Equals(Value, other.Value, StringComparison.Ordinal);
        public override bool Equals(object? value) => value is AssignmentId other && Equals(other);
        public override int GetHashCode() => Value == null ? 0 : StringComparer.Ordinal.GetHashCode(Value);
        public override string ToString() => Value ?? string.Empty;
        public static bool operator ==(AssignmentId left, AssignmentId right) => left.Equals(right);
        public static bool operator !=(AssignmentId left, AssignmentId right) => !left.Equals(right);
    }

    public readonly struct HeroId : IEquatable<HeroId>
    {
        public HeroId(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) throw new ArgumentException("Hero id is required.", nameof(value));
            Value = value;
        }

        public string Value { get; }
        public bool IsDefined => !string.IsNullOrWhiteSpace(Value);
        public bool Equals(HeroId other) => string.Equals(Value, other.Value, StringComparison.Ordinal);
        public override bool Equals(object? value) => value is HeroId other && Equals(other);
        public override int GetHashCode() => Value == null ? 0 : StringComparer.Ordinal.GetHashCode(Value);
        public override string ToString() => Value ?? string.Empty;
        public static bool operator ==(HeroId left, HeroId right) => left.Equals(right);
        public static bool operator !=(HeroId left, HeroId right) => !left.Equals(right);
    }

    public readonly struct CareEventId : IEquatable<CareEventId>
    {
        public CareEventId(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) throw new ArgumentException("Care event id is required.", nameof(value));
            Value = value;
        }

        public string Value { get; }
        public bool IsDefined => !string.IsNullOrWhiteSpace(Value);
        public bool Equals(CareEventId other) => string.Equals(Value, other.Value, StringComparison.Ordinal);
        public override bool Equals(object? value) => value is CareEventId other && Equals(other);
        public override int GetHashCode() => Value == null ? 0 : StringComparer.Ordinal.GetHashCode(Value);
        public override string ToString() => Value ?? string.Empty;
        public static bool operator ==(CareEventId left, CareEventId right) => left.Equals(right);
        public static bool operator !=(CareEventId left, CareEventId right) => !left.Equals(right);
    }

    public readonly struct UtcDay : IEquatable<UtcDay>
    {
        public UtcDay(int year, int month, int day)
        {
            _ = new DateTime(year, month, day, 0, 0, 0, DateTimeKind.Utc);
            Year = year;
            Month = month;
            Day = day;
        }

        public int Year { get; }
        public int Month { get; }
        public int Day { get; }

        public static UtcDay From(DateTimeOffset value)
        {
            if (value.Offset != TimeSpan.Zero) throw new ArgumentException("UTC offset must be zero.", nameof(value));
            return new UtcDay(value.Year, value.Month, value.Day);
        }

        public bool Equals(UtcDay other) => Year == other.Year && Month == other.Month && Day == other.Day;
        public override bool Equals(object? value) => value is UtcDay other && Equals(other);
        public override int GetHashCode()
        {
            unchecked { return ((Year * 397) ^ Month) * 397 ^ Day; }
        }
        public override string ToString() => $"{Year:D4}-{Month:D2}-{Day:D2}";
        public static bool operator ==(UtcDay left, UtcDay right) => left.Equals(right);
        public static bool operator !=(UtcDay left, UtcDay right) => !left.Equals(right);
    }

    public enum HeroArchetype
    {
        Impulse = 0
    }

    public enum HeroBondState
    {
        Revealed = 0,
        Provisional = 1,
        Bonded = 2
    }

    public enum CareKind
    {
        Feed = 0,
        PlayWithHero = 1,
        Clean = 2,
        Rest = 3
    }

    public enum CareReactionCue
    {
        Fed = 0,
        Played = 1,
        Cleaned = 2,
        Rested = 3,
        RepeatAcknowledged = 4
    }

    public enum HeadquartersFailure
    {
        None = 0,
        NotFound,
        NotInitialized,
        AssignmentConflict,
        ForeignProfile,
        ForeignHero,
        EventPayloadConflict,
        InvalidUtc,
        FutureEvent,
        PastUtcDay,
        ReloadRequired,
        StoreConflict,
        StoreFailure,
        CorruptSnapshot,
        UnsupportedSchema
    }

    public sealed class HeroAssignment
    {
        public HeroAssignment(
            AssignmentId assignmentId,
            HeroId heroId,
            HeroArchetype archetype,
            long initialTotalXp,
            int initialHeroTrust,
            long initialWalletSparks,
            IEnumerable<string> cosmeticIds)
        {
            if (!assignmentId.IsDefined) throw new ArgumentException("Assignment id is required.", nameof(assignmentId));
            if (!heroId.IsDefined) throw new ArgumentException("Hero id is required.", nameof(heroId));
            if (initialTotalXp < 0) throw new ArgumentOutOfRangeException(nameof(initialTotalXp));
            if (initialHeroTrust < 0) throw new ArgumentOutOfRangeException(nameof(initialHeroTrust));
            if (initialWalletSparks < 0) throw new ArgumentOutOfRangeException(nameof(initialWalletSparks));
            AssignmentId = assignmentId;
            HeroId = heroId;
            Archetype = archetype;
            InitialTotalXp = initialTotalXp;
            InitialHeroTrust = initialHeroTrust;
            InitialWalletSparks = initialWalletSparks;
            CosmeticIds = CopyStrings(cosmeticIds, nameof(cosmeticIds));
        }

        public AssignmentId AssignmentId { get; }
        public HeroId HeroId { get; }
        public HeroArchetype Archetype { get; }
        public long InitialTotalXp { get; }
        public int InitialHeroTrust { get; }
        public long InitialWalletSparks { get; }
        public IReadOnlyList<string> CosmeticIds { get; }

        private static IReadOnlyList<string> CopyStrings(IEnumerable<string> values, string parameter)
        {
            if (values == null) throw new ArgumentNullException(parameter);
            var copy = new List<string>();
            foreach (string value in values)
            {
                if (string.IsNullOrWhiteSpace(value)) throw new ArgumentException("Cosmetic ids cannot be blank.", parameter);
                copy.Add(value);
            }
            return copy.AsReadOnly();
        }
    }

    public readonly struct NeedState
    {
        public NeedState(int satiety, int energy, int mood)
        {
            Satiety = satiety;
            Energy = energy;
            Mood = mood;
        }

        public int Satiety { get; }
        public int Energy { get; }
        public int Mood { get; }
    }

    public sealed class CareCommand
    {
        public CareCommand(CareEventId eventId, ProfileId profileId, HeroId heroId, CareKind kind, DateTimeOffset occurredAtUtc)
        {
            if (!eventId.IsDefined) throw new ArgumentException("Event id is required.", nameof(eventId));
            if (!profileId.IsDefined) throw new ArgumentException("Profile id is required.", nameof(profileId));
            if (!heroId.IsDefined) throw new ArgumentException("Hero id is required.", nameof(heroId));
            EventId = eventId;
            ProfileId = profileId;
            HeroId = heroId;
            Kind = kind;
            OccurredAtUtc = occurredAtUtc;
        }

        public CareEventId EventId { get; }
        public ProfileId ProfileId { get; }
        public HeroId HeroId { get; }
        public CareKind Kind { get; }
        public DateTimeOffset OccurredAtUtc { get; }
    }

    public sealed class CareReceipt
    {
        public CareReceipt(
            CareKind kind,
            CareReactionCue reaction,
            NeedState needs,
            int trustDelta,
            long xpDelta,
            long sparksDelta,
            long expeditionProgressDelta,
            long appliedRevision)
        {
            Kind = kind;
            Reaction = reaction;
            Needs = needs;
            TrustDelta = trustDelta;
            XpDelta = xpDelta;
            SparksDelta = sparksDelta;
            ExpeditionProgressDelta = expeditionProgressDelta;
            AppliedRevision = appliedRevision;
        }

        public CareKind Kind { get; }
        public CareReactionCue Reaction { get; }
        public NeedState Needs { get; }
        public int TrustDelta { get; }
        public long XpDelta { get; }
        public long SparksDelta { get; }
        public long ExpeditionProgressDelta { get; }
        public long AppliedRevision { get; }

        public CareReceipt DeepCopy() => new CareReceipt(
            Kind, Reaction, Needs, TrustDelta, XpDelta, SparksDelta, ExpeditionProgressDelta, AppliedRevision);
    }

    public sealed class PersistedCareEvent
    {
        public PersistedCareEvent(
            ProfileId profileId,
            HeroId heroId,
            CareEventId eventId,
            CareKind kind,
            DateTimeOffset occurredAtUtc,
            CareReceipt receipt)
        {
            ProfileId = profileId;
            HeroId = heroId;
            EventId = eventId;
            Kind = kind;
            OccurredAtUtc = occurredAtUtc;
            Receipt = receipt ?? throw new ArgumentNullException(nameof(receipt));
        }

        public ProfileId ProfileId { get; }
        public HeroId HeroId { get; }
        public CareEventId EventId { get; }
        public CareKind Kind { get; }
        public DateTimeOffset OccurredAtUtc { get; }
        public CareReceipt Receipt { get; }

        public PersistedCareEvent DeepCopy() => new PersistedCareEvent(
            ProfileId, HeroId, EventId, Kind, OccurredAtUtc, Receipt.DeepCopy());
    }

    public sealed class DailyTrustCounter
    {
        public DailyTrustCounter(
            ProfileId profileId,
            UtcDay day,
            int careTrustAwarded,
            int totalSyntheticTrustAwarded,
            IEnumerable<CareKind> paidCareKinds)
        {
            ProfileId = profileId;
            Day = day;
            CareTrustAwarded = careTrustAwarded;
            TotalSyntheticTrustAwarded = totalSyntheticTrustAwarded;
            if (paidCareKinds == null) throw new ArgumentNullException(nameof(paidCareKinds));
            PaidCareKinds = new List<CareKind>(paidCareKinds).AsReadOnly();
        }

        public ProfileId ProfileId { get; }
        public UtcDay Day { get; }
        public int CareTrustAwarded { get; }
        public int TotalSyntheticTrustAwarded { get; }
        public IReadOnlyList<CareKind> PaidCareKinds { get; }

        public DailyTrustCounter DeepCopy() => new DailyTrustCounter(
            ProfileId, Day, CareTrustAwarded, TotalSyntheticTrustAwarded, PaidCareKinds);
    }

    public sealed class HeadquartersSnapshot
    {
        public const int CurrentSchemaVersion = 2;

        public HeadquartersSnapshot(
            int schemaVersion,
            ProfileId profileId,
            AssignmentId assignmentId,
            HeroId heroId,
            HeroArchetype archetype,
            HeroBondState bondState,
            long totalXp,
            int level,
            int heroTrust,
            long walletSparks,
            IEnumerable<string> cosmeticIds,
            NeedState needs,
            long revision,
            DateTimeOffset lastObservedAtUtc,
            IEnumerable<PersistedCareEvent> eventLedger,
            IEnumerable<DailyTrustCounter> dailyCounters,
            long? careEventCount = null,
            long? observationCount = null,
            DateTimeOffset? decayAnchorUtc = null)
        {
            SchemaVersion = schemaVersion;
            ProfileId = profileId;
            AssignmentId = assignmentId;
            HeroId = heroId;
            Archetype = archetype;
            BondState = bondState;
            TotalXp = totalXp;
            Level = level;
            HeroTrust = heroTrust;
            WalletSparks = walletSparks;
            CosmeticIds = CopyStrings(cosmeticIds, nameof(cosmeticIds));
            Needs = needs;
            Revision = revision;
            LastObservedAtUtc = lastObservedAtUtc;
            EventLedger = CopyEvents(eventLedger);
            DailyCounters = CopyCounters(dailyCounters);
            CareEventCount = careEventCount;
            ObservationCount = observationCount;
            DecayAnchorUtc = decayAnchorUtc;
        }

        public int SchemaVersion { get; }
        public ProfileId ProfileId { get; }
        public AssignmentId AssignmentId { get; }
        public HeroId HeroId { get; }
        public HeroArchetype Archetype { get; }
        public HeroBondState BondState { get; }
        public long TotalXp { get; }
        public int Level { get; }
        public int HeroTrust { get; }
        public long WalletSparks { get; }
        public IReadOnlyList<string> CosmeticIds { get; }
        public NeedState Needs { get; }
        public long Revision { get; }
        public DateTimeOffset LastObservedAtUtc { get; }
        public IReadOnlyList<PersistedCareEvent> EventLedger { get; }
        public IReadOnlyList<DailyTrustCounter> DailyCounters { get; }
        public long? CareEventCount { get; }
        public long? ObservationCount { get; }
        public DateTimeOffset? DecayAnchorUtc { get; }

        public HeadquartersSnapshot DeepCopy() => new HeadquartersSnapshot(
            SchemaVersion,
            ProfileId,
            AssignmentId,
            HeroId,
            Archetype,
            BondState,
            TotalXp,
            Level,
            HeroTrust,
            WalletSparks,
            CosmeticIds,
            Needs,
            Revision,
            LastObservedAtUtc,
            EventLedger,
            DailyCounters,
            CareEventCount,
            ObservationCount,
            DecayAnchorUtc);

        private static IReadOnlyList<string> CopyStrings(IEnumerable<string> values, string parameter)
        {
            if (values == null) throw new ArgumentNullException(parameter);
            return new List<string>(values).AsReadOnly();
        }

        private static IReadOnlyList<PersistedCareEvent> CopyEvents(IEnumerable<PersistedCareEvent> values)
        {
            if (values == null) throw new ArgumentNullException(nameof(values));
            var copy = new List<PersistedCareEvent>();
            foreach (PersistedCareEvent value in values)
            {
                if (value == null) throw new ArgumentException("Ledger entries cannot be null.", nameof(values));
                copy.Add(value.DeepCopy());
            }
            return copy.AsReadOnly();
        }

        private static IReadOnlyList<DailyTrustCounter> CopyCounters(IEnumerable<DailyTrustCounter> values)
        {
            if (values == null) throw new ArgumentNullException(nameof(values));
            var copy = new List<DailyTrustCounter>();
            foreach (DailyTrustCounter value in values)
            {
                if (value == null) throw new ArgumentException("Daily counters cannot be null.", nameof(values));
                copy.Add(value.DeepCopy());
            }
            return copy.AsReadOnly();
        }
    }

    public sealed class HeadquartersResponse
    {
        private HeadquartersResponse(
            bool succeeded,
            bool changed,
            bool idempotentReplay,
            HeadquartersFailure failure,
            HeadquartersSnapshot? snapshot,
            CareReceipt? careReceipt)
        {
            Succeeded = succeeded;
            Changed = changed;
            IdempotentReplay = idempotentReplay;
            Failure = failure;
            Snapshot = snapshot?.DeepCopy();
            CareReceipt = careReceipt?.DeepCopy();
        }

        public bool Succeeded { get; }
        public bool Changed { get; }
        public bool IdempotentReplay { get; }
        public HeadquartersFailure Failure { get; }
        public HeadquartersSnapshot? Snapshot { get; }
        public CareReceipt? CareReceipt { get; }

        internal static HeadquartersResponse Success(
            HeadquartersSnapshot snapshot,
            bool changed,
            bool idempotentReplay = false,
            CareReceipt? careReceipt = null) =>
            new HeadquartersResponse(true, changed, idempotentReplay, HeadquartersFailure.None, snapshot, careReceipt);

        internal static HeadquartersResponse Rejected(HeadquartersFailure failure) =>
            new HeadquartersResponse(false, false, false, failure, null, null);
    }
}
