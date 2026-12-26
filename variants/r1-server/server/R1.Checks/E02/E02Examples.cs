using System.Text.Json.Nodes;
using Dvoroviki.R1;

namespace Dvoroviki.R1.Checks;

public sealed partial class E02SourceChecks
{
    internal async Task<JsonObject> ConsumerExamples()
    {
        await using var store=new MemoryStore();var clock=new FixtureClock(new DateTimeOffset(2026,10,22,1,0,0,TimeSpan.Zero));var e=E02Engine(store,clock);await e.Initialize();using var p=new FixtureIdentity();await FoundationChecks.Login(e,p);
        JsonArray examples=[];
        async Task<ApiReply> Capture(string title,string method,string path,JsonObject? body=null,Dictionary<string,string>? query=null)
        {
            var reply=await FoundationChecks.Call(e,method,path,p.Token,body,query);examples.Add(Codec.Obj(new{title,method,path,query=query??[],request=body,status=reply.StatusCode,response=reply.Body}));return reply;
        }
        var map=await Capture("Runtime mapping/ID provenance","GET","/v1/expeditions/catalogue");await Capture("Empty player expedition state","GET","/v1/expeditions");await Capture("Feature versions","GET","/v1/expeditions/capabilities");
        string node=map.Body["nodes"]![0]!["node_id"]!.GetValue<string>(),eventId=map.Body["nodes"]![0]!["runtime_event_id"]!.GetValue<string>();
        await Capture("409 before measured threshold","POST","/v1/expeditions/nodes/"+node+"/open",await FoundationChecks.Mutation(e,p,new{}));
        await SourceWalk(e,clock,p,9000);
        await Capture("Open once after accepted weighted5250","POST","/v1/expeditions/nodes/"+node+"/open",await FoundationChecks.Mutation(e,p,new{}));
        var resolve=await FoundationChecks.Mutation(e,p,new{event_id=Guid.NewGuid(),reply_order=1});await Capture("Resolve equal-outcome narrative/find0XP0Sparks","POST","/v1/expeditions/events/"+eventId+"/resolve",resolve);
        await Capture("Exact same command offline replay","POST","/v1/expeditions/events/"+eventId+"/resolve",resolve);
        await Capture("Alternative existing reply read, no new grant","GET","/v1/expeditions/events/"+eventId,query:new(){{"reply_order","2"}});
        var catalogue=await Capture("12 permanent cash0 decor","GET","/v1/decor/catalog");var item=catalogue.Body["items"]![0]!.AsObject();string id=Codec.String(item,"item_id");
        var buy=await FoundationChecks.Mutation(e,p,new{event_id=Guid.NewGuid(),item_id=id});await Capture("Permanent server-priced purchase","POST","/v1/decor/purchases",buy);await Capture("Purchase exact retry","POST","/v1/decor/purchases",buy);
        await Capture("Place owned decor in compatible type","POST","/v1/headquarters/decor/place",await FoundationChecks.Mutation(e,p,new{event_id=Guid.NewGuid(),item_id=id,placement=Codec.String(item,"placement")}));
        await Capture("Remove placement, retain ownership","POST","/v1/headquarters/decor/remove",await FoundationChecks.Mutation(e,p,new{event_id=Guid.NewGuid(),item_id=id}));
        await Capture("Persistent unique inventory/equipment","GET","/v1/inventory");
        await Capture("400 injected client price/reward","POST","/v1/decor/purchases",await FoundationChecks.Mutation(e,p,new{event_id=Guid.NewGuid(),item_id=id,price_sparks=0,xp_delta=999}));
        string hero=(await FoundationChecks.Call(e,"GET","/v1/profile",p.Token)).Body["heroes"]![0]!["hero_id"]!.GetValue<string>();
        await Capture("Full replacement: omitted gear slots clear","POST","/v1/inventory/equip",await FoundationChecks.Mutation(e,p,new{event_id=Guid.NewGuid(),hero_id=hero}));
        return Codec.Obj(new{kind="IN_PROCESS_SYNTHETIC_TYPED_CONSUMER_EXAMPLES_NOT_NATIVE_OR_PHONE_ACCEPTANCE",contract_revision="r1-wire-1.3.0-e02.1",wire_envelope_unchanged=Codec.ContractVersion,authorization="Normal signed1.3profile bearer required; no bearer/key is included in these examples",examples});
    }
}
