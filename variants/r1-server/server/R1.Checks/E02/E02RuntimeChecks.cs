using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
using Dvoroviki.R1;
using Npgsql;

namespace Dvoroviki.R1.Checks;

public sealed partial class E02RuntimeChecks(string root,Action<bool,string> check)
{
    private const string Data="X:/Workspace/BuildTools/builds/dv-r1-server-20261022-e02/pgdata";
    private const string Db="dv_r1_20261022_e02";
    private readonly HttpClient http=new(){BaseAddress=new Uri("http://127.0.0.1:18202"),Timeout=TimeSpan.FromSeconds(30)};
    private readonly FixtureClock clock=new(new DateTimeOffset(2026,10,22,1,0,0,TimeSpan.Zero));
    private readonly WireContract wire=new(Path.Combine(root,"server/R1/Contracts"));
    private readonly ContentCatalogue content=new(Path.Combine(root,"server/R1/Inputs/Content-039d2771/content/r1-v001"));
    private bool lifecycleUnknown;
    private static PostgresOptions Options(string database)=>new("127.0.0.1",18203,database,"dv_r1_fixture",null,"R1-SERVER-20261022-E02");
    private R1Engine Engine(IR1Store store,bool expeditions=true)=>new(store,clock,R1Policy.Approved(expeditions),wire,content,R1Balance.Load(Path.Combine(root,"data/balance.json")));
    private async Task<ApiReply> Call(string method,string path,string? token=null,JsonObject? body=null)
    {
        await Task.Delay(5); // Deliberately light operational journey, not a load/performance run alongside F02.
        using var request=new HttpRequestMessage(new HttpMethod(method),path);if(token is not null)request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",token);
        if(body is not null)request.Content=new StringContent(body.ToJsonString(Codec.Json),Encoding.UTF8,"application/json");
        using var response=await http.SendAsync(request);return new((int)response.StatusCode,StrictJson.Parse(await response.Content.ReadAsByteArrayAsync()));
    }
    private async Task Login(FixtureIdentity p,string purpose="profile_login")
    {
        var challenge=await Call("POST","/v1/auth/challenges",body:Codec.Obj(new{public_key_spki_base64=p.PublicKey,client_nonce=AuthCrypto.NewSecret(),purpose,profile_key=p.Profile==Guid.Empty?(Guid?)null:p.Profile}));if(challenge.StatusCode!=200)throw new InvalidOperationException("E02HTTPchallenge status="+challenge.StatusCode);
        var session=await Call("POST","/v1/auth/sessions",body:Codec.Obj(new{challenge_id=Codec.String(challenge.Body,"challenge_id"),signature_base64=p.Sign(Codec.String(challenge.Body,"signing_text"))}));if(session.StatusCode!=200)throw new InvalidOperationException("E02HTTPsession status="+session.StatusCode);
        p.Token=Codec.String(session.Body,"access_token");p.Profile=Codec.Id(session.Body,"profile_key");
    }
    private async Task<JsonObject> Mutation(FixtureIdentity p,object data)
    {
        var profile=await Call("GET","/v1/profile",p.Token);if(profile.StatusCode!=200)throw new InvalidOperationException("E02HTTPprofile status="+profile.StatusCode);var body=Codec.Obj(data);body["command_id"]=Guid.NewGuid().ToString("D");body["expected_revision"]=Codec.Long(profile.Body,"revision");return body;
    }
    private async Task<ApiReply> Post(FixtureIdentity p,string path,object data)=>await Call("POST",path,p.Token,await Mutation(p,data));
    private async Task<ApiReply> Walk(FixtureIdentity p,string region,int steps,int day)
    {
        await Login(p);var lease=await Post(p,"/v1/activity/start",new{device_key=p.Fingerprint,region_id=region,capability="android.step_counter.ready"});if(lease.StatusCode!=200)throw new InvalidOperationException("E02HTTPlease "+lease.Body["code"]);
        long start=clock.GetUtcNow().ToUnixTimeMilliseconds(),ns=1_000_000_000L+day*86_400_000_000_000L;
        if(day==1)
        {
            var snapshot=await Call("GET","/v1/expeditions/activity/"+Codec.String(lease.Body,"lease_id"),p.Token);check(snapshot.StatusCode==200&&Codec.String(snapshot.Body,"loadout_binding_state")=="bound"&&snapshot.Body["heroes"]!.AsArray().Count==1,"E02runtime/actualHTTP immutable gear source snapshot bound before activity");
            string hero=Codec.String(snapshot.Body["heroes"]![0]!.AsObject(),"hero_id");var blocked=await Post(p,"/v1/inventory/equip",new{event_id=Guid.NewGuid(),hero_id=hero,module_item_id=(string?)null,talisman_item_id=(string?)null});check(blocked.StatusCode==409&&Codec.String(blocked.Body,"code")=="activity_in_progress","E02runtime/gear cannot rewrite an in-flight bound activity");
        }
        await Post(p,"/v1/profile/care",new{event_id=Guid.NewGuid(),action="feed"});clock.Advance(TimeSpan.FromHours(1));await Login(p);
        var finish=Codec.Obj(new{command_id=Guid.NewGuid(),expected_revision=Codec.Long(lease.Body,"revision"),event_id=Guid.NewGuid(),lease_id=Codec.Id(lease.Body,"lease_id"),segments=new[]{new{segment_id=Guid.NewGuid(),source="android.step_counter",boot_id="android-boot-count:77",phase="measured",gap_reason="None",start_utc_ms=start,end_utc_ms=start+3600000,measured_steps=steps,unattributed_steps=0,checkpoints=new[]{new{counter=1000L+day*9000,event_elapsed_nanos=ns,observed_elapsed_nanos=ns,observed_utc_ms=start},new{counter=1000L+day*9000+steps,event_elapsed_nanos=ns+3_600_000_000_000L,observed_elapsed_nanos=ns+3_600_000_000_000L,observed_utc_ms=start+3600000}}}}});
        var receipt=await Call("POST","/v1/activity/finish",p.Token,finish);if(receipt.StatusCode!=200)throw new InvalidOperationException("E02HTTPfinish "+receipt.Body["code"]);
        var retry=await Call("POST","/v1/activity/finish",p.Token,finish);check(JsonNode.DeepEquals(receipt.Body,retry.Body),"E02runtime/offline-shaped finish after care/newsession exact retry day"+day+" SYNTHETIC intervals, not phone evidence");return receipt;
    }
    public async Task Run()
    {
        if(Environment.ProcessorCount>2)throw new InvalidOperationException("E02 requires CPU<=2 before effects");
        using(var port=new TcpListener(IPAddress.Loopback,18202)){port.Start();port.Stop();}
        E02ResourceLedger.Claim(root,"session");using var owner=new FixtureIdentity();using var sibling=new FixtureIdentity();byte[] snapshot=[];string oldReceiptBytes="";Guid oldReceipt=Guid.Empty;JsonObject? durableRequest=null,durableReply=null;string durableToken="";
        try
        {
            // Explicit own synthetic E01-shaped migration input, never an installed-owner or retained E01 database.
            byte[] legacyBackup;
            await using(var memory=new MemoryStore())
            {
                var legacy=Engine(memory,false);await legacy.Initialize();await FoundationChecks.Login(legacy,owner);await FoundationChecks.Login(legacy,sibling);
                var first=await new E02SourceChecks(root,check).SourceWalk(legacy,clock,owner,500);oldReceipt=Codec.Id(first.Body,"receipt_id");oldReceiptBytes=first.Body.ToJsonString(Codec.Json);legacyBackup=await memory.Backup();
            }
            await using(var store=await PostgresStore.Open(Options(Db)))
            {
                await store.RestoreAdditive(legacyBackup);var engine=Engine(store);await engine.Initialize();E02ResourceLedger.Claim(root,"api");await using var app=R1Host.Build(engine,Path.Combine(root,"server/R1"),18202);await app.StartAsync();
                try
                {
                    await Login(owner);await Login(sibling);var old=await Call("GET","/v1/receipts/"+oldReceipt,owner.Token);check(old.StatusCode==200&&old.Body.ToJsonString(Codec.Json)==oldReceiptBytes,"E02runtime/fresh ownPG migration preserves exact old1.3receipt bytes/identity/rewards");
                    var state=await Call("GET","/v1/expeditions",owner.Token);check(Codec.Long(state.Body,"total_weighted_progress")==500,"E02runtime/accepted E01-shaped source migrated once without repricing");
                    var mapping=await Call("GET","/v1/expeditions/catalogue",owner.Token);wire.Validate("E02Mapping",mapping.Body);var regions=mapping.Body["regions"]!.AsArray();var nodes=mapping.Body["nodes"]!.AsArray();string module=Codec.String(mapping.Body["equipment_examples"]!.AsObject(),"module_item_id"),talisman=Codec.String(mapping.Body["equipment_examples"]!.AsObject(),"talisman_item_id");
                    for(int day=0;day<12;day++)
                    {
                        if(day>0)clock.Advance(TimeSpan.FromHours(23));var walked=await Walk(owner,regions[Math.Min(day,2)]!["key"]!.GetValue<string>(),day==0?8500:9000,day);
                        check(Codec.Long(walked.Body,"expedition_delta")== (day==0?4750:5250),"E02runtime/actualHTTP+PG canonical weighted delta day"+day);
                        if(day<3)foreach(var node in nodes.Where(n=>n!["region_id"]!.GetValue<string>()==regions[day]!["id"]!.GetValue<string>()).OrderBy(n=>n!["node_order"]!.GetValue<int>()))
                        {
                            string id=node!["node_id"]!.GetValue<string>(),eventId=node["runtime_event_id"]!.GetValue<string>();var open=await Post(owner,"/v1/expeditions/nodes/"+id+"/open",new{});if(open.StatusCode!=200)throw new InvalidOperationException("E02HTTPnode open "+open.Body["code"]);
                            var resolve=await Mutation(owner,new{event_id=Guid.NewGuid(),reply_order=day%2+1});var answer=await Call("POST","/v1/expeditions/events/"+eventId+"/resolve",owner.Token,resolve);
                            check(answer.StatusCode==200&&Codec.Long(answer.Body,"xp_delta")==0&&Codec.Long(answer.Body,"sparks_delta")==0&&answer.Body["operation"]!["finds"]!.AsArray().Count==(node["node_order"]!.GetValue<int>()==4?2:1),"E02runtime/realnode/find no extraXP/Sparks region"+day+" order"+node["node_order"]);
                            var repeated=await Task.WhenAll(Enumerable.Range(0,4).Select(_=>Call("POST","/v1/expeditions/events/"+eventId+"/resolve",owner.Token,(JsonObject)resolve.DeepClone())));check(repeated.All(r=>JsonNode.DeepEquals(answer.Body,r.Body)),"E02runtime/concurrent nativePG node retry exactly once");
                        }
                        if(day==0)
                        {
                            var profile=await Call("GET","/v1/profile",owner.Token);string hero=profile.Body["heroes"]![0]!["hero_id"]!.GetValue<string>();var equipped=await Post(owner,"/v1/inventory/equip",new{event_id=Guid.NewGuid(),hero_id=hero,module_item_id=module,talisman_item_id=talisman});check(equipped.StatusCode==200,"E02runtime/actual earned powerless module+talisman equipped");
                        }
                    }
                    var final=await Call("GET","/v1/expeditions",owner.Token);check(Codec.Long(final.Body,"total_weighted_progress")==63000&&final.Body["regions"]!.AsArray().All(r=>r!["state"]!.GetValue<string>()=="completed"),"E02runtime/all3regions12nodes complete with conserved cumulative progress");
                    var decor=await Call("GET","/v1/decor/catalog",owner.Token);
                    foreach(var item in decor.Body["items"]!.AsArray())
                    {
                        string id=item!["item_id"]!.GetValue<string>();var buy=await Post(owner,"/v1/decor/purchases",new{event_id=Guid.NewGuid(),item_id=id});check(buy.StatusCode==200,"E02runtime/permanent actualPG decor purchase "+item["source_catalog_id"]);
                        var placed=await Post(owner,"/v1/headquarters/decor/place",new{event_id=Guid.NewGuid(),item_id=id,placement=item["placement"]!.GetValue<string>()});if(placed.StatusCode!=200)throw new InvalidOperationException("E02HTTPplacement failed");
                    }
                    var wallet=await Call("GET","/v1/profile",owner.Token);var inventory=await Call("GET","/v1/inventory",owner.Token);var room=await Call("GET","/v1/headquarters/decor",owner.Token);
                    check(Codec.Long(wallet.Body,"sparks")==24&&inventory.Body["item_ids"]!.AsArray().Count==22&&room.Body["placements"]!.AsArray().Count==12,"E02runtime/624earned-600spent=24;22uniqueitems/12compatible placements, no seededwallet");
                    string removeId=decor.Body["items"]![0]!["item_id"]!.GetValue<string>();durableRequest=await Mutation(owner,new{event_id=Guid.NewGuid(),item_id=removeId});bool armed=true,lost=false;
                    await using(var faulty=await PostgresStore.Open(Options(Db),point=>{if(point=="after_commit"&&armed){armed=false;throw new IOException("E02 controlled lost completion after commit");}}))
                    {try{await Engine(faulty).Request("POST","/v1/headquarters/decor/remove",owner.Token,durableRequest);}catch(IOException){lost=true;Console.WriteLine("E02_EXPECTED_POSTCOMMIT_UNKNOWN retained; SAME command reconciliation, no new business event");}}
                    var reconciliation=await Call("POST","/v1/headquarters/decor/remove",owner.Token,durableRequest);durableReply=reconciliation.Body;durableToken=owner.Token;check(lost&&reconciliation.StatusCode==200,"E02runtime/PG committed operation with lostcompletion reconciles exact immutable receipt over HTTP");
                    snapshot=await store.Backup();await using var restored=await PostgresStore.Open(Options(Db+"_restore01"));await restored.RestoreAdditive(snapshot);
                    check(await restored.Read(w=>w.Profiles[owner.Profile].Inventory.Count)==22&&await restored.Read(w=>w.Profiles[owner.Profile].Expedition!.Nodes.Count)==12&&await restored.Read(w=>w.Sessions.Values.All(s=>s.Revoked)),"E02runtime/fresh own sibling restore preserves12nodes/22items and revokes bearers");
                    await CheckMirrors(Db,owner.Profile,12,22,12);
                }
                finally{using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(45));try{await app.StopAsync(stop.Token);Console.WriteLine("E02_API_STOP_COMPLETE cycle1");}catch{lifecycleUnknown=true;throw;}}
            }
            await Pg("restart");E02ResourceLedger.Claim(root,"api");
            await using(var store=await PostgresStore.Open(Options(Db)))
            {
                var engine=Engine(store);await engine.Initialize();await using var app=R1Host.Build(engine,Path.Combine(root,"server/R1"),18202);await app.StartAsync();
                try
                {
                    var replay=await Call("POST","/v1/headquarters/decor/remove",durableToken,durableRequest);check(replay.StatusCode==200&&JsonNode.DeepEquals(replay.Body,durableReply),"E02runtime/native PG+API restart preserves exact operation command/outbox outcome");
                    var stable=await Call("GET","/v1/receipts/"+oldReceipt,durableToken);check(stable.Body.ToJsonString(Codec.Json)==oldReceiptBytes,"E02runtime/old receipt bytes unchanged after new nodes/purchases/restart");
                    await Login(owner,"account_manage");var deleted=await Call("DELETE","/v1/profile",owner.Token,new JsonObject());byte[] fences=await GuardedRestore.ExportFences(store);
                    await using var fresh=await PostgresStore.Open(Options(Db+"_restore02"));await GuardedRestore.Restore(fresh,snapshot,fences);
                    check(deleted.StatusCode==200&&!await fresh.Read(w=>w.Profiles.ContainsKey(owner.Profile))&&await fresh.Read(w=>w.Profiles.ContainsKey(sibling.Profile)),"E02runtime/latest sameorigin deletion fence prevents expedition/inventory resurrection, keeps sibling");
                    await CheckMirrors(Db,owner.Profile,0,0,0);check((await Call("GET","/v1/inventory",durableToken)).StatusCode==401,"E02runtime/deleted oldtoken cannot read inventory or recreate identity");
                }
                finally{using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(45));try{await app.StopAsync(stop.Token);Console.WriteLine("E02_API_STOP_COMPLETE cycle2");}catch{lifecycleUnknown=true;throw;}}
            }
        }
        finally{if(!lifecycleUnknown)await Pg("stop");http.Dispose();check(!lifecycleUnknown&&!Listening(18202)&&!Listening(18203),"E02runtime/own listeners closed; data/failures retained; no oldports operated");}
    }
    private async Task CheckMirrors(string database,Guid profile,int nodes,int inventory,int purchases)
    {
        await using var connection=new NpgsqlConnection("Host=127.0.0.1;Port=18203;Database="+database+";Username=dv_r1_fixture;Pooling=false");await connection.OpenAsync();
        foreach(var item in new[]{(Table:"r1_expedition_nodes",Expected:nodes),(Table:"r1_inventory_items",Expected:inventory),(Table:"r1_decor_purchases",Expected:purchases)})
        {await using var command=new NpgsqlCommand("SELECT count(*) FROM "+item.Table+" WHERE profile_id=$1",connection);command.Parameters.AddWithValue(profile);check((long)(await command.ExecuteScalarAsync()??-1L)==item.Expected,"E02runtime/normalized "+item.Table+" count="+item.Expected);}
    }
    private static bool Listening(int port)
    {using var socket=new TcpClient();try{socket.Connect(IPAddress.Loopback,port);return true;}catch(SocketException){return false;}}
    private async Task Pg(string action)
    {
        const string binary="X:/Program Files/PostgreSQL/17/bin/pg_ctl.exe";if(!Directory.Exists(Data)||Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(binary))).ToLowerInvariant()!="fc644446b0236e623e3e6fe2699446259efb8e61bd9aba838d6394a2be6987b8")throw new InvalidOperationException("E02 ownPG pin/path drift");
        if(action=="restart")E02ResourceLedger.Claim(root,"pg");var info=new ProcessStartInfo(binary){UseShellExecute=false,CreateNoWindow=true};foreach(string arg in new[]{action,"-D",Data,"-m","fast","-w","-t","90"})info.ArgumentList.Add(arg);
        if(action=="restart"){info.ArgumentList.Add("-o");info.ArgumentList.Add("-h 127.0.0.1 -p 18203");info.ArgumentList.Add("-l");info.ArgumentList.Add(Path.Combine(root,"builds/DV-R1-SERVER/E02/pg-restart01.log"));}
        using var process=Process.Start(info)??throw new InvalidOperationException("Own E02 PG control not started");using var wait=new CancellationTokenSource(TimeSpan.FromSeconds(120));try{await process.WaitForExitAsync(wait.Token);}catch{lifecycleUnknown=true;throw;}
        Console.WriteLine("E02_PG_"+action.ToUpperInvariant()+" wait_receipt=true exit="+process.ExitCode);if(process.ExitCode!=0)throw new InvalidOperationException("Known failed E02 PG control; no defaultport/fallback/retry");
    }
}
