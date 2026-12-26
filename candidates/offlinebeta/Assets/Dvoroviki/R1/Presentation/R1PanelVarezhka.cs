#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.Wire;
using UnityEngine;
using UnityEngine.UI;
namespace Dvoroviki.R1.Presentation
{
    public sealed partial class R1Panel
    {
        private VarezhkaContext CurrentVarezhka()
        {
            R1MatchConnection? connection = match;
            bool recipient = connection != null && credentials != null && local != null &&
                connection.ProfileKey == credentials.ProfileKey && local.ProfileKey == credentials.ProfileKey;
            return new VarezhkaContext(connection?.Projection.Current, connection, local, connection?.ProfileKey ?? "",
                connection?.Projection.Generation ?? -1, connection?.Connected == true, connection?.HasFreshSnapshot == true,
                connection?.CommandPending == true, recipient);
        }
        private void ShowVarezhkaMatchScene(MatchSnapshot state)
        {
            bool terminal = VarezhkaViewRules.Terminal(state.state);
            ArenaBegin(terminal ? "Варежка · общий итог" : "ОПЕРАЦИЯ ВАРЕЖКА", terminal ? "varezhka-result" : "varezhka-round", "match");
            VarezhkaContext context = CurrentVarezhka();
            if (!VarezhkaViewRules.Recipient(context))
            { Paragraph("Ждём командную комнату твоего профиля."); ActionButton("VarezhkaBack", "К играм", () => Show("network")); return; }
            RectTransform hud = ArenaCard("VarezhkaMission");
            ArenaText("Room", hud, "КОМНАТА " + (local!.RestoreMatch()?.room_code ?? "—") + " · ПОМОГАЕМ ВМЕСТЕ", 12, true);
            Text stage = ArenaText("VarezhkaStage", hud, "", 17, true);
            Text role = ArenaText("VarezhkaOwnRole", hud, "", 20, true);
            Text step = ArenaText("VarezhkaStep", hud, "", 16);
            Text clock = ArenaText("VarezhkaClock", hud, "", 15);
            if (!context.Connected)
                ArenaPrimary("Reconnect", "ВЕРНУТЬСЯ В ЭТУ КОМАНДУ", () => Run(async () =>
                { await match!.ConnectAsync(lifetime.Token); feedback = "Связь восстановлена. Ждём текущую задачу."; ShowMatch(); }));

            ArenaText("RosterTitle", content!, "КОМАНДА · " + state.seats.Length + " УЧАСТНИКА", 14, true);
            var rosterLabels = new List<Text>();
            var rosterSeats = new List<long>();
            RectTransform? rosterRow = null;
            foreach (Seat seat in state.seats.OrderBy(item => item.seat))
            {
                if (rosterLabels.Count % 2 == 0) rosterRow = ArenaRow("VarezhkaRosterRow" + rosterLabels.Count / 2, content!);
                Image tile = Image("VarezhkaSeat" + seat.seat, rosterRow!, seat.seat == state.self_seat ? new Color32(35, 83, 112, 255) : ArenaPaper);
                tile.raycastTarget = false;
                var size = tile.gameObject.AddComponent<LayoutElement>(); size.flexibleWidth = 1; size.minHeight = size.preferredHeight = 92 * scale;
                Text label = Label("Roster", tile.transform, "", Mathf.RoundToInt(13 * scale));
                label.alignment = TextAnchor.MiddleCenter; Stretch(label.rectTransform, 6);
                rosterLabels.Add(label); rosterSeats.Add(seat.seat);
            }
            RectTransform route = ArenaCard("VarezhkaRoute");
            Text progress = ArenaText("CrossingProgress", route, "", 16, true);
            RectTransform steps = ArenaRow("VarezhkaSteps", route);
            var progressCells = new Image[6];
            for (int i = 0; i < progressCells.Length; i++)
            {
                Image marker = Image("Step" + i, steps, ArenaPaper); marker.raycastTarget = false;
                var size = marker.gameObject.AddComponent<LayoutElement>(); size.flexibleWidth = 1; size.preferredHeight = 32 * scale;
                Text number = Label("Number", marker.transform, (i + 1).ToString(), Mathf.RoundToInt(14 * scale));
                number.alignment = TextAnchor.MiddleCenter; Stretch(number.rectTransform);
                progressCells[i] = marker;
            }
            RectTransform task = ArenaCard("VarezhkaCurrentTask");
            Text action = ArenaText("VarezhkaActionHint", task, "", 17, true);
            Text message = ArenaText("VarezhkaPublicMessage", task, "", 16);
            // This one volatile Text is the only view that can contain a private direction.
            Text privateClue = ArenaText("VarezhkaPrivateClue", task, "", 19, true);
            privateClue.color = ArenaGold; privateClue.text = ""; privateClue.gameObject.SetActive(false);
            var stamp = new VarezhkaViewStamp(context);
            var gate = new VarezhkaPrivateViewGate(stamp);
            var bindings = new List<VarezhkaControlBinding>();
            Button ready = ArenaPrimary("Ready", "Я ГОТОВ ПОМОЧЬ", () => SendVarezhka(stamp, gate, VarezhkaAction.Ready, ""));
            bindings.Add(new VarezhkaControlBinding(ready, VarezhkaAction.Ready, ""));
            RectTransform signals = ArenaRow("VarezhkaSignalActions", content!);
            RectTransform choices = ArenaRow("VarezhkaChooseActions", content!);
            foreach (string direction in new[] { "left", "center", "right" })
            {
                string chosen = direction;
                Button signal = ArenaRowButton("VarezhkaSignal-" + chosen, signals, "Передать\n" + DirectionCaption(chosen),
                    () => SendVarezhka(stamp, gate, VarezhkaAction.Signal, chosen));
                bindings.Add(new VarezhkaControlBinding(signal, VarezhkaAction.Signal, chosen));
                Button choose = ArenaRowButton("VarezhkaChoose-" + chosen, choices, DirectionCaption(chosen),
                    () => SendVarezhka(stamp, gate, VarezhkaAction.Choose, chosen));
                bindings.Add(new VarezhkaControlBinding(choose, VarezhkaAction.Choose, chosen));
            }
            RectTransform supports = ArenaRow("VarezhkaSupportActions", content!);
            foreach (string preset in new[] { "thanks", "good_luck", "well_done" })
            {
                string chosen = preset;
                Button support = ArenaRowButton("VarezhkaSupport-" + chosen, supports, DirectionCaption(chosen),
                    () => SendVarezhka(stamp, gate, VarezhkaAction.Support, chosen));
                bindings.Add(new VarezhkaControlBinding(support, VarezhkaAction.Support, chosen));
            }
            var controls = stage.gameObject.AddComponent<VarezhkaLiveControls>();
            controls.Configure(CurrentVarezhka, () => busy, stamp, gate, bindings.ToArray(),
                stage, role, step, progress, clock, message, privateClue, action, progressCells,
                rosterLabels.ToArray(), rosterSeats.ToArray());
            if (terminal) ShowVarezhkaResult(state);
            ActionButton("LeaveNetwork", "В штаб", LeaveVarezhkaView);
        }
        private void LeaveVarezhkaView()
        {
            if (busy) return;
            page = "varezhka-leave";
            Close();
        }
        private static string VarezhkaRosterRole(string role) => role switch
        { "observer" => "наблюдатель", "executor" => "исполнитель", "support" => "поддержка", _ => "подготовка" };
        private void SendVarezhka(VarezhkaViewStamp stamp, VarezhkaPrivateViewGate gate, VarezhkaAction action, string value)
        {
            Run(async () =>
            {
                {
                    VarezhkaContext context = CurrentVarezhka();
                    if (!gate.Active(context) || !VarezhkaViewRules.CanAct(context, stamp, action, value))
                        throw new R1ApiException("stale_revision", 409);
                }
                // Only fixed approved button values use the existing typed wire and pending journal.
                if (action == VarezhkaAction.Ready) await SendPreparation("ready", new Empty());
                else if (action == VarezhkaAction.Signal) await SendMatchAction("varezhka.signal", new Direction { direction = value });
                else if (action == VarezhkaAction.Choose) await SendMatchAction("varezhka.choose", new Direction { direction = value });
                else await SendMatchAction("support", new Preset { preset = value });
                ShowMatch();
            });
        }
        private void RequireVarezhkaResult(MatchSnapshot expected)
        {
            VarezhkaContext context = CurrentVarezhka(); MatchSnapshot? state = context.State;
            if (state == null || !VarezhkaViewRules.Recipient(context) || state.match_id != expected.match_id || !VarezhkaViewRules.Terminal(state.state))
                throw new R1ApiException("stale_revision", 409);
        }
        private bool CurrentVarezhkaResponse(R1MatchConnection connection, object profileContext, long generation, string originPage, string matchId)
            => IsOpen && ReferenceEquals(match, connection) && ReferenceEquals(local, profileContext) &&
               channelFlow.IsCurrent(generation) && page == originPage &&
               connection.Projection.Current?.match_id == matchId && VarezhkaViewRules.Recipient(CurrentVarezhka());
        private void ShowVarezhkaResult(MatchSnapshot state)
        {
            RectTransform summary = ArenaCard("VarezhkaResult");
            ArenaText("TerminalResult", summary, VarezhkaViewRules.Result(state), 22, true);
            ArenaText("TeamThanks", summary, "Спасибо за помощь команде!", 16);
            ArenaText("AwardState", summary, ArenaAwardState(state.result?.reward_state ?? ""), 15);
            if (state.result?.receipt_id != null)
            {
                string id = state.result.receipt_id;
                ActionButton("MatchReceipt", "Посмотреть награду", () => Run(async () =>
                {
                    RequireVarezhkaResult(state);
                    R1MatchConnection connection = match!; object profileContext = local!; long generation = channelFlow.Generation; string originPage = page;
                    Receipt receipt = await api!.GetAsync<Receipt>("/v1/receipts/" + id, credentials, lifetime.Token);
                    if (!CurrentVarezhkaResponse(connection, profileContext, generation, originPage, state.match_id)) return;
                    if (receipt.receipt_id != id) throw new R1ApiException("protocol_error", 0);
                    await RefreshProfile();
                    if (!CurrentVarezhkaResponse(connection, profileContext, generation, originPage, state.match_id)) return;
                    page = "varezhka-receipt"; Begin("Награда команды");
                    ArenaReceipt(receipt);
                    ActionButton("ReceiptReturn", "К общему итогу", ShowMatch);
                }));
            }
            else Paragraph("Данные о начислении пока не получены. Итог команды сохранён отдельно.", 14);
            ActionButton("NetworkAgain", "К следующей игре", () => Run(async () =>
            {
                RequireVarezhkaResult(state);
                R1MatchConnection connection = match!; object profileContext = local!; long generation = channelFlow.Generation;
                await connection.DisconnectAsync(); connection.Dispose();
                if (!ReferenceEquals(match, connection) || !ReferenceEquals(local, profileContext) || !channelFlow.IsCurrent(generation)) return;
                match = null; await RefreshProfile();
                if (match == null && ReferenceEquals(local, profileContext) && channelFlow.IsCurrent(generation)) ShowNetwork();
            }));
        }
    }
}
