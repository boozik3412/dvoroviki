using System;
using System.Collections.Generic;

namespace Dvoroviki.ChalkDuel
{
    public static class TeachingBot
    {
        public const string PolicyVersion = "teaching-bot-0.1.0";
        public static string RuntimePolicyVersion => PolicyVersion;
        public static Move? ChooseMove(Game game)
        {
            if (game == null) throw new ArgumentNullException(nameof(game));
            if (game.Outcome != GameOutcome.InProgress) return null;
            var candidates = new List<Move>();
            for (int row = 0; row < game.Size; row++)
                for (int column = 0; column < game.Size; column++)
                    if (game.GetCell(row, column) == Mark.Empty)
                        candidates.Add(new Move(game.NextPlayer, row, column));

            int center = game.Size / 2;
            candidates.Sort((left, right) =>
            {
                int distance = Distance(left, center).CompareTo(Distance(right, center));
                if (distance != 0) return distance;
                int row = left.Row.CompareTo(right.Row);
                return row != 0 ? row : left.Column.CompareTo(right.Column);
            });

            foreach (Move candidate in candidates)
                if (game.WouldWinAt(candidate.Row, candidate.Column, candidate.Mark)) return candidate;

            Mark opponent = game.NextPlayer == Mark.X ? Mark.O : Mark.X;
            foreach (Move candidate in candidates)
                if (game.WouldWinAt(candidate.Row, candidate.Column, opponent)) return candidate;

            return candidates[0];
        }

        private static int Distance(Move move, int center)
        {
            int row = move.Row - center;
            int column = move.Column - center;
            return row * row + column * column;
        }
    }
}
