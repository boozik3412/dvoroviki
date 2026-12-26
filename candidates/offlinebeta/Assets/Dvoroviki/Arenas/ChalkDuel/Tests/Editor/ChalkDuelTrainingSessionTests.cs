using System;
using Dvoroviki.ChalkDuel;
using NUnit.Framework;

namespace Dvoroviki.Arenas.ChalkDuel.Tests.Editor
{
    public sealed class ChalkDuelTrainingSessionTests
    {
        [Test]
        public void RoundParityAssignsPlayerAndBotAcrossBothModes()
        {
            ChalkDuelTrainingSession first = ChalkDuelTrainingSession.Create(GameMode.Tutorial, 0);
            Assert.That(first.Mode, Is.EqualTo(GameMode.Tutorial));
            Assert.That(first.PlayerMark, Is.EqualTo(Mark.X));
            Assert.That(first.BotMark, Is.EqualTo(Mark.O));
            Assert.That(first.Phase, Is.EqualTo(TrainingPhase.PlayerTurn));
            Assert.That(first.Game.Size, Is.EqualTo(3));

            ChalkDuelTrainingSession second = ChalkDuelTrainingSession.Create(GameMode.Main, 1);
            Assert.That(second.PlayerMark, Is.EqualTo(Mark.O));
            Assert.That(second.BotMark, Is.EqualTo(Mark.X));
            Assert.That(second.Phase, Is.EqualTo(TrainingPhase.BotTurnPending));
            Assert.That(second.Game.Size, Is.EqualTo(5));

            ChalkDuelTrainingSession third = ChalkDuelTrainingSession.Create(GameMode.Tutorial, 2);
            Assert.That(third.PlayerMark, Is.EqualTo(Mark.X));
            Assert.Throws<ArgumentOutOfRangeException>(() => ChalkDuelTrainingSession.Create(GameMode.Main, -1));
        }

        [Test]
        public void SelectionMovesWithoutPlayingAndConfirmAppliesExactlyOneMove()
        {
            ChalkDuelTrainingSession session = ChalkDuelTrainingSession.Create(GameMode.Tutorial, 0);
            Assert.That(session.SelectCell(0, 0).Accepted, Is.True);
            Assert.That(session.Game.History.Count, Is.Zero);
            Assert.That(session.SelectedCell.GetValueOrDefault().Row, Is.EqualTo(0));
            Assert.That(session.SelectCell(0, 1).Accepted, Is.True);
            Assert.That(session.Game.History.Count, Is.Zero);
            Assert.That(session.SelectedCell.GetValueOrDefault().Column, Is.EqualTo(1));

            SessionActionResult confirmed = session.ConfirmSelection();
            Assert.That(confirmed.Accepted, Is.True);
            Assert.That(confirmed.AppliedMove.GetValueOrDefault().Mark, Is.EqualTo(Mark.X));
            Assert.That(session.Game.History.Count, Is.EqualTo(1));
            Assert.That(session.Game.GetCell(0, 1), Is.EqualTo(Mark.X));
            Assert.That(session.SelectedCell.HasValue, Is.False);
            Assert.That(session.Phase, Is.EqualTo(TrainingPhase.BotTurnPending));

            SessionActionResult repeated = session.ConfirmSelection();
            Assert.That(repeated.Accepted, Is.False);
            Assert.That(repeated.Code, Is.EqualTo(SessionActionCode.NoSelection));
            Assert.That(session.Game.History.Count, Is.EqualTo(1));
        }

        [Test]
        public void BotMoveIsDeterministicAndARepeatedCallbackCannotDoubleMove()
        {
            ChalkDuelTrainingSession session = ChalkDuelTrainingSession.Create(GameMode.Tutorial, 0);
            session.SelectCell(0, 0);
            session.ConfirmSelection();
            SessionActionResult bot = session.ApplyBotTurn();
            Assert.That(bot.Accepted, Is.True);
            Assert.That(bot.AppliedMove.GetValueOrDefault().Mark, Is.EqualTo(Mark.O));
            Assert.That(bot.AppliedMove.GetValueOrDefault().Row, Is.EqualTo(1));
            Assert.That(bot.AppliedMove.GetValueOrDefault().Column, Is.EqualTo(1));
            Assert.That(session.Game.History.Count, Is.EqualTo(2));
            Assert.That(session.Phase, Is.EqualTo(TrainingPhase.PlayerTurn));

            SessionActionResult repeated = session.ApplyBotTurn();
            Assert.That(repeated.Accepted, Is.False);
            Assert.That(repeated.Code, Is.EqualTo(SessionActionCode.BotMoveUnavailable));
            Assert.That(session.Game.History.Count, Is.EqualTo(2));
        }

        [Test]
        public void BotOpensAnOddRoundAtTheMainBoardCenter()
        {
            ChalkDuelTrainingSession session = ChalkDuelTrainingSession.Create(GameMode.Main, 1);
            SessionActionResult result = session.ApplyBotTurn();
            Assert.That(result.Accepted, Is.True);
            Assert.That(result.AppliedMove.GetValueOrDefault().Mark, Is.EqualTo(Mark.X));
            Assert.That(result.AppliedMove.GetValueOrDefault().Row, Is.EqualTo(2));
            Assert.That(result.AppliedMove.GetValueOrDefault().Column, Is.EqualTo(2));
            Assert.That(session.Phase, Is.EqualTo(TrainingPhase.PlayerTurn));
        }

        [Test]
        public void InvalidSelectionAndWrongTurnDoNotChangeTheGame()
        {
            ChalkDuelTrainingSession session = ChalkDuelTrainingSession.Create(GameMode.Tutorial, 0);
            Assert.That(session.SelectCell(-1, 0).Code, Is.EqualTo(SessionActionCode.OutOfBounds));
            Assert.That(session.Game.History.Count, Is.Zero);
            session.SelectCell(0, 0);
            session.ConfirmSelection();
            Assert.That(session.SelectCell(0, 1).Code, Is.EqualTo(SessionActionCode.NotPlayerTurn));
            session.ApplyBotTurn();
            Assert.That(session.SelectCell(0, 0).Code, Is.EqualTo(SessionActionCode.Occupied));
            Assert.That(session.Game.History.Count, Is.EqualTo(2));
        }

        [Test]
        public void StartingAnotherModeUsesOneGlobalCheckedRoundIndex()
        {
            ChalkDuelTrainingSession first = ChalkDuelTrainingSession.Create(GameMode.Tutorial, 0);
            ChalkDuelTrainingSession second = first.StartNextRound(GameMode.Main);
            ChalkDuelTrainingSession third = second.StartNextRound(GameMode.Tutorial);
            Assert.That(second.RoundIndex, Is.EqualTo(1));
            Assert.That(second.Mode, Is.EqualTo(GameMode.Main));
            Assert.That(second.PlayerMark, Is.EqualTo(Mark.O));
            Assert.That(third.RoundIndex, Is.EqualTo(2));
            Assert.That(third.PlayerMark, Is.EqualTo(Mark.X));
        }
    }
}
