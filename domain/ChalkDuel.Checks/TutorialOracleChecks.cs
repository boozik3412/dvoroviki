using System.Collections.Generic;
using Dvoroviki.ChalkDuel;

namespace Dvoroviki.ChalkDuel.Checks
{
    internal static partial class Program
    {
        // Independent fixed lines: never calls the library's line evaluator.
        private static readonly int[][] TutorialLines =
        {
            new[] { 0, 1, 2 }, new[] { 3, 4, 5 }, new[] { 6, 7, 8 },
            new[] { 0, 3, 6 }, new[] { 1, 4, 7 }, new[] { 2, 5, 8 },
            new[] { 0, 4, 8 }, new[] { 2, 4, 6 }
        };

        private static GameOutcome OracleOutcome(char[] board)
        {
            foreach (int[] line in TutorialLines)
                if (board[line[0]] != '.' && board[line[0]] == board[line[1]] && board[line[1]] == board[line[2]])
                    return board[line[0]] == 'X' ? GameOutcome.XWins : GameOutcome.OWins;
            foreach (char cell in board)
                if (cell == '.') return GameOutcome.InProgress;
            return GameOutcome.Draw;
        }

        private static void ExhaustiveTutorial()
        {
            var seen = new HashSet<string>();
            int xWins = 0;
            int oWins = 0;
            int draws = 0;
            void Visit(char[] board, int ply, Game game)
            {
                string key = new string(board);
                if (!seen.Add(key)) return;
                reachableStates++;
                GameOutcome expected = OracleOutcome(board);
                Equal(key, BoardKey(game), "oracle board");
                Equal(ply, game.History.Count, "oracle ply");
                Equal(expected, game.Outcome, "oracle outcome at " + key);
                SameState(game, Restored(GameMode.Tutorial, game.History));
                Mark next = ply % 2 == 0 ? Mark.X : Mark.O;
                Equal(expected == GameOutcome.InProgress ? next : Mark.Empty, game.NextPlayer, "oracle turn");
                VerifyBotWithOracle(board, game, expected, next);
                if (expected != GameOutcome.InProgress)
                {
                    if (expected == GameOutcome.XWins) xWins++;
                    else if (expected == GameOutcome.OWins) oWins++;
                    else draws++;
                    for (int cell = 0; cell < 9; cell++)
                        Reject(game, new Move(next, cell / 3, cell % 3), MoveRejection.GameFinished);
                    return;
                }
                for (int cell = 0; cell < 9; cell++)
                {
                    if (board[cell] != '.')
                    {
                        Reject(game, new Move(next, cell / 3, cell % 3), MoveRejection.Occupied);
                        continue;
                    }
                    MoveResult result = game.Play(new Move(next, cell / 3, cell % 3));
                    Check(result.Accepted, "oracle legal move rejected at " + key);
                    char[] child = (char[])board.Clone();
                    child[cell] = next == Mark.X ? 'X' : 'O';
                    Visit(child, ply + 1, result.Game);
                    Equal(key, BoardKey(game), "oracle parent changed");
                }
            }
            Visit(".........".ToCharArray(), 0, Game.Create(GameMode.Tutorial));
            Equal(5478, seen.Count, "complete reachable state set");
            Equal(626, xWins, "reachable X terminal states");
            Equal(316, oWins, "reachable O terminal states");
            Equal(16, draws, "reachable draw states");
        }

        private static void VerifyBotWithOracle(char[] board, Game game, GameOutcome outcome, Mark next)
        {
            Move? actual = TeachingBot.ChooseMove(game);
            if (outcome != GameOutcome.InProgress)
            {
                Check(!actual.HasValue, "oracle bot moved after terminal outcome");
                return;
            }

            // Literal center/row/column order on 3x3, independent of production sorting.
            int[] orderedCells = { 4, 1, 3, 5, 7, 0, 2, 6, 8 };
            int expectedCell = -1;
            char current = next == Mark.X ? 'X' : 'O';
            foreach (char sign in new[] { current, current == 'X' ? 'O' : 'X' })
            {
                foreach (int cell in orderedCells)
                {
                    if (board[cell] != '.') continue;
                    char[] hypothetical = (char[])board.Clone();
                    hypothetical[cell] = sign;
                    GameOutcome candidate = OracleOutcome(hypothetical);
                    if (candidate == (sign == 'X' ? GameOutcome.XWins : GameOutcome.OWins))
                    {
                        expectedCell = cell;
                        break;
                    }
                }
                if (expectedCell >= 0) break;
            }
            if (expectedCell < 0)
                foreach (int cell in orderedCells)
                    if (board[cell] == '.') { expectedCell = cell; break; }

            Check(actual.HasValue, "oracle bot returned no move");
            Move move = actual.GetValueOrDefault();
            Equal(next, move.Mark, "oracle bot player");
            Equal(expectedCell, move.Row * 3 + move.Column, "oracle bot cell");
            Check(game.Play(move).Accepted, "oracle bot move illegal");
            Equal(new string(board), BoardKey(game), "oracle bot input unchanged");
        }
    }
}
