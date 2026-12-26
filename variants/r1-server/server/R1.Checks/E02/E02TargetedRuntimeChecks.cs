using System.Net;
using System.Net.Sockets;
using System.Text.Json.Nodes;
using Dvoroviki.R1;

namespace Dvoroviki.R1.Checks;

public sealed partial class E02RuntimeChecks
{
    public async Task RunTargeted()
    {
        if(Environment.ProcessorCount>2)throw new InvalidOperationException("CPU<=2 required");
        using(var free=new TcpListener(IPAddress.Loopback,18202)){free.Start();free.Stop();}
        E02ResourceLedger.Claim(root,"session");E02ResourceLedger.Claim(root,"api");
        using var owner=new FixtureIdentity();using var other=new FixtureIdentity();
        try
        {
            await using var store=await PostgresStore.Open(Options(Db+"_target02"));var engine=Engine(store);await engine.Initialize();await using var app=R1Host.Build(engine,Path.Combine(root,"server/R1"),18202);await app.StartAsync();
            try
            {
                await Login(owner);await Login(other);await Walk(owner,"chalk_quarters",9000,0);
                var map=(await Call("GET","/v1/expeditions/catalogue",owner.Token)).Body;string region=map["regions"]![0]!["id"]!.GetValue<string>();
                foreach(var node in map["nodes"]!.AsArray().Where(n=>n!["region_id"]!.GetValue<string>()==region).OrderBy(n=>n!["node_order"]!.GetValue<int>()))
                {
                    var open=await Post(owner,"/v1/expeditions/nodes/"+node!["node_id"]!.GetValue<string>()+"/open",new{});if(open.StatusCode!=200)throw new InvalidOperationException("Target fixture open failed");
                    var done=await Post(owner,"/v1/expeditions/events/"+node["runtime_event_id"]!.GetValue<string>()+"/resolve",new{event_id=Guid.NewGuid(),reply_order=1});if(done.StatusCode!=200)throw new InvalidOperationException("Target fixture resolve failed");
                }
                string module=map["equipment_examples"]!["module_item_id"]!.GetValue<string>(),talisman=map["equipment_examples"]!["talisman_item_id"]!.GetValue<string>();var profile=(await Call("GET","/v1/profile",owner.Token)).Body;string hero=profile["heroes"]![0]!["hero_id"]!.GetValue<string>();
                check((await Post(owner,"/v1/inventory/equip",new{event_id=Guid.NewGuid(),hero_id=hero,module_item_id=module,talisman_item_id=talisman})).StatusCode==200,"E02target/earned module+talisman equipped without invented power");
                var lease=await Post(owner,"/v1/activity/start",new{device_key=owner.Fingerprint,region_id="chalk_quarters",capability="android.step_counter.ready"});string leaseId=Codec.String(lease.Body,"lease_id");
                var before=await Call("GET","/v1/expeditions/activity/"+leaseId,owner.Token);
                var clear=await Mutation(owner,new{event_id=Guid.NewGuid(),hero_id=hero,module_item_id=(string?)null,talisman_item_id=(string?)null});
                check(!clear.ContainsKey("module_item_id")&&!clear.ContainsKey("talisman_item_id"),"E02target/real serializer omission is explicit full-replacement empty-slot contract");
                var busy=await Call("POST","/v1/inventory/equip",owner.Token,clear);check(busy.StatusCode==409&&Codec.String(busy.Body,"code")=="activity_in_progress","E02target/CORRECTIVE prior runtime01 FAIL: omitted/null gear reaches busyguard409, not schema400");
                var finish=await Post(owner,"/v1/activity/finish",new{event_id=Guid.NewGuid(),lease_id=leaseId,segments=new[]{new{segment_id=Guid.NewGuid(),source="android.step_counter",boot_id="",phase="gap",gap_reason="MissingBaseline",start_utc_ms=-1,end_utc_ms=-1,measured_steps=0,unattributed_steps=0,checkpoints=Array.Empty<object>()}}});
                check(finish.StatusCode==200&&Codec.Long(finish.Body,"xp_delta")==0,"E02target/explicit missing baseline closes source0, no fake positive physical claim");
                var removed=await Post(owner,"/v1/inventory/equip",new{event_id=Guid.NewGuid(),hero_id=hero});check(removed.StatusCode==200,"E02target/after source closes omission clears both gear slots");
                var inventory=await Call("GET","/v1/inventory",owner.Token);check(inventory.Body["equipment"]![0]!["module_item_id"] is null&&inventory.Body["equipment"]![0]!["talisman_item_id"] is null,"E02target/empty slots persisted without removing owned gear items");
                var after=await Call("GET","/v1/expeditions/activity/"+leaseId,owner.Token);check(JsonNode.DeepEquals(before.Body,after.Body),"E02target/original activity snapshot unchanged after current gear removal");
                var rejectedReplay=await Call("POST","/v1/inventory/equip",owner.Token,clear);check(rejectedReplay.StatusCode==409&&JsonNode.DeepEquals(busy.Body,rejectedReplay.Body),"E02target/rejected1.3 command retains exact saved rejection after state becomes eligible");
                var decor=(await Call("GET","/v1/decor/catalog",owner.Token)).Body["items"]!.AsArray().Where(n=>n!["price_sparks"]!.GetValue<int>()==30).Take(2).ToArray();
                var first=await Mutation(owner,new{event_id=Guid.NewGuid(),item_id=decor[0]!["item_id"]!.GetValue<string>()});var second=(JsonObject)first.DeepClone();second["command_id"]=Guid.NewGuid().ToString();second["event_id"]=Guid.NewGuid().ToString();second["item_id"]=decor[1]!["item_id"]!.GetValue<string>();
                var bought=await Task.WhenAll(Call("POST","/v1/decor/purchases",owner.Token,first),Call("POST","/v1/decor/purchases",owner.Token,second));check(bought.Count(r=>r.StatusCode==200)==1&&bought.Count(r=>r.StatusCode==409)==1,"E02target/actualPG concurrent lastfunds purchase: one30 grant, one rejected");
                var wallet=await Call("GET","/v1/profile",owner.Token);check(Codec.Long(wallet.Body,"sparks")==22,"E02target/actualPG wallet52-30=22 nonnegative, no seeded money");
                int winner=bought[0].StatusCode==200?0:1;string lost=decor[1-winner]!["item_id"]!.GetValue<string>();var insufficient=await Post(owner,"/v1/decor/purchases",new{event_id=Guid.NewGuid(),item_id=lost});check(insufficient.StatusCode==409&&Codec.String(insufficient.Body,"code")=="insufficient_sparks","E02target/freshrevision insufficient actual wallet rejected without debit");
                var original=winner==0?first:second;var retries=await Task.WhenAll(Enumerable.Range(0,4).Select(_=>Call("POST","/v1/decor/purchases",owner.Token,(JsonObject)original.DeepClone())));check(retries.All(r=>r.StatusCode==200&&JsonNode.DeepEquals(r.Body,bought[winner].Body)),"E02target/actualPG concurrent purchase retries one exact original receipt");
                var wrongSlot=await Post(owner,"/v1/inventory/equip",new{event_id=Guid.NewGuid(),hero_id=hero,module_item_id=talisman,talisman_item_id=module});check(wrongSlot.StatusCode==400&&Codec.String(wrongSlot.Body,"code")=="equipment_slot_incompatible","E02target/owned item still cannot occupy incompatible typed slot");
                await Login(other);var cross=await Call("GET","/v1/expeditions/activity/"+leaseId,other.Token);check(cross.StatusCode==404,"E02target/foreign actor cannot read owned activity equipment snapshot");
                var forbidden=await Post(other,"/v1/headquarters/decor/place",new{event_id=Guid.NewGuid(),item_id=decor[winner]!["item_id"]!.GetValue<string>(),placement=decor[winner]!["placement"]!.GetValue<string>()});check(forbidden.StatusCode==403,"E02target/another profile cannot place owned static-catalog item without possession");
                var unknown=await Post(owner,"/v1/activity/start",new{device_key=owner.Fingerprint,region_id="unknown_region",capability="android.step_counter.ready"});check(unknown.StatusCode==400,"E02target/new activity rejects unknown region instead of fabricating runtime mapping");
                var caps=await Call("GET","/v1/capabilities");check(caps.Body["modes"]!.AsArray().Count==3&&!caps.Body["real_users_enabled"]!.GetValue<bool>(),"E02target/existing two online arenas+co-op advertisement and external gate preserved");
                // A separate own E01-shaped negative migration, not any foreign or retained owner data.
                using var legacyActor=new FixtureIdentity();await using var oldMemory=new MemoryStore();var legacy=Engine(oldMemory,false);await legacy.Initialize();await FoundationChecks.Login(legacy,legacyActor);
                await new E02SourceChecks(root,check).SourceWalk(legacy,clock,legacyActor,500,region:"legacy_unknown_region");byte[] backup=await oldMemory.Backup();
                await using var migration=await PostgresStore.Open(Options(Db+"_migration02"));await migration.RestoreAdditive(backup);await Engine(migration).Initialize();
                check(await migration.Read(w=>w.Profiles[legacyActor.Profile].Expedition!.TotalWeightedProgress)==0&&await migration.Read(w=>w.Profiles[legacyActor.Profile].Expedition!.Sources.Values.Count(s=>!s.Mapped))==1&&await migration.Read(w=>w.Profiles[legacyActor.Profile].Sparks)==5,"E02target/actualPG unknown legacy region quarantined, oldwallet5 kept, no guessed expedition progress");
            }
            finally{using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(45));try{await app.StopAsync(stop.Token);Console.WriteLine("E02_TARGET_API_STOP_COMPLETE");}catch{lifecycleUnknown=true;throw;}}
        }
        finally{if(!lifecycleUnknown)await Pg("stop");http.Dispose();check(!lifecycleUnknown&&!Listening(18202)&&!Listening(18203),"E02target/own API+PG closed, original failed receipts and all DBs retained");}
    }
}
