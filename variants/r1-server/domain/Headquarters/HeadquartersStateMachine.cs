using System;
using System.Collections.Generic;
using Dvoroviki.Progression;

namespace Dvoroviki.Headquarters
{
    internal sealed class HeadquartersTransition
    {
        private HeadquartersTransition(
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
            Snapshot = snapshot;
            CareReceipt = careReceipt;
        }

        public bool Succeeded { get; }
        public bool Changed { get; }
        public bool IdempotentReplay { get; }
        public HeadquartersFailure Failure { get; }
        public HeadquartersSnapshot? Snapshot { get; }
        public CareReceipt? CareReceipt { get; }

        public static HeadquartersTransition Success(
            HeadquartersSnapshot snapshot,
            bool changed,
            bool idempotentReplay = false,
            CareReceipt? careReceipt = null) =>
            new HeadquartersTransition(true, changed, idempotentReplay, HeadquartersFailure.None, snapshot, careReceipt);

        public static HeadquartersTransition Rejected(HeadquartersFailure failure) =>
            new HeadquartersTransition(false, false, false, failure, null, null);
    }

    public sealed class HeadquartersStateMachine
    {
        private readonly HeadquartersRules rules;

        public HeadquartersStateMachine(HeadquartersRules rules)
        {
            this.rules = rules ?? throw new ArgumentNullException(nameof(rules));
        }

        internal HeadquartersTransition CreateArrival(ProfileId profileId, HeroAssignment assignment, DateTimeOffset nowUtc)
        {
            if (nowUtc.Offset != TimeSpan.Zero) return HeadquartersTransition.Rejected(HeadquartersFailure.InvalidUtc);
            if (assignment.Archetype != HeroArchetype.Impulse)
                return HeadquartersTransition.Rejected(HeadquartersFailure.AssignmentConflict);
            int level = HeroProgression.LevelFor(assignment.InitialTotalXp, rules.ProgressionRules);
            if (level != 1) return HeadquartersTransition.Rejected(HeadquartersFailure.AssignmentConflict);
            var state = new HeadquartersSnapshot(
                HeadquartersSnapshot.CurrentSchemaVersion,
                profileId,
                assignment.AssignmentId,
                assignment.HeroId,
                assignment.Archetype,
                HeroBondState.Provisional,
                assignment.InitialTotalXp,
                level,
                assignment.InitialHeroTrust,
                assignment.InitialWalletSparks,
                assignment.CosmeticIds,
                new NeedState(rules.InitialNeed, rules.InitialNeed, rules.InitialNeed),
                1,
                nowUtc,
                Array.Empty<PersistedCareEvent>(),
                Array.Empty<DailyTrustCounter>(),
                0,
                0,
                nowUtc);
            return HeadquartersTransition.Success(state, true);
        }

        internal HeadquartersTransition EnsureExistingAssignment(HeadquartersSnapshot state, HeroAssignment assignment)
        {
            if (assignment.Archetype != HeroArchetype.Impulse ||
                HeroProgression.LevelFor(assignment.InitialTotalXp, rules.ProgressionRules) != 1)
                return HeadquartersTransition.Rejected(HeadquartersFailure.AssignmentConflict);
            if (state.AssignmentId != assignment.AssignmentId ||
                state.HeroId != assignment.HeroId ||
                state.Archetype != assignment.Archetype)
                return HeadquartersTransition.Rejected(HeadquartersFailure.AssignmentConflict);
            return HeadquartersTransition.Success(state, false);
        }

        internal HeadquartersTransition ApplyCare(HeadquartersSnapshot state, CareCommand command, DateTimeOffset nowUtc)
        {
            if (command.ProfileId != state.ProfileId) return HeadquartersTransition.Rejected(HeadquartersFailure.ForeignProfile);
            if (command.HeroId != state.HeroId) return HeadquartersTransition.Rejected(HeadquartersFailure.ForeignHero);
            if (!Enum.IsDefined(typeof(CareKind), command.Kind))
                return HeadquartersTransition.Rejected(HeadquartersFailure.CorruptSnapshot);
            if (nowUtc.Offset != TimeSpan.Zero || command.OccurredAtUtc.Offset != TimeSpan.Zero)
                return HeadquartersTransition.Rejected(HeadquartersFailure.InvalidUtc);

            PersistedCareEvent? existing = FindEvent(state.EventLedger, command.EventId);
            if (existing != null)
            {
                if (existing.Kind != command.Kind || existing.OccurredAtUtc != command.OccurredAtUtc)
                    return HeadquartersTransition.Rejected(HeadquartersFailure.EventPayloadConflict);
                return HeadquartersTransition.Success(state, false, true, existing.Receipt);
            }

            if (nowUtc < state.LastObservedAtUtc)
                return HeadquartersTransition.Rejected(HeadquartersFailure.InvalidUtc);
            if (command.OccurredAtUtc > nowUtc)
                return HeadquartersTransition.Rejected(HeadquartersFailure.FutureEvent);
            UtcDay eventDay = UtcDay.From(command.OccurredAtUtc);
            if (eventDay != UtcDay.From(nowUtc))
                return HeadquartersTransition.Rejected(HeadquartersFailure.PastUtcDay);

            DailyTrustCounter? existingCounter = FindCounter(state.DailyCounters, eventDay);
            int careAwarded = existingCounter?.CareTrustAwarded ?? 0;
            int totalAwarded = existingCounter?.TotalSyntheticTrustAwarded ?? 0;
            var paidKinds = new List<CareKind>();
            if (existingCounter != null) paidKinds.AddRange(existingCounter.PaidCareKinds);
            bool alreadyPaid = paidKinds.Contains(command.Kind);
            int trustDelta = 0;
            if (!alreadyPaid)
            {
                int careAvailable = Math.Max(0, rules.CareTrustDailyCap - careAwarded);
                TrustDelta overall = TrustProgression.DailyDelta(
                    totalAwarded,
                    rules.TrustPerUniqueAction,
                    rules.ProgressionRules);
                trustDelta = Math.Min(careAvailable, overall.Amount);
                if (trustDelta > 0) paidKinds.Add(command.Kind);
            }

            NeedState observed = ObserveNeeds(state, nowUtc, out DateTimeOffset decayAnchorUtc);
            NeedState needs = ApplyNeed(observed, command.Kind);
            long revision = checked(state.Revision + 1);
            var receipt = new CareReceipt(
                command.Kind,
                Reaction(command.Kind),
                needs,
                trustDelta,
                0,
                0,
                0,
                revision);

            var ledger = new List<PersistedCareEvent>(state.EventLedger)
            {
                new PersistedCareEvent(
                    state.ProfileId,
                    state.HeroId,
                    command.EventId,
                    command.Kind,
                    command.OccurredAtUtc,
                    receipt)
            };
            var counters = new List<DailyTrustCounter>();
            foreach (DailyTrustCounter counter in state.DailyCounters)
                if (counter.Day != eventDay) counters.Add(counter);
            counters.Add(new DailyTrustCounter(
                state.ProfileId,
                eventDay,
                checked(careAwarded + trustDelta),
                checked(totalAwarded + trustDelta),
                paidKinds));

            var candidate = Copy(
                state,
                needs,
                revision,
                nowUtc,
                checked(state.HeroTrust + trustDelta),
                ledger,
                counters,
                checked(state.CareEventCount!.Value + 1),
                state.ObservationCount!.Value,
                decayAnchorUtc);
            return HeadquartersTransition.Success(candidate, true, false, receipt);
        }

        internal HeadquartersTransition ObserveReturn(HeadquartersSnapshot state, DateTimeOffset nowUtc)
        {
            if (nowUtc.Offset != TimeSpan.Zero || nowUtc < state.LastObservedAtUtc)
                return HeadquartersTransition.Rejected(HeadquartersFailure.InvalidUtc);
            if (nowUtc == state.LastObservedAtUtc) return HeadquartersTransition.Success(state, false);

            NeedState observed = ObserveNeeds(state, nowUtc, out DateTimeOffset decayAnchorUtc);

            long revision = checked(state.Revision + 1);
            var candidate = Copy(
                state,
                observed,
                revision,
                nowUtc,
                state.HeroTrust,
                state.EventLedger,
                state.DailyCounters,
                state.CareEventCount!.Value,
                checked(state.ObservationCount!.Value + 1),
                decayAnchorUtc);
            return HeadquartersTransition.Success(candidate, true);
        }

        internal HeadquartersFailure ValidateSnapshot(HeadquartersSnapshot state, ProfileId expectedProfile)
        {
            if (state.SchemaVersion != HeadquartersSnapshot.CurrentSchemaVersion)
                return HeadquartersFailure.UnsupportedSchema;
            if (state.ProfileId != expectedProfile) return HeadquartersFailure.ForeignProfile;
            if (!state.ProfileId.IsDefined || !state.AssignmentId.IsDefined || !state.HeroId.IsDefined)
                return HeadquartersFailure.CorruptSnapshot;
            if (state.Archetype != HeroArchetype.Impulse ||
                (state.BondState != HeroBondState.Provisional && state.BondState != HeroBondState.Bonded))
                return HeadquartersFailure.CorruptSnapshot;
            if (state.TotalXp < 0 || state.HeroTrust < 0 || state.WalletSparks < 0 || state.Revision < 1)
                return HeadquartersFailure.CorruptSnapshot;
            if (state.Level != HeroProgression.LevelFor(state.TotalXp, rules.ProgressionRules))
                return HeadquartersFailure.CorruptSnapshot;
            if (state.LastObservedAtUtc.Offset != TimeSpan.Zero || !ValidNeeds(state.Needs))
                return HeadquartersFailure.CorruptSnapshot;
            if (!state.CareEventCount.HasValue || !state.ObservationCount.HasValue ||
                !state.DecayAnchorUtc.HasValue)
                return HeadquartersFailure.CorruptSnapshot;
            long careEventCount = state.CareEventCount.Value;
            long observationCount = state.ObservationCount.Value;
            DateTimeOffset decayAnchorUtc = state.DecayAnchorUtc.Value;
            if (decayAnchorUtc.Offset != TimeSpan.Zero || decayAnchorUtc > state.LastObservedAtUtc ||
                state.LastObservedAtUtc - decayAnchorUtc >= rules.ScreenDecayPeriod ||
                careEventCount < 0 || observationCount < 0 ||
                observationCount > state.Revision - 1 ||
                careEventCount != state.EventLedger.Count ||
                state.Revision - 1 - observationCount != careEventCount)
                return HeadquartersFailure.CorruptSnapshot;

            var cosmeticIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (string cosmeticId in state.CosmeticIds)
                if (string.IsNullOrWhiteSpace(cosmeticId) || !cosmeticIds.Add(cosmeticId))
                    return HeadquartersFailure.CorruptSnapshot;

            var counters = new Dictionary<UtcDay, DailyTrustCounter>();
            foreach (DailyTrustCounter counter in state.DailyCounters)
            {
                if (counter.ProfileId != state.ProfileId || !ValidDay(counter.Day) || counters.ContainsKey(counter.Day))
                    return HeadquartersFailure.CorruptSnapshot;
                if (counter.CareTrustAwarded < 0 || counter.CareTrustAwarded > rules.CareTrustDailyCap ||
                    counter.TotalSyntheticTrustAwarded < counter.CareTrustAwarded ||
                    counter.TotalSyntheticTrustAwarded > rules.ProgressionRules.Care.TrustDailyCap)
                    return HeadquartersFailure.CorruptSnapshot;
                var paid = new HashSet<CareKind>();
                foreach (CareKind kind in counter.PaidCareKinds)
                    if (!Enum.IsDefined(typeof(CareKind), kind) || !paid.Add(kind))
                        return HeadquartersFailure.CorruptSnapshot;
                if (paid.Count > counter.CareTrustAwarded)
                    return HeadquartersFailure.CorruptSnapshot;
                counters.Add(counter.Day, counter);
            }

            var eventIds = new HashSet<CareEventId>();
            var eventRevisions = new HashSet<long>();
            var careByDay = new Dictionary<UtcDay, int>();
            var paidByDay = new Dictionary<UtcDay, HashSet<CareKind>>();
            int recordedCareTrust = 0;
            foreach (PersistedCareEvent persisted in state.EventLedger)
            {
                if (persisted.ProfileId != state.ProfileId || persisted.HeroId != state.HeroId ||
                    !persisted.EventId.IsDefined || !eventIds.Add(persisted.EventId) ||
                    !Enum.IsDefined(typeof(CareKind), persisted.Kind) ||
                    persisted.OccurredAtUtc.Offset != TimeSpan.Zero ||
                    persisted.OccurredAtUtc > state.LastObservedAtUtc)
                    return HeadquartersFailure.CorruptSnapshot;
                CareReceipt receipt = persisted.Receipt;
                if (receipt.Kind != persisted.Kind || receipt.Reaction != Reaction(persisted.Kind) ||
                    !ValidNeeds(receipt.Needs) || receipt.TrustDelta < 0 ||
                    receipt.TrustDelta > rules.TrustPerUniqueAction ||
                    receipt.XpDelta != 0 || receipt.SparksDelta != 0 || receipt.ExpeditionProgressDelta != 0 ||
                    receipt.AppliedRevision <= 1 || receipt.AppliedRevision > state.Revision ||
                    !eventRevisions.Add(receipt.AppliedRevision))
                    return HeadquartersFailure.CorruptSnapshot;
                UtcDay day = UtcDay.From(persisted.OccurredAtUtc);
                if (!counters.ContainsKey(day)) return HeadquartersFailure.CorruptSnapshot;
                careByDay[day] = checked((careByDay.TryGetValue(day, out int currentCare) ? currentCare : 0) + receipt.TrustDelta);
                if (receipt.TrustDelta > 0)
                {
                    if (!paidByDay.TryGetValue(day, out HashSet<CareKind>? paidKinds))
                    {
                        paidKinds = new HashSet<CareKind>();
                        paidByDay.Add(day, paidKinds);
                    }
                    if (!paidKinds.Add(persisted.Kind)) return HeadquartersFailure.CorruptSnapshot;
                }
                recordedCareTrust = checked(recordedCareTrust + receipt.TrustDelta);
            }

            foreach (KeyValuePair<UtcDay, DailyTrustCounter> pair in counters)
            {
                int recorded = careByDay.TryGetValue(pair.Key, out int value) ? value : 0;
                if (recorded != pair.Value.CareTrustAwarded) return HeadquartersFailure.CorruptSnapshot;
                var persistedPaid = new HashSet<CareKind>(pair.Value.PaidCareKinds);
                var recordedPaid = paidByDay.TryGetValue(pair.Key, out HashSet<CareKind>? valuePaid)
                    ? valuePaid
                    : new HashSet<CareKind>();
                if (!persistedPaid.SetEquals(recordedPaid)) return HeadquartersFailure.CorruptSnapshot;
            }
            if (state.HeroTrust < recordedCareTrust) return HeadquartersFailure.CorruptSnapshot;
            return HeadquartersFailure.None;
        }

        private NeedState ApplyNeed(NeedState needs, CareKind kind)
        {
            switch (kind)
            {
                case CareKind.Feed:
                    return new NeedState(rules.ClampNeed((long)needs.Satiety + rules.FeedIncrease), needs.Energy, needs.Mood);
                case CareKind.PlayWithHero:
                    return new NeedState(needs.Satiety, needs.Energy, rules.ClampNeed((long)needs.Mood + rules.PlayIncrease));
                case CareKind.Clean:
                    return new NeedState(needs.Satiety, needs.Energy, rules.ClampNeed((long)needs.Mood + rules.CleanIncrease));
                case CareKind.Rest:
                    return new NeedState(needs.Satiety, rules.RestTarget, needs.Mood);
                default:
                    throw new ArgumentOutOfRangeException(nameof(kind));
            }
        }

        private NeedState ObserveNeeds(HeadquartersSnapshot state, DateTimeOffset nowUtc, out DateTimeOffset decayAnchorUtc)
        {
            TimeSpan sinceLastObservation = nowUtc - state.LastObservedAtUtc;
            if (sinceLastObservation >= rules.OfflineRecoveryAfter)
            {
                decayAnchorUtc = nowUtc;
                return new NeedState(
                    Math.Max(state.Needs.Satiety, rules.OfflineSatietyFloor),
                    rules.OfflineEnergyTarget,
                    Math.Max(state.Needs.Mood, rules.OfflineMoodFloor));
            }

            DateTimeOffset anchorUtc = state.DecayAnchorUtc!.Value;
            long periods = (nowUtc - anchorUtc).Ticks / rules.ScreenDecayPeriod.Ticks;
            long decay = checked(periods * rules.ScreenDecayAmount);
            decayAnchorUtc = anchorUtc.AddTicks(checked(periods * rules.ScreenDecayPeriod.Ticks));
            return new NeedState(
                rules.ClampNeed((long)state.Needs.Satiety - decay),
                rules.ClampNeed((long)state.Needs.Energy - decay),
                state.Needs.Mood);
        }

        private static CareReactionCue Reaction(CareKind kind)
        {
            switch (kind)
            {
                case CareKind.Feed: return CareReactionCue.Fed;
                case CareKind.PlayWithHero: return CareReactionCue.Played;
                case CareKind.Clean: return CareReactionCue.Cleaned;
                case CareKind.Rest: return CareReactionCue.Rested;
                default: throw new ArgumentOutOfRangeException(nameof(kind));
            }
        }

        private static PersistedCareEvent? FindEvent(
            IReadOnlyList<PersistedCareEvent> ledger,
            CareEventId eventId)
        {
            foreach (PersistedCareEvent persisted in ledger)
                if (persisted.EventId == eventId) return persisted;
            return null;
        }

        private static DailyTrustCounter? FindCounter(
            IReadOnlyList<DailyTrustCounter> counters,
            UtcDay day)
        {
            foreach (DailyTrustCounter counter in counters)
                if (counter.Day == day) return counter;
            return null;
        }

        private bool ValidNeeds(NeedState needs) =>
            needs.Satiety >= rules.NeedMinimum && needs.Satiety <= rules.NeedMaximum &&
            needs.Energy >= rules.NeedMinimum && needs.Energy <= rules.NeedMaximum &&
            needs.Mood >= rules.NeedMinimum && needs.Mood <= rules.NeedMaximum;

        private static bool ValidDay(UtcDay day)
        {
            try
            {
                _ = new DateTime(day.Year, day.Month, day.Day, 0, 0, 0, DateTimeKind.Utc);
                return true;
            }
            catch (ArgumentOutOfRangeException)
            {
                return false;
            }
        }

        private static HeadquartersSnapshot Copy(
            HeadquartersSnapshot state,
            NeedState needs,
            long revision,
            DateTimeOffset lastObservedAtUtc,
            int heroTrust,
            IEnumerable<PersistedCareEvent> ledger,
            IEnumerable<DailyTrustCounter> counters,
            long careEventCount,
            long observationCount,
            DateTimeOffset decayAnchorUtc) =>
            new HeadquartersSnapshot(
                state.SchemaVersion,
                state.ProfileId,
                state.AssignmentId,
                state.HeroId,
                state.Archetype,
                state.BondState,
                state.TotalXp,
                state.Level,
                heroTrust,
                state.WalletSparks,
                state.CosmeticIds,
                needs,
                revision,
                lastObservedAtUtc,
                ledger,
                counters,
                careEventCount,
                observationCount,
                decayAnchorUtc);
    }
}
