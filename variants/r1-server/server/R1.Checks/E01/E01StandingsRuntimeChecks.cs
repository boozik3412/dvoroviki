using System.Text.Json.Nodes;
using Dvoroviki.R1;

namespace Dvoroviki.R1.Checks;

public sealed partial class E01RuntimeChecks
{
    public async Task RunStandings()
    {
        E01RuntimeLedger.Claim(root,"session");E01RuntimeLedger.Claim(root,"api");List<FixtureIdentity> people=[];List<Peer> cleanup=[];var clock=new OffsetClock();
        try
        {
            await using var store=await PostgresStore.Open(Options(Db+"_standings03"));var engine=new R1Engine(store,clock,R1Policy.Approved(),wire,content,balance);await engine.Initialize();
            await using var app=R1Host.Build(engine,Path.Combine(root,"server/R1"),18197);await app.StartAsync();
            try
            {
                for(int n=0;n<20;n++){var p=new FixtureIdentity();people.Add(p);await Login(p);}
                var owner=people[0];Dictionary<string,Guid> communities=[];
                async Task<ApiReply> Post(FixtureIdentity p,string path,object fields)
                {var result=await Call("POST",path,p.Token,await Mutation(p,fields));if(result.StatusCode!=200)throw new InvalidOperationException("E01 standings source failed "+path+" "+result.Body["code"]);return result;}
                foreach(string scope in new[]{"home","yard","school"})
                {
                    var group=await Post(owner,"/v1/communities",new{scope,catalog_name_id=scope+".sun"});Guid id=Codec.Id(group.Body,"community_id");communities[scope]=id;
                    if(scope=="school"){await store.Transact(w=>{w.Communities[id].OrganizerVerified=true;return true;});Console.WriteLine("E01_STANDINGS trusted SCHOOL OPERATOR FIXTURE mark only; not real verification");}
                    foreach(var p in people.Skip(1)){var invite=await Post(owner,"/v1/invites",new{community_id=id,role="member"});await Post(p,"/v1/memberships",new{scope,invite_code=Codec.String(invite.Body,"invite_code")});}
                }
                foreach(var p in people)
                {
                    foreach((string scope,string locality) in new[]{("district","fixture-district-1"),("city","fixture-city-1"),("country","ru")})
                    {var joined=await Post(p,"/v1/memberships",new{scope,locality_id=locality});communities[scope]=Codec.Id(joined.Body,"community_id");}
                    var ticket=await Post(p,"/v1/tickets",new{kind="puzzle",content_id="PUZ-001",content_version="r1-v001"});await Post(p,"/v1/completions",new{event_id=Guid.NewGuid(),ticket_id=Codec.Id(ticket.Body,"ticket_id"),kind="puzzle",answer=new{commands=new[]{"D","D","D","R","R","R"}}});
                }
                for(int n=0;n<20;n+=2)
                {
                    var chalk=await Room(people.Skip(n).Take(2).ToArray(),"chalk",cleanup);await Send(chalk.Peers[1],"cancel",new JsonObject());foreach(var p in chalk.Peers)await p.DisposeAsync();
                    var automatic=await Room(people.Skip(n).Take(2).ToArray(),"automatics",cleanup,false);
                    for(int seat=0;seat<2;seat++){var blueprint=Codec.Obj(Program(seat==1));await Send(automatic.Peers[seat],"automatics.submit",Codec.Obj(new{rules_version=ApprovedRules.Automatics,blueprint,blueprint_sha256=Codec.CanonicalHash(blueprint)}));await Send(automatic.Peers[seat],"ready",new JsonObject());}
                    clock.Advance(TimeSpan.FromSeconds(30));await engine.Tick();
                    var result=await Call("GET","/v1/matches/"+automatic.Id+"/result",people[n].Token);check(Codec.String(result.Body,"state")=="settled","E01standings/actualWS approved program source pair"+n+" controlled offset, not30s latency proof");foreach(var p in automatic.Peers)await p.DisposeAsync();
                }
                for(int n=0;n<20;n+=4)
                {
                    var coop=await Room(people.Skip(n).Take(4).ToArray(),"varezhka",cleanup);
                    for(int round=0;round<3;round++)
                    {
                        for(int step=0;step<6;step++)
                        {
                            var views=await Task.WhenAll(coop.Peers.Select(p=>Call("GET","/v1/matches/"+coop.Id,p.Identity.Token)));int observer=views[0].Body["varezhka"]!["observer_seat"]!.GetValue<int>(),executor=views[0].Body["varezhka"]!["executor_seat"]!.GetValue<int>();
                            if(views.Count(v=>v.Body.ContainsKey("private_clue"))!=1)throw new InvalidOperationException("Recipient-private clue leak");string direction=Codec.String(views[observer].Body["private_clue"]!.AsObject(),"direction");
                            var signal=await Send(coop.Peers[observer],"varezhka.signal",Codec.Obj(new{direction}));var choose=await Send(coop.Peers[executor],"varezhka.choose",Codec.Obj(new{direction}));
                            if(!signal["accepted"]!.GetValue<bool>()||!choose["accepted"]!.GetValue<bool>())throw new InvalidOperationException("Fourplayer contribution command failed");
                        }
                        clock.Advance(TimeSpan.FromSeconds(10));
                    }
                    check(await store.Read(w=>w.Receipts.Values.Where(r=>r.SourceKey=="match:"+coop.Id).Sum(r=>r.Xp))==120,"E01standings/actual4socket co-op30XP for4 eligible contributors group"+n);
                    foreach(var p in coop.Peers)await p.DisposeAsync();
                }
                check(await store.Read(w=>w.Scores.Count)==480,"E01standings/480 persisted source rows=20players*4categories*6scopes, no fabricated score insert");
                clock.Advance(TimeSpan.FromDays(1));foreach(var p in people)await Login(p,"profile_login",p.Profile);
                foreach(var scope in communities)foreach(string category in ApprovedRules.Categories)
                {
                    var board=await Call("GET","/v1/leaderboards?scope="+scope.Key+"&community_id="+scope.Value+"&category="+category,owner.Token);wire.Validate("Leaderboard",board.Body);
                    check(board.StatusCode==200&&Codec.String(board.Body,"state")=="published"&&board.Body["rows"]!.AsArray().Count==20&&board.Body["rows"]!.AsArray().All(r=>r!["score_rounded"]!.GetValue<long>()%10==0)&&!board.Body.ToJsonString().Contains(owner.Profile.ToString(),StringComparison.Ordinal),"E01standings/actualHTTP+PG "+scope.Key+"/"+category+" 20real source cohort, rounding and UUID privacy");
                }
                var deleted=people[^1];await Login(deleted,"account_manage",deleted.Profile);var deletion=await Call("DELETE","/v1/profile",deleted.Token,new JsonObject());var hidden=await Call("GET","/v1/leaderboards?scope=country&community_id="+communities["country"]+"&category=adventure",owner.Token);
                check(deletion.StatusCode==200&&Codec.String(hidden.Body,"state")=="small_sample"&&hidden.Body["rows"]!.AsArray().Count==0,"E01standings/actualPG cached20 deletion immediately hides19");
                await using var connection=new Npgsql.NpgsqlConnection("Host=127.0.0.1;Port=18198;Database="+Db+"_standings03;Username=dv_r1_fixture;Pooling=false");await connection.OpenAsync();await using var query=new Npgsql.NpgsqlCommand("SELECT count(*) FROM r1_scores_v2",connection);
                check((long)(await query.ExecuteScalarAsync()??-1L)==456&&await store.Read(w=>w.Scores.Count)==456,"E01standings/nonzero normalized456 mirrors source ledger after delete24");
            }
            finally{foreach(var p in cleanup)await p.DisposeAsync();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(45));await app.StopAsync(stop.Token);Console.WriteLine("E01_STANDINGS_API_STOP complete");}
        }
        finally{foreach(var p in cleanup)await p.DisposeAsync();await Pg("stop");foreach(var p in people)p.Dispose();http.Dispose();check(!Listening(18197)&&!Listening(18198),"E01standings/own API+PG closed, evidence data retained");}
    }
}
