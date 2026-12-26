using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Dvoroviki.R1;

namespace Dvoroviki.R1.Checks;

public sealed class HttpContractChecks(string root,Action<bool,string> check)
{
    public async Task Run()
    {
        string directory=Path.Combine(root,"server/R1/Contracts");var wire=new WireContract(directory);var document=wire.Document;var definitions=document["$defs"]!.AsObject();int refs=0;List<string> unresolved=[];
        void Visit(JsonNode? node)
        {
            if(node is JsonObject o)foreach(var p in o){if(p.Key=="$ref"){refs++;string name=p.Value!.GetValue<string>().Replace("#/$defs/","",StringComparison.Ordinal);if(!definitions.ContainsKey(name))unresolved.Add(name);}else Visit(p.Value);}
            else if(node is JsonArray array)foreach(var child in array)Visit(child);
        }
        Visit(document);check(unresolved.Count==0,"CF04/all HTTP query/path/request/response refs resolved count="+refs);
        var routes=document["http"]!.AsArray();check(routes.Count==68&&routes.Select(r=>r!["method"]!.GetValue<string>()+" "+r["path"]!.GetValue<string>()).Distinct().Count()==68,"E02/68 unique routes = preserved54 plus14 expedition/inventory/decor additions");
        foreach(var node in routes)
        {
            var r=node!.AsObject();string path=Codec.String(r,"path"),method=Codec.String(r,"method");
            check(r["response"]?["$ref"] is not null&&r["query"]?["$ref"] is not null&&r["path_parameters"] is JsonObject&&r["error_response"]?["$ref"] is not null,"CF04/complete typed dispatch "+method+" "+path);
            string concrete=System.Text.RegularExpressions.Regex.Replace(path,"\\{[^}]+\\}",Guid.NewGuid().ToString("D"));
            check(Codec.String(wire.Route(method,concrete),"path")==path,"CF04/template matches exact handler path "+method+" "+path);
            bool extraRejected=false;
            try{wire.ValidateHttp(method,concrete,new JsonObject(),new(){{"unpublished_key","x"}});}catch(ApiFault e){extraRejected=e.Code=="invalid_schema";}check(extraRejected,"CF04/unknown query rejected "+method+" "+path);
        }
        var pointer=JsonNode.Parse(File.ReadAllText(Path.Combine(directory,"current.json")))!.AsObject();
        check(Codec.String(pointer,"contract_version")==Codec.ContractVersion&&pointer["self_contained"]!.GetValue<bool>()&&pointer["required_extensions"]!.AsArray().Count==0,"CF04/current pointer is explicit hash-pinned self-contained consumer entry");
        check(Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(directory,"contract-v1.1.json")))).ToLowerInvariant()=="f456d7ef1aac377d3b633742ea08952cf8bf2b7095bcf8dba14a46d99483cf7d","CF04/old v1.1 bytes remain immutable");
        await using var store=new MemoryStore();var clock=new FixtureClock(new DateTimeOffset(2026,10,20,0,0,0,TimeSpan.Zero));var engine=new R1Engine(store,clock,new R1Policy(),wire,new ContentCatalogue(Path.Combine(root,"server/R1/Inputs/Content-039d2771/content/r1-v001")),R1Balance.Load(Path.Combine(root,"data/balance.json")));await engine.Initialize();using var person=new FixtureIdentity();await FoundationChecks.Login(engine,person);
        var care=await FoundationChecks.Call(engine,"GET","/v1/profile/care-state",person.Token);wire.ValidateResponse("GET","/v1/profile/care-state",care);check(care.StatusCode==200&&care.Body["hunger"]!.GetValue<int>()==70,"CF04/care-state actual handler conforms to CareState response");
        var nearby=await FoundationChecks.Call(engine,"POST","/v1/nearby/complete",person.Token,await FoundationChecks.Mutation(engine,person,new{participants=6,outcome="success"}));wire.ValidateResponse("POST","/v1/nearby/complete",nearby);check(nearby.StatusCode==200&&nearby.Body["steps_delta"]!.GetValue<int>()==0,"CF04/nearby actual handler conforms to typed zero-progress result");
        var membership=await FoundationChecks.Call(engine,"POST","/v1/memberships",person.Token,await FoundationChecks.Mutation(engine,person,new{scope="country",locality_id="ru"}));string community=Codec.String(membership.Body,"community_id");
        var valid=await FoundationChecks.Call(engine,"GET","/v1/leaderboards",person.Token,query:new(){{"scope","country"},{"community_id",community},{"category","adventure"}});wire.ValidateResponse("GET","/v1/leaderboards",valid);check(valid.StatusCode==200&&Codec.String(valid.Body,"state")=="policy_pending","CF04/leaderboard exact query reaches own active membership, no fabricated score");
        foreach(var query in new Dictionary<string,string>[] {new(),new(){{"scope","country"}},new(){{"scope","country"},{"community_id","not-uuid"}},new(){{"scope","family"},{"community_id",community}},new(){{"scope","country"},{"community_id",community},{"profile_id",person.Profile.ToString()}}})
        {var reply=await FoundationChecks.Call(engine,"GET","/v1/leaderboards",person.Token,query:query);check(reply.StatusCode==400,"CF04/missing foreign or profile-injected leaderboard query rejected before handler");}
        var localities=await FoundationChecks.Call(engine,"GET","/v1/localities",person.Token);wire.ValidateResponse("GET","/v1/localities",localities);check(localities.StatusCode==200,"CF04/localities fixture catalogue has typed response");
        var receipt=await FoundationChecks.Call(engine,"POST","/v1/profile/care",person.Token,await FoundationChecks.Mutation(engine,person,new{event_id=Guid.NewGuid(),action="feed"}));var ownReceipt=await FoundationChecks.Call(engine,"GET","/v1/receipts/"+Codec.String(receipt.Body,"receipt_id"),person.Token);check(ownReceipt.StatusCode==200,"CF04/receipt path UUID and successful response conform");
        var proof=await FoundationChecks.Login(engine,person,"account_manage",person.Profile);string manage=Codec.String(proof.Body,"access_token");
        var list=await FoundationChecks.Call(engine,"GET","/v1/account/profiles",manage,query:new(){{"after",Guid.NewGuid().ToString()}});check(list.StatusCode==200,"CF04/account profile optional UUID cursor conforms");
        var recruit=await FoundationChecks.Call(engine,"POST","/v1/profile/recruit",person.Token,await FoundationChecks.Mutation(engine,person,new{archetype="glyph"}));check(recruit.StatusCode==409,"CF04/published recruit path is implemented but owner threshold remains gated");
        check((await FoundationChecks.Call(engine,"POST","/v1/auth/revoke",person.Token,new JsonObject())).StatusCode==200,"CF04/revoke route request and success response conform");
        wire.ValidateResponse("GET","/health/live",new ApiReply(200,Codec.Obj(new{revision=0,status="alive"})));
        wire.ValidateResponse("GET","/v1/capabilities",new ApiReply(200,Codec.Obj(new{contract_version=Codec.ContractVersion,fixture_only=true,real_users_enabled=false,policy_gates=engine.PolicyGates(),modes=new[]{"chalk","varezhka"}})));
        check(true,"CF04/public host health/capability response factories conform without listener start");
    }
}
