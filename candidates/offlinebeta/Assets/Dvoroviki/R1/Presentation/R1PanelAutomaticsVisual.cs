#nullable enable
using System;
using System.Globalization;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.Wire;
using UnityEngine;
using UnityEngine.UI;

namespace Dvoroviki.R1.Presentation
{
    public sealed partial class R1Panel
    {
        private AutomaticsWorkshopView? autoWorkshop;
        private bool autoStyle;
        private string autoPresentationStage = string.Empty;
        private readonly Color32 autoInk = new Color32(22, 39, 65, 255),
            autoPaper = new Color32(247, 238, 220, 255), autoBlue = new Color32(34, 91, 218, 255);
        private static readonly Color32 AutoCoral = new Color32(205, 82, 48, 255),
            AutoMuted = new Color32(91, 91, 95, 255), AutoWarning = new Color32(151, 52, 38, 255);

        private void SetAutomaticsStyle(bool active)
        {
            autoStyle = active;
            if (!active) ResetAutomaticsFinish26();
            if (canvas == null) return;
            if (active) PrepareAutoBackdrop29();
            Transform background = canvas.transform.Find("Background");
            if (background != null)
                background.GetComponent<Image>().color = active ? new Color32(225, 211, 187, 255) : new Color32(12, 33, 63, 255);
            if (heading != null) heading.color = active ? autoInk : Color.white;
            if (notice != null) notice.color = active ? autoInk : Color.white;
            if (back != null)
            {
                back.GetComponent<Image>().color = active ? autoPaper : new Color32(25, 66, 112, 255);
                back.GetComponentInChildren<Text>().color = active ? autoInk : Color.white;
            }
        }

        private void ShowAutoMatchScene(MatchSnapshot state)
        {
            bool terminal = R1AutomaticsMatchView.Terminal(state.state);
            bool battle = state.state == "running" || terminal;
            string stageKey = terminal ? "result" : battle ? "battle" : "builder";
            bool resetScroll = page != "match" || stageKey != autoPresentationStage;
            autoPresentationStage = stageKey;
            page = "match";
            Begin(terminal ? "Автоматика · итог" : battle ? "АВТОМАТИКА" : "СОБЕРИ РОБОТА", resetScroll);
            SetAutomaticsStyle(true);
            AutoEyebrow("ДВОРОВАЯ МАСТЕРСКАЯ · " + (local!.RestoreMatch()?.room_code ?? "—"));
            AutoStatus(R1AutomaticsMatchView.Stage(state, match!.Connected, match.HasFreshSnapshot, match.CommandPending),
                match.Connected && match.HasFreshSnapshot);
            if (!match.Connected)
                ActionButton("Reconnect", "Восстановить этот бой", () => Run(async () => { await match.ConnectAsync(lifetime.Token); }));

            Seat[] seats = state.seats ?? Array.Empty<Seat>();
            Seat? self = seats.FirstOrDefault(seat => seat.seat == state.self_seat);
            if (self == null || state.self_seat < 0 || state.self_seat > 1)
            {
                Paragraph("Ждём подтверждение твоего места в комнате.");
                ActionButton("LeaveNetwork", "В штаб", Close);
                return;
            }
            AutoReadiness(seats, state.self_seat, battle);
            AutomaticsView? view = state.automatics;
            if (battle)
            {
                AutoTeamHud(state);
                if (view != null && view.rules_version == WireContractPin.AutomaticsRules &&
                    view.tick >= 0 && view.tick <= 60 && R1AutomaticsMatchView.ValidRobots(view.robots))
                    AutoLiveStage(view, state.self_seat, false);
                else Paragraph("Ждём координаты роботов. Показатели появятся вместе со снимком боя.", 14);
                if (view?.self_blueprint != null) AutoProgramRows(view.self_blueprint, false);
                else Paragraph("Ждём твою зафиксированную программу.", 14);
                AutoEyebrow("РОБОТЫ ДЕЙСТВУЮТ САМИ · ПЕРВАЯ ПОДХОДЯЩАЯ КАРТОЧКА");
            }
            else if (state.state == "waiting" || state.state == "ready")
            {
                bool editable = !self.ready && match.Connected && match.HasFreshSnapshot && !match.CommandPending;
                AutomaticsBlueprint? blueprint = self.ready ? view?.self_blueprint : autoDraft;
                if (blueprint != null)
                {
                    AutoBudget(blueprint);
                    AutoBuilderStage(blueprint);
                    if (self.ready) AutoStatus("СБОРКА ЗАФИКСИРОВАНА · ждём готовность соперника", true);
                    AutoModuleTiles(blueprint, editable);
                    AutoProgramRows(blueprint, editable);
                    if (!self.ready)
                    {
                        AutomaticsDraftCheck check = R1AutomaticsProgram.Check(autoDraft);
                        if (editable)
                        {
                            OfferAutomaticsDraft20Apply(state);
                            Func<bool> submitView = CaptureSocialView();
                            AutomaticsBlueprint preparedDraft = autoDraft;
                            bool CanSubmit() => this != null && isActiveAndEnabled && submitView() && ReferenceEquals(autoDraft, preparedDraft) && !busy && AutoEditable() && R1AutomaticsProgram.Check(autoDraft).Valid;
                            Button ready = AutoPrimary("Ready", "ГОТОВ К БОЮ", () => { if (CanSubmit()) SubmitAutoDraft(true); }, check.Valid);
                            Button submit = ActionButton("AutoSubmit", "Сохранить сборку для этого боя", () => { if (CanSubmit()) SubmitAutoDraft(false); });
                            AutoGuardButton(submit, check.Valid);
                            ready.gameObject.AddComponent<AutomaticsDraftEditGuard>().Bind(CanSubmit, new[] { ready, submit });
                        }
                    }
                }
                else Paragraph("Ты готов. Ждём снимок твоей подтверждённой сборки.", 16);
                AutoEyebrow("ПОСЛЕ ГОТОВНОСТИ ПРОГРАММА ЗАКРЫТА ДЛЯ ИЗМЕНЕНИЙ");
                if (self.ready) Paragraph("Твоя сборка принята. Ждём второго игрока. Его программа скрыта.", 14);
            }
            if (terminal) AutoResultActions(state);
            ActionButton("LeaveNetwork", "В штаб", Close);
        }

        private void RequireAutoEditable()
        {
            if (!AutoEditable()) throw new R1ApiException("completion_unknown", 0);
        }
        private bool AutoEditable() => match != null && R1AutomaticsMatchView.Editable(match.Projection.Current, match.Connected, match.HasFreshSnapshot, match.CommandPending);
        private bool AutoEditAllowed()
        {
            if (busy) return false;
            if (AutoEditable()) return true;
            feedback = "Редактирование остановлено. Ожидаем актуальное состояние этого боя."; ShowMatch(); return false;
        }
        private void SubmitAutoDraft(bool ready)
        {
            Run(async () =>
            {
                RequireAutoEditable();
                AutomaticSubmission submission = R1AutomaticsProgram.Submit(autoDraft);
                await SendPreparation("automatics.submit", submission);
                if (ready) { RequireAutoEditable(); await SendPreparation("ready", new Empty()); }
                feedback = ready ? "Готовность подтверждена сервером." : "Программа подтверждена сервером.";
            });
        }

        private bool Auto11ResultCurrent(MatchSnapshot expected, R1MatchConnection connection, object profileContext, long generation, Func<bool> view)
        {
            MatchSnapshot? current = connection.Projection.Current;
            return this != null && isActiveAndEnabled && view() && IsOpen && ReferenceEquals(match, connection) && ReferenceEquals(local, profileContext) &&
                channelFlow.IsCurrent(generation) && current != null && current.mode == "automatics" &&
                current.match_id == expected.match_id && R1AutomaticsMatchView.Terminal(current.state) &&
                credentials != null && connection.ProfileKey == credentials.ProfileKey && local?.ProfileKey == credentials.ProfileKey;
        }
        private async Task<bool> Auto11RefreshResultProfile(SocialRequest request, Func<bool> current)
        {
            ProfileState fresh;
            try { fresh = await request.Api.GetProfileAsync(request.Credentials, request.Token); }
            catch { if (!current()) return false; request.Require(); throw; }
            if (!current()) return false;
            request.Require();
            if (fresh.revision < profile!.revision) throw new R1ApiException("stale_revision", 409);
            request.Local.SaveSnapshot(fresh); profile = fresh;
            return true;
        }
        private void AutoResultActions(MatchSnapshot state)
        {
            R1MatchConnection connection = match!;
            object profileContext = local!;
            long generation = channelFlow.Generation;
            Func<bool> resultView = CaptureSocialView();
            bool Current() => Auto11ResultCurrent(state, connection, profileContext, generation, resultView);
            Image result = AutoSurface("AutomaticsResult", content!, autoPaper);
            AutoStack(result.rectTransform, 12);
            AutoText("TerminalResult", result.transform, R1AutomaticsMatchView.Result(state), 23, FontStyle.Bold);
            AutoText("ResultReason", result.transform, Auto11FinishReason(state.state, state.result?.reason), 14);
            AutoText("RewardState", result.transform, Auto11RewardState(state.result?.reward_state), 15);
            if (state.result?.receipt_id != null)
            {
                string id = state.result.receipt_id;
                ActionButton("MatchReceipt", "Посмотреть награду", () =>
                {
                    if (!Current()) return;
                    Run(async () =>
                    {
                        if (!Current()) return;
                        SocialRequest request = CaptureSocialRequest(); request.Require();
                        Receipt receipt;
                        try { receipt = await request.Api.GetAsync<Receipt>("/v1/receipts/" + id, request.Credentials, request.Token); }
                        catch { if (!Current()) return; request.Require(); throw; }
                        if (!Current()) return;
                        request.Require();
                        if (receipt.receipt_id != id) throw new R1ApiException("protocol_error", 0);
                        if (!await Auto11RefreshResultProfile(request, Current) || !Current()) return;
                        Begin("Награда Автоматики"); SetAutomaticsStyle(true);
                        Auto11Receipt(receipt);
                        ActionButton("ReceiptReturn", "К результату", ShowMatch);
                    });
                });
            }
            else Paragraph("Подробности начисления пока не получены. Итог и повтор боя доступны отдельно.", 14);
            AutoPrimary("MatchReplay", "ПОСМОТРЕТЬ ПОВТОР", () =>
            {
                if (!Current()) return;
                Run(async () =>
                {
                    if (!Current()) return;
                    SocialRequest request = CaptureSocialRequest(); request.Require();
                    MatchReplay replay;
                    try { replay = await request.Api.GetAsync<MatchReplay>("/v1/matches/" + state.match_id + "/replay", request.Credentials, request.Token); }
                    catch { if (!Current()) return; request.Require(); throw; }
                    if (!Current()) return;
                    request.Require();
                    R1AutomaticsReplay recorded = R1AutomaticsReplay.Read(replay, state.match_id);
                    ShowAutoReplay(recorded, state.self_seat, state.automatics?.self_blueprint);
                });
            }, true);
            ActionButton("NetworkAgain", "Следующая игра", () =>
            {
                if (!Current()) return;
                Run(async () =>
                {
                    if (!Current()) return;
                    SocialRequest request = CaptureSocialRequest(); request.Require();
                    try { await connection.DisconnectAsync(); }
                    catch { if (!Current()) return; request.Require(); throw; }
                    if (!Current()) return;
                    request.Require(); connection.Dispose(); match = null;
                    bool StillLeaving() => this != null && isActiveAndEnabled && resultView() && ReferenceEquals(local, profileContext) && channelFlow.IsCurrent(generation) && match == null;
                    if (!await Auto11RefreshResultProfile(request, StillLeaving) || !StillLeaving()) return;
                    ShowNetwork();
                });
            });
        }

        private void ShowAutoReplay(R1AutomaticsReplay replay, long self, AutomaticsBlueprint? blueprint = null)
        {
            page = "auto-replay"; Begin("Повтор Автоматики"); SetAutomaticsStyle(true);
            AutoEyebrow("ЗАПИСЬ БОЯ · НАГРАДА НЕ НАЧИСЛЯЕТСЯ ПОВТОРНО");
            AutomaticsReplayFrame first = replay.Frames[0];
            AutoArenaHud hud = AutoBuildArenaHud();
            hud.Show(first, self);
            RectTransform stage = AutoStage("AutomaticsReplay3D", false, out RawImage image);
            AutomaticsWorkshopView? scene = AutoAttachWorkshop(image);
            Text clock = AutoText("ReplayClock", content!, "", 14);
            var controls = stage.gameObject.AddComponent<AutomaticsReplayControls>();
            RectTransform row = AutoRow("ReplayActions", content!, 68 * scale);
            Button firstButton = AutoRowButton("ReplayFirst", row, "В начало", controls.First);
            Button previous = AutoRowButton("ReplayPrevious", row, "← Назад", controls.Previous);
            Button next = AutoRowButton("ReplayNext", row, "Вперёд →", controls.Next);
            Button lastButton = AutoRowButton("ReplayLast", row, "В конец", controls.Last);
            Button play = ActionButton("ReplayPlayPause", "ВОСПРОИЗВЕСТИ", controls.Toggle, true);
            Slider position = Auto11ReplayPosition(replay.Frames.Count, controls);
            Text[] cardLabels = blueprint == null ? Array.Empty<Text>() : AutoProgramRows(blueprint, false);
            if (blueprint == null) Paragraph("В этой записи нет твоих программных карточек. Действия видны по тикам.", 14);
            Text details = AutoText("ReplayDetails", content!, AutomaticsReplayControls.Describe(first, self), 14);
            controls.Configure(replay, self, scene, clock, details, play, previous, next, frame =>
            {
                hud.Show(frame, self);
                long selected = frame.Robots[(int)self].SelectedCard;
                for (int i = 0; i < cardLabels.Length; i++)
                {
                    bool active = selected == i;
                    cardLabels[i].transform.parent.GetComponent<Image>().color = active ? new Color32(214, 231, 255, 255) : autoPaper;
                    cardLabels[i].fontStyle = active ? FontStyle.Bold : FontStyle.Normal;
                }
            }, firstButton, lastButton, position);
            ActionButton("ReplayText", "Вся история тиков", () => ShowAutoReplayText(replay, self, blueprint));
            ActionButton("ReplayReturn", "К результату", ShowMatch);
        }

        private void ShowAutoReplayText(R1AutomaticsReplay replay, long self, AutomaticsBlueprint? blueprint = null)
        {
            page = "auto-replay-text"; Begin("История боя"); SetAutomaticsStyle(true);
            foreach (AutomaticsReplayFrame frame in replay.Frames)
                Paragraph("Тик " + frame.Tick + "\n" + AutomaticsReplayControls.Describe(frame, self), 14);
            ActionButton("ReplayVisual", "К наглядному повтору", () => ShowAutoReplay(replay, self, blueprint));
            ActionButton("ReplayReturn", "К результату", ShowMatch);
        }

        private RectTransform AutoStage(string name, bool builder, out RawImage image)
        {
            Image frame = AutoSurface(name + "Frame", content!, new Color32(40, 54, 72, 255));
            auto26Stage = frame.rectTransform; auto26StageBuilder = builder;
            float safeHeight = safeRoot != null ? safeRoot.rect.height : 780;
            frame.gameObject.AddComponent<LayoutElement>().preferredHeight = builder
                ? Mathf.Clamp(safeHeight * .42f, 272, 330) : Mathf.Clamp(safeHeight * .52f, 300, 400);
            RectTransform rect = Rect(name, frame.transform);
            Stretch(rect);
            image = rect.gameObject.AddComponent<RawImage>(); image.raycastTarget = false;
            return rect;
        }

        private AutomaticsWorkshopView? AutoAttachWorkshop(RawImage image)
        {
            try
            {
                autoWorkshop ??= gameObject.AddComponent<AutomaticsWorkshopView>();
                autoWorkshop.SetScreenBackdrop29(auto29Environment != null);
                autoWorkshop.Attach(image);
                return autoWorkshop;
            }
            catch (InvalidOperationException)
            {
                if (autoWorkshop != null) autoWorkshop.SetVisible(false);
                image.enabled = false;
                Paragraph("Мастерская пока не отображается. Сборка и показатели доступны ниже.", 14);
                return null;
            }
        }

        private void AutoBuilderStage(AutomaticsBlueprint blueprint)
        {
            AutoStage("AutomaticsLive3D", true, out RawImage image);
            AutoAttachWorkshop(image)?.ShowBuilder(blueprint);
        }

        private void AutoLiveStage(AutomaticsView? value, long self, bool builder)
        {
            if (builder) { AutoBuilderStage(autoDraft); return; }
            AutoStage("AutomaticsLive3D", false, out RawImage image);
            if (value != null) AutoAttachWorkshop(image)?.ShowBattle(value, self);
        }

        private void AutoTeamHud(MatchSnapshot state)
        {
            AutoArenaHud hud = AutoBuildArenaHud();
            bool valid = R1AutomaticsMatchView.ValidRobots(state.automatics?.robots);
            for (int seat = 0; seat < 2; seat++)
            {
                RobotState? robot = valid ? state.automatics!.robots[seat] : null;
                hud.ShowRobot(seat, seat == state.self_seat, robot?.hp, robot?.energy);
            }
            AutomaticsView? value = state.automatics;
            hud.ShowTick(value != null && value.rules_version == WireContractPin.AutomaticsRules &&
                value.tick >= 0 && value.tick <= 60 ? value.tick : (long?)null);
        }

        private void AutoModuleTiles(AutomaticsBlueprint blueprint, bool editable)
        {
            AutoEyebrow("МОДУЛИ · СИНИЕ УСТАНОВЛЕНЫ");
            Paragraph("Число на плитке — цена установки. Движение и импульс обязательны; всего не больше 4 модулей и бюджета 10.", 13);
            Func<bool> moduleView = CaptureSocialView();
            bool CanEditModules() => this != null && isActiveAndEnabled && editable && moduleView() && ReferenceEquals(autoDraft, blueprint) && !busy && AutoEditable();
            string[] actions = R1AutomaticsProgram.Actions;
            int columns = scale > 1.25f ? 1 : 2;
            for (int i = 0; i < actions.Length; i += columns)
            {
                RectTransform row = AutoRow("AutomaticsModules" + i / columns, content!, scale > 1.25f ? 112 : 94);
                var admitted = new List<Button>();
                for (int j = i; j < Math.Min(i + columns, actions.Length); j++)
                {
                    string chosen = actions[j];
                    bool present = blueprint.modules?.Contains(chosen) == true;
                    bool mandatory = chosen == "move" || chosen == "impulse";
                    Button tile = MakeButton("AutoModule-" + chosen, row, "", () =>
                    {
                        if (!CanEditModules() || mandatory && present) return;
                        var modules = (autoDraft.modules ?? Array.Empty<string>()).ToList();
                        if (!modules.Remove(chosen))
                        {
                            if (modules.Count >= 4 || modules.Where(item => item != null && R1AutomaticsProgram.BudgetCosts.ContainsKey(item))
                                .Sum(item => R1AutomaticsProgram.BudgetCosts[item]) + R1AutomaticsProgram.BudgetCosts[chosen] > 10)
                            { feedback = "Чтобы добавить модуль, освободи бюджет: максимум 10 и 4 модуля."; ShowMatch(); return; }
                            modules.Add(chosen);
                        }
                        autoDraft.modules = modules.ToArray(); SaveAutoDraft(); ShowMatch();
                    });
                    tile.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
                    tile.GetComponent<Image>().color = present ? new Color32(217, 232, 255, 255) : autoPaper;
                    Text label = tile.GetComponentInChildren<Text>(); label.gameObject.SetActive(false);
                    AutoModuleIcon(tile.transform, chosen, present ? autoBlue : AutoMuted);
                    Text caption = Label("ModuleName", tile.transform, AutoName(chosen) + " · " + R1AutomaticsProgram.BudgetCosts[chosen] +
                        "\n" + (present ? mandatory ? "Установлен · основной" : editable ? "Установлен · снять" : "Установлен" : editable ? "Добавить" : "Не установлен"), Mathf.RoundToInt(13 * scale));
                    caption.fontStyle = FontStyle.Bold; caption.color = autoInk;
                    caption.rectTransform.anchorMin = new Vector2(.34f, .12f);
                    caption.rectTransform.anchorMax = new Vector2(.98f, .88f);
                    caption.rectTransform.offsetMin = caption.rectTransform.offsetMax = Vector2.zero;
                    caption.alignment = TextAnchor.MiddleLeft;
                    AutoGuardButton(tile, editable && (!mandatory || !present));
                    if (editable && (!mandatory || !present)) admitted.Add(tile);
                }
                row.gameObject.AddComponent<AutomaticsDraftEditGuard>().Bind(CanEditModules, admitted.ToArray());
                if (columns == 2 && i + 1 == actions.Length)
                {
                    RectTransform spacer = Rect("EmptyModuleSlot", row);
                    spacer.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
                }
            }
            string[] modulesSnapshot = blueprint.modules ?? Array.Empty<string>();
            for (int i = 0; i < modulesSnapshot.Length; i++)
            {
                int index = i;
                string? module = modulesSnapshot[i];
                bool unknown = module == null || !R1AutomaticsProgram.Actions.Contains(module);
                bool duplicate = !unknown && Array.IndexOf(modulesSnapshot, module!) < i;
                if (!unknown && !duplicate) continue;
                AutoStatus("Модуль " + (i + 1) + ": " + (unknown ? "не распознан. Убери эту запись и выбери модуль." : "повторяется. Один модуль устанавливается один раз."), false);
                if (!editable) continue;
                Button remove = ActionButton("AutoRemoveInvalidModule-" + i, "Убрать запись модуля " + (i + 1), () =>
                {
                    if (!CanEditModules() || !ReferenceEquals(autoDraft.modules, modulesSnapshot)) return;
                    autoDraft.modules = modulesSnapshot.Where((entry, entryIndex) => entryIndex != index).ToArray();
                    SaveAutoDraft(); ShowMatch();
                });
                remove.gameObject.AddComponent<AutomaticsDraftEditGuard>().Bind(CanEditModules, new[] { remove });
            }
        }

        private Text[] AutoProgramRows(AutomaticsBlueprint blueprint, bool editable)
        {
            AutoEyebrow(editable ? "ПРОГРАММА · КОСНИСЬ КАРТОЧКИ" : "ТВОЯ ПРОГРАММА");
            Paragraph("Проверяем карточку 1, затем 2. Робот берёт первую с подходящим условием. Если для неё не хватило энергии, он ждёт, а не переходит к следующей.", 13);
            Func<bool> programView = CaptureSocialView();
            bool CanEditProgram() => this != null && isActiveAndEnabled && editable && programView() && ReferenceEquals(autoDraft, blueprint) && !busy && AutoEditable();
            AutomaticsCard[] cards = blueprint.cards ?? Array.Empty<AutomaticsCard>();
            AutomaticsDraftCheck check = R1AutomaticsProgram.Check(blueprint);
            var labels = new Text[cards.Length];
            for (int i = 0; i < cards.Length; i++)
            {
                int index = i;
                AutomaticsCard? card = cards[i];
                bool invalid = check.CardProblems[i].Count > 0;
                string caption = card == null ? "Выбери условие и действие" : AutoConditionCaption(card, i) + "\n→ " +
                    (R1AutomaticsProgram.Actions.Contains(card.action) ? AutoName(card.action) : "Выбери действие");
                if (invalid) caption += "\n" + string.Join(" ", check.CardProblems[i]);
                Image surface;
                if (editable && card != null)
                {
                    Button button = MakeButton("AutoEditCard" + i, content!, "", () => { if (CanEditProgram()) ShowAutoCardEditor(index); });
                    button.GetComponentInChildren<Text>().gameObject.SetActive(false);
                    visibleButtons.Add(button);
                    button.gameObject.AddComponent<AutomaticsDraftEditGuard>().Bind(CanEditProgram, new[] { button });
                    surface = button.GetComponent<Image>();
                }
                else surface = AutoSurface("AutoCard" + i, content!, autoPaper);
                surface.color = invalid ? new Color32(255, 224, 209, 255) : autoPaper;
                // Single full-width card: no fixed narrow grid, supports large text.
                surface.gameObject.AddComponent<LayoutElement>().preferredHeight =
                    Mathf.Max(94 * scale, Measure(caption, Mathf.RoundToInt(16 * scale)) * 1.35f + 32 * scale);
                Text number = Label("Order", surface.transform, (i + 1).ToString(CultureInfo.InvariantCulture), Mathf.RoundToInt(26 * scale));
                number.color = invalid ? AutoWarning : autoBlue; number.fontStyle = FontStyle.Bold; number.alignment = TextAnchor.MiddleCenter;
                number.rectTransform.anchorMin = new Vector2(0, .1f); number.rectTransform.anchorMax = new Vector2(.15f, .9f);
                number.rectTransform.offsetMin = number.rectTransform.offsetMax = Vector2.zero;
                Text text = Label("ProgramCard", surface.transform, caption, Mathf.RoundToInt(16 * scale));
                text.rectTransform.anchorMin = new Vector2(.17f, .08f); text.rectTransform.anchorMax = new Vector2(.96f, .92f);
                text.rectTransform.offsetMin = text.rectTransform.offsetMax = Vector2.zero;
                text.alignment = TextAnchor.MiddleLeft; text.color = autoInk; labels[i] = text;
            }
            if (cards.Length == 2 && cards[0]?.condition == "always")
                Paragraph("Карточка 1 подходит всегда. В этом порядке карточка 2 не выбирается.", 13);
            if (editable && cards.Length == 2 && cards.All(card => card != null))
            {
                Button swap = ActionButton("AutoSwap", "1 ↔ 2 · поменять порядок", () =>
                { if (!CanEditProgram()) return; autoDraft.cards = autoDraft.cards.Reverse().ToArray(); SaveAutoDraft(); ShowMatch(); });
                swap.gameObject.AddComponent<AutomaticsDraftEditGuard>().Bind(CanEditProgram, new[] { swap });
            }
            return labels;
        }

        private static string AutoConditionCaption(AutomaticsCard card, int index) => card.condition switch
        {
            "enemy_within2" => "Если соперник в радиусе 2",
            "always" => index == 0 ? "Всегда" : "Иначе · всегда",
            "hp_at_most" => "Если HP не больше " + card.threshold,
            "energy_at_least" => "Если энергии не меньше " + card.threshold,
            _ => "Условие нужно исправить"
        };

        private void ShowAutoCardEditor(int index)
        {
            if (!AutoEditAllowed()) return;
            if (autoDraft.cards == null || index < 0 || index >= autoDraft.cards.Length || autoDraft.cards[index] == null) return;
            page = "auto-card-editor"; Begin("Карточка " + (index + 1)); SetAutomaticsStyle(true);
            AutomaticsBlueprint originalDraft = autoDraft;
            AutomaticsCard card = autoDraft.cards[index];
            Func<bool> view = CaptureSocialView();
            bool SameCard() => this != null && isActiveAndEnabled && view() && ReferenceEquals(autoDraft, originalDraft) && autoDraft.cards != null &&
                index < autoDraft.cards.Length && ReferenceEquals(autoDraft.cards[index], card);
            bool CanEdit() => SameCard() && !busy && AutoEditable();
            var buttons = new List<Button>();
            Text stateLabel = AutoText("AutoEditorStatus", content!, "", 14);
            AutoEyebrow("СНАЧАЛА УСЛОВИЕ, ПОТОМ ДЕЙСТВИЕ");
            foreach (string issue in R1AutomaticsProgram.Check(autoDraft).CardProblems[index]) AutoStatus(issue, false);
            AutoEyebrow("КОГДА ВЫПОЛНЯТЬ");
            foreach (string condition in R1AutomaticsProgram.Conditions)
            {
                string chosen = condition;
                Button button = ActionButton("AutoCondition-" + condition, (card.condition == condition ? "✓ " : "") + AutoName(condition), () =>
                { if (!CanEdit()) return; R1AutomaticsProgram.SetCondition(card, chosen); SaveAutoDraft(); ShowAutoCardEditor(index); });
                button.GetComponent<Image>().color = card.condition == condition ? new Color32(217, 232, 255, 255) : autoPaper;
                buttons.Add(button);
            }
            buttons.AddRange(Auto11ThresholdChoices(card, CanEdit, () => { SaveAutoDraft(); ShowAutoCardEditor(index); }));
            AutoEyebrow("ЧТО ДЕЛАТЬ · УСТАНОВЛЕННЫЕ МОДУЛИ");
            foreach (string action in R1AutomaticsProgram.Actions.Where(action => autoDraft.modules?.Contains(action) == true))
            {
                string chosen = action;
                Button button = ActionButton("AutoAction-" + action, (card.action == action ? "✓ " : "") + AutoName(action), () =>
                { if (!CanEdit()) return; card.action = chosen; SaveAutoDraft(); ShowAutoCardEditor(index); });
                button.GetComponent<Image>().color = card.action == action ? new Color32(217, 232, 255, 255) : autoPaper;
                buttons.Add(button);
            }
            stateLabel.gameObject.AddComponent<AutomaticsDraftEditGuard>().Bind(CanEdit, buttons.ToArray(), stateLabel);
            AutoPrimary("AutoCardDone", "К РОБОТУ", ShowMatch, true);
        }
    }
}
