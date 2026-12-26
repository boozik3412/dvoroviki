using System;
using Dvoroviki.Progression;

namespace Dvoroviki.Progression.Checks
{
    internal static partial class Program
    {
        private static void RunContentChecks(BalanceRules rules)
        {
            Run("Story novelty decays 80 then 50 then 30", () => StoryNovelty(rules));
            Run("Story repeat and daily quota return zero", () => StoryLimits(rules));
            Run("Puzzle first solve, repeat, daily quota and exhaustion are explicit", () => PuzzleControls(rules));
            Run("Care creates no XP or Sparks while trust stays separate", () => CareAndTrust(rules));
            Run("Wallet arithmetic is pure and rejects debt or overflow", () => WalletControls());
        }

        private static void StoryNovelty(BalanceRules rules)
        {
            long[] expected = { 80, 50, 30, 30 };
            for (int occurrence = 0; occurrence < expected.Length; occurrence++)
            {
                RewardDecision decision = StoryRewards.Evaluate(occurrence, 0, false, rules);
                Check(decision.Granted, "story not granted");
                Equal(RewardBlockReason.None, decision.BlockReason, "story reason");
                Reward(expected[occurrence], 5, 0, decision.Reward, "story " + occurrence);
            }
        }

        private static void StoryLimits(BalanceRules rules)
        {
            RewardDecision repeat = StoryRewards.Evaluate(0, 0, true, rules);
            Check(!repeat.Granted, "same family rewarded twice");
            Equal(RewardBlockReason.AlreadyRewarded, repeat.BlockReason, "family repeat");
            Reward(0, 0, 0, repeat.Reward, "family repeat reward");

            RewardDecision quota = StoryRewards.Evaluate(0, 2, false, rules);
            Check(!quota.Granted, "story quota exceeded");
            Equal(RewardBlockReason.DailyLimitReached, quota.BlockReason, "story quota");
            Throws<ArgumentOutOfRangeException>(() => StoryRewards.Evaluate(-1, 0, false, rules));
            Throws<ArgumentOutOfRangeException>(() => StoryRewards.Evaluate(0, -1, false, rules));
        }

        private static void PuzzleControls(BalanceRules rules)
        {
            RewardDecision first = PuzzleRewards.Evaluate(true, 0, 0, rules);
            Check(first.Granted, "new puzzle not granted");
            Reward(40, 3, 0, first.Reward, "new puzzle");
            RewardDecision repeat = PuzzleRewards.Evaluate(false, 0, 0, rules);
            RewardDecision quota = PuzzleRewards.Evaluate(true, 0, 3, rules);
            RewardDecision exhausted = PuzzleRewards.Evaluate(true, 36, 0, rules);
            Equal(RewardBlockReason.AlreadyRewarded, repeat.BlockReason, "repeat puzzle");
            Equal(RewardBlockReason.DailyLimitReached, quota.BlockReason, "puzzle quota");
            Equal(RewardBlockReason.CatalogExhausted, exhausted.BlockReason, "puzzle catalog");
            Reward(0, 0, 0, repeat.Reward, "repeat puzzle reward");
            Reward(0, 0, 0, quota.Reward, "puzzle quota reward");
            Reward(0, 0, 0, exhausted.Reward, "puzzle exhausted reward");
            Throws<ArgumentOutOfRangeException>(() => PuzzleRewards.Evaluate(true, -1, 0, rules));
            Throws<ArgumentOutOfRangeException>(() => PuzzleRewards.Evaluate(true, 0, -1, rules));
        }

        private static void CareAndTrust(BalanceRules rules)
        {
            Reward(0, 0, 0, CareRewards.Progression(rules), "care");
            TrustDelta first = TrustProgression.DailyDelta(0, 2, rules);
            Equal(2, first.Amount, "first trust");
            Equal(rules.Version, first.BalanceVersion, "trust version");
            Equal(1, TrustProgression.DailyDelta(9, 2, rules).Amount, "capped trust");
            Equal(0, TrustProgression.DailyDelta(10, 2, rules).Amount, "full trust cap");
            Throws<ArgumentOutOfRangeException>(() => TrustProgression.DailyDelta(-1, 1, rules));
            Throws<ArgumentOutOfRangeException>(() => TrustProgression.DailyDelta(0, -1, rules));
        }

        private static void WalletControls()
        {
            Equal(15L, WalletMath.Apply(10, 5), "earn");
            Equal(6L, WalletMath.Apply(10, -4), "spend");
            Equal(10L, WalletMath.Apply(10, 0), "zero delta");
            Throws<ArgumentOutOfRangeException>(() => WalletMath.Apply(-1, 0));
            Throws<InvalidOperationException>(() => WalletMath.Apply(3, -4));
            Throws<OverflowException>(() => WalletMath.Apply(long.MaxValue, 1));
        }
    }
}
