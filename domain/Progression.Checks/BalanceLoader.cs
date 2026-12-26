using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Dvoroviki.Progression;

namespace Dvoroviki.Progression.Checks
{
    internal static class BalanceLoader
    {
        internal static BalanceRules Load()
        {
            string path = Path.Combine(AppContext.BaseDirectory, "balance.json");
            BalanceDocument data = JsonSerializer.Deserialize<BalanceDocument>(File.ReadAllText(path))
                ?? throw new InvalidOperationException("balance.json is empty");
            var bands = new StepBand[data.Steps.Bands.Length];
            for (int index = 0; index < bands.Length; index++)
                bands[index] = new StepBand(data.Steps.Bands[index].Count, data.Steps.Bands[index].QuarterWeight);

            return new BalanceRules(
                data.Version,
                new HeroRules(data.Hero.MaxLevel, data.Hero.XpCoefficient, data.Hero.PrimarySharePercent),
                new StepRules(bands, data.Steps.XpDivisor, data.Steps.SparksDivisor),
                new StoryRules(data.Stories.Xp, data.Stories.Sparks, data.Stories.DailyLimit, data.Stories.CatalogFamilies),
                new PuzzleRules(data.Puzzles.Xp, data.Puzzles.Sparks, data.Puzzles.DailyLimit, data.Puzzles.CatalogUnique),
                new LegacyCompetitionRules(data.Active.BaseXp, data.Active.WinBonus, data.Active.DrawBonus, data.Active.Sparks, data.Active.DailyLimit),
                new LegacyCompetitionRules(data.Automatic.BaseXp, data.Automatic.WinBonus, data.Automatic.DrawBonus, data.Automatic.Sparks, data.Automatic.DailyLimit),
                new CareRules(data.Care.Xp, data.Care.Sparks, data.Care.TrustDailyCap));
        }

        private sealed class BalanceDocument
        {
            [JsonPropertyName("version")] public string Version { get; set; } = string.Empty;
            [JsonPropertyName("hero")] public HeroData Hero { get; set; } = new HeroData();
            [JsonPropertyName("steps")] public StepData Steps { get; set; } = new StepData();
            [JsonPropertyName("stories")] public StoryData Stories { get; set; } = new StoryData();
            [JsonPropertyName("puzzles")] public PuzzleData Puzzles { get; set; } = new PuzzleData();
            [JsonPropertyName("active")] public CompetitionData Active { get; set; } = new CompetitionData();
            [JsonPropertyName("automatic")] public CompetitionData Automatic { get; set; } = new CompetitionData();
            [JsonPropertyName("care")] public CareData Care { get; set; } = new CareData();
        }

        private sealed class HeroData
        {
            [JsonPropertyName("max_level")] public int MaxLevel { get; set; }
            [JsonPropertyName("xp_coefficient")] public long XpCoefficient { get; set; }
            [JsonPropertyName("primary_share_percent")] public int PrimarySharePercent { get; set; }
        }

        private sealed class StepData
        {
            [JsonPropertyName("bands")] public StepBandData[] Bands { get; set; } = Array.Empty<StepBandData>();
            [JsonPropertyName("xp_divisor")] public long XpDivisor { get; set; }
            [JsonPropertyName("sparks_divisor")] public long SparksDivisor { get; set; }
        }

        private sealed class StepBandData
        {
            [JsonPropertyName("count")] public long Count { get; set; }
            [JsonPropertyName("quarter_weight")] public int QuarterWeight { get; set; }
        }

        private sealed class StoryData
        {
            [JsonPropertyName("xp")] public long[] Xp { get; set; } = Array.Empty<long>();
            [JsonPropertyName("sparks")] public long Sparks { get; set; }
            [JsonPropertyName("daily_limit")] public int DailyLimit { get; set; }
            [JsonPropertyName("catalog_families")] public int CatalogFamilies { get; set; }
        }

        private sealed class PuzzleData
        {
            [JsonPropertyName("xp")] public long Xp { get; set; }
            [JsonPropertyName("sparks")] public long Sparks { get; set; }
            [JsonPropertyName("daily_limit")] public int DailyLimit { get; set; }
            [JsonPropertyName("catalog_unique")] public int CatalogUnique { get; set; }
        }

        private sealed class CompetitionData
        {
            [JsonPropertyName("base_xp")] public long BaseXp { get; set; }
            [JsonPropertyName("win_bonus")] public long WinBonus { get; set; }
            [JsonPropertyName("draw_bonus")] public long DrawBonus { get; set; }
            [JsonPropertyName("sparks")] public long Sparks { get; set; }
            [JsonPropertyName("daily_limit")] public int DailyLimit { get; set; }
        }

        private sealed class CareData
        {
            [JsonPropertyName("xp")] public long Xp { get; set; }
            [JsonPropertyName("sparks")] public long Sparks { get; set; }
            [JsonPropertyName("trust_daily_cap")] public int TrustDailyCap { get; set; }
        }
    }
}
