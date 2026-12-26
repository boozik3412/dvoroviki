#nullable enable

using System;
using Dvoroviki.ChalkDuel;
using UnityEngine;

namespace Dvoroviki.Arenas.ChalkDuel
{
    public enum SaveLoadStatus { Missing, Restored, Corrupt, UnsupportedVersion }

    public sealed class ChalkDuelRestoreResult
    {
        internal ChalkDuelRestoreResult(SaveLoadStatus status, ChalkDuelTrainingSession? session, string messageCode)
        {
            Status = status;
            Session = session;
            MessageCode = messageCode;
        }

        public SaveLoadStatus Status { get; }
        public ChalkDuelTrainingSession? Session { get; }
        public string MessageCode { get; }
    }

    public static class ChalkDuelSaveCodec
    {
        public static string Encode(ChalkDuelTrainingSession session)
        {
            if (session == null) throw new ArgumentNullException(nameof(session));
            var moves = new SavedMove[session.Game.History.Count];
            for (int index = 0; index < moves.Length; index++)
            {
                Move move = session.Game.History[index];
                moves[index] = new SavedMove { mark = move.Mark.ToString(), row = move.Row, column = move.Column };
            }
            var save = new ChalkDuelSaveV1
            {
                schema_version = 1,
                rules_version = Game.RulesVersion,
                bot_policy_version = TeachingBot.PolicyVersion,
                mode = session.Mode.ToString(),
                round_index = session.RoundIndex,
                player_mark = session.PlayerMark.ToString(),
                moves = moves,
                snapshot = new SavedSnapshot
                {
                    board = BoardKey(session.Game),
                    next_player = session.Game.NextPlayer.ToString(),
                    outcome = session.Game.Outcome.ToString(),
                    move_count = session.Game.History.Count
                }
            };
            return JsonUtility.ToJson(save, false);
        }

        public static ChalkDuelRestoreResult Decode(string? json)
        {
            if (string.IsNullOrWhiteSpace(json)) return Corrupt("empty_save");
            if (!RequiredJsonShape.TryValidateChalkDuelSave(json, out string shapeError)) return Corrupt(shapeError);
            ChalkDuelSaveV1? save;
            try { save = JsonUtility.FromJson<ChalkDuelSaveV1>(json); }
            catch (Exception) { return Corrupt("invalid_json"); }
            if (save == null) return Corrupt("invalid_json");
            if (save.schema_version != 1 || save.rules_version != Game.RulesVersion ||
                save.bot_policy_version != TeachingBot.PolicyVersion)
                return new ChalkDuelRestoreResult(SaveLoadStatus.UnsupportedVersion, null, "unsupported_version");
            if (!TryEnum(save.mode, out GameMode mode) || !TryPlayerMark(save.player_mark, out Mark playerMark) ||
                save.round_index < 0 || (save.round_index % 2 == 0 ? Mark.X : Mark.O) != playerMark ||
                save.moves == null || save.snapshot == null)
                return Corrupt("invalid_envelope");

            var moves = new Move[save.moves.Length];
            for (int index = 0; index < moves.Length; index++)
            {
                SavedMove? item = save.moves[index];
                if (item == null || !TryPlayerMark(item.mark, out Mark mark)) return Corrupt("invalid_move");
                moves[index] = new Move(mark, item.row, item.column);
            }
            ReplayResult replay = Replay.Restore(mode, moves);
            if (!replay.Accepted || replay.Game == null) return Corrupt("invalid_replay");
            Game game = replay.Game;
            if (save.snapshot.board != BoardKey(game) || save.snapshot.next_player != game.NextPlayer.ToString() ||
                save.snapshot.outcome != game.Outcome.ToString() || save.snapshot.move_count != game.History.Count)
                return Corrupt("snapshot_mismatch");
            try
            {
                return new ChalkDuelRestoreResult(
                    SaveLoadStatus.Restored,
                    ChalkDuelTrainingSession.FromRestored(game, save.round_index, playerMark),
                    "restored");
            }
            catch (Exception)
            {
                return Corrupt("session_mismatch");
            }
        }

        private static ChalkDuelRestoreResult Corrupt(string message)
        {
            return new ChalkDuelRestoreResult(SaveLoadStatus.Corrupt, null, message);
        }

        private static bool TryEnum(string? value, out GameMode mode)
        {
            return Enum.TryParse(value, false, out mode) && (mode == GameMode.Tutorial || mode == GameMode.Main);
        }

        private static bool TryPlayerMark(string? value, out Mark mark)
        {
            return Enum.TryParse(value, false, out mark) && (mark == Mark.X || mark == Mark.O);
        }

        private static string BoardKey(Game game)
        {
            var cells = new char[game.Size * game.Size];
            for (int row = 0; row < game.Size; row++)
                for (int column = 0; column < game.Size; column++)
                    cells[row * game.Size + column] = ".XO"[(int)game.GetCell(row, column)];
            return new string(cells);
        }
    }
}
