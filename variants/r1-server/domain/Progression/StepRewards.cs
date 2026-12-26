using System;

namespace Dvoroviki.Progression
{
    public static class StepRewards
    {
        public static long WeightedQuarters(long acceptedSteps, BalanceRules rules)
        {
            if (acceptedSteps < 0) throw new ArgumentOutOfRangeException(nameof(acceptedSteps));
            if (rules == null) throw new ArgumentNullException(nameof(rules));
            long remaining = acceptedSteps;
            long quarters = 0;
            foreach (StepBand band in rules.Steps.Bands)
            {
                long used = Math.Min(remaining, band.Count);
                quarters = checked(quarters + checked(used * band.QuarterWeight));
                remaining -= used;
                if (remaining == 0) break;
            }
            return quarters;
        }

        public static RewardDelta Total(long acceptedSteps, BalanceRules rules)
        {
            long quarters = WeightedQuarters(acceptedSteps, rules);
            return new RewardDelta(
                rules.Version,
                quarters / checked(4 * rules.Steps.XpDivisor),
                quarters / checked(4 * rules.Steps.SparksDivisor),
                quarters / 4);
        }

        public static RewardDelta Delta(long acceptedBefore, long acceptedAddition, BalanceRules rules)
        {
            if (acceptedBefore < 0) throw new ArgumentOutOfRangeException(nameof(acceptedBefore));
            if (acceptedAddition < 0) throw new ArgumentOutOfRangeException(nameof(acceptedAddition));
            long acceptedAfter = checked(acceptedBefore + acceptedAddition);
            RewardDelta before = Total(acceptedBefore, rules);
            RewardDelta after = Total(acceptedAfter, rules);
            return new RewardDelta(
                rules.Version,
                after.Xp - before.Xp,
                after.Sparks - before.Sparks,
                after.ExpeditionProgress - before.ExpeditionProgress);
        }
    }
}
