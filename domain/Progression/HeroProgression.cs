using System;

namespace Dvoroviki.Progression
{
    public static class HeroProgression
    {
        public static long ThresholdForLevel(int level, BalanceRules rules)
        {
            if (rules == null) throw new ArgumentNullException(nameof(rules));
            if (level < 1 || level > rules.Hero.MaxLevel) throw new ArgumentOutOfRangeException(nameof(level));
            long offset = level - 1L;
            return checked(checked(offset * offset) * rules.Hero.XpCoefficient);
        }

        public static int LevelFor(long totalXp, BalanceRules rules)
        {
            if (totalXp < 0) throw new ArgumentOutOfRangeException(nameof(totalXp));
            if (rules == null) throw new ArgumentNullException(nameof(rules));
            for (int level = 2; level <= rules.Hero.MaxLevel; level++)
                if (totalXp < ThresholdForLevel(level, rules)) return level - 1;
            return rules.Hero.MaxLevel;
        }

        public static HeroProgressState ApplyXp(long currentXp, long earnedXp, BalanceRules rules)
        {
            if (currentXp < 0) throw new ArgumentOutOfRangeException(nameof(currentXp));
            if (earnedXp < 0) throw new ArgumentOutOfRangeException(nameof(earnedXp));
            if (rules == null) throw new ArgumentNullException(nameof(rules));
            long total = checked(currentXp + earnedXp);
            return new HeroProgressState(rules.Version, total, LevelFor(total, rules));
        }
    }
}
