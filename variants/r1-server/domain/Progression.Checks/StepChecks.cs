using System;
using Dvoroviki.Progression;

namespace Dvoroviki.Progression.Checks
{
    internal static partial class Program
    {
        private static void RunStepChecks(BalanceRules rules)
        {
            Run("Walk boundaries match Python oracle", () => WalkBoundaries(rules));
            Run("Two 500-step deltas equal direct 1000-step reward", () => TwoByFiveHundred(rules));
            Run("Fragmenting a walk never changes the sum", () => Fragmentation(rules));
            Run("Steps above the cap yield zero delta", () => Reward(0, 0, 0, StepRewards.Delta(9000, 1000, rules), "cap delta"));
            Run("Step inputs reject negatives and overflow", () => StepErrors(rules));
        }

        private static void WalkBoundaries(BalanceRules rules)
        {
            var cases = new (long steps, long xp, long sparks, long progress)[]
            {
                (0, 0, 0, 0), (500, 50, 5, 500), (1000, 100, 10, 1000),
                (2999, 299, 29, 2999), (3000, 300, 30, 3000), (3001, 300, 30, 3000),
                (5999, 449, 44, 4499), (6000, 450, 45, 4500), (6001, 450, 45, 4500),
                (8999, 524, 52, 5249), (9000, 525, 52, 5250),
                (9001, 525, 52, 5250), (12000, 525, 52, 5250)
            };
            foreach ((long steps, long xp, long sparks, long progress) item in cases)
                Reward(item.xp, item.sparks, item.progress, StepRewards.Total(item.steps, rules), "steps " + item.steps);
        }

        private static void TwoByFiveHundred(BalanceRules rules)
        {
            RewardDelta first = StepRewards.Delta(0, 500, rules);
            RewardDelta second = StepRewards.Delta(500, 500, rules);
            RewardDelta direct = StepRewards.Total(1000, rules);
            Reward(50, 5, 500, first, "first");
            Reward(50, 5, 500, second, "second");
            Reward(first.Xp + second.Xp, first.Sparks + second.Sparks,
                first.ExpeditionProgress + second.ExpeditionProgress, direct, "combined");
        }

        private static void Fragmentation(BalanceRules rules)
        {
            long before = 0;
            long xp = 0;
            long sparks = 0;
            long progress = 0;
            foreach (long addition in new long[] { 3, 7, 499, 1, 2500, 1, 2999, 3000, 12000 })
            {
                RewardDelta delta = StepRewards.Delta(before, addition, rules);
                xp += delta.Xp;
                sparks += delta.Sparks;
                progress += delta.ExpeditionProgress;
                before += addition;
            }

            Reward(xp, sparks, progress, StepRewards.Total(before, rules), "fragments");
        }

        private static void StepErrors(BalanceRules rules)
        {
            Throws<ArgumentOutOfRangeException>(() => StepRewards.Total(-1, rules));
            Throws<ArgumentOutOfRangeException>(() => StepRewards.Delta(-1, 0, rules));
            Throws<ArgumentOutOfRangeException>(() => StepRewards.Delta(0, -1, rules));
            Throws<OverflowException>(() => StepRewards.Delta(long.MaxValue, 1, rules));
        }
    }
}
