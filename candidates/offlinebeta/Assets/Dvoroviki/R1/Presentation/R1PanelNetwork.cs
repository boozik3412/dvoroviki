#nullable enable
using System;
using System.Linq;
using System.Threading.Tasks;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.Wire;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UI;
namespace Dvoroviki.R1.Presentation
{
    public sealed partial class R1Panel
    {
        private int selectedCell = -1;
        private Text? matchClock;
        private string matchStructure = string.Empty;
        private AutomaticsBlueprint autoDraft = R1AutomaticsProgram.Default();
        private R1MatchJoinSession? join;
        private R1MatchJoinSession JoinJournal => join ??= new R1MatchJoinSession(local!, api!, codec!);
        private void ShowNetwork() { ShowLobbyNetwork(); }
        private async Task JoinMatch(LobbyEntry entry,Func<bool> originalView)
        {
            if(!originalView())throw new SocialContextExpiredException();
            SocialRequest request=CaptureSocialRequest();
            R1MatchJoinSession journal=JoinJournal;
            request.Require();
            if(journal.HasPending){ShowNetwork();return;}
            ProfileState state=await RefreshSocialProfile(request);request.Require();
            if(!ReferenceEquals(join,journal)||journal.HasPending){ShowNetwork();return;}
            MatchReference reference;
            try
            {
                reference=await journal.Begin(new MatchJoin{
                    command_id=Guid.NewGuid().ToString("D"),expected_revision=state.revision,mode=entry.Selection.Mode,
                    participants=entry.Selection.Participants,rules_version=entry.RulesVersion,room_code=entry.RoomCode
                },request.Credentials,request.Token);
            }
            catch{request.Require();throw;}
            request.Require();
            try{await OpenConnection(reference);}catch{request.Require();throw;}request.Require();
            lobbyRoomInput="";Show("match");
        }
        private async Task OpenConnection(MatchReference reference)
        {
            if (match != null) { await match.DisconnectAsync(); match.Dispose(); }
            match = new R1MatchConnection(api!, codec!, credentials!, reference, local); await match.ConnectAsync(lifetime.Token);
            var saved = local!.ReadFeatureRecord("automatics-c05") ?? local.ReadFeatureRecord("automatics-c03");
            if (saved != null && (saved["schema"]?.Value<int>() != 1 || saved["rules_version"]?.Value<string>() != WireContractPin.AutomaticsRules)) throw new System.IO.InvalidDataException("Unknown program draft retained, not reset.");
            autoDraft = saved?["blueprint"]?.ToObject<AutomaticsBlueprint>() ?? R1AutomaticsProgram.Default();
            // Preserve an invalid draft exactly: constructor feedback explains repairs; opening never rewrites cards or queued commands.
        }
        private void ShowMatch()
        {
            if (match?.Projection.Current?.mode == "automatics") { ShowAutoMatchScene(match.Projection.Current); return; }
            if (match?.Projection.Current?.mode == "chalk") { ShowChalkMatchScene(match.Projection.Current); return; }
            if (match?.Projection.Current?.mode == "varezhka") { ShowVarezhkaMatchScene(match.Projection.Current); return; }
            page = "match"; Begin("Сетевая игра", false);
            if (match == null) { Paragraph("Матч пока не выбран."); ActionButton("NetworkBack", "К выбору игры", () => Show("network")); return; }
            MatchSnapshot? state = match.Projection.Current;
            Paragraph("Комната: " + (local!.RestoreMatch()?.room_code ?? "—"));
            if (!match.Connected) ActionButton("Reconnect", "Восстановить связь с этой комнатой", () => Run(async () => { await match.ConnectAsync(lifetime.Token); feedback = "Ожидаем новый снимок сервера."; }));
            if (state == null) { Paragraph("Ожидаем подтверждённое состояние сервера…"); return; }
            if (match.Projection.IsTerminal || state.result != null)
            {
                Begin("Игра завершена");
                Paragraph(state.result == null ? StateCaption(state.state) : "Итог: " + OutcomeCaption(state.result.outcome), 22).name = "TerminalResult";
                Paragraph("Серверное основание: " + (state.result?.reason ?? state.state), 14);
                if (state.result?.receipt_id != null)
                {
                    string receiptId = state.result.receipt_id;
                    ActionButton("MatchReceipt", "Показать подтверждённую награду", () => Run(async () =>
                    {
                        Receipt receipt = await api!.GetAsync<Receipt>("/v1/receipts/" + receiptId, credentials, lifetime.Token);
                        if (receipt.receipt_id != receiptId) throw new R1ApiException("protocol_error", 0);
                        await RefreshProfile(); Begin("Квитанция матча");
                        Paragraph("XP: +" + receipt.xp_delta + " · Искры: +" + receipt.sparks_delta + " · " + receipt.reward_state);
                        Paragraph("Награда распределена сервером. Повторный просмотр не начисляет её снова.", 14);
                        ActionButton("ReceiptReturn", "К результату", ShowMatch);
                    }));
                }
                else Paragraph("Начисления нет. Ничья, поражение, прерывание или исчерпанная квота не создают обещанных 30 XP.", 14);
                ActionButton("MatchReplay", "Повтор подтверждённых действий", () => Run(async () =>
                {
                    MatchReplay replay = await api!.GetAsync<MatchReplay>("/v1/matches/" + state.match_id + "/replay", credentials, lifetime.Token);
                    Begin("Повтор · серверная история"); Paragraph("Версия: " + replay.rules_version + " · тиков: " + replay.ticks.Length + " · ходов: " + replay.moves.Length);
                    foreach (AutomaticsTick tick in replay.ticks) Paragraph("Тик " + tick.tick + ": " + string.Join(" / ", tick.robots.Select(robot => robot.action + " · HP " + robot.hp_after + " · E " + robot.energy_after)), 14);
                    ActionButton("ReplayReturn", "К результату", ShowMatch);
                }));
                ActionButton("NetworkAgain", "К выбору следующей игры", () => Run(async () => { await match.DisconnectAsync(); match.Dispose(); match = null; await RefreshProfile(); ShowNetwork(); }));
                ActionButton("LeaveNetwork", "В штаб", Close); Canvas.ForceUpdateCanvases(); scroll!.verticalNormalizedPosition = 1; return;
            }
            Paragraph((state.mode == "automatics" ? "Автоматика" : state.mode == "chalk" ? "Меловая дуэль" : "Операция Варежка") + " · " + StateCaption(state.state));
            foreach (Seat seat in state.seats) Paragraph(seat.alias + (seat.seat == state.self_seat ? " · ты" : "") + (seat.connected ? " · на связи" : " · связь прервана") + (seat.ready ? " · готов" : ""), 14);
            Seat self = state.seats.Single(x => x.seat == state.self_seat);
            bool preparing = state.state == "waiting" || state.state == "ready";

            if (preparing && !self.ready && (state.mode != "automatics" || state.automatics?.self_blueprint != null))
                ActionButton("Ready", "Готов играть", () => Run(() => SendPreparation("ready", new Empty())));
            if (state.chalk != null)
            {
                ChalkView board = state.chalk; matchClock = Paragraph("Часы сервера: " + string.Join(" / ", board.clocks_ms.Select(x => x / 1000 + " с")));
                if (state.state == "running") Paragraph(board.current_seat == state.self_seat ? "Твой ход" : "Ход соперника");
                Grid(5, index => board.board[index] == "empty" ? (index == selectedCell ? "•" : "") : board.board[index].ToUpperInvariant(), index =>
                { if (board.board[index] == "empty" && board.current_seat == state.self_seat && state.state == "running") { selectedCell = index; ShowMatch(); } });
                if (state.state == "running") ActionButton("ConfirmNetworkMove", match.CommandPending ? "Ждём подтверждения…" : "Подтвердить выбранную клетку", () =>
                {
                    if (selectedCell < 0) { notice!.text = "Сначала выбери пустую клетку."; return; }
                    int index = selectedCell; selectedCell = -1; Run(() => SendMatchAction("chalk.move", new ChalkMove { row = index / 5, column = index % 5 }));
                });
            }
            if (state.varezhka != null)
            {
                VarezhkaView game = state.varezhka;
                Paragraph("Переход " + Math.Min(3, Math.Max(1, game.round_index + 1)) + "/3 · шаг " + Math.Min(6, Math.Max(1, game.step_index + 1)) + "/6 · " + Math.Max(0, game.round_remaining_ms / 1000) + " с");
                Paragraph("Сообщение: " + DirectionCaption(game.last_message));
                if (state.private_clue != null) Paragraph("Только твоя подсказка: " + DirectionCaption(state.private_clue.direction));
                if (state.state == "running" && (game.observer_seat == state.self_seat || game.executor_seat == state.self_seat))
                {
                    bool observer = game.observer_seat == state.self_seat; Paragraph(observer ? "Передай готовую подсказку." : "Дождись подсказки и выбери направление.");
                    foreach (string direction in new[] { "left", "center", "right" }) { string chosen = direction; ActionButton("Direction-" + direction, DirectionCaption(direction), () => Run(() => SendMatchAction(observer ? "varezhka.signal" : "varezhka.choose", new Direction { direction = chosen }))); }
                }
                foreach (string support in state.state == "running" ? new[] { "thanks", "good_luck", "well_done" } : Array.Empty<string>()) { string chosen = support; ActionButton("Support-" + support, DirectionCaption(support), () => Run(() => SendMatchAction("support", new Preset { preset = chosen }))); }
            }
            ActionButton("LeaveNetwork", "В штаб", Close);
        }
        private async Task SendPreparation(string action, IMatchPayload payload)
        {
            // Simultaneous preparations can race at one optimistic revision.
            // A new identity is safe only after an explicit non-commit stale ACK.
            // Unknown/pending sends remain byte-exact in the protected journal.
            // Both clients may submit and ready at the same time (four revisions).
            // Retry only explicit non-commit stale replies, with seat-separated backoff.
            const int maximumAttempts = 4;
            for (int attempt = 0; attempt < maximumAttempts; attempt++)
            {
                LastErrorCode = string.Empty;
                await SendMatchAction(action, payload);
                string id = match!.LastIssuedCommandId ?? throw new R1ApiException("completion_unknown", 0);
                var wait = System.Diagnostics.Stopwatch.StartNew();
                while (match.CommandPending && wait.Elapsed.TotalSeconds < 12) await Task.Delay(20, lifetime.Token);
                if (match.CommandPending) throw new R1ApiException("network_timeout", 0);
                if (match.LastCompletedCommandId != id) throw new R1ApiException("completion_unknown", 0);
                string completionError = match.LastCompletedErrorCode ?? "";
                if (completionError.Length == 0) return;
                if (completionError != "stale_revision" || attempt == maximumAttempts - 1) throw new R1ApiException(completionError, 0);
                MatchSnapshot? current = match.Projection.Current;
                if (current == null || !match.HasFreshSnapshot || current.state != "waiting" && current.state != "ready" || current.seats.Single(x => x.seat == current.self_seat).ready)
                    throw new R1ApiException("stale_revision", 0);
                await Task.Delay(TimeSpan.FromMilliseconds((100 + 150 * current.self_seat) * (attempt + 1)), lifetime.Token);
            }
        }
        private void SaveAutoDraft() => local!.WriteFeatureRecord("automatics-c05", new JObject { ["schema"] = 1, ["rules_version"] = WireContractPin.AutomaticsRules, ["blueprint"] = JObject.FromObject(autoDraft) });
        private static string AutoName(string value) => value switch { "move" => "Движение", "impulse" => "Импульс", "shield" => "Щит", "repair" => "Ремонт", "dash" => "Рывок", "always" => "Всегда", "hp_at_most" => "HP не больше", "enemy_within2" => "Противник в радиусе 2", "energy_at_least" => "Энергия не меньше", _ => value };
    }
}
