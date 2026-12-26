#nullable enable
using System;
using System.Globalization;
using Dvoroviki.R1.Wire;

namespace Dvoroviki.R1.Client
{
    public sealed class R1MatchProjection
    {
        private long revision = -1;
        private DateTimeOffset serverTime = DateTimeOffset.MinValue;
        private string terminal = string.Empty;
        public R1MatchProjection(string matchId, long seat, long generation)
        {
            if (!Guid.TryParseExact(matchId, "D", out _) || seat < 0 || seat > 3 || generation < 0) throw new ArgumentException("Invalid match binding.");
            MatchId = matchId; SelfSeat = seat; Generation = generation;
        }
        public string MatchId { get; }
        public long SelfSeat { get; }
        public long Generation { get; private set; }
        public MatchSnapshot? Current { get; private set; }
        public bool IsTerminal => terminal.Length != 0;
        public bool Apply(long generation, MatchSnapshot snapshot)
        {
            if (generation != Generation || snapshot.match_id != MatchId || snapshot.self_seat != SelfSeat || snapshot.revision < revision ||
                !DateTimeOffset.TryParse(snapshot.server_time, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTimeOffset at)) return false;
            if (snapshot.revision == revision && at < serverTime || terminal.Length != 0 && terminal != snapshot.state) return false;
            if (snapshot.state == "settled" || snapshot.state == "cancelled" || snapshot.state == "interrupted") terminal = snapshot.state;
            revision = snapshot.revision; serverTime = at; Current = snapshot; return true;
        }
        public void RebindGeneration(long generation)
        { if (generation <= Generation) throw new ArgumentOutOfRangeException(nameof(generation)); Generation = generation; }
    }
}
