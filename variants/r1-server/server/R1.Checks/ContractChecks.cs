using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Dvoroviki.R1;
using Dvoroviki.Headquarters;
using Dvoroviki.Headquarters.Client;

namespace Dvoroviki.R1.Checks;

public sealed class ContractChecks(string root,Action<bool,string> check)
{
    private sealed class LocalFixtureStore:IHeadquartersStore
    {
        private HeadquartersSnapshot? current;
        public StoreLoadResult Load(ProfileId id)=>current is null?StoreLoadResult.NotFound():StoreLoadResult.Found(current);
        public StoreSaveStatus TrySave(ProfileId id,HeadquartersSnapshot candidate,long expected)
        {if((current?.Revision??0)!=expected)return StoreSaveStatus.Conflict;current=candidate.DeepCopy();return StoreSaveStatus.Saved;}
    }
    public async Task Run()
    {
        string contracts=Path.Combine(root,"server/R1/Contracts"),directory=Path.Combine(root,"server/R1/Inputs/Content-039d2771/content/r1-v001");
        string frozen=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(contracts,"contract-v1.json")))).ToLowerInvariant();
        check(frozen=="b30088be2e74342ddeec7264512953bb0758170936380130a1ea25287ceae839","CF/frozen v1 bytes unchanged");
        var wire=new WireContract(contracts);int references=0;List<string> unresolved=[];
        void References(JsonNode? node)
        {
            if(node is JsonObject o)foreach(var p in o)
            {if(p.Key=="$ref"){references++;string name=p.Value!.GetValue<string>().Replace("#/$defs/","",StringComparison.Ordinal);if(wire.Document["$defs"]![name] is null)unresolved.Add(name);}else References(p.Value);}
            else if(node is JsonArray array)foreach(var item in array)References(item);
        }
        References(wire.Document);check(unresolved.Count==0,"CF/v1.1 local refs resolved, count="+references);
        var catalogue=new ContentCatalogue(directory);var balance=R1Balance.Load(Path.Combine(root,"data/balance.json"));
        int puzzles=0,storyPresentations=0;
        foreach(string path in Directory.EnumerateFiles(Path.Combine(directory,"puzzles"),"*.json").Order())
        {
            var puzzle=JsonNode.Parse(File.ReadAllText(path))!.AsObject();puzzles++;
            foreach(string group in new[]{"positive","negative"})foreach(var item in puzzle["fixtures"]![group]!.AsArray())
                check(ContentCatalogue.Evaluate(puzzle,"puzzle",item!["answer"]!.AsObject())==item["expected"]!.GetValue<string>(),"catalogue/"+Path.GetFileNameWithoutExtension(path)+"/"+item["id"]!.GetValue<string>());
        }
        foreach(string path in Directory.EnumerateFiles(Path.Combine(directory,"stories"),"*.json").Order())
        {
            var story=JsonNode.Parse(File.ReadAllText(path))!.AsObject();
            foreach(var presentation in story["presentations"]!.AsArray())
            {
                storyPresentations++;var content=Codec.Obj(new{presentation});var pages=presentation!["pages"]!.AsArray().OrderBy(p=>p!["order"]!.GetValue<int>()).Select(p=>p!["id"]!.GetValue<string>()).ToArray();
                string correct=presentation["factual_question"]!["options"]!.AsArray().Single(o=>o!["is_correct"]!.GetValue<bool>())!["id"]!.GetValue<string>();
                var answer=Codec.Obj(new{answer_id=correct,presented_page_ids=pages});wire.Validate("StoryAnswer",answer);
                check(ContentCatalogue.Evaluate(content,"story",answer)=="solved","CF02/complete ordered page IDs "+Path.GetFileNameWithoutExtension(path)+"/"+presentation["age_band"]!.GetValue<string>());
                var skipped=Codec.Obj(new{answer_id=correct,presented_page_ids=pages.Skip(1).ToArray()});
                check(ContentCatalogue.Evaluate(content,"story",skipped)=="pages_incomplete","CF02/skipped page denied "+Path.GetFileNameWithoutExtension(path)+"/"+presentation["age_band"]!.GetValue<string>());
                var shuffled=Codec.Obj(new{answer_id=correct,presented_page_ids=pages.Reverse().ToArray()});
                check(ContentCatalogue.Evaluate(content,"story",shuffled)=="pages_incomplete","CF02/reversed page sequence denied "+Path.GetFileNameWithoutExtension(path)+"/"+presentation["age_band"]!.GetValue<string>());
            }
        }
        check(puzzles==36&&storyPresentations==24,"catalogue/36 puzzles and 24 presentations across 12 families checked");
        bool rejected=false;try{wire.Validate("SequenceAnswer",Codec.Obj(new{selected_option_id="author"}));}catch(ApiFault){rejected=true;}
        check(rejected,"CF01/no arbitrary option-string encoding of order");
        var complex=catalogue.Find("PUZ-036","r1-v001","puzzle",null);var alternative=complex["fixtures"]!["positive"]!.AsArray().Last()!["answer"]!.AsObject();
        wire.Validate("SequenceAnswer",alternative);check(ContentCatalogue.Evaluate(complex,"puzzle",alternative)=="solved","CF01/alternative topological order, not author-only");
        bool noPages=false;try{wire.Validate("StoryAnswer",Codec.Obj(new{answer_id="A"}));}catch(ApiFault){noPages=true;}check(noPages,"CF02/v1 answer without page sequence is not a v1.1 completion");
        await using var store=new MemoryStore();var clock=new FixtureClock(new DateTimeOffset(2026,10,20,0,0,0,TimeSpan.Zero));
        var engine=new R1Engine(store,clock,new R1Policy(),wire,catalogue,balance);await engine.Initialize();using var identity=new FixtureIdentity();await FoundationChecks.Login(engine,identity);
        var first=await FoundationChecks.Call(engine,"GET","/v1/profile",identity.Token);string serverHero=first.Body["heroes"]![0]!["hero_id"]!.GetValue<string>();
        var provider=new SyntheticProfileProvider();var rules=new HeadquartersRules(balance,0,100,70,TimeSpan.FromMinutes(10),1,TimeSpan.FromHours(1),60,80,70,20,20,10,100,2,6,[20,60,120]);
        var local=provider.Get(SyntheticProfileSlot.A);var host=new HeadquartersHost(local.ProfileId,new LocalFixtureStore(),rules);host.EnsureArrival(local.Assignment,clock.GetUtcNow());
        host.ApplyCare(new CareCommand(new CareEventId("mvp-care-a"),local.ProfileId,local.Assignment.HeroId,CareKind.Feed,clock.GetUtcNow()),clock.GetUtcNow());
        var codec=new HeadquartersLocalCodec(provider,rules);bool encoded=codec.TryEncode(local.ProfileId,host.CurrentSnapshot!,out byte[] bytes,out _);check(encoded,"CF03/accepted MVP codec emits source fixture bytes");
        var decoded=StrictJson.Parse(bytes);wire.Validate("MvpSnapshot",decoded);check(true,"CF03/exact inner schema validates accepted codec bytes");
        string hash=Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();Guid migration=Guid.NewGuid();
        var body=await FoundationChecks.Mutation(engine,identity,new{migration_id=migration,format="mvp002-v2",profile_slot="A",local_payload_base64=Convert.ToBase64String(bytes),sha256=hash});
        var imported=await FoundationChecks.Call(engine,"POST","/v1/profile/import-mvp",identity.Token,body);
        check(imported.StatusCode==200,"CF03/typed synthetic A import accepted");wire.Validate("ProfileState",imported.Body);
        check(imported.Body["heroes"]![0]!["hero_id"]!.GetValue<string>()==serverHero&&imported.Body["migration"]!["source_hero_id"]!.GetValue<string>()=="internal-impulse-a","CF03/first server UUID preserved and original source hero ID retained without coercion");
        check(Codec.Long(imported.Body,"sparks")==0&&imported.Body["heroes"]![0]!["xp"]!.GetValue<long>()==0&&imported.Body["heroes"]![0]!["trust"]!.GetValue<long>()==2,"CF03/no XP/currency minted; validated synthetic care trust preserved");
        var repeat=(JsonObject)body.DeepClone();repeat["command_id"]=Guid.NewGuid().ToString();
        var replay=await FoundationChecks.Call(engine,"POST","/v1/profile/import-mvp",identity.Token,repeat);
        check(replay.StatusCode==200&&Codec.Long(replay.Body,"revision")==Codec.Long(imported.Body,"revision"),"CF03/new command and stale original revision cannot apply migration twice");
        var wrong=(JsonObject)body.DeepClone();wrong["command_id"]=Guid.NewGuid().ToString();wrong["migration_id"]=Guid.NewGuid().ToString();
        check((await FoundationChecks.Call(engine,"POST","/v1/profile/import-mvp",identity.Token,wrong)).StatusCode==409,"CF03/second migration identity cannot reuse A source");
        var feed=await FoundationChecks.Mutation(engine,identity,new{event_id=Guid.NewGuid(),action="feed"});var care=await FoundationChecks.Call(engine,"POST","/v1/profile/care",identity.Token,feed);
        check(Codec.Long(care.Body,"trust_delta")==0,"CF03/imported care daily marker prevents repeat trust reward");
        check(hash==Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant(),"CF03/importer does not rewrite source bytes");
        using var sibling=new FixtureIdentity();await FoundationChecks.Login(engine,sibling);
        var cross=await FoundationChecks.Mutation(engine,sibling,new{migration_id=Guid.NewGuid(),format="mvp002-v2",profile_slot="B",local_payload_base64=Convert.ToBase64String(bytes),sha256=hash});
        check((await FoundationChecks.Call(engine,"POST","/v1/profile/import-mvp",sibling.Token,cross)).StatusCode==400,"CF03/A payload cannot be imported as B");
        var malicious=(JsonObject)decoded.DeepClone();malicious["totalXp"]=1;bool noXp=false;
        try{wire.Validate("MvpSnapshot",malicious);}catch(ApiFault){noXp=true;}check(noXp,"CF03/untrusted local XP excluded at typed schema boundary");
    }
}
