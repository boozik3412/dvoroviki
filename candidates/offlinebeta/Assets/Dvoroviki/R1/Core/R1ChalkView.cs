#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Dvoroviki.R1.Wire;
namespace Dvoroviki.R1.Client
{
    /// <summary>UI observation only. Does not create commands, authority, predicted moves or clocks.</summary>
    public sealed class ChalkTurnContext
    {
        public MatchSnapshot? State { get; }
        public object? Connection { get; }
        public object? Profile { get; }
        public string ProfileKey { get; }
        public long Generation { get; }
        public bool Connected { get; }
        public bool Fresh { get; }
        public bool Pending { get; }
        public bool ProfileMatches { get; }
        public ChalkTurnContext(MatchSnapshot? state, object? connection, object? profile, string profileKey,
                                long generation, bool connected, bool fresh, bool pending, bool profileMatches)
        { State = state; Connection = connection; Profile = profile; ProfileKey = profileKey; Generation = generation; Connected = connected; Fresh = fresh; Pending = pending; ProfileMatches = profileMatches; }
    }
    public static class ChalkTurnView
    {
        public static bool Terminal(string state) => state == "settled" || state == "cancelled" || state == "interrupted";
        public static bool ValidBoard(ChalkView? board) => board != null && board.size == 5 && board.line_length == 4 &&
            board.board != null && board.board.Length == 25 && board.board.All(cell => cell == "empty" || cell == "x" || cell == "o") &&
            board.current_seat >= 0 && board.current_seat <= 1 && board.clocks_ms != null && board.clocks_ms.Length == 2 && board.clocks_ms.All(clock => clock >= 0);
        private static bool Bound(ChalkTurnContext context)
        {
            MatchSnapshot? state = context.State;
            return state != null && state.mode == "chalk" && context.Connection != null && context.Profile != null &&
                context.ProfileMatches && !string.IsNullOrEmpty(context.ProfileKey) && state.self_seat >= 0 && state.self_seat <= 1 &&
                state.revision >= 0 && !string.IsNullOrEmpty(state.match_id) && state.seats != null &&
                state.seats.All(seat => seat != null) &&
                state.seats.Count(seat => seat != null && seat.seat == state.self_seat) == 1;
        }
        public static bool CurrentRecipient(ChalkTurnContext context) => Bound(context);
        public static bool CanMove(ChalkTurnContext context)
        {
            MatchSnapshot? state = context.State;
            return Bound(context) && state != null && context.Connected && context.Fresh && !context.Pending &&
                state.result == null && state.state == "running" && ValidBoard(state.chalk) && state.chalk!.current_seat == state.self_seat;
        }
        public static bool CanReady(ChalkTurnContext context)
        {
            MatchSnapshot? state = context.State;
            return Bound(context) && state != null && context.Connected && context.Fresh && !context.Pending &&
                state.result == null && (state.state == "waiting" || state.state == "ready") && state.seats != null &&
                state.seats.Count(seat => seat != null && seat.seat == state.self_seat) == 1 && !state.seats.First(seat => seat != null && seat.seat == state.self_seat).ready;
        }
        public static string Result(MatchSnapshot state)
        {
            if (state.state == "cancelled") return "Матч отменён";
            if (state.state == "interrupted") return "Матч прерван";
            if (state.state != "settled") return "Результат ещё не подтверждён";
            return state.result?.outcome switch { "win" => "Победа", "loss" => "Хорошая попытка", "draw" => "Ничья", _ => "Ожидаем подтверждённый результат сервера" };
        }
        public static string Status(ChalkTurnContext context)
        {
            MatchSnapshot? state = context.State;
            if (state == null || !Bound(context)) return "Ожидаем подтверждённый матч твоего профиля.";
            if (Terminal(state.state)) return Result(state);
            if (state.result != null) return "Ожидаем согласованное состояние матча от сервера.";
            if (context.Pending) return "Ждём подтверждения исходного хода. Новую команду не отправляем.";
            if (!context.Connected) return "Связь прервана. Показано последнее поле; восстанови эту комнату.";
            if (!context.Fresh) return "Ожидаем новое поле сервера после подключения.";
            if (state.state == "waiting" || state.state == "ready")
            {
                Seat? self = state.seats?.FirstOrDefault(seat => seat != null && seat.seat == state.self_seat);
                return self?.ready == true ? "Ты готов. Ждём второго игрока и начала матча." : "Ожидаем готовность двух игроков.";
            }
            if (state.state != "running" || !ValidBoard(state.chalk)) return "Подтверждённое поле пока недоступно.";
            return state.chalk!.current_seat == state.self_seat ? "Твой ход. Выбери пустую клетку и подтверди." : "Ход соперника. Ждём его решение.";
        }
        public static string CellCaption(string cell) => cell == "x" ? "×" : cell == "o" ? "○" : "·";
    }
    public sealed class ChalkSelection
    {
        private object? connection, profile;
        private string matchId = "", profileKey = "";
        private long revision = -1, generation = -1, self = -1;
        private string[] board = Array.Empty<string>();
        public int Selected { get; private set; } = -1;
        public void Clear() { Selected = -1; }
        public void Reset()
        { Clear(); connection = null; profile = null; matchId = ""; profileKey = ""; revision = generation = self = -1; board = Array.Empty<string>(); }
        public void Observe(ChalkTurnContext context)
        {
            MatchSnapshot? state = context.State;
            string[] current = state?.chalk?.board ?? Array.Empty<string>();
            bool boardChanged = !board.SequenceEqual(current);
            if (!ReferenceEquals(connection, context.Connection) || !ReferenceEquals(profile, context.Profile) ||
                matchId != state?.match_id || profileKey != context.ProfileKey || generation != context.Generation ||
                revision != state?.revision || self != state?.self_seat || boardChanged || !ChalkTurnView.CanMove(context))
                Clear();
            connection = context.Connection; profile = context.Profile; matchId = state?.match_id ?? ""; profileKey = context.ProfileKey;
            generation = context.Generation; revision = state?.revision ?? -1; self = state?.self_seat ?? -1;
            if (boardChanged) board = (string[])current.Clone();
        }
        public bool Select(ChalkTurnContext context, int index)
        {
            Observe(context);
            if (!ChalkTurnView.CanMove(context) || index < 0 || index >= 25 || context.State!.chalk!.board[index] != "empty") return false;
            Selected = index; return true;
        }
        public bool Consume(ChalkTurnContext context, out ChalkMove? move)
        {
            Observe(context); move = null;
            if (!ChalkTurnView.CanMove(context) || Selected < 0 || context.State!.chalk!.board[Selected] != "empty") return false;
            int index = Selected; Clear(); // Reserve only the UI choice; existing transport alone owns pending command identity.
            move = new ChalkMove { row = index / 5, column = index % 5 }; return true;
        }
    }
    public sealed class ChalkRecordedMove
    {
        public long Seat { get; }
        public int Row { get; }
        public int Column { get; }
        public string Mark { get; }
        internal ChalkRecordedMove(MatchReplayMovesItem move, long firstSeat)
        { Seat = move.seat; Row = (int)move.row; Column = (int)move.column; Mark = move.seat == firstSeat ? "x" : "o"; }
    }
    public sealed class ChalkReplayFrame
    {
        public int Number { get; }
        public ChalkRecordedMove? Move { get; }
        public IReadOnlyList<string> Board { get; }
        internal ChalkReplayFrame(int number, ChalkRecordedMove? move, string[] board)
        { Number = number; Move = move; Board = Array.AsReadOnly((string[])board.Clone()); }
    }
    public sealed class R1ChalkReplay
    {
        public IReadOnlyList<ChalkReplayFrame> Frames { get; }
        private R1ChalkReplay(ChalkReplayFrame[] frames) { Frames = Array.AsReadOnly(frames); }
        public static R1ChalkReplay Read(MatchReplay replay, string matchId)
        {
            if (replay == null || string.IsNullOrEmpty(matchId) || replay.match_id != matchId || replay.rules_version != WireContractPin.ChalkRules ||
                !ChalkTurnView.Terminal(replay.state) || replay.moves == null || replay.moves.Length > 25 ||
                replay.initial_state != null || replay.ticks == null || replay.ticks.Length != 0)
                throw new InvalidDataException("Повтор не соответствует этому завершённому матчу.");
            string[] board = Enumerable.Repeat("empty", 25).ToArray();
            var frames = new List<ChalkReplayFrame> { new ChalkReplayFrame(0, null, board) };
            long first = replay.moves.Length == 0 ? -1 : replay.moves[0]?.seat ?? -1;
            for (int index = 0; index < replay.moves.Length; index++)
            {
                MatchReplayMovesItem? move = replay.moves[index];
                if (move == null || move.seat < 0 || move.seat > 1 || move.row < 0 || move.row > 4 || move.column < 0 || move.column > 4 ||
                    (index > 0 && move.seat == replay.moves[index - 1].seat))
                    throw new InvalidDataException("В повторе нарушены координаты или порядок ходов.");
                int cell = (int)(move.row * 5 + move.column);
                if (board[cell] != "empty") throw new InvalidDataException("В повторе клетка занята повторно.");
                var recorded = new ChalkRecordedMove(move, first);
                board[cell] = recorded.Mark; frames.Add(new ChalkReplayFrame(index + 1, recorded, board));
            }
            // Approved empty start and first-player X only; no local winner/reward evaluation.
            return new R1ChalkReplay(frames.ToArray());
        }
    }
    public sealed class ChalkReplayCursor
    {
        public R1ChalkReplay? Replay { get; private set; }
        public int Index { get; private set; }
        public bool Playing { get; private set; }
        private double elapsed;
        public ChalkReplayFrame? Current => Replay?.Frames[Index];
        public void Load(R1ChalkReplay replay) { Replay = replay ?? throw new ArgumentNullException(nameof(replay)); Index = 0; Playing = false; elapsed = 0; }
        public void Pause() { Playing = false; elapsed = 0; }
        public void Clear() { Replay = null; Index = 0; Pause(); }
        public void Play()
        { if (Replay == null || Replay.Frames.Count < 2) return; if (Index == Replay.Frames.Count - 1) Index = 0; Playing = true; elapsed = 0; }
        public void Seek(int index)
        { if (Replay == null || index < 0 || index >= Replay.Frames.Count) throw new ArgumentOutOfRangeException(nameof(index)); Index = index; Pause(); }
        public bool Advance(double seconds)
        {
            if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds < 0) throw new ArgumentOutOfRangeException(nameof(seconds));
            if (!Playing || Replay == null) return false;
            int before = Index; elapsed += Math.Min(25, seconds);
            while (Index < Replay.Frames.Count - 1 && elapsed >= 1) { elapsed -= 1; Index++; }
            if (Index == Replay.Frames.Count - 1) Pause(); return before != Index;
        }
    }
}
