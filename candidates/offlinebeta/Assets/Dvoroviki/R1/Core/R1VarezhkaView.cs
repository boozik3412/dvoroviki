#nullable enable
using System;
using System.Linq;
using Dvoroviki.R1.Wire;
namespace Dvoroviki.R1.Client
{
    public enum VarezhkaRole { Unknown, Waiting, Observer, Executor, Support, Terminal }
    public enum VarezhkaAction { Ready, Signal, Choose, Support }
    /// <summary>Transient UI observation only; no storage, clue copy, authority or pending-command ownership.</summary>
    public sealed class VarezhkaContext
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
        public VarezhkaContext(MatchSnapshot? state, object? connection, object? profile, string key, long generation,
                               bool connected, bool fresh, bool pending, bool matches)
        { State = state; Connection = connection; Profile = profile; ProfileKey = key; Generation = generation; Connected = connected; Fresh = fresh; Pending = pending; ProfileMatches = matches; }
    }
    /// <summary>Public match/role/step identity. Never holds the snapshot or private direction.</summary>
    public sealed class VarezhkaViewStamp
    {
        private readonly object? connection, profile;
        private readonly string matchId, profileKey, phase, role;
        private readonly long generation, revision, self, round, step, observer, executor;
        public VarezhkaViewStamp(VarezhkaContext context)
        {
            MatchSnapshot? state = context.State; VarezhkaView? game = state?.varezhka;
            connection = context.Connection; profile = context.Profile; matchId = state?.match_id ?? ""; profileKey = context.ProfileKey;
            phase = state?.state ?? ""; role = SelfRole(state);
            generation = context.Generation; revision = state?.revision ?? -1; self = state?.self_seat ?? -1;
            round = game?.round_index ?? -1; step = game?.step_index ?? -1; observer = game?.observer_seat ?? -1; executor = game?.executor_seat ?? -1;
        }
        public bool Matches(VarezhkaContext context)
        {
            MatchSnapshot? state = context.State; VarezhkaView? game = state?.varezhka;
            return VarezhkaViewRules.Recipient(context) && ReferenceEquals(connection, context.Connection) &&
                ReferenceEquals(profile, context.Profile) && matchId == state?.match_id && profileKey == context.ProfileKey &&
                generation == context.Generation && revision == state?.revision && self == state?.self_seat && phase == state?.state &&
                role == SelfRole(state) &&
                round == (game?.round_index ?? -1) && step == (game?.step_index ?? -1) &&
                observer == (game?.observer_seat ?? -1) && executor == (game?.executor_seat ?? -1);
        }
        private static string SelfRole(MatchSnapshot? state)
        {
            if (state == null || state.seats == null) return "";
            long self = state.self_seat;
            return state.seats.FirstOrDefault(seat => seat != null && seat.seat == self)?.role ?? "";
        }
    }
    public static class VarezhkaViewRules
    {
        public static bool Direction(string? value) => value == "left" || value == "center" || value == "right";
        public static bool Preset(string? value) => value == "thanks" || value == "good_luck" || value == "well_done";
        public static bool Terminal(string state) => state == "settled" || state == "cancelled" || state == "interrupted";
        public static bool Recipient(VarezhkaContext context)
        {
            MatchSnapshot? state = context.State;
            return state != null && state.mode == "varezhka" && state.revision >= 0 && !string.IsNullOrEmpty(state.match_id) &&
                context.Connection != null && context.Profile != null && context.ProfileMatches && !string.IsNullOrEmpty(context.ProfileKey) &&
                state.seats != null && state.seats.Length >= 1 && state.seats.Length <= 4 &&
                state.seats.All(seat => seat != null && seat.seat >= 0 && seat.seat <= 3) &&
                state.seats.Select(seat => seat.seat).Distinct().Count() == state.seats.Length &&
                state.seats.Count(seat => seat.seat == state.self_seat) == 1;
        }
        private static bool Current(VarezhkaContext context)
        {
            MatchSnapshot? state = context.State;
            return state != null && Recipient(context) && context.Connected && context.Fresh && !context.Pending &&
                state.seats.First(seat => seat.seat == state.self_seat).connected;
        }
        public static bool Running(VarezhkaContext context)
        {
            MatchSnapshot? state = context.State; VarezhkaView? game = state?.varezhka;
            return Current(context) && state != null && state.state == "running" && state.result == null &&
                state.seats.Length >= 2 && game != null && game.round_index >= 0 && game.round_index < 3 &&
                game.step_index >= 0 && game.step_index < 6 && game.round_remaining_ms > 0 && game.round_remaining_ms <= 30000 &&
                game.completed_crossings >= 0 && game.completed_crossings <= 3 && game.observer_seat != game.executor_seat &&
                state.seats.Any(seat => seat.seat == game.observer_seat) && state.seats.Any(seat => seat.seat == game.executor_seat);
        }
        public static VarezhkaRole Role(VarezhkaContext context)
        {
            MatchSnapshot? state = context.State;
            if (!Recipient(context) || state == null) return VarezhkaRole.Unknown;
            if (Terminal(state.state)) return VarezhkaRole.Terminal;
            if (state.state == "waiting" || state.state == "ready") return VarezhkaRole.Waiting;
            VarezhkaView? game = state.varezhka;
            if (!Running(context) || game == null) return VarezhkaRole.Unknown;
            string expected = state.self_seat == game.observer_seat ? "observer" :
                              state.self_seat == game.executor_seat ? "executor" : "support";
            string actual = state.seats.First(seat => seat.seat == state.self_seat).role;
            if (actual != expected) return VarezhkaRole.Unknown;
            return expected == "observer" ? VarezhkaRole.Observer : expected == "executor" ? VarezhkaRole.Executor : VarezhkaRole.Support;
        }
        public static string? ObserverClue(VarezhkaContext context, VarezhkaViewStamp stamp)
        {
            if (!stamp.Matches(context) || Role(context) != VarezhkaRole.Observer) return null;
            string? value = context.State?.private_clue?.direction;
            return Direction(value) ? value : null;
        }
        public static string? PublicDirection(VarezhkaContext context)
        {
            string? value = context.State?.varezhka?.last_message;
            return Running(context) && Direction(value) ? value : null;
        }
        public static string? PublicSupport(VarezhkaContext context)
        {
            string? value = context.State?.varezhka?.last_message;
            return Running(context) && Preset(value) ? value : null;
        }
        public static bool CanAct(VarezhkaContext context, VarezhkaViewStamp stamp, VarezhkaAction action, string value)
        {
            if (!stamp.Matches(context) || !Current(context)) return false;
            MatchSnapshot state = context.State!;
            if (action == VarezhkaAction.Ready)
                return (state.state == "waiting" || state.state == "ready") && state.result == null &&
                       !state.seats.First(seat => seat.seat == state.self_seat).ready && value.Length == 0;
            VarezhkaRole role = Role(context);
            if (action == VarezhkaAction.Signal) return role == VarezhkaRole.Observer && Direction(value) && ObserverClue(context, stamp) == value;
            // Existing server allows executor choice without last_message; do not add a new waiting rule.
            if (action == VarezhkaAction.Choose) return role == VarezhkaRole.Executor && Direction(value);
            // Role-specific UI: remaining participants send only the approved support presets.
            return action == VarezhkaAction.Support && role == VarezhkaRole.Support && Preset(value);
        }
        public static string Result(MatchSnapshot state)
        {
            if (state.state == "cancelled") return "Сессия отменена";
            if (state.state == "interrupted") return "Сессия прервана";
            if (state.state != "settled") return "Итог ещё не подтверждён";
            return state.result?.outcome switch { "success" => "Справились вместе", "incomplete" => "Поможем в следующий раз", _ => "Ожидаем подтверждённый итог сервера" };
        }
        public static string Status(VarezhkaContext context)
        {
            MatchSnapshot? state = context.State;
            if (!Recipient(context) || state == null) return "Ожидаем кооперативную комнату твоего профиля.";
            if (Terminal(state.state)) return Result(state);
            if (context.Pending) return "Подтверждаем исходное действие. Новую команду не отправляем.";
            if (!context.Connected) return "Связь прервана. Роли и время продолжаются на сервере; восстанови эту комнату.";
            if (!context.Fresh) return "Ждём новый снимок шага после подключения.";
            if (!state.seats.First(seat => seat.seat == state.self_seat).connected) return "Ждём подтверждения подключения участника.";
            if (state.result != null) return "Сервер уточняет стадию сессии.";
            if (Role(context) == VarezhkaRole.Waiting)
                return state.seats.First(seat => seat.seat == state.self_seat).ready ? "Ты готов. Ждём остальных участников." : "Готовы помочь? Подтверди готовность.";
            if (state.varezhka?.round_remaining_ms == 0) return "Сервер завершает переход. Ждём следующий шаг или итог.";
            return Role(context) switch {
                VarezhkaRole.Observer => Direction(state.private_clue?.direction) ? "Ты наблюдатель. Передай готовое сообщение по своей подсказке." : "Личная подсказка пока не получена. Ждём обновление шага.",
                VarezhkaRole.Executor => PublicDirection(context) == null ? "Ты исполнитель. Сообщение направления пока не получено; можно дождаться наблюдателя." : "Ты исполнитель. Проверь сообщение и выбери направление.",
                VarezhkaRole.Support => "Ты поддерживаешь команду. Можно отправить готовую добрую фразу.",
                _ => "Ждём подтверждённую роль и текущий шаг сервера."
            };
        }
    }
    /// <summary>Ephemeral view gate. Stores public identity/time barriers only, never the clue value.</summary>
    public sealed class VarezhkaPrivateViewGate
    {
        private VarezhkaViewStamp? stamp;
        private bool suspended, awaitSnapshot;
        private string pausedTime = "";
        private long pausedRevision = -1, pausedGeneration = -1;
        public VarezhkaPrivateViewGate(VarezhkaViewStamp view) { stamp = view; }
        public void Suspend(VarezhkaContext context)
        {
            suspended = true; awaitSnapshot = true;
            pausedTime = context.State?.server_time ?? ""; pausedRevision = context.State?.revision ?? -1; pausedGeneration = context.Generation;
        }
        public void Resume() { suspended = false; }
        public bool Active(VarezhkaContext context)
        {
            if (stamp == null || suspended || !stamp.Matches(context)) return false;
            if (awaitSnapshot)
            {
                if (context.Generation == pausedGeneration && context.State?.revision == pausedRevision && context.State?.server_time == pausedTime) return false;
                awaitSnapshot = false; pausedTime = ""; pausedRevision = pausedGeneration = -1;
            }
            return true;
        }
        public string? Read(VarezhkaContext context) => Active(context) && stamp != null ? VarezhkaViewRules.ObserverClue(context, stamp) : null;
        public void Close()
        { stamp = null; suspended = true; awaitSnapshot = true; pausedTime = ""; pausedRevision = pausedGeneration = -1; }
    }
}
