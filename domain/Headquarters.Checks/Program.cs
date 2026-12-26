using System;
using System.Collections.Generic;
using Dvoroviki.Progression;

namespace Dvoroviki.Headquarters.Checks
{
    internal static class Program
    {
        private static readonly ProfileId ProfileA = new ProfileId("synthetic-profile-a");
        private static readonly ProfileId ProfileB = new ProfileId("synthetic-profile-b");
        private static readonly HeroId HeroA = new HeroId("impulse-a");
        private static readonly HeroId HeroB = new HeroId("impulse-b");
        private static readonly DateTimeOffset DayOne = new DateTimeOffset(2026, 9, 23, 9, 0, 0, TimeSpan.Zero);
        private static int passed;
        private static int failed;
        private static string? selectedGroup;

        private static int Main(string[] args)
        {
            selectedGroup = args.Length == 2 && args[0] == "--group" ? args[1] : null;
            if (args.Length != 0 && selectedGroup == null)
            {
                Console.WriteLine("usage: Headquarters.Checks [--group red1|red2|red3]");
                return 2;
            }

            Run("red1", "same assignment is idempotent and revision-stable", StableAssignmentIsIdempotent);
            Run("red1", "conflicting assignment is rejected without a write", ConflictingAssignmentIsRejected);
            Run("red1", "two synthetic profiles remain isolated", SyntheticProfilesAreIsolated);
            Run("red1", "new Impulse is L1 with profile wallet and hero trust separated", NewHeroOwnershipIsSeparated);

            Run("red2", "four care kinds apply baseline needs and semantic cues", FourCareKindsApplySemanticResults);
            Run("red2", "persisted duplicate event replays one result after reload", DuplicateEventIsPersistedAndIdempotent);
            Run("red2", "duplicate event id with changed payload is rejected", ChangedDuplicatePayloadIsRejected);
            Run("red2", "new repeated care reacts and changes need without more trust", NewRepeatedCareDoesNotPayTrustTwice);
            Run("red2", "care cap and zero XP sparks expedition are enforced", CareCapAndZeroRewardsAreEnforced);
            Run("red2", "foreign targets UTC dates and arena naming fail closed", InvalidTargetsDatesAndArenaNamingAreRejected);
            Run("red2", "profile total daily cap constrains hero trust delta", OverallDailyCapConstrainsCare);

            Run("red3", "seven-day return preserves every permanent field", SevenDayReturnPreservesPermanentProgress);
            Run("red3", "failed save stays unpublished and retry writes once", FailedSaveRollsBackUntilReloadAndRetry);
            Run("red3", "CAS conflict stays unpublished and requires reload", CasConflictRequiresReload);
            Run("red3", "reload keeps ledger across UTC rollover and rejects stale new event", ReloadAndUtcRolloverAreStable);
            Run("red3", "corrupt unsupported and foreign snapshots never reset silently", InvalidSnapshotsFailClosed);
            Run("red3", "partially missing persisted counters reject whole snapshot", PartialLedgerStateIsRejected);
            Run("red3", "store and host expose deep copies", StoreAndHostUseDeepCopies);
            Run("fix1", "lost paid event and bucket reject reload", LostPaidEventAndBucketRejectReload);
            Run("fix1", "lost zero trust event rejects reload", LostZeroTrustEventRejectsReload);
            Run("fix2", "split observations retain ten minute decay", SplitObservationsRetainDecay);
            Run("fix2", "care between observations retains decay", CareBetweenObservationsRetainsDecay);
            Run("fix2", "multiple short observations retain decay", RepeatedShortObservationsRetainDecay);
            Run("fix3", "non UTC replay payload is rejected", NonUtcReplayIsRejected);
            Run("fix3", "non UTC trusted time rejects replay", NonUtcTrustedTimeRejectsReplay);
            Run("fix2", "omitted schema two continuity fields reject reload", OmittedContinuityFieldsRejectReload);
            Run("fix2", "null decay anchor rejects reload despite present counts", NullDecayAnchorRejectsReload);
            Run("fix2", "null care event count rejects reload", NullCareEventCountRejectsReload);
            Run("fix2", "null observation count rejects reload", NullObservationCountRejectsReload);

            Console.WriteLine($"headquarters_checks group={selectedGroup ?? "all"} passed={passed} failed={failed}");
            return failed == 0 ? 0 : 1;
        }

        private static void StableAssignmentIsIdempotent()
        {
            var store = new InMemoryHeadquartersStore();
            HeadquartersHost host = NewHost(store, ProfileA);
            HeadquartersResponse first = host.EnsureArrival(AssignmentA(), DayOne);
            HeadquartersResponse retry = host.EnsureArrival(AssignmentA(), DayOne.AddMinutes(1));
            Check(first.Succeeded && first.Changed, "first arrival was not saved");
            Check(retry.Succeeded && !retry.Changed, "same assignment was not idempotent");
            Equal(1L, RequireSnapshot(retry).Revision, "retry revision");
            Equal(HeroA, RequireSnapshot(retry).HeroId, "retry hero");
            Equal(1, store.SuccessfulSaves, "arrival save count");
        }

        private static void ConflictingAssignmentIsRejected()
        {
            var store = new InMemoryHeadquartersStore();
            HeadquartersHost host = NewHost(store, ProfileA);
            RequireSuccess(host.EnsureArrival(AssignmentA(), DayOne), "arrival");
            var other = new HeroAssignment(
                new AssignmentId("assignment-a-replacement"),
                new HeroId("impulse-a-replacement"),
                HeroArchetype.Impulse,
                0,
                0,
                0,
                Array.Empty<string>());
            HeadquartersResponse rejected = host.EnsureArrival(other, DayOne.AddMinutes(1));
            Failure(HeadquartersFailure.AssignmentConflict, rejected, "assignment conflict");
            Equal(1, store.SuccessfulSaves, "conflict save count");
            Equal(HeroA, RequireStored(store, ProfileA).HeroId, "stored hero");
        }

        private static void SyntheticProfilesAreIsolated()
        {
            var store = new InMemoryHeadquartersStore();
            HeadquartersSnapshot a = RequireSnapshot(NewHost(store, ProfileA).EnsureArrival(AssignmentA(), DayOne));
            HeadquartersSnapshot b = RequireSnapshot(NewHost(store, ProfileB).EnsureArrival(AssignmentB(), DayOne));
            Check(a.ProfileId != b.ProfileId, "profile ids crossed");
            Check(a.HeroId != b.HeroId, "hero ids crossed");
            Equal(HeroA, RequireStored(store, ProfileA).HeroId, "profile A key");
            Equal(HeroB, RequireStored(store, ProfileB).HeroId, "profile B key");
            Equal(2, store.SuccessfulSaves, "isolated save count");
        }

        private static void NewHeroOwnershipIsSeparated()
        {
            var store = new InMemoryHeadquartersStore();
            HeadquartersSnapshot state = RequireSnapshot(NewHost(store, ProfileA).EnsureArrival(AssignmentA(), DayOne));
            Equal(1, state.Level, "new hero level");
            Equal(0L, state.TotalXp, "new hero XP");
            Equal(5, state.HeroTrust, "hero trust");
            Equal(17L, state.WalletSparks, "profile wallet");
            Equal(HeroBondState.Provisional, state.BondState, "bond state");
            Equal(HeroArchetype.Impulse, state.Archetype, "archetype");
        }

        private static void FourCareKindsApplySemanticResults()
        {
            CheckCareEffect(CareKind.Feed, CareReactionCue.Fed, new NeedState(90, 70, 70));
            CheckCareEffect(CareKind.PlayWithHero, CareReactionCue.Played, new NeedState(70, 70, 90));
            CheckCareEffect(CareKind.Clean, CareReactionCue.Cleaned, new NeedState(70, 70, 80));
            CheckCareEffect(CareKind.Rest, CareReactionCue.Rested, new NeedState(70, 100, 70));
        }

        private static void DuplicateEventIsPersistedAndIdempotent()
        {
            var store = new InMemoryHeadquartersStore();
            HeadquartersHost firstHost = ArrivedHost(store, ProfileA, AssignmentA());
            CareCommand command = Care("event-duplicate", CareKind.Feed, DayOne.AddMinutes(1));
            HeadquartersResponse applied = firstHost.ApplyCare(command, DayOne.AddMinutes(1));
            Equal(2L, RequireSnapshot(applied).Revision, "applied revision");
            Equal(2, store.SuccessfulSaves, "initial saved writes");

            HeadquartersHost secondHost = NewHost(store, ProfileA);
            RequireSuccess(secondHost.Reload(), "reload");
            HeadquartersResponse replay = secondHost.ApplyCare(command, DayOne.AddHours(2));
            Check(replay.Succeeded && replay.IdempotentReplay && !replay.Changed, "retry was not a persisted replay");
            Equal(2L, RequireSnapshot(replay).Revision, "replay revision");
            Equal(CareReactionCue.Fed, RequireCare(replay).Reaction, "replay reaction");
            Equal(2, store.SuccessfulSaves, "replay wrote again");
        }

        private static void ChangedDuplicatePayloadIsRejected()
        {
            var store = new InMemoryHeadquartersStore();
            HeadquartersHost host = ArrivedHost(store, ProfileA, AssignmentA());
            RequireSuccess(host.ApplyCare(Care("event-payload", CareKind.Feed, DayOne.AddMinutes(1)), DayOne.AddMinutes(1)), "first care");
            HeadquartersResponse changed = host.ApplyCare(
                Care("event-payload", CareKind.Clean, DayOne.AddMinutes(1)),
                DayOne.AddMinutes(2));
            Failure(HeadquartersFailure.EventPayloadConflict, changed, "changed duplicate");
            Equal(2, store.SuccessfulSaves, "changed duplicate save count");
        }

        private static void NewRepeatedCareDoesNotPayTrustTwice()
        {
            var store = new InMemoryHeadquartersStore();
            HeadquartersHost firstHost = ArrivedHost(store, ProfileA, AssignmentA());
            HeadquartersResponse first = firstHost.ApplyCare(Care("feed-1", CareKind.Feed, DayOne.AddMinutes(1)), DayOne.AddMinutes(1));
            Equal(2, RequireCare(first).TrustDelta, "first feed trust");

            HeadquartersHost secondHost = NewHost(store, ProfileA);
            RequireSuccess(secondHost.Reload(), "reload");
            HeadquartersResponse repeated = secondHost.ApplyCare(Care("feed-2", CareKind.Feed, DayOne.AddMinutes(2)), DayOne.AddMinutes(2));
            Equal(0, RequireCare(repeated).TrustDelta, "repeat feed trust");
            Equal(CareReactionCue.Fed, RequireCare(repeated).Reaction, "repeat feed reaction");
            Equal(100, RequireSnapshot(repeated).Needs.Satiety, "repeat feed need");
            Equal(7, RequireSnapshot(repeated).HeroTrust, "repeat feed hero trust");
        }

        private static void CareCapAndZeroRewardsAreEnforced()
        {
            var store = new InMemoryHeadquartersStore();
            HeadquartersHost host = ArrivedHost(store, ProfileA, AssignmentA());
            CareKind[] kinds = { CareKind.Feed, CareKind.PlayWithHero, CareKind.Clean, CareKind.Rest };
            int[] trust = { 2, 2, 2, 0 };
            for (int index = 0; index < kinds.Length; index++)
            {
                HeadquartersResponse response = host.ApplyCare(
                    Care("cap-" + index, kinds[index], DayOne.AddMinutes(index + 1)),
                    DayOne.AddMinutes(index + 1));
                CareReceipt receipt = RequireCare(response);
                Equal(trust[index], receipt.TrustDelta, "trust delta " + kinds[index]);
                Equal(0L, receipt.XpDelta, "care XP " + kinds[index]);
                Equal(0L, receipt.SparksDelta, "care sparks " + kinds[index]);
                Equal(0L, receipt.ExpeditionProgressDelta, "care expedition " + kinds[index]);
            }

            HeadquartersSnapshot state = host.CurrentSnapshot ?? throw new InvalidOperationException("missing current state");
            Equal(11, state.HeroTrust, "hero trust after cap");
            Equal(0L, state.TotalXp, "XP after care");
            Equal(17L, state.WalletSparks, "wallet after care");
            Equal(4, state.EventLedger.Count, "ledger count");
            DailyTrustCounter counter = FindCounter(state, UtcDay.From(DayOne));
            Equal(6, counter.CareTrustAwarded, "care daily counter");
            Equal(6, counter.TotalSyntheticTrustAwarded, "total daily counter");
            Equal(3, counter.PaidCareKinds.Count, "paid kinds count");
        }

        private static void InvalidTargetsDatesAndArenaNamingAreRejected()
        {
            var store = new InMemoryHeadquartersStore();
            HeadquartersHost host = ArrivedHost(store, ProfileA, AssignmentA());
            int before = store.SuccessfulSaves;
            Failure(
                HeadquartersFailure.ForeignProfile,
                host.ApplyCare(new CareCommand(new CareEventId("foreign-profile"), ProfileB, HeroA, CareKind.Feed, DayOne), DayOne),
                "foreign profile");
            Failure(
                HeadquartersFailure.ForeignHero,
                host.ApplyCare(new CareCommand(new CareEventId("foreign-hero"), ProfileA, HeroB, CareKind.Feed, DayOne), DayOne),
                "foreign hero");
            Failure(
                HeadquartersFailure.FutureEvent,
                host.ApplyCare(Care("future", CareKind.Feed, DayOne.AddSeconds(1)), DayOne),
                "future event");
            Failure(
                HeadquartersFailure.PastUtcDay,
                host.ApplyCare(Care("past", CareKind.Feed, DayOne.AddDays(-1)), DayOne),
                "past event");
            var localOffset = new DateTimeOffset(2026, 9, 23, 14, 0, 0, TimeSpan.FromHours(5));
            Failure(
                HeadquartersFailure.InvalidUtc,
                host.ApplyCare(Care("local", CareKind.Feed, localOffset), localOffset),
                "local time");
            Equal(before, store.SuccessfulSaves, "invalid command writes");
            Check(Array.IndexOf(Enum.GetNames(typeof(CareKind)), "PlayWithHero") >= 0, "PlayWithHero enum missing");
            Check(Array.IndexOf(Enum.GetNames(typeof(CareKind)), "PlayArena") < 0, "arena action leaked into care enum");
        }

        private static void OverallDailyCapConstrainsCare()
        {
            var store = new InMemoryHeadquartersStore();
            HeadquartersHost writer = ArrivedHost(store, ProfileA, AssignmentA());
            HeadquartersSnapshot original = writer.CurrentSnapshot ?? throw new InvalidOperationException("missing current state");
            var existing = new DailyTrustCounter(ProfileA, UtcDay.From(DayOne), 0, 9, Array.Empty<CareKind>());
            store.Inject(ProfileA, WithCounters(original, new[] { existing }));
            HeadquartersHost host = NewHost(store, ProfileA);
            RequireSuccess(host.Reload(), "reload preloaded total");
            HeadquartersResponse response = host.ApplyCare(Care("overall-cap", CareKind.Feed, DayOne.AddMinutes(1)), DayOne.AddMinutes(1));
            Equal(1, RequireCare(response).TrustDelta, "overall cap delta");
            DailyTrustCounter counter = FindCounter(RequireSnapshot(response), UtcDay.From(DayOne));
            Equal(1, counter.CareTrustAwarded, "overall cap care total");
            Equal(10, counter.TotalSyntheticTrustAwarded, "overall cap profile total");
        }

        private static void SevenDayReturnPreservesPermanentProgress()
        {
            var store = new InMemoryHeadquartersStore();
            var assignment = new HeroAssignment(
                new AssignmentId("assignment-seven-day"),
                HeroA,
                HeroArchetype.Impulse,
                99,
                13,
                41,
                new[] { "cosmetic-alpha", "cosmetic-beta" });
            HeadquartersHost writer = ArrivedHost(store, ProfileA, assignment);
            HeadquartersSnapshot before = writer.CurrentSnapshot ?? throw new InvalidOperationException("missing current state");
            before = WithNeedsAndObservation(before, new NeedState(20, 30, 40), DayOne);
            store.Inject(ProfileA, before);

            HeadquartersHost host = NewHost(store, ProfileA);
            RequireSuccess(host.Reload(), "seven-day reload");
            HeadquartersSnapshot after = RequireSnapshot(host.ObserveReturn(DayOne.AddDays(7)));
            Equal(before.ProfileId, after.ProfileId, "profile after return");
            Equal(before.AssignmentId, after.AssignmentId, "assignment after return");
            Equal(before.HeroId, after.HeroId, "hero after return");
            Equal(before.TotalXp, after.TotalXp, "XP after return");
            Equal(before.Level, after.Level, "level after return");
            Equal(before.HeroTrust, after.HeroTrust, "trust after return");
            Equal(before.WalletSparks, after.WalletSparks, "wallet after return");
            Equal(before.BondState, after.BondState, "bond after return");
            EqualStrings(before.CosmeticIds, after.CosmeticIds, "cosmetics after return");
            Needs(new NeedState(60, 80, 70), after.Needs, "seven-day recovery");
        }

        private static void FailedSaveRollsBackUntilReloadAndRetry()
        {
            var store = new InMemoryHeadquartersStore();
            HeadquartersHost host = ArrivedHost(store, ProfileA, AssignmentA());
            CareCommand command = Care("fault-retry", CareKind.Feed, DayOne.AddMinutes(1));
            store.FailNextSave = true;
            HeadquartersResponse failedSave = host.ApplyCare(command, DayOne.AddMinutes(1));
            Failure(HeadquartersFailure.StoreFailure, failedSave, "faulted save");
            Equal(1L, host.CurrentSnapshot?.Revision ?? -1, "published revision after fault");
            Equal(1L, RequireStored(store, ProfileA).Revision, "stored revision after fault");
            Failure(HeadquartersFailure.ReloadRequired, host.ApplyCare(command, DayOne.AddMinutes(1)), "retry without reload");
            RequireSuccess(host.Reload(), "reload after fault");
            HeadquartersResponse retry = host.ApplyCare(command, DayOne.AddMinutes(1));
            Equal(2L, RequireSnapshot(retry).Revision, "retry revision");
            Equal(1, RequireSnapshot(retry).EventLedger.Count, "retry ledger count");
            Equal(3, store.SaveAttempts, "save attempts including fault");
            Equal(2, store.SuccessfulSaves, "successful writes including arrival");
        }

        private static void CasConflictRequiresReload()
        {
            var store = new InMemoryHeadquartersStore();
            HeadquartersHost host = ArrivedHost(store, ProfileA, AssignmentA());
            CareCommand command = Care("cas-retry", CareKind.Clean, DayOne.AddMinutes(1));
            store.ConflictNextSave = true;
            HeadquartersResponse conflict = host.ApplyCare(command, DayOne.AddMinutes(1));
            Failure(HeadquartersFailure.StoreConflict, conflict, "CAS conflict");
            Equal(1L, host.CurrentSnapshot?.Revision ?? -1, "published revision after conflict");
            Failure(HeadquartersFailure.ReloadRequired, host.ApplyCare(command, DayOne.AddMinutes(1)), "CAS retry without reload");
            RequireSuccess(host.Reload(), "reload after CAS conflict");
            RequireSuccess(host.ApplyCare(command, DayOne.AddMinutes(1)), "CAS retry");
            Equal(2L, RequireStored(store, ProfileA).Revision, "stored revision after CAS retry");
        }

        private static void ReloadAndUtcRolloverAreStable()
        {
            var store = new InMemoryHeadquartersStore();
            var dayOneLate = new DateTimeOffset(2026, 9, 23, 23, 59, 0, TimeSpan.Zero);
            var dayTwo = new DateTimeOffset(2026, 9, 24, 0, 1, 0, TimeSpan.Zero);
            HeadquartersHost firstHost = ArrivedHost(store, ProfileA, AssignmentA(), dayOneLate.AddMinutes(-1));
            CareCommand oldCommand = Care("utc-old", CareKind.Feed, dayOneLate);
            RequireSuccess(firstHost.ApplyCare(oldCommand, dayOneLate), "day-one care");

            HeadquartersHost secondHost = NewHost(store, ProfileA);
            RequireSuccess(secondHost.Reload(), "rollover reload");
            HeadquartersResponse oldReplay = secondHost.ApplyCare(oldCommand, dayTwo);
            Check(oldReplay.Succeeded && oldReplay.IdempotentReplay, "old persisted event did not replay");
            Equal(2L, RequireSnapshot(oldReplay).Revision, "old replay revision");
            Failure(
                HeadquartersFailure.PastUtcDay,
                secondHost.ApplyCare(Care("utc-stale-new", CareKind.Clean, dayOneLate), dayTwo),
                "new stale event");
            HeadquartersResponse newDay = secondHost.ApplyCare(Care("utc-new", CareKind.Feed, dayTwo), dayTwo);
            Equal(2, RequireCare(newDay).TrustDelta, "new UTC bucket trust");
            HeadquartersSnapshot final = RequireSnapshot(newDay);
            Equal(2, final.DailyCounters.Count, "UTC bucket count");
            Equal(9, final.HeroTrust, "trust across UTC days");
        }

        private static void InvalidSnapshotsFailClosed()
        {
            var corruptStore = new InMemoryHeadquartersStore();
            corruptStore.InjectCorrupt(ProfileA);
            HeadquartersHost corruptHost = NewHost(corruptStore, ProfileA);
            Failure(HeadquartersFailure.CorruptSnapshot, corruptHost.Reload(), "corrupt reload");
            Failure(HeadquartersFailure.CorruptSnapshot, corruptHost.EnsureArrival(AssignmentA(), DayOne), "corrupt arrival reset");
            Equal(0, corruptStore.SuccessfulSaves, "corrupt reset writes");

            var unsupportedStore = new InMemoryHeadquartersStore();
            HeadquartersSnapshot valid = RequireSnapshot(NewHost(unsupportedStore, ProfileA).EnsureArrival(AssignmentA(), DayOne));
            unsupportedStore.Inject(ProfileA, WithSchema(valid, 99));
            HeadquartersHost unsupportedHost = NewHost(unsupportedStore, ProfileA);
            Failure(HeadquartersFailure.UnsupportedSchema, unsupportedHost.Reload(), "unsupported reload");
            Failure(HeadquartersFailure.UnsupportedSchema, unsupportedHost.EnsureArrival(AssignmentA(), DayOne), "unsupported arrival reset");
            Equal(1, unsupportedStore.SuccessfulSaves, "unsupported reset writes");

            var foreignStore = new InMemoryHeadquartersStore();
            HeadquartersSnapshot foreign = RequireSnapshot(NewHost(foreignStore, ProfileB).EnsureArrival(AssignmentB(), DayOne));
            foreignStore.Inject(ProfileA, foreign);
            HeadquartersHost foreignHost = NewHost(foreignStore, ProfileA);
            Failure(HeadquartersFailure.ForeignProfile, foreignHost.Reload(), "foreign reload");
        }

        private static void PartialLedgerStateIsRejected()
        {
            var store = new InMemoryHeadquartersStore();
            HeadquartersHost writer = ArrivedHost(store, ProfileA, AssignmentA());
            HeadquartersSnapshot valid = RequireSnapshot(
                writer.ApplyCare(Care("partial-ledger", CareKind.Feed, DayOne.AddMinutes(1)), DayOne.AddMinutes(1)));
            store.Inject(ProfileA, WithCounters(valid, Array.Empty<DailyTrustCounter>()));
            HeadquartersHost reader = NewHost(store, ProfileA);
            Failure(HeadquartersFailure.CorruptSnapshot, reader.Reload(), "missing counter reload");
        }

        private static void StoreAndHostUseDeepCopies()
        {
            var store = new InMemoryHeadquartersStore();
            HeadquartersHost host = ArrivedHost(store, ProfileA, AssignmentA());
            HeadquartersSnapshot firstPeek = RequireStored(store, ProfileA);
            HeadquartersSnapshot secondPeek = RequireStored(store, ProfileA);
            Check(!ReferenceEquals(firstPeek, secondPeek), "store returned snapshot alias");
            Check(!ReferenceEquals(firstPeek.CosmeticIds, secondPeek.CosmeticIds), "store returned cosmetics alias");
            HeadquartersSnapshot firstHostCopy = host.CurrentSnapshot ?? throw new InvalidOperationException("missing host copy");
            HeadquartersSnapshot secondHostCopy = host.CurrentSnapshot ?? throw new InvalidOperationException("missing host copy");
            Check(!ReferenceEquals(firstHostCopy, secondHostCopy), "host returned snapshot alias");
            Check(!ReferenceEquals(firstHostCopy.EventLedger, secondHostCopy.EventLedger), "host returned ledger alias");
        }

        private static void LostPaidEventAndBucketRejectReload()
        {
            var store = new InMemoryHeadquartersStore();
            HeadquartersHost host = ArrivedHost(store, ProfileA, AssignmentA());
            HeadquartersSnapshot full = RequireSnapshot(host.ApplyCare(Care("paid-lost", CareKind.Feed, DayOne), DayOne));
            store.Inject(ProfileA, Rebuild(full, full.SchemaVersion, full.ProfileId, full.Needs,
                full.LastObservedAtUtc, Array.Empty<PersistedCareEvent>(), Array.Empty<DailyTrustCounter>(),
                full.CareEventCount, full.ObservationCount, full.DecayAnchorUtc));
            Failure(HeadquartersFailure.CorruptSnapshot, NewHost(store, ProfileA).Reload(), "lost paid event");
        }

        private static void LostZeroTrustEventRejectsReload()
        {
            var store = new InMemoryHeadquartersStore();
            HeadquartersHost host = ArrivedHost(store, ProfileA, AssignmentA());
            RequireSuccess(host.ApplyCare(Care("paid", CareKind.Feed, DayOne), DayOne), "paid care");
            HeadquartersSnapshot full = RequireSnapshot(host.ApplyCare(Care("zero-lost", CareKind.Feed, DayOne), DayOne));
            store.Inject(ProfileA, Rebuild(full, full.SchemaVersion, full.ProfileId, full.Needs,
                full.LastObservedAtUtc, new[] { full.EventLedger[0] }, full.DailyCounters,
                full.CareEventCount, full.ObservationCount, full.DecayAnchorUtc));
            Failure(HeadquartersFailure.CorruptSnapshot, NewHost(store, ProfileA).Reload(), "lost zero event");
        }

        private static void SplitObservationsRetainDecay()
        {
            var splitStore = new InMemoryHeadquartersStore();
            HeadquartersHost split = ArrivedHost(splitStore, ProfileA, AssignmentA());
            RequireSuccess(split.ObserveReturn(DayOne.AddMinutes(9)), "first observation");
            split = NewHost(splitStore, ProfileA);
            RequireSuccess(split.Reload(), "reload with decay remainder");
            HeadquartersSnapshot second = RequireSnapshot(split.ObserveReturn(DayOne.AddMinutes(18)));
            var directStore = new InMemoryHeadquartersStore();
            HeadquartersHost direct = ArrivedHost(directStore, ProfileA, AssignmentA());
            HeadquartersSnapshot once = RequireSnapshot(direct.ObserveReturn(DayOne.AddMinutes(18)));
            Needs(new NeedState(69, 69, 70), second.Needs, "split decay");
            Needs(once.Needs, second.Needs, "split vs direct");
        }

        private static void CareBetweenObservationsRetainsDecay()
        {
            var store = new InMemoryHeadquartersStore();
            HeadquartersHost host = ArrivedHost(store, ProfileA, AssignmentA());
            RequireSuccess(host.ApplyCare(Care("care-at-nine", CareKind.Feed, DayOne.AddMinutes(9)),
                DayOne.AddMinutes(9)), "care at nine");
            HeadquartersSnapshot observed = RequireSnapshot(host.ObserveReturn(DayOne.AddMinutes(18)));
            Needs(new NeedState(89, 69, 70), observed.Needs, "care remainder");
        }

        private static void RepeatedShortObservationsRetainDecay()
        {
            var store = new InMemoryHeadquartersStore();
            HeadquartersHost host = ArrivedHost(store, ProfileA, AssignmentA());
            for (int minute = 3; minute <= 21; minute += 3)
            {
                host = NewHost(store, ProfileA);
                RequireSuccess(host.Reload(), "short interval reload");
                RequireSuccess(host.ObserveReturn(DayOne.AddMinutes(minute)), "short observation");
            }
            Needs(new NeedState(68, 68, 70), host.CurrentSnapshot!.Needs, "cumulative decay");
        }

        private static void NonUtcReplayIsRejected()
        {
            var store = new InMemoryHeadquartersStore();
            HeadquartersHost writer = ArrivedHost(store, ProfileA, AssignmentA());
            RequireSuccess(writer.ApplyCare(Care("offset-replay", CareKind.Feed, DayOne), DayOne), "initial care");
            CareCommand changedOffset = Care("offset-replay", CareKind.Feed,
                DayOne.ToOffset(TimeSpan.FromHours(3)));
            Failure(HeadquartersFailure.InvalidUtc,
                NewHost(store, ProfileA).ApplyCare(changedOffset, DayOne), "offset replay");
        }

        private static void NonUtcTrustedTimeRejectsReplay()
        {
            var store = new InMemoryHeadquartersStore();
            HeadquartersHost writer = ArrivedHost(store, ProfileA, AssignmentA());
            RequireSuccess(writer.ApplyCare(Care("clock-replay", CareKind.Feed, DayOne), DayOne), "initial care");
            Failure(HeadquartersFailure.InvalidUtc,
                NewHost(store, ProfileA).ApplyCare(Care("clock-replay", CareKind.Feed, DayOne),
                    DayOne.ToOffset(TimeSpan.FromHours(3))), "non-UTC trusted time");
        }

        private static void OmittedContinuityFieldsRejectReload()
        {
            var store = new InMemoryHeadquartersStore();
            HeadquartersHost writer = ArrivedHost(store, ProfileA, AssignmentA());
            HeadquartersSnapshot full = RequireSnapshot(writer.ApplyCare(
                Care("edge16", CareKind.Feed, DayOne.AddMinutes(9)), DayOne.AddMinutes(9)));
            store.Inject(ProfileA, Rebuild(full, full.SchemaVersion, full.ProfileId, full.Needs,
                full.LastObservedAtUtc, full.EventLedger, full.DailyCounters));
            Failure(HeadquartersFailure.CorruptSnapshot, NewHost(store, ProfileA).Reload(), "missing v2 fields");
        }

        private static void NullDecayAnchorRejectsReload()
        {
            var store = new InMemoryHeadquartersStore();
            HeadquartersHost writer = ArrivedHost(store, ProfileA, AssignmentA());
            HeadquartersSnapshot full = RequireSnapshot(writer.ApplyCare(
                Care("edge17", CareKind.Feed, DayOne.AddMinutes(9)), DayOne.AddMinutes(9)));
            store.Inject(ProfileA, Rebuild(full, full.SchemaVersion, full.ProfileId, full.Needs,
                full.LastObservedAtUtc, full.EventLedger, full.DailyCounters,
                full.CareEventCount, full.ObservationCount, null));
            Failure(HeadquartersFailure.CorruptSnapshot, NewHost(store, ProfileA).Reload(), "missing v2 anchor");
        }

        private static void NullCareEventCountRejectsReload()
        {
            var store = new InMemoryHeadquartersStore();
            HeadquartersSnapshot full = RequireSnapshot(ArrivedHost(store, ProfileA, AssignmentA())
                .ApplyCare(Care("missing-event-count", CareKind.Feed, DayOne), DayOne));
            store.Inject(ProfileA, Rebuild(full, full.SchemaVersion, full.ProfileId, full.Needs,
                full.LastObservedAtUtc, full.EventLedger, full.DailyCounters,
                null, full.ObservationCount, full.DecayAnchorUtc));
            Failure(HeadquartersFailure.CorruptSnapshot, NewHost(store, ProfileA).Reload(), "missing event count");
        }

        private static void NullObservationCountRejectsReload()
        {
            var store = new InMemoryHeadquartersStore();
            HeadquartersHost host = ArrivedHost(store, ProfileA, AssignmentA());
            HeadquartersSnapshot full = RequireSnapshot(host.ObserveReturn(DayOne.AddMinutes(9)));
            store.Inject(ProfileA, Rebuild(full, full.SchemaVersion, full.ProfileId, full.Needs,
                full.LastObservedAtUtc, full.EventLedger, full.DailyCounters,
                full.CareEventCount, null, full.DecayAnchorUtc));
            Failure(HeadquartersFailure.CorruptSnapshot, NewHost(store, ProfileA).Reload(), "missing observation count");
        }

        private static void CheckCareEffect(CareKind kind, CareReactionCue reaction, NeedState expectedNeeds)
        {
            var store = new InMemoryHeadquartersStore();
            HeadquartersHost host = ArrivedHost(store, ProfileA, AssignmentA());
            HeadquartersResponse response = host.ApplyCare(Care("effect-" + kind, kind, DayOne.AddMinutes(1)), DayOne.AddMinutes(1));
            CareReceipt receipt = RequireCare(response);
            Equal(reaction, receipt.Reaction, "reaction " + kind);
            Needs(expectedNeeds, receipt.Needs, "needs " + kind);
            Equal(2, receipt.TrustDelta, "trust " + kind);
            Equal(0L, receipt.XpDelta, "XP " + kind);
            Equal(0L, receipt.SparksDelta, "sparks " + kind);
            Equal(0L, receipt.ExpeditionProgressDelta, "expedition " + kind);
        }

        private static HeadquartersHost ArrivedHost(
            InMemoryHeadquartersStore store,
            ProfileId profile,
            HeroAssignment assignment,
            DateTimeOffset? at = null)
        {
            HeadquartersHost host = NewHost(store, profile);
            RequireSuccess(host.EnsureArrival(assignment, at ?? DayOne), "arrival fixture");
            return host;
        }

        private static HeadquartersHost NewHost(InMemoryHeadquartersStore store, ProfileId profile) =>
            new HeadquartersHost(profile, store, BaselineRules());

        private static HeroAssignment AssignmentA() => new HeroAssignment(
            new AssignmentId("assignment-a"),
            HeroA,
            HeroArchetype.Impulse,
            0,
            5,
            17,
            new[] { "cosmetic-a" });

        private static HeroAssignment AssignmentB() => new HeroAssignment(
            new AssignmentId("assignment-b"),
            HeroB,
            HeroArchetype.Impulse,
            0,
            1,
            3,
            new[] { "cosmetic-b" });

        private static CareCommand Care(string eventId, CareKind kind, DateTimeOffset occurredAtUtc) =>
            new CareCommand(new CareEventId(eventId), ProfileA, HeroA, kind, occurredAtUtc);

        private static HeadquartersRules BaselineRules()
        {
            var progression = new BalanceRules(
                "balance-0.1.0",
                new HeroRules(30, 100, 80),
                new StepRules(new[] { new StepBand(1000, 4) }, 100, 200),
                new StoryRules(new long[] { 20, 10, 5 }, 1, 1, 3),
                new PuzzleRules(10, 1, 1, 6),
                new LegacyCompetitionRules(0, 0, 0, 0, 0),
                new LegacyCompetitionRules(0, 0, 0, 0, 0),
                new CareRules(0, 0, 10));
            return new HeadquartersRules(
                progression,
                0,
                100,
                70,
                TimeSpan.FromMinutes(10),
                1,
                TimeSpan.FromHours(1),
                60,
                80,
                70,
                20,
                20,
                10,
                100,
                2,
                6,
                new[] { 20, 60, 120 });
        }

        private static HeadquartersSnapshot WithCounters(HeadquartersSnapshot state, IEnumerable<DailyTrustCounter> counters) =>
            Rebuild(state, state.SchemaVersion, state.ProfileId, state.Needs, state.LastObservedAtUtc,
                state.EventLedger, counters, state.CareEventCount, state.ObservationCount, state.DecayAnchorUtc);

        private static HeadquartersSnapshot WithNeedsAndObservation(
            HeadquartersSnapshot state,
            NeedState needs,
            DateTimeOffset lastObservedAtUtc) =>
            Rebuild(state, state.SchemaVersion, state.ProfileId, needs, lastObservedAtUtc,
                state.EventLedger, state.DailyCounters, state.CareEventCount, state.ObservationCount, state.DecayAnchorUtc);

        private static HeadquartersSnapshot WithSchema(HeadquartersSnapshot state, int schemaVersion) =>
            Rebuild(state, schemaVersion, state.ProfileId, state.Needs, state.LastObservedAtUtc,
                state.EventLedger, state.DailyCounters, state.CareEventCount, state.ObservationCount, state.DecayAnchorUtc);

        private static HeadquartersSnapshot Rebuild(
            HeadquartersSnapshot state,
            int schemaVersion,
            ProfileId profileId,
            NeedState needs,
            DateTimeOffset lastObservedAtUtc,
            IEnumerable<PersistedCareEvent> ledger,
            IEnumerable<DailyTrustCounter> counters,
            long? careEventCount = null,
            long? observationCount = null,
            DateTimeOffset? decayAnchorUtc = null) =>
            new HeadquartersSnapshot(
                schemaVersion,
                profileId,
                state.AssignmentId,
                state.HeroId,
                state.Archetype,
                state.BondState,
                state.TotalXp,
                state.Level,
                state.HeroTrust,
                state.WalletSparks,
                state.CosmeticIds,
                needs,
                state.Revision,
                lastObservedAtUtc,
                ledger,
                counters,
                careEventCount,
                observationCount,
                decayAnchorUtc);

        private static DailyTrustCounter FindCounter(HeadquartersSnapshot state, UtcDay day)
        {
            foreach (DailyTrustCounter counter in state.DailyCounters)
                if (counter.Day == day) return counter;
            throw new InvalidOperationException("Daily counter not found for " + day);
        }

        private static HeadquartersSnapshot RequireStored(InMemoryHeadquartersStore store, ProfileId profile) =>
            store.Peek(profile) ?? throw new InvalidOperationException("stored snapshot missing for " + profile);

        private static HeadquartersSnapshot RequireSnapshot(HeadquartersResponse response)
        {
            RequireSuccess(response, "response");
            return response.Snapshot ?? throw new InvalidOperationException("successful response has no snapshot");
        }

        private static CareReceipt RequireCare(HeadquartersResponse response)
        {
            RequireSuccess(response, "care response");
            return response.CareReceipt ?? throw new InvalidOperationException("successful care response has no receipt");
        }

        private static void RequireSuccess(HeadquartersResponse response, string context)
        {
            if (!response.Succeeded) throw new InvalidOperationException(context + " failed: " + response.Failure);
        }

        private static void Failure(HeadquartersFailure expected, HeadquartersResponse response, string context)
        {
            Check(!response.Succeeded, context + " unexpectedly succeeded");
            Equal(expected, response.Failure, context + " failure");
        }

        private static void Needs(NeedState expected, NeedState actual, string context)
        {
            Equal(expected.Satiety, actual.Satiety, context + " satiety");
            Equal(expected.Energy, actual.Energy, context + " energy");
            Equal(expected.Mood, actual.Mood, context + " mood");
        }

        private static void EqualStrings(IReadOnlyList<string> expected, IReadOnlyList<string> actual, string context)
        {
            Equal(expected.Count, actual.Count, context + " count");
            for (int index = 0; index < expected.Count; index++)
                Equal(expected[index], actual[index], context + " index " + index);
        }

        private static void Run(string group, string name, Action check)
        {
            if (selectedGroup != null && selectedGroup != group) return;
            try
            {
                check();
                passed++;
                Console.WriteLine("PASS [" + group + "] " + name);
            }
            catch (Exception error)
            {
                failed++;
                Console.WriteLine("FAIL [" + group + "] " + name + ": " + error.Message);
            }
        }

        private static void Equal<T>(T expected, T actual, string context)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
                throw new InvalidOperationException($"{context}: expected {expected}, got {actual}");
        }

        private static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
