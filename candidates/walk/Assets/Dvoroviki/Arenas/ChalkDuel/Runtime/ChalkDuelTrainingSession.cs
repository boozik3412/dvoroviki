using System;
using Dvoroviki.ChalkDuel;

namespace Dvoroviki.Arenas.ChalkDuel
{
    public sealed class ChalkDuelTrainingSession
    {
        private Game game;
        private Cell? selectedCell;
        private TrainingPhase phase;
        private HeroReactionCue reaction;

        private ChalkDuelTrainingSession(Game game, int roundIndex, Mark playerMark)
        {
            this.game = game ?? throw new ArgumentNullException(nameof(game));
            if (roundIndex < 0) throw new ArgumentOutOfRangeException(nameof(roundIndex));
            Mark expectedPlayer = roundIndex % 2 == 0 ? Mark.X : Mark.O;
            if (playerMark != expectedPlayer) throw new ArgumentException("Player mark does not match round parity.", nameof(playerMark));
            RoundIndex = roundIndex;
            PlayerMark = playerMark;
            BotMark = playerMark == Mark.X ? Mark.O : Mark.X;
            UpdatePhaseAndReaction();
        }

        public Game Game => game;
        public GameMode Mode => game.Mode;
        public int RoundIndex { get; }
        public Mark PlayerMark { get; }
        public Mark BotMark { get; }
        public Cell? SelectedCell => selectedCell;
        public TrainingPhase Phase => phase;
        public HeroReactionCue Reaction => reaction;

        public static ChalkDuelTrainingSession Create(GameMode mode, int roundIndex)
        {
            if (roundIndex < 0) throw new ArgumentOutOfRangeException(nameof(roundIndex));
            Mark player = roundIndex % 2 == 0 ? Mark.X : Mark.O;
            return new ChalkDuelTrainingSession(Game.Create(mode), roundIndex, player);
        }

        internal static ChalkDuelTrainingSession FromRestored(Game game, int roundIndex, Mark playerMark)
        {
            return new ChalkDuelTrainingSession(game, roundIndex, playerMark);
        }

        public SessionActionResult SelectCell(int row, int column)
        {
            SessionActionCode unavailable = PlayerActionAvailability();
            if (unavailable != SessionActionCode.Accepted) return SessionActionResult.Reject(unavailable, reaction);
            if (row < 0 || row >= game.Size || column < 0 || column >= game.Size)
                return SessionActionResult.Reject(SessionActionCode.OutOfBounds, reaction);
            if (game.GetCell(row, column) != Mark.Empty)
                return SessionActionResult.Reject(SessionActionCode.Occupied, reaction);
            selectedCell = new Cell(row, column);
            return SessionActionResult.Accept(null, reaction);
        }

        public SessionActionResult ConfirmSelection()
        {
            if (!selectedCell.HasValue) return SessionActionResult.Reject(SessionActionCode.NoSelection, reaction);
            SessionActionCode unavailable = PlayerActionAvailability();
            if (unavailable != SessionActionCode.Accepted) return SessionActionResult.Reject(unavailable, reaction);
            Cell cell = selectedCell.GetValueOrDefault();
            Move move = new Move(PlayerMark, cell.Row, cell.Column);
            MoveResult result = game.Play(move);
            if (!result.Accepted) return SessionActionResult.Reject(Map(result.Rejection), reaction);
            game = result.Game;
            selectedCell = null;
            UpdatePhaseAndReaction();
            return SessionActionResult.Accept(move, reaction);
        }

        public SessionActionResult ApplyBotTurn()
        {
            if (phase != TrainingPhase.BotTurnPending || game.Outcome != GameOutcome.InProgress || game.NextPlayer != BotMark)
                return SessionActionResult.Reject(SessionActionCode.BotMoveUnavailable, reaction);
            Move? selected = TeachingBot.ChooseMove(game);
            if (!selected.HasValue) return SessionActionResult.Reject(SessionActionCode.BotMoveUnavailable, reaction);
            Move move = selected.GetValueOrDefault();
            MoveResult result = game.Play(move);
            if (!result.Accepted) throw new InvalidOperationException("Teaching bot returned an illegal move: " + result.Rejection);
            game = result.Game;
            selectedCell = null;
            UpdatePhaseAndReaction();
            return SessionActionResult.Accept(move, reaction);
        }

        public ChalkDuelTrainingSession StartNextRound(GameMode mode)
        {
            return Create(mode, checked(RoundIndex + 1));
        }

        private SessionActionCode PlayerActionAvailability()
        {
            if (game.Outcome != GameOutcome.InProgress || phase == TrainingPhase.Finished)
                return SessionActionCode.GameFinished;
            return phase == TrainingPhase.PlayerTurn && game.NextPlayer == PlayerMark
                ? SessionActionCode.Accepted
                : SessionActionCode.NotPlayerTurn;
        }

        private void UpdatePhaseAndReaction()
        {
            if (game.Outcome != GameOutcome.InProgress)
            {
                phase = TrainingPhase.Finished;
                reaction = game.Outcome == GameOutcome.Draw
                    ? HeroReactionCue.Draw
                    : (game.Outcome == GameOutcome.XWins ? Mark.X : Mark.O) == PlayerMark
                        ? HeroReactionCue.Celebrate
                        : HeroReactionCue.Encourage;
                return;
            }
            if (game.NextPlayer == BotMark)
            {
                phase = TrainingPhase.BotTurnPending;
                reaction = HeroReactionCue.Thinking;
            }
            else
            {
                phase = TrainingPhase.PlayerTurn;
                reaction = HeroReactionCue.Welcome;
            }
        }

        private static SessionActionCode Map(MoveRejection rejection)
        {
            return rejection switch
            {
                MoveRejection.GameFinished => SessionActionCode.GameFinished,
                MoveRejection.WrongTurn => SessionActionCode.NotPlayerTurn,
                MoveRejection.OutOfBounds => SessionActionCode.OutOfBounds,
                MoveRejection.Occupied => SessionActionCode.Occupied,
                _ => throw new InvalidOperationException("Unexpected move rejection: " + rejection)
            };
        }
    }
}
