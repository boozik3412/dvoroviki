#nullable enable
using System;
using System.Threading.Tasks;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.Wire;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.UI;

namespace Dvoroviki.R1.Presentation
{
    public sealed partial class R1Panel
    {
        private Text? contentNotice;
        private bool InlineContentNotice => page == "puzzle" || page == "story-question" || page == "story-result" || page == "nearby-answer";
        private void FeedbackParagraph()
        {
            if (contentNotice != null) throw new InvalidOperationException("One content outcome surface only.");
            contentNotice = Paragraph(feedback, 16);contentNotice.gameObject.name = "ContentOutcome";notice!.text = string.Empty; Layout();
        }
        private void PublishPending()
        {
            const string pending = "Проверяем действие…";
            if (contentNotice != null) { contentNotice.text = pending; notice!.text = string.Empty; }
            else notice!.text = pending;
        }
        private void PublishFeedback()
        {
            if (contentNotice != null)
            {
                contentNotice.text = feedback;
                contentNotice.GetComponent<LayoutElement>().preferredHeight = Mathf.Max(32 * scale, Measure(feedback, contentNotice.fontSize) + 12);
                notice!.text = string.Empty;
            }
            else { notice!.text = feedback; Layout(); }
        }
        private void RefreshContentMeasurements()
        {
            if (content == null) return;
            foreach (Transform child in content)
            {
                if (!child.gameObject.activeSelf) continue;
                LayoutElement layout = child.GetComponent<LayoutElement>();
                bool isButton = child.GetComponent<Button>() != null;
                Text label = isButton ? child.GetComponentInChildren<Text>() : child.GetComponent<Text>();
                if (layout == null || label == null) continue;
                layout.preferredHeight = Mathf.Max(isButton ? 56 : 32 * scale, Measure(label.text, label.fontSize) + (isButton ? 24 : 12));
            }
        }
        private void BackFromContent()
        {
            if (busy) return;
            switch (page)
            {
                case "story-page": ShowStories(); break;
                case "story-question": ShowStoryPage(); break;
                case "reflection": ShowStoryQuestion(); break;
                case "story-result": ShowStories(); break;
                case "puzzle": ShowPuzzles(); break;
                case "nearby-pass": case "nearby-answer": ShowNearbyStart(); break;
                case "menu": Close(); break;
                default: Show("menu"); break;
            }
        }
        private R1ContentCompletionJournal ContentJournal() => new R1ContentCompletionJournal(local!, credentials!.ProfileKey);
        private const string UnconfirmedPendingBindingMessage =
            "Повтор или зачёт остановлен: исходная привязка подключения не подтверждена. Сохранённые результаты остаются на устройстве; новая команда не создана.";
        private const string UnsupportedPendingContentMessage =
            "Ожидающий результат сохранён, но его повтор пока не поддерживается. Новое сетевое прохождение взамен не создаётся. Проверь ожидающие результаты в профиле.";
        private static bool PendingBindingUnavailable(Dvoroviki.R1.InternalChannel01.ChannelFault error) =>
            error.Code == "channel_binding_mismatch" || error.Code == "channel_binding_missing" || error.Code == "replay_binding_missing" || error.Code == "replay_payload_mismatch";
        private bool PendingContentNeedsResolution()
        {
            if (PreferLocalContent || credentials == null || local == null) return false;
            var journal = ContentJournal(); // Verify selected profile before opening its queue.
            var queue = new ProtectedReceiptQueue(local.QueueRoot, credentials.ProfileKey);
            return journal.HasUnmappedPendingCompletion(queue);
        }
        private bool HasPendingContent(string kind, string id) => !PreferLocalContent && credentials != null && ContentJournal().Pending(kind, id) != null;
        private void OfferContentRestart(string kind,string contentId,Action refreshCatalogue)
        {
            if(PreferLocalContent || credentials==null || !ContentJournal().NeedsRestart(kind,contentId))return;
            Paragraph("Сервер окончательно отклонил прежнюю команду до зачёта. Исходное решение сохранено; новое прохождение требует нового билета.",14);
            ActionButton("Restart-"+kind+"-"+contentId,"Начать новое сетевое прохождение",()=>
            {
                api!.ValidateChannelMutation(credentials);
                ContentJournal().AuthorizeRestart(kind,contentId);
                ticket=null;refreshCatalogue();
                feedback="Открой материал заново: будет запрошен новый билет. Прежняя команда сохранена в журнале отказов.";PublishFeedback();
            });
        }
        private async Task SubmitContentOnce(string kind, string contentId, ICompletionAnswer answer)
        {
            if (credentials == null || codec == null || api == null || local==null) throw new InvalidOperationException("Content session missing.");
            R1HttpApi selectedApi=api;R1Credentials selectedCredentials=credentials;R1LocalProfile selectedLocal=local;
            long generation=channelFlow.Generation;var cancel=lifetime.Token;
            Func<bool> completionView=CaptureSocialView();
            void SameContext()
            {
                cancel.ThrowIfCancellationRequested();
                if(!completionView())throw new SocialContextExpiredException();
                if(!channelFlow.IsCurrent(generation) || !ReferenceEquals(local,selectedLocal) ||
                    !ReferenceEquals(api,selectedApi) || !ReferenceEquals(credentials,selectedCredentials))throw new OperationCanceledException();
            }
            void Current() { SameContext(); selectedApi.ValidateChannelMutation(selectedCredentials); }
            try { Current(); }
            catch (Dvoroviki.R1.InternalChannel01.ChannelFault error) when (PendingBindingUnavailable(error))
            { SameContext(); feedback = UnconfirmedPendingBindingMessage; PublishFeedback(); return; }
            var journal=new R1ContentCompletionJournal(selectedLocal,selectedCredentials.ProfileKey);
            var queue=new ProtectedReceiptQueue(selectedLocal.QueueRoot,selectedCredentials.ProfileKey);
            int recovered=journal.RecoverAcknowledged(queue);
            if (ticket != null && journal.HasUnmappedPendingCompletion(queue))
            { feedback = UnsupportedPendingContentMessage; return; }
            R1ContentCompletionJournal.Intent? intent;
            if(ticket==null)intent=journal.Pending(kind,contentId);
            else intent=journal.GetOrCreate(kind,contentId,ticket,id=>
            {
                byte[] request=codec.Encode(new Completion { command_id=id,event_id=id,expected_revision=ticket.revision,ticket_id=ticket.ticket_id,kind=kind,answer=answer });
                selectedApi.StageChannelRequest("/v1/completions",request,selectedCredentials,true);return request;
            });
            if(intent==null)
            {
                if(recovered>0) { feedback="Подтверждённая квитанция восстановлена из сохранённой очереди. Новая награда не начислялась.";return; }
                throw new InvalidOperationException("No ticket or original pending content.");
            }
            if(intent.Rejected) { feedback="Прежнее прохождение окончательно отклонено. Выбери новое сетевое прохождение; команда сохранена.";return; }
            if(intent.Receipt!=null)
            {
                journal.ConfirmAndAcknowledge(queue,intent.EventId,intent.Payload,intent.Receipt);
                feedback="Это прохождение уже подтверждено. Повторная награда не начислялась.";return;
            }
            byte[] bytes=intent.Payload;codec.ValidatePendingRequest<Completion>(bytes);
            if (!journal.TryPendingForReplay(queue, intent.EventId, bytes, out PendingSubmission? retained))
            { feedback = UnsupportedPendingContentMessage; return; }
            if (retained != null) bytes = retained.Payload; // Keep exact old bytes/hash; never re-enqueue under the new pin.
            try { selectedApi.StageChannelRequest("/v1/completions",bytes,selectedCredentials,false); }
            catch (Dvoroviki.R1.InternalChannel01.ChannelFault error) when (PendingBindingUnavailable(error))
            { SameContext(); feedback = UnsupportedPendingContentMessage; return; }
            if (retained == null) queue.Enqueue(intent.EventId,WireContractPin.Sha256,bytes);
            Receipt result;
            try { result=await selectedApi.ReplayAsync<Completion,Receipt>("/v1/completions",bytes,selectedCredentials,cancel); }
            catch (Dvoroviki.R1.InternalChannel01.ChannelFault error) when (PendingBindingUnavailable(error))
            { SameContext(); feedback = UnsupportedPendingContentMessage; return; }
            catch(R1ApiException error) when(error.Code=="network_unavailable" || error.Code=="network_timeout")
            {
                Current();feedback="Решение сохранено. Исход сети неизвестен; повторная проверка отправит тот же event и то же решение.";return;
            }
            catch(R1ApiException error) when(IsOfflineChannelFailure37(error.Code))
            { SameContext();throw; } // Preserve original intent/outbox; let the owning UI continue locally.
            catch(R1ApiException error) when(R1ContentCompletionJournal.IsDefiniteNonCommit(error.Code))
            {
                Current();journal.RejectIfOwned(intent.EventId,bytes,error.Code);LastErrorCode=error.Code;
                feedback="Сервер окончательно отклонил прежнюю команду до зачёта. Решение сохранено; можно явно начать новое сетевое прохождение.";return;
            }
            catch(R1ApiException error)
            {
                Current();LastErrorCode=error.Code;
                feedback=error.Code=="completion_unknown"
                    ? "Ответ о зачёте не получен. Исходная команда сохранена; нужна сверка этого же результата через «Профиль и сохранения». Новая команда и повторная награда не создаются."
                    : "Зачёт не подтверждён. Исходная команда сохранена без замены. "+error.Message;
                return;
            }
            Current();
            if(result.event_id!=intent.EventId)throw new R1ApiException("protocol_error",0);
            journal.ConfirmAndAcknowledge(queue,intent.EventId,bytes,result);
            feedback="Сервер подтвердил: XP "+result.xp_delta+", Искры "+result.sparks_delta+".";
            try { await RefreshProfile(); }
            catch(R1ApiException error) when(!IsOfflineChannelFailure37(error.Code))
            { Current();LastErrorCode=error.Code;feedback+=" Квитанция сохранена, но профиль пока не обновился."; }
        }
    }
}
