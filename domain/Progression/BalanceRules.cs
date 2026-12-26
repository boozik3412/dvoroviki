using System;
using System.Collections.Generic;

namespace Dvoroviki.Progression
{
    public readonly struct StepBand
    {
        public StepBand(long count, int quarterWeight)
        {
            if (count <= 0) throw new ArgumentOutOfRangeException(nameof(count));
            if (quarterWeight <= 0) throw new ArgumentOutOfRangeException(nameof(quarterWeight));
            Count = count;
            QuarterWeight = quarterWeight;
        }

        public long Count { get; }
        public int QuarterWeight { get; }
    }

    public sealed class HeroRules
    {
        public HeroRules(int maxLevel, long xpCoefficient, int primarySharePercent)
        {
            if (maxLevel < 1) throw new ArgumentOutOfRangeException(nameof(maxLevel));
            if (xpCoefficient <= 0) throw new ArgumentOutOfRangeException(nameof(xpCoefficient));
            if (primarySharePercent < 1 || primarySharePercent > 100)
                throw new ArgumentOutOfRangeException(nameof(primarySharePercent));
            try
            {
                long edge = maxLevel - 1L;
                _ = checked(checked(edge * edge) * xpCoefficient);
            }
            catch (OverflowException error)
            {
                throw new ArgumentOutOfRangeException(nameof(maxLevel), error.Message);
            }

            MaxLevel = maxLevel;
            XpCoefficient = xpCoefficient;
            PrimarySharePercent = primarySharePercent;
        }

        public int MaxLevel { get; }
        public long XpCoefficient { get; }
        public int PrimarySharePercent { get; }
    }

    public sealed class StepRules
    {
        public StepRules(IEnumerable<StepBand> bands, long xpDivisor, long sparksDivisor)
        {
            if (bands == null) throw new ArgumentNullException(nameof(bands));
            if (xpDivisor <= 0 || xpDivisor > long.MaxValue / 4)
                throw new ArgumentOutOfRangeException(nameof(xpDivisor));
            if (sparksDivisor <= 0 || sparksDivisor > long.MaxValue / 4)
                throw new ArgumentOutOfRangeException(nameof(sparksDivisor));
            var copy = new List<StepBand>(bands);
            if (copy.Count == 0) throw new ArgumentException("At least one step band is required.", nameof(bands));
            foreach (StepBand band in copy)
                if (band.Count <= 0 || band.QuarterWeight <= 0)
                    throw new ArgumentException("Step bands must have positive count and quarter weight.", nameof(bands));
            Bands = copy.AsReadOnly();
            XpDivisor = xpDivisor;
            SparksDivisor = sparksDivisor;
        }

        public IReadOnlyList<StepBand> Bands { get; }
        public long XpDivisor { get; }
        public long SparksDivisor { get; }
    }

    public sealed class StoryRules
    {
        public StoryRules(IEnumerable<long> xp, long sparks, int dailyLimit, int catalogFamilies)
        {
            if (xp == null) throw new ArgumentNullException(nameof(xp));
            var copy = new List<long>(xp);
            if (copy.Count != 3) throw new ArgumentException("Story XP must contain first, second and later values.", nameof(xp));
            foreach (long value in copy)
                if (value < 0) throw new ArgumentOutOfRangeException(nameof(xp));
            for (int index = 1; index < copy.Count; index++)
                if (copy[index] > copy[index - 1])
                    throw new ArgumentException("Story novelty rewards must not increase.", nameof(xp));
            if (sparks < 0) throw new ArgumentOutOfRangeException(nameof(sparks));
            if (dailyLimit < 0) throw new ArgumentOutOfRangeException(nameof(dailyLimit));
            if (catalogFamilies <= 0) throw new ArgumentOutOfRangeException(nameof(catalogFamilies));
            Xp = copy.AsReadOnly();
            Sparks = sparks;
            DailyLimit = dailyLimit;
            CatalogFamilies = catalogFamilies;
        }

        public IReadOnlyList<long> Xp { get; }
        public long Sparks { get; }
        public int DailyLimit { get; }
        public int CatalogFamilies { get; }
    }

    public sealed class PuzzleRules
    {
        public PuzzleRules(long xp, long sparks, int dailyLimit, int catalogUnique)
        {
            if (xp < 0) throw new ArgumentOutOfRangeException(nameof(xp));
            if (sparks < 0) throw new ArgumentOutOfRangeException(nameof(sparks));
            if (dailyLimit < 0) throw new ArgumentOutOfRangeException(nameof(dailyLimit));
            if (catalogUnique <= 0) throw new ArgumentOutOfRangeException(nameof(catalogUnique));
            Xp = xp;
            Sparks = sparks;
            DailyLimit = dailyLimit;
            CatalogUnique = catalogUnique;
        }

        public long Xp { get; }
        public long Sparks { get; }
        public int DailyLimit { get; }
        public int CatalogUnique { get; }
    }

    public sealed class LegacyCompetitionRules
    {
        public LegacyCompetitionRules(long baseXp, long winBonus, long drawBonus, long sparks, int dailyLimit)
        {
            if (baseXp < 0) throw new ArgumentOutOfRangeException(nameof(baseXp));
            if (winBonus < 0) throw new ArgumentOutOfRangeException(nameof(winBonus));
            if (drawBonus < 0) throw new ArgumentOutOfRangeException(nameof(drawBonus));
            if (sparks < 0) throw new ArgumentOutOfRangeException(nameof(sparks));
            if (dailyLimit < 0) throw new ArgumentOutOfRangeException(nameof(dailyLimit));
            BaseXp = baseXp;
            WinBonus = winBonus;
            DrawBonus = drawBonus;
            Sparks = sparks;
            DailyLimit = dailyLimit;
        }

        public long BaseXp { get; }
        public long WinBonus { get; }
        public long DrawBonus { get; }
        public long Sparks { get; }
        public int DailyLimit { get; }
    }

    public sealed class CareRules
    {
        public CareRules(long xp, long sparks, int trustDailyCap)
        {
            if (xp != 0) throw new ArgumentOutOfRangeException(nameof(xp));
            if (sparks != 0) throw new ArgumentOutOfRangeException(nameof(sparks));
            if (trustDailyCap <= 0) throw new ArgumentOutOfRangeException(nameof(trustDailyCap));
            Xp = xp;
            Sparks = sparks;
            TrustDailyCap = trustDailyCap;
        }

        public long Xp { get; }
        public long Sparks { get; }
        public int TrustDailyCap { get; }
    }

    public sealed class BalanceRules
    {
        public BalanceRules(
            string version,
            HeroRules hero,
            StepRules steps,
            StoryRules stories,
            PuzzleRules puzzles,
            LegacyCompetitionRules active,
            LegacyCompetitionRules automatic,
            CareRules care)
        {
            if (string.IsNullOrWhiteSpace(version)) throw new ArgumentException("Balance version is required.", nameof(version));
            Version = version;
            Hero = hero ?? throw new ArgumentNullException(nameof(hero));
            Steps = steps ?? throw new ArgumentNullException(nameof(steps));
            Stories = stories ?? throw new ArgumentNullException(nameof(stories));
            Puzzles = puzzles ?? throw new ArgumentNullException(nameof(puzzles));
            Active = active ?? throw new ArgumentNullException(nameof(active));
            Automatic = automatic ?? throw new ArgumentNullException(nameof(automatic));
            Care = care ?? throw new ArgumentNullException(nameof(care));
        }

        public string Version { get; }
        public HeroRules Hero { get; }
        public StepRules Steps { get; }
        public StoryRules Stories { get; }
        public PuzzleRules Puzzles { get; }
        public LegacyCompetitionRules Active { get; }
        public LegacyCompetitionRules Automatic { get; }
        public CareRules Care { get; }
    }
}
