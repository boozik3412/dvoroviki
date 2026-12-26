#nullable enable
using System;
using Dvoroviki.Activity.Client;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.Platform;

namespace Dvoroviki.R1.Presentation
{
    public sealed partial class R1Panel
    {
        private R1MeasuredWalkSession? walk;
        private string walkView = string.Empty;
        private bool notificationPermissionRequested;
        private WalkActivityPermission40 activityPermission40 = new WalkActivityPermission40();
        private Func<bool>? activityPermissionView40;
        private bool activitySettingsPending40, activitySettingsLeft40;
#if UNITY_EDITOR
        private Func<CounterAvailability>? activityCapabilityForTests40;
#endif
        private CounterAvailability WalkCapability40(R1MeasuredWalkSession selected)
        {
#if UNITY_EDITOR
            if (activityCapabilityForTests40 != null) return activityCapabilityForTests40();
#endif
            return selected.Capability;
        }
        private bool ActivityPermissionPending40 => activityPermission40.Pending || activitySettingsPending40;
        private bool walkDetailsOpen;
        private void ShowMeasuredWalk() => RenderMeasuredWalk(false);
        private Func<bool> CaptureWalkOperation(R1MeasuredWalkSession? selected, bool bindSession = true)
        {
            Func<bool> view = CaptureSocialView(bindSession);
            long operation = activeUiOperation;
            return () => view() && activeUiOperation == operation && ReferenceEquals(walk, selected);
        }
        private void RenderMeasuredWalk(bool preserveScroll)
        {
            page = "walk"; Begin("Измеренная прогулка", !preserveScroll);
            Func<bool> screen = CaptureSocialView(credentials != null);
            if (credentials == null)
            {
                bool retained = walk != null && walk.State != "idle";
                Paragraph(retained ? "Есть сохранённое состояние прогулки" : "Подготовка прогулки", 20);
                Paragraph(retained ? "Подключи прежний профиль, чтобы проверить этот интервал. Повторный старт вместо него не создаётся." :
                    "Для начала нужен твой подключённый профиль. Один телефон измеряет шаги одного носителя.", 16);
                if (LocalServerAvailable)
                    CareWalkButton("WalkConnect", "Подключить свой профиль", screen, () => Run(async () =>
                    {
                        Func<bool> current = CaptureWalkOperation(walk, false);
                        await AwaitWalkAction(current, ConnectProfile);
                        ShowMeasuredWalk();
                    }), true);
                else Paragraph("Подключение для измеренной прогулки сейчас недоступно. Забота, истории и задачи остаются доступны.", 16);
                CareWalkButton("WalkBack", "К занятиям", screen, () => Show("menu"), !LocalServerAvailable);
                return;
            }
            walk ??= new R1MeasuredWalkSession(local!, api!, codec!);
            R1MeasuredWalkSession selected = walk;
            bool Current() => screen() && ReferenceEquals(walk, selected);
            CounterAvailability capability = WalkCapability40(selected);
            string state = selected.State;
            bool canStart = !selected.IsLegacy && (state == "idle" || state == "acknowledged" || state == "starting_lease" ||
                state == "native_start_unconfirmed" || state == "interrupted") && capability == CounterAvailability.Ready && !ActivityPermissionPending40;
            bool canFinish = state != "idle" && state != "starting_lease";
            walkView = WalkViewKey(selected);
            Paragraph(WalkStageTitle(state, selected.IsLegacy), 20);
            Paragraph("Один телефон — один носитель. Измерение остаётся у выбранного профиля.", 14);
            if (selected.HasBaseline)
                Paragraph("Измерено датчиком: " + selected.MeasuredSteps, 24);
            else Paragraph("Исходная отметка датчика пока не получена. Число шагов не подставляем.", 16);
            if (state == "measuring" && selected.HasBaseline)
                Paragraph("Телефон можно заблокировать и убрать. Служба продолжит измерение; смотреть на экран во время движения не нужно.", 18);
            else if (state == "starting_native")
                Paragraph("Сделай несколько подготовительных шагов, чтобы датчик дал свежую исходную отметку. Ручной подсчёт вводить не нужно.", 16);
            else if (state == "closing")
                Paragraph("Завершаем измерение и сохраняем пришедшие события. Можно проверить завершение; новый интервал пока не создаётся.", 16);
            else if (state == "pending")
                Paragraph("Измерение сохранено на телефоне. Проверка отправит тот же результат, без второй награды.", 16);
            else if (state == "native_start_unconfirmed")
                Paragraph("Запуск службы пока не подтверждён. Сохранённый старт не потерян; повтор относится к нему же.", 16);
            if (selected.IsLegacy) Paragraph("Остался результат предыдущей версии. Сначала проверим его — в новую прогулку он не переносится.", 16);
            if (selected.Interruption.Length > 0)
                Paragraph("Есть разрыв измерения или журнал временно недоступен. Известная часть сохранена; отсутствующие шаги не добавляем.", 16);
            if (selected.ReceiptId.Length > 0) Paragraph(WalkReceiptCaption(selected.ReceiptStatus, selected.ReceiptRewardState), 16);

            void StartWalk() => Run(async () =>
            {
                Func<bool> current = CaptureWalkOperation(selected);
                RequireWalkView(current);
                R1LocalProfile owner = local!; var session = credentials!; var cancel = lifetime.Token;
                signer ??= R1PlatformSecurity.DeviceProof(owner.DeviceRoot, owner.ProfileKey == null);
                var proof = signer;
                await AwaitWalkAction(current, () => selected.Start(session, proof!, Catalogue.Events[0].Region, cancel));
                ShowMeasuredWalk();
            });
            void FinishWalk() => Run(async () =>
            {
                Func<bool> current = CaptureWalkOperation(selected);
                RequireWalkView(current);
                R1LocalProfile owner = local!; var session = credentials!; var cancel = lifetime.Token;
                signer ??= R1PlatformSecurity.DeviceProof(owner.DeviceRoot, false);
                var proof = signer;
                var receipt = await AwaitWalkReply(current, () => selected.Finish(session, proof!, cancel));
                feedback = WalkReceiptCaption(receipt.status, receipt.reward_state);
                profile = owner.CachedProfile; ShowMeasuredWalk();
            });
            bool finishingPrimary = canFinish && (selected.IsLegacy || state != "acknowledged" && state != "interrupted" && state != "native_start_unconfirmed" || !canStart);
            if (finishingPrimary)
                CareWalkButton("WalkFinish", WalkFinishCaption(state), () => Current() && selected.State == state, FinishWalk, true);
            else if (canStart)
                CareWalkButton("WalkStart", WalkStartCaption(state), () => Current() && selected.State == state && WalkCapability40(selected) == CounterAvailability.Ready && !ActivityPermissionPending40, StartWalk, true);
            else if (capability == CounterAvailability.PermissionRequired)
                WalkActivityPermission(selected, Current, true);
            else
            {
                Paragraph(capability == CounterAvailability.PermissionRequired ?
                    "Разрешение на шаги не предоставлено. Это нормально: другие занятия доступны. После изменения системного выбора вернись сюда." :
                    "Датчик шагов пока недоступен. Можно выбрать другое занятие и вернуться позже.", 16);
            }
            CareWalkButton("WalkDetails", walkDetailsOpen ? "Скрыть подробности" : "Подробности и разрешения", Current,
                () => { walkDetailsOpen = !walkDetailsOpen; RenderMeasuredWalk(true); });
            if (walkDetailsOpen)
            {
                Paragraph("Один телефон — один носитель. При смене носителя прежний интервал завершается; измерение не переходит другому профилю.", 14);
                Paragraph("Датчик: " + (capability == CounterAvailability.Ready ? "готов" : capability == CounterAvailability.PermissionRequired ? "нужно разрешение" : "недоступен"), 14);
                if (capability == CounterAvailability.PermissionRequired && (canStart || canFinish))
                    WalkActivityPermission(selected, Current, false);
                if (capability == CounterAvailability.Ready && !selected.NotificationGranted && !notificationPermissionRequested)
                {
                    Paragraph("Уведомление помогает завершить прогулку. Оно необязательно для самого подсчёта; системный выбор остаётся за тобой.", 14);
                    CareWalkButton("WalkNotificationPermission", "Разрешить уведомление прогулки", Current, () =>
                    { notificationPermissionRequested = true; selected.RequestNotificationPermission(); feedback = "Выбор в системном окне остаётся за тобой."; RenderMeasuredWalk(true); });
                }
                if (canFinish && !finishingPrimary)
                    CareWalkButton("WalkFinish", WalkFinishCaption(state), () => Current() && selected.State == state, FinishWalk);
                if (selected.LeaseId.Length > 0)
                    CareWalkButton("WalkEquipmentSnapshot", "Состав и экипировка этой прогулки", Current, () => Run(async () =>
                    {
                        string leaseId = selected.LeaseId;
                        Func<bool> scope = CaptureWalkOperation(selected);
                        bool CurrentLease() => scope() && selected.LeaseId == leaseId;
                        RequireWalkView(CurrentLease);
                        var client = E02; var session = credentials!; var cancel = lifetime.Token;
                        var snapshot = await AwaitWalkReply(CurrentLease, () => client.ActivitySnapshot(leaseId, session, cancel));
                        if (snapshot.lease_id != leaseId) throw new R1ApiException("protocol_error", 0);
                        page = "walk-equipment"; Begin("Зафиксировано при старте");
                        Func<bool> snapshotView = CaptureSocialView();
                        Paragraph("Состав относится именно к этой прогулке. Он не подтверждает физические шаги.", 14);
                        Paragraph(snapshot.loadout_binding_state == "bound" ? "Привязка состава подтверждена." : "Состояние привязки состава получено; новых назначений не делаем.", 14);
                        foreach (var hero in snapshot.heroes) Paragraph("Модуль: " + (hero.module_item_id == null ? "пусто" : "зафиксирован") + " · талисман: " + (hero.talisman_item_id == null ? "пусто" : "зафиксирован"));
                        CareWalkButton("WalkSnapshotBack", "К прогулке", snapshotView, ShowMeasuredWalk);
                    }));
            }
            CareWalkButton("WalkBack", "К занятиям", Current, () => Show("menu"), !canStart && !canFinish && (capability != CounterAvailability.PermissionRequired || activityPermission40.Requested));
        }
        private void WalkActivityPermission(R1MeasuredWalkSession selected, Func<bool> current, bool primary)
        {
            if (ActivityPermissionPending40)
            {
                Paragraph(activitySettingsPending40 ? "Вернись из настроек приложения, чтобы проверить разрешение." :
                    "Ждём ответ системного окна. Прогулка ещё не начата.", 16);
                return;
            }
            bool needsSettings = activityPermission40.NeedsSettings;
            Paragraph(needsSettings ? "Системное окно больше не предлагает разрешение. Его можно изменить в настройках этого приложения. Другие занятия доступны." :
                activityPermission40.Requested ? "Разрешение не предоставлено. Можно повторить запрос по своему выбору или вернуться к занятиям." :
                "Разреши доступ к физической активности для измерения шагов. Выбор остаётся за тобой.", 16);
            if (needsSettings)
                CareWalkButton("WalkPermissionSettings40", "Открыть настройки приложения", () => current() && !ActivityPermissionPending40 && WalkCapability40(selected) == CounterAvailability.PermissionRequired, () =>
                {
                    activitySettingsPending40 = true; activitySettingsLeft40 = false;
                    if (!activityPermission40.OpenOwnSettings())
                    { activitySettingsPending40 = false; feedback = "Не удалось открыть настройки. Можно вернуться к занятиям."; }
                    RenderMeasuredWalk(true);
                    activityPermissionView40 = CaptureWalkOperation(selected);
                }, primary);
            else
                CareWalkButton("WalkPermission", activityPermission40.Requested ? "Повторить запрос разрешения" : "Разрешить измерение шагов",
                    () => current() && !ActivityPermissionPending40 && WalkCapability40(selected) == CounterAvailability.PermissionRequired, () =>
                {
                    if (!activityPermission40.Request()) return;
                    feedback = "Выбор в системном окне остаётся за владельцем телефона.";
                    RenderMeasuredWalk(true);
                    activityPermissionView40 = CaptureWalkOperation(selected);
                }, primary);
        }
        private void ApplyPermissionOutcome40(WalkPermissionResult40 outcome)
        {
            if (outcome == WalkPermissionResult40.None) return;
            Func<bool>? current = activityPermissionView40; activityPermissionView40 = null;
            if (this == null || !isActiveAndEnabled || current == null || !current()) return;
            feedback = outcome == WalkPermissionResult40.Granted ? "Разрешение предоставлено. Прогулка начнётся только после нажатия «Начать прогулку»." :
                outcome == WalkPermissionResult40.SettingsRequired ? "Разрешение можно изменить в настройках приложения. Прогулка не начата." :
                outcome == WalkPermissionResult40.Dismissed ? "Системное окно закрыто без выбора. Можно повторить запрос позже." :
                outcome == WalkPermissionResult40.Unavailable ? "Ответ о разрешении пока недоступен. Прогулка не начата." :
                "Разрешение не предоставлено. Можно повторить запрос или выбрать другое занятие.";
            walkView = string.Empty;
        }
        private void ReturnFromActivitySettings40(bool away)
        {
            if (!activitySettingsPending40) return;
            if (away) { activitySettingsLeft40 = true; return; }
            if (!activitySettingsLeft40) return;
            activitySettingsPending40 = false; activitySettingsLeft40 = false;
            ApplyPermissionOutcome40(activityPermission40.RecheckAfterSettings());
        }
        private void OnApplicationFocus(bool focused) => ReturnFromActivitySettings40(!focused);
        private static string WalkStageTitle(string state, bool legacy) => legacy ? "Сохранённая прогулка" : state switch
        {
            "idle" => "Подготовка прогулки", "starting_lease" => "Сохранённый старт ждёт подтверждения",
            "starting_native" => "Ждём исходную отметку", "measuring" => "Прогулка продолжается",
            "closing" => "Завершаем интервал", "pending" => "Результат сохранён",
            "interrupted" => "Измерение прервано", "native_start_unconfirmed" => "Проверяем запуск измерения",
            "acknowledged" => "Проверка результата завершена", _ => "Состояние прогулки уточняется"
        };
        private static string WalkStartCaption(string state) => state == "starting_lease" ? "Повторить сохранённый старт" :
            state == "interrupted" ? "Продолжить с новой исходной отметки" : state == "native_start_unconfirmed" ? "Повторить запуск службы" : "Начать прогулку";
        private static string WalkFinishCaption(string state) => state == "pending" ? "Отправить сохранённый результат" :
            state == "acknowledged" ? "Проверить сохранённый итог" : state == "closing" ? "Проверить завершение" :
            state == "starting_native" ? "Завершить подготовку" : "Закончить и подтвердить";
        private string WalkViewKey(R1MeasuredWalkSession selected) => selected.State + ":" + selected.MeasuredSteps + ":" +
            WalkCapability40(selected) + ":" + selected.HasBaseline + ":" + selected.Interruption + ":" + selected.NotificationGranted + ":" +
            selected.ReceiptId + ":" + selected.ReceiptStatus + ":" + selected.ReceiptRewardState + ":" +
            ActivityPermissionPending40 + ":" + activityPermission40.NeedsSettings + ":" + activityPermission40.Requested;
        private void TickMeasuredWalk()
        {
            ApplyPermissionOutcome40(activityPermission40.TakeResult());
            if (walk == null) return; walk.Tick();
            if (IsOpen && page == "walk" && !busy)
            {
                string key = WalkViewKey(walk);
                if (key != walkView) RenderMeasuredWalk(true);
            }
        }
        // Normal pause/lock has no stop side effect. The native service owns collection.
        private void OnApplicationPause(bool paused) { ReturnFromActivitySettings40(paused); if (!paused) walk?.Tick(); }
    }
}
