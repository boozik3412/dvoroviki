using System.Text.Json.Nodes;
using Dvoroviki.R1;
using Dvoroviki.Progression;

namespace Dvoroviki.R1.Checks;

public sealed class EdgeChecks(string root,Action<bool,string> check)
{
    private readonly WireContract wire=new(Path.Combine(root,"server/R1/Contracts"));
    private readonly ContentCatalogue content=new(Path.Combine(root,"server/R1/Inputs/Content-039d2771/content/r1-v001"));
    private readonly BalanceRules balance=R1Balance.Load(Path.Combine(root,"data/balance.json"));
    private R1Engine Engine(IR1Store store,TimeProvider clock)=>new(store,clock,new R1Policy(),wire,content,balance);
    public async Task Run()
    {
        await Auth();await Needs();await Activity();await Quotas();
        foreach(int size in new[]{1,2,3})foreach(int active in Enumerable.Range(0,size))foreach(long xp in new long[]{0,1,19,40,101,9999})
        {
            var split=SquadXp.Distribute(xp,size,active,balance);check(split.Shares.Sum()==xp&&split.Shares.All(x=>x>=0),$"progress/exact conserved XP split size{size} active{active} xp{xp}");
        }
    }
    private async Task Auth()
    {
        await using var store=new MemoryStore();var clock=new FixtureClock(new DateTimeOffset(2026,10,20,0,0,0,TimeSpan.Zero));var engine=Engine(store,clock);await engine.Initialize();
        using var a=new FixtureIdentity();using var replacement=new FixtureIdentity();await FoundationChecks.Login(engine,a);string original=a.Token;Guid id=a.Profile;
        var challenge=await FoundationChecks.Call(engine,"POST","/v1/auth/challenges",body:Codec.Obj(new{public_key_spki_base64=a.PublicKey,client_nonce=AuthCrypto.NewSecret(),purpose="profile_login"}));
        var proof=Codec.Obj(new{challenge_id=Codec.String(challenge.Body,"challenge_id"),signature_base64=a.Sign(Codec.String(challenge.Body,"signing_text"))});
        check((await FoundationChecks.Call(engine,"POST","/v1/auth/sessions",body:proof)).StatusCode==200&&(await FoundationChecks.Call(engine,"POST","/v1/auth/sessions",body:proof)).StatusCode==401,"auth/challenge possession proof is single use");
        var manage=await FoundationChecks.Login(engine,a,"account_manage",id);string management=Codec.String(manage.Body,"access_token");
        var kit=await FoundationChecks.Call(engine,"POST","/v1/auth/recovery-kit",management,new JsonObject());var recovery=Codec.Obj(new{recovery_code=Codec.String(kit.Body,"recovery_code"),new_public_key_spki_base64=replacement.PublicKey});
        check((await FoundationChecks.Call(engine,"POST","/v1/auth/recovery",body:recovery)).StatusCode==200,"auth/one-time recovery rotates proved account credential");
        check((await FoundationChecks.Call(engine,"GET","/v1/profile",original)).StatusCode==401,"auth/recovery revokes every old bearer");
        check((await FoundationChecks.Login(engine,a)).StatusCode==401,"auth/retired credential cannot create a replacement farm account");
        check((await FoundationChecks.Login(engine,replacement,"profile_login",id)).StatusCode==200,"auth/new credential resumes original profile identity");
        check((await FoundationChecks.Call(engine,"POST","/v1/auth/recovery",body:recovery)).StatusCode==401,"auth/recovery code cannot be reused");
        clock.Advance(TimeSpan.FromMinutes(16));check((await FoundationChecks.Call(engine,"GET","/v1/profile",replacement.Token)).StatusCode==401,"auth/session TTL enforced before cached command access");
        var recent=await FoundationChecks.Login(engine,replacement,"account_manage",id);string recentToken=Codec.String(recent.Body,"access_token");
        byte[] snapshot=await store.Backup();check((await FoundationChecks.Call(engine,"DELETE","/v1/account",recentToken,new JsonObject())).StatusCode==200,"auth/account deletion requires recent management proof");
        await store.RestoreAdditive(snapshot);check(await store.Read(w=>w.Accounts.Count==0&&w.Profiles.Count==0),"privacy/older backup cannot resurrect deleted account or its profiles");
        check((await FoundationChecks.Login(engine,replacement)).StatusCode==401,"privacy/deleted account credential remains fenced after restore");
        using var emptyAccount=new FixtureIdentity();await FoundationChecks.Login(engine,emptyAccount);Guid deletedProfile=emptyAccount.Profile;
        var emptyProof=await FoundationChecks.Login(engine,emptyAccount,"account_manage",deletedProfile);
        await FoundationChecks.Call(engine,"DELETE","/v1/profile",Codec.String(emptyProof.Body,"access_token"),new JsonObject());
        var emptyManage=await FoundationChecks.Login(engine,emptyAccount,"account_manage");
        check(emptyManage.StatusCode==200&&!emptyManage.Body.ContainsKey("profile_key")&&await store.Read(w=>!w.Profiles.ContainsKey(deletedProfile)),"auth/zero-profile account can prove management without silently resurrecting arrival");
        check((await FoundationChecks.Call(engine,"DELETE","/v1/account",Codec.String(emptyManage.Body,"access_token"),new JsonObject())).StatusCode==200,"auth/last-profile deletion never traps owner away from account deletion");
        bool duplicate=false;try{StrictJson.Parse(System.Text.Encoding.UTF8.GetBytes("{\"a\":1,\"a\":2}"));}catch(ApiFault){duplicate=true;}check(duplicate,"schema/duplicate properties rejected recursively");
    }
    private async Task Needs()
    {
        await using var store=new MemoryStore();var clock=new FixtureClock(new DateTimeOffset(2026,10,20,0,0,0,TimeSpan.Zero));var engine=Engine(store,clock);await engine.Initialize();using var person=new FixtureIdentity();await FoundationChecks.Login(engine,person);
        for(int i=0;i<10;i++){clock.Advance(TimeSpan.FromMinutes(1));await FoundationChecks.Call(engine,"GET","/v1/profile/care-state",person.Token);}
        check(await store.Read(w=>w.Profiles[person.Profile].Hunger)==69,"care/repeated short observations cannot erase accumulated10minute decay");
        await store.Transact(w=>{var p=w.Profiles[person.Profile];p.Hunger=10;p.Mood=5;return true;});clock.Advance(TimeSpan.FromHours(2));await FoundationChecks.Login(engine,person,"profile_login",person.Profile);
        var returned=await FoundationChecks.Call(engine,"GET","/v1/profile/care-state",person.Token);wire.Validate("CareState",returned.Body);
        check(Codec.Long(returned.Body,"hunger")==60&&Codec.Long(returned.Body,"energy")==80&&Codec.Long(returned.Body,"mood")==70,"care/offline return restores floors, never clamps healthy needs downward");
        clock.Advance(TimeSpan.FromHours(2));await store.Transact(w=>{var p=w.Profiles[person.Profile];p.Hunger=90;p.Mood=90;return true;});await FoundationChecks.Login(engine,person,"profile_login",person.Profile);
        var healthy=await FoundationChecks.Call(engine,"GET","/v1/profile/care-state",person.Token);check(Codec.Long(healthy.Body,"hunger")==90&&Codec.Long(healthy.Body,"mood")==90,"care/offline floors preserve values already above floor");
        string original=await store.Read(w=>w.Profiles[person.Profile].Heroes[0].Archetype),other=original=="impulse"?"glyph":"impulse";
        var chosen=await FoundationChecks.Call(engine,"POST","/v1/profile/redraw",person.Token,await FoundationChecks.Mutation(engine,person,new{archetype=other}));
        check(chosen.StatusCode==200&&await store.Read(w=>w.Profiles[person.Profile].BondState)=="bonded","profile/free alternate choice binds original hero identity without new arrival");
        var again=await FoundationChecks.Call(engine,"POST","/v1/profile/redraw",person.Token,await FoundationChecks.Mutation(engine,person,new{archetype=original}));
        check(again.StatusCode==409&&await store.Read(w=>w.Profiles[person.Profile].Heroes.Count)==1,"profile/free alternate choice remains one-shot and preserves one hero");
    }
    private static JsonObject Segment(long start,long durationMs=600000,long count=1000,long nativeStart=1_000_000_000L)
        =>Codec.Obj(new{segment_id=Guid.NewGuid(),source="android.step_counter",boot_id="android-boot-count:1",phase="measured",gap_reason="None",start_utc_ms=start,end_utc_ms=start+durationMs,measured_steps=count,unattributed_steps=0,
            checkpoints=new[]{new{counter=500L,event_elapsed_nanos=nativeStart,observed_elapsed_nanos=nativeStart,observed_utc_ms=start},new{counter=500+count,event_elapsed_nanos=nativeStart+durationMs*1_000_000,observed_elapsed_nanos=nativeStart+durationMs*1_000_000,observed_utc_ms=start+durationMs}}});
    private async Task Activity()
    {
        foreach(string scenario in new[]{"counter_regression","rate_review","utc_drift","reboot","utc_boundary","future","unattributed","invalid_boot","native_replay"})
        {
            await using var store=new MemoryStore();var clock=new FixtureClock(new DateTimeOffset(2026,10,20,23,55,0,TimeSpan.Zero));var engine=Engine(store,clock);await engine.Initialize();using var person=new FixtureIdentity();await FoundationChecks.Login(engine,person);
            async Task<ApiReply> Start()=>await FoundationChecks.Call(engine,"POST","/v1/activity/start",person.Token,await FoundationChecks.Mutation(engine,person,new{device_key=person.Fingerprint,region_id="fixture-walk",capability="android.step_counter.ready"}));
            var lease=await Start();long start=clock.GetUtcNow().ToUnixTimeMilliseconds();var segment=Segment(start,durationMs:60000);clock.Advance(TimeSpan.FromMinutes(1));
            if(scenario=="counter_regression")segment["checkpoints"]![1]!["counter"]=499;
            if(scenario=="utc_drift"){segment["end_utc_ms"]=start+240000;segment["checkpoints"]![1]!["observed_utc_ms"]=start+240000;clock.Advance(TimeSpan.FromMinutes(3));}
            if(scenario=="utc_boundary"){segment=Segment(start,600000);clock.Advance(TimeSpan.FromMinutes(9));}
            if(scenario=="future")segment=Segment(start+600000,600000);
            if(scenario=="unattributed")segment["unattributed_steps"]=100;
            if(scenario=="invalid_boot")segment["boot_id"]="android-boot-count:-1";
            if(scenario=="native_replay")segment=Segment(start,60000,100);
            List<JsonObject> segments=[segment];
            if(scenario=="reboot")
            {segment=Segment(start,30000,100);var second=Segment(start+30000,30000,100,35_000_000_000L);second["boot_id"]="android-boot-count:2";segments=[segment,second];}
            var body=await FoundationChecks.Mutation(engine,person,new{event_id=Guid.NewGuid(),lease_id=Codec.Id(lease.Body,"lease_id"),segments});
            var result=await FoundationChecks.Call(engine,"POST","/v1/activity/finish",person.Token,body);
            if(scenario is "counter_regression" or "invalid_boot")check(result.StatusCode==400,"activity/"+scenario+" is invalid source, no grant");
            else if(scenario=="native_replay")
            {
                check(result.StatusCode==200&&Codec.Long(result.Body,"xp_delta")==10,"activity/first valid native interval accepted");var next=await Start();
                var shifted=(JsonObject)segment.DeepClone();shifted["segment_id"]=Guid.NewGuid().ToString();shifted["start_utc_ms"]=start+60000;shifted["end_utc_ms"]=start+120000;
                shifted["checkpoints"]![0]!["observed_utc_ms"]=start+60000;shifted["checkpoints"]![1]!["observed_utc_ms"]=start+120000;clock.Advance(TimeSpan.FromMinutes(1));
                var replay=await FoundationChecks.Call(engine,"POST","/v1/activity/finish",person.Token,await FoundationChecks.Mutation(engine,person,new{event_id=Guid.NewGuid(),lease_id=Codec.Id(next.Body,"lease_id"),segments=new[]{shifted}}));
                check(Codec.String(replay.Body,"code")=="overlap","activity/shifted UTC/new lease/new event cannot replay same device+boot native interval");
            }
            else check(result.StatusCode==200&&Codec.String(result.Body,"status")=="pending_review"&&Codec.Long(result.Body,"xp_delta")==0&&Codec.Long(result.Body,"sparks_delta")==0,"activity/"+scenario+" remains pending_review with zero reward");
        }
    }
    private async Task Quotas()
    {
        await using var store=new MemoryStore();var clock=new FixtureClock(new DateTimeOffset(2026,10,20,0,0,0,TimeSpan.Zero));var engine=Engine(store,clock);await engine.Initialize();using var person=new FixtureIdentity();await FoundationChecks.Login(engine,person);
        List<(JsonObject Ticket,JsonObject Answer)> issued=[];
        for(int n=1;n<=4;n++)
        {
            string id="PUZ-"+n.ToString("000");var ticket=await FoundationChecks.Call(engine,"POST","/v1/tickets",person.Token,await FoundationChecks.Mutation(engine,person,new{kind="puzzle",content_id=id,content_version="r1-v001"}));
            var puzzle=content.Find(id,"r1-v001","puzzle",null);issued.Add((ticket.Body,puzzle["author_solution"]!.AsObject()));
        }
        long initial=Codec.Long((await FoundationChecks.Call(engine,"GET","/v1/profile",person.Token)).Body,"revision");
        var requests=issued.Select(x=>Codec.Obj(new{command_id=Guid.NewGuid(),expected_revision=initial,event_id=Guid.NewGuid(),ticket_id=Codec.Id(x.Ticket,"ticket_id"),kind="puzzle",answer=x.Answer})).ToArray();
        var parallel=await Task.WhenAll(requests.Select(b=>FoundationChecks.Call(engine,"POST","/v1/completions",person.Token,b)));
        check(parallel.Count(r=>r.StatusCode==200)==1&&parallel.Count(r=>r.StatusCode==409)==3,"quota/concurrent different completions require current revision, no lost update");
        for(int n=0;n<requests.Length;n++)if(parallel[n].StatusCode!=200)
        {
            var retry=(JsonObject)requests[n].DeepClone();retry["command_id"]=Guid.NewGuid().ToString();retry["expected_revision"]=Codec.Long((await FoundationChecks.Call(engine,"GET","/v1/profile",person.Token)).Body,"revision");await FoundationChecks.Call(engine,"POST","/v1/completions",person.Token,retry);
        }
        check(await store.Read(w=>w.Receipts.Values.Sum(r=>r.Xp))==120&&await store.Read(w=>w.Profiles[person.Profile].SolvedPuzzles.Count)==3,"quota/four unique solutions cannot exceed three new paid puzzles/day");
        var counts=await store.Read(w=>w.Receipts.Count);clock.Advance(TimeSpan.FromDays(1));await FoundationChecks.Login(engine,person,"profile_login",person.Profile);
        var old=issued[0];var replay=await FoundationChecks.Mutation(engine,person,new{event_id=Guid.NewGuid(),ticket_id=Codec.Id(old.Ticket,"ticket_id"),kind="puzzle",answer=old.Answer});await FoundationChecks.Call(engine,"POST","/v1/completions",person.Token,replay);
        check(await store.Read(w=>w.Receipts.Count)==counts,"quota/UTC next day cannot re-award consumed ticket");
        var all=await FoundationChecks.Call(engine,"GET","/v1/outbox",person.Token);var ack=await FoundationChecks.Mutation(engine,person,new{receipt_ids=all.Body["pending_receipts"]!.AsArray().Select(r=>r!["receipt_id"]!.GetValue<string>()).ToArray()});
        var done=await FoundationChecks.Call(engine,"POST","/v1/outbox/ack",person.Token,ack);check(done.StatusCode==200&&(await FoundationChecks.Call(engine,"GET","/v1/outbox",person.Token)).Body["pending_receipts"]!.AsArray().Count==0,"outbox/authorized acknowledgment stops delivery without regranting rewards");
    }
}
