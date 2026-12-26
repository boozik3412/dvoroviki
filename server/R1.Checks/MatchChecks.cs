using System.Text.Json.Nodes;
using Dvoroviki.R1;
using Dvoroviki.ChalkDuel;

namespace Dvoroviki.R1.Checks;

public sealed class MatchChecks(string root,Action<bool,string> check)
{
    public static R1Policy FixturePolicy()=>new(){FixtureValues=true,ArenaPolicyVersion="FIXTURE_NOT_CANON_1",ChalkWinXp=17,CoopSuccessXp=19,CoopIncompleteXp=3,ArenaDailyLimit=100,PairDailyLimit=100};
    public static async Task<(Guid Match,R1Connection[] Connections)> Room(R1Engine engine,FixtureIdentity[] players,string mode)
    {
        string? room=null;Guid match=Guid.Empty;List<R1Connection> connections=[];
        foreach(var p in players)
        {
            var b=await FoundationChecks.Mutation(engine,p,new{mode,participants=players.Length,rules_version=mode=="chalk"?Game.RulesVersion:R1Engine.VarezhkaRules,room_code=room});
            var joined=await FoundationChecks.Call(engine,"POST","/v1/matches",p.Token,b);
            if(joined.StatusCode!=200)throw new InvalidOperationException("Fixture room join failed: "+joined.Body["code"]);
            room=Codec.String(joined.Body,"room_code");match=Codec.Id(joined.Body,"match_id");
        }
        foreach(var p in players)connections.Add(await Connect(engine,p,match));
        foreach(var c in connections)
        {
            var ready=await Send(engine,c,"ready",new JsonObject());if(ready.StatusCode!=200)throw new InvalidOperationException("Ready failed");
        }
        return(match,connections.ToArray());
    }
    public static async Task<R1Connection> Connect(R1Engine engine,FixtureIdentity player,Guid match)
    {
        var ticket=await FoundationChecks.Call(engine,"POST","/v1/matches/"+match+"/connect-ticket",player.Token,new JsonObject());
        return await engine.Connect(Codec.Obj(new{type="connect",contract_version=Codec.ContractVersion,connect_ticket=Codec.String(ticket.Body,"connect_ticket")}),Guid.NewGuid().ToString("N"));
    }
    public static async Task<JsonObject> Command(R1Engine engine,R1Connection c,string action,JsonObject payload)
    {
        var snapshot=await engine.ConnectionSnapshot(c);
        return Codec.Obj(new{type="command",contract_version=Codec.ContractVersion,match_id=c.MatchId,command_id=Guid.NewGuid(),expected_revision=Codec.Long(snapshot,"revision"),action,payload});
    }
    public static async Task<ApiReply> Send(R1Engine engine,R1Connection c,string action,JsonObject payload)
    {try{return await engine.MatchCommand(c,await Command(engine,c,action,payload));}catch(ApiFault e){return Codec.Error(e.Code,e.Status,e.Retryable);}}
    public async Task Run()
    {
        await using var store=new MemoryStore();var clock=new FixtureClock(new DateTimeOffset(2026,10,20,0,0,0,TimeSpan.Zero));
        var wire=new WireContract(Path.Combine(root,"server/R1/Contracts"));var content=new ContentCatalogue(Path.Combine(root,"server/R1/Inputs/Content-039d2771/content/r1-v001"));
        var engine=new R1Engine(store,clock,FixturePolicy(),wire,content,R1Balance.Load(Path.Combine(root,"data/balance.json")));await engine.Initialize();
        using var p0=new FixtureIdentity();using var p1=new FixtureIdentity();using var p2=new FixtureIdentity();using var p3=new FixtureIdentity();FixtureIdentity[] all=[p0,p1,p2,p3];
        foreach(var p in all)await FoundationChecks.Login(engine,p);
        var room=await Room(engine,[p0,p1],"chalk");var snapshot=await engine.ConnectionSnapshot(room.Connections[0]);wire.Validate("MatchSnapshot",snapshot);
        check(Codec.String(snapshot,"state")=="running"&&snapshot["seats"]!.AsArray().All(s=>s!["connected"]!.GetValue<bool>()),"chalk/two separately authenticated humans must connect and ready");
        check(!snapshot.ToJsonString().Contains(p1.Profile.ToString(),StringComparison.Ordinal)&&!snapshot.ToJsonString().Contains("profile_id",StringComparison.Ordinal),"match/projection never emits another player's private profile ID");
        int starter=snapshot["chalk"]!["current_seat"]!.GetValue<int>();
        clock.Advance(TimeSpan.FromSeconds(5));var badTurn=await Send(engine,room.Connections[1-starter],"chalk.move",Codec.Obj(new{row=0,column=0}));
        wire.Validate("MatchReply",badTurn.Body);check(badTurn.StatusCode==409,"chalk/turn enforced by server");
        var clockAfter=await engine.ConnectionSnapshot(room.Connections[0]);check(clockAfter["chalk"]!["clocks_ms"]![starter]!.GetValue<long>()==55000,"chalk/rejected command does not pause or reset active clock");
        var firstCommand=await Command(engine,room.Connections[starter],"chalk.move",Codec.Obj(new{row=0,column=0}));
        var firstReply=await engine.MatchCommand(room.Connections[starter],firstCommand);wire.Validate("MatchReply",firstReply.Body);
        check(JsonNode.DeepEquals(firstReply.Body,(await engine.MatchCommand(room.Connections[starter],firstCommand)).Body),"match/command journal returns exact same private ACK on replay");
        var changed=(JsonObject)firstCommand.DeepClone();changed["payload"]!["column"]=1;
        var duplicate=await engine.MatchCommand(room.Connections[starter],changed);wire.Validate("MatchReply",duplicate.Body);
        check(Codec.String(duplicate.Body["error"]!.AsObject(),"code")=="duplicate_payload","match/altered command payload rejected without extra move");
        var stale=await Command(engine,room.Connections[1-starter],"chalk.move",Codec.Obj(new{row=4,column=0}));stale["expected_revision"]=1;
        var staleReply=await engine.MatchCommand(room.Connections[1-starter],stale);wire.Validate("MatchReply",staleReply.Body);
        check(Codec.String(staleReply.Body["error"]!.AsObject(),"code")=="stale_revision"&&staleReply.Body["snapshot"]!["self_seat"]!.GetValue<int>()==1-starter,"match/stale ACK contains only authorized current snapshot");
        for(int column=0;column<3;column++)
        {
            await Send(engine,room.Connections[1-starter],"chalk.move",Codec.Obj(new{row=4,column}));
            await Send(engine,room.Connections[starter],"chalk.move",Codec.Obj(new{row=0,column=column+1}));
        }
        snapshot=await engine.ConnectionSnapshot(room.Connections[starter]);wire.Validate("MatchSnapshot",snapshot);
        check(Codec.String(snapshot,"state")=="settled"&&snapshot["chalk"]!["winning_line"]!.AsArray().Count==4,"chalk/pure pinned domain decides four-in-row terminal before board full");
        var settled=await store.Read(w=>w.Matches[room.Match]);check(settled.Receipts.Count==2&&await store.Read(w=>w.Receipts.Values.Where(r=>r.SourceKey=="match:"+room.Match).Sum(r=>r.Xp))==17,"chalk/exactly one receipt per participant; fixture XP only winner");
        check(await store.Read(w=>w.Profiles[p0.Profile].MeaningfulDays.Count+w.Profiles[p1.Profile].MeaningfulDays.Count)==0,"progress/arenas do not count as meaningful days");
        for(int i=0;i<3;i++)await engine.Tick();check(await store.Read(w=>w.Receipts.Count)==2,"match/repeated timer/result resolution cannot settle twice");
        var rematch=await Room(engine,[p0,p1],"chalk");var restarted=await engine.ConnectionSnapshot(rematch.Connections[0]);
        check(restarted["chalk"]!["current_seat"]!.GetValue<int>()==1-starter,"chalk/rematch alternates first move for the same human pair");
        await engine.Disconnect(rematch.Connections[0]);clock.Advance(TimeSpan.FromSeconds(14));await engine.Tick();
        check(await store.Read(w=>w.Matches[rematch.Match].State)=="running","chalk/reconnect grace remains open before 15 seconds");
        var reconnected=await Connect(engine,p0,rematch.Match);bool oldGone=false;
        try{await engine.ConnectionSnapshot(rematch.Connections[0]);}catch(ApiFault){oldGone=true;}check(oldGone,"match/new connection invalidates previous connection handle");
        check(Codec.String(await engine.ConnectionSnapshot(reconnected),"state")=="running","chalk/reconnect resumes same persisted board and clock");
        await engine.Disconnect(reconnected);clock.Advance(TimeSpan.FromSeconds(15));await engine.Tick();
        check(await store.Read(w=>w.Matches[rematch.Match].ResultReason)=="reconnect_expired"&&await store.Read(w=>w.Matches[rematch.Match].WinnerSeat)==1,"chalk/one absent loses only while human peer remains connected; never bot substitution");
        var both=await Room(engine,[p0,p1],"chalk");foreach(var c in both.Connections)await engine.Disconnect(c);clock.Advance(TimeSpan.FromSeconds(15));await engine.Tick();
        check(await store.Read(w=>w.Matches[both.Match].State)=="interrupted"&&await store.Read(w=>w.Receipts.Values.Where(r=>r.SourceKey=="match:"+both.Match).Sum(r=>r.Xp))==0,"chalk/both absent yields interruption, zero reward");
        var timed=await Room(engine,[p0,p1],"chalk");clock.Advance(TimeSpan.FromSeconds(60));var late=await Send(engine,timed.Connections[0],"chalk.move",Codec.Obj(new{row=0,column=0}));
        check(late.StatusCode==409&&await store.Read(w=>w.Matches[timed.Match].Moves.Count)==0&&await store.Read(w=>w.Matches[timed.Match].ResultReason)=="clock_expired","chalk/clock expiry has priority over a new move even without prior timer tick");
        foreach(int count in new[]{2,3,4})
        {
            var coop=await Room(engine,all.Take(count).ToArray(),"varezhka");
            for(int round=0;round<3;round++)
            {
                for(int step=0;step<6;step++)
                {
                    var views=await Task.WhenAll(coop.Connections.Select(engine.ConnectionSnapshot));foreach(var view in views)wire.Validate("MatchSnapshot",view);
                    int observer=views[0]["varezhka"]!["observer_seat"]!.GetValue<int>(),executor=views[0]["varezhka"]!["executor_seat"]!.GetValue<int>();
                    check(views.Count(v=>v.ContainsKey("private_clue"))==1&&views[observer].ContainsKey("private_clue"),"varezhka/"+count+"p private clue only active observer r"+round+"s"+step);
                    string direction=Codec.String(views[observer]["private_clue"]!.AsObject(),"direction");
                    var signalled=await Send(engine,coop.Connections[observer],"varezhka.signal",Codec.Obj(new{direction}));
                    var chosen=await Send(engine,coop.Connections[executor],"varezhka.choose",Codec.Obj(new{direction}));
                    check(signalled.StatusCode==200&&chosen.StatusCode==200,"varezhka/"+count+"p server role contributions accepted r"+round+"s"+step);
                }
                clock.Advance(TimeSpan.FromSeconds(10));
            }
            var final=await engine.ConnectionSnapshot(coop.Connections[0]);wire.Validate("MatchSnapshot",final);
            check(Codec.String(final,"state")=="settled"&&final["varezhka"]!["completed_crossings"]!.GetValue<int>()==3,"varezhka/"+count+"p completes three authoritative crossings");
            check(await store.Read(w=>w.Receipts.Values.Where(r=>r.SourceKey=="match:"+coop.Match).Sum(r=>r.Xp))==count*19,"varezhka/"+count+"p reward requires own executor+observer contribution and connection");
        }
        var transfer=await Room(engine,all,"varezhka");var view0=await engine.ConnectionSnapshot(transfer.Connections[0]);int lost=view0["varezhka"]!["observer_seat"]!.GetValue<int>();
        await engine.Disconnect(transfer.Connections[lost]);clock.Advance(TimeSpan.FromSeconds(10));await engine.Tick();
        var alive=await engine.ConnectionSnapshot(transfer.Connections[(lost+1)%4]);
        check(alive["varezhka"]!["observer_seat"]!.GetValue<int>()!=lost&&alive["varezhka"]!["executor_seat"]!.GetValue<int>()!=lost,"varezhka/after 10s disconnected role transfers to connected participants");
        foreach(var c in transfer.Connections.Where((_,i)=>i!=lost&&i!=(lost+1)%4))await engine.Disconnect(c);clock.Advance(TimeSpan.FromSeconds(10));await engine.Tick();
        check(await store.Read(w=>w.Matches[transfer.Match].State)=="interrupted"&&await store.Read(w=>w.Receipts.Values.Where(r=>r.SourceKey=="match:"+transfer.Match).Sum(r=>r.Xp))==0,"varezhka/fewer than two available interrupts without reward/quota");
        var automatic=await FoundationChecks.Call(engine,"POST","/v1/matches",p0.Token,await FoundationChecks.Mutation(engine,p0,new{mode="automatics",participants=2,rules_version="legacy-fortress"}));
        check(Codec.String(automatic.Body,"code")=="automatics_rules_required","automatics/unapproved rules never replaced by historical simulation");
        var noRewardEngine=new R1Engine(store,clock,new R1Policy(),wire,content,R1Balance.Load(Path.Combine(root,"data/balance.json")));
        var policyRoom=await Room(noRewardEngine,[p0,p1],"chalk");await Send(noRewardEngine,policyRoom.Connections[0],"cancel",new JsonObject());
        check(await store.Read(w=>w.Receipts.Values.Where(r=>r.SourceKey=="match:"+policyRoom.Match).Any(r=>r.RewardState=="pending_policy"&&r.Xp==0)),"policy/unconfigured arena values produce explicit pending_policy, not guessed numbers");
        var broken=await Room(engine,[p0,p1],"chalk");
        await store.Transact(w=>{w.Matches[broken.Match].Moves=[new MoveData{Seat=0,Row=0,Column=0},new MoveData{Seat=0,Row=0,Column=0}];return true;});
        var cancelled=await FoundationChecks.Call(engine,"GET","/v1/matches/"+broken.Match,p0.Token);wire.Validate("MatchSnapshot",cancelled.Body);
        check(cancelled.StatusCode==200&&Codec.String(cancelled.Body,"state")=="cancelled"&&!cancelled.Body.ContainsKey("chalk"),"match/unproven persisted history yields explicit cancellation, never guessed board");
    }
}
