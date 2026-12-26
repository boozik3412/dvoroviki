#nullable enable
using System;
using System.Threading.Tasks;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.Wire;
namespace Dvoroviki.R1.Presentation
{
    public sealed partial class R1Panel
    {
        // Local reading never changes server identity, accepted receipts or pending commands.
        private bool PreferLocalContent = true;
        private Action? localTraining;
        public void ConfigureLocalTraining(Action launch) => localTraining = launch;
#if DV_OFFLINE_NARROW_BETA
        private Func<bool>? localExitReady;
        private Action? localExit;
        public void ConfigureLocalExit(Func<bool> ready, Action exit) { localExitReady = ready; localExit = exit; }
        private Func<bool>? localRecordStart;
        private Action? localRecordStop;
        private Func<string>? localRecordStatus;
        public void ConfigureLocalRecording(Func<bool> start, Action stop, Func<string> status)
        { localRecordStart = start; localRecordStop = stop; localRecordStatus = status; }
#endif
        private bool LocalServerAvailable
        {
            get
            {
#if DV_OFFLINE_NARROW_BETA
                return false;
#elif UNITY_STANDALONE_WIN && DV_C08_LOCAL_SERVER
                return true;
#elif UNITY_ANDROID && DV_ANDROID_INTERNAL_TEST_CHANNEL
                return InternalChannelAvailable;
#else
                return false;
#endif
            }
        }
        private void ContentConnectionChoice(Action refresh)
        {
            Paragraph(PreferLocalContent ? "Можно читать истории и решать задачи без сети. Место чтения и решения сохраняются на устройстве; XP и Искры за них не начисляются." : "В сетевом режиме результат и награду подтверждает сервер. Если связи нет, можно продолжить без сети, без начисления награды.",14);
            if (LocalServerAvailable && credentials != null)
                ActionButton("ContentMode", PreferLocalContent ? "Перейти к сетевому зачёту" : "Продолжить без сети", () => { PreferLocalContent = !PreferLocalContent; refresh(); });
        }
        private async Task<Ticket?> TryContentTicket(string kind,string contentId,string? variant=null)
        {
            string targetPage=kind=="puzzle"?"puzzle":"story-page";
            feedbackState.Information(targetPage,string.Empty);
            if(PreferLocalContent || credentials==null)return null;
            long generation=channelFlow.Generation;R1LocalProfile selectedLocal=local!;
            void Current()
            {
                if(!channelFlow.IsCurrent(generation) || !ReferenceEquals(local,selectedLocal))throw new OperationCanceledException();
            }
            if(PendingContentNeedsResolution())
            {
                feedbackState.Information(targetPage, UnsupportedPendingContentMessage + " Можно продолжить без сети, без начисления награды.");
                return null;
            }
            if(HasPendingContent(kind,contentId))
            {
                feedbackState.Information(targetPage,"Первое решение сохранено и ждёт подтверждения. Сначала проверь ожидающий результат; новое прохождение взамен не создаётся.");
                return null;
            }
            if(ContentJournal().NeedsRestart(kind,contentId))
            {
                feedbackState.Information(targetPage,"Предыдущее прохождение не засчитано. Сейчас можно продолжить без сети, без награды. Для нового зачёта выбери новое сетевое прохождение.");
                return null;
            }
            try { Ticket result=await StartTicket(kind,contentId,variant);Current();return result; }
            catch(R1ApiException error) when(error.Code=="network_unavailable" || error.Code=="network_timeout")
            {
                Current(); // An old A-profile fallback must not become a B-profile notice.
                feedbackState.Information(targetPage,"Связь недоступна. Можно продолжить без сети, без начисления награды. Профиль и результаты, ожидающие проверки, не удалены.");
                return null;
            }
        }
        private void ShowC08Games()
        {
            page="games";Begin("Игры");
#if DV_OFFLINE_NARROW_BETA
            Paragraph("Меловая дуэль: выбери свободную клетку и подтверди ход. Затем отвечает бот. В этой бете игра сохраняется на устройстве, без сетевых наград.", 14);
            if(localTraining!=null)ActionButton("LocalChalk", "Играть против бота",()=>{Close();if(!IsOpen)localTraining();});
#else
            Paragraph("Без сети можно тренироваться в Меловой дуэли и собирать черновик робота Автоматики. Для боя нужен сетевой матч и второй участник. Мастерская и тренировка не дают XP и Искр.");
            if(localTraining!=null)ActionButton("LocalChalk", "Меловая дуэль · тренировка",()=>{Close();if(!IsOpen)localTraining();});
            ActionButton("AutomaticsLocalDraft", "Автоматика · мастерская без сети", ShowAutomaticsDraft20);
            ActionButton("NetworkArenas","Две сетевые арены",ShowNetwork);
            ActionButton("NearbyGames","Игра рядом · одно устройство",ShowNearbyStart);
#endif
        }
        private void ShowC08WalkGate()
        {
            page="walk-gate";Begin("Прогулка");
            Paragraph("Здесь учитываются только настоящие измеренные шаги. Проверка прогулки на телефоне пока не завершена; пример шагов не выдаётся за твою активность.");
            Paragraph("Забота, истории, задачи и тренировка остаются доступны. Никакие шаги или награды сейчас не добавлены.");
            ActionButton("WalkToStories","Открыть истории",ShowStories);ActionButton("WalkToGames","Открыть игры",ShowC08Games);
        }
    }
}
