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
    /// <summary>Chalk-only affordances; all move/ready authority remains in existing TurnView/Selection.</summary>
    public sealed class ChalkLiveControls : MonoBehaviour
    {
        private Func<ChalkTurnContext>? current;
        private Func<bool>? busy;
        private Func<bool>? sameView;
        private ChalkSelection? selection;
        private ChalkBoardObservation? observation;
        private Button[] cells = Array.Empty<Button>();
        private Button? confirm, ready;
        private Text? status, clock, ownSign, boardNotice;
        public void Configure(Func<ChalkTurnContext> observe, Func<bool> isBusy, Func<bool> remainsInMatch, ChalkSelection chosen,
                              Button[] buttons, Button confirmation, Text stateLabel, Text clockLabel,
                              ChalkBoardObservation? boardObservation = null, Text? signLabel = null, Text? acceptedLabel = null)
        {
            current = observe; busy = isBusy; sameView = remainsInMatch; selection = chosen; cells = buttons;
            confirm = confirmation; status = stateLabel; clock = clockLabel;
            observation = boardObservation; ownSign = signLabel; boardNotice = acceptedLabel; Refresh();
        }
        private void LateUpdate() { Refresh(); }
        public void SetReady(Button button) { ready = button; Refresh(); }
        private void Refresh()
        {
            if (current == null || selection == null) return;
            ChalkTurnContext context = current(); selection.Observe(context);
            observation?.Observe(context, selection.Selected);
            bool enabled = busy?.Invoke() != true && ChalkTurnView.CanMove(context);
            ChalkView? board = context.State?.chalk;
            bool valid = ChalkTurnView.CurrentRecipient(context) && ChalkTurnView.ValidBoard(board);
            bool terminal = context.State != null && ChalkTurnView.Terminal(context.State.state);
            for (int i = 0; i < cells.Length; i++)
            {
                if (cells[i] == null) continue;
                string cell = valid ? board!.board[i] : "empty";
                bool winning = valid && terminal && cell != "empty" && board!.winning_line != null &&
                    board.winning_line.Any(point => point != null && point.row == i / 5 && point.column == i % 5);
                ChalkBoardPresentation.Paint(cells[i], cell, valid && selection.Selected == i,
                    valid && observation?.PendingCell == i, valid && observation?.LastConfirmed == i, winning);
                if (!valid) cells[i].GetComponentInChildren<Text>().text = "—";
                cells[i].interactable = enabled && cell == "empty";
            }
            if (confirm != null)
            {
                confirm.gameObject.SetActive(context.State?.state == "running" && !terminal);
                confirm.interactable = enabled && selection.Selected >= 0;
                confirm.GetComponentInChildren<Text>().text = context.Pending ? "ЖДЁМ ПОДТВЕРЖДЕНИЯ…" :
                    selection.Selected >= 0 ? "ПОСТАВИТЬ В " + Cell(selection.Selected) : "ВЫБЕРИ ПУСТУЮ КЛЕТКУ";
            }
            if (ready != null) ready.interactable = busy?.Invoke() != true && ChalkTurnView.CanReady(context);
            if (status != null) status.text = PlayerStatus(context);
            if (ownSign != null)
            {
                Seat? self = ChalkTurnView.CurrentRecipient(context) ?
                    context.State!.seats.FirstOrDefault(seat => seat.seat == context.State.self_seat) : null;
                ownSign.text = self?.role == "x" ? "ТЫ · × КРЕСТИК" : self?.role == "o" ? "ТЫ · ○ КРУГ" : "Твой знак уточняется";
            }
            if (boardNotice != null)
            {
                int last = observation?.LastConfirmed ?? -1;
                int pending = observation?.PendingCell ?? -1;
                boardNotice.text = selection.Selected >= 0 ? "Выбрана " + Cell(selection.Selected) + ". Нажми подтверждение." :
                    context.Pending ? pending >= 0 ? "Ход в " + Cell(pending) + " отправлен. Знак появится после ответа." :
                        "Ход отправлен. Ждём подтверждения." :
                    last >= 0 ? "Последний полученный ход: " + Cell(last) + "." : "На поле только подтверждённые знаки.";
            }
            if (clock != null)
            {
                long self = context.State?.self_seat ?? -1;
                clock.text = valid && self >= 0 && self < 2 ?
                    "ТЫ " + Time(board!.clocks_ms[(int)self]) + "   ·   СОПЕРНИК " + Time(board.clocks_ms[1 - (int)self]) +
                    (context.Connected && context.Fresh ? "" : "\nПоследние полученные данные") : "Время пока не получено";
            }
        }
        private static string Cell(int index) => (index / 5 + 1) + ":" + (index % 5 + 1);
        private static string Time(long milliseconds) =>
            (milliseconds / 60000).ToString(CultureInfo.InvariantCulture) + ":" +
            (milliseconds / 1000 % 60).ToString("00", CultureInfo.InvariantCulture);
        private static string PlayerStatus(ChalkTurnContext context)
        {
            MatchSnapshot? state = context.State;
            if (!ChalkTurnView.CurrentRecipient(context) || state == null) return "Ждём твою комнату";
            if (ChalkTurnView.Terminal(state.state)) return ChalkTurnView.Result(state);
            if (!context.Connected) return context.Pending ? "Нет связи. Отправленный ход ждёт ответа." : "Связь прервалась. Поле сохранено.";
            if (!context.Fresh) return "Связь восстановлена. Получаем текущее поле.";
            if (context.Pending) return "Ход отправлен. Ждём ответ.";
            if (state.state == "waiting" || state.state == "ready")
                return state.seats.First(seat => seat.seat == state.self_seat).ready ? "Ты готов. Ждём соперника." : "Подтверди, что готов играть.";
            if (!ChalkTurnView.ValidBoard(state.chalk) || state.result != null || state.state != "running") return "Уточняем состояние раунда";
            return ChalkTurnView.CanMove(context) ? "ТВОЙ ХОД" : "ХОД СОПЕРНИКА";
        }
        private void OnDisable()
        {
            if (sameView?.Invoke() != true) { selection?.Reset(); observation?.Reset(); }
            current = null; busy = null; sameView = null; selection = null; observation = null;
            cells = Array.Empty<Button>(); confirm = null; ready = null; status = null; clock = null; ownSign = null; boardNotice = null;
        }
    }
}
