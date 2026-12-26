using System;
using Dvoroviki.Progression;

namespace Dvoroviki.Progression.Checks
{
    internal static partial class Program
    {
        private static void RunHeroChecks(BalanceRules rules)
        {
            Run("XP level boundaries match Python oracle", () => LevelEdges(rules));
            Run("Zero XP gain preserves permanent progress", () => ZeroGain(rules));
            Run("Squad distribution preserves integer XP and active remainder", () => SquadControls(rules));
            Run("Hero and squad inputs reject invalid values and overflow", () => HeroErrors(rules));
        }

        private static void LevelEdges(BalanceRules rules)
        {
            var cases = new (long xp, int level)[]
            {
                (0, 1), (99, 1), (100, 2), (4899, 7), (4900, 8),
                (12099, 11), (12100, 12), (36099, 19), (36100, 20), (1000000, 30)
            };
            foreach ((long xp, int level) item in cases)
                Equal(item.level, HeroProgression.LevelFor(item.xp, rules), "XP " + item.xp);
            Equal(0L, HeroProgression.ThresholdForLevel(1, rules), "level 1 threshold");
            Equal(4900L, HeroProgression.ThresholdForLevel(8, rules), "level 8 threshold");
            Equal(12100L, HeroProgression.ThresholdForLevel(12, rules), "level 12 threshold");
            Equal(36100L, HeroProgression.ThresholdForLevel(20, rules), "level 20 threshold");
        }

        private static void ZeroGain(BalanceRules rules)
        {
            HeroProgressState state = HeroProgression.ApplyXp(4900, 0, rules);
            Equal(4900L, state.TotalXp, "total XP");
            Equal(8, state.Level, "level");
            Equal(rules.Version, state.BalanceVersion, "version");
        }

        private static void SquadControls(BalanceRules rules)
        {
            EqualShares(new long[] { 101 }, SquadXp.Distribute(101, 1, 0, rules), "solo");
            EqualShares(new long[] { 80, 21 }, SquadXp.Distribute(101, 2, 0, rules), "two");
            EqualShares(new long[] { 81, 10, 10 }, SquadXp.Distribute(101, 3, 0, rules), "three");
            EqualShares(new long[] { 10, 10, 81 }, SquadXp.Distribute(101, 3, 2, rules), "active third");
            for (long xp = 0; xp < 100; xp++)
                for (int size = 1; size <= 3; size++)
                {
                    SquadDistribution distribution = SquadXp.Distribute(xp, size, size - 1, rules);
                    long sum = 0;
                    foreach (long share in distribution.Shares)
                    {
                        Check(share >= 0, "negative share");
                        sum += share;
                    }
                    Equal(xp, sum, "squad sum");
                }
        }

        private static void HeroErrors(BalanceRules rules)
        {
            Throws<ArgumentOutOfRangeException>(() => HeroProgression.LevelFor(-1, rules));
            Throws<ArgumentOutOfRangeException>(() => HeroProgression.ThresholdForLevel(0, rules));
            Throws<ArgumentOutOfRangeException>(() => HeroProgression.ThresholdForLevel(31, rules));
            Throws<ArgumentOutOfRangeException>(() => HeroProgression.ApplyXp(0, -1, rules));
            Throws<OverflowException>(() => HeroProgression.ApplyXp(long.MaxValue, 1, rules));
            Throws<ArgumentOutOfRangeException>(() => SquadXp.Distribute(-1, 1, 0, rules));
            Throws<ArgumentOutOfRangeException>(() => SquadXp.Distribute(1, 0, 0, rules));
            Throws<ArgumentOutOfRangeException>(() => SquadXp.Distribute(1, 4, 0, rules));
            Throws<ArgumentOutOfRangeException>(() => SquadXp.Distribute(1, 2, 2, rules));
        }
    }
}
