#nullable enable
using System;
using System.Linq;
using System.Threading.Tasks;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.Wire;
using UnityEngine;
using UnityEngine.UI;
namespace Dvoroviki.R1.Presentation
{
    public sealed partial class R1Panel
    {
        private readonly ChalkSelection chalkSelection = new ChalkSelection();
        private ChalkTurnContext CurrentChalk()
        {
            R1MatchConnection? connection = match;
            bool recipient = connection != null && credentials != null && local != null &&
                connection.ProfileKey == credentials.ProfileKey && local.ProfileKey == credentials.ProfileKey;
            return new ChalkTurnContext(connection?.Projection.Current, connection, local, connection?.ProfileKey ?? "",
                connection?.Projection.Generation ?? -1, connection?.Connected == true, connection?.HasFreshSnapshot == true,
                connection?.CommandPending == true, recipient);
        }
        private void ShowChalkMatchScene(MatchSnapshot state)
        {
            bool terminal = ChalkTurnView.Terminal(state.state);
            ArenaBegin(terminal ? "Меловая дуэль · итог" : "МЕЛОВАЯ ДУЭЛЬ", terminal ? "chalk-result" : "chalk-round", "match");
            ChalkTurnContext context = CurrentChalk(); chalkSelection.Observe(context);
            if (!ChalkTurnView.CurrentRecipient(context))
            {
                chalkBoardObservation.Reset();
                Paragraph("Ждём комнату твоего профиля.");
                ActionButton("ChalkBack", "К играм", () => Show("network")); return;
            }
            RectTransform hud = ArenaCard("ChalkRoundHud");
            ArenaText("Room", hud, "КОМНАТА " + (local!.RestoreMatch()?.room_code ?? "—") + " · СОБЕРИ ЧЕТЫРЕ В РЯД", 12, true);
            Text sign = ArenaText("ChalkOwnSign", hud, "Твой знак уточняется", 20, true);
            Text stage = ArenaText("ChalkTurn", hud, "", 18, true);
            matchClock = ArenaText("ChalkClocks", hud, "", 15);
            if (!context.Connected)
                ArenaPrimary("Reconnect", "ВЕРНУТЬСЯ В ЭТОТ РАУНД", () => Run(async () =>
                { await match!.ConnectAsync(lifetime.Token); feedback = "Связь восстановлена. Ждём текущее поле."; ShowMatch(); }));
            RectTransform seats = ArenaRow("ChalkPlayers", content!);
            foreach (Seat seat in state.seats ?? Array.Empty<Seat>())
            {
                Text text = ArenaText("Seat" + seat.seat, seats,
                    (seat.seat == state.self_seat ? "ТЫ" : "СОПЕРНИК") + "\n" +
                    (seat.connected ? terminal ? "Раунд завершён" : seat.ready ? "Готов" : "Подготовка" : "Нет связи"), 13, true);
                text.gameObject.GetComponent<LayoutElement>().flexibleWidth = 1;
            }
            Button[] cells = ArenaChalkBoard(ChooseChalkCell);
            Text boardNotice = ArenaText("ChalkMoveState", content!, "", 14);
            Button confirm = ArenaPrimary("ConfirmNetworkMove", "ПОДТВЕРДИТЬ ХОД", ConfirmChalkCell);
            var controls = cells[0].transform.parent.gameObject.AddComponent<ChalkLiveControls>();
            controls.Configure(CurrentChalk, () => busy, () => IsOpen && page == "match" && match?.Projection.Current?.mode == "chalk",
                chalkSelection, cells, confirm, stage, matchClock, chalkBoardObservation, sign, boardNotice);
            if (ChalkTurnView.CanReady(context))
                controls.SetReady(ArenaPrimary("Ready", "Я ГОТОВ ИГРАТЬ", () => Run(async () =>
                {
                    if (!ChalkTurnView.CanReady(CurrentChalk())) throw new R1ApiException("stale_revision", 409);
                    await SendPreparation("ready", new Empty());
                })));
            ArenaText("ChalkLegend", content!, "✓ — выбор    … — ждём ответ\nСветлая рамка — последний полученный ход", 12);
            if (terminal) ShowChalkResultActions(state);
            ActionButton("LeaveNetwork", "В штаб", Close);
        }
        private void ChooseChalkCell(int index)
        {
            if (busy) return;
            if (!chalkSelection.Select(CurrentChalk(), index))
                feedback = ChalkTurnView.Status(CurrentChalk());
            ShowMatch();
        }
        private void ConfirmChalkCell()
        {
            Run(async () =>
            {
                if (!chalkSelection.Consume(CurrentChalk(), out ChalkMove? move))
                    throw new R1ApiException("stale_revision", 409);
                // Existing transport alone creates/persists command_id and exact pending bytes.
                await SendMatchAction("chalk.move", move!);
                ShowMatch();
            });
        }
        private bool CurrentChalkResponse(R1MatchConnection connection, object profileContext, long generation, string originPage, string matchId)
            => IsOpen && ReferenceEquals(match, connection) && ReferenceEquals(local, profileContext) &&
               channelFlow.IsCurrent(generation) && page == originPage &&
               connection.Projection.Current?.match_id == matchId && ChalkTurnView.CurrentRecipient(CurrentChalk());
        private void RequireCurrentChalkResult(MatchSnapshot state)
        {
            ChalkTurnContext context = CurrentChalk();
            MatchSnapshot? current = context.State;
            if (current == null || !ChalkTurnView.CurrentRecipient(context) || current.match_id != state.match_id ||
                !ChalkTurnView.Terminal(current.state)) throw new R1ApiException("stale_revision", 409);
        }
        private void ShowChalkResultActions(MatchSnapshot state)
        {
            RectTransform summary = ArenaCard("ChalkResult");
            ArenaText("TerminalResult", summary, ChalkTurnView.Result(state), 22, true);
            ArenaText("AwardState", summary, ArenaAwardState(state.result?.reward_state ?? ""), 15);
            if (state.result?.receipt_id != null)
            {
                string id = state.result.receipt_id;
                ActionButton("MatchReceipt", "Посмотреть награду", () => Run(async () =>
                {
                    RequireCurrentChalkResult(state);
                    R1MatchConnection connection = match!; object profileContext = local!; long generation = channelFlow.Generation; string originPage = page;
                    Receipt receipt = await api!.GetAsync<Receipt>("/v1/receipts/" + id, credentials, lifetime.Token);
                    if (!CurrentChalkResponse(connection, profileContext, generation, originPage, state.match_id)) return;
                    if (receipt.receipt_id != id) throw new R1ApiException("protocol_error", 0);
                    await RefreshProfile();
                    if (!CurrentChalkResponse(connection, profileContext, generation, originPage, state.match_id)) return;
                    page = "chalk-receipt"; Begin("Награда Меловой дуэли");
                    ArenaReceipt(receipt);
                    ActionButton("ReceiptReturn", "К результату", ShowMatch);
                }));
            }
            else Paragraph("Данные о начислении пока не получены. Можно посмотреть раунд и вернуться к итогу.", 14);
            ActionButton("MatchReplay", "Наглядный повтор ходов", () => Run(async () =>
            {
                RequireCurrentChalkResult(state);
                R1MatchConnection connection = match!; object profileContext = local!; long generation = channelFlow.Generation; string originPage = page;
                MatchReplay replay = await api!.GetAsync<MatchReplay>("/v1/matches/" + state.match_id + "/replay", credentials, lifetime.Token);
                if (!CurrentChalkResponse(connection, profileContext, generation, originPage, state.match_id)) return;
                ShowChalkReplay(R1ChalkReplay.Read(replay, state.match_id), state.self_seat, ChalkTurnView.Result(state));
            }));
            ActionButton("NetworkAgain", "К следующей игре", () => Run(async () =>
            {
                RequireCurrentChalkResult(state);
                R1MatchConnection connection = match!; object profileContext = local!; long generation = channelFlow.Generation;
                await connection.DisconnectAsync(); connection.Dispose();
                if (!ReferenceEquals(match, connection) || !ReferenceEquals(local, profileContext) || !channelFlow.IsCurrent(generation)) return;
                chalkSelection.Reset(); match = null; await RefreshProfile();
                if (match == null && ReferenceEquals(local, profileContext) && channelFlow.IsCurrent(generation)) ShowNetwork();
            }));
        }
        private void ShowChalkReplay(R1ChalkReplay replay, long self, string serverResult)
        {
            page = "chalk-replay"; Begin("Повтор Меловой дуэли");
            RectTransform hud = ArenaCard("ChalkReplayHud");
            ArenaText("ReplayResult", hud, serverResult, 20, true);
            Text frame = ArenaText("ReplayFrame", hud, "Начальное поле", 16);
            ArenaText("ReplayInfo", hud, "Записанные ходы. Просмотр не меняет итог и награду.", 13);
            Button[] cells = ArenaChalkBoard(index => { });
            foreach (Button cell in cells) { cell.interactable = false; visibleButtons.Remove(cell); }
            var controls = cells[0].transform.parent.gameObject.AddComponent<ChalkReplayControls>();
            RectTransform row = ArenaRow("ChalkReplayActions", content!);
            Button previous = ArenaRowButton("ReplayPrevious", row, "←\nНазад", controls.Previous, true);
            Button play = ArenaRowButton("ReplayPlayPause", row, "СМОТРЕТЬ", controls.Toggle, true);
            Button next = ArenaRowButton("ReplayNext", row, "Вперёд\n→", controls.Next, true);
            Text move = ArenaText("ReplayMove", content!, "", 16);
            controls.Configure(replay, self, cells, play, previous, next, frame, move);
            ActionButton("ReplayHistory", "Все ходы по порядку", () => ShowChalkHistory(replay, self, serverResult));
            ActionButton("ReplayReturn", "К результату", ShowMatch);
        }
        private void ShowChalkHistory(R1ChalkReplay replay, long self, string serverResult)
        {
            page = "chalk-replay-history"; Begin("Все ходы раунда");
            Paragraph(serverResult, 18);
            foreach (ChalkReplayFrame frame in replay.Frames)
                Paragraph("Ход " + frame.Number + " · " + ChalkReplayControls.Describe(frame, self), 15);
            ActionButton("ReplayBoard", "К полю повтора", () => ShowChalkReplay(replay, self, serverResult));
            ActionButton("ReplayReturn", "К результату", ShowMatch);
        }
    }
}
