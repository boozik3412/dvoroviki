#nullable enable
using System;
using System.Globalization;
using System.Linq;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.Wire;
using UnityEngine;
using UnityEngine.UI;
namespace Dvoroviki.R1.Presentation
{
    public sealed class VarezhkaControlBinding
    {
        public Button Button { get; }
        public VarezhkaAction Action { get; }
        public string Value { get; }
        public VarezhkaControlBinding(Button button, VarezhkaAction action, string value)
        { Button = button; Action = action; Value = value; }
    }
    /// <summary>Only volatile current-view Text may contain the private clue; no clue cache, storage or logging.</summary>
    public sealed class VarezhkaLiveControls : MonoBehaviour
    {
        private Func<VarezhkaContext>? current;
        private Func<bool>? busy;
        private VarezhkaViewStamp? stamp;
        private VarezhkaPrivateViewGate? gate;
        private VarezhkaControlBinding[] bindings = Array.Empty<VarezhkaControlBinding>();
        private Text? status, role, step, progress, clock, message, clue;
        private Text? actionHint;
        private Image[] progressCells = Array.Empty<Image>();
        private Text[] roster = Array.Empty<Text>();
        private long[] rosterSeats = Array.Empty<long>();
        public void Configure(Func<VarezhkaContext> observe, Func<bool> isBusy, VarezhkaViewStamp view,
                              VarezhkaPrivateViewGate privateGate, VarezhkaControlBinding[] buttons,
                              Text statusLabel, Text roleLabel, Text stepLabel, Text progressLabel, Text clockLabel, Text messageLabel, Text privateLabel,
                              Text? actionLabel = null, Image[]? stepCells = null, Text[]? rosterLabels = null, long[]? seatNumbers = null)
        {
            current = observe; busy = isBusy; stamp = view; gate = privateGate; bindings = buttons;
            status = statusLabel; role = roleLabel; step = stepLabel; progress = progressLabel; clock = clockLabel; message = messageLabel; clue = privateLabel;
            actionHint = actionLabel; progressCells = stepCells ?? Array.Empty<Image>();
            roster = rosterLabels ?? Array.Empty<Text>(); rosterSeats = seatNumbers ?? Array.Empty<long>();
            Refresh();
        }
        private void ClearPrivate()
        { if (clue != null) { clue.text = ""; clue.gameObject.SetActive(false); } }
        private void LateUpdate() { Refresh(); }
        private void Refresh()
        {
            if (current == null || gate == null || stamp == null) { ClearPrivate(); return; }
            VarezhkaContext context = current(); MatchSnapshot? state = context.State; VarezhkaRole currentRole = VarezhkaViewRules.Role(context);
            string? direction = gate.Read(context);
            // Clear an invalidated clue before changing any role/step labels.
            if (direction == null) ClearPrivate();
            else if (clue != null)
            {
                clue.text = "ТВОЯ ЛИЧНАЯ ПОДСКАЗКА\n" + Caption(direction);
                clue.gameObject.SetActive(true);
            }
            bool active = gate.Active(context), own = VarezhkaViewRules.Recipient(context);
            if (status != null) status.text = PlayerStatus(context, active, currentRole, direction != null);
            if (role != null) role.text = currentRole == VarezhkaRole.Waiting ? "СОБИРАЕМ КОМАНДУ" :
                currentRole == VarezhkaRole.Terminal ? "СПАСИБО КОМАНДЕ" : "ТЫ — " + RoleName(currentRole).ToUpperInvariant();
            if (actionHint != null) actionHint.text = ActionHint(context, active, currentRole, direction != null);
            VarezhkaView? game = own ? state?.varezhka : null;
            bool counters = game != null && game.round_index >= 0 && game.round_index < 3 && game.step_index >= 0 && game.step_index <= 6 &&
                            game.completed_crossings >= 0 && game.completed_crossings <= 3;
            if (step != null)
                step.text = counters && game != null ? "ПЕРЕХОД " + (game.round_index + 1) + "/3 · " +
                    (game.step_index == 6 ? "6/6 шагов завершено" : "ШАГ " + (game.step_index + 1) + "/6") +
                    "\nПройдено переходов: " + game.completed_crossings + "/3" : "Ждём текущую часть пути.";
            if (progress != null)
            {
                long currentStep = counters && game != null ? game.step_index : -1;
                progress.text = currentStep < 0 ? "ПУТЬ · 6 ШАГОВ" : "ПРОЙДЕНО " + currentStep + " ИЗ 6 ШАГОВ";
            }
            for (int i = 0; i < progressCells.Length; i++)
            {
                if (progressCells[i] == null) continue;
                long currentStep = counters && game != null ? game.step_index : -1;
                progressCells[i].color = currentStep >= 0 && i < currentStep ? new Color32(45, 116, 83, 255) :
                    i == currentStep ? new Color32(37, 120, 173, 255) : new Color32(24, 53, 82, 255);
            }
            for (int i = 0; i < Math.Min(roster.Length, rosterSeats.Length); i++)
            {
                if (roster[i] == null) continue;
                long seatNumber = rosterSeats[i];
                Seat? seat = own ? state!.seats.FirstOrDefault(item => item.seat == seatNumber) : null;
                roster[i].text = seat == null ? "Уточняем состав" :
                    (seatNumber == state!.self_seat ? "ТЫ" : "ИГРОК " + (seatNumber + 1)) + "\n" +
                    RosterRole(seat.role) + "\n" + (!seat.connected ? "Нет связи" :
                        state.state == "waiting" || state.state == "ready" ? seat.ready ? "Готов" : "Готовится" : "На связи");
            }
            if (clock != null) clock.text = game != null && game.round_remaining_ms >= 0 && game.round_remaining_ms <= 30000 ?
                "Осталось " + (game.round_remaining_ms / 1000.0).ToString("0.0", CultureInfo.InvariantCulture) + " с" +
                (context.Connected && context.Fresh ? "" : " · последние данные") : "Время пока не получено";
            string? publicDirection = VarezhkaViewRules.PublicDirection(context);
            string? support = VarezhkaViewRules.PublicSupport(context);
            if (message != null) message.text = currentRole == VarezhkaRole.Terminal ? "Общий итог — ниже." : !active ? "Ждём сообщение текущего шага." :
                publicDirection != null ? "СООБЩЕНИЕ НАБЛЮДАТЕЛЯ\n" + Caption(publicDirection) :
                support != null ? "КОМАНДА ПОДДЕРЖИВАЕТ\n" + Caption(support) : "Наблюдатель пока не передал направление.";
            foreach (VarezhkaControlBinding binding in bindings)
            {
                if (binding.Button == null) continue;
                bool visible = binding.Action == VarezhkaAction.Ready ? currentRole == VarezhkaRole.Waiting :
                    binding.Action == VarezhkaAction.Signal ? currentRole == VarezhkaRole.Observer :
                    binding.Action == VarezhkaAction.Choose ? currentRole == VarezhkaRole.Executor : currentRole == VarezhkaRole.Support;
                binding.Button.gameObject.SetActive(visible);
                if (binding.Action == VarezhkaAction.Ready && own)
                    binding.Button.GetComponentInChildren<Text>().text = state!.seats.First(item => item.seat == state.self_seat).ready ? "ТЫ ГОТОВ" : "Я ГОТОВ ПОМОЧЬ";
                binding.Button.interactable = visible && active && busy?.Invoke() != true && VarezhkaViewRules.CanAct(context, stamp, binding.Action, binding.Value);
            }
        }
        private static string PlayerStatus(VarezhkaContext context, bool active, VarezhkaRole role, bool hasClue)
        {
            MatchSnapshot? state = context.State;
            if (!VarezhkaViewRules.Recipient(context) || state == null) return "Ждём твою команду";
            if (VarezhkaViewRules.Terminal(state.state)) return VarezhkaViewRules.Result(state);
            if (!context.Connected) return "Связь прервалась. Вернись в эту команду.";
            if (!context.Fresh) return "Связь восстановлена. Получаем текущий шаг.";
            if (context.Pending) return "Действие отправлено. Ждём ответ.";
            if (!active) return "Уточняем текущий шаг. Прежняя подсказка скрыта.";
            if (role == VarezhkaRole.Waiting)
                return state.seats.First(item => item.seat == state.self_seat).ready ? "Ты готов. Ждём остальных." : "Поможем вместе? Подтверди готовность.";
            if (state.varezhka?.round_remaining_ms == 0) return "Переход закончился. Ждём продолжение.";
            return role == VarezhkaRole.Observer && !hasClue ? "Ждём твою личную подсказку" :
                role == VarezhkaRole.Unknown ? "Уточняем твою роль" : "ДЕЙСТВУЕМ ВМЕСТЕ";
        }
        private static string ActionHint(VarezhkaContext context, bool active, VarezhkaRole role, bool hasClue)
        {
            if (!active || !context.Connected || !context.Fresh) return "Действия появятся после обновления";
            if (context.Pending) return "Ждём подтверждение твоего действия";
            return role switch
            {
                VarezhkaRole.Observer => hasClue ? "Передай направление исполнителю" : "Подсказка появится здесь",
                VarezhkaRole.Executor => "Выбери направление. Можно дождаться наблюдателя.",
                VarezhkaRole.Support => "Поддержи команду доброй фразой",
                VarezhkaRole.Waiting => "Твоя задача начнётся, когда команда будет готова",
                VarezhkaRole.Terminal => "Вы помогали друг другу",
                _ => "Ждём текущую задачу"
            };
        }
        private static string RosterRole(string role) => role switch
        { "observer" => "Наблюдатель", "executor" => "Исполнитель", "support" => "Поддержка", _ => "Подготовка" };
        public static string RoleName(VarezhkaRole value) => value switch
        { VarezhkaRole.Observer => "наблюдатель", VarezhkaRole.Executor => "исполнитель", VarezhkaRole.Support => "поддержка", VarezhkaRole.Waiting => "подготовка", VarezhkaRole.Terminal => "сессия завершена", _ => "уточняется сервером" };
        private static string Caption(string value) => value switch
        { "left" => "Слева", "center" => "Центр", "right" => "Справа", "thanks" => "Спасибо!", "good_luck" => "Удачи!", "well_done" => "Здорово!", _ => "Сообщение не распознано" };
        private void OnApplicationPause(bool paused)
        {
            ClearPrivate();
            if (gate == null || current == null) return;
            if (paused) gate.Suspend(current()); else gate.Resume();
            Refresh();
        }
        private void OnDisable()
        {
            ClearPrivate(); gate?.Close(); gate = null; stamp = null; current = null; busy = null;
            bindings = Array.Empty<VarezhkaControlBinding>();
            status = null; role = null; step = null; progress = null; clock = null; message = null; clue = null;
            actionHint = null; progressCells = Array.Empty<Image>(); roster = Array.Empty<Text>(); rosterSeats = Array.Empty<long>();
        }
        private void OnDestroy() { gate?.Close(); }
    }
}
