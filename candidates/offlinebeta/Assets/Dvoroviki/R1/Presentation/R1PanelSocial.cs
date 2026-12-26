#nullable enable
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.InternalChannel01;
using Dvoroviki.R1.Wire;

namespace Dvoroviki.R1.Presentation
{
    public sealed partial class R1Panel
    {
        private string c01LastLeaderboardState = string.Empty;
        private sealed class SocialContextExpiredException : OperationCanceledException { }
        // A screen snapshot belongs to this social view, not just to the same profile name.
        private Func<bool> CaptureSocialView(bool bindSession = true)
        {
            long generation=channelFlow.Generation, view=socialViewGeneration;
            string context=feedbackState.ContextId, selectedSlot=slot, selectedPage=page;
            R1LocalProfile? selectedLocal=local;R1HttpApi? selectedApi=api;R1Credentials? selectedCredentials=credentials;
            InternalChannelLease? selectedLease=internalChannel;CancellationToken token=lifetime.Token;
            return ()=>IsOpen && !token.IsCancellationRequested && channelFlow.IsCurrent(generation) &&
                socialViewGeneration==view && feedbackState.ContextId==context && slot==selectedSlot && page==selectedPage &&
                ReferenceEquals(local,selectedLocal) && ReferenceEquals(internalChannel,selectedLease) &&
                (!bindSession || ReferenceEquals(api,selectedApi) && ReferenceEquals(credentials,selectedCredentials));
        }
        private sealed class SocialRequest
        {
            public readonly R1HttpApi Api;
            public readonly R1Credentials Credentials;
            public readonly R1LocalProfile Local;
            public readonly InternalChannelLease? Lease;
            public readonly CancellationToken Token;
            public readonly Action Require;
            public SocialRequest(R1HttpApi api,R1Credentials credentials,R1LocalProfile local,InternalChannelLease? lease,CancellationToken token,Action require)
            { Api=api;Credentials=credentials;Local=local;Lease=lease;Token=token;Require=require; }
        }
        private SocialRequest CaptureSocialRequest()
        {
            R1HttpApi selectedApi=api??throw new R1ApiException("session_expired",401);
            R1Credentials selectedCredentials=credentials??throw new R1ApiException("session_expired",401);
            R1LocalProfile selectedLocal=local??throw new InvalidOperationException();
            InternalChannelLease? selectedLease=internalChannel;CancellationToken token=lifetime.Token;
            long operation=activeUiOperation;Func<bool> view=CaptureSocialView();
            void Require()
            {
                if(!view() || activeUiOperation!=operation)throw new SocialContextExpiredException();
                if(profile==null || profile.profile_key!=selectedCredentials.ProfileKey || selectedLocal.ProfileKey!=selectedCredentials.ProfileKey ||
                    !ReferenceEquals(selectedApi.Channel,selectedLease))throw new R1ApiException("profile_mismatch",0);
                if(DateTimeOffset.UtcNow>=selectedCredentials.Expires)throw new R1ApiException("session_expired",401);
                selectedCredentials.ValidateAudience(selectedApi.Endpoint,selectedApi.InternalFixture);
                selectedApi.ValidateChannelMutation(selectedCredentials);
            }
            Require();return new SocialRequest(selectedApi,selectedCredentials,selectedLocal,selectedLease,token,Require);
        }
        private async Task<ProfileState> RefreshSocialProfile(SocialRequest request)
        {
            request.Require();ProfileState state;try{state=await request.Api.GetProfileAsync(request.Credentials,request.Token);}catch{request.Require();throw;}
            request.Require();request.Local.SaveSnapshot(state);profile=state;return state;
        }
        private static Membership SnapshotMembership(Membership value)
        {
            if(value.state!="active" || !new[]{"home","yard","school","district","city","country"}.Contains(value.scope) ||
                !Guid.TryParseExact(value.membership_key,"D",out _) || !Guid.TryParseExact(value.community_id,"D",out _))throw new R1ApiException("protocol_error",0);
            return new Membership{membership_key=value.membership_key,community_id=value.community_id,scope=value.scope,state=value.state};
        }
        private void ShowSocial()
        {
            page="social";Begin("Сообщества и друзья");Func<bool> view=CaptureSocialView();
            Paragraph("Дом, двор, школа, район, город, страна — шесть отдельных масштабов. Псевдонимы различаются; маленькая выборка не заменяется выдуманными местами.",16);
            if(!LocalServerAvailable)
            {
                Paragraph("Сетевой канал пока не подключён. Все шесть масштабов остаются частью игры; места и участников не подставляем. Истории, задачи и игра рядом доступны без сети.");
                ActionButton("SocialOffline","К занятиям без сети",()=>{if(view())ShowMenu();});return;
            }
            if(credentials==null)
            {
                Func<bool> connectView=CaptureSocialView(false);
                ActionButton("SocialConnect","Подключить свой профиль",()=>{if(!connectView())return;Run(async()=>
                { long operation=activeUiOperation;await ConnectProfile();if(!connectView() || activeUiOperation!=operation)throw new SocialContextExpiredException();ShowSocial(); });});return;
            }
            ActionButton("LocalityCatalogue","Выбрать район и город из справочника",()=>{if(!view())return;Run(async()=>
            {
                SocialRequest request=CaptureSocialRequest();
                Localities list;try{list=await request.Api.GetAsync<Localities>("/v1/localities",request.Credentials,request.Token);}catch{request.Require();throw;}request.Require();
                string country=list.country_id;Begin("Справочник территорий");Func<bool> catalogueView=CaptureSocialView();
                Paragraph("Сейчас сервер выдаёт только тестовый справочник. Это не проверка реального адреса или школы.");
                int number=0;
                foreach(LocalitiesDistrictsItem district in list.districts)
                {
                    string districtId=district.locality_id,cityId=district.city_id;int label=++number;
                    ActionButton("Locality"+label,"Тестовый район "+label+" и его город",()=>{if(!catalogueView())return;Run(async()=>
                    {
                        SocialRequest action=CaptureSocialRequest();
                        foreach(var item in new[]{(Scope:"district",Id:districtId),(Scope:"city",Id:cityId),(Scope:"country",Id:country)})
                        {
                            ProfileState state=await RefreshSocialProfile(action);action.Require();
                            Membership joined;try{joined=await action.Api.PostAsync<MembershipRequest,Membership>("/v1/memberships",new MembershipRequest{command_id=Guid.NewGuid().ToString("D"),expected_revision=state.revision,scope=item.Scope,locality_id=item.Id},action.Credentials,action.Token);}catch{action.Require();throw;}
                            action.Require();if(joined.scope!=item.Scope || joined.state!="active")throw new R1ApiException("protocol_error",0);
                        }
                        feedback="Членство подтверждено сервером. Рейтинги не заполняются выдуманными участниками.";ShowSocial();
                    });});
                }
            });});
            if(FixtureEnabled)foreach(string scope in new[]{"home","yard","school"})
            {
                string chosen=scope;
                ActionButton("CreateGroup-"+scope,"Создать тестовое сообщество: "+ScopeName(scope),()=>{if(!view())return;Run(async()=>
                {
                    SocialRequest request=CaptureSocialRequest();ProfileState state=await RefreshSocialProfile(request);request.Require();
                    Membership made;try{made=await request.Api.PostAsync<CommunityCreate,Membership>("/v1/communities",new CommunityCreate{command_id=Guid.NewGuid().ToString("D"),expected_revision=state.revision,scope=chosen,catalog_name_id=chosen+".sun"},request.Credentials,request.Token);}catch{request.Require();throw;}
                    request.Require();if(made.scope!=chosen || made.state!="active")throw new R1ApiException("protocol_error",0);
                    feedback="Тестовое сообщество создано. Полномочия организатора школы этим не подтверждены.";ShowSocial();
                });});
            }
            ActionButton("Memberships","Мои сообщества и рейтинги",()=>{if(!view())return;Run(async()=>
            {
                SocialRequest request=CaptureSocialRequest();
                MembershipList memberships;try{memberships=await request.Api.GetAsync<MembershipList>("/v1/memberships",request.Credentials,request.Token);}catch{request.Require();throw;}request.Require();
                Begin("Мои сообщества");Func<bool> membershipView=CaptureSocialView();
                foreach(string scope in new[]{"home","yard","school","district","city","country"})
                {
                    Membership? member=memberships.memberships.OfType<Membership>().FirstOrDefault(x=>x.scope==scope && x.state=="active");
                    if(member==null){Paragraph(ScopeName(scope)+": нет подтверждённого членства.");continue;}
                    Membership selected=SnapshotMembership(member);
                    foreach(string category in new[]{"chalk","automatics","varezhka","adventure"})
                    {
                        string chosenCategory=category;
                        ActionButton("Ranking-"+scope+"-"+category,ScopeName(scope)+" · "+CategoryName(category),()=>{if(membershipView())Run(()=>ShowLeaderboard(selected,chosenCategory));});
                    }
                    ActionButton("Invite-"+scope,ScopeName(scope)+" · пригласить",()=>{if(!membershipView())return;Run(async()=>
                    {
                        SocialRequest action=CaptureSocialRequest();ProfileState state=await RefreshSocialProfile(action);action.Require();
                        await CheckInternalInviteRole(action,selected);action.Require();
                        Invite invite;try{invite=await action.Api.PostAsync<InviteRequest,Invite>("/v1/invites",new InviteRequest{command_id=Guid.NewGuid().ToString("D"),expected_revision=state.revision,community_id=selected.community_id,role="member"},action.Credentials,action.Token);}catch{action.Require();throw;}
                        action.Require();if(invite.scope!=selected.scope)throw new R1ApiException("protocol_error",0);
                        Begin("Приглашение");Paragraph("Передай код только знакомому: "+invite.invite_code+"\nСрок: "+invite.expires_utc);
                    });});
                    ActionButton("Leave-"+scope,"Выйти: "+ScopeName(scope),()=>
                    {
                        if(!membershipView())return;Begin("Выйти из сообщества?");Func<bool> confirmView=CaptureSocialView();Paragraph("Личный прогресс останется твоим.");
                        ActionButton("ConfirmMembershipLeave","Подтвердить выход",()=>{if(!confirmView())return;Run(async()=>
                        {
                            SocialRequest action=CaptureSocialRequest();
                            try{await action.Api.DeleteAsync<MutationResult>("/v1/memberships/"+Uri.EscapeDataString(selected.membership_key),action.Credentials,action.Token);}catch{action.Require();throw;}
                            action.Require();ShowSocial();
                        });});
                    });
                }
            });});
            var inviteCode=Input("InviteCode","Код приглашения знакомого","");
            ActionButton("PreviewInvite","Проверить приглашение",()=>{if(!view())return;string code=inviteCode.text.Trim();Run(async()=>
            {
                SocialRequest request=CaptureSocialRequest();
                GroupView group;try{group=await request.Api.PostAsync<InvitePreviewRequest,GroupView>("/v1/invites/preview",new InvitePreviewRequest{invite_code=code},request.Credentials,request.Token);}catch{request.Require();throw;}request.Require();
                string community=group.community_id,scope=group.scope;
                Begin("Присоединиться?");Func<bool> previewView=CaptureSocialView();Paragraph(ScopeName(scope)+" · приглашение знакомого\nЧленство добровольно. Личные достижения, история, маршруты и покупки не становятся общими.");
                ActionButton("AcceptInvite","Принять",()=>{if(!previewView())return;Run(async()=>
                {
                    SocialRequest action=CaptureSocialRequest();ProfileState state=await RefreshSocialProfile(action);action.Require();
                    GroupView current;try{current=await action.Api.PostAsync<InvitePreviewRequest,GroupView>("/v1/invites/preview",new InvitePreviewRequest{invite_code=code},action.Credentials,action.Token);}catch{action.Require();throw;}
                    action.Require();if(current.community_id!=community || current.scope!=scope)throw new R1ApiException("protocol_error",0);
                    Membership joined;try{joined=await action.Api.PostAsync<MembershipRequest,Membership>("/v1/memberships",new MembershipRequest{command_id=Guid.NewGuid().ToString("D"),expected_revision=state.revision,scope=scope,invite_code=code},action.Credentials,action.Token);}catch{action.Require();throw;}
                    action.Require();if(joined.community_id!=community || joined.scope!=scope || joined.state!="active")throw new R1ApiException("protocol_error",0);
                    ShowSocial();
                });});
                ActionButton("RefuseInvite","Отказаться",()=>{if(!previewView())return;feedback="Ты не вступил в группу.";ShowSocial();});
            });});
            ActionButton("DisableInvitations","Отключить приглашения",()=>{if(!view())return;Run(async()=>
            {
                SocialRequest request=CaptureSocialRequest();ProfileState state=await RefreshSocialProfile(request);request.Require();
                try{await request.Api.PostAsync<InvitationPreference,MutationResult>("/v1/profile/invitations",new InvitationPreference{command_id=Guid.NewGuid().ToString("D"),expected_revision=state.revision,enabled=false},request.Credentials,request.Token);}catch{request.Require();throw;}
                request.Require();feedback="Приглашения выключены сервером.";ShowSocial();
            });});
        }
        private async Task CheckInternalInviteRole(SocialRequest request,Membership selected)
        {
            request.Require();if(request.Lease==null)return;
            request.Lease.CheckBoundProfile(request.Credentials.ProfileKey);
            MembershipList list;try{list=await request.Api.GetAsync<MembershipList>("/v1/memberships",request.Credentials,request.Token);}catch{request.Require();throw;}request.Require();
            Membership? self=list.memberships.OfType<Membership>().FirstOrDefault(m=>m.membership_key==selected.membership_key);
            if(self==null)throw new ChannelFault("membership_required");
            InternalChannelContractV1.ValidateMembership(request.Credentials.ProfileKey,request.Local.ProfileKey!,selected.scope,self.scope,selected.community_id,self.community_id,self.state=="active");
            GroupView group;try{group=await request.Api.GetAsync<GroupView>("/v1/communities/"+Uri.EscapeDataString(selected.community_id),request.Credentials,request.Token);}catch{request.Require();throw;}request.Require();
            if(group.community_id!=selected.community_id || group.scope!=selected.scope)throw new ChannelFault("membership_required");
            bool organizer=group.members.Any(m=>m.membership_key==selected.membership_key && m.role=="organizer");
            InternalChannelContractV1.ValidateInviteRole(group.scope,organizer,group.organizer_verified);
        }
        private async Task ShowLeaderboard(Membership membership,string category="chalk",string? season=null)
        {
            Membership selectedMembership=SnapshotMembership(membership);string selectedCategory=category,selectedSeason=season??"";
            _=CategoryName(selectedCategory);
            var navigation=new R1RankingNavigation(selectedMembership.scope,selectedMembership.community_id,selectedCategory,selectedSeason);
            Begin("Рейтинг · загрузка");
            var waiting=Competition05Card("RankingLoading");
            Competition05Text("RankingContext",waiting,ScopeName(selectedMembership.scope)+" · "+CategoryName(selectedCategory),20,true);
            Competition05Text("RankingRequested",waiting,navigation.RequestedCaption,14);
            var loading=Competition05Text("RankingLoadingState",waiting,"Получаем опубликованный рейтинг. Места появятся после ответа.",16);
            Func<bool> loadingView=CaptureSocialView();
            var retry=ActionButton("RankingRetry","Обновить этот рейтинг",()=>{if(loadingView())Run(()=>ShowLeaderboard(selectedMembership,selectedCategory,selectedSeason));});retry.interactable=false;
            SocialRequest request=CaptureSocialRequest();
            Leaderboard board;try{board=await request.Api.GetAsync<Leaderboard>(navigation.Query,request.Credentials,request.Token);}catch{request.Require();loading.text="Публикация не получена. Можно обновить этот же рейтинг; прежние строки не показаны.";throw;}
            request.Require();
            if(board.scope!=selectedMembership.scope || board.category!=selectedCategory || selectedSeason.Length>0 && board.season_id!=selectedSeason)throw new R1ApiException("protocol_error",0);
            if(board.state=="published" && board.context_id!="board:"+selectedMembership.community_id+":"+selectedCategory+":"+board.season_id)throw new R1ApiException("protocol_error",0);
            c01LastLeaderboardState=board.state;
            Begin(ScopeName(board.scope)+" · "+CategoryName(selectedCategory));Func<bool> view=CaptureSocialView();
            var overview=Competition05Card("RankingOverview");
            Competition05Text("RankingTitle",overview,"РЕЙТИНГ · "+CategoryName(selectedCategory),21,true);
            Competition05Text("RankingScope",overview,ScopeName(board.scope),18,true);
            Competition05Text("RequestedSeason",overview,navigation.RequestedCaption,14);
            Competition05Text("ResolvedSeason",overview,navigation.ResolvedCaption(board.season_id),14);
            Competition05Text("SeasonInfo",overview,"Сезон длится 28 UTC-суток. Категории и масштабы считаются отдельно.",13);
            Competition05Text("RankingStatus",overview,R1RankingPresentation.Status(board.state),17,true);
            Competition05Text("OwnScore",overview,board.self_score_exact.HasValue?
                "Твои очки: "+board.self_score_exact.Value:"Твои очки пока не получены",15);
            Competition05Scopes(board.scope,overview);
            var categories=Competition05Card("RankingCategories");
            Competition05Text("CategoriesTitle",categories,"КАТЕГОРИЯ",15,true);
            string[] kinds={"chalk","automatics","varezhka","adventure"};
            UnityEngine.RectTransform? categoryRow=null;
            for(int index=0;index<kinds.Length;index++)
            {
                string kind=kinds[index],chosen=kind;
                if(index%2==0)categoryRow=Competition05Row("RankingCategoryRow"+index/2,categories);
                Competition05Button("Category-"+kind,categoryRow!,(kind==selectedCategory?"✓ ":"")+CategoryName(kind),()=>
                { if(!view())return;R1RankingNavigation next=navigation.ForCategory(chosen);Run(()=>ShowLeaderboard(selectedMembership,next.Category,next.RequestedSeason)); },kind==selectedCategory);
            }
            var seasons=Competition05Card("RankingSeasons");
            Competition05Text("SeasonsTitle",seasons,"СЕЗОН",15,true);
            var seasonCode=Input("SeasonCode","Код сезона (пусто — текущий)",selectedSeason);
            seasonCode.transform.SetParent(seasons,false);seasonCode.textComponent.supportRichText=false;
            Competition05Button("LoadSeason",seasons,"Показать выбранный сезон",()=>{if(!view())return;R1RankingNavigation next=navigation.ForSeason(seasonCode.text);Run(()=>ShowLeaderboard(selectedMembership,next.Category,next.RequestedSeason));});
            Competition05Button("CurrentSeason",seasons,"Перейти к текущему сезону",()=>{if(!view())return;R1RankingNavigation next=navigation.ForSeason(null);Run(()=>ShowLeaderboard(selectedMembership,next.Category,next.RequestedSeason));});
            ActionButton("RankingRefresh","Обновить выбранный рейтинг",()=>{if(view())Run(()=>ShowLeaderboard(selectedMembership,selectedCategory,selectedSeason));});
            ActionButton("RankingBack","К сообществам и выбору масштаба",()=>{if(view())ShowSocial();});
            if(!R1RankingPresentation.ShowRows(board))
            {
                var hidden=Competition05Card("RankingNotPublished");
                Competition05Text("SuppressionTitle",hidden,"МЕСТА ПОКА НЕ ПОКАЗЫВАЮТСЯ",18,true);
                Competition05Text("SuppressionReason",hidden,R1RankingPresentation.Explanation(board.state),16);
                return;
            }
            Competition05Text("PublishedDay",content!,"Опубликовано: "+board.published_day+". Очки округлены по правилам публикации.",14);
            Competition05Text("AliasNotice",content!,"Показаны псевдонимы этого сообщества. Личные профили здесь не открываются.",13);
            if(board.rows.Length==0)Competition05Text("EmptyPublishedRows",content!,"В полученной публикации пока нет строк.",16);
            foreach(var shown in Competition05PublishedRows(board))
            {
                LeaderboardRow row=shown.Row;
                var target=new R1LeaderboardSelection(board,row,selectedMembership.community_id);
                int actionStart=visibleButtons.Count;
                ActionButton("Block-"+target.Alias,"Заблокировать игрока",()=>{if(!view())return;Run(async()=>
                {
                    SocialRequest action=CaptureSocialRequest();ProfileState state=await RefreshSocialProfile(action);action.Require();
                    try{await action.Api.PostAsync<Block,MutationResult>("/v1/blocks",new Block{command_id=Guid.NewGuid().ToString("D"),expected_revision=state.revision,target_alias=target.Alias,context_id=target.Context},action.Credentials,action.Token);}catch{action.Require();throw;}
                    action.Require();feedback="Блокировка подтверждена.";ShowSocial();
                });});
                ActionButton("Report-"+target.Alias,"Пожаловаться",()=>
                {
                    if(!view())return;Begin("Причина жалобы");Func<bool> reportView=CaptureSocialView();
                    foreach(string reason in new[]{"unsafe","unfair","spam","other"})
                    {
                        string selectedReason=reason;
                        ActionButton("Reason-"+reason,reason=="unsafe"?"Небезопасно":reason=="unfair"?"Нечестная игра":reason=="spam"?"Спам":"Другая причина",()=>{if(!reportView())return;Run(async()=>
                        {
                            SocialRequest action=CaptureSocialRequest();ProfileState state=await RefreshSocialProfile(action);action.Require();
                            try{await action.Api.PostAsync<Report,MutationResult>("/v1/reports",target.Report(state.revision,selectedReason),action.Credentials,action.Token);}catch{action.Require();throw;}
                            action.Require();feedback="Жалоба принята сервером.";ShowSocial();
                        });});
                    }
                });
                for(int index=actionStart;index<visibleButtons.Count;index++)
                {
                    var button=visibleButtons[index];button.transform.SetParent(shown.Card,false);
                    button.GetComponentInChildren<UnityEngine.UI.Text>().supportRichText=false;
                }
            }
        }
        private static string CategoryName(string value)=>value switch{"chalk"=>"Меловая дуэль","automatics"=>"Автоматика","varezhka"=>"Командное дело","adventure"=>"Приключения",_=>throw new ArgumentException("Unknown ranking category.")};
        private static string ScopeName(string scope)=>scope switch{"home"=>"Дом","yard"=>"Двор","school"=>"Школа","district"=>"Район","city"=>"Город","country"=>"Страна",_=>"Частная группа"};
    }
}
