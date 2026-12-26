using System;
using Dvoroviki.Progression;

namespace Dvoroviki.Progression.Checks
{
    internal static partial class Program
    {
        private static void RunLegacyModelChecks(BalanceRules rules)
        {
            Run("Legacy loss, draw and win rewards match balance parameters", () => LegacyOutcomes(rules));
            Run("Legacy competition quotas return zero", () => LegacyQuotas(rules));
            Run("Known previous-model daily maximum remains 1115 XP and 95 Sparks", () => DailyMaximum(rules));
        }

        private static void LegacyOutcomes(BalanceRules rules)
        {
            Reward(30, 4, 0, LegacyCompetitionRewards.Evaluate(
                LegacyCompetitionKind.Active, LegacyOutcome.Loss, 0, rules).Reward, "active loss");
            Reward(40, 4, 0, LegacyCompetitionRewards.Evaluate(
                LegacyCompetitionKind.Active, LegacyOutcome.Draw, 0, rules).Reward, "active draw");
            Reward(50, 4, 0, LegacyCompetitionRewards.Evaluate(
                LegacyCompetitionKind.Active, LegacyOutcome.Win, 0, rules).Reward, "active win");
            Reward(20, 2, 0, LegacyCompetitionRewards.Evaluate(
                LegacyCompetitionKind.Automatic, LegacyOutcome.Loss, 0, rules).Reward, "automatic loss");
            Reward(25, 2, 0, LegacyCompetitionRewards.Evaluate(
                LegacyCompetitionKind.Automatic, LegacyOutcome.Draw, 0, rules).Reward, "automatic draw");
            Reward(30, 2, 0, LegacyCompetitionRewards.Evaluate(
                LegacyCompetitionKind.Automatic, LegacyOutcome.Win, 0, rules).Reward, "automatic win");
        }

        private static void LegacyQuotas(BalanceRules rules)
        {
            RewardDecision active = LegacyCompetitionRewards.Evaluate(
                LegacyCompetitionKind.Active, LegacyOutcome.Win, 5, rules);
            RewardDecision automatic = LegacyCompetitionRewards.Evaluate(
                LegacyCompetitionKind.Automatic, LegacyOutcome.Win, 2, rules);
            Equal(RewardBlockReason.DailyLimitReached, active.BlockReason, "active quota");
            Equal(RewardBlockReason.DailyLimitReached, automatic.BlockReason, "automatic quota");
            Reward(0, 0, 0, active.Reward, "active quota reward");
            Reward(0, 0, 0, automatic.Reward, "automatic quota reward");
        }

        private static void DailyMaximum(BalanceRules rules)
        {
            RewardDelta walk = StepRewards.Total(9000, rules);
            long xp = walk.Xp;
            long sparks = walk.Sparks;
            for (int index = 0; index < 2; index++)
            {
                RewardDelta story = StoryRewards.Evaluate(0, index, false, rules).Reward;
                xp += story.Xp;
                sparks += story.Sparks;
            }
            for (int index = 0; index < 3; index++)
            {
                RewardDelta puzzle = PuzzleRewards.Evaluate(true, index, index, rules).Reward;
                xp += puzzle.Xp;
                sparks += puzzle.Sparks;
            }
            for (int index = 0; index < 5; index++)
            {
                RewardDelta active = LegacyCompetitionRewards.Evaluate(
                    LegacyCompetitionKind.Active, LegacyOutcome.Win, index, rules).Reward;
                xp += active.Xp;
                sparks += active.Sparks;
            }
            for (int index = 0; index < 2; index++)
            {
                RewardDelta automatic = LegacyCompetitionRewards.Evaluate(
                    LegacyCompetitionKind.Automatic, LegacyOutcome.Win, index, rules).Reward;
                xp += automatic.Xp;
                sparks += automatic.Sparks;
            }
            Equal(1115L, xp, "legacy daily XP");
            Equal(95L, sparks, "legacy daily Sparks");
        }
    }
}
