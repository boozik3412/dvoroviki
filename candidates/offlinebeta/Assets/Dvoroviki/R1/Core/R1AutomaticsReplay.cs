#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Dvoroviki.R1.Wire;
namespace Dvoroviki.R1.Client
{
    public static class R1AutomaticsMatchView
    {
        public static bool Terminal(string state) => state == "settled" || state == "cancelled" || state == "interrupted";
        public static string Stage(MatchSnapshot state, bool connected, bool fresh, bool pending)
        {
            if (Terminal(state.state)) return Result(state);
            if (!connected) return "Связь прервана. Показан последний снимок сервера.";
            if (!fresh) return "Ожидаем свежий снимок сервера.";
            if (pending) return "Ожидаем подтверждение исходной команды.";
            if (state.state == "running") return "Бой идёт · роботы действуют сами";
            Seat? self = state.seats?.FirstOrDefault(seat => seat.seat == state.self_seat);
            if (self == null) return "Состав участников ещё не подтверждён.";
            if (state.state == "waiting" || state.state == "ready")
                return self.ready ? "Ты готов. Ждём готовности второго игрока и старта сервера." : "Собери робота и проверь две карточки.";
            return "Ожидаем подтверждённую стадию сервера.";
        }
        public static string Result(MatchSnapshot state)
        {
            if (state.state == "cancelled") return "Бой отменён";
            if (state.state == "interrupted") return "Бой прерван";
            if (state.state != "settled") return "Результат ещё не подтверждён";
            return state.result?.outcome switch { "win" => "Победа", "loss" => "Хорошая попытка", "draw" => "Ничья", _ => "Ожидаем подтверждённый результат сервера" };
        }
        public static bool Editable(MatchSnapshot? state, bool connected, bool fresh, bool pending) =>
            state != null && state.mode == "automatics" && connected && fresh && !pending &&
            (state.state == "waiting" || state.state == "ready") && state.seats != null &&
            state.self_seat >= 0 && state.self_seat <= 1 && state.seats.Count(seat => seat.seat == state.self_seat) == 1 &&
            !state.seats.First(seat => seat.seat == state.self_seat).ready;
        public static bool ValidRobots(RobotState[]? robots) => robots != null && robots.Length == 2 &&
            robots.All(robot => robot != null && In(robot.hp, 0, 12) && In(robot.energy, 0, 6) && In(robot.x, 0, 6) && In(robot.y, 0, 4));
        internal static bool In(long value, long min, long max) => value >= min && value <= max;
    }
    /// <summary>Immutable projection of actual server samples, never combat simulation or reward authority.</summary>
    public sealed class AutomaticsReplayRobot
    {
        public long Hp { get; }
        public long Energy { get; }
        public long X { get; }
        public long Y { get; }
        public long SelectedCard { get; }
        public string? Action { get; }
        public string Reason { get; }
        public long Damage { get; }
        public long Blocked { get; }
        public long Repair { get; }
        public long Shield { get; }
        internal AutomaticsReplayRobot(RobotState state)
        { Hp = state.hp; Energy = state.energy; X = state.x; Y = state.y; SelectedCard = -1; Reason = ""; }
        internal AutomaticsReplayRobot(RobotTick tick)
        { Hp = tick.hp_after; Energy = tick.energy_after; X = tick.x; Y = tick.y; SelectedCard = tick.selected_card; Action = tick.action; Reason = tick.reason; Damage = tick.incoming_damage; Blocked = tick.blocked_damage; Repair = tick.repair; Shield = tick.shield; }
    }
    public sealed class AutomaticsReplayFrame
    {
        public long Tick { get; }
        public IReadOnlyList<AutomaticsReplayRobot> Robots { get; }
        internal AutomaticsReplayFrame(long tick, AutomaticsReplayRobot[] robots)
        { Tick = tick; Robots = Array.AsReadOnly(robots); }
    }
    public sealed class R1AutomaticsReplay
    {
        public IReadOnlyList<AutomaticsReplayFrame> Frames { get; }
        private R1AutomaticsReplay(AutomaticsReplayFrame[] frames) { Frames = Array.AsReadOnly(frames); }
        public static R1AutomaticsReplay Read(MatchReplay replay, string matchId)
        {
            if (replay == null || replay.match_id != matchId || string.IsNullOrEmpty(matchId) ||
                replay.rules_version != WireContractPin.AutomaticsRules || !R1AutomaticsMatchView.Terminal(replay.state) ||
                replay.ticks == null || replay.ticks.Length > 60) throw new InvalidDataException("Повтор не соответствует этому завершённому бою.");
            var frames = new List<AutomaticsReplayFrame>();
            long previous = 0;
            if (replay.initial_state != null)
            {
                if (replay.initial_state.tick != 0 || !R1AutomaticsMatchView.ValidRobots(replay.initial_state.robots))
                    throw new InvalidDataException("Начальный снимок повтора не подтверждён.");
                frames.Add(new AutomaticsReplayFrame(0, replay.initial_state.robots.Select(robot => new AutomaticsReplayRobot(robot)).ToArray()));
            }
            foreach (AutomaticsTick tick in replay.ticks)
            {
                if (tick == null || tick.tick != previous + 1 || tick.tick > 60 || tick.robots == null || tick.robots.Length != 2)
                    throw new InvalidDataException("В повторе нарушен порядок серверных тиков.");
                foreach (RobotTick robot in tick.robots)
                    if (robot == null || !R1AutomaticsMatchView.In(robot.hp_before, 0, 12) || !R1AutomaticsMatchView.In(robot.hp_after, 0, 12) ||
                        !R1AutomaticsMatchView.In(robot.refilled_energy, 0, 6) || !R1AutomaticsMatchView.In(robot.energy_after, 0, 6) ||
                        !R1AutomaticsMatchView.In(robot.x, 0, 6) || !R1AutomaticsMatchView.In(robot.y, 0, 4) ||
                        !R1AutomaticsMatchView.In(robot.selected_card, -1, 1) ||
                        (!R1AutomaticsProgram.Actions.Contains(robot.action) && robot.action != "wait") ||
                        robot.reason == null || robot.reason.Length > 64 ||
                        !R1AutomaticsMatchView.In(robot.shield, 0, 2) || !R1AutomaticsMatchView.In(robot.repair, 0, 2) ||
                        !R1AutomaticsMatchView.In(robot.incoming_damage, 0, 2) || !R1AutomaticsMatchView.In(robot.blocked_damage, 0, 2))
                        throw new InvalidDataException("В повторе есть некорректные данные робота.");
                frames.Add(new AutomaticsReplayFrame(tick.tick, tick.robots.Select(robot => new AutomaticsReplayRobot(robot)).ToArray()));
                previous = tick.tick;
            }
            if (frames.Count == 0) throw new InvalidDataException("Сервер не предоставил тики или начальный снимок. Повтор пока недоступен.");
            return new R1AutomaticsReplay(frames.ToArray());
        }
    }
    public sealed class AutomaticsReplayCursor
    {
        public R1AutomaticsReplay? Replay { get; private set; }
        public int Index { get; private set; }
        public bool Playing { get; private set; }
        private double elapsed;
        public AutomaticsReplayFrame? Current => Replay?.Frames[Index];
        public void Load(R1AutomaticsReplay replay) { Replay = replay ?? throw new ArgumentNullException(nameof(replay)); Index = 0; Playing = false; elapsed = 0; }
        public void Clear() { Replay = null; Index = 0; Playing = false; elapsed = 0; }
        public void Pause() { Playing = false; elapsed = 0; }
        public void Play()
        {
            if (Replay == null || Replay.Frames.Count < 2) return;
            if (Index == Replay.Frames.Count - 1) Index = 0;
            Playing = true; elapsed = 0;
        }
        public void Seek(int index)
        {
            if (Replay == null || index < 0 || index >= Replay.Frames.Count) throw new ArgumentOutOfRangeException(nameof(index));
            Index = index; Pause();
        }
        public bool Advance(double seconds)
        {
            if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds < 0) throw new ArgumentOutOfRangeException(nameof(seconds));
            if (!Playing || Replay == null) return false;
            int before = Index; elapsed += Math.Min(seconds, 30);
            while (Index < Replay.Frames.Count - 1 && elapsed >= .5)
            { elapsed -= .5; Index++; }
            if (Index == Replay.Frames.Count - 1) Pause();
            return before != Index;
        }
    }
}
