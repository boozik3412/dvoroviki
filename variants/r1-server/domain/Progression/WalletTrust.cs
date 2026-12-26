using System;

namespace Dvoroviki.Progression
{
    public static class WalletMath
    {
        public static long Apply(long currentSparks, long delta)
        {
            if (currentSparks < 0) throw new ArgumentOutOfRangeException(nameof(currentSparks));
            long result = checked(currentSparks + delta);
            if (result < 0) throw new InvalidOperationException("Wallet cannot become negative.");
            return result;
        }
    }

    public static class TrustProgression
    {
        public static TrustDelta DailyDelta(int awardedToday, int requested, BalanceRules rules)
        {
            if (awardedToday < 0) throw new ArgumentOutOfRangeException(nameof(awardedToday));
            if (requested < 0) throw new ArgumentOutOfRangeException(nameof(requested));
            if (rules == null) throw new ArgumentNullException(nameof(rules));
            int available = Math.Max(0, rules.Care.TrustDailyCap - awardedToday);
            return new TrustDelta(rules.Version, Math.Min(requested, available));
        }
    }
}
