using System;
using Dvoroviki.Progression;

namespace Dvoroviki.Progression.Checks
{
    internal static partial class Program
    {
        private static void RunSafetyChecks(BalanceRules rules)
        {
            Run("Library has no Unity or network assembly dependency", LibraryDependencies);
            Run("Balance contracts reject invalid parameters", InvalidBalanceContracts);
            Run("Step rules reject default bands", DefaultStepBands);
            Run("Story novelty rejects an increasing first transition", IncreasingFirstStoryTransition);
            Run("Story novelty rejects an increasing second transition", IncreasingSecondStoryTransition);
            Run("Story novelty allows equal adjacent rewards", EqualStoryTransitions);
            Run("Hero primary share accepts only 1 through 100", () => HeroShareBoundaries(rules));
            Run("Every calculated result carries the balance version", () => VersionedResults(rules));
        }

        private static void LibraryDependencies()
        {
            foreach (System.Reflection.AssemblyName reference in typeof(BalanceRules).Assembly.GetReferencedAssemblies())
            {
                string name = reference.Name ?? string.Empty;
                Check(!name.StartsWith("Unity", StringComparison.Ordinal), "Unity dependency: " + name);
                Check(!name.StartsWith("System.Net", StringComparison.Ordinal), "network dependency: " + name);
            }
        }

        private static void InvalidBalanceContracts()
        {
            Throws<ArgumentException>(() => new BalanceRules(
                string.Empty,
                new HeroRules(30, 100, 80),
                new StepRules(new[] { new StepBand(1, 1) }, 10, 100),
                new StoryRules(new long[] { 80, 50, 30 }, 5, 2, 12),
                new PuzzleRules(40, 3, 3, 36),
                new LegacyCompetitionRules(30, 20, 10, 4, 5),
                new LegacyCompetitionRules(20, 10, 5, 2, 2),
                new CareRules(0, 0, 10)));
            Throws<ArgumentOutOfRangeException>(() => new HeroRules(30, 100, 101));
            Throws<ArgumentOutOfRangeException>(() => new StepRules(
                new[] { new StepBand(1, 1) }, 0, 100));
            Throws<ArgumentException>(() => new StoryRules(new long[] { 80, 50 }, 5, 2, 12));
            Throws<ArgumentOutOfRangeException>(() => new PuzzleRules(40, 3, 3, 0));
            Throws<ArgumentOutOfRangeException>(() => new CareRules(1, 0, 10));
            Throws<ArgumentOutOfRangeException>(() => new CareRules(0, 1, 10));
            Throws<ArgumentOutOfRangeException>(() => new CareRules(0, 0, 0));
        }

        private static void DefaultStepBands()
        {
            Throws<ArgumentException>(() => new StepRules(
                new[] { default(StepBand) }, 10, 100));
            Throws<ArgumentException>(() => new StepRules(
                new[] { new StepBand(3000, 4), default(StepBand), new StepBand(3000, 1) },
                10,
                100));
        }

        private static void IncreasingFirstStoryTransition()
        {
            Throws<ArgumentException>(() => new StoryRules(
                new long[] { 30, 50, 30 }, 5, 2, 12));
        }

        private static void IncreasingSecondStoryTransition()
        {
            Throws<ArgumentException>(() => new StoryRules(
                new long[] { 80, 30, 50 }, 5, 2, 12));
        }

        private static void EqualStoryTransitions()
        {
            StoryRules firstEqual = new StoryRules(new long[] { 80, 80, 30 }, 5, 2, 12);
            StoryRules secondEqual = new StoryRules(new long[] { 80, 50, 50 }, 5, 2, 12);
            Equal(80L, firstEqual.Xp[1], "equal first transition");
            Equal(50L, secondEqual.Xp[2], "equal second transition");
        }

        private static void HeroShareBoundaries(BalanceRules rules)
        {
            Throws<ArgumentOutOfRangeException>(() => new HeroRules(30, 100, -1));
            Throws<ArgumentOutOfRangeException>(() => new HeroRules(30, 100, 0));
            Throws<ArgumentOutOfRangeException>(() => new HeroRules(30, 100, 101));

            BalanceRules onePercent = WithHero(rules, new HeroRules(30, 100, 1));
            BalanceRules oneHundredPercent = WithHero(rules, new HeroRules(30, 100, 100));
            EqualShares(new long[] { 1, 99 }, SquadXp.Distribute(100, 2, 0, onePercent), "one percent");
            EqualShares(new long[] { 100, 0 }, SquadXp.Distribute(100, 2, 0, oneHundredPercent), "one hundred percent");
        }

        private static BalanceRules WithHero(BalanceRules rules, HeroRules hero)
        {
            return new BalanceRules(
                rules.Version,
                hero,
                rules.Steps,
                rules.Stories,
                rules.Puzzles,
                rules.Active,
                rules.Automatic,
                rules.Care);
        }

        private static void VersionedResults(BalanceRules rules)
        {
            Equal(rules.Version, StepRewards.Total(1, rules).BalanceVersion, "walk version");
            Equal(rules.Version, StoryRewards.Evaluate(0, 0, false, rules).Reward.BalanceVersion, "story version");
            Equal(rules.Version, PuzzleRewards.Evaluate(true, 0, 0, rules).Reward.BalanceVersion, "puzzle version");
            Equal(rules.Version, LegacyCompetitionRewards.Evaluate(
                LegacyCompetitionKind.Active, LegacyOutcome.Loss, 0, rules).Reward.BalanceVersion,
                "legacy competition version");
            Equal(rules.Version, SquadXp.Distribute(1, 1, 0, rules).BalanceVersion, "squad version");
        }
    }
}
