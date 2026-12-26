#nullable enable
using System;
using System.Linq;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.Wire;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Dvoroviki.R1.Presentation
{
    public sealed partial class R1Panel
    {
        private R1LocalProfile? draft20Profile;
        private AutomaticsDraft20Store? draft20Store;
        private AutomaticsDraft20Record? draft20Record;
        private AutomaticsBlueprint? draft20Blueprint;
        private string draft20Status = string.Empty;
        private bool draft20Unsaved;
        private enum Draft21ExplicitSaveResult { None, Saved, Failed }
        private Draft21ExplicitSaveResult draft21ExplicitSaveResult;

        private void ShowAutomaticsDraft20()
        {
            if (local == null || busy) return;
            draft20Profile = local;
            draft20Store = new AutomaticsDraft20Store(local);
            draft20Record = draft20Store.Load();
            draft20Blueprint = draft20Record.Blueprint;
            draft20Status = draft20Record.Message;
            draft20Unsaved = false;
            draft21ExplicitSaveResult = Draft21ExplicitSaveResult.None;
            RenderAutomaticsDraft20();
        }

        private bool Draft20Context() => this != null && isActiveAndEnabled && IsOpen && !busy &&
            draft20Profile != null && ReferenceEquals(local, draft20Profile) && slot == draft20Profile.Slot;

        private bool SaveAutomaticsDraft20(AutomaticsBlueprint changed)
        {
            if (!Draft20Context() || draft20Store == null || draft20Record?.CanWrite != true) return false;
            // An edit/autosave must not inherit confirmation of an earlier
            // explicit click. Opening a stored draft also starts without it.
            draft21ExplicitSaveResult = Draft21ExplicitSaveResult.None;
            draft20Blueprint = changed;
            try
            {
                draft20Record = draft20Store.Save(draft20Record, changed);
                draft20Blueprint = draft20Record.Blueprint;
                draft20Unsaved = false;
                draft20Status = "Черновик сохранён на этом устройстве для текущего профиля. Для боя его ещё должен принять сервер.";
                return true;
            }
            catch (Exception)
            {
                // Keep the in-memory edits and old protected record; never print
                // raw storage/auth diagnostics or pretend that a write succeeded.
                draft20Status = "Изменения видны, но сохранить их не удалось. Не закрывай мастерскую, если хочешь повторить сохранение. Другие сохранения не удалены.";
                draft20Unsaved = true;
                return false;
            }
        }

        private void RenderAutomaticsDraft20()
        {
            if (!Draft20Context()) return;
            page = "auto-local-draft20";
            Begin("Автоматика · мастерская без сети", false);
            SetAutomaticsStyle(true);
            AutoEyebrow("ЛОКАЛЬНЫЙ ЧЕРНОВИК · БЕЗ БОЯ И НАГРАД");
            Paragraph("Собери базового робота из бесплатных модулей и задай две карточки по порядку. Здесь нет боя с ботом, XP и Искр. Для настоящего боя нужны два игрока и подтверждение сервера.", 14);
            AutoStatus(draft20Status, draft20Record?.CanWrite == true && !draft20Unsaved);
            AutomaticsBlueprint? blueprint = draft20Blueprint;
            if (blueprint == null || draft20Record?.CanWrite != true)
            {
                Paragraph("Исходная запись оставлена на устройстве. Мастерская не заменяет неизвестную версию новым роботом.", 14);
                ActionButton("Draft20Games", "К играм", ShowC08Games);
                return;
            }
            AutoBudget(blueprint);
            AutoBuilderStage(blueprint); // Existing accepted temporary workshop assets; no simulation.
            Func<bool> view = CaptureSocialView(false);
            bool Current() => Draft20Context() && view() && ReferenceEquals(draft20Blueprint, blueprint);
            if (draft20Unsaved)
                ActionButton("Draft20ReopenSaved", "Открыть сохранённый вариант · несохранённые изменения заменятся", () =>
                { if (Current()) ShowAutomaticsDraft20(); });
            AutoEyebrow("МОДУЛИ · ЦЕНА В БЮДЖЕТЕ, НЕ ПОКУПКА");
            foreach (string module in R1AutomaticsProgram.Actions)
            {
                string chosen = module;
                bool installed = blueprint.modules.Contains(module);
                bool mandatory = module == "move" || module == "impulse";
                string label = AutoName(module) + " · " + R1AutomaticsProgram.BudgetCosts[module] +
                    (installed ? mandatory ? " · основной" : " · снять" : " · добавить бесплатно");
                Button button = ActionButton("Draft20Module-" + module, label, () =>
                {
                    if (!Current() || installed && mandatory) return;
                    if (!installed && blueprint.modules.Length >= 8)
                    { draft20Status = "Сначала убери лишнюю запись модуля. Исходный черновик сохранён."; RenderAutomaticsDraft20(); return; }
                    AutomaticsBlueprint copy = AutomaticsDraft20Store.Copy(blueprint);
                    copy.modules = installed ? copy.modules.Where(item => item != chosen).ToArray() : copy.modules.Concat(new[] { chosen }).ToArray();
                    SaveAutomaticsDraft20(copy); RenderAutomaticsDraft20();
                });
                AutoGuardButton(button, !installed || !mandatory);
                if (!installed || !mandatory) button.gameObject.AddComponent<AutomaticsDraftEditGuard>().Bind(Current, new[] { button });
            }
            for (int index = 0; index < blueprint.modules.Length; index++)
            {
                int chosen = index;
                if (R1AutomaticsProgram.Actions.Contains(blueprint.modules[index]) && Array.IndexOf(blueprint.modules, blueprint.modules[index]) == index) continue;
                Button remove = ActionButton("Draft20RemoveInvalid-" + index, "Убрать неизвестную или повторную запись модуля " + (index + 1), () =>
                {
                    if (!Current()) return;
                    AutomaticsBlueprint copy = AutomaticsDraft20Store.Copy(blueprint);
                    copy.modules = copy.modules.Where((item, itemIndex) => itemIndex != chosen).ToArray();
                    SaveAutomaticsDraft20(copy); RenderAutomaticsDraft20();
                });
                remove.gameObject.AddComponent<AutomaticsDraftEditGuard>().Bind(Current, new[] { remove });
            }
            AutoEyebrow("ПРОГРАММА · ПЕРВАЯ ПОДХОДЯЩАЯ КАРТОЧКА");
            AutomaticsDraftCheck check = R1AutomaticsProgram.Check(blueprint);
            for (int index = 0; index < blueprint.cards.Length; index++)
            {
                int chosen = index;
                AutomaticsCard card = blueprint.cards[index];
                string caption = (index + 1) + ". " + AutoConditionCaption(card, index) + " → " + AutoName(card.action);
                if (index == 1 && blueprint.cards[0].condition == "always")
                    caption += "\nНе выполняется: первая карточка «Всегда» срабатывает раньше.";
                if (check.CardProblems[index].Count > 0) caption += "\n" + string.Join(" ", check.CardProblems[index]);
                Button edit = ActionButton("Draft20Card-" + index, caption, () => { if (Current()) ShowAutomaticsDraft20Card(chosen); });
                edit.gameObject.AddComponent<AutomaticsDraftEditGuard>().Bind(Current, new[] { edit });
            }
            if (blueprint.cards[0].condition == "always")
                Paragraph("Чтобы сначала проверить условие второй карточки, поставь её первой кнопкой ниже. Перестановка выполняется только по твоему нажатию.", 14);
            Button swap = ActionButton("Draft20Swap", blueprint.cards[0].condition == "always" ?
                "Поставить карточку 2 первой · 1 ↔ 2" : "1 ↔ 2 · поменять порядок", () =>
            {
                if (!Current()) return;
                AutomaticsBlueprint copy = AutomaticsDraft20Store.Copy(blueprint);
                copy.cards = copy.cards.Reverse().ToArray(); SaveAutomaticsDraft20(copy); RenderAutomaticsDraft20();
            });
            swap.gameObject.AddComponent<AutomaticsDraftEditGuard>().Bind(Current, new[] { swap });
            foreach (string problem in check.Problems) AutoStatus(problem, false);
            string saveCaption = "СОХРАНИТЬ ЧЕРНОВИК";
            if (draft21ExplicitSaveResult == Draft21ExplicitSaveResult.Saved)
                saveCaption += "\nСохранено по кнопке на этом устройстве.";
            else if (draft21ExplicitSaveResult == Draft21ExplicitSaveResult.Failed)
                saveCaption += "\nНе удалось сохранить. Правки остаются на экране; повтори нажатие.";
            Button save = AutoPrimary("Draft20Save", saveCaption, () =>
            {
                if (!Current()) return;
                bool saved = SaveAutomaticsDraft20(AutomaticsDraft20Store.Copy(blueprint));
                draft21ExplicitSaveResult = saved ? Draft21ExplicitSaveResult.Saved : Draft21ExplicitSaveResult.Failed;
                RenderAutomaticsDraft20();
                // Rebuild keeps every existing view/profile/blueprint guard.
                // Reveal the NEW measured button, never a destroyed old view
                // or the top status: the click result remains in this viewport.
                Button? result = visibleButtons.FirstOrDefault(button => button != null && button.name == "Draft20Save");
                if (result != null && Draft20Context() && page == "auto-local-draft20") Reveal(result.transform);
            }, true);
            save.gameObject.AddComponent<AutomaticsDraftEditGuard>().Bind(Current, new[] { save });
            Paragraph(draft20Unsaved ? "Последние изменения пока только на экране. Повтори сохранение или явно открой сохранённый вариант." :
                "Изменения сохраняются после выбора. Даже недопустимая сборка остаётся черновиком: исправь отмеченные причины перед применением в матче.", 13);
            ActionButton("Draft20Games", draft20Unsaved ? "К играм · несохранённые изменения не останутся" : "К играм · черновик остаётся", ShowC08Games);
        }

        private void ShowAutomaticsDraft20Card(int index)
        {
            if (!Draft20Context() || draft20Blueprint == null || index < 0 || index >= 2) return;
            AutomaticsBlueprint blueprint = draft20Blueprint;
            AutomaticsCard card = blueprint.cards[index];
            page = "auto-local-card20"; Begin("Карточка " + (index + 1) + " · черновик"); SetAutomaticsStyle(true);
            Func<bool> view = CaptureSocialView(false);
            bool Current() => Draft20Context() && view() && ReferenceEquals(draft20Blueprint, blueprint);
            void Change(Action<AutomaticsCard> edit)
            {
                if (!Current()) return;
                AutomaticsBlueprint copy = AutomaticsDraft20Store.Copy(blueprint); edit(copy.cards[index]);
                SaveAutomaticsDraft20(copy); ShowAutomaticsDraft20Card(index);
            }
            foreach (string problem in R1AutomaticsProgram.Check(blueprint).CardProblems[index]) AutoStatus(problem, false);
            AutoEyebrow("КОГДА ВЫПОЛНЯТЬ");
            foreach (string condition in R1AutomaticsProgram.Conditions)
            {
                string chosen = condition;
                Button choice = ActionButton("Draft20Condition-" + condition, (card.condition == condition ? "✓ " : "") + AutoName(condition),
                    () => Change(target => R1AutomaticsProgram.SetCondition(target, chosen)));
                choice.gameObject.AddComponent<AutomaticsDraftEditGuard>().Bind(Current, new[] { choice });
            }
            // The existing threshold widget edits only its supplied card. Supply
            // a detached copy, then persist the complete local draft explicitly.
            AutomaticsCard threshold = AutomaticsDraft20Store.Copy(blueprint).cards[index];
            Button[] thresholds = Auto11ThresholdChoices(threshold, Current, () => Change(target => target.threshold = threshold.threshold));
            foreach (Button button in thresholds) button.gameObject.AddComponent<AutomaticsDraftEditGuard>().Bind(Current, new[] { button });
            AutoEyebrow("ДЕЙСТВИЕ · ТОЛЬКО УСТАНОВЛЕННЫЙ МОДУЛЬ");
            foreach (string action in R1AutomaticsProgram.Actions.Where(item => blueprint.modules.Contains(item)))
            {
                string chosen = action;
                Button choice = ActionButton("Draft20Action-" + action, (card.action == action ? "✓ " : "") + AutoName(action),
                    () => Change(target => target.action = chosen));
                choice.gameObject.AddComponent<AutomaticsDraftEditGuard>().Bind(Current, new[] { choice });
            }
            AutoPrimary("Draft20CardDone", "К РОБОТУ", RenderAutomaticsDraft20, true);
        }

        private void OfferAutomaticsDraft20Apply(MatchSnapshot state)
        {
            if (local == null || match == null || credentials == null) return;
            var store = new AutomaticsDraft20Store(local);
            AutomaticsDraft20Record saved = store.Load();
            if (saved.State != AutomaticsDraft20State.Loaded || saved.Blueprint == null || !R1AutomaticsProgram.Check(saved.Blueprint).Valid) return;
            R1MatchConnection connection = match;
            R1LocalProfile selected = local;
            string expectedMatch = state.match_id;
            long expectedSeat = state.self_seat;
            MatchReference? reference = selected.RestoreMatch();
            Func<bool> view = CaptureSocialView();
            bool Current() => this != null && isActiveAndEnabled && view() && !busy &&
                ReferenceEquals(match, connection) && ReferenceEquals(local, selected) && credentials != null &&
                connection.ProfileKey == credentials.ProfileKey && selected.ProfileKey == credentials.ProfileKey &&
                reference?.match_id == expectedMatch && reference.seat == expectedSeat &&
                AutomaticsDraft20Apply.Allowed(connection.Projection.Current, expectedMatch, expectedSeat,
                    reference.rules_version, connection.Connected, connection.HasFreshSnapshot,
                    connection.CommandPending, saved.Blueprint);
            Button apply = ActionButton("ApplyAutomaticsDraft20", "Применить локальный черновик к этому матчу", () =>
            {
                if (!Current()) return;
                AutomaticsDraft20Record current = store.Load();
                MatchReference? latestReference = selected.RestoreMatch();
                if (current.Blueprint == null || !JToken.DeepEquals(saved.Original, current.Original) ||
                    latestReference?.match_id != expectedMatch || latestReference.seat != expectedSeat ||
                    latestReference.rules_version != reference!.rules_version || !Current())
                { feedback = "Черновик изменился. Проверь актуальную сборку перед применением."; ShowMatch(); return; }
                try
                {
                    AutomaticSubmission checkedSubmission = R1AutomaticsProgram.Submit(current.Blueprint);
                    RequireAutoEditable();
                    autoDraft = checkedSubmission.blueprint;
                    SaveAutoDraft();
                    if (Current()) SubmitAutoDraft(false); // Existing guarded command, no ready/join/login.
                }
                catch (Exception)
                { feedback = "Применение остановлено. Черновик сохранён; проверь состояние этого матча."; ShowMatch(); }
            });
            apply.gameObject.AddComponent<AutomaticsDraftEditGuard>().Bind(Current, new[] { apply });
            Paragraph("Применение — отдельная команда серверу. Локальное сохранение не означает, что сборка уже принята для боя.", 13);
        }
    }
}
