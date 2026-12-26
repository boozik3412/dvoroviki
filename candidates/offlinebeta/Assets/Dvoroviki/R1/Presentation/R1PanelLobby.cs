#nullable enable
using System;
using System.Threading.Tasks;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.Wire;
namespace Dvoroviki.R1.Presentation
{
    public sealed partial class R1Panel
    {
        private R1LobbySelection lobbySelection=new R1LobbySelection();
        private string lobbyRoomInput="",lobbyProfileKey="";
        private object? lobbyProfileScope;
        private void ResetLobbyForCurrentProfile()
        {
            string key=local?.ProfileKey??"";
            if(!ReferenceEquals(lobbyProfileScope,local)||lobbyProfileKey!=key)
            { lobbySelection=new R1LobbySelection();lobbyRoomInput="";lobbyProfileScope=local;lobbyProfileKey=key; }
        }
        private void ShowLobbyNetwork()
        {
            page="network";Begin("Игра по сети");ResetLobbyForCurrentProfile();
            Func<bool> view=CaptureSocialView();
            if(!LocalServerAvailable)
            {
                var offline=Competition05Card("NetworkUnavailable");
                Competition05Text("NetworkTitle",offline,"СЕТЕВАЯ ИГРА НЕДОСТУПНА",19,true);
                string unavailable=channelUnavailableCode37.Length!=0?channelUnavailableCode37:InternalChannelBootstrap.UnavailableCode;
                Competition05Text("NetworkHelp",offline,OfflineChannelMessage37(unavailable),15);
                ActionButton("OfflineAccount","Профиль и сохранения",()=>{if(view())ShowAccount();});
                ActionButton("OfflineGames","К локальным играм",()=>{if(view())ShowC08Games();});return;
            }
            var disclosure=Competition05Card("NetworkChannel");
            Competition05Text("ChannelTitle",disclosure,"ЛОКАЛЬНЫЙ ТЕСТОВЫЙ СЕРВЕР",16,true);
            Competition05Text("ChannelHelp",disclosure,"Это внутренний тестовый канал. Для сетевого раунда нужны живые участники.",14);
            Competition05Text("NetworkReward",disclosure,"Результат и зачёт подтверждает сервер. Соревнования не дают Искр.",13);
            if(credentials==null||local==null||profile==null||profile.profile_key!=credentials.ProfileKey||local.ProfileKey!=credentials.ProfileKey)
            {
                Competition05Text("LoginHelp",disclosure,"Подключи текущий профиль перед выбором комнаты.",15);
                Func<bool> connectView=CaptureSocialView(false);
                ActionButton("Connect","Подключить свой профиль",()=>LobbyConnect(connectView));return;
            }
            Func<bool> loginView=CaptureSocialView(false);
            ActionButton("RefreshNetworkLogin","Обновить вход",()=>LobbyConnect(loginView));
            R1MatchJoinSession journal=JoinJournal;
            if(journal.HasPending)
            {
                string originalId=journal.PendingId;
                var pending=Competition05Card("PendingRoom",true);
                Competition05Text("PendingTitle",pending,"ВХОД УЖЕ ОТПРАВЛЕН",20,true);
                Competition05Text("PendingHelp",pending,"Ответ ещё не получен. Восстановим ту же команду и её комнату; новую комнату сейчас не выбираем.",16);
                ActionButton("RecoverJoin","ВОССТАНОВИТЬ ЭТУ КОМНАТУ",()=>{if(view())Run(()=>RecoverLobbyJoin(journal,originalId,view));});
                return;
            }
            Competition05Text("ModeTitle",content!,"1. ВЫБЕРИ ИГРУ",20,true);
            foreach(string mode in new[]{"chalk","automatics","varezhka"})
            {
                string chosen=mode;var option=lobbySelection.ForMode(chosen);
                string name=chosen=="chalk"?"JoinChalk":chosen=="automatics"?"JoinAutomatics":"LobbyModeVarezhka";
                var card=Competition05Card("ModeCard-"+mode,lobbySelection.Mode==chosen);
                Competition05Text("ModeName",card,option.Caption,19,true);
                Competition05Text("ModeDescription",card,mode=="chalk"?"Поле 5×5. Собери четыре знака подряд.":
                    mode=="automatics"?"Робот и две карточки программы. В бою роботы действуют сами.":
                    "Команда 2–4 игроков: наблюдай, передавай направление и помогай.",14);
                Competition05Button(name,card,lobbySelection.Mode==chosen?"✓ ВЫБРАНО":"ВЫБРАТЬ",
                    ()=>{if(!view())return;lobbySelection=lobbySelection.ForMode(chosen);ShowNetwork();},lobbySelection.Mode==chosen);
            }
            if(lobbySelection.Mode=="varezhka")
            {
                var participants=Competition05Card("LobbyParticipants");
                Competition05Text("ParticipantsTitle",participants,"СКОЛЬКО УЧАСТНИКОВ?",17,true);
                var row=Competition05Row("ParticipantChoices",participants);
                for(int players=2;players<=4;players++)
                {
                    int chosen=players;
                    Competition05Button("LobbyPlayers"+players,row,(lobbySelection.Participants==players?"✓ ":"")+players,
                        ()=>{if(!view())return;lobbySelection=lobbySelection.ForParticipants(chosen);ShowNetwork();},lobbySelection.Participants==players);
                }
            }
            Competition05Text("EntryTitle",content!,"2. ВЫБЕРИ СПОСОБ ВХОДА",20,true);
            Competition05EntryCards(lobbySelection.Caption,lobbyRoomInput,
                value=>{if(view())lobbyRoomInput=value;},
                ()=>BeginLobbyIntent(LobbyIntent.Create,view),()=>BeginLobbyIntent(LobbyIntent.Join,view));
            MatchReference? saved=local.RestoreMatch();
            if(saved!=null)
            {
                var last=Competition05Card("LastRoom");
                Competition05Text("LastRoomTitle",last,string.IsNullOrEmpty(saved.room_code)?"ПОСЛЕДНЯЯ КОМНАТА":"ПОСЛЕДНЯЯ КОМНАТА · "+saved.room_code,17,true);
                Competition05Text("LastRoomHelp",last,"Вернись в сохранённую комнату. Этот вход не создаёт новый раунд.",14);
                Competition05Button("ResumeNetwork",last,"ВЕРНУТЬСЯ",()=>{if(view())Run(()=>ResumeLobbyRoom(saved,view));},true);
            }
            Competition05Text("NoBot",content!,"При обрыве бот не подставляется. Восстановление использует ту же комнату.",14);
            ActionButton("LobbyRankings","Рейтинги сообществ",()=>{if(view())ShowSocial();});
            Competition05Text("LocalPractice",content!,"Тренировка с ботом остаётся локальной, без соревновательной награды.",13);
        }
        private void LobbyConnect(Func<bool> originalView)
        {
            if(!originalView())return;
            Run(async()=>
            {
                if(!originalView())throw new SocialContextExpiredException();
                long operation=activeUiOperation;
                try{await ConnectProfile();}
                catch{if(!originalView()||activeUiOperation!=operation)throw new SocialContextExpiredException();throw;}
                if(!originalView()||activeUiOperation!=operation)throw new SocialContextExpiredException();
                ShowNetwork();
            });
        }
        private void BeginLobbyIntent(LobbyIntent intent,Func<bool> view)
        {
            if(!view()||busy)return;
            R1MatchJoinSession journal=JoinJournal;
            LobbyPreparation prepared=lobbySelection.Prepare(intent,lobbyRoomInput,view(),journal.HasPending);
            if(prepared.Route==LobbyRoute.StaleView)return;
            if(prepared.Route==LobbyRoute.RecoverOriginal){ShowNetwork();return;}
            if(prepared.Route==LobbyRoute.CodeRequired)
            { feedback="Для входа введи код комнаты. Для подбора игры есть отдельная кнопка «Найти игру».";if(notice!=null)notice.text=feedback;return; }
            LobbyEntry entry=prepared.Entry??throw new InvalidOperationException("Explicit lobby entry required.");
            Run(()=>JoinMatch(entry,view));
        }
        private async Task RecoverLobbyJoin(R1MatchJoinSession selectedJournal,string pendingId,Func<bool> originalView)
        {
            if(!originalView())throw new SocialContextExpiredException();
            SocialRequest request=CaptureSocialRequest();request.Require();
            if(!ReferenceEquals(join,selectedJournal)||!selectedJournal.HasPending||selectedJournal.PendingId!=pendingId)
                throw new SocialContextExpiredException();
            MatchReference reference;
            try{reference=await selectedJournal.Retry(request.Credentials,request.Token);}catch{request.Require();throw;}
            request.Require();try{await OpenConnection(reference);}catch{request.Require();throw;}request.Require();
            lobbyRoomInput="";Show("match");
        }
        private async Task ResumeLobbyRoom(MatchReference reference,Func<bool> originalView)
        {
            if(!originalView())throw new SocialContextExpiredException();
            SocialRequest request=CaptureSocialRequest();request.Require();
            if(JoinJournal.HasPending){ShowNetwork();return;}
            try{await OpenConnection(reference);}catch{request.Require();throw;}request.Require();Show("match");
        }
    }
}
