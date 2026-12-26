using System.Text.Json.Nodes;
using Dvoroviki.R1;

namespace Dvoroviki.R1.Checks;

public sealed partial class E01SourceChecks
{
    private async Task SeasonBoundaries()
    {
        await using var store=new MemoryStore();var clock=new FixtureClock(new DateTimeOffset(2026,10,21,0,0,0,TimeSpan.Zero));var e=Engine(store,clock);await e.Initialize();List<FixtureIdentity> people=[];
        try
        {
            for(int n=0;n<3;n++){var p=new FixtureIdentity();people.Add(p);await FoundationChecks.Login(e,p);}
            async Task<ApiReply> Post(FixtureIdentity p,string path,object fields)=>await FoundationChecks.Call(e,"POST",path,p.Token,await FoundationChecks.Mutation(e,p,fields));
            var owner=people[0];var home=await Post(owner,"/v1/communities",new{scope="home",catalog_name_id="home.sun"});Guid homeId=Codec.Id(home.Body,"community_id");
            foreach(var p in people.Skip(1)){var invite=await Post(owner,"/v1/invites",new{community_id=homeId,role="member"});await Post(p,"/v1/memberships",new{scope="home",invite_code=Codec.String(invite.Body,"invite_code")});}
            clock.Advance(TimeSpan.FromDays(27)+TimeSpan.FromHours(23));foreach(var p in people)await FoundationChecks.Login(e,p,"profile_login",p.Profile);
            List<Guid> tickets=[];foreach(var p in people){var t=await Post(p,"/v1/tickets",new{kind="puzzle",content_id="PUZ-001",content_version="r1-v001"});tickets.Add(Codec.Id(t.Body,"ticket_id"));}
            async Task<ApiReply> Complete(int n)=>await Post(people[n],"/v1/completions",new{event_id=Guid.NewGuid(),ticket_id=tickets[n],kind="puzzle",answer=new{commands=new[]{"D","D","D","R","R","R"}}});
            await Complete(0);clock.Advance(TimeSpan.FromHours(2));foreach(var p in people)await FoundationChecks.Login(e,p,"profile_login",p.Profile);
            var q=new Dictionary<string,string>{{"scope","home"},{"community_id",homeId.ToString()},{"category","adventure"},{"season_id","r1-0000"}};
            var closed=await FoundationChecks.Call(e,"GET","/v1/leaderboards",owner.Token,query:q);check(Codec.Long(closed.Body,"publication_revision")==1&&Codec.String(closed.Body,"state")=="small_sample","E01/closed season starts with fixed revision1 at end cutoff");
            await Complete(1);await Complete(2);var immutable=await FoundationChecks.Call(e,"GET","/v1/leaderboards",owner.Token,query:q);check(JsonNode.DeepEquals(closed.Body["rows"],immutable.Body["rows"]),"E01/late accepted source does not mutate old season initial publication");
            check(await store.Read(w=>w.Scores.All(s=>s.Season=="r1-0000"&&s.Day=="2026-11-17")),"E01/late offline puzzle retains original day/season/membership, never current season");
            clock.Advance(TimeSpan.FromHours(72));foreach(var p in people)await FoundationChecks.Login(e,p,"profile_login",p.Profile);
            var corrected=await FoundationChecks.Call(e,"GET","/v1/leaderboards",owner.Token,query:q);check(Codec.Long(corrected.Body,"publication_revision")==2&&corrected.Body["rows"]!.AsArray().Count==3,"E01/one corrected closed-season version after72h includes3 real eligible sources");
            q.Remove("season_id");var fresh=await FoundationChecks.Call(e,"GET","/v1/leaderboards",owner.Token,query:q);check(Codec.String(fresh.Body,"season_id")=="r1-0001"&&Codec.Long(fresh.Body,"self_score_exact")==0,"E01/new28day season only resets score, no old-source copy");
            var profile=await FoundationChecks.Call(e,"GET","/v1/profile",owner.Token);check(profile.Body["heroes"]![0]!["xp"]!.GetValue<long>()>0&&await store.Read(w=>w.Profiles[owner.Profile].MeaningfulDays.Count)==1,"E01/season rotation preserves XP and meaningful days");
            var roster=await FoundationChecks.Call(e,"GET","/v1/communities/"+homeId,owner.Token);string alias=Codec.String(roster.Body["members"]!.AsArray().First(m=>m!["role"]!.GetValue<string>()=="member")!.AsObject(),"alias");
            await Post(owner,"/v1/blocks",new{context_id="community:"+homeId,target_alias=alias});q["season_id"]="r1-0000";var blocked=await FoundationChecks.Call(e,"GET","/v1/leaderboards",owner.Token,query:q);
            check(Codec.String(blocked.Body,"state")=="small_sample"&&blocked.Body["rows"]!.AsArray().Count==0,"E01/block reapplies closed3-person minimum to cached published table");
            var start=await Post(owner,"/v1/memberships",new{scope="district",locality_id="fixture-district-1"});Guid before=Codec.Id(start.Body,"community_id");
            var pinned=await Post(owner,"/v1/tickets",new{kind="puzzle",content_id="PUZ-002",content_version="r1-v001"});var changed=await Post(owner,"/v1/memberships",new{scope="district",locality_id="fixture-district-3"});Guid after=Codec.Id(changed.Body,"community_id");
            var puzzle=new ContentCatalogue(Path.Combine(root,"server/R1/Inputs/Content-039d2771/content/r1-v001")).Find("PUZ-002","r1-v001","puzzle",null);
            await Post(owner,"/v1/completions",new{event_id=Guid.NewGuid(),ticket_id=Codec.Id(pinned.Body,"ticket_id"),kind="puzzle",answer=puzzle["author_solution"]!.AsObject()});
            check(await store.Read(w=>w.Scores.Any(s=>s.CommunityId==before&&s.ProfileId==owner.Profile)&&!w.Scores.Any(s=>s.CommunityId==after)),"E01/membership change between start and finish never transfers or backfills old source");
        }
        finally{foreach(var p in people)p.Dispose();}
    }
    private async Task InterruptedAuto()
    {
        await using var store=new MemoryStore();var clock=new FixtureClock(new DateTimeOffset(2026,10,21,0,0,0,TimeSpan.Zero));var e=Engine(store,clock);await e.Initialize();using var a=new FixtureIdentity();using var b=new FixtureIdentity();await FoundationChecks.Login(e,a);await FoundationChecks.Login(e,b);
        var room=await Room(e,[a,b],"automatics",[Aggressive(),Shield()]);clock.Advance(TimeSpan.FromSeconds(1));await e.Tick();await e.RecoverConnections();
        var result=await FoundationChecks.Call(e,"GET","/v1/matches/"+room.Id+"/result",a.Token);
        check(Codec.String(result.Body,"state")=="interrupted"&&await store.Read(w=>w.Receipts.Values.All(r=>r.Xp==0)&&w.GameCounters.Count==0),"E01/server failure before settled interrupts Automatics without XP/score/quota; no restart simulation");
        var joined=await FoundationChecks.Call(e,"POST","/v1/matches",a.Token,await FoundationChecks.Mutation(e,a,new{mode="automatics",participants=2,rules_version=ApprovedRules.Automatics}));Guid waiting=Codec.Id(joined.Body,"match_id");var peer=await MatchChecks.Connect(e,a,waiting);await MatchChecks.Send(e,peer,"cancel",new JsonObject());
        var cancelledReplay=await FoundationChecks.Call(e,"GET","/v1/matches/"+waiting+"/replay",a.Token);Wire().Validate("MatchReplay",cancelledReplay.Body);
        check(cancelledReplay.StatusCode==200&&cancelledReplay.Body["programs"]!.AsArray().Count==0,"E01/cancelled before submission replay has no invented/null program and conforms");
    }
}
