using System;
using System.Collections.Generic;

namespace Dvoroviki.ChalkDuel
{
    public sealed class ReplayResult
    {
        internal ReplayResult(Game? game, MoveRejection rejection, int rejectedMoveIndex)
        {
            Game = game;
            Rejection = rejection;
            RejectedMoveIndex = rejectedMoveIndex;
        }

        public bool Accepted => Rejection == MoveRejection.None;
        public Game? Game { get; }
        public MoveRejection Rejection { get; }
        public int RejectedMoveIndex { get; }
    }

    public static class Replay
    {
        public static ReplayResult Restore(GameMode mode, IEnumerable<Move> moves)
        {
            if (moves == null) throw new ArgumentNullException(nameof(moves));
            Game game = Game.Create(mode);
            int index = 0;
            foreach (Move move in moves)
            {
                MoveResult result = game.Play(move);
                if (!result.Accepted) return new ReplayResult(null, result.Rejection, index);
                game = result.Game;
                index++;
            }
            return new ReplayResult(game, MoveRejection.None, -1);
        }
    }
}
