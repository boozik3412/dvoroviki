using System.Text.Json.Nodes;
using Dvoroviki.R1;

namespace Dvoroviki.R1.Checks;

public sealed partial class E02SourceChecks
{
    private R1Engine E02Engine(IR1Store store,TimeProvider clock,bool active=true)=>new(store,clock,R1Policy.Approved(active),new WireContract(Path.Combine(root,"server/R1/Contracts")),new ContentCatalogue(Path.Combine(root,"server/R1/Inputs/Content-039d2771/content/r1-v001")),R1Balance.Load(Path.Combine(root,"data/balance.json")));
    internal async Task<ApiReply> SourceWalk(R1Engine e,FixtureClock clock,FixtureIdentity p,int steps,int day=0,string region="chalk_quarters")
    {
        await FoundationChecks.Login(e,p,"profile_login",p.Profile);
        var lease=await FoundationChecks.Call(e,"POST","/v1/activity/start",p.Token,await FoundationChecks.Mutation(e,p,new{device_key=p.Fingerprint,region_id=region,capability="android.step_counter.ready"}));if(lease.StatusCode!=200)throw new InvalidOperationException("Walk authorization failed "+lease.Body["code"]);
        long begin=clock.GetUtcNow().ToUnixTimeMilliseconds(),ns=1_000_000_000L+day*86_400_000_000_000L;clock.Advance(TimeSpan.FromHours(1));await FoundationChecks.Login(e,p,"profile_login",p.Profile);
        return await FoundationChecks.Call(e,"POST","/v1/activity/finish",p.Token,Codec.Obj(new{command_id=Guid.NewGuid(),expected_revision=Codec.Long(lease.Body,"revision"),event_id=Guid.NewGuid(),lease_id=Codec.Id(lease.Body,"lease_id"),segments=new[]{new{segment_id=Guid.NewGuid(),source="android.step_counter",boot_id="android-boot-count:22",phase="measured",gap_reason="None",start_utc_ms=begin,end_utc_ms=begin+3600000,measured_steps=steps,unattributed_steps=0,checkpoints=new[]{new{counter=500L,event_elapsed_nanos=ns,observed_elapsed_nanos=ns,observed_utc_ms=begin},new{counter=500L+steps,event_elapsed_nanos=ns+3_600_000_000_000L,observed_elapsed_nanos=ns+3_600_000_000_000L,observed_utc_ms=begin+3600000}}}}}));
    }
    private async Task MigrationAndConcurrency()
    {
        await using var store=new MemoryStore();var clock=new FixtureClock(new DateTimeOffset(2026,10,22,1,0,0,TimeSpan.Zero));var legacy=E02Engine(store,clock,false);await legacy.Initialize();using var p=new FixtureIdentity();await FoundationChecks.Login(legacy,p);
        var activity=await SourceWalk(legacy,clock,p,9000);check(activity.StatusCode==200,"E02/owned synthetic E01-shaped accepted activity prepared without new expedition state");
        var before=await FoundationChecks.Call(legacy,"GET","/v1/outbox",p.Token);string oldBytes=before.Body.ToJsonString(Codec.Json);
        var e=E02Engine(store,clock);await e.Initialize();await e.Initialize();
        var after=await FoundationChecks.Call(e,"GET","/v1/outbox",p.Token);check(after.Body.ToJsonString(Codec.Json)==oldBytes,"E02/additive initialization preserves exact old outbox/receipt/profile bytes and revision");
        var progress=await FoundationChecks.Call(e,"GET","/v1/expeditions",p.Token);check(Codec.Long(progress.Body,"total_weighted_progress")==5250,"E02/migrated accepted own lease receipt counted once; no XP/wallet reconstruction");
        var mapping=await FoundationChecks.Call(e,"GET","/v1/expeditions/catalogue",p.Token);var first=mapping.Body["nodes"]!.AsArray().First(n=>n!["node_order"]!.GetValue<int>()==1&&n["source_event_id"]!.GetValue<string>()=="EVENT-001")!.AsObject();
        string node=Codec.String(first,"node_id"),eventId=Codec.String(first,"runtime_event_id");var opening=await FoundationChecks.Call(e,"POST","/v1/expeditions/nodes/"+node+"/open",p.Token,await FoundationChecks.Mutation(e,p,new{}));check(opening.StatusCode==200,"E02/migrated progress opens known node, not a viewer-only catalogue");
        var resolve=await FoundationChecks.Mutation(e,p,new{event_id=Guid.NewGuid(),reply_order=1});var requests=Enumerable.Range(0,8).Select(n=>{var copy=(JsonObject)resolve.DeepClone();copy["command_id"]=Guid.NewGuid().ToString();copy["event_id"]=Guid.NewGuid().ToString();return FoundationChecks.Call(e,"POST","/v1/expeditions/events/"+eventId+"/resolve",p.Token,copy);}).ToArray();
        var replies=await Task.WhenAll(requests);check(replies.All(r=>r.StatusCode==200&&JsonNode.DeepEquals(r.Body,replies[0].Body)),"E02/concurrent8 node claims/newidentities reconcile one exact source receipt");
        var inventory=await FoundationChecks.Call(e,"GET","/v1/inventory",p.Token);check(inventory.Body["item_ids"]!.AsArray().Count==1,"E02/concurrent node claim grants one unique item");
        var altered=(JsonObject)resolve.DeepClone();altered["command_id"]=Guid.NewGuid().ToString();altered["event_id"]=Guid.NewGuid().ToString();altered["reply_order"]=2;
        var changed=await FoundationChecks.Call(e,"POST","/v1/expeditions/events/"+eventId+"/resolve",p.Token,altered);check(changed.StatusCode==409&&Codec.String(changed.Body,"code")=="duplicate_payload","E02/changed selected narrative cannot rewrite accepted source receipt");
        var repeat=await FoundationChecks.Call(e,"GET","/v1/expeditions/events/"+eventId,p.Token,query:new(){{"reply_order","2"}});check(repeat.StatusCode==200&&repeat.Body["repeat_available"]!.GetValue<bool>()&&Codec.Long(repeat.Body,"selected_reply_order")==2,"E02/alternate frozen narrative reply is readable without second functional grant");
        var decor=await FoundationChecks.Call(e,"GET","/v1/decor/catalog",p.Token);var cheap=decor.Body["items"]!.AsArray().Where(i=>i!["price_sparks"]!.GetValue<int>()==30).Take(2).ToArray();
        var baseMutation=await FoundationChecks.Mutation(e,p,new{event_id=Guid.NewGuid(),item_id=cheap[0]!["item_id"]!.GetValue<string>()});var second=(JsonObject)baseMutation.DeepClone();second["item_id"]=cheap[1]!["item_id"]!.GetValue<string>();second["event_id"]=Guid.NewGuid().ToString();second["command_id"]=Guid.NewGuid().ToString();
        var purchases=await Task.WhenAll(FoundationChecks.Call(e,"POST","/v1/decor/purchases",p.Token,baseMutation),FoundationChecks.Call(e,"POST","/v1/decor/purchases",p.Token,second));
        check(purchases.Count(r=>r.StatusCode==200)==1&&purchases.Count(r=>r.StatusCode==409)==1,"E02/concurrent lastfunds purchases serialize one grant, no overspend");
        var wallet=await FoundationChecks.Call(e,"GET","/v1/profile",p.Token);check(Codec.Long(wallet.Body,"sparks")==22,"E02/concurrency preserves nonnegative52-30 wallet22");
        int lost=purchases[0].StatusCode==409?0:1;string missing=cheap[lost]!["item_id"]!.GetValue<string>();var poor=await FoundationChecks.Call(e,"POST","/v1/decor/purchases",p.Token,await FoundationChecks.Mutation(e,p,new{event_id=Guid.NewGuid(),item_id=missing}));
        check(poor.StatusCode==409&&Codec.String(poor.Body,"code")=="insufficient_sparks","E02/freshrevision cannot buy above remaining wallet, serverprice authoritative");
        string owned=cheap[1-lost]!["item_id"]!.GetValue<string>(),place=cheap[1-lost]!["placement"]!.GetValue<string>();
        var bad=await FoundationChecks.Call(e,"POST","/v1/headquarters/decor/place",p.Token,await FoundationChecks.Mutation(e,p,new{event_id=Guid.NewGuid(),item_id=owned,placement=place=="wall"?"floor":"wall"}));check(bad.StatusCode==400,"E02/placement category mismatch rejected, ownership retained");
        var placed=await FoundationChecks.Call(e,"POST","/v1/headquarters/decor/place",p.Token,await FoundationChecks.Mutation(e,p,new{event_id=Guid.NewGuid(),item_id=owned,placement=place}));
        var removeBody=await FoundationChecks.Mutation(e,p,new{event_id=Guid.NewGuid(),item_id=owned});var removed=await FoundationChecks.Call(e,"POST","/v1/headquarters/decor/remove",p.Token,removeBody);var retry=await FoundationChecks.Call(e,"POST","/v1/headquarters/decor/remove",p.Token,removeBody);
        inventory=await FoundationChecks.Call(e,"GET","/v1/inventory",p.Token);check(placed.StatusCode==200&&removed.StatusCode==200&&JsonNode.DeepEquals(removed.Body,retry.Body)&&inventory.Body["item_ids"]!.AsArray().Any(i=>i!.GetValue<string>()==owned),"E02/remove/retry preserves permanent ownership and exact operation receipt");
        var injected=await FoundationChecks.Mutation(e,p,new{event_id=Guid.NewGuid(),item_id=missing,price_sparks=0,xp_delta=999});check((await FoundationChecks.Call(e,"POST","/v1/decor/purchases",p.Token,injected)).StatusCode==400,"E02/client price/reward injection rejected by closed typed schema");
        var ownOldReceipt=await FoundationChecks.Call(e,"GET","/v1/receipts/"+Codec.String(activity.Body,"receipt_id"),p.Token);check(ownOldReceipt.Body.ToJsonString(Codec.Json)==activity.Body.ToJsonString(Codec.Json),"E02/old accepted activity receipt remains byteidentical after purchases/node operations");
    }
}
