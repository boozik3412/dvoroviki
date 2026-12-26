using System.Text.Json.Nodes;
using Dvoroviki.R1;

namespace Dvoroviki.R1.Checks;

public sealed partial class E01SourceChecks(string root,Action<bool,string> check)
{
    private WireContract Wire()=>new(Path.Combine(root,"server/R1/Contracts"));
    private R1Engine Engine(IR1Store store,TimeProvider clock)=>new(store,clock,R1Policy.Approved(),Wire(),new ContentCatalogue(Path.Combine(root,"server/R1/Inputs/Content-039d2771/content/r1-v001")),R1Balance.Load(Path.Combine(root,"data/balance.json")));
    private static AutomaticsBlueprint Aggressive()=>new(){Modules=["move","impulse"],Cards=[new(){Condition="enemy_within2",Action="impulse"},new(){Action="move"}]};
    private static AutomaticsBlueprint Shield()=>new(){Modules=["move","impulse","shield"],Cards=[new(){Action="shield"},new(){Action="impulse"}]};
    public async Task Run()
    {Model();await Arenas();await ReconcileAndUnlock();await ScoreBindings();await QuotaSemantics();await AllStandings();await LegacyAndRecovery();await SeasonBoundaries();await InterruptedAuto();}
    private void Model()
    {
        var state=new AutomaticsState();AutomaticsModel.Validate(Aggressive());AutomaticsModel.Validate(Shield());List<AutomaticsTick> frames=[];
        while(!AutomaticsModel.Finished(state))frames.Add(AutomaticsModel.Step(state,[Shield(),Aggressive()]));
        check(AutomaticsModel.Winner(state)==1&&state.Robots[0].Hp==10&&state.Robots[1].Hp==12,"E01/approved shield2 actual production model loses10:12 to approach/impulse");
        check(frames[3].Robots[0].Reason=="insufficient_energy"&&frames[3].Robots[0].Action=="wait","E01/first matching failed card never falls through; shield2 exposes tick4");
        var ko=new AutomaticsState{Robots=[new(){X=1},new(){X=3}]};while(!AutomaticsModel.Finished(ko))AutomaticsModel.Step(ko,[Aggressive(),Aggressive()]);
        check(ko.Robots.All(r=>r.Hp==0)&&AutomaticsModel.Winner(ko) is null,"E01/simultaneous knockout production model draws without seat tiebreak");
        foreach(var invalid in new AutomaticsBlueprint[]{new(){Modules=["move","impulse","shield","repair","dash"],Cards=Shield().Cards},new(){Modules=["move","impulse"],Cards=Shield().Cards},new(){Modules=["move","impulse","repair","dash"],Cards=Aggressive().Cards}})
        {bool rejected=false;try{AutomaticsModel.Validate(invalid);}catch(ApiFault){rejected=true;}check(rejected,"E01/invalid module count/missing action/budget reject before ready");}
    }
    private async Task<(Guid Id,List<R1Connection> Connections)> Room(R1Engine e,FixtureIdentity[] identities,string mode,AutomaticsBlueprint[]? programs=null,bool practice=false)
    {
        string version=mode=="automatics"?ApprovedRules.Automatics:Wire().Document["rules"]![mode]!["version"]!.GetValue<string>();string? code=null;Guid id=Guid.Empty;
        foreach(var identity in identities)
        {
            var joined=await FoundationChecks.Call(e,"POST","/v1/matches",identity.Token,await FoundationChecks.Mutation(e,identity,new{mode,participants=identities.Length,rules_version=version,room_code=code,practice}));
            if(joined.StatusCode!=200)throw new InvalidOperationException("Join "+joined.Body.ToJsonString());code=Codec.String(joined.Body,"room_code");id=Codec.Id(joined.Body,"match_id");
        }
        List<R1Connection> connections=[];foreach(var identity in identities)connections.Add(await MatchChecks.Connect(e,identity,id));
        if(programs is not null)for(int n=0;n<identities.Length;n++)
        {var blueprint=Codec.Obj(programs[n]);var sent=await MatchChecks.Send(e,connections[n],"automatics.submit",Codec.Obj(new{rules_version=version,blueprint,blueprint_sha256=Codec.CanonicalHash(blueprint)}));if(sent.StatusCode!=200)throw new InvalidOperationException("Program submit "+sent.Body.ToJsonString());}
        foreach(var connection in connections){var ready=await MatchChecks.Send(e,connection,"ready",new JsonObject());if(ready.StatusCode!=200)throw new InvalidOperationException("Ready "+ready.Body.ToJsonString());}
        return(id,connections);
    }
    private async Task Arenas()
    {
        await using var store=new MemoryStore();var clock=new FixtureClock(new DateTimeOffset(2026,10,21,0,0,0,TimeSpan.Zero));var e=Engine(store,clock);await e.Initialize();using var a=new FixtureIdentity();using var b=new FixtureIdentity();await FoundationChecks.Login(e,a);await FoundationChecks.Login(e,b);
        var caps=R1Host.Capabilities(e);Wire().ValidateResponse("GET","/v1/capabilities",caps);check(caps.Body["modes"]!.AsArray().Count==3&&e.PolicyGates().All(g=>g is not("arena_rewards_limits" or "arena_scoring" or "hero_unlock_thresholds" or "automatics_rules")),"E01/owner approved gates opened, externalage/provider gates remain");
        var room=await Room(e,[a,b],"automatics",[Shield(),Aggressive()]);var first=await e.ConnectionSnapshot(room.Connections[0]);Wire().Validate("MatchSnapshot",first);check(Codec.String(first,"state")=="running","E01/two online human programs start authoritative Automatics");
        await e.Disconnect(room.Connections[1]);clock.Advance(TimeSpan.FromSeconds(2));await e.Tick();
        check((await store.Read(w=>w.Matches[room.Id].Automatics!.Tick))==4,"E01/Automatics simulation continues original program while human disconnects");
        room.Connections[1]=await MatchChecks.Connect(e,b,room.Id);clock.Advance(TimeSpan.FromSeconds(28));await e.Tick();
        var result=await FoundationChecks.Call(e,"GET","/v1/matches/"+room.Id+"/result",b.Token);Wire().Validate("MatchSnapshot",result.Body);
        check(Codec.String(result.Body["result"]!.AsObject(),"outcome")=="win"&&await store.Read(w=>w.Receipts.Values.Where(r=>r.ProfileId==b.Profile).Sum(r=>r.Xp))==30,"E01/approved Automatics result gives30XP winner, no loss/draw mint");
        var replay=await FoundationChecks.Call(e,"GET","/v1/matches/"+room.Id+"/replay",a.Token);check(replay.StatusCode==200&&replay.Body["ticks"]!.AsArray().Count==60,"E01/server replay survives reconnect and contains60 typed steps");
        int receipts=await store.Read(w=>w.Receipts.Count);await e.Tick();check(await store.Read(w=>w.Receipts.Count)==receipts,"E01/terminal tick never settles twice");
        for(int n=0;n<2;n++){var next=await Room(e,[a,b],"chalk");await MatchChecks.Send(e,next.Connections[0],"cancel",new JsonObject());}
        check(await store.Read(w=>w.Receipts.Values.Where(r=>r.ProfileId==b.Profile).Sum(r=>r.Xp))==60,"E01/shared unordered pair first2settled across two PvP modes, third zero");
        var practiceRoom=await Room(e,[a,b],"chalk",practice:true);await MatchChecks.Send(e,practiceRoom.Connections[0],"cancel",new JsonObject());check(await store.Read(w=>w.Receipts.Values.Where(r=>r.SourceKey=="match:"+practiceRoom.Id).All(r=>r.Xp==0)),"E01/explicit human practice never consumes or grants approved competition rewards");
        clock.Advance(TimeSpan.FromDays(1));await FoundationChecks.Login(e,a,"profile_login",a.Profile);await FoundationChecks.Login(e,b,"profile_login",b.Profile);
        var changedDay=await Room(e,[a,b],"chalk");await MatchChecks.Send(e,changedDay.Connections[0],"cancel",new JsonObject());check(await store.Read(w=>w.Receipts.Values.Where(r=>r.ProfileId==b.Profile).Sum(r=>r.Xp))==90,"E01/new UTC source day has independent pair budget, no reset replay exploit");
    }
    private async Task ReconcileAndUnlock()
    {
        await using var store=new MemoryStore();var clock=new FixtureClock(new DateTimeOffset(2026,10,21,0,0,0,TimeSpan.Zero));var e=Engine(store,clock);await e.Initialize();using var identity=new FixtureIdentity();await FoundationChecks.Login(e,identity);Guid first=await store.Read(w=>w.Profiles[identity.Profile].ActiveHeroId);
        var lease=await FoundationChecks.Call(e,"POST","/v1/activity/start",identity.Token,await FoundationChecks.Mutation(e,identity,new{device_key=identity.Fingerprint,region_id="chalk_quarters",capability="android.step_counter.ready"}));
        long start=clock.GetUtcNow().ToUnixTimeMilliseconds();await FoundationChecks.Call(e,"POST","/v1/profile/care",identity.Token,await FoundationChecks.Mutation(e,identity,new{event_id=Guid.NewGuid(),action="feed"}));clock.Advance(TimeSpan.FromMinutes(2));
        var finish=Codec.Obj(new{command_id=Guid.NewGuid(),expected_revision=Codec.Long(lease.Body,"revision"),event_id=Guid.NewGuid(),lease_id=Codec.Id(lease.Body,"lease_id"),segments=new[]{new{segment_id=Guid.NewGuid(),source="android.step_counter",boot_id="android-boot-count:3",phase="measured",gap_reason="None",start_utc_ms=start,end_utc_ms=start+120000,measured_steps=200,unattributed_steps=0,checkpoints=new[]{new{counter=500L,event_elapsed_nanos=1_000_000_000L,observed_elapsed_nanos=1_000_000_000L,observed_utc_ms=start},new{counter=700L,event_elapsed_nanos=121_000_000_000L,observed_elapsed_nanos=121_000_000_000L,observed_utc_ms=start+120000}}}}});
        var done=await FoundationChecks.Call(e,"POST","/v1/activity/finish",identity.Token,finish);check(done.StatusCode==200&&Codec.Long(done.Body,"xp_delta")==20,"E01/C02 immutable stale offline finish merges delta after ordinary care revision");
        var retry=await FoundationChecks.Call(e,"POST","/v1/activity/finish",identity.Token,finish);check(JsonNode.DeepEquals(done.Body,retry.Body),"E01/byte-identical offline retry returns exact receipt, not new revision");
        var status=await FoundationChecks.Call(e,"GET","/v1/activity/leases/"+Codec.String(lease.Body,"lease_id"),identity.Token);check(status.StatusCode==200&&Codec.String(status.Body,"state")=="completed","E01/consumer lease reconciliation route reports completed source privately");
        await store.Transact(w=>{var p=w.Profiles[identity.Profile];p.Heroes[0].Xp=900;p.Heroes[0].Level=4;for(int n=0;n<6;n++)p.MeaningfulDays.Add("2026-09-"+(n*2+1).ToString("00"));return true;});
        string original=await store.Read(w=>w.Profiles[identity.Profile].Heroes[0].Archetype),other=original=="impulse"?"glyph":"impulse";
        var second=await FoundationChecks.Call(e,"POST","/v1/profile/recruit",identity.Token,await FoundationChecks.Mutation(e,identity,new{archetype=other}));check(second.StatusCode==200&&second.Body["heroes"]!.AsArray().Count==2&&Codec.Id(second.Body["heroes"]![0]!.AsObject(),"hero_id")==first,"E01/L4+7nonconsecutivemeaningfuldays recruits secondL1 without replacing first");
        await store.Transact(w=>{var p=w.Profiles[identity.Profile];p.Heroes[0].Xp=2500;p.Heroes[0].Level=6;return true;});
        string third=new[]{"impulse","glyph","bastion"}.Single(h=>h!=original&&h!=other);var thirdReply=await FoundationChecks.Call(e,"POST","/v1/profile/recruit",identity.Token,await FoundationChecks.Mutation(e,identity,new{archetype=third}));check(thirdReply.StatusCode==200&&thirdReply.Body["heroes"]!.AsArray().Count==3,"E01/L6+same7daycounter recruits third; no day reset or extra timer");
    }
    private async Task ScoreBindings()
    {
        await using var store=new MemoryStore();var clock=new FixtureClock(new DateTimeOffset(2026,10,21,0,0,0,TimeSpan.Zero));var e=Engine(store,clock);await e.Initialize();using var person=new FixtureIdentity();await FoundationChecks.Login(e,person);
        var member=await FoundationChecks.Call(e,"POST","/v1/memberships",person.Token,await FoundationChecks.Mutation(e,person,new{scope="country",locality_id="ru"}));Guid id=Codec.Id(member.Body,"community_id");
        var ticket=await FoundationChecks.Call(e,"POST","/v1/tickets",person.Token,await FoundationChecks.Mutation(e,person,new{kind="puzzle",content_id="PUZ-001",content_version="r1-v001"}));
        var answer=await FoundationChecks.Call(e,"POST","/v1/completions",person.Token,await FoundationChecks.Mutation(e,person,new{event_id=Guid.NewGuid(),ticket_id=Codec.Id(ticket.Body,"ticket_id"),kind="puzzle",answer=new{commands=new[]{"D","D","D","R","R","R"}}}));
        check(answer.StatusCode==200&&await store.Read(w=>w.Scores.Single().Score)==10,"E01/real accepted puzzle receipt creates adventure10 in bound membership, not fixture XP score");
        var q=new Dictionary<string,string>{{"scope","country"},{"community_id",id.ToString()},{"category","adventure"}};var board=await FoundationChecks.Call(e,"GET","/v1/leaderboards",person.Token,query:q);
        check(board.StatusCode==200&&Codec.String(board.Body,"state")=="small_sample"&&board.Body["rows"]!.AsArray().Count==0&&Codec.Long(board.Body,"self_score_exact")==10,"E01/own live real points remain private while public cohort is small");
        clock.Advance(TimeSpan.FromDays(1));await FoundationChecks.Login(e,person,"profile_login",person.Profile);board=await FoundationChecks.Call(e,"GET","/v1/leaderboards",person.Token,query:q);
        check(Codec.String(board.Body,"published_day")=="2026-10-21"&&Codec.String(board.Body,"score_policy_version")==ApprovedRules.Scores,"E01/daily UTC cutoff and actual score policy version published without fake rows");
        check(await store.Read(w=>w.Tickets.Values.Single().Binding!.Memberships.Single().CommunityId)==id,"E01/source-start membership snapshot persisted rather than later membership lookup");
    }
}
