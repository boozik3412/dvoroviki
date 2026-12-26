using System.Text.Json.Nodes;
using Dvoroviki.R1;

namespace Dvoroviki.R1.Checks;

public sealed partial class E01SourceChecks
{
    private async Task CompleteCoop(R1Engine engine,FixtureClock clock,List<R1Connection> connections)
    {
        for(int round=0;round<3;round++)
        {
            for(int step=0;step<6;step++)
            {
                var views=await Task.WhenAll(connections.Select(engine.ConnectionSnapshot));int observer=views[0]["varezhka"]!["observer_seat"]!.GetValue<int>(),executor=views[0]["varezhka"]!["executor_seat"]!.GetValue<int>();
                string direction=Codec.String(views[observer]["private_clue"]!.AsObject(),"direction");
                var signal=await MatchChecks.Send(engine,connections[observer],"varezhka.signal",Codec.Obj(new{direction}));var choose=await MatchChecks.Send(engine,connections[executor],"varezhka.choose",Codec.Obj(new{direction}));
                if(signal.StatusCode!=200||choose.StatusCode!=200)throw new InvalidOperationException("Coop source did not advance");
            }
            clock.Advance(TimeSpan.FromSeconds(10));
        }
    }
    private async Task QuotaSemantics()
    {
        await using var store=new MemoryStore();var clock=new FixtureClock(new DateTimeOffset(2026,10,21,0,0,0,TimeSpan.Zero));var engine=Engine(store,clock);await engine.Initialize();List<FixtureIdentity> people=[];
        try
        {
            for(int n=0;n<10;n++){var p=new FixtureIdentity();people.Add(p);await FoundationChecks.Login(engine,p);}
            var target=people[0];
            for(int n=1;n<=3;n++){var room=await Room(engine,[people[n],target],"automatics",[Shield(),Aggressive()]);clock.Advance(TimeSpan.FromSeconds(30));await engine.Tick();}
            check(await store.Read(w=>w.Receipts.Values.Where(r=>r.ProfileId==target.Profile).Sum(r=>r.Xp))==60,"E01/Automatics<=2 positive30 awards inside total5, third distinct opponent grants0");
            for(int n=4;n<=6;n++){var coop=await Room(engine,[target,people[n]],"varezhka");await CompleteCoop(engine,clock,coop.Connections);}
            check(await store.Read(w=>w.Receipts.Values.Where(r=>r.ProfileId==target.Profile).Sum(r=>r.Xp))==120,"E01/coop<=2 positive30 awards inside same total5, third new composition grants0");
            for(int n=7;n<=8;n++){var chalk=await Room(engine,[people[n],target],"chalk");await MatchChecks.Send(engine,chalk.Connections[0],"cancel",new JsonObject());}
            check(await store.Read(w=>w.Receipts.Values.Where(r=>r.ProfileId==target.Profile).Sum(r=>r.Xp))==150,"E01/shared positive5 cap gives total150, not separate5 per mode");
            check(await store.Read(w=>w.Profiles[target.Profile].Daily["approved-score:pvp:2026-10-21"])==4&&await store.Read(w=>w.Profiles[target.Profile].Daily["approved-xp:2026-10-21"])==5,"E01/ranked settled score budget distinct from positive XP budget");
            check(await store.Read(w=>w.Profiles[target.Profile].MeaningfulDays.Count)==0,"E01/all digital wins and co-op successes still create no meaningful day");
        }
        finally{foreach(var p in people)p.Dispose();}
    }
    private async Task AllStandings()
    {
        await using var store=new MemoryStore();var clock=new FixtureClock(new DateTimeOffset(2026,10,21,0,0,0,TimeSpan.Zero));var engine=Engine(store,clock);await engine.Initialize();List<FixtureIdentity> people=[];
        try
        {
            for(int n=0;n<20;n++){var p=new FixtureIdentity();people.Add(p);await FoundationChecks.Login(engine,p);}
            var owner=people[0];Dictionary<string,Guid> communities=[];
            async Task<ApiReply> Post(FixtureIdentity p,string path,object fields)=>await FoundationChecks.Call(engine,"POST",path,p.Token,await FoundationChecks.Mutation(engine,p,fields));
            foreach(string scope in new[]{"home","yard","school"})
            {
                var created=await Post(owner,"/v1/communities",new{scope,catalog_name_id=scope+".sun"});Guid id=Codec.Id(created.Body,"community_id");communities[scope]=id;
                if(scope=="school")
                {
                    var denied=await Post(owner,"/v1/invites",new{community_id=id,role="member"});check(denied.StatusCode==403,"E01/school organizer not self-verified by active rewards approval");
                    await store.Transact(w=>{w.Communities[id].OrganizerVerified=true;return true;}); // Explicit trusted operator FIXTURE, not real school verification evidence.
                }
                for(int n=1;n<people.Count;n++)
                {
                    var invite=await Post(owner,"/v1/invites",new{community_id=id,role="member"});var joined=await Post(people[n],"/v1/memberships",new{scope,invite_code=Codec.String(invite.Body,"invite_code")});if(joined.StatusCode!=200)throw new InvalidOperationException("Closed source membership failed");
                }
            }
            foreach(var p in people)
            {
                foreach((string scope,string locality) in new[]{("district","fixture-district-1"),("city","fixture-city-1"),("country","ru")})
                {var joined=await Post(p,"/v1/memberships",new{scope,locality_id=locality});communities[scope]=Codec.Id(joined.Body,"community_id");}
                var ticket=await Post(p,"/v1/tickets",new{kind="puzzle",content_id="PUZ-001",content_version="r1-v001"});
                await Post(p,"/v1/completions",new{event_id=Guid.NewGuid(),ticket_id=Codec.Id(ticket.Body,"ticket_id"),kind="puzzle",answer=new{commands=new[]{"D","D","D","R","R","R"}}});
            }
            for(int n=0;n<20;n+=2)
            {
                var chalk=await Room(engine,[people[n],people[n+1]],"chalk");await MatchChecks.Send(engine,chalk.Connections[1],"cancel",new JsonObject());
                var automatic=await Room(engine,[people[n],people[n+1]],"automatics",[Aggressive(),Shield()]);clock.Advance(TimeSpan.FromSeconds(30));await engine.Tick();
            }
            for(int n=0;n<20;n+=4){var coop=await Room(engine,people.Skip(n).Take(4).ToArray(),"varezhka");await CompleteCoop(engine,clock,coop.Connections);}
            check(await store.Read(w=>w.Scores.Select(s=>s.Category).Distinct().Count())==4,"E01/all four score categories populated ONLY by authenticated actual source commands, no seeded scores");
            var before=await FoundationChecks.Call(engine,"GET","/v1/leaderboards",owner.Token,query:new(){{"scope","country"},{"community_id",communities["country"].ToString()},{"category","adventure"}});
            check(before.Body["rows"]!.AsArray().Count==0,"E01/current-day valid scores not leaked before daily cutoff");
            clock.Advance(TimeSpan.FromDays(1));await FoundationChecks.Login(engine,owner,"profile_login",owner.Profile);
            Dictionary<string,string> aliases=[];
            foreach(var scope in communities)foreach(string category in ApprovedRules.Categories)
            {
                var board=await FoundationChecks.Call(engine,"GET","/v1/leaderboards",owner.Token,query:new(){{"scope",scope.Key},{"community_id",scope.Value.ToString()},{"category",category}});
                check(board.StatusCode==200&&Codec.String(board.Body,"state")=="published"&&board.Body["rows"]!.AsArray().Count==20,$"E01/{scope.Key}/{category} real20-source cohort publishes actual table");
                check(board.Body["rows"]!.AsArray().All(r=>r!["score_rounded"]!.GetValue<long>()%10==0&&r["avatar_id"]!.GetValue<string>()=="avatar_circle")&&!board.Body.ToJsonString().Contains(owner.Profile.ToString(),StringComparison.Ordinal),$"E01/{scope.Key}/{category} public rounding/common-avatar/no privateprofileID");
                aliases[scope.Key+"|"+category]=board.Body["rows"]![0]!["alias"]!.GetValue<string>();
            }
            check(aliases.Values.Distinct(StringComparer.Ordinal).Count()==24,"E01/pseudonyms independent across24 scope/category tables");
            var countryQuery=new Dictionary<string,string>{{"scope","country"},{"community_id",communities["country"].ToString()},{"category","adventure"}};
            var stable=await FoundationChecks.Call(engine,"GET","/v1/leaderboards",owner.Token,query:countryQuery);
            var late=await Post(owner,"/v1/tickets",new{kind="puzzle",content_id="PUZ-002",content_version="r1-v001"});var puzzle=new ContentCatalogue(Path.Combine(root,"server/R1/Inputs/Content-039d2771/content/r1-v001")).Find("PUZ-002","r1-v001","puzzle",null);
            await Post(owner,"/v1/completions",new{event_id=Guid.NewGuid(),ticket_id=Codec.Id(late.Body,"ticket_id"),kind="puzzle",answer=puzzle["author_solution"]!.AsObject()});
            var still=await FoundationChecks.Call(engine,"GET","/v1/leaderboards",owner.Token,query:countryQuery);check(JsonNode.DeepEquals(stable.Body["rows"],still.Body["rows"]),"E01/new source accepted after cutoff does not rewrite today's public snapshot");
            var quitter=people[^1];await FoundationChecks.Login(engine,quitter,"profile_login",quitter.Profile);
            var membershipList=await FoundationChecks.Call(engine,"GET","/v1/memberships",quitter.Token);string membership=Codec.String(membershipList.Body["memberships"]!.AsArray().Single(m=>m!["scope"]!.GetValue<string>()=="country")!.AsObject(),"membership_key");
            await FoundationChecks.Call(engine,"DELETE","/v1/memberships/"+membership,quitter.Token,new JsonObject());
            var afterLeave=await FoundationChecks.Call(engine,"GET","/v1/leaderboards",owner.Token,query:countryQuery);check(Codec.String(afterLeave.Body,"state")=="small_sample","E01/left membership no longer active eligible cohort, cached20 must hide19");
            await Post(quitter,"/v1/memberships",new{scope="country",locality_id="ru"});
            var deleted=people[^1];var manage=await FoundationChecks.Login(engine,deleted,"account_manage",deleted.Profile);await FoundationChecks.Call(engine,"DELETE","/v1/profile",Codec.String(manage.Body,"access_token"),new JsonObject());
            var hidden=await FoundationChecks.Call(engine,"GET","/v1/leaderboards",owner.Token,query:countryQuery);check(Codec.String(hidden.Body,"state")=="small_sample"&&hidden.Body["rows"]!.AsArray().Count==0,"E01/delete immediately invalidates cached20 visibility and hides19 rows");
        }
        finally{foreach(var p in people)p.Dispose();}
    }
    private async Task LegacyAndRecovery()
    {
        await using var store=new MemoryStore();var clock=new FixtureClock(new DateTimeOffset(2026,10,21,0,0,0,TimeSpan.Zero));
        var legacy=new R1Engine(store,clock,new R1Policy(),Wire(),new ContentCatalogue(Path.Combine(root,"server/R1/Inputs/Content-039d2771/content/r1-v001")),R1Balance.Load(Path.Combine(root,"data/balance.json")));await legacy.Initialize();using var a=new FixtureIdentity();using var b=new FixtureIdentity();await FoundationChecks.Login(legacy,a);await FoundationChecks.Login(legacy,b);
        var oldRoom=await MatchChecks.Room(legacy,[a,b],"chalk");var snapshot=await legacy.ConnectionSnapshot(oldRoom.Connections[0]);
        var command=Codec.Obj(new{type="command",contract_version="r1-wire-1.2.0",match_id=oldRoom.Match,command_id=Guid.NewGuid(),expected_revision=0,action="chalk.move",payload=new{row=0,column=0}});
        var error=Codec.Error("stale_revision",409,false,Codec.Long(snapshot,"revision"));snapshot["contract_version"]="r1-wire-1.2.0";
        var saved=Codec.Obj(new{type="error",command_id=Codec.Id(command,"command_id"),accepted=false,error=error.Body,snapshot});
        await store.Transact(w=>{w.Commands[a.Profile+"|"+Codec.Id(command,"command_id")]=new CommandData{PayloadHash=Codec.CanonicalHash(Codec.Obj(new{route="ws:"+oldRoom.Match,body=command})),StatusCode=409,Body=saved};return true;});
        var active=Engine(store,clock);await active.Initialize();var repeated=await active.MatchCommand(oldRoom.Connections[0],command);
        check(repeated.StatusCode==409&&JsonNode.DeepEquals(repeated.Body,saved),"E01/migration preserves exact old1.2 rejected-command ACK, no current-version rewrite");
        var changed=(JsonObject)command.DeepClone();changed["command_id"]=Guid.NewGuid().ToString();bool newRejected=false;try{await active.MatchCommand(oldRoom.Connections[0],changed);}catch(ApiFault e){newRejected=e.Code=="unsupported_wire_version";}check(newRejected,"E01/legacy envelope replay seam cannot execute a NEW old-version command");
        var terminal=await MatchChecks.Send(active,oldRoom.Connections[0],"cancel",new JsonObject());check(terminal.StatusCode==200&&await store.Read(w=>w.Receipts.Values.All(r=>r.Xp==0)),"E01/started legacy policy-null match never repriced into newly approved30XP");
        byte[] backup=await store.Backup();var proof=await FoundationChecks.Login(active,a,"account_manage",a.Profile);await FoundationChecks.Call(active,"DELETE","/v1/profile",Codec.String(proof.Body,"access_token"),new JsonObject());byte[] fences=await GuardedRestore.ExportFences(store);
        await using var restored=new MemoryStore();await GuardedRestore.Restore(restored,backup,fences);check(!await restored.Read(w=>w.Profiles.ContainsKey(a.Profile))&&await restored.Read(w=>w.Profiles.ContainsKey(b.Profile)),"E01/fresh backup restore applies latest same-origin deletion fences and keeps sibling");
    }
}
