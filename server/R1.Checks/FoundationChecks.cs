using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Dvoroviki.R1;
using Dvoroviki.Headquarters;
using Dvoroviki.Headquarters.Client;

namespace Dvoroviki.R1.Checks;

public sealed class FixtureClock(DateTimeOffset instant):TimeProvider
{
    private DateTimeOffset now=instant;
    public override DateTimeOffset GetUtcNow()=>now;
    public void Advance(TimeSpan duration)=>now+=duration;
}
public sealed class FixtureIdentity:IDisposable
{
    public ECDsa Key {get;}=ECDsa.Create(ECCurve.NamedCurves.nistP256);
    public string PublicKey=>Convert.ToBase64String(Key.ExportSubjectPublicKeyInfo());
    public string Fingerprint=>AuthCrypto.Fingerprint(PublicKey);
    public string Token {get;set;}="";
    public Guid Profile {get;set;}
    public string Sign(string text)=>Convert.ToBase64String(Key.SignData(Encoding.UTF8.GetBytes(text),HashAlgorithmName.SHA256,DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
    public void Dispose()=>Key.Dispose();
}
public sealed class FoundationChecks(string root,Action<bool,string> check)
{
    private readonly string contentDirectory=Path.Combine(root,"server/R1/Inputs/Content-039d2771/content/r1-v001");
    public static async Task<ApiReply> Call(R1Engine engine,string method,string path,string? token=null,JsonObject? body=null,Dictionary<string,string>? query=null)
    {try{return await engine.Request(method,path,token,body,query);}catch(ApiFault e){return Codec.Error(e.Code,e.Status,e.Retryable);}}
    public static async Task<ApiReply> Login(R1Engine engine,FixtureIdentity identity,string purpose="profile_login",Guid? profile=null)
    {
        var body=Codec.Obj(new{public_key_spki_base64=identity.PublicKey,client_nonce=AuthCrypto.NewSecret(),purpose,profile_key=profile});
        var challenge=await Call(engine,"POST","/v1/auth/challenges",body:body);
        if(challenge.StatusCode!=200)return challenge;
        var result=await Call(engine,"POST","/v1/auth/sessions",body:Codec.Obj(new{challenge_id=Codec.String(challenge.Body,"challenge_id"),signature_base64=identity.Sign(Codec.String(challenge.Body,"signing_text"))}));
        if(result.StatusCode==200&&purpose=="profile_login"){identity.Token=Codec.String(result.Body,"access_token");identity.Profile=Codec.Id(result.Body,"profile_key");}
        return result;
    }
    public static async Task<JsonObject> Mutation(R1Engine e,FixtureIdentity i,object fields)
    {
        var state=await Call(e,"GET","/v1/profile",i.Token);var b=Codec.Obj(fields);b["command_id"]=Guid.NewGuid().ToString("D");b["expected_revision"]=Codec.Long(state.Body,"revision");return b;
    }
    public async Task Run()
    {
        var catalogue=new ContentCatalogue(contentDirectory);var wire=new WireContract(Path.Combine(root,"server/R1/Contracts"));var balance=R1Balance.Load(Path.Combine(root,"data/balance.json"));
        await using var store=new MemoryStore();var clock=new FixtureClock(new DateTimeOffset(2026,10,20,0,0,0,TimeSpan.Zero));
        var engine=new R1Engine(store,clock,new R1Policy(),wire,catalogue,balance);await engine.Initialize();
        using var a=new FixtureIdentity();using var b=new FixtureIdentity();
        var login=await Login(engine,a);check(login.StatusCode==200&&login.Body["fixture_only"]!.GetValue<bool>(),"auth/direct start creates one synthetic profile, not parental approval");
        wire.Validate("Session",login.Body);check(true,"wire/auth response conforms to frozen contract");
        var attacker=await Login(engine,b,"profile_login",a.Profile);check(attacker.StatusCode==403,"auth/another key cannot select target profile");
        var state=await Call(engine,"GET","/v1/profile",a.Token);wire.Validate("ProfileState",state.Body);
        check(state.Body["heroes"]!.AsArray().Count==1&&Codec.Long(state.Body,"sparks")==0,"profile/no reinstall currency or extra hero grant");
        var manage=await Login(engine,a,"account_manage",a.Profile);string manageToken=Codec.String(manage.Body,"access_token");
        check((await Call(engine,"GET","/v1/profile",manageToken)).StatusCode==403,"auth/account-manage bearer is not a play bearer");
        check((await Call(engine,"GET","/v1/account/profiles",a.Token)).StatusCode==403,"auth/play bearer cannot enumerate account profiles");
        var create=Codec.Obj(new{command_id=Guid.NewGuid(),expected_revision=Codec.Long(manage.Body,"revision"),alias_id="leaf",age_band="unknown"});
        var second=await Call(engine,"POST","/v1/account/profiles",manageToken,create);check(second.StatusCode==200,"auth/recent device proof can create another separately scoped profile");
        Guid secondId=Codec.Id(second.Body,"profile_key");
        string firstToken=a.Token;await Login(engine,a,"profile_login",secondId);string secondToken=a.Token;
        check((await Call(engine,"GET","/v1/profile",secondToken)).Body["profile_key"]!.GetValue<string>()==secondId.ToString(),"auth/profile scope follows signed private selection");
        await Login(engine,a,"profile_login",Codec.Id(state.Body,"profile_key"));
        var feed=await Mutation(engine,a,new{event_id=Guid.NewGuid(),action="feed"});var care=await Call(engine,"POST","/v1/profile/care",a.Token,feed);
        check(care.StatusCode==200&&Codec.Long(care.Body,"trust_delta")==2&&Codec.Long(care.Body,"xp_delta")==0&&Codec.Long(care.Body,"sparks_delta")==0,"care/unique action gives trust only");
        wire.Validate("Receipt",care.Body);
        check(JsonNode.DeepEquals(care.Body,(await Call(engine,"POST","/v1/profile/care",a.Token,feed)).Body),"commands/exact replay returns same receipt and revision");
        var altered=(JsonObject)feed.DeepClone();altered["action"]="rest";
        check(Codec.String((await Call(engine,"POST","/v1/profile/care",a.Token,altered)).Body,"code")=="duplicate_payload","commands/same id changed payload rejected");
        foreach(string action in new[]{"feed","play","wash","rest"})await Call(engine,"POST","/v1/profile/care",a.Token,await Mutation(engine,a,new{event_id=Guid.NewGuid(),action}));
        check(await store.Read(w=>w.Profiles[a.Profile].Heroes.Sum(h=>h.Trust))==6,"care/repeats and fourth action cannot exceed 6 care trust per UTC day");
        var forbidden=await Call(engine,"GET","/v1/receipts/"+Codec.String(care.Body,"receipt_id"),secondToken);check(forbidden.StatusCode==404,"receipt/cross-profile read returns no existence or payload");
        var invalid=await Mutation(engine,a,new{event_id=Guid.NewGuid(),action="feed",xp_delta=100});
        check((await Call(engine,"POST","/v1/profile/care",a.Token,invalid)).StatusCode==400,"schema/client reward fields rejected");
        foreach(string filename in new[]{"route","energy-network","sequence"})
        {
            var fixture=JsonNode.Parse(File.ReadAllText(Path.Combine(contentDirectory,"examples",filename+".json")))!.AsObject();
            foreach(string group in new[]{"positive","negative"})foreach(var item in fixture["fixtures"]![group]!.AsArray())
            {
                string actual=ContentCatalogue.Evaluate(fixture,"puzzle",item!["answer"]!.AsObject());
                check(actual==item["expected"]!.GetValue<string>(),"content/author fixture "+filename+"/"+item["id"]!.GetValue<string>());
            }
        }
        foreach((string id,JsonObject answer) in new[]{("PUZ-001",Codec.Obj(new{commands=new[]{"D","D","D","R","R","R"}})),("PUZ-013",Codec.Obj(new{edges=new[]{new[]{"D","C"},new[]{"C","A"}}})),("PUZ-025",Codec.Obj(new{order=new[]{"look","notice","draw"}}))})
        {
            var ticket=await Call(engine,"POST","/v1/tickets",a.Token,await Mutation(engine,a,new{kind="puzzle",content_id=id,content_version="r1-v001"}));
            check(ticket.StatusCode==200,"ticket/issue pinned "+id);wire.Validate("Ticket",ticket.Body);
            var completion=await Mutation(engine,a,new{event_id=Guid.NewGuid(),ticket_id=Codec.Id(ticket.Body,"ticket_id"),kind="puzzle",answer});
            var r=await Call(engine,"POST","/v1/completions",a.Token,completion);
            check(r.StatusCode==200&&Codec.Long(r.Body,"xp_delta")==40,"puzzle/canonical answer produces authoritative domain reward "+id);
            var replay=(JsonObject)completion.DeepClone();replay["command_id"]=Guid.NewGuid().ToString();replay["event_id"]=Guid.NewGuid().ToString();
            check(JsonNode.DeepEquals(r.Body,(await Call(engine,"POST","/v1/completions",a.Token,replay)).Body),"puzzle/new event id cannot reward same source "+id);
        }
        var wrongVersion=await Call(engine,"POST","/v1/tickets",a.Token,await Mutation(engine,a,new{kind="puzzle",content_id="PUZ-001",content_version="foreign"}));check(Codec.String(wrongVersion.Body,"code")=="content_version_unsupported","content/unknown version fails closed");
        var story=await Call(engine,"POST","/v1/tickets",a.Token,await Mutation(engine,a,new{kind="story",content_id="STORY-001",content_version="r1-v001",presentation="7_9"}));
        string[] pageIds=Enumerable.Range(1,5).Select(i=>"page-"+i.ToString("00")).ToArray();
        var bad=await Call(engine,"POST","/v1/completions",a.Token,await Mutation(engine,a,new{event_id=Guid.NewGuid(),ticket_id=Codec.Id(story.Body,"ticket_id"),kind="story",answer=new{answer_id="B",presented_page_ids=pageIds}}));
        check(Codec.String(bad.Body,"code")=="answer_incorrect","story/wrong factual answer does not consume ticket or store open answer");
        var good=await Call(engine,"POST","/v1/completions",a.Token,await Mutation(engine,a,new{event_id=Guid.NewGuid(),ticket_id=Codec.Id(story.Body,"ticket_id"),kind="story",answer=new{answer_id="A",presented_page_ids=pageIds}}));
        check(Codec.Long(good.Body,"xp_delta")==80,"story/factual correction can finish original ticket");
        var otherAge=await Call(engine,"POST","/v1/tickets",a.Token,await Mutation(engine,a,new{kind="story",content_id="story_bridge",content_version="r1-v001",presentation="10_12"}));
        var repeated=await Call(engine,"POST","/v1/completions",a.Token,await Mutation(engine,a,new{event_id=Guid.NewGuid(),ticket_id=Codec.Id(otherAge.Body,"ticket_id"),kind="story",answer=new{answer_id="A",presented_page_ids=pageIds}}));
        check(Codec.Long(repeated.Body,"xp_delta")==0,"story/age presentation and content alias do not bypass family/day quota");
        var walk=await Call(engine,"POST","/v1/activity/start",a.Token,await Mutation(engine,a,new{device_key=a.Fingerprint,region_id="yard-1",capability="android.step_counter.ready"}));
        check(walk.StatusCode==200,"activity/lease binds proved device key");
        long start=clock.GetUtcNow().ToUnixTimeMilliseconds();clock.Advance(TimeSpan.FromMinutes(10));
        var segment=Codec.Obj(new{segment_id=Guid.NewGuid(),source="android.step_counter",boot_id="android-boot-count:1",phase="measured",gap_reason="None",start_utc_ms=start,end_utc_ms=start+600000,measured_steps=1000,unattributed_steps=0,
            checkpoints=new[]{new{counter=500,event_elapsed_nanos=1_000_000_000L,observed_elapsed_nanos=1_000_000_000L,observed_utc_ms=start},new{counter=1500,event_elapsed_nanos=601_000_000_000L,observed_elapsed_nanos=601_000_000_000L,observed_utc_ms=start+600000}}});
        var finish=await Mutation(engine,a,new{event_id=Guid.NewGuid(),lease_id=Codec.Id(walk.Body,"lease_id"),segments=new[]{segment}});
        var walked=await Call(engine,"POST","/v1/activity/finish",a.Token,finish);
        check(walked.StatusCode==200&&Codec.Long(walked.Body,"xp_delta")==100&&Codec.Long(walked.Body,"sparks_delta")==10&&Codec.Long(walked.Body,"expedition_delta")==1000,"activity/measured counter delta uses authoritative weighted domain reward");
        check(await store.Read(w=>w.Profiles[a.Profile].MeaningfulDays.Count)==1,"progress/UTC meaningful day is unique across story puzzle and walk");
        var nextLease=await Call(engine,"POST","/v1/activity/start",a.Token,await Mutation(engine,a,new{device_key=a.Fingerprint,region_id="yard-1",capability="android.step_counter.ready"}));
        var overlapping=await Call(engine,"POST","/v1/activity/finish",a.Token,await Mutation(engine,a,new{event_id=Guid.NewGuid(),lease_id=Codec.Id(nextLease.Body,"lease_id"),segments=new[]{segment}}));
        check(Codec.String(overlapping.Body,"code")=="overlap","activity/new lease/event cannot reward historical same-device interval");
        var sentinel=Codec.Obj(new{segment_id=Guid.NewGuid(),source="android.step_counter",boot_id="",phase="gap",gap_reason="MissingBaseline",start_utc_ms=-1,end_utc_ms=-1,measured_steps=0,unattributed_steps=0,checkpoints=Array.Empty<object>()});
        var missing=await Call(engine,"POST","/v1/activity/finish",a.Token,await Mutation(engine,a,new{event_id=Guid.NewGuid(),lease_id=Codec.Id(nextLease.Body,"lease_id"),segments=new[]{sentinel}}));
        check(Codec.String(missing.Body,"status")=="pending_review"&&Codec.Long(missing.Body,"xp_delta")==0,"activity/missing baseline sentinel remains zero pending_review");
        var nearby=await Call(engine,"POST","/v1/nearby/complete",a.Token,await Mutation(engine,a,new{participants=6,outcome="success"}));
        check(nearby.StatusCode==200&&Codec.Long(nearby.Body,"xp_delta")==0&&Codec.Long(nearby.Body,"steps_delta")==0,"nearby/six manual guests cannot manufacture measured or season progress");
        var manifest=await Call(engine,"GET","/v1/content/manifest",a.Token);wire.Validate("ContentManifest",manifest.Body);check(!manifest.Body["production_usable"]!.GetValue<bool>(),"content/manifest hashes do not promote draft rights or owner approval");
        var before=await store.Backup();await using var restored=new MemoryStore();await restored.RestoreAdditive(before);
        check(await restored.Read(w=>w.Receipts.Count)==await store.Read(w=>w.Receipts.Count),"backup/fresh owned store restores full ledger");
        check(await restored.Read(w=>w.Sessions.Values.All(s=>s.Revoked)),"backup/restore cannot revive bearer sessions");
        var manageAgain=await Login(engine,a,"account_manage",a.Profile);manageToken=Codec.String(manageAgain.Body,"access_token");
        var deletion=await Call(engine,"DELETE","/v1/profile",manageToken,new JsonObject());check(deletion.StatusCode==200,"privacy/recent account proof can delete its selected profile");
        await store.RestoreAdditive(before);check(!await store.Read(w=>w.Profiles.ContainsKey(a.Profile)),"backup/older snapshot cannot resurrect deleted profile");
        byte[] fences=await GuardedRestore.ExportFences(store);await using var freshWithDeletion=new MemoryStore();await GuardedRestore.Restore(freshWithDeletion,before,fences);
        check(!await freshWithDeletion.Read(w=>w.Profiles.ContainsKey(a.Profile))&&await freshWithDeletion.Read(w=>w.Profiles.ContainsKey(secondId)),"backup/fresh target plus latest independent deletion fences restores sibling but never deleted profile");
        check((await Call(engine,"GET","/v1/profile",firstToken)).StatusCode==401,"auth/profile deletion revokes existing play sessions");
        check((await Call(engine,"GET","/v1/profile",secondToken)).StatusCode==200,"privacy/profile deletion leaves sibling profile intact");
        var publicEngine=new R1Engine(store,clock,new R1Policy{Mode="production"},wire,catalogue,balance);
        check((await Login(publicEngine,b)).StatusCode==403,"policy/unknown age or real channel never silently enabled");
    }
}
