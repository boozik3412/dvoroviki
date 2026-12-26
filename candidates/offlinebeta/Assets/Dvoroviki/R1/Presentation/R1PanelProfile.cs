#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.Content;
using Dvoroviki.R1.Wire;
using Newtonsoft.Json;
using UnityEngine.UI;

namespace Dvoroviki.R1.Presentation
{
    public sealed partial class R1Panel
    {
        private void ShowTeam()
        {
            page = "team"; Begin("Команда героев"); Func<bool> teamView = CaptureSocialView();
            C07GlyphPortrait.Create(content!, profile);
            var intro = Team04Card("TeamOverview");
            Team04Text("TeamTitle", intro, "ТВОЯ КОМАНДА", 22, true);
            Team04Text("TeamHint", intro, "У каждого героя свой опыт. Активный герой встречает следующее занятие.", 15);
            if (profile == null && LocalServerAvailable)
            {
                Func<bool> connectView = CaptureSocialView(false);
                Team04Button("ConnectTeam", intro, "ПОКАЗАТЬ МОЮ КОМАНДУ", () =>
                {
                    if (!connectView()) return;
                    Run(async () =>
                    {
                        long operation = activeUiOperation;
                        await ConnectProfile();
                        if (!connectView() || activeUiOperation != operation) throw new SocialContextExpiredException();
                        ShowTeam();
                    });
                }, true);
            }
            else if (profile == null)
                Team04Text("TeamOffline", intro, "Герой и локальные занятия доступны в штабе. Команда появится здесь после подключения профиля.", 16);
            else
            {
                ProfileState snapshot = profile;
                Team04Text("TeamSnapshot", intro, "Последний полученный состав · " + snapshot.heroes.Length + " из 3 героев", 14, true);
                Team04Text("TeamDays", intro, "Содержательных дней: " + snapshot.meaningful_days + " · Искры: " + snapshot.sparks, 14);
                Team04Text("TeamSelectionNotice", intro, "Перед выбором обновим состав. Активный герой изменится после подтверждения.", 13);
                Team04Button("RefreshTeam", intro, "Обновить команду", () => { if (teamView()) Run(RefreshServerTeam); });
                foreach (Hero hero in snapshot.heroes)
                {
                    var intent = new TeamHeroIntent(snapshot.profile_key, hero.hero_id, hero.archetype, snapshot.revision);
                    Team04HeroCard(snapshot, hero, () => { if (teamView()) Run(() => CheckTeamSelection(intent)); });
                }
                if (snapshot.heroes.Length == 0)
                    Paragraph("Состав ещё не получен. Обнови команду перед выбором.");
                else foreach (string archetype in new[] { "impulse", "bastion", "glyph" })
                {
                    if (snapshot.heroes.Any(x => x.archetype == archetype)) continue;
                    var intent = new TeamRecruitIntent(snapshot.profile_key, archetype);
                    Team04RecruitCard(snapshot, archetype, intent, () => { if (teamView()) Run(() => RecruitServerHero(intent)); });
                }
                ActionButton("ServerCareState", "Забота о герое", OpenServerCare);
                ActionButton("TeamEquipment", "Снаряжение героев", ShowE02Inventory);
                ActionButton("TeamExpedition", "К экспедиции", ShowExpeditions);
            }
            ActionButton("DecorCatalogue", "Обстановка штаба", ShowE02Decor);
        }
        private static string HeroName(string name) => name == "impulse" ? "Импульс" : name == "bastion" ? "Бастион" : "Глиф";
        private void ShowAccount()
        {
            page = "account"; Begin("Профиль и сохранения");
            OfferInternalChannel();
            Paragraph("Локальный профиль " + (slot == "A" ? "А" : "Б") + " остаётся доступен в старом штабе: истории, задачи и незаконченная тренировка не удаляются при привязке.");
            if (LocalServerAvailable && channelFlow.Phase!=InternalChannelPhase.Connecting) ActionButton("ConnectAccount", credentials == null ? "Подключить сетевой профиль" : "Обновить вход", () => Run(async () => { await ConnectProfile(); ShowAccount(); }));
            else if(channelFlow.Phase!=InternalChannelPhase.Connecting) Paragraph("Сеть этой версии пока не подключена. Локальные сохранения и профили А/Б работают без входа; повторный вход не требуется.");
            ActionButton("BackupLegacy", "Создать проверенную копию всех локальных данных", () =>
            {
                string id = new MvpMigration(legacyRoot, storageRoot).CreateBackup(); local!.RememberBackup(id);
                feedback = "Копия создана и проверена. Исходные файлы не изменены."; ShowAccount();
            });
            if (credentials != null)
            {
                ActionButton("LinkMvp", "Связать сохранённого первого героя", () => Run(ImportMvp));
                ActionButton("ReconcileQueue", "Проверить ожидающие результаты", () => Run(ReconcileQueue));
                if (FixtureEnabled) ActionButton("VerifyPlatformSecurity", "Проверить защищённый вход на этом устройстве", () => Run(VerifyPlatformSecurity));
                if (FixtureEnabled && !api!.ControlledLossInjected)
                    ActionButton("ControlledReplyLoss", "Проверить сохранение результата при обрыве", () =>
                    {
                        api.ArmOneCompletionResponseLoss();
                        feedback = "Включена одна контролируемая проверка связи: следующий подтверждённый результат останется в защищённой очереди. Это не настоящая поломка сети."; ShowAccount();
                    });
                ActionButton("RevokeSession", "Завершить сетевой сеанс", () => Run(async () =>
                {
                    R1HttpApi selectedApi=api!;R1Credentials selectedCredentials=credentials!;
                    R1LocalProfile selectedLocal=local!;long generation=channelFlow.Generation;
                    await new R1AccountFlow(selectedApi).Revoke(selectedCredentials,lifetime.Token);
                    if(!channelFlow.IsCurrent(generation) || !ReferenceEquals(local,selectedLocal) ||
                        !ReferenceEquals(credentials,selectedCredentials))throw new OperationCanceledException();
                    selectedLocal.RevokeCachedSession();
                    StopInternalChannel();ShowAccount();
                    feedback="Сетевой сеанс завершён. Сохранения и ожидающие результаты не удалены.";PublishFeedback();
                }));
                ActionButton("AccountOperations", "Восстановление, удаление и покупки", () =>
                {
                    Begin("Защищённые действия");
                    Paragraph("Восстановление, удаление и разрешённые взрослые покупки требуют отдельного свежего подтверждения. Реальный канал и платёжный провайдер пока не настроены; личные ключи и платёжные данные здесь не запрашиваются.");
                    Paragraph("Недоступные товары скрыты. Платная история или косметика не дают XP, силу и соревновательное преимущество.");
                    if (FixtureEnabled) ActionButton("IsolatedAccountQa", "Восстановление и удаление · отдельный тестовый профиль", () => Run(BeginAccountQa));
                    ActionButton("RestorePurchases", "Проверить восстановление покупок", () => Run(async () =>
                    {
                        using R1Credentials account = await api!.AuthenticateAsync(signer!, null, "account_manage", lifetime.Token);
                        await api.PostAsync<Empty, MutationResult>("/v1/purchases/restore", new Empty(), account, lifetime.Token);
                        feedback = "Ответ сервиса получен. Реальные покупки этой внутренней проверкой не подтверждаются.";
                    }));
                });
            }
            ActionButton("Text100", "Текст 100%", () => { scale = 1; Layout(); ShowAccount(); });
            ActionButton("Text150", "Текст 150%", () => { scale = 1.5f; Layout(); ShowAccount(); });
        }
        private async Task ImportMvp()
        {
            if (credentials == null || !credentials.FixtureOnly) throw new R1ApiException("policy_required", 503);
            profile = await new R1MigrationFlow(api!, codec!, local!).Import(legacyRoot, storageRoot, credentials, lifetime.Token);
            feedback = "Первый герой связан без повторной награды. Старые чтение, задачи, дуэль и А/Б доступны через «В штаб»."; ShowAccount();
        }
        private async Task ReconcileQueue()
        {
            R1HttpApi selectedApi=api!;R1Credentials selectedCredentials=credentials!;R1LocalProfile selectedLocal=local!;
            long generation=channelFlow.Generation;CancellationToken cancel=lifetime.Token;
            void SameContext()
            {
                cancel.ThrowIfCancellationRequested();
                if(!channelFlow.IsCurrent(generation) || !ReferenceEquals(local,selectedLocal) ||
                    !ReferenceEquals(api,selectedApi) || !ReferenceEquals(credentials,selectedCredentials))throw new OperationCanceledException();
            }
            void Current() { SameContext(); selectedApi.ValidateChannelMutation(selectedCredentials); }
            try { Current(); }
            catch (Dvoroviki.R1.InternalChannel01.ChannelFault error) when (PendingBindingUnavailable(error))
            { SameContext(); feedback = UnconfirmedPendingBindingMessage; PublishFeedback(); return; }
            var queue = new ProtectedReceiptQueue(selectedLocal.QueueRoot, selectedCredentials.ProfileKey);
            var journal = new R1ContentCompletionJournal(selectedLocal,selectedCredentials.ProfileKey);
            int recovered=journal.RecoverAcknowledged(queue);
            int confirmed = 0, unsupported = 0, terminal = 0;
            foreach (PendingSubmission pending in queue.Pending())
            {
                if (!R1ContentCompletionJournal.SupportsPendingContract(pending.ContractHash,pending.Kind)) { unsupported++; continue; }
                Current();
                R1ContentCompletionJournal.Intent? intent=pending.Kind==ReceiptSubmissionKind.Completion?journal.Find(pending.EventId):null;
                if(intent?.Rejected==true) { terminal++;continue; }
                if(intent?.Receipt!=null)
                {
                    journal.ConfirmAndAcknowledge(queue,pending.EventId,pending.Payload,intent.Receipt);
                    recovered++;continue; // Journal-first crash recovery: no network, no new award.
                }
                Receipt receipt;
                try
                {
                    receipt = pending.Kind == ReceiptSubmissionKind.Care ?
                        await selectedApi.ReplayAsync<Care, Receipt>("/v1/profile/care", pending.Payload, selectedCredentials, cancel) :
                        await selectedApi.ReplayAsync<Completion, Receipt>("/v1/completions", pending.Payload, selectedCredentials, cancel);
                }
                catch (Dvoroviki.R1.InternalChannel01.ChannelFault error) when (PendingBindingUnavailable(error))
                { SameContext(); unsupported++; continue; } // Refused replay: no network/ACK/persistence effect; original binding unchanged.
                catch(R1ApiException error) when(pending.Kind==ReceiptSubmissionKind.Completion && R1ContentCompletionJournal.IsDefiniteNonCommit(error.Code))
                {
                    Current();journal.RejectIfOwned(pending.EventId,pending.Payload,error.Code);
                    terminal++;continue; // One definitive refusal does not prevent unrelated pending items.
                }
                Current();
                if (receipt.event_id != pending.EventId) throw new R1ApiException("protocol_error", 0);
                if(pending.Kind==ReceiptSubmissionKind.Completion)journal.ConfirmAndAcknowledge(queue,pending.EventId,pending.Payload,receipt);
                else queue.Acknowledge(pending.EventId,receipt.receipt_id,Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(receipt)));
                confirmed++;
            }
            if(confirmed>0)await RefreshProfile(); // Disk-only recovery needs no extra network request.
            ShowAccount();feedback = "Подтверждено: " + confirmed + ". Восстановлено из квитанций: " + recovered +
                ". Окончательных отказов (команды сохранены): " + terminal + ". Неподдержанных записей: " + unsupported + ".";PublishFeedback();
        }
    }
}
