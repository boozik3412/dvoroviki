#nullable enable
using System;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.Wire;
using Newtonsoft.Json;

namespace Dvoroviki.R1.Presentation
{
    public sealed partial class R1Panel
    {
        private sealed class CareScreenContext
        {
            public CareScreenContext(R1HttpApi api, R1Credentials credentials, R1LocalProfile local, WireCodec codec,
                string slot, long generation, long revision, CancellationToken cancel)
            {
                Api = api; Credentials = credentials; Local = local; Codec = codec; Cancel = cancel;
                State = new CareViewState(api, credentials, local, credentials.ProfileKey, slot, generation, revision);
            }
            public R1HttpApi Api { get; }
            public R1Credentials Credentials { get; }
            public R1LocalProfile Local { get; }
            public WireCodec Codec { get; }
            public CancellationToken Cancel { get; }
            public CareViewState State { get; }
            public string LastReceiptStatus { get; set; } = string.Empty;
        }
        private CareScreenContext? careScreen;
        private bool CurrentCare(CareScreenContext view) => !view.Cancel.IsCancellationRequested && ReferenceEquals(codec, view.Codec) &&
            view.State.IsCurrent(careScreen?.State, IsOpen, page, api, credentials, local, profile?.profile_key, slot, channelFlow.Generation);
        private void RequireCare(CareScreenContext view)
        {
            if (!CurrentCare(view)) throw new OperationCanceledException();
            view.Api.ValidateChannelMutation(view.Credentials);
        }
        private void OpenServerCare()
        {
            if (busy) return;
            if (api == null || credentials == null || local == null || codec == null || profile == null || profile.profile_key != credentials.ProfileKey)
            { ShowAccount(); feedback = "Для серверной заботы нужен текущий сетевой профиль."; PublishFeedback(); return; }
            var view = new CareScreenContext(api, credentials, local, codec, slot, channelFlow.Generation, profile.revision, lifetime.Token);
            careScreen = view; page = "care"; feedback = string.Empty;
            RenderServerCare(view); Run(() => GuardedCare(view, () => RefreshServerCare(view)));
        }
        private async Task GuardedCare(CareScreenContext view, Func<Task> action)
        {
            try { await action(); if (!CurrentCare(view)) throw new SocialContextExpiredException(); }
            catch (Exception) when (!CurrentCare(view))
            {
                // Existing shared Run stale-continuation signal (legacy name): skip its
                // success/error feedback too; never clear a replacement care view's notice.
                throw new SocialContextExpiredException();
            }
            catch
            {
                view.State.RequestFailed(); RenderServerCare(view);
                throw; // Current authorization/network errors retain the existing Run handling.
            }
        }
        private ProtectedReceiptQueue CareQueue(CareScreenContext view) => new ProtectedReceiptQueue(view.Local.QueueRoot, view.Credentials.ProfileKey);
        private bool ObservePendingCare(CareScreenContext view)
        {
            RequireCare(view);
            view.State.ObservePending(CareQueue(view).Pending().Count(item => item.Kind == ReceiptSubmissionKind.Care));
            return view.State.PendingCare > 0;
        }
        private async Task RefreshServerCare(CareScreenContext view)
        {
            RequireCare(view); view.State.RequireRevision(profile!.revision);
            view.State.BeginRefresh(); ObservePendingCare(view); RenderServerCare(view);
            CareState actual = await view.Api.GetAsync<CareState>("/v1/profile/care-state", view.Credentials, view.Cancel);
            RequireCare(view); ObservePendingCare(view);
            bool fresh = view.State.ApplyNeeds(actual);
            RenderServerCare(view);
            if (!fresh) { feedback = "Свежие потребности ещё не получены. Обнови состояние перед новым действием."; PublishFeedback(); }
        }
        private async Task<ProfileState> RefreshCareProfile(CareScreenContext view)
        {
            RequireCare(view);
            ProfileState actual = await view.Api.GetProfileAsync(view.Credentials, view.Cancel);
            RequireCare(view);
            if (actual.profile_key != view.Credentials.ProfileKey) throw new R1ApiException("protocol_error", 0);
            view.Local.SaveSnapshot(actual); profile = actual; view.State.RequireRevision(actual.revision);
            return actual;
        }
        private async Task SubmitServerCare(CareScreenContext view, string action)
        {
            RequireCare(view);
            if (action != "feed" && action != "play" && action != "wash" && action != "rest") throw new ArgumentException("Invalid care action.");
            if (ObservePendingCare(view) || !view.State.CanSubmit) { RenderServerCare(view); return; }
            view.State.BeginAction(); RenderServerCare(view);
            ProfileState actual = await RefreshCareProfile(view);
            RequireCare(view);
            if (ObservePendingCare(view)) { view.State.RequestFailed(); RenderServerCare(view); return; }
            string id = Guid.NewGuid().ToString("D");
            var command = new Care { command_id = id, event_id = id, expected_revision = actual.revision, action = action };
            byte[] bytes = view.Codec.Encode(command);
            view.Api.StageChannelRequest("/v1/profile/care", bytes, view.Credentials, true);
            var pending = CareQueue(view);
            pending.Enqueue(id, WireContractPin.Sha256, bytes, ReceiptSubmissionKind.Care);
            view.State.Queued(id);
            Receipt result = await view.Api.ReplayAsync<Care, Receipt>("/v1/profile/care", bytes, view.Credentials, view.Cancel);
            RequireCare(view);
            if (result.event_id != id) throw new R1ApiException("protocol_error", 0);
            view.Api.ValidateChannelMutation(view.Credentials);
            pending.Acknowledge(id, result.receipt_id, Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(result)));
            view.State.Acknowledged(result);
            view.LastReceiptStatus = result.status; // Display only; acknowledgement/persistence path above is unchanged.
            RenderServerCare(view); // Confirmed receipt stays visible even if the following GET fails.
            await RefreshCareProfile(view);
            await RefreshServerCare(view);
        }
        private void RenderServerCare(CareScreenContext view)
        {
            if (!CurrentCare(view)) return;
            Begin("Забота");
            Func<bool> screen = CaptureSocialView();
            bool Current() => screen() && CurrentCare(view);
            if (view.State.Confirmation.Length > 0) Paragraph(view.LastReceiptStatus == "accepted" ? "Забота подтверждена. Спасибо за внимание к герою!" :
                view.LastReceiptStatus == "pending_review" ? "Действие получено и ждёт проверки." :
                view.LastReceiptStatus == "rejected" ? "Проверка завершена без зачёта действия. Можно спокойно продолжить занятия." :
                "Ответ сохранён. Результат действия пока не уточнён.", 18);
            Paragraph(view.State.PendingCare > 0 ? "Действие сохранено · ждёт проверки" :
                view.State.Loading ? "Получаем актуальное состояние…" :
                view.State.NeedsCurrent ? "Потребности обновлены" :
                view.State.Needs == null ? "Потребности ещё не получены" : "Показываем последние данные · нужно обновление", 18);
            CareViewState.NeedsSnapshot? needs = view.State.Needs;
            if (view.State.PendingCare > 0)
            {
                Paragraph("Сначала проверь прежний результат. Новое действие не заменит его.", 14);
                CareWalkButton("CarePendingResults", "Проверить сохранённый результат", Current, () => { careScreen = null; ShowAccount(); }, true);
            }
            bool refreshFirst = !view.State.CanSubmit && view.State.PendingCare == 0;
            if (refreshFirst)
                CareWalkButton("RefreshServerCare", "Обновить потребности", () => Current() && !view.State.Loading,
                    () => Run(() => GuardedCare(view, () => RefreshServerCare(view))), true);
            CareMeter("CareSatiety", "Сытость", needs?.Hunger, view.State.NeedsCurrent, new UnityEngine.Color32(76, 176, 154, 255));
            CareMeter("CareEnergy", "Бодрость", needs?.Energy, view.State.NeedsCurrent, new UnityEngine.Color32(90, 172, 222, 255));
            CareMeter("CareMood", "Настроение", needs?.Mood, view.State.NeedsCurrent, new UnityEngine.Color32(165, 144, 214, 255));
            string[] kinds = { "feed", "play", "wash", "rest" };
            string[] titles = { "Накормить", "Поиграть", "Привести в порядок", "Отправить отдыхать" };
            string[] notes = { "Перекус для героя", "Немного веселья вместе", "Умыться и освежиться", "Спокойная пауза" };
            for (int i = 0; i < kinds.Length; i++)
            {
                string selected = kinds[i];
                CareWalkButton("OnlineCare-" + selected, titles[i] + "\n" + notes[i] + " · бесплатно",
                    () => Current() && view.State.CanSubmit,
                    () => Run(() => GuardedCare(view, () => SubmitServerCare(view, selected))));
            }
            Paragraph("Забота добровольна. Потребности не мешают играть и не ограничивают доступ к занятиям.", 14);
            if (!refreshFirst)
                CareWalkButton("RefreshServerCare", "Обновить потребности", () => Current() && !view.State.Loading,
                    () => Run(() => GuardedCare(view, () => RefreshServerCare(view))));
            CareWalkButton("CareToTeam", "К команде", Current, () => { careScreen = null; ShowTeam(); });
        }
    }
}
