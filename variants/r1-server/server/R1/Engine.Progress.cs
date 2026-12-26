using System.Text.Json.Nodes;
using Dvoroviki.Progression;

namespace Dvoroviki.R1;

public sealed partial class R1Engine
{
    public string[] AdvertisedModes()=>policy.OwnerApproved?["chalk","automatics","varezhka"]:["chalk","varezhka"];
    public string[] PolicyGates()=>new[]{"real_users_age_consent_channel","production_content_approval","store_provider","pilot_acceptance"}
        .Concat(policy.ArenaConfigured?[]:new[]{"arena_rewards_limits"}).Concat(policy.ScorePolicyVersion.Length>0?[]:new[]{"arena_scoring"})
        .Concat(policy.SecondHeroLevel is >0 && policy.ThirdHeroLevel is >0?[]:new[]{"hero_unlock_thresholds"}).Concat(policy.AutomaticsVersion.Length>0?[]:new[]{"automatics_rules"}).ToArray();
    private ApiReply ProfileRequest(World w,SessionData session,Guid id,string method,string path,JsonObject body,Dictionary<string,string> query)
    {
        var p=w.Profiles[id];
        if(path=="/v1/expeditions"||path.StartsWith("/v1/expeditions/",StringComparison.Ordinal)||path=="/v1/inventory"||path.StartsWith("/v1/inventory/",StringComparison.Ordinal)||path.StartsWith("/v1/decor/",StringComparison.Ordinal)||path=="/v1/headquarters/decor"||path.StartsWith("/v1/headquarters/decor/",StringComparison.Ordinal))return ExpeditionHttp(w,p,method,path,body,query);
        if(method=="GET"&&path.StartsWith("/v1/activity/leases/",StringComparison.Ordinal))
        {
            if(!Guid.TryParseExact(path[20..],"D",out Guid leaseId)||!w.Leases.TryGetValue(leaseId,out var l)||l.ProfileId!=id)throw new ApiFault("not_found",404);
            var status=Codec.Obj(new{lease_id=l.Id,revision=p.Revision,start_revision=l.StartRevision,state=l.ReceiptId is not null?"completed":Now>=l.Expires?"expired":"active",issued_utc=Codec.Utc(l.Issued),expires_utc=Codec.Utc(l.Expires),rules_version=balance.Version});
            status["receipt_id"]=l.ReceiptId?.ToString("D");return new ApiReply(200,status);
        }
        if(method=="GET" && (path=="/v1/profile"||path=="/v1/outbox"))return new ApiReply(200,ProfileState(w,p));
        if(method=="GET" && path=="/v1/content/manifest")return new ApiReply(200,content.Manifest());
        if(method=="GET" && path.StartsWith("/v1/receipts/",StringComparison.Ordinal))
        {
            if(!Guid.TryParse(path[13..],out Guid rid)||!w.Receipts.TryGetValue(rid,out var receipt)||receipt.ProfileId!=id)throw new ApiFault("not_found",404);
            return new ApiReply(200,ReceiptView(receipt));
        }
        string? schema=path switch
        {
            "/v1/profile/loadout"=>"Loadout","/v1/profile/care"=>"Care","/v1/tickets"=>"TicketRequest","/v1/completions"=>"Completion",
            "/v1/outbox/ack"=>"OutboxAck","/v1/activity/start"=>"ActivityStart","/v1/activity/finish"=>"ActivityFinish","/v1/profile/import-mvp"=>"Migration",_=>null
        };
        if(method=="POST" && schema is not null)
        {
            wire.Validate(schema,body);
            return Command(w,id,path,body,next=>
            {
                var player=next.Profiles[id];
                // A source/event replay is resolved before revision checks, but only after profile authentication.
                if(path=="/v1/completions" && next.Tickets.TryGetValue(Codec.Id(body,"ticket_id"),out var existing) && existing.ProfileId==id && existing.ReceiptId is Guid completed)
                    return SameReceipt(next.Receipts[completed],body);
                if(path=="/v1/activity/finish" && next.Leases.TryGetValue(Codec.Id(body,"lease_id"),out var lease) && lease.ProfileId==id && lease.ReceiptId is Guid done)
                    return SameReceipt(next.Receipts[done],body);
                if(body["event_id"] is not null)
                {
                    var old=next.Receipts.Values.SingleOrDefault(r=>r.ProfileId==id && r.EventId==Codec.Id(body,"event_id"));
                    if(old is not null)return SameReceipt(old,body);
                }
                if(path=="/v1/profile/import-mvp"&&next.Migrations.Values.Any(m=>m.ProfileId==id))return ImportMvp(next,player,body);
                if(path=="/v1/activity/finish")
                {
                    if(!next.Leases.TryGetValue(Codec.Id(body,"lease_id"),out var sourceLease)||sourceLease.ProfileId!=id)throw new ApiFault("not_found",404);
                    if(sourceLease.DeviceKey!=next.Accounts[session.AccountId].CredentialFingerprint)throw new ApiFault("device_mismatch",403);
                    long proposed=Codec.Long(body,"expected_revision");
                    if(proposed>player.Revision||proposed<sourceLease.StartRevision)throw new ApiFault("stale_revision");
                }
                else Revision(player.Revision,body);
                return path switch
                {
                    "/v1/profile/loadout"=>Loadout(next,player,body),"/v1/profile/care"=>Care(next,player,body),
                    "/v1/tickets"=>Ticket(next,player,body),"/v1/completions"=>Complete(next,player,body),
                    "/v1/outbox/ack"=>Acknowledge(next,player,body),"/v1/activity/start"=>ActivityStart(next,player,session,body),
                    "/v1/activity/finish"=>ActivityFinish(next,player,body),"/v1/profile/import-mvp"=>ImportMvp(next,player,body),_=>throw new ApiFault("not_found",404)
                };
            });
        }
        return FeatureHttp(w,session,p,method,path,body,query);
    }
    private static List<Guid> Squad(PlayerData p)=>p.SquadIds.Count==0?[p.ActiveHeroId]:p.SquadIds.ToList();
    private JsonObject ProfileState(World w,PlayerData p)=>Codec.Obj(new{revision=p.Revision,profile_key=p.Id,
        heroes=p.Heroes.Select(h=>new{hero_id=h.Id,archetype=h.Archetype,xp=h.Xp,level=h.Level,stage=h.Stage,trust=h.Trust}).ToArray(),
        active_hero_id=p.ActiveHeroId,sparks=p.Sparks,meaningful_days=p.MeaningfulDays.Count,inventory=OwnedItems(w,p),equipped_item_ids=p.Equipped.ToArray(),
        pending_receipts=w.Outbox.Values.Where(o=>o.ProfileId==p.Id&&!o.Acked).OrderBy(o=>o.ReceiptId).Take(1000).Select(o=>ReceiptView(w.Receipts[o.ReceiptId])).ToArray(),policy_gates=PolicyGates(),
        migration=w.Migrations.Values.Where(m=>m.ProfileId==p.Id).Select(MigrationView).SingleOrDefault()});
    private static JsonObject MigrationView(MigrationData m)=>Codec.Obj(new{migration_id=m.Id,profile_slot=m.Slot,source_profile_id=m.SourceProfileId,
        source_assignment_id=m.SourceAssignmentId,source_hero_id=m.SourceHeroId,server_hero_id=m.ServerHeroId,source_sha256=m.PayloadHash,synthetic_only=true});
    private static JsonObject ReceiptView(ReceiptData r)
    {
        var view=Codec.Obj(new{receipt_id=r.Id,event_id=r.EventId,status=r.Status,xp_delta=r.Xp,sparks_delta=r.Sparks,
        expedition_delta=r.Expedition,trust_delta=r.Trust,reasons=r.Reasons,rules_version=r.RulesVersion,revision=r.Revision,reward_state=r.RewardState,
        hero_xp=r.HeroXp.Select(h=>new{hero_id=h.Key,xp=h.Value}).ToArray(),reward_policy_version=r.RewardPolicyVersion,score_policy_version=r.ScorePolicyVersion});
        if(r.Operation is not null)view["operation"]=Codec.Obj(r.Operation);return view;
    }
    private static string EventHash(JsonObject body)
    {
        var payload=(JsonObject)body.DeepClone();payload.Remove("command_id");payload.Remove("expected_revision");payload.Remove("event_id");
        return Codec.CanonicalHash(payload);
    }
    private static ApiReply SameReceipt(ReceiptData receipt,JsonObject body)
    {
        if(receipt.PayloadHash!=EventHash(body))throw new ApiFault("duplicate_payload");
        // A changed event ID cannot mint a second receipt for the same ticket/lease.
        return new ApiReply(200,ReceiptView(receipt));
    }
    private ApiReply Loadout(World w,PlayerData p,JsonObject body)
    {
        var ids=body["hero_ids"]!.AsArray().Select(n=>Guid.Parse(n!.GetValue<string>())).ToList();Guid active=Codec.Id(body,"active_hero_id");
        var equipped=body["equipped_item_ids"]!.AsArray().Select(n=>n!.GetValue<string>()).ToList();
        if(policy.ExpeditionsEnabled&&equipped.Any(i=>ExpeditionCatalog.Items.ContainsKey(i)))throw new ApiFault("typed_item_slot_required",400);
        if(ids.Count is <1 or >3||ids.Distinct().Count()!=ids.Count||ids.Any(id=>!p.Heroes.Any(h=>h.Id==id))||!ids.Contains(active)||equipped.Distinct().Count()!=equipped.Count||equipped.Any(i=>!OwnedItems(w,p).Contains(i)))throw new ApiFault("loadout_invalid",400);
        if(!policy.OwnerApproved&&(w.Tickets.Values.Any(t=>t.ProfileId==p.Id&&t.ReceiptId is null&&Now<t.Expires)||w.Leases.Values.Any(l=>l.ProfileId==p.Id&&l.ReceiptId is null&&Now<l.Expires)||w.Matches.Values.Any(m=>m.Seats.Any(s=>s.ProfileId==p.Id)&&m.State is "running" or "waiting" or "ready")))throw new ApiFault("bound_squad_busy");
        p.SquadIds=ids;p.ActiveHeroId=active;p.Equipped=equipped;p.Revision++;return new ApiReply(200,ProfileState(w,p));
    }
    private ReceiptData Grant(World w,PlayerData p,Guid eventId,string source,string kind,long xp,long sparks,long expedition,long trust,List<string> reasons,
        List<Guid> bound,Guid active,string day,string payloadHash,string status="accepted",string? rewardState=null,string? rulesVersion=null)
    {
        var distribution=SquadXp.Distribute(xp,bound.Count,bound.IndexOf(active),balance);
        var r=new ReceiptData{Id=Guid.CreateVersion7(),ProfileId=p.Id,EventId=eventId,SourceKey=source,Kind=kind,Xp=xp,Sparks=sparks,Expedition=expedition,Trust=trust,
            Reasons=reasons,RulesVersion=rulesVersion??balance.Version,Status=status,RewardState=rewardState??(xp+sparks+expedition+trust>0?"granted":"zero"),PayloadHash=payloadHash,Created=Now};
        for(int i=0;i<bound.Count;i++)
        {
            var hero=p.Heroes.Single(h=>h.Id==bound[i]);hero.Xp=checked(hero.Xp+distribution.Shares[i]);hero.Level=HeroProgression.LevelFor(hero.Xp,balance);r.HeroXp[hero.Id]=distribution.Shares[i];
        }
        p.Heroes.Single(h=>h.Id==active).Trust+=trust;p.Sparks=checked(p.Sparks+sparks);
        if((kind is "story" or "puzzle" && xp>0)||(kind=="activity"&&reasons.Contains("measured_steps")))
        {p.MeaningfulDays.Add(day);if(p.MeaningfulDays.Count>=7)p.BondState="bonded";}
        if(xp>0||sparks>0||expedition>0)p.RedrawUsed=true;
        p.Revision++;r.Revision=p.Revision;w.Receipts.Add(r.Id,r);w.Outbox.Add(r.Id,new OutboxData{ReceiptId=r.Id,ProfileId=p.Id});
        RecordFixtureScore(w,p,kind,xp,day);
        return r;
    }
    private static int Daily(PlayerData p,string key)=>p.Daily.GetValueOrDefault(key);
    private static void Increment(PlayerData p,string key,int amount=1)=>p.Daily[key]=checked(Daily(p,key)+amount);
    private long Trust(PlayerData p,string source,string day,Guid hero,int sourceCap)
    {
        string marker=source+":"+day;
        if(p.CareMarks.Contains(marker))return 0;
        p.CareMarks.Add(marker);int grant=Math.Min(2,Math.Min(10-Daily(p,"trust:"+day),sourceCap-Daily(p,source.Split('.')[0]+":"+day)));
        if(grant<=0)return 0;Increment(p,"trust:"+day,grant);Increment(p,source.Split('.')[0]+":"+day,grant);return grant;
    }
    private void Needs(PlayerData p)
    {
        TimeSpan away=Now-p.LastSeen;
        if(p.DecayAnchor==default)p.DecayAnchor=p.LastSeen;
        if(away>TimeSpan.FromHours(1)){p.Hunger=Math.Max(p.Hunger,60);p.Energy=80;p.Mood=Math.Max(p.Mood,70);p.DecayAnchor=Now;}
        else if(away>TimeSpan.Zero){int decay=(int)Math.Max(0,(Now-p.DecayAnchor).TotalMinutes/10);p.Hunger=Math.Max(0,p.Hunger-decay);p.Energy=Math.Max(0,p.Energy-decay);p.DecayAnchor=p.DecayAnchor.AddMinutes(decay*10);}
        p.LastSeen=Now;
    }
    private ApiReply Care(World w,PlayerData p,JsonObject b)
    {
        string day=Codec.Day(Now),action=Codec.String(b,"action");Needs(p);
        switch(action){case "feed":p.Hunger=Math.Min(100,p.Hunger+20);break;case "play":p.Mood=Math.Min(100,p.Mood+20);break;case "wash":p.Mood=Math.Min(100,p.Mood+10);break;case "rest":p.Energy=100;break;}
        long trust=Trust(p,"care."+action,day,p.ActiveHeroId,6);
        var r=Grant(w,p,Codec.Id(b,"event_id"),"care:"+Codec.Id(b,"event_id"),"care",0,0,0,trust,["care_no_xp_no_currency"],Squad(p),p.ActiveHeroId,day,EventHash(b));
        return new ApiReply(200,ReceiptView(r));
    }
    private ApiReply Ticket(World w,PlayerData p,JsonObject b)
    {
        string kind=Codec.String(b,"kind"),id=Codec.String(b,"content_id"),version=Codec.String(b,"content_version");
        var item=content.Find(id,version,kind,Codec.OptionalString(b,"presentation"));
        if(policy.Mode!="internal_fixture")throw new ApiFault("content_approval_required",403);
        var t=new TicketData{Id=Guid.CreateVersion7(),ProfileId=p.Id,Kind=kind,ContentId=id,ContentVersion=version,FamilyId=kind=="story"?Codec.String(item,"story_family"):"",
            RulesVersion=balance.Version,Day=Codec.Day(Now),Issued=Now,Expires=Now.AddHours(24),HeroIds=Squad(p),ActiveHeroId=p.ActiveHeroId,ContentSnapshot=item,Binding=BindSource(w,p),ExpeditionLoadout=policy.ExpeditionsEnabled?CaptureExpeditionLoadout(w,p):null};
        w.Tickets.Add(t.Id,t);p.Revision++;
        return new ApiReply(200,Codec.Obj(new{ticket_id=t.Id,kind=t.Kind,content_id=t.ContentId,content_version=t.ContentVersion,rules_version=t.RulesVersion,
            issued_utc=Codec.Utc(t.Issued),expires_utc=Codec.Utc(t.Expires),day_key=t.Day,revision=p.Revision}));
    }
    private void Bound(PlayerData p,List<Guid> heroes,Guid active)
    {
        if(policy.OwnerApproved){if(heroes.Count is <1 or >3||heroes.Distinct().Count()!=heroes.Count||!heroes.Contains(active)||heroes.Any(id=>p.Heroes.All(h=>h.Id!=id)))throw new ApiFault("bound_squad_changed");}
        else if(!Squad(p).SequenceEqual(heroes)||p.ActiveHeroId!=active)throw new ApiFault("bound_squad_changed");
    }
    private ApiReply Complete(World w,PlayerData p,JsonObject b)
    {
        if(!w.Tickets.TryGetValue(Codec.Id(b,"ticket_id"),out var t)||t.ProfileId!=p.Id)throw new ApiFault("not_found",404);
        if(t.Kind!=Codec.String(b,"kind"))throw new ApiFault("content_kind_mismatch",400);
        if(t.WithdrawnUnsafe)throw new ApiFault("content_withdrawn",403);
        if(Now>t.Expires.AddHours(48))throw new ApiFault("delivery_expired");
        Bound(p,t.HeroIds,t.ActiveHeroId);
        string solved=ContentCatalogue.Evaluate(t.ContentSnapshot,t.Kind,b["answer"]!.AsObject());
        if(solved=="invalid")throw new ApiFault("answer_invalid",400);
        if(solved=="pages_incomplete")throw new ApiFault("page_sequence_incomplete");
        if(solved!="solved")throw new ApiFault("answer_incorrect"); // Same ticket remains retryable; optional open question is never sent/stored.
        long xp=0,sparks=0,trust=0;string reason="already_rewarded";
        if(t.Kind=="story")
        {
            string familyDay="story-family:"+t.Day+":"+t.FamilyId;
            var decision=StoryRewards.Evaluate(p.StoryFamilies.GetValueOrDefault(t.FamilyId),Daily(p,"story:"+t.Day),Daily(p,familyDay)>0,balance);
            xp=decision.Reward.Xp;sparks=decision.Reward.Sparks;reason=decision.Granted?"factual_answer_valid":decision.BlockReason.ToString();
            if(decision.Granted){Increment(p,"story:"+t.Day);Increment(p,familyDay);p.StoryFamilies[t.FamilyId]=p.StoryFamilies.GetValueOrDefault(t.FamilyId)+1;trust=Trust(p,"reading.first",t.Day,t.ActiveHeroId,2);}
        }
        else
        {
            var decision=PuzzleRewards.Evaluate(!p.SolvedPuzzles.Contains(t.ContentId),p.SolvedPuzzles.Count,Daily(p,"puzzle:"+t.Day),balance);
            xp=decision.Reward.Xp;sparks=decision.Reward.Sparks;reason=decision.Granted?"solution_valid":decision.BlockReason.ToString();
            if(decision.Granted){Increment(p,"puzzle:"+t.Day);p.SolvedPuzzles.Add(t.ContentId);}
        }
        var r=Grant(w,p,Codec.Id(b,"event_id"),"ticket:"+t.Id,t.Kind,xp,sparks,0,trust,[reason],t.HeroIds,t.ActiveHeroId,t.Day,EventHash(b));t.ReceiptId=r.Id;
        AdventureScore(w,p,t.Binding,r);
        return new ApiReply(200,ReceiptView(r));
    }
    private ApiReply Acknowledge(World w,PlayerData p,JsonObject b)
    {
        var ids=b["receipt_ids"]!.AsArray().Select(n=>Guid.Parse(n!.GetValue<string>())).ToArray();
        if(ids.Any(id=>!w.Outbox.TryGetValue(id,out var o)||o.ProfileId!=p.Id))throw new ApiFault("not_found",404);
        foreach(Guid id in ids)w.Outbox[id].Acked=true;p.Revision++;
        return new ApiReply(200,Codec.Obj(new{revision=p.Revision,status="acknowledged"}));
    }
}
