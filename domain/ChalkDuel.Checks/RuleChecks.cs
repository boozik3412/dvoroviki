using System;
using System.Collections.Generic;
using Dvoroviki.ChalkDuel;

namespace Dvoroviki.ChalkDuel.Checks
{
    internal static partial class Program
    {
        private static readonly (int row, int column)[] Horizontal =
            { (0, 0), (1, 0), (0, 1), (1, 1), (0, 2), (0, 4), (0, 3) };

        private static void RunRuleChecks()
        {
            Run("Main top-edge horizontal control wins only after fourth X", () => MainEdgeWin((row, column) => (row, column)));
            Run("Main bottom-edge horizontal win", () => MainEdgeWin((row, column) => (4 - row, column)));
            Run("Main left-edge vertical win", () => MainEdgeWin((row, column) => (column, row)));
            Run("Main right-edge vertical win", () => MainEdgeWin((row, column) => (column, 4 - row)));
            Run("Main down-right diagonal touching top-left wins", () => MainDiagonal(false));
            Run("Main down-left diagonal touching top-right wins", () => MainDiagonal(true));
            Run("Main diagonal touching bottom-right wins", () => MainDiagonal(false, true));
            Run("Main diagonal touching bottom-left wins", () => MainDiagonal(true, true));
            Run("Overline joins XX.XX on ninth move", Overline);
            Run("Row boundary never wraps to next row", NoRowWrap);
            Run("Diagonal boundary never wraps to next edge", NoDiagonalWrap);
            Run("Full main fixture is draw with 13 X and 12 O", MainDraw);
            Run("Win takes priority over full tutorial board", FullBoardWin);
            Run("Win takes priority over full main board", FullMainBoardWin);
            Run("Tutorial O can win and terminal state rejects either player", OWins);
            Run("History cannot mutate its game or another state", ImmutableHistory);
            Run("Winning line is empty before a win and on a draw", EmptyWinningLine);
            Run("Winning line returns the full overline and mirrored diagonal", WinningLineGeometry);
            Run("Winning line uses horizontal priority and cannot mutate state", WinningLinePriorityAndOwnership);
            Run("All reachable tutorial states match independent eight-line oracle", ExhaustiveTutorial);
        }

        private static void MainEdgeWin(Func<int, int, (int row, int column)> transform)
        {
            Game game = Game.Create(GameMode.Main);
            for (int i = 0; i < Horizontal.Length; i++)
            {
                Equal(GameOutcome.InProgress, game.Outcome, "no early main win");
                (int row, int column) = transform(Horizontal[i].row, Horizontal[i].column);
                MoveResult result = game.Play(new Move(game.NextPlayer, row, column));
                Check(result.Accepted, "control move accepted");
                game = result.Game;
            }
            Equal(GameOutcome.XWins, game.Outcome, "four-in-row win");
            Equal(Mark.Empty, game.NextPlayer, "terminal has no next player");
            Reject(game, new Move(Mark.O, 2, 2), MoveRejection.GameFinished);
        }

        private static void MainDiagonal(bool mirrorColumn, bool mirrorRow = false)
        {
            var sequence = new[] { (0, 0), (0, 1), (1, 1), (0, 2), (2, 2), (1, 0), (3, 3) };
            var transformed = new (int row, int column)[sequence.Length];
            for (int i = 0; i < sequence.Length; i++)
                transformed[i] = (mirrorRow ? 4 - sequence[i].Item1 : sequence[i].Item1,
                    mirrorColumn ? 4 - sequence[i].Item2 : sequence[i].Item2);
            Game game = Play(GameMode.Main, transformed);
            Equal(GameOutcome.XWins, game.Outcome, "diagonal win");
        }

        private static void Overline()
        {
            Game game = Play(GameMode.Main, (0, 0), (1, 0), (0, 1), (1, 2), (0, 3), (2, 0), (0, 4), (2, 2));
            Equal(GameOutcome.InProgress, game.Outcome, "gap cannot win");
            MoveResult result = game.Play(new Move(Mark.X, 0, 2));
            Check(result.Accepted, "gap-filling move");
            Equal(GameOutcome.XWins, result.Game.Outcome, "five also wins");
            Equal(9, result.Game.History.Count, "ninth move");
            Equal(GameOutcome.InProgress, game.Outcome, "old state remains nonterminal");
        }

        private static void NoRowWrap()
        {
            Game game = Play(GameMode.Main, (0, 3), (3, 0), (0, 4), (3, 2), (1, 0), (4, 0), (1, 1));
            Equal(GameOutcome.InProgress, game.Outcome, "flattened horizontal wrap");
        }

        private static void NoDiagonalWrap()
        {
            Game downRight = Play(GameMode.Main, (0, 3), (4, 0), (1, 4), (4, 2), (3, 0), (0, 0), (4, 1));
            Equal(GameOutcome.InProgress, downRight.Outcome, "flattened down-right wrap");
            Game downLeft = Play(GameMode.Main, (0, 2), (4, 0), (1, 1), (4, 2), (2, 0), (0, 0), (2, 4));
            Equal(GameOutcome.InProgress, downLeft.Outcome, "flattened down-left wrap");
        }

        private static Game DrawGame()
        {
            string[] rows = { "XOOXO", "OXOXO", "XOOXX", "OXXOO", "XXOXX" };
            var x = new Queue<(int row, int column)>();
            var o = new Queue<(int row, int column)>();
            for (int row = 0; row < 5; row++)
                for (int column = 0; column < 5; column++)
                    (rows[row][column] == 'X' ? x : o).Enqueue((row, column));
            Equal(13, x.Count, "draw X count");
            Equal(12, o.Count, "draw O count");
            Game game = Game.Create(GameMode.Main);
            for (int i = 0; i < 25; i++)
            {
                Equal(GameOutcome.InProgress, game.Outcome, "draw fixture has no early win");
                (int row, int column) = (i % 2 == 0 ? x : o).Dequeue();
                MoveResult result = game.Play(new Move(i % 2 == 0 ? Mark.X : Mark.O, row, column));
                Check(result.Accepted, "draw fixture move");
                game = result.Game;
            }
            Equal(string.Concat(rows), BoardKey(game), "full draw board");
            return game;
        }

        private static void MainDraw()
        {
            Game game = DrawGame();
            Equal(GameOutcome.Draw, game.Outcome, "full main draw");
            Equal(Mark.Empty, game.NextPlayer, "draw has no turn");
            Reject(game, new Move(Mark.O, 0, 0), MoveRejection.GameFinished);
        }

        private static void FullBoardWin()
        {
            Game game = Play(GameMode.Tutorial, (0, 0), (0, 1), (0, 2), (1, 0), (2, 0), (1, 2), (2, 2), (2, 1), (1, 1));
            Equal(9, game.History.Count, "full tutorial board");
            Equal(GameOutcome.XWins, game.Outcome, "last move wins before draw");
        }

        private static void OWins()
        {
            Game game = Play(GameMode.Tutorial, (0, 0), (1, 0), (0, 1), (1, 1), (2, 2), (1, 2));
            Equal(GameOutcome.OWins, game.Outcome, "O victory");
            Reject(game, new Move(Mark.X, 2, 0), MoveRejection.GameFinished);
            Reject(game, new Move(Mark.O, 2, 0), MoveRejection.GameFinished);
        }

        private static void FullMainBoardWin()
        {
            string[] rows = { "OOOXO", "OXOXX", "XOOXX", "OXXOO", "XXOXX" };
            var x = new Queue<(int row, int column)>();
            var o = new Queue<(int row, int column)>();
            for (int row = 0; row < 5; row++)
                for (int column = 0; column < 5; column++)
                {
                    if (row == 1 && column == 4) continue;
                    (rows[row][column] == 'X' ? x : o).Enqueue((row, column));
                }
            Game game = Game.Create(GameMode.Main);
            for (int i = 0; i < 24; i++)
            {
                Equal(GameOutcome.InProgress, game.Outcome, "no early full-board win");
                (int row, int column) = (i % 2 == 0 ? x : o).Dequeue();
                MoveResult result = game.Play(new Move(game.NextPlayer, row, column));
                Check(result.Accepted, "full-board win fixture move");
                game = result.Game;
            }
            Equal(GameOutcome.InProgress, game.Outcome, "24 moves not terminal");
            MoveResult final = game.Play(new Move(Mark.X, 1, 4));
            Check(final.Accepted, "25th move accepted");
            Equal(25, final.Game.History.Count, "full main board");
            Equal(GameOutcome.XWins, final.Game.Outcome, "main win before draw");
        }

        private static void ImmutableHistory()
        {
            Game first = Play(GameMode.Main, (2, 2));
            Check(!(first.History is Move[]), "raw history array escaped");
            var list = first.History as IList<Move>;
            if (list != null)
            {
                Throws<NotSupportedException>(() => list[0] = new Move(Mark.O, 0, 0));
                Throws<NotSupportedException>(() => list.Clear());
                Throws<NotSupportedException>(() => list.Add(new Move(Mark.O, 0, 0)));
            }
            var copy = new List<Move>(first.History);
            copy[0] = new Move(Mark.O, 0, 0);
            Game second = first.Play(new Move(Mark.O, 0, 0)).Game;
            Equal(Mark.X, first.History[0].Mark, "history sign unaffected");
            Equal(2, first.History[0].Row, "history row unaffected");
            Equal(1, first.History.Count, "old history did not grow");
            Equal(2, second.History.Count, "child owns new history");
            Equal(Mark.Empty, first.GetCell(0, 0), "old board unaffected");
        }

        private static void EmptyWinningLine()
        {
            Equal(0, Game.Create(GameMode.Tutorial).WinningLine.Count, "new tutorial line");
            Equal(0, Play(GameMode.Main, (2, 2), (1, 1)).WinningLine.Count, "ongoing main line");
            Equal(0, DrawGame().WinningLine.Count, "draw line");
        }

        private static void WinningLineGeometry()
        {
            Game overline = Play(
                GameMode.Main,
                (0, 0), (1, 0), (0, 1), (1, 2), (0, 3), (2, 0), (0, 4), (2, 2), (0, 2));
            Equal("0,0;0,1;0,2;0,3;0,4", WinningLineKey(overline), "full horizontal overline");

            Game mirroredDiagonal = Play(
                GameMode.Main,
                (0, 4), (0, 0), (1, 3), (0, 1), (2, 2), (1, 0), (3, 1));
            Equal("0,4;1,3;2,2;3,1", WinningLineKey(mirroredDiagonal), "mirrored diagonal order");
        }

        private static void WinningLinePriorityAndOwnership()
        {
            Game game = Play(
                GameMode.Main,
                (2, 0), (0, 0),
                (2, 1), (0, 4),
                (2, 3), (4, 0),
                (0, 2), (4, 4),
                (1, 2), (1, 0),
                (3, 2), (3, 4),
                (2, 2));
            Equal(GameOutcome.XWins, game.Outcome, "crossing line outcome");
            Equal("2,0;2,1;2,2;2,3", WinningLineKey(game), "horizontal priority");
            Check(!(game.WinningLine is Cell[]), "raw winning line escaped");
            var mutable = game.WinningLine as IList<Cell>;
            if (mutable != null)
            {
                Throws<NotSupportedException>(() => mutable[0] = new Cell(4, 4));
                Throws<NotSupportedException>(() => mutable.Clear());
                Throws<NotSupportedException>(() => mutable.Add(new Cell(4, 4)));
            }
            var copy = new List<Cell>(game.WinningLine) { new Cell(4, 4) };
            Equal(5, copy.Count, "copy changed independently");
            Equal("2,0;2,1;2,2;2,3", WinningLineKey(game), "game line remains immutable");
        }

        private static string WinningLineKey(Game game)
        {
            var values = new string[game.WinningLine.Count];
            for (int index = 0; index < values.Length; index++)
                values[index] = game.WinningLine[index].Row + "," + game.WinningLine[index].Column;
            return string.Join(";", values);
        }
    }
}
