using System.Text.Json.Nodes;
using Dvoroviki.R1;

namespace Dvoroviki.R1.Checks;

public sealed partial class E02SourceChecks
{
    private async Task Journey()
    {
        await using var store=new MemoryStore();var clock=new FixtureClock(new DateTimeOffset(2026,10,22,1,0,0,TimeSpan.Zero));
        var wire=new WireContract(Path.Combine(root,"server/R1/Contracts"));var engine=new R1Engine(store,clock,R1Policy.Approved(true),wire,new ContentCatalogue(Path.Combine(root,"server/R1/Inputs/Content-039d2771/content/r1-v001")),R1Balance.Load(Path.Combine(root,"data/balance.json")));await engine.Initialize();
        using var p=new FixtureIdentity();using var other=new FixtureIdentity();await FoundationChecks.Login(engine,p);await FoundationChecks.Login(engine,other);
        async Task<ApiReply> Get(string path)=>await FoundationChecks.Call(engine,"GET",path,p.Token);
        async Task<ApiReply> Post(string path,object data)=>await FoundationChecks.Call(engine,"POST",path,p.Token,await FoundationChecks.Mutation(engine,p,data));
        var mapping=await Get("/v1/expeditions/catalogue");check(mapping.StatusCode==200&&mapping.Body["nodes"]!.AsArray().Count==12,"E02/explicit runtime adapter maps12 frozen events");
        if(mapping.StatusCode!=200)return;
        var map=mapping.Body;var regions=map["regions"]!.AsArray();var hero=(await Get("/v1/profile")).Body["heroes"]![0]!["hero_id"]!.GetValue<string>();
        var premature=await Post("/v1/activity/start",new{device_key=p.Fingerprint,region_id=regions[1]!["id"]!.GetValue<string>(),capability="android.step_counter.ready"});check(premature.StatusCode==409&&Codec.String(premature.Body,"code")=="region_locked","E02/future region cannot receive a new measured lease");
        string module=Codec.String(map["equipment_examples"]!.AsObject(),"module_item_id"),talisman=Codec.String(map["equipment_examples"]!.AsObject(),"talisman_item_id");
        for(int day=0;day<12;day++)
        {
            if(day>0){clock.Advance(TimeSpan.FromHours(23));await FoundationChecks.Login(engine,p,"profile_login",p.Profile);}
            string region=regions[Math.Min(day,2)]!["key"]!.GetValue<string>();
            var lease=await Post("/v1/activity/start",new{device_key=p.Fingerprint,region_id=region,capability="android.step_counter.ready"});if(lease.StatusCode!=200)throw new InvalidOperationException("E02 lease failed "+lease.Body["code"]);
            if(day==3)
            {
                var bound=await Get("/v1/expeditions/activity/"+Codec.String(lease.Body,"lease_id"));
                check(bound.StatusCode==200&&bound.Body["heroes"]![0]!["module_item_id"]!.GetValue<string>()==module&&bound.Body["heroes"]![0]!["talisman_item_id"]!.GetValue<string>()==talisman,"E02/private activity source exposes original immutable module/talisman snapshot");
                var busy=await Post("/v1/inventory/equip",new{event_id=Guid.NewGuid(),hero_id=hero});
                check(busy.StatusCode==409&&Codec.String(busy.Body,"code")=="activity_in_progress","E02/full replacement omitted slots reaches activity busyguard");
            }
            long start=clock.GetUtcNow().ToUnixTimeMilliseconds(),nanos=1_000_000_000L+day*86_400_000_000_000L,counter=500+day*9000L;clock.Advance(TimeSpan.FromHours(1));
            await FoundationChecks.Login(engine,p,"profile_login",p.Profile); // Offline finish resumes with a fresh proved session, not an expired15minute bearer.
            var body=Codec.Obj(new{command_id=Guid.NewGuid(),expected_revision=Codec.Long(lease.Body,"revision"),event_id=Guid.NewGuid(),lease_id=Codec.Id(lease.Body,"lease_id"),segments=new[]{new{segment_id=Guid.NewGuid(),source="android.step_counter",boot_id="android-boot-count:31",phase="measured",gap_reason="None",start_utc_ms=start,end_utc_ms=start+3600000,measured_steps=9000,unattributed_steps=0,checkpoints=new[]{new{counter,event_elapsed_nanos=nanos,observed_elapsed_nanos=nanos,observed_utc_ms=start},new{counter=counter+9000,event_elapsed_nanos=nanos+3_600_000_000_000L,observed_elapsed_nanos=nanos+3_600_000_000_000L,observed_utc_ms=start+3600000}}}}});
            var finish=await FoundationChecks.Call(engine,"POST","/v1/activity/finish",p.Token,body);check(finish.StatusCode==200&&Codec.Long(finish.Body,"expedition_delta")==5250&&Codec.Long(finish.Body,"sparks_delta")==52,"E02/canonical9000 SYNTHETIC steps yield weighted5250/Sparks52 day"+day+" actualStatus="+finish.StatusCode+" code="+finish.Body["code"]);
            if(finish.StatusCode!=200)throw new InvalidOperationException("E02 finish rejected status="+finish.StatusCode+" code="+finish.Body["code"]);
            var same=await FoundationChecks.Call(engine,"POST","/v1/activity/finish",p.Token,body);check(JsonNode.DeepEquals(finish.Body,same.Body),"E02/accepted activity same identity immutable retry day"+day);
            var progress=await Get("/v1/expeditions");check(Codec.Long(progress.Body,"total_weighted_progress")==(day+1)*5250L,"E02/progress accumulates delta not rawsteps/dayreset day"+day);
            if(day==3)
            {
                var clear=await Post("/v1/inventory/equip",new{event_id=Guid.NewGuid(),hero_id=hero});
                var oldBound=await Get("/v1/expeditions/activity/"+Codec.String(lease.Body,"lease_id"));
                check(clear.StatusCode==200&&oldBound.Body["heroes"]![0]!["module_item_id"]!.GetValue<string>()==module,"E02/clearing current slots after finish leaves old source snapshot immutable");
            }
            if(day<3)
            {
                var nodes=map["nodes"]!.AsArray().Where(n=>n!["region_id"]!.GetValue<string>()==regions[day]!["id"]!.GetValue<string>()).OrderBy(n=>n!["node_order"]!.GetValue<int>()).ToArray();
                foreach(var node in nodes)
                {
                    string nodeId=node!["node_id"]!.GetValue<string>(),eventId=node["runtime_event_id"]!.GetValue<string>();var open=await Post("/v1/expeditions/nodes/"+nodeId+"/open",new{});
                    check(open.StatusCode==200,"E02/threshold node opens once region"+day+" order"+node["node_order"]);
                    var resolveBody=await FoundationChecks.Mutation(engine,p,new{event_id=Guid.NewGuid(),reply_order=day%2+1});var result=await FoundationChecks.Call(engine,"POST","/v1/expeditions/events/"+eventId+"/resolve",p.Token,resolveBody);
                    check(result.StatusCode==200&&Codec.Long(result.Body,"xp_delta")==0&&Codec.Long(result.Body,"sparks_delta")==0&&Codec.Long(result.Body,"expedition_delta")==0,"E02/node grants guaranteed finds but NO extraXP/Sparks/progress");
                    var exact=await FoundationChecks.Call(engine,"POST","/v1/expeditions/events/"+eventId+"/resolve",p.Token,resolveBody);check(JsonNode.DeepEquals(result.Body,exact.Body),"E02/node command retry exact original receipt");
                    var changedId=(JsonObject)resolveBody.DeepClone();changedId["command_id"]=Guid.NewGuid().ToString();changedId["event_id"]=Guid.NewGuid().ToString();var duplicate=await FoundationChecks.Call(engine,"POST","/v1/expeditions/events/"+eventId+"/resolve",p.Token,changedId);
                    check(JsonNode.DeepEquals(result.Body,duplicate.Body),"E02/new event cannot grant same node twice, stale revision replay safe");
                }
            }
            if(day==2)
            {
                var equipment=await Post("/v1/inventory/equip",new{event_id=Guid.NewGuid(),hero_id=hero,module_item_id=module,talisman_item_id=talisman});check(equipment.StatusCode==200,"E02/earned powerless module+talisman selected for ownedhero");
                await FoundationChecks.Login(engine,other,"profile_login",other.Profile);
                var stolen=await FoundationChecks.Call(engine,"POST","/v1/inventory/equip",other.Token,await FoundationChecks.Mutation(engine,other,new{event_id=Guid.NewGuid(),hero_id=hero,module_item_id=module,talisman_item_id=talisman}));check(stolen.StatusCode==403,"E02/foreign profile cannot equip another profile's hero/items");
            }
        }
        var final=await Get("/v1/expeditions");check(final.Body["regions"]!.AsArray().All(r=>r!["state"]!.GetValue<string>()=="completed")&&Codec.Long(final.Body,"total_weighted_progress")==63000,"E02/all3regions/12nodes resolved, cumulative overflow retained without repeat grants");
        var decor=await Get("/v1/decor/catalog");check(decor.Body["items"]!.AsArray().Count==12&&new[]{30,60,120}.All(price=>decor.Body["items"]!.AsArray().Count(i=>i!["price_sparks"]!.GetValue<int>()==price)==4),"E02/exact12permanentdecor4each30/60/120");
        foreach(var item in decor.Body["items"]!.AsArray())
        {
            string id=item!["item_id"]!.GetValue<string>();var request=await FoundationChecks.Mutation(engine,p,new{event_id=Guid.NewGuid(),item_id=id});var buy=await FoundationChecks.Call(engine,"POST","/v1/decor/purchases",p.Token,request);
            check(buy.StatusCode==200,"E02/atomic permanent decor purchase "+item["source_catalog_id"]);
            var retry=await FoundationChecks.Call(engine,"POST","/v1/decor/purchases",p.Token,request);check(JsonNode.DeepEquals(buy.Body,retry.Body),"E02/decor exact duplicate no second spend");
            var placed=await Post("/v1/headquarters/decor/place",new{event_id=Guid.NewGuid(),item_id=id,placement=item["placement"]!.GetValue<string>()});check(placed.StatusCode==200,"E02/owneddecor placement compatible with frozen category");
        }
        var wallet=await Get("/v1/profile");var inventory=await Get("/v1/inventory");var room=await Get("/v1/headquarters/decor");
        check(Codec.Long(wallet.Body,"sparks")==24&&inventory.Body["item_ids"]!.AsArray().Count==22&&room.Body["placements"]!.AsArray().Count==12,"E02/624earned minus600charged=24; find/purchase overlaps unique,22items/12placed");
        string archetype=wallet.Body["heroes"]![0]!["archetype"]!.GetValue<string>();var recruited=await Post("/v1/profile/recruit",new{archetype=archetype=="glyph"?"impulse":"glyph"});
        check(recruited.StatusCode==200&&recruited.Body["heroes"]!.AsArray().Count==2&&recruited.Body["heroes"]![0]!["hero_id"]!.GetValue<string>()==hero,"E02/existing approved L4+7days recruit path preserves firsthero after new expeditions");
        foreach(var h in recruited.Body["heroes"]!.AsArray())await Post("/v1/inventory/equip",new{event_id=Guid.NewGuid(),hero_id=h!["hero_id"]!.GetValue<string>(),module_item_id=module,talisman_item_id=talisman});
        var sharing=await Get("/v1/inventory");check(sharing.Body["equipment"]!.AsArray().Count==2&&sharing.Body["equipment"]!.AsArray().All(g=>g!["module_item_id"]!.GetValue<string>()==module&&g["talisman_item_id"]!.GetValue<string>()==talisman)&&sharing.Body["item_ids"]!.AsArray().Count==22,"E02/same owned cosmetic gear can style2ownedheroes without consuming or duplicating item");
    }
}
