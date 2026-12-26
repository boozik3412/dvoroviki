#nullable enable
using System;
using System.Linq;
using Dvoroviki.R1.Wire;
namespace Dvoroviki.R1.Client
{
    public sealed class R1LeaderboardSelection
    {
        public string Context { get; } public string Alias { get; } public string Category { get; } public string Season { get; }
        public R1LeaderboardSelection(Leaderboard board, LeaderboardRow row, string expectedCommunity)
        {
            string[] parts = (board.context_id ?? "").Split(':');
            if (board.state != "published" || parts.Length != 4 || parts[0] != "board" || parts[1] != expectedCommunity || !Guid.TryParseExact(parts[1], "D", out _) || parts[2] != board.category || parts[3] != board.season_id || !board.rows.Any(x => x.alias == row.alias && x.rank == row.rank && x.score_rounded == row.score_rounded)) throw new R1ApiException("protocol_error", 0);
            Context = board.context_id!; Alias = row.alias; Category = board.category; Season = board.season_id;
        }
        public Report Report(long revision, string reason) => new Report { command_id = Guid.NewGuid().ToString("D"), expected_revision = revision, target_alias = Alias, context_id = Context, reason = reason };
    }
}
