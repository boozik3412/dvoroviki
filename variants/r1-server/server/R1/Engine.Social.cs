using System.Globalization;
using System.Text.Json.Nodes;

namespace Dvoroviki.R1;

public sealed partial class R1Engine
{
    private static readonly string[] Scopes=["home","yard","school","district","city","country"];
    private static readonly Dictionary<string,string> FixtureDistricts=new(StringComparer.Ordinal){{"fixture-district-1","fixture-city-1"},{"fixture-district-2","fixture-city-1"},{"fixture-district-3","fixture-city-2"}};
    private static MembershipData Member(World w,Guid profile,Guid community)=>w.Memberships.Values.SingleOrDefault(m=>m.ProfileId==profile&&m.CommunityId==community&&m.State=="active")??throw new ApiFault("not_found",404);
    private static JsonObject MembershipView(MembershipData m)=>m.Scope=="family"?Codec.Obj(new{membership_key=m.Id,group_id=m.CommunityId,state=m.State}):Codec.Obj(new{membership_key=m.Id,community_id=m.CommunityId,scope=m.Scope,state=m.State});
    private string Season(World w,DateTimeOffset at)=>"r1-"+Math.Max(0,(int)((at-w.SeasonEpoch).TotalDays/28)).ToString("D4",CultureInfo.InvariantCulture);
    private string CommunityContext(World w,CommunityData c,string? season=null)=>"community:"+c.Id+":"+c.Scope+":"+(season??Season(w,Now));
    private ApiReply SocialHttp(World w,PlayerData p,string method,string path,JsonObject b,Dictionary<string,string> query)
    {
        if(method=="GET"&&path=="/v1/leaderboards")return policy.OwnerApproved?ApprovedLeaderboard(w,p,query):Leaderboard(w,p,query);
        if(method=="GET"&&path=="/v1/memberships")return new ApiReply(200,Codec.Obj(new{memberships=w.Memberships.Values.Where(m=>m.ProfileId==p.Id&&m.State=="active").Select(MembershipView).ToArray()}));
        if(method=="GET"&&path=="/v1/localities")return new ApiReply(200,Codec.Obj(new{fixture_only=true,districts=FixtureDistricts.Select(d=>new{locality_id=d.Key,city_id=d.Value}).ToArray(),country_id="ru"}));
        if(method=="GET"&&path=="/v1/shared-events")return SharedFeed(w,p,query);
        if(method=="GET"&&path.StartsWith("/v1/communities/",StringComparison.Ordinal))
        {
            if(!Guid.TryParse(path[16..],out Guid id)||!w.Communities.TryGetValue(id,out var c))throw new ApiFault("not_found",404);_=Member(w,p.Id,id);
            if(c.Scope is "district" or "city" or "country")throw new ApiFault("public_roster_hidden",403);
            return new ApiReply(200,GroupView(w,p,c));
        }
        string? schema=path switch{"/v1/communities"=>"CommunityCreate","/v1/invites"=>"InviteRequest","/v1/memberships"=>"MembershipRequest","/v1/blocks"=>"Block","/v1/reports"=>"Report","/v1/shared-events"=>"Share",
            "/v1/families"=>"FamilyCreate","/v1/families/invites"=>"InviteRequest","/v1/families/join"=>"FamilyJoin","/v1/invites/preview"=>"InvitePreviewRequest","/v1/profile/invitations"=>"InvitationPreference",_=>null};
        if(method=="POST"&&schema is not null)
        {
            wire.Validate(schema,b);
            bool knownCommand=b["command_id"] is not null&&w.Commands.ContainsKey(p.Id+"|"+Codec.Id(b,"command_id"));
            if(b["invite_code"] is not null&&!knownCommand)
            {
                p.InviteFailures.RemoveAll(t=>Now-t>=TimeSpan.FromMinutes(15));
                if(p.InviteFailures.Count>=5)return Codec.Error("invite_rate_limited",429,true);
                string hash=AuthCrypto.HashSecret(Codec.String(b,"invite_code"));
                if(!w.Invites.TryGetValue(hash,out var invitation)||invitation.Consumed||Now>=invitation.Expires)
                {p.InviteFailures.Add(Now);return Codec.Error("invite_invalid");}
            }
            if(path=="/v1/invites/preview")
            {
                var invite=w.Invites[AuthCrypto.HashSecret(Codec.String(b,"invite_code"))];var community=w.Communities[invite.CommunityId];
                if(Blocked(w,p.Id,invite.Issuer)||!p.InvitationsEnabled)throw new ApiFault("invite_unavailable",403);
                var view=GroupView(w,p,community,true);view["visibility_notice"]="Only explicitly shared cards; no private progress, account rights, routes or payment history. Join is voluntary; no proof of address, age or parenthood.";return new ApiReply(200,view);
            }
            return Command(w,p.Id,path,b,next=>
            {
                var player=next.Profiles[p.Id];Revision(player.Revision,b);
                if(path=="/v1/communities"||path=="/v1/families")
                {
                    string scope=path=="/v1/families"?"family":Codec.String(b,"scope"),name=Codec.String(b,"catalog_name_id");
                    if(scope is not("home" or "yard" or "school" or "family"))throw new ApiFault("catalogue_join_required",400);
                    if(name!=scope+".sun"&&!(scope=="family"&&name=="family.corner"))throw new ApiFault("catalog_name_invalid",400);
                    var c=new CommunityData{Id=Guid.CreateVersion7(),Scope=scope,CatalogName=name,Organizer=p.Id,OrganizerVerified=false};next.Communities[c.Id]=c;
                    return new ApiReply(200,MembershipView(JoinCommunity(next,player,c)));
                }
                if(path=="/v1/invites"||path=="/v1/families/invites")
                {
                    Guid id=Codec.Id(b,"community_id");_=Member(next,p.Id,id);var c=next.Communities[id];
                    if(c.Organizer!=p.Id||c.Scope is "district" or "city" or "country"||(path=="/v1/families/invites")!=(c.Scope=="family"))throw new ApiFault("forbidden",403);
                    if(c.Scope=="school"&&!c.OrganizerVerified)throw new ApiFault("organizer_verification_required",403);
                    string secret=AuthCrypto.NewSecret();var invite=new InviteData{CommunityId=id,Issuer=p.Id,Expires=Now.AddHours(24)};next.Invites[AuthCrypto.HashSecret(secret)]=invite;player.Revision++;
                    return new ApiReply(200,c.Scope=="family"?Codec.Obj(new{invite_code=secret,expires_utc=Codec.Utc(invite.Expires),group_id=id}):Codec.Obj(new{invite_code=secret,expires_utc=Codec.Utc(invite.Expires),scope=c.Scope}));
                }
                if(path=="/v1/memberships"||path=="/v1/families/join")
                {
                    string scope=path=="/v1/families/join"?"family":Codec.String(b,"scope");CommunityData c;
                    if(scope is "home" or "yard" or "school" or "family")
                    {
                        string hash=AuthCrypto.HashSecret(Codec.String(b,"invite_code"));var invite=next.Invites[hash];c=next.Communities[invite.CommunityId];
                        if(!player.InvitationsEnabled||Blocked(next,player.Id,invite.Issuer)||c.Scope!=scope||!next.Memberships.Values.Any(m=>m.ProfileId==invite.Issuer&&m.CommunityId==c.Id&&m.State=="active"))throw new ApiFault("invite_unavailable",403);
                        if(c.Scope=="school"&&!c.OrganizerVerified)throw new ApiFault("organizer_verification_required",403);invite.Consumed=true;
                    }
                    else c=PublicCommunity(next,player,scope,Codec.String(b,"locality_id"));
                    return new ApiReply(200,MembershipView(JoinCommunity(next,player,c)));
                }
                if(path=="/v1/profile/invitations")
                {player.InvitationsEnabled=b["enabled"]!.GetValue<bool>();player.Revision++;return new ApiReply(200,Codec.Obj(new{revision=player.Revision,status=player.InvitationsEnabled?"invitations_enabled":"invitations_disabled"}));}
                if(path is "/v1/blocks" or "/v1/reports")
                {
                    Guid target=ResolveAlias(next,player,Codec.String(b,"context_id"),Codec.String(b,"target_alias"));if(target==player.Id)throw new ApiFault("target_invalid",400);
                    if(path=="/v1/blocks")next.Blocks.Add(player.Id+"|"+target);
                    else next.Reports.Add(new AbuseData{Reporter=player.Id,Target=target,Context=Codec.String(b,"context_id"),Reason=Codec.String(b,"reason"),At=Now});
                    player.Revision++;return new ApiReply(200,Codec.Obj(new{revision=player.Revision,status=path=="/v1/blocks"?"blocked":"reported"}));
                }
                if(path=="/v1/shared-events")
                {
                    Guid community=Codec.Id(b,"community_id"),receipt=Codec.Id(b,"receipt_id");_=Member(next,player.Id,community);
                    if(next.Communities[community].Scope!="family")throw new ApiFault("private_family_required",403);
                    if(!next.Receipts.TryGetValue(receipt,out var r)||r.ProfileId!=player.Id)throw new ApiFault("not_found",404);
                    if(r.Kind is "chalk" or "varezhka")throw new ApiFault("joint_consent_required");
                    if(r.Kind is not("story" or "puzzle" or "activity")||r.Status!="accepted")throw new ApiFault("share_unavailable");
                    var card=next.SharedEvents.Values.SingleOrDefault(e=>e.Author==player.Id&&e.CommunityId==community&&e.ReceiptId==receipt);
                    if(card is null){card=new SharedData{Id=Guid.CreateVersion7(),Author=player.Id,CommunityId=community,ReceiptId=receipt};next.SharedEvents.Add(card.Id,card);}else card.Hidden=false;
                    player.Revision++;return new ApiReply(200,Codec.Obj(new{revision=player.Revision,status="explicitly_shared",shared_event_id=card.Id}));
                }
                throw new ApiFault("not_found",404);
            });
        }
        if(method=="DELETE"&&path.StartsWith("/v1/memberships/",StringComparison.Ordinal))
        {
            wire.Validate("Empty",b);if(!Guid.TryParse(path[16..],out Guid id)||!w.Memberships.TryGetValue(id,out var m))throw new ApiFault("not_found",404);
            var c=w.Communities[m.CommunityId];if(m.ProfileId!=p.Id){_=Member(w,p.Id,c.Id);if(c.Organizer!=p.Id)throw new ApiFault("not_found",404);}
            m.State=m.ProfileId==p.Id?"left":"revoked";
            foreach(var card in w.SharedEvents.Values.Where(e=>e.CommunityId==c.Id&&e.Author==m.ProfileId))card.Hidden=true;
            if(c.Organizer==m.ProfileId)foreach(var invite in w.Invites.Values.Where(i=>i.CommunityId==c.Id))invite.Consumed=true;
            p.Revision++;return new ApiReply(200,Codec.Obj(new{revision=p.Revision,status=m.State}));
        }
        if(method=="DELETE"&&path.StartsWith("/v1/shared-events/",StringComparison.Ordinal))
        {
            wire.Validate("Empty",b);if(!Guid.TryParse(path[18..],out Guid id)||!w.SharedEvents.TryGetValue(id,out var card)||card.Author!=p.Id)throw new ApiFault("not_found",404);
            card.Hidden=true;p.Revision++;return new ApiReply(200,Codec.Obj(new{revision=p.Revision,status="withdrawn"}));
        }
        throw new ApiFault("not_found",404);
    }
    private MembershipData JoinCommunity(World w,PlayerData p,CommunityData c)
    {
        var same=w.Memberships.Values.SingleOrDefault(m=>m.ProfileId==p.Id&&m.CommunityId==c.Id&&m.State=="active");if(same is not null)return same;
        if(c.Scope is "home" or "yard" or "school")
        {
            if(p.LastMembershipSwitch.TryGetValue(c.Scope,out var switched)&&Now-switched<TimeSpan.FromDays(28))throw new ApiFault("membership_switch_cooldown");
            p.LastMembershipSwitch[c.Scope]=Now;
        }
        if(c.Scope!="family")foreach(var old in w.Memberships.Values.Where(m=>m.ProfileId==p.Id&&m.Scope==c.Scope&&m.State=="active"))old.State="left";
        if(c.Scope=="district")foreach(var city in w.Memberships.Values.Where(m=>m.ProfileId==p.Id&&m.Scope=="city"&&m.State=="active"&&w.Communities[m.CommunityId].CatalogName!=FixtureDistricts[c.CatalogName]))city.State="left";
        var m=new MembershipData{Id=Guid.CreateVersion7(),ProfileId=p.Id,CommunityId=c.Id,Scope=c.Scope,Since=Now};w.Memberships.Add(m.Id,m);p.Revision++;return m;
    }
    private CommunityData PublicCommunity(World w,PlayerData p,string scope,string locality)
    {
        if(scope=="district") {if(!FixtureDistricts.ContainsKey(locality))throw new ApiFault("locality_invalid",400);}
        else if(scope=="city")
        {
            var district=w.Memberships.Values.SingleOrDefault(m=>m.ProfileId==p.Id&&m.Scope=="district"&&m.State=="active");
            if(district is null||FixtureDistricts[w.Communities[district.CommunityId].CatalogName]!=locality)throw new ApiFault("district_city_mismatch",400);
        }
        else if(scope!="country"||locality!="ru")throw new ApiFault("locality_invalid",400);
        var c=w.Communities.Values.SingleOrDefault(c=>c.Scope==scope&&c.CatalogName==locality);
        if(c is null){c=new CommunityData{Id=Guid.CreateVersion7(),Scope=scope,CatalogName=locality};w.Communities.Add(c.Id,c);}return c;
    }
    private JsonObject GroupView(World w,PlayerData requester,CommunityData c,bool preview=false)
    {
        bool organizer=!preview&&c.Organizer==requester.Id;string context=CommunityContext(w,c);
        var members=w.Memberships.Values.Where(m=>m.CommunityId==c.Id&&m.State=="active"&&!Blocked(w,requester.Id,m.ProfileId)).Select(m=>
        {
            var view=Codec.Obj(new{alias=Alias(w,m.ProfileId,context),avatar_id="avatar_circle",role=c.Organizer==m.ProfileId?"organizer":"member"});
            if(organizer||m.ProfileId==requester.Id)view["membership_key"]=m.Id.ToString("D");return view;
        }).ToArray();
        return Codec.Obj(new{community_id=c.Id,scope=c.Scope,catalog_name_id=c.CatalogName,organizer_verified=c.OrganizerVerified,members,private_group=true});
    }
    private Guid ResolveAlias(World w,PlayerData p,string context,string alias)
    {
        if(context.StartsWith("board:",StringComparison.Ordinal))
        {
            string[] parts=context.Split(':');if(parts.Length!=4||!Guid.TryParseExact(parts[1],"D",out Guid boardId)||!ApprovedRules.Categories.Contains(parts[2])||!w.Communities.TryGetValue(boardId,out var community))throw new ApiFault("target_invalid",404);
            _=Member(w,p.Id,boardId);string aliasContext=CommunityContext(w,community,parts[3])+":"+parts[2];
            return w.Scores.Where(s=>s.CommunityId==boardId&&s.Category==parts[2]&&s.Season==parts[3]).Select(s=>s.ProfileId).Distinct().SingleOrDefault(id=>Alias(w,id,aliasContext)==alias) is Guid boardTarget&&boardTarget!=Guid.Empty?boardTarget:throw new ApiFault("target_invalid",404);
        }
        string id=context.Contains(':')?context[(context.LastIndexOf(':')+1)..]:context;
        if(!Guid.TryParse(id,out Guid parsed))throw new ApiFault("target_invalid",404);
        if(w.Matches.TryGetValue(parsed,out var match)&&match.Seats.Any(s=>s.ProfileId==p.Id))
            return match.Seats.SingleOrDefault(s=>s.Alias==alias)?.ProfileId??throw new ApiFault("target_invalid",404);
        if(!w.Communities.TryGetValue(parsed,out var c))throw new ApiFault("target_invalid",404);_=Member(w,p.Id,c.Id);
        return w.Memberships.Values.Where(m=>m.CommunityId==c.Id).Select(m=>m.ProfileId).Distinct().SingleOrDefault(profile=>Alias(w,profile,CommunityContext(w,c))==alias) is Guid found&&found!=Guid.Empty?found:throw new ApiFault("target_invalid",404);
    }
    private ApiReply SharedFeed(World w,PlayerData p,Dictionary<string,string> query)
    {
        if(!query.TryGetValue("community_id",out string? text)||!Guid.TryParse(text,out Guid id)||!w.Communities.TryGetValue(id,out var c)||c.Scope!="family")throw new ApiFault("not_found",404);_=Member(w,p.Id,id);
        var cards=w.SharedEvents.Values.Where(e=>e.CommunityId==id&&!e.Hidden&&!Blocked(w,p.Id,e.Author)&&w.Receipts.ContainsKey(e.ReceiptId)).OrderBy(e=>e.Id).Take(100).Select(e=>new{shared_event_id=e.Id,author_alias=Alias(w,e.Author,CommunityContext(w,c)),kind=w.Receipts[e.ReceiptId].Kind,avatar_id="avatar_circle"}).ToArray();
        return new ApiReply(200,Codec.Obj(new{cards}));
    }
    private void RecordFixtureScore(World w,PlayerData p,string kind,long xp,string day)
    {
        if(!policy.FixtureValues||policy.ScorePolicyVersion!="FIXTURE_XP_UNIT_NOT_CANON"||kind is not("chalk" or "varezhka")||xp==0)return;
        var at=DateTimeOffset.ParseExact(day,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal);
        foreach(var member in w.Memberships.Values.Where(m=>m.ProfileId==p.Id&&m.State=="active"&&Scopes.Contains(m.Scope)))
            w.Scores.Add(new ScoreData{ProfileId=p.Id,CommunityId=member.CommunityId,Scope=member.Scope,Season=Season(w,at),Day=day,Score=xp});
    }
    private ApiReply Leaderboard(World w,PlayerData p,Dictionary<string,string> query)
    {
        if(!query.TryGetValue("scope",out string? scope)||!Scopes.Contains(scope)||!query.TryGetValue("community_id",out string? raw)||!Guid.TryParse(raw,out Guid id)||!w.Communities.TryGetValue(id,out var c)||c.Scope!=scope)throw new ApiFault("not_found",404);_=Member(w,p.Id,id);
        string season=Season(w,Now),day=Codec.Day(Now.AddDays(-1)),key=c.Id+"|"+season+"|"+day;
        if(!w.Boards.TryGetValue(key,out var board))
        {
            board=new BoardData{Scope=scope,CommunityId=id,Season=season,Day=day,State="policy_pending"};
            if(policy.FixtureValues&&policy.ScorePolicyVersion=="FIXTURE_XP_UNIT_NOT_CANON")
            {
                var totals=w.Scores.Where(s=>s.CommunityId==id&&s.Season==season&&string.CompareOrdinal(s.Day,day)<=0&&!w.DeletedProfiles.Contains(s.ProfileId)).GroupBy(s=>s.ProfileId).Select(g=>(Profile:g.Key,Score:g.Sum(s=>s.Score)/10*10)).ToArray();
                int minimum=scope is "home" or "yard" or "school"?3:20;board.State=totals.Length<minimum?"small_sample":"published";
                if(board.State=="published")
                {
                    var rows=totals.Select(t=>(Alias:Alias(w,t.Profile,CommunityContext(w,c,season)),t.Score)).OrderByDescending(t=>t.Score).ThenBy(t=>t.Alias,StringComparer.Ordinal).Take(100).ToArray();int rank=0;long previous=-1;
                    for(int i=0;i<rows.Length;i++){if(rows[i].Score!=previous)rank=i+1;previous=rows[i].Score;board.Rows.Add(Codec.Obj(new{alias=rows[i].Alias,avatar_id="avatar_circle",score_rounded=rows[i].Score,rank}));}
                }
            }
            w.Boards.Add(key,board);
        }
        var hidden=w.Memberships.Values.Where(m=>m.CommunityId==id&&Blocked(w,p.Id,m.ProfileId)).Select(m=>Alias(w,m.ProfileId,CommunityContext(w,c,season)))
            .Concat(w.DeletedProfiles.Select(profile=>Alias(w,profile,CommunityContext(w,c,season)))).ToHashSet();
        var visible=new JsonArray(board.Rows.Where(r=>!hidden.Contains(r!["alias"]!.GetValue<string>())).Select(r=>r!.DeepClone()).ToArray());
        string state=board.State;int visibleMinimum=scope is "home" or "yard" or "school"?3:20;
        if(state=="published"&&visible.Count<visibleMinimum){visible=[];state="small_sample";}
        return new ApiReply(200,Codec.Obj(new{scope,season_id=season,state,published_day=day,rows=visible}));
    }
}
