using System;

namespace Dvoroviki.Progression
{
    public static class SquadXp
    {
        public static SquadDistribution Distribute(long xp, int squadSize, int activeIndex, BalanceRules rules)
        {
            if (xp < 0) throw new ArgumentOutOfRangeException(nameof(xp));
            if (squadSize < 1 || squadSize > 3) throw new ArgumentOutOfRangeException(nameof(squadSize));
            if (activeIndex < 0 || activeIndex >= squadSize) throw new ArgumentOutOfRangeException(nameof(activeIndex));
            if (rules == null) throw new ArgumentNullException(nameof(rules));
            var shares = new long[squadSize];
            if (squadSize == 1)
            {
                shares[0] = xp;
                return new SquadDistribution(rules.Version, shares);
            }

            int percent = rules.Hero.PrimarySharePercent;
            long activeBase = checked(checked((xp / 100) * percent) + checked((xp % 100) * percent) / 100);
            long eachOther = (xp - activeBase) / (squadSize - 1);
            for (int index = 0; index < squadSize; index++)
                if (index != activeIndex) shares[index] = eachOther;
            shares[activeIndex] = xp - eachOther * (squadSize - 1);
            return new SquadDistribution(rules.Version, shares);
        }
    }
}
