using System;
using System.Collections.Generic;
using Dvoroviki.ChalkDuel;

namespace Dvoroviki.ChalkDuel.Checks
{
    internal static partial class Program
    {
        private static void RunReplayChecks()
        {
            Run("Replay empty history creates the selected mode", ReplayEmpty);
            Run("Replay ongoing and terminal histories restores identical state", ReplayRoundTrip);
            Run("Replay rejects illegal move atomically at exact index", ReplayIllegal);
            Run("Replay rejects continuation after victory or draw", ReplayAfterTerminal);
            Run("Replay owns history independently of mutable caller list", ReplayInputOwnership);
            Run("Replay rejects null input and unsupported mode", ReplayInvalidArguments);
        }

        private static void ReplayEmpty()
        {
            foreach (GameMode mode in new[] { GameMode.Tutorial, GameMode.Main })
                SameState(Game.Create(mode), Restored(mode, Array.Empty<Move>()));
        }

        private static void ReplayRoundTrip()
        {
            Game[] games =
            {
                Play(GameMode.Tutorial, (1, 1), (0, 0)),
                Play(GameMode.Main, Horizontal),
                DrawGame()
            };
            foreach (Game game in games) SameState(game, Restored(game.Mode, game.History));
        }

        private static void ReplayIllegal()
        {
            ReplayReject(new[] { new Move(Mark.O, 0, 0) }, MoveRejection.WrongTurn, 0);
            ReplayReject(new[] { new Move(Mark.X, 0, 0), new Move(Mark.X, 0, 1) }, MoveRejection.WrongTurn, 1);
            ReplayReject(new[] { new Move(Mark.X, 0, 0), new Move(Mark.O, 0, 0) }, MoveRejection.Occupied, 1);
            ReplayReject(new[] { new Move(Mark.X, -1, 0) }, MoveRejection.OutOfBounds, 0);
            ReplayReject(new[] { new Move(Mark.X, 0, 3) }, MoveRejection.OutOfBounds, 0);
            ReplayReject(new[] { new Move(Mark.Empty, 0, 0) }, MoveRejection.InvalidMark, 0);
            ReplayReject(new[] { new Move((Mark)99, 0, 0) }, MoveRejection.InvalidMark, 0);
        }

        private static void ReplayAfterTerminal()
        {
            foreach (Game game in new[] { Play(GameMode.Main, Horizontal), DrawGame() })
            {
                var moves = new List<Move>(game.History) { new Move(Mark.O, 2, 2) };
                ReplayResult result = Replay.Restore(game.Mode, moves);
                Check(!result.Accepted, "post-terminal history accepted");
                Equal(MoveRejection.GameFinished, result.Rejection, "post-terminal reason");
                Equal(game.History.Count, result.RejectedMoveIndex, "post-terminal index");
                Check(result.Game == null, "rejected replay exposed partial game");
            }
        }

        private static void ReplayInputOwnership()
        {
            var moves = new List<Move> { new Move(Mark.X, 1, 1), new Move(Mark.O, 0, 0) };
            Game game = Restored(GameMode.Tutorial, moves);
            moves[0] = new Move(Mark.O, 2, 2);
            moves.Clear();
            Equal("O...X....", BoardKey(game), "replayed board after caller mutation");
            Equal(2, game.History.Count, "replayed history after caller mutation");
            Equal(Mark.X, game.History[0].Mark, "replayed first sign");
        }

        private static void ReplayInvalidArguments()
        {
            Throws<ArgumentNullException>(() => Replay.Restore(GameMode.Main, null!));
            Throws<ArgumentOutOfRangeException>(() => Replay.Restore((GameMode)99, Array.Empty<Move>()));
        }

        private static void ReplayReject(IEnumerable<Move> moves, MoveRejection reason, int index)
        {
            ReplayResult result = Replay.Restore(GameMode.Tutorial, moves);
            Check(!result.Accepted, "illegal replay accepted");
            Equal(reason, result.Rejection, "replay reason");
            Equal(index, result.RejectedMoveIndex, "replay index");
            Check(result.Game == null, "rejected replay exposed partial game");
        }

        private static Game Restored(GameMode mode, IEnumerable<Move> moves)
        {
            ReplayResult result = Replay.Restore(mode, moves);
            Check(result.Accepted, "legal replay rejected");
            Equal(MoveRejection.None, result.Rejection, "valid replay reason");
            Equal(-1, result.RejectedMoveIndex, "valid replay has no rejected index");
            return result.Game ?? throw new InvalidOperationException("accepted replay has no game");
        }

        private static void SameState(Game expected, Game actual)
        {
            Equal(expected.Mode, actual.Mode, "replay mode");
            Equal(BoardKey(expected), BoardKey(actual), "replay cells");
            Equal(expected.Outcome, actual.Outcome, "replay outcome");
            Equal(expected.NextPlayer, actual.NextPlayer, "replay turn");
            Equal(expected.History.Count, actual.History.Count, "replay history length");
            for (int i = 0; i < expected.History.Count; i++)
            {
                Equal(expected.History[i].Mark, actual.History[i].Mark, "replay sign");
                Equal(expected.History[i].Row, actual.History[i].Row, "replay row");
                Equal(expected.History[i].Column, actual.History[i].Column, "replay column");
            }
        }
    }
}
