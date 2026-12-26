using System;
using System.Collections.Generic;
using Dvoroviki.ChalkDuel;

namespace Dvoroviki.ChalkDuel.Checks
{
    internal static partial class Program
    {
        private static int passed;
        private static int failed;
        private static int reachableStates = 0;

        private static int Main()
        {
            Run("Tutorial starts empty with X and three-in-row rule", () => NewGame(GameMode.Tutorial, 3, 3));
            Run("Main starts empty with X and four-in-row rule", () => NewGame(GameMode.Main, 5, 4));
            Run("Unsupported mode is rejected", () => Throws<ArgumentOutOfRangeException>(() => Game.Create((GameMode)99)));
            Run("Accepted moves preserve old state and alternate players", AcceptedMoves);
            Run("Rejected moves preserve the same state", RejectedMoves);
            Run("Reading invalid coordinates is rejected", InvalidReads);
            RunRuleChecks();
            RunReplayChecks();
            RunBotChecks();
            Console.WriteLine($"passed={passed} failed={failed} reachable_3x3_states={reachableStates}");
            return failed == 0 ? 0 : 1;
        }

        private static void Run(string name, Action check)
        {
            try { check(); passed++; Console.WriteLine("PASS " + name); }
            catch (Exception error) { failed++; Console.WriteLine("FAIL " + name + ": " + error.Message); }
        }

        private static void NewGame(GameMode mode, int size, int lineLength)
        {
            Game game = Game.Create(mode);
            Equal(size, game.Size, "size");
            Equal(lineLength, game.LineLength, "line length");
            Equal(Mark.X, game.NextPlayer, "first player");
            Equal(GameOutcome.InProgress, game.Outcome, "outcome");
            Equal(0, game.History.Count, "history");
            for (int row = 0; row < size; row++)
                for (int column = 0; column < size; column++)
                    Equal(Mark.Empty, game.GetCell(row, column), "initial cell");
        }

        private static void AcceptedMoves()
        {
            Game original = Game.Create(GameMode.Tutorial);
            MoveResult first = original.Play(new Move(Mark.X, 2, 2));
            Check(first.Accepted, "first legal move rejected");
            Equal(MoveRejection.None, first.Rejection, "success reason");
            Check(!ReferenceEquals(original, first.Game), "accepted move reused state");
            Equal(Mark.Empty, original.GetCell(2, 2), "old board changed");
            Equal(0, original.History.Count, "old history changed");
            Equal(Mark.X, first.Game.GetCell(2, 2), "placed X");
            Equal(Mark.O, first.Game.NextPlayer, "next O");
            Equal(1, first.Game.History.Count, "history length");
            MoveResult second = first.Game.Play(new Move(Mark.O, 0, 0));
            Check(second.Accepted, "second legal move rejected");
            Equal(Mark.O, second.Game.GetCell(0, 0), "placed O");
            Equal(Mark.X, second.Game.NextPlayer, "next X");
            Equal(Mark.Empty, first.Game.GetCell(0, 0), "parent state changed");
        }

        private static void RejectedMoves()
        {
            Game game = Play(GameMode.Main, (2, 2));
            Reject(game, new Move(Mark.X, 0, 0), MoveRejection.WrongTurn);
            Reject(game, new Move(Mark.O, 2, 2), MoveRejection.Occupied);
            Reject(game, new Move(Mark.Empty, 0, 0), MoveRejection.InvalidMark);
            Reject(game, new Move((Mark)99, 0, 0), MoveRejection.InvalidMark);
            foreach ((int row, int column) in new[] { (-1, 0), (0, -1), (5, 0), (0, 5), (int.MaxValue, int.MinValue) })
                Reject(game, new Move(Mark.O, row, column), MoveRejection.OutOfBounds);
        }

        private static void InvalidReads()
        {
            foreach (GameMode mode in new[] { GameMode.Tutorial, GameMode.Main })
            {
                Game game = Game.Create(mode);
                foreach ((int row, int column) in new[] { (-1, 0), (0, -1), (game.Size, 0), (0, game.Size) })
                    Throws<ArgumentOutOfRangeException>(() => game.GetCell(row, column));
            }
        }

        private static void Reject(Game game, Move move, MoveRejection reason)
        {
            string before = BoardKey(game);
            int count = game.History.Count;
            Mark next = game.NextPlayer;
            GameOutcome outcome = game.Outcome;
            MoveResult result = game.Play(move);
            Check(!result.Accepted, "invalid move accepted");
            Equal(reason, result.Rejection, "rejection");
            Check(ReferenceEquals(game, result.Game), "rejection did not return original state");
            Equal(before, BoardKey(game), "rejection changed board");
            Equal(count, game.History.Count, "rejection changed history");
            Equal(next, game.NextPlayer, "rejection changed turn");
            Equal(outcome, game.Outcome, "rejection changed outcome");
        }

        private static Game Play(GameMode mode, params (int row, int column)[] cells)
        {
            Game game = Game.Create(mode);
            foreach ((int row, int column) in cells)
            {
                MoveResult result = game.Play(new Move(game.NextPlayer, row, column));
                Check(result.Accepted, $"fixture move {row},{column} rejected: {result.Rejection}");
                game = result.Game;
            }
            return game;
        }

        private static string BoardKey(Game game)
        {
            var cells = new char[game.Size * game.Size];
            for (int row = 0; row < game.Size; row++)
                for (int column = 0; column < game.Size; column++)
                    cells[row * game.Size + column] = ".XO"[(int)game.GetCell(row, column)];
            return new string(cells);
        }

        private static void Equal<T>(T expected, T actual, string context)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
                throw new InvalidOperationException($"{context}: expected {expected}, got {actual}");
        }

        private static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        private static void Throws<T>(Action action) where T : Exception
        {
            try { action(); }
            catch (T) { return; }
            throw new InvalidOperationException("Expected " + typeof(T).Name);
        }
    }
}
