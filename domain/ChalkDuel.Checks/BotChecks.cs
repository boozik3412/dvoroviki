using System;
using Dvoroviki.ChalkDuel;

namespace Dvoroviki.ChalkDuel.Checks
{
    internal static partial class Program
    {
        private static void RunBotChecks()
        {
            Run("Bot starts at center in both modes", BotCenter);
            Run("Bot center fallback uses row then column for ties", BotFallback);
            Run("Bot fallback uses squared Euclidean distance", () => BotAt(Play(GameMode.Main, (2, 2), (1, 2), (2, 1), (2, 3), (3, 2)), 1, 1));
            Run("Bot X wins immediately before blocking O", () => BotAt(Play(GameMode.Tutorial, (0, 0), (1, 0), (0, 1), (1, 1)), 0, 2));
            Run("Bot O wins immediately before blocking X", () => BotAt(Play(GameMode.Tutorial, (0, 0), (1, 0), (0, 1), (1, 1), (2, 2)), 1, 2));
            Run("Bot blocks a single immediate tutorial threat", () => BotAt(Play(GameMode.Tutorial, (0, 0), (1, 1), (0, 1)), 0, 2));
            Run("Bot wins main control before central fallback", () => BotAt(Play(GameMode.Main, (0, 0), (1, 0), (0, 1), (1, 1), (0, 2), (0, 4)), 0, 3));
            Run("Bot multiple wins use distance then row and column", BotMultipleWins);
            Run("Bot multiple threats use distance then row and column", BotMultipleThreats);
            Run("Bot has no move after win or draw", BotTerminal);
            Run("Bot rejects null state", () => Throws<ArgumentNullException>(() => TeachingBot.ChooseMove(null!)));
        }

        private static void BotCenter()
        {
            BotAt(Game.Create(GameMode.Tutorial), 1, 1);
            BotAt(Game.Create(GameMode.Main), 2, 2);
        }

        private static void BotFallback()
        {
            BotAt(Play(GameMode.Tutorial, (1, 1)), 0, 1);
            BotAt(Play(GameMode.Tutorial, (1, 1), (0, 1)), 1, 0);
            BotAt(Play(GameMode.Main, (2, 2)), 1, 2);
            BotAt(Play(GameMode.Main, (2, 2), (1, 2)), 2, 1);
        }

        private static void BotMultipleWins()
        {
            BotAt(Play(GameMode.Main, (0, 0), (4, 0), (0, 1), (4, 2), (0, 2), (1, 4), (1, 2), (3, 0), (3, 2), (4, 4)), 2, 2);
            BotAt(Play(GameMode.Main, (2, 1), (0, 0), (2, 2), (0, 2), (2, 3), (1, 0)), 2, 0);
            BotAt(Play(GameMode.Tutorial, (0, 0), (1, 1), (0, 2), (1, 2), (2, 0), (2, 2)), 0, 1);
        }

        private static void BotMultipleThreats()
        {
            BotAt(Play(GameMode.Main, (0, 0), (4, 0), (0, 1), (4, 2), (0, 2), (1, 4), (1, 2), (3, 0), (3, 2)), 2, 2);
            BotAt(Play(GameMode.Main, (2, 1), (0, 0), (2, 2), (0, 2), (2, 3)), 2, 0);
            BotAt(Play(GameMode.Tutorial, (0, 0), (1, 1), (0, 2), (2, 2), (2, 0)), 0, 1);
        }

        private static void BotTerminal()
        {
            Check(!TeachingBot.ChooseMove(Play(GameMode.Main, Horizontal)).HasValue, "bot moved after win");
            Check(!TeachingBot.ChooseMove(DrawGame()).HasValue, "bot moved after draw");
        }

        private static void BotAt(Game game, int row, int column)
        {
            string before = BoardKey(game);
            int count = game.History.Count;
            Move move = TeachingBot.ChooseMove(game) ?? throw new InvalidOperationException("bot returned no move");
            Equal(game.NextPlayer, move.Mark, "bot uses current sign");
            Equal(row, move.Row, "bot row");
            Equal(column, move.Column, "bot column");
            Move repeat = TeachingBot.ChooseMove(game) ?? throw new InvalidOperationException("repeat returned no move");
            Equal(move, repeat, "bot determinism");
            Check(game.Play(move).Accepted, "bot returned illegal move");
            Equal(before, BoardKey(game), "bot changed input board");
            Equal(count, game.History.Count, "bot changed input history");
        }
    }
}
