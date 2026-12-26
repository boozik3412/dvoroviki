using System;
using System.Collections.Generic;

namespace Dvoroviki.Progression
{
    public enum RewardBlockReason
    {
        None,
        AlreadyRewarded,
        DailyLimitReached,
        CatalogExhausted
    }

    public enum LegacyCompetitionKind { Active, Automatic }
    public enum LegacyOutcome { Loss, Draw, Win }

    public readonly struct RewardDelta
    {
        internal RewardDelta(string balanceVersion, long xp, long sparks, long expeditionProgress)
        {
            BalanceVersion = balanceVersion;
            Xp = xp;
            Sparks = sparks;
            ExpeditionProgress = expeditionProgress;
        }

        public string BalanceVersion { get; }
        public long Xp { get; }
        public long Sparks { get; }
        public long ExpeditionProgress { get; }
        public bool IsZero => Xp == 0 && Sparks == 0 && ExpeditionProgress == 0;
    }

    public readonly struct RewardDecision
    {
        internal RewardDecision(RewardDelta reward, RewardBlockReason blockReason)
        {
            Reward = reward;
            BlockReason = blockReason;
        }

        public bool Granted => BlockReason == RewardBlockReason.None;
        public RewardDelta Reward { get; }
        public RewardBlockReason BlockReason { get; }
    }

    public readonly struct HeroProgressState
    {
        internal HeroProgressState(string balanceVersion, long totalXp, int level)
        {
            BalanceVersion = balanceVersion;
            TotalXp = totalXp;
            Level = level;
        }

        public string BalanceVersion { get; }
        public long TotalXp { get; }
        public int Level { get; }
    }

    public readonly struct TrustDelta
    {
        internal TrustDelta(string balanceVersion, int amount)
        {
            BalanceVersion = balanceVersion;
            Amount = amount;
        }

        public string BalanceVersion { get; }
        public int Amount { get; }
    }

    public sealed class SquadDistribution
    {
        internal SquadDistribution(string balanceVersion, long[] shares)
        {
            BalanceVersion = balanceVersion;
            Shares = Array.AsReadOnly((long[])shares.Clone());
        }

        public string BalanceVersion { get; }
        public IReadOnlyList<long> Shares { get; }
    }
}
