using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Dvoroviki.Progression;

namespace Dvoroviki.ReceiptPrototype
{
    internal sealed class FixtureData
    {
        private FixtureData(BalanceRules rules, Dictionary<string, PuzzleDefinition> puzzles)
        {
            Rules = rules;
            Puzzles = puzzles;
        }

        internal const string ContentVersion = "puzzle-fixtures-0.1.0";
        internal BalanceRules Rules { get; }
        internal IReadOnlyDictionary<string, PuzzleDefinition> Puzzles { get; }

        internal static FixtureData Load(string dataDirectory)
        {
            BalanceDocument balance = JsonSerializer.Deserialize<BalanceDocument>(
                File.ReadAllText(Path.Combine(dataDirectory, "balance.json")))
                ?? throw new InvalidOperationException("balance.json is empty");
            PuzzleDocument[] puzzleData = JsonSerializer.Deserialize<PuzzleDocument[]>(
                File.ReadAllText(Path.Combine(dataDirectory, "puzzle_fixtures.json")))
                ?? throw new InvalidOperationException("puzzle_fixtures.json is empty");
            var bands = new StepBand[balance.Steps.Bands.Length];
            for (int index = 0; index < bands.Length; index++)
                bands[index] = new StepBand(balance.Steps.Bands[index].Count, balance.Steps.Bands[index].QuarterWeight);
            var rules = new BalanceRules(
                balance.Version,
                new HeroRules(balance.Hero.MaxLevel, balance.Hero.XpCoefficient, balance.Hero.PrimarySharePercent),
                new StepRules(bands, balance.Steps.XpDivisor, balance.Steps.SparksDivisor),
                new StoryRules(balance.Stories.Xp, balance.Stories.Sparks, balance.Stories.DailyLimit, balance.Stories.CatalogFamilies),
                new PuzzleRules(balance.Puzzles.Xp, balance.Puzzles.Sparks, balance.Puzzles.DailyLimit, balance.Puzzles.CatalogUnique),
                new LegacyCompetitionRules(balance.Active.BaseXp, balance.Active.WinBonus, balance.Active.DrawBonus, balance.Active.Sparks, balance.Active.DailyLimit),
                new LegacyCompetitionRules(balance.Automatic.BaseXp, balance.Automatic.WinBonus, balance.Automatic.DrawBonus, balance.Automatic.Sparks, balance.Automatic.DailyLimit),
                new CareRules(balance.Care.Xp, balance.Care.Sparks, balance.Care.TrustDailyCap));
            var puzzles = new Dictionary<string, PuzzleDefinition>(StringComparer.Ordinal);
            foreach (PuzzleDocument item in puzzleData)
            {
                var puzzle = new PuzzleDefinition(item.Id, item.Size, item.Start, item.Goal, item.Blocked);
                if (!puzzle.IsSolvedBy(item.Solution)) throw new InvalidOperationException("Invalid author solution: " + item.Id);
                if (!puzzles.TryAdd(item.Id, puzzle)) throw new InvalidOperationException("Duplicate puzzle: " + item.Id);
            }
            return new FixtureData(rules, puzzles);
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

        private sealed class PuzzleDocument
        {
            [JsonPropertyName("id")] public string Id { get; set; } = string.Empty;
            [JsonPropertyName("size")] public int Size { get; set; }
            [JsonPropertyName("start")] public int[] Start { get; set; } = Array.Empty<int>();
            [JsonPropertyName("goal")] public int[] Goal { get; set; } = Array.Empty<int>();
            [JsonPropertyName("blocked")] public int[][] Blocked { get; set; } = Array.Empty<int[]>();
            [JsonPropertyName("solution")] public string[] Solution { get; set; } = Array.Empty<string>();
        }
    }

    internal sealed class PuzzleDefinition
    {
        private readonly HashSet<int> blocked;
        private readonly int[][] blockedCells;
        private readonly int startX;
        private readonly int startY;
        private readonly int goalX;
        private readonly int goalY;

        internal PuzzleDefinition(string id, int size, int[] start, int[] goal, int[][] blockedCells)
        {
            if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("Puzzle id is required.", nameof(id));
            if (size <= 0 || start.Length != 2 || goal.Length != 2) throw new ArgumentException("Invalid puzzle geometry.");
            Id = id;
            Size = size;
            startX = start[0];
            startY = start[1];
            goalX = goal[0];
            goalY = goal[1];
            blocked = new HashSet<int>();
            this.blockedCells = new int[blockedCells.Length][];
            for (int index = 0; index < blockedCells.Length; index++)
            {
                int[] cell = blockedCells[index];
                if (cell.Length != 2) throw new ArgumentException("Invalid blocked cell.");
                this.blockedCells[index] = (int[])cell.Clone();
                blocked.Add(Key(cell[0], cell[1]));
            }
            if (!Valid(startX, startY) || !Valid(goalX, goalY)) throw new ArgumentException("Invalid puzzle endpoints.");
        }

        internal string Id { get; }
        internal int Size { get; }
        internal int[] Start => new[] { startX, startY };
        internal int[] Goal => new[] { goalX, goalY };
        internal int[][] BlockedCells => CloneCells(blockedCells);

        internal bool IsSolvedBy(IReadOnlyList<string> commands)
        {
            if (commands == null || commands.Count < 1 || commands.Count > 12) return false;
            int x = startX;
            int y = startY;
            foreach (string command in commands)
            {
                switch (command)
                {
                    case "U": y--; break;
                    case "R": x++; break;
                    case "D": y++; break;
                    case "L": x--; break;
                    default: return false;
                }
                if (!Valid(x, y)) return false;
            }
            return x == goalX && y == goalY;
        }

        private bool Valid(int x, int y)
        {
            return x >= 0 && x < Size && y >= 0 && y < Size && !blocked.Contains(Key(x, y));
        }

        private int Key(int x, int y) => x * Size + y;

        private static int[][] CloneCells(int[][] value)
        {
            var result = new int[value.Length][];
            for (int index = 0; index < value.Length; index++) result[index] = (int[])value[index].Clone();
            return result;
        }
    }
}
