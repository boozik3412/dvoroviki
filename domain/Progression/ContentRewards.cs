using System;

namespace Dvoroviki.Progression
{
    public static class StoryRewards
    {
        public static RewardDecision Evaluate(
            int familyCompletionsBefore,
            int rewardedStoriesToday,
            bool familyRewardedToday,
            BalanceRules rules)
        {
            if (familyCompletionsBefore < 0) throw new ArgumentOutOfRangeException(nameof(familyCompletionsBefore));
            if (rewardedStoriesToday < 0) throw new ArgumentOutOfRangeException(nameof(rewardedStoriesToday));
            if (rules == null) throw new ArgumentNullException(nameof(rules));
            if (familyRewardedToday) return Blocked(RewardBlockReason.AlreadyRewarded, rules);
            if (rewardedStoriesToday >= rules.Stories.DailyLimit)
                return Blocked(RewardBlockReason.DailyLimitReached, rules);
            int rewardIndex = Math.Min(familyCompletionsBefore, rules.Stories.Xp.Count - 1);
            return Granted(rules.Stories.Xp[rewardIndex], rules.Stories.Sparks, rules);
        }

        private static RewardDecision Granted(long xp, long sparks, BalanceRules rules)
        {
            return new RewardDecision(new RewardDelta(rules.Version, xp, sparks, 0), RewardBlockReason.None);
        }

        private static RewardDecision Blocked(RewardBlockReason reason, BalanceRules rules)
        {
            return new RewardDecision(new RewardDelta(rules.Version, 0, 0, 0), reason);
        }
    }

    public static class PuzzleRewards
    {
        public static RewardDecision Evaluate(
            bool firstSolve,
            int uniquePuzzlesSolvedLifetime,
            int rewardedPuzzlesToday,
            BalanceRules rules)
        {
            if (uniquePuzzlesSolvedLifetime < 0) throw new ArgumentOutOfRangeException(nameof(uniquePuzzlesSolvedLifetime));
            if (rewardedPuzzlesToday < 0) throw new ArgumentOutOfRangeException(nameof(rewardedPuzzlesToday));
            if (rules == null) throw new ArgumentNullException(nameof(rules));
            if (!firstSolve) return Blocked(RewardBlockReason.AlreadyRewarded, rules);
            if (uniquePuzzlesSolvedLifetime >= rules.Puzzles.CatalogUnique)
                return Blocked(RewardBlockReason.CatalogExhausted, rules);
            if (rewardedPuzzlesToday >= rules.Puzzles.DailyLimit)
                return Blocked(RewardBlockReason.DailyLimitReached, rules);
            return new RewardDecision(
                new RewardDelta(rules.Version, rules.Puzzles.Xp, rules.Puzzles.Sparks, 0),
                RewardBlockReason.None);
        }

        private static RewardDecision Blocked(RewardBlockReason reason, BalanceRules rules)
        {
            return new RewardDecision(new RewardDelta(rules.Version, 0, 0, 0), reason);
        }
    }

    public static class LegacyCompetitionRewards
    {
        public static RewardDecision Evaluate(
            LegacyCompetitionKind kind,
            LegacyOutcome outcome,
            int rewardedEventsToday,
            BalanceRules rules)
        {
            if (rewardedEventsToday < 0) throw new ArgumentOutOfRangeException(nameof(rewardedEventsToday));
            if (rules == null) throw new ArgumentNullException(nameof(rules));
            LegacyCompetitionRules selected = kind switch
            {
                LegacyCompetitionKind.Active => rules.Active,
                LegacyCompetitionKind.Automatic => rules.Automatic,
                _ => throw new ArgumentOutOfRangeException(nameof(kind))
            };
            if (rewardedEventsToday >= selected.DailyLimit)
                return new RewardDecision(
                    new RewardDelta(rules.Version, 0, 0, 0),
                    RewardBlockReason.DailyLimitReached);
            long bonus = outcome switch
            {
                LegacyOutcome.Loss => 0,
                LegacyOutcome.Draw => selected.DrawBonus,
                LegacyOutcome.Win => selected.WinBonus,
                _ => throw new ArgumentOutOfRangeException(nameof(outcome))
            };
            return new RewardDecision(
                new RewardDelta(rules.Version, checked(selected.BaseXp + bonus), selected.Sparks, 0),
                RewardBlockReason.None);
        }
    }

    public static class CareRewards
    {
        public static RewardDelta Progression(BalanceRules rules)
        {
            if (rules == null) throw new ArgumentNullException(nameof(rules));
            return new RewardDelta(rules.Version, rules.Care.Xp, rules.Care.Sparks, 0);
        }
    }
}
