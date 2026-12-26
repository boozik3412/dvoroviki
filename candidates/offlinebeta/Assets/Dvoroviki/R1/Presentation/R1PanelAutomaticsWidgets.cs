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
    public sealed partial class R1Panel
    {
        // Private Automatics composition, using the existing R1Panel uGUI primitives.
        private Image AutoSurface(string name, Transform parent, Color color)
        {
            Image image = Image(name, parent, color);
            image.raycastTarget = false;
            return image;
        }

        private void AutoStack(RectTransform root, int padding)
        {
            var layout = root.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(padding, padding, padding, padding);
            layout.spacing = 6;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = true; layout.childForceExpandHeight = false;
        }

        private Text AutoText(string name, Transform parent, string value, int size, FontStyle style = FontStyle.Normal)
        {
            Text text = Label(name, parent, value, Mathf.RoundToInt(size * scale));
            text.color = autoInk; text.font = BookFontForText28(style == FontStyle.Bold ? "Rubik-700" : "Rubik-400", value); text.fontStyle = FontStyle.Normal;
            var element = text.gameObject.AddComponent<LayoutElement>();
            // Let Text's ILayoutElement measure the actual allocated column width.
            element.minHeight = (size + 8) * scale;
            return text;
        }

        private void AutoEyebrow(string value)
        {
            Text text = AutoText("AutomaticsSection", content!, value, 12, FontStyle.Bold);
            text.color = AutoMuted;
        }

        private void AutoStatus(string value, bool confirmed)
        {
            Image panel = AutoSurface("AutomaticsStatus", content!, confirmed ? new Color32(232, 240, 216, 255) : autoPaper);
            AutoStack(panel.rectTransform, 10);
            Text text = AutoText("Status", panel.transform, value, 14);
            text.color = confirmed ? new Color32(45, 88, 49, 255) : autoInk;
        }

        private RectTransform AutoRow(string name, Transform parent, float height)
        {
            RectTransform row = Rect(name, parent);
            var layout = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = 8; layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = true; layout.childForceExpandHeight = true;
            row.gameObject.AddComponent<LayoutElement>().preferredHeight = height;
            return row;
        }

        private Button AutoRowButton(string name, Transform parent, string caption, Action action, float width = 0)
        {
            Button button = MakeButton(name, parent, caption, action);
            var element = button.gameObject.AddComponent<LayoutElement>();
            if (width > 0) { element.minWidth = width; element.preferredWidth = width; element.flexibleWidth = 0; }
            else element.flexibleWidth = 1;
            visibleButtons.Add(button);
            return button;
        }

        private void AutoGuardButton(Button button, bool allowed)
        {
            // SetInteractable(true) may restore only buttons admitted by this state.
            visibleButtons.Remove(button);
            button.interactable = allowed && !busy;
            if (allowed) visibleButtons.Add(button);
        }

        private Button AutoPrimary(string name, string caption, Action action, bool allowed)
        {
            Button button = ActionButton(name, caption, action);
            button.GetComponent<Image>().color = autoBlue;
            Text text = button.GetComponentInChildren<Text>(); text.color = Color.white; text.fontStyle = FontStyle.Bold;
            AutoGuardButton(button, allowed);
            return button;
        }

        private void AutoReadiness(Seat[] seats, long self, bool battle)
        {
            RectTransform row = AutoRow("AutomaticsSeats", content!, 54 * scale);
            for (int index = 0; index < 2; index++)
            {
                bool mine = index == self;
                Seat? seat = seats.FirstOrDefault(item => item.seat == index);
                Image panel = AutoSurface("Seat" + index, row, mine ? new Color32(217, 232, 255, 255) : new Color32(255, 222, 203, 255));
                panel.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
                string status = seat == null ? "Ждём игрока" : !seat.connected ? "Связь прервана" :
                    battle ? "На связи" : seat.ready ? "Готов к бою" : "Собирает робота";
                Text label = Label("Readiness", panel.transform, (mine ? "ТЫ" : "СОПЕРНИК") + "\n" + status, Mathf.RoundToInt(12 * scale));
                label.alignment = TextAnchor.MiddleCenter; label.color = autoInk; Stretch(label.rectTransform, 4);
            }
        }

        private void AutoBudget(AutomaticsBlueprint blueprint)
        {
            AutomaticsDraftCheck check = R1AutomaticsProgram.Check(blueprint);
            Image panel = AutoSurface("AutomaticsBudget", content!, autoPaper);
            AutoStack(panel.rectTransform, 8);
            foreach (var readout in new[] {
                (Name: "Budget", Title: "БЮДЖЕТ", Value: (check.KnownBudget ? check.Spent.ToString(CultureInfo.InvariantCulture) : "—") + "\u00a0/\u00a010"),
                (Name: "ModuleCount29", Title: "МОДУЛИ", Value: (blueprint.modules?.Length ?? 0) + "\u00a0/\u00a04") })
            {
                RectTransform row = AutoRow(readout.Name + "Row29", panel.transform, 28 * scale);
                row.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
                row.GetComponent<HorizontalLayoutGroup>().spacing = 6;
                Text title = AutoText(readout.Name + "Title29", row, readout.Title, 12, FontStyle.Bold);
                title.color = AutoMuted; title.alignment = TextAnchor.MiddleLeft;
                Text value = AutoText(readout.Name, row, readout.Value, 20, FontStyle.Bold);
                value.color = check.KnownBudget && check.Spent <= 10 ? autoBlue : AutoWarning;
                value.alignment = TextAnchor.MiddleRight;
                title.horizontalOverflow = value.horizontalOverflow = HorizontalWrapMode.Overflow;
                LayoutElement titleSize = title.GetComponent<LayoutElement>(), valueSize = value.GetComponent<LayoutElement>();
                titleSize.minWidth = titleSize.preferredWidth = Mathf.Ceil(title.preferredWidth); titleSize.flexibleWidth = 1;
                valueSize.minWidth = valueSize.preferredWidth = Mathf.Ceil(value.preferredWidth); valueSize.flexibleWidth = 0;
            }
            foreach (string problem in check.Problems.Where(problem => !problem.StartsWith("Карточка ", StringComparison.Ordinal)))
                AutoText("BuildProblem", panel.transform, problem, 14).color = AutoWarning;
            RectTransform slots = AutoRow("BudgetSlots", panel.transform, 7);
            for (int i = 0; i < 10; i++)
                AutoSurface("BudgetUnit" + i, slots, check.KnownBudget && i < check.Spent ? (check.Spent <= 10 ? autoBlue : AutoWarning) :
                    new Color32(218, 208, 190, 255)).gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
        }

        private Button[] Auto11ThresholdChoices(AutomaticsCard card, Func<bool> canEdit, Action changed)
        {
            string condition = card.condition;
            int maximum = condition == "hp_at_most" ? 12 : condition == "energy_at_least" ? 6 : 0;
            if (maximum == 0)
            {
                Paragraph("Для этого условия числовой порог не нужен.", 13);
                return Array.Empty<Button>();
            }
            AutoEyebrow(condition == "hp_at_most" ? "HP НЕ БОЛЬШЕ · ВЫБЕРИ ЧИСЛО" : "ЭНЕРГИИ НЕ МЕНЬШЕ · ВЫБЕРИ ЧИСЛО");
            var buttons = new System.Collections.Generic.List<Button>();
            RectTransform? row = null;
            for (int value = 1; value <= maximum; value++)
            {
                int chosen = value;
                if ((value - 1) % 3 == 0) row = AutoRow("ThresholdRow" + (value - 1) / 3, content!, 58 * scale);
                Button button = AutoRowButton("AutoThreshold-" + value, row!, (card.threshold == value ? "✓ " : "") + value, () =>
                {
                    if (!canEdit() || card.condition != condition) return;
                    card.threshold = chosen; changed();
                });
                button.GetComponent<Image>().color = card.threshold == value ? new Color32(217, 232, 255, 255) : autoPaper;
                buttons.Add(button);
            }
            return buttons.ToArray();
        }
        private Slider Auto11ReplayPosition(int frames, AutomaticsReplayControls controls)
        {
            RectTransform root = Rect("ReplayPosition", content!);
            root.gameObject.AddComponent<LayoutElement>().preferredHeight = 54 * scale;
            Image hit = root.gameObject.AddComponent<Image>(); hit.color = new Color(0, 0, 0, .01f);
            Slider slider = root.gameObject.AddComponent<Slider>();
            slider.wholeNumbers = true; slider.minValue = 0; slider.maxValue = frames - 1;
            Image track = AutoSurface("Track", root, new Color32(170, 165, 151, 255));
            track.rectTransform.anchorMin = new Vector2(0, .42f); track.rectTransform.anchorMax = new Vector2(1, .58f);
            track.rectTransform.offsetMin = new Vector2(16, 0); track.rectTransform.offsetMax = new Vector2(-16, 0);
            RectTransform fillArea = Rect("FillArea", root);
            fillArea.anchorMin = new Vector2(0, .42f); fillArea.anchorMax = new Vector2(1, .58f);
            fillArea.offsetMin = new Vector2(16, 0); fillArea.offsetMax = new Vector2(-16, 0);
            Image fill = AutoSurface("Fill", fillArea, autoBlue); Stretch(fill.rectTransform); slider.fillRect = fill.rectTransform;
            RectTransform handleArea = Rect("HandleArea", root); Stretch(handleArea, 16);
            Image handle = AutoSurface("Handle", handleArea, autoBlue);
            handle.rectTransform.sizeDelta = new Vector2(28 * scale, 28 * scale);
            slider.handleRect = handle.rectTransform; slider.targetGraphic = handle;
            slider.onValueChanged.AddListener(value => controls.Seek(Mathf.RoundToInt(value)));
            return slider;
        }
        private static string Auto11RewardState(string? state) => state switch
        {
            "granted" => "Начисление подтверждено. Подробности доступны в награде.",
            "zero" => "За этот бой опыт не начислен. Можно играть дальше.",
            "pending_policy" => "Награда ожидает подтверждения. Итог боя сохранён отдельно.",
            "ineligible" => "Этот результат без награды. Новая игра остаётся доступна.",
            _ => "Начисление пока не подтверждено. Суммы не предполагаем."
        };
        private static string Auto11FinishReason(string state, string? reason)
        {
            if (state == "cancelled") return reason == "waiting_expired" ? "Участники не успели подготовиться. Бой не начался." : "Бой отменён. Подтверждённой победы здесь нет.";
            if (state == "interrupted") return reason == "server_restart" ? "Бой прерван при перезапуске сервера. Победителя не определяем по догадке." :
                reason == "clock_unproven" ? "Время боя не удалось подтвердить. Раунд прерван." : "Бой прервался. Показан только подтверждённый итог.";
            return reason switch
            {
                "knockout" => "Бой закончился по запасу прочности роботов.",
                "tick_limit" => "Завершены все 60 тиков боя.",
                _ => "Показан полученный итог этого боя."
            };
        }
        private void Auto11Receipt(Receipt receipt)
        {
            Image card = AutoSurface("AutoReceipt", content!, autoPaper); AutoStack(card.rectTransform, 12);
            bool accepted = receipt.status == "accepted";
            string status = accepted ? Auto11RewardState(receipt.reward_state) : receipt.status == "pending_review" ? "Награда ещё проверяется. Начисление пока не подтверждено." :
                receipt.status == "partial" ? "Получен частичный результат. Подтверждение начисления уточняется." : "Начисление не подтверждено. Итог боя доступен отдельно.";
            AutoText("AutoReceiptStatus", card.transform, status, 18, FontStyle.Bold);
            if (accepted && receipt.reward_state == "granted")
                AutoText("AutoReceiptAmounts", card.transform, "Опыт: +" + receipt.xp_delta + " · Искры: +" + receipt.sparks_delta, 20, FontStyle.Bold);
            AutoText("AutoReceiptReplay", card.transform, "Просмотр награды и повтора не начисляет результат ещё раз.", 14);
        }

        private void AutoModuleIcon(Transform parent, string module, Color color)
        {
            RectTransform icon = Rect("Icon-" + module, parent);
            icon.anchorMin = icon.anchorMax = new Vector2(0, .5f); icon.pivot = new Vector2(0, .5f);
            icon.anchoredPosition = new Vector2(10, 0); icon.sizeDelta = new Vector2(48, 48);
            if (module == "move" || module == "dash")
            {
                Image wheel = AutoSurface("Wheel", icon, color); Stretch(wheel.rectTransform, 6);
                Image hub = AutoSurface("Hub", wheel.transform, autoPaper); Stretch(hub.rectTransform, 6);
                if (module == "dash")
                {
                    Text dash = Label("Dash", hub.transform, ">>", Mathf.RoundToInt(12 * scale));
                    dash.color = color; dash.alignment = TextAnchor.MiddleCenter; Stretch(dash.rectTransform);
                }
            }
            else
            {
                Text glyph = Label("ModuleSymbol", icon, module == "impulse" ? "◎" : module == "shield" ? "◇" : "+", Mathf.RoundToInt(30 * scale));
                glyph.alignment = TextAnchor.MiddleCenter; glyph.color = color; glyph.fontStyle = FontStyle.Bold; Stretch(glyph.rectTransform);
            }
        }

        // HUD state belongs to one UI generation; replay updates only this instance.
        private sealed class AutoArenaHud
        {
            internal readonly Text[] Titles = new Text[2], Hp = new Text[2], Energy = new Text[2];
            internal readonly Image[] Panels = new Image[2];
            internal readonly RawImage[] Portraits = new RawImage[2];
            internal AutomaticsWorkshopView? PortraitSource;
            internal readonly RectTransform[] HpFill = new RectTransform[2], EnergyFill = new RectTransform[2];
            internal Text Time = null!, Tick = null!;
            internal RectTransform Progress = null!;
            internal void ShowRobot(int seat, bool mine, long? hp, long? energy)
            {
                if (PortraitSource != null && Portraits[seat] != null) PortraitSource.AttachPortrait(Portraits[seat], seat, mine);
                if (Panels[seat] != null) Auto26Surface(Panels[seat], mine ? "ivory-selected" : "ivory-error");
                Titles[seat].text = mine ? "ТВОЙ РОБОТ" : "СОПЕРНИК";
                Titles[seat].color = mine ? new Color32(34, 91, 218, 255) : AutoCoral;
                Hp[seat].text = "HP " + (hp?.ToString(CultureInfo.InvariantCulture) ?? "—") + "/12";
                Energy[seat].text = "E " + (energy?.ToString(CultureInfo.InvariantCulture) ?? "—") + "/6";
                Fill(HpFill[seat], hp.HasValue ? hp.Value / 12f : 0);
                Fill(EnergyFill[seat], energy.HasValue ? energy.Value / 6f : 0);
            }
            internal void ShowTick(long? tick)
            {
                Time.text = tick.HasValue ? ((60 - tick.Value) * .5).ToString("0.#", CultureInfo.InvariantCulture) + " с" : "—";
                Tick.text = tick.HasValue ? "ТИК " + tick.Value + " / 60" : "ЖДЁМ ТИК";
                Fill(Progress, tick.HasValue ? tick.Value / 60f : 0);
            }
            internal void Show(AutomaticsReplayFrame frame, long self)
            {
                for (int i = 0; i < 2; i++) ShowRobot(i, i == self, frame.Robots[i].Hp, frame.Robots[i].Energy);
                ShowTick(frame.Tick);
            }
            private static void Fill(RectTransform rect, float value)
            {
                rect.anchorMax = new Vector2(Mathf.Clamp01(value), 1);
                rect.offsetMin = rect.offsetMax = Vector2.zero;
            }
        }

        private AutoArenaHud AutoBuildArenaHud()
        {
            var hud = new AutoArenaHud();
            RectTransform row = AutoRow("AutomaticsTeamHUD", content!, scale > 1.25f ? 116 : 84);
            autoWorkshop ??= gameObject.AddComponent<AutomaticsWorkshopView>(); hud.PortraitSource = autoWorkshop;
            for (int seat = 0; seat < 2; seat++)
            {
                Image panel = AutoSurface("Team" + seat, row, autoPaper);
                panel.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1; hud.Panels[seat] = panel;
                AutoStack(panel.rectTransform, 8); panel.GetComponent<VerticalLayoutGroup>().spacing = 4;
                hud.Titles[seat] = AutoText("TeamTitle", panel.transform, "", 12, FontStyle.Normal);
                hud.Titles[seat].font = Resources.Load<Font>("UiPolish28Home/Fonts/RobotoCondensed-600") ?? BookFont28("Rubik-700"); hud.Titles[seat].alignment = TextAnchor.MiddleCenter;
                hud.Titles[seat].horizontalOverflow = HorizontalWrapMode.Overflow;
                hud.Titles[seat].GetComponent<LayoutElement>().minHeight = 16 * scale;
                RectTransform readouts = AutoRow("TeamReadouts33-" + seat, panel.transform, 44 * scale);
                readouts.GetComponent<HorizontalLayoutGroup>().spacing = 6;
                readouts.GetComponent<HorizontalLayoutGroup>().childForceExpandHeight = false;
                readouts.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleLeft;
                RectTransform portraitRect = Rect("AutoPortrait28-" + seat, readouts);
                hud.Portraits[seat] = portraitRect.gameObject.AddComponent<RawImage>(); hud.Portraits[seat].raycastTarget = false;
                var portraitSize = portraitRect.gameObject.AddComponent<LayoutElement>();
                portraitSize.minWidth = portraitSize.preferredWidth = 32; portraitSize.flexibleWidth = 0;
                portraitSize.minHeight = portraitSize.preferredHeight = 32;
                // Large text gives its full column to real numbers; the same stock portrait remains owned for cleanup.
                portraitRect.gameObject.SetActive(scale <= 1.25f);
                RectTransform numbers = Rect("TeamNumbers33-" + seat, readouts);
                numbers.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
                AutoStack(numbers, 0); numbers.GetComponent<VerticalLayoutGroup>().spacing = 2;
                hud.Hp[seat] = AutoText("Hp", numbers, "", 11); hud.Hp[seat].font = BookFont28("Rubik-500");
                hud.Hp[seat].horizontalOverflow = HorizontalWrapMode.Overflow; hud.Hp[seat].GetComponent<LayoutElement>().minHeight = 14 * scale;
                hud.HpFill[seat] = AutoMeter("HpBar", numbers, new Color32(80, 165, 72, 255));
                hud.HpFill[seat].parent.GetComponent<LayoutElement>().preferredHeight = 4 * scale;
                hud.Energy[seat] = AutoText("Energy", numbers, "", 11); hud.Energy[seat].font = BookFont28("Rubik-400");
                hud.Energy[seat].horizontalOverflow = HorizontalWrapMode.Overflow; hud.Energy[seat].GetComponent<LayoutElement>().minHeight = 14 * scale;
                hud.EnergyFill[seat] = AutoMeter("EnergyBar", numbers, new Color32(55, 161, 224, 255));
                hud.EnergyFill[seat].parent.GetComponent<LayoutElement>().preferredHeight = 4 * scale;
            }
            RectTransform clock = Rect("AutomaticsClock", scale > 1.25f ? content! : row);
            var clockLayout = scale > 1.25f ? (HorizontalOrVerticalLayoutGroup)clock.gameObject.AddComponent<HorizontalLayoutGroup>() : clock.gameObject.AddComponent<VerticalLayoutGroup>();
            clockLayout.childAlignment = TextAnchor.MiddleCenter; clockLayout.spacing = 4;
            clockLayout.childControlWidth = clockLayout.childControlHeight = true;
            clockLayout.childForceExpandHeight = false; clockLayout.padding = new RectOffset(0, 0, 4, 4);
            var clockSize = clock.gameObject.AddComponent<LayoutElement>();
            if (scale > 1.25f) clockSize.preferredHeight = 44;
            else { clock.SetSiblingIndex(1); clockSize.minWidth = clockSize.preferredWidth = 48; clockSize.flexibleWidth = 0; }
            hud.Time = AutoText("Seconds", clock, "—", 20);
            hud.Time.font = BookFont28("Rubik-900"); hud.Time.fontStyle = FontStyle.Normal; hud.Time.color = autoInk; hud.Time.alignment = TextAnchor.MiddleCenter;
            hud.Time.GetComponent<LayoutElement>().minHeight = 24 * scale;
            hud.Tick = AutoText("Tick", clock, "", 11); hud.Tick.GetComponent<LayoutElement>().minHeight = 14 * scale;
            hud.Tick.alignment = TextAnchor.MiddleCenter; hud.Tick.color = autoInk;
            hud.Progress = AutoMeter("TickProgress", content!, autoBlue);
            return hud;
        }

        private RectTransform AutoMeter(string name, Transform parent, Color color)
        {
            Image track = AutoSurface(name, parent, new Color32(216, 207, 190, 255));
            track.gameObject.AddComponent<LayoutElement>().preferredHeight = 6 * scale;
            Image fill = AutoSurface("Fill", track.transform, color);
            fill.rectTransform.anchorMin = Vector2.zero; fill.rectTransform.anchorMax = Vector2.zero;
            fill.rectTransform.offsetMin = fill.rectTransform.offsetMax = Vector2.zero;
            return fill.rectTransform;
        }
    }
}
