using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;
using Dvoroviki.Progression;

namespace Dvoroviki.ReceiptPrototype
{
    internal sealed class HeroRecord
    {
        internal HeroRecord(Guid id, long totalXp)
        {
            if (id == Guid.Empty) throw new ArgumentOutOfRangeException(nameof(id));
            if (totalXp < 0) throw new ArgumentOutOfRangeException(nameof(totalXp));
            Id = id;
            TotalXp = totalXp;
        }

        internal Guid Id { get; }
        internal long TotalXp { get; }
        internal HeroRecord WithTotalXp(long totalXp) => new HeroRecord(Id, totalXp);
    }

    internal sealed class ProfileRecord
    {
        internal ProfileRecord(Guid id, long revision, long walletSparks, HeroRecord[] heroes, int activeHeroIndex,
            HashSet<string>? solvedPuzzleIds = null, Dictionary<string, int>? rewardedPuzzlesByDay = null)
        {
            if (id == Guid.Empty) throw new ArgumentOutOfRangeException(nameof(id));
            if (revision < 1) throw new ArgumentOutOfRangeException(nameof(revision));
            if (walletSparks < 0) throw new ArgumentOutOfRangeException(nameof(walletSparks));
            if (heroes == null) throw new ArgumentNullException(nameof(heroes));
            if (heroes.Length < 1 || heroes.Length > 3) throw new ArgumentOutOfRangeException(nameof(heroes));
            if (activeHeroIndex < 0 || activeHeroIndex >= heroes.Length)
                throw new ArgumentOutOfRangeException(nameof(activeHeroIndex));
            var heroIds = new HashSet<Guid>();
            foreach (HeroRecord hero in heroes)
            {
                if (hero == null) throw new ArgumentException("Profile heroes cannot contain null.", nameof(heroes));
                if (!heroIds.Add(hero.Id)) throw new ArgumentException("Profile hero ids must be unique.", nameof(heroes));
            }

            Id = id;
            Revision = revision;
            WalletSparks = walletSparks;
            Heroes = (HeroRecord[])heroes.Clone();
            ActiveHeroIndex = activeHeroIndex;
            SolvedPuzzleIds = solvedPuzzleIds == null
                ? new HashSet<string>(StringComparer.Ordinal)
                : new HashSet<string>(solvedPuzzleIds, StringComparer.Ordinal);
            foreach (string puzzleId in SolvedPuzzleIds)
                if (string.IsNullOrWhiteSpace(puzzleId))
                    throw new ArgumentException("Solved puzzle ids cannot be empty.", nameof(solvedPuzzleIds));
            RewardedPuzzlesByDay = rewardedPuzzlesByDay == null
                ? new Dictionary<string, int>(StringComparer.Ordinal)
                : new Dictionary<string, int>(rewardedPuzzlesByDay, StringComparer.Ordinal);
            foreach (KeyValuePair<string, int> item in RewardedPuzzlesByDay)
            {
                if (string.IsNullOrWhiteSpace(item.Key))
                    throw new ArgumentException("Reward day keys cannot be empty.", nameof(rewardedPuzzlesByDay));
                if (item.Value < 0)
                    throw new ArgumentOutOfRangeException(nameof(rewardedPuzzlesByDay));
            }
        }

        internal Guid Id { get; }
        internal long Revision { get; }
        internal long WalletSparks { get; }
        internal HeroRecord[] Heroes { get; }
        internal int ActiveHeroIndex { get; }
        internal HashSet<string> SolvedPuzzleIds { get; }
        internal Dictionary<string, int> RewardedPuzzlesByDay { get; }
    }

    internal sealed class TicketRecord
    {
        internal TicketRecord(Guid id, Guid profileId, string kind, string contentId, string contentVersion,
            BalanceRulesSnapshot rulesSnapshot, PuzzleSnapshot puzzleSnapshot, string dayKey,
            DateTimeOffset issuedAt, DateTimeOffset expiresAt, Guid[] heroIds, int activeHeroIndex,
            Guid? completedEventId = null)
        {
            if (id == Guid.Empty) throw new ArgumentOutOfRangeException(nameof(id));
            if (profileId == Guid.Empty) throw new ArgumentOutOfRangeException(nameof(profileId));
            if (string.IsNullOrWhiteSpace(kind)) throw new ArgumentException(nameof(kind));
            if (string.IsNullOrWhiteSpace(contentId)) throw new ArgumentException(nameof(contentId));
            if (string.IsNullOrWhiteSpace(contentVersion)) throw new ArgumentException(nameof(contentVersion));
            if (string.IsNullOrWhiteSpace(dayKey)) throw new ArgumentException(nameof(dayKey));
            if (expiresAt <= issuedAt) throw new ArgumentOutOfRangeException(nameof(expiresAt));
            if (heroIds == null) throw new ArgumentNullException(nameof(heroIds));
            if (heroIds.Length < 1 || heroIds.Length > 3) throw new ArgumentOutOfRangeException(nameof(heroIds));
            if (activeHeroIndex < 0 || activeHeroIndex >= heroIds.Length)
                throw new ArgumentOutOfRangeException(nameof(activeHeroIndex));
            RulesSnapshot = rulesSnapshot ?? throw new ArgumentNullException(nameof(rulesSnapshot));
            PuzzleSnapshot = puzzleSnapshot ?? throw new ArgumentNullException(nameof(puzzleSnapshot));
            if (!string.Equals(contentId, puzzleSnapshot.Id, StringComparison.Ordinal))
                throw new ArgumentException("Ticket content and puzzle snapshot must match.", nameof(puzzleSnapshot));

            Id = id;
            ProfileId = profileId;
            Kind = kind;
            ContentId = contentId;
            ContentVersion = contentVersion;
            DayKey = dayKey;
            IssuedAt = issuedAt;
            ExpiresAt = expiresAt;
            HeroIds = (Guid[])heroIds.Clone();
            ActiveHeroIndex = activeHeroIndex;
            CompletedEventId = completedEventId;
        }

        internal Guid Id { get; }
        internal Guid ProfileId { get; }
        internal string Kind { get; }
        internal string ContentId { get; }
        internal string ContentVersion { get; }
        internal BalanceRulesSnapshot RulesSnapshot { get; }
        internal PuzzleSnapshot PuzzleSnapshot { get; }
        internal string DayKey { get; }
        internal DateTimeOffset IssuedAt { get; }
        internal DateTimeOffset ExpiresAt { get; }
        internal Guid[] HeroIds { get; }
        internal int ActiveHeroIndex { get; }
        internal Guid? CompletedEventId { get; }

        internal TicketRecord Complete(Guid eventId) => new TicketRecord(
            Id, ProfileId, Kind, ContentId, ContentVersion, RulesSnapshot, PuzzleSnapshot, DayKey,
            IssuedAt, ExpiresAt, HeroIds, ActiveHeroIndex, eventId);
    }

    internal sealed class ReceiptRecord
    {
        internal ReceiptRecord(Guid id, Guid profileId, Guid eventId, long xpDelta, long sparksDelta,
            HeroDeltaResponse[] heroDeltas, string[] reasons, string balanceVersion,
            string contentVersion, string dayKey, long stateRevision)
        {
            if (id == Guid.Empty) throw new ArgumentOutOfRangeException(nameof(id));
            if (profileId == Guid.Empty) throw new ArgumentOutOfRangeException(nameof(profileId));
            if (eventId == Guid.Empty) throw new ArgumentOutOfRangeException(nameof(eventId));
            if (xpDelta < 0) throw new ArgumentOutOfRangeException(nameof(xpDelta));
            if (sparksDelta < 0) throw new ArgumentOutOfRangeException(nameof(sparksDelta));
            if (heroDeltas == null) throw new ArgumentNullException(nameof(heroDeltas));
            if (reasons == null || reasons.Length == 0) throw new ArgumentOutOfRangeException(nameof(reasons));
            if (string.IsNullOrWhiteSpace(balanceVersion)) throw new ArgumentException(nameof(balanceVersion));
            if (string.IsNullOrWhiteSpace(contentVersion)) throw new ArgumentException(nameof(contentVersion));
            if (string.IsNullOrWhiteSpace(dayKey)) throw new ArgumentException(nameof(dayKey));
            if (stateRevision < 2) throw new ArgumentOutOfRangeException(nameof(stateRevision));

            Id = id;
            ProfileId = profileId;
            EventId = eventId;
            XpDelta = xpDelta;
            SparksDelta = sparksDelta;
            HeroDeltas = (HeroDeltaResponse[])heroDeltas.Clone();
            Reasons = (string[])reasons.Clone();
            BalanceVersion = balanceVersion;
            ContentVersion = contentVersion;
            DayKey = dayKey;
            StateRevision = stateRevision;
        }

        internal Guid Id { get; }
        internal Guid ProfileId { get; }
        internal Guid EventId { get; }
        internal long XpDelta { get; }
        internal long SparksDelta { get; }
        internal HeroDeltaResponse[] HeroDeltas { get; }
        internal string[] Reasons { get; }
        internal string BalanceVersion { get; }
        internal string ContentVersion { get; }
        internal string DayKey { get; }
        internal long StateRevision { get; }
    }

    internal sealed class ProfileStateSnapshot
    {
        internal ProfileStateSnapshot(ProfileRecord profile, BalanceRules rules, int outboxCount)
        {
            Profile = profile ?? throw new ArgumentNullException(nameof(profile));
            Rules = rules ?? throw new ArgumentNullException(nameof(rules));
            if (outboxCount < 0) throw new ArgumentOutOfRangeException(nameof(outboxCount));
            OutboxCount = outboxCount;
        }

        internal ProfileRecord Profile { get; }
        internal BalanceRules Rules { get; }
        internal int OutboxCount { get; }
    }

    internal sealed class CompletionMutation
    {
        internal CompletionMutation(ProfileRecord profile, TicketRecord ticket, ReceiptRecord receipt)
        {
            Profile = profile ?? throw new ArgumentNullException(nameof(profile));
            Ticket = ticket ?? throw new ArgumentNullException(nameof(ticket));
            Receipt = receipt ?? throw new ArgumentNullException(nameof(receipt));
        }

        internal ProfileRecord Profile { get; }
        internal TicketRecord Ticket { get; }
        internal ReceiptRecord Receipt { get; }
    }

    internal sealed class ProfileStateDocument
    {
        private readonly HeroStateDocument[] heroes;
        private readonly string[] solvedPuzzleIds;
        private readonly Dictionary<string, int> rewardedPuzzlesByDay;

        [JsonConstructor]
        public ProfileStateDocument(
            long walletSparks,
            HeroStateDocument[] heroes,
            int activeHeroIndex,
            string[] solvedPuzzleIds,
            Dictionary<string, int> rewardedPuzzlesByDay)
        {
            if (walletSparks < 0) throw new ArgumentOutOfRangeException(nameof(walletSparks));
            this.heroes = heroes == null
                ? throw new ArgumentNullException(nameof(heroes))
                : (HeroStateDocument[])heroes.Clone();
            if (activeHeroIndex < 0 || activeHeroIndex >= heroes.Length)
                throw new ArgumentOutOfRangeException(nameof(activeHeroIndex));
            this.solvedPuzzleIds = solvedPuzzleIds == null
                ? throw new ArgumentNullException(nameof(solvedPuzzleIds))
                : (string[])solvedPuzzleIds.Clone();
            this.rewardedPuzzlesByDay = rewardedPuzzlesByDay == null
                ? throw new ArgumentNullException(nameof(rewardedPuzzlesByDay))
                : new Dictionary<string, int>(rewardedPuzzlesByDay, StringComparer.Ordinal);
            WalletSparks = walletSparks;
            ActiveHeroIndex = activeHeroIndex;
        }

        [JsonPropertyName("wallet_sparks")] public long WalletSparks { get; }
        [JsonPropertyName("heroes")] public HeroStateDocument[] Heroes => (HeroStateDocument[])heroes.Clone();
        [JsonPropertyName("active_hero_index")] public int ActiveHeroIndex { get; }
        [JsonPropertyName("solved_puzzle_ids")] public string[] SolvedPuzzleIds => (string[])solvedPuzzleIds.Clone();
        [JsonPropertyName("rewarded_puzzles_by_day")]
        public Dictionary<string, int> RewardedPuzzlesByDay =>
            new Dictionary<string, int>(rewardedPuzzlesByDay, StringComparer.Ordinal);

        internal static ProfileStateDocument FromDomain(ProfileRecord profile)
        {
            if (profile == null) throw new ArgumentNullException(nameof(profile));
            var heroDocuments = new HeroStateDocument[profile.Heroes.Length];
            for (int index = 0; index < heroDocuments.Length; index++)
                heroDocuments[index] = new HeroStateDocument(profile.Heroes[index].Id, profile.Heroes[index].TotalXp);
            var solved = new string[profile.SolvedPuzzleIds.Count];
            profile.SolvedPuzzleIds.CopyTo(solved);
            Array.Sort(solved, StringComparer.Ordinal);
            var dayKeys = new string[profile.RewardedPuzzlesByDay.Count];
            profile.RewardedPuzzlesByDay.Keys.CopyTo(dayKeys, 0);
            Array.Sort(dayKeys, StringComparer.Ordinal);
            var rewarded = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (string dayKey in dayKeys) rewarded.Add(dayKey, profile.RewardedPuzzlesByDay[dayKey]);
            return new ProfileStateDocument(profile.WalletSparks, heroDocuments, profile.ActiveHeroIndex,
                solved, rewarded);
        }

        internal ProfileRecord ToDomain(Guid profileId, long revision)
        {
            var heroRecords = new HeroRecord[heroes.Length];
            for (int index = 0; index < heroRecords.Length; index++) heroRecords[index] = heroes[index].ToDomain();
            return new ProfileRecord(profileId, revision, WalletSparks, heroRecords, ActiveHeroIndex,
                new HashSet<string>(solvedPuzzleIds, StringComparer.Ordinal),
                new Dictionary<string, int>(rewardedPuzzlesByDay, StringComparer.Ordinal));
        }
    }

    internal sealed class HeroStateDocument
    {
        [JsonConstructor]
        public HeroStateDocument(Guid heroId, long totalXp)
        {
            HeroId = heroId;
            TotalXp = totalXp;
        }

        [JsonPropertyName("hero_id")] public Guid HeroId { get; }
        [JsonPropertyName("total_xp")] public long TotalXp { get; }
        internal HeroRecord ToDomain() => new HeroRecord(HeroId, TotalXp);
    }

    internal sealed class BalanceRulesSnapshot
    {
        [JsonConstructor]
        public BalanceRulesSnapshot(
            string version,
            HeroRulesSnapshot hero,
            StepRulesSnapshot steps,
            StoryRulesSnapshot stories,
            PuzzleRulesSnapshot puzzles,
            LegacyCompetitionRulesSnapshot active,
            LegacyCompetitionRulesSnapshot automatic,
            CareRulesSnapshot care)
        {
            Version = version ?? throw new ArgumentNullException(nameof(version));
            Hero = hero ?? throw new ArgumentNullException(nameof(hero));
            Steps = steps ?? throw new ArgumentNullException(nameof(steps));
            Stories = stories ?? throw new ArgumentNullException(nameof(stories));
            Puzzles = puzzles ?? throw new ArgumentNullException(nameof(puzzles));
            Active = active ?? throw new ArgumentNullException(nameof(active));
            Automatic = automatic ?? throw new ArgumentNullException(nameof(automatic));
            Care = care ?? throw new ArgumentNullException(nameof(care));
        }

        [JsonPropertyName("version")] public string Version { get; }
        [JsonPropertyName("hero")] public HeroRulesSnapshot Hero { get; }
        [JsonPropertyName("steps")] public StepRulesSnapshot Steps { get; }
        [JsonPropertyName("stories")] public StoryRulesSnapshot Stories { get; }
        [JsonPropertyName("puzzles")] public PuzzleRulesSnapshot Puzzles { get; }
        [JsonPropertyName("active")] public LegacyCompetitionRulesSnapshot Active { get; }
        [JsonPropertyName("automatic")] public LegacyCompetitionRulesSnapshot Automatic { get; }
        [JsonPropertyName("care")] public CareRulesSnapshot Care { get; }

        internal static BalanceRulesSnapshot FromDomain(BalanceRules rules)
        {
            if (rules == null) throw new ArgumentNullException(nameof(rules));
            var bands = new StepBandSnapshot[rules.Steps.Bands.Count];
            for (int index = 0; index < bands.Length; index++)
                bands[index] = new StepBandSnapshot(rules.Steps.Bands[index].Count, rules.Steps.Bands[index].QuarterWeight);
            var storyXp = new long[rules.Stories.Xp.Count];
            for (int index = 0; index < storyXp.Length; index++) storyXp[index] = rules.Stories.Xp[index];
            return new BalanceRulesSnapshot(
                rules.Version,
                new HeroRulesSnapshot(rules.Hero.MaxLevel, rules.Hero.XpCoefficient, rules.Hero.PrimarySharePercent),
                new StepRulesSnapshot(bands, rules.Steps.XpDivisor, rules.Steps.SparksDivisor),
                new StoryRulesSnapshot(storyXp, rules.Stories.Sparks, rules.Stories.DailyLimit, rules.Stories.CatalogFamilies),
                new PuzzleRulesSnapshot(rules.Puzzles.Xp, rules.Puzzles.Sparks, rules.Puzzles.DailyLimit, rules.Puzzles.CatalogUnique),
                LegacyCompetitionRulesSnapshot.FromDomain(rules.Active),
                LegacyCompetitionRulesSnapshot.FromDomain(rules.Automatic),
                new CareRulesSnapshot(rules.Care.Xp, rules.Care.Sparks, rules.Care.TrustDailyCap));
        }

        internal BalanceRules ToDomain()
        {
            var bands = new StepBand[Steps.Bands.Length];
            for (int index = 0; index < bands.Length; index++) bands[index] = Steps.Bands[index].ToDomain();
            return new BalanceRules(
                Version,
                Hero.ToDomain(),
                new StepRules(bands, Steps.XpDivisor, Steps.SparksDivisor),
                Stories.ToDomain(),
                Puzzles.ToDomain(),
                Active.ToDomain(),
                Automatic.ToDomain(),
                Care.ToDomain());
        }
    }

    internal sealed class HeroRulesSnapshot
    {
        [JsonConstructor]
        public HeroRulesSnapshot(int maxLevel, long xpCoefficient, int primarySharePercent)
        {
            MaxLevel = maxLevel;
            XpCoefficient = xpCoefficient;
            PrimarySharePercent = primarySharePercent;
        }

        [JsonPropertyName("max_level")] public int MaxLevel { get; }
        [JsonPropertyName("xp_coefficient")] public long XpCoefficient { get; }
        [JsonPropertyName("primary_share_percent")] public int PrimarySharePercent { get; }
        internal HeroRules ToDomain() => new HeroRules(MaxLevel, XpCoefficient, PrimarySharePercent);
    }

    internal sealed class StepBandSnapshot
    {
        [JsonConstructor]
        public StepBandSnapshot(long count, int quarterWeight)
        {
            Count = count;
            QuarterWeight = quarterWeight;
        }

        [JsonPropertyName("count")] public long Count { get; }
        [JsonPropertyName("quarter_weight")] public int QuarterWeight { get; }
        internal StepBand ToDomain() => new StepBand(Count, QuarterWeight);
    }

    internal sealed class StepRulesSnapshot
    {
        private readonly StepBandSnapshot[] bands;

        [JsonConstructor]
        public StepRulesSnapshot(StepBandSnapshot[] bands, long xpDivisor, long sparksDivisor)
        {
            this.bands = bands == null
                ? throw new ArgumentNullException(nameof(bands))
                : (StepBandSnapshot[])bands.Clone();
            XpDivisor = xpDivisor;
            SparksDivisor = sparksDivisor;
        }

        [JsonPropertyName("bands")] public StepBandSnapshot[] Bands => (StepBandSnapshot[])bands.Clone();
        [JsonPropertyName("xp_divisor")] public long XpDivisor { get; }
        [JsonPropertyName("sparks_divisor")] public long SparksDivisor { get; }
    }

    internal sealed class StoryRulesSnapshot
    {
        private readonly long[] xp;

        [JsonConstructor]
        public StoryRulesSnapshot(long[] xp, long sparks, int dailyLimit, int catalogFamilies)
        {
            this.xp = xp == null ? throw new ArgumentNullException(nameof(xp)) : (long[])xp.Clone();
            Sparks = sparks;
            DailyLimit = dailyLimit;
            CatalogFamilies = catalogFamilies;
        }

        [JsonPropertyName("xp")] public long[] Xp => (long[])xp.Clone();
        [JsonPropertyName("sparks")] public long Sparks { get; }
        [JsonPropertyName("daily_limit")] public int DailyLimit { get; }
        [JsonPropertyName("catalog_families")] public int CatalogFamilies { get; }
        internal StoryRules ToDomain() => new StoryRules(xp, Sparks, DailyLimit, CatalogFamilies);
    }

    internal sealed class PuzzleRulesSnapshot
    {
        [JsonConstructor]
        public PuzzleRulesSnapshot(long xp, long sparks, int dailyLimit, int catalogUnique)
        {
            Xp = xp;
            Sparks = sparks;
            DailyLimit = dailyLimit;
            CatalogUnique = catalogUnique;
        }

        [JsonPropertyName("xp")] public long Xp { get; }
        [JsonPropertyName("sparks")] public long Sparks { get; }
        [JsonPropertyName("daily_limit")] public int DailyLimit { get; }
        [JsonPropertyName("catalog_unique")] public int CatalogUnique { get; }
        internal PuzzleRules ToDomain() => new PuzzleRules(Xp, Sparks, DailyLimit, CatalogUnique);
    }

    internal sealed class LegacyCompetitionRulesSnapshot
    {
        [JsonConstructor]
        public LegacyCompetitionRulesSnapshot(long baseXp, long winBonus, long drawBonus, long sparks, int dailyLimit)
        {
            BaseXp = baseXp;
            WinBonus = winBonus;
            DrawBonus = drawBonus;
            Sparks = sparks;
            DailyLimit = dailyLimit;
        }

        [JsonPropertyName("base_xp")] public long BaseXp { get; }
        [JsonPropertyName("win_bonus")] public long WinBonus { get; }
        [JsonPropertyName("draw_bonus")] public long DrawBonus { get; }
        [JsonPropertyName("sparks")] public long Sparks { get; }
        [JsonPropertyName("daily_limit")] public int DailyLimit { get; }

        internal static LegacyCompetitionRulesSnapshot FromDomain(LegacyCompetitionRules rules) =>
            new LegacyCompetitionRulesSnapshot(rules.BaseXp, rules.WinBonus, rules.DrawBonus, rules.Sparks, rules.DailyLimit);

        internal LegacyCompetitionRules ToDomain() =>
            new LegacyCompetitionRules(BaseXp, WinBonus, DrawBonus, Sparks, DailyLimit);
    }

    internal sealed class CareRulesSnapshot
    {
        [JsonConstructor]
        public CareRulesSnapshot(long xp, long sparks, int trustDailyCap)
        {
            Xp = xp;
            Sparks = sparks;
            TrustDailyCap = trustDailyCap;
        }

        [JsonPropertyName("xp")] public long Xp { get; }
        [JsonPropertyName("sparks")] public long Sparks { get; }
        [JsonPropertyName("trust_daily_cap")] public int TrustDailyCap { get; }
        internal CareRules ToDomain() => new CareRules(Xp, Sparks, TrustDailyCap);
    }

    internal sealed class PuzzleSnapshot
    {
        private readonly int[] start;
        private readonly int[] goal;
        private readonly int[][] blocked;

        [JsonConstructor]
        public PuzzleSnapshot(string id, int size, int[] start, int[] goal, int[][] blocked)
        {
            Id = id ?? throw new ArgumentNullException(nameof(id));
            Size = size;
            this.start = start == null ? throw new ArgumentNullException(nameof(start)) : (int[])start.Clone();
            this.goal = goal == null ? throw new ArgumentNullException(nameof(goal)) : (int[])goal.Clone();
            this.blocked = CloneCells(blocked ?? throw new ArgumentNullException(nameof(blocked)));
        }

        [JsonPropertyName("id")] public string Id { get; }
        [JsonPropertyName("size")] public int Size { get; }
        [JsonPropertyName("start")] public int[] Start => (int[])start.Clone();
        [JsonPropertyName("goal")] public int[] Goal => (int[])goal.Clone();
        [JsonPropertyName("blocked")] public int[][] Blocked => CloneCells(blocked);

        internal static PuzzleSnapshot FromDomain(PuzzleDefinition puzzle)
        {
            if (puzzle == null) throw new ArgumentNullException(nameof(puzzle));
            return new PuzzleSnapshot(puzzle.Id, puzzle.Size, puzzle.Start, puzzle.Goal, puzzle.BlockedCells);
        }

        internal PuzzleDefinition ToDomain() => new PuzzleDefinition(Id, Size, start, goal, blocked);

        private static int[][] CloneCells(int[][] value)
        {
            var result = new int[value.Length][];
            for (int index = 0; index < value.Length; index++)
                result[index] = value[index] == null
                    ? throw new ArgumentException("Blocked cells cannot contain null.", nameof(value))
                    : (int[])value[index].Clone();
            return result;
        }
    }
}
