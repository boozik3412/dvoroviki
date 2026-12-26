using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Dvoroviki.R1;
using Npgsql;

namespace Dvoroviki.R1.Checks;

public sealed partial class E01RuntimeChecks(string root,Action<bool,string> check)
{
    private const string Data="X:/Workspace/BuildTools/builds/dv-r1-server-20261021-e01/pgdata";
    private const string Db="dv_r1_20261021_e01";
    private readonly HttpClient http=new(){BaseAddress=new Uri("http://127.0.0.1:18197"),Timeout=TimeSpan.FromSeconds(30)};
    private readonly WireContract wire=new(Path.Combine(root,"server/R1/Contracts"));
    private readonly ContentCatalogue content=new(Path.Combine(root,"server/R1/Inputs/Content-039d2771/content/r1-v001"));
    private readonly Dvoroviki.Progression.BalanceRules balance=R1Balance.Load(Path.Combine(root,"data/balance.json"));
    private static PostgresOptions Options(string db)=>new("127.0.0.1",18198,db,"dv_r1_fixture",null,"R1-SERVER-20261021-E01");
    private sealed class OffsetClock:TimeProvider
    {private long offset;public override DateTimeOffset GetUtcNow()=>DateTimeOffset.UtcNow.AddTicks(Interlocked.Read(ref offset));public void Advance(TimeSpan amount)=>Interlocked.Add(ref offset,amount.Ticks);}
    private async Task<ApiReply> Call(string method,string path,string? token=null,JsonObject? body=null)
    {
        using var request=new HttpRequestMessage(new HttpMethod(method),path);if(token is not null)request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",token);
        if(body is not null)request.Content=new StringContent(body.ToJsonString(Codec.Json),Encoding.UTF8,"application/json");
        using var response=await http.SendAsync(request);return new ApiReply((int)response.StatusCode,StrictJson.Parse(await response.Content.ReadAsByteArrayAsync()));
    }
    private async Task Login(FixtureIdentity identity,string purpose="profile_login",Guid? profile=null)
    {
        var challenge=await Call("POST","/v1/auth/challenges",body:Codec.Obj(new{public_key_spki_base64=identity.PublicKey,client_nonce=AuthCrypto.NewSecret(),purpose,profile_key=profile}));
        if(challenge.StatusCode!=200)throw new InvalidOperationException("E01challenge status="+challenge.StatusCode);
        var result=await Call("POST","/v1/auth/sessions",body:Codec.Obj(new{challenge_id=Codec.String(challenge.Body,"challenge_id"),signature_base64=identity.Sign(Codec.String(challenge.Body,"signing_text"))}));
        if(result.StatusCode!=200)throw new InvalidOperationException("E01login status="+result.StatusCode);identity.Token=Codec.String(result.Body,"access_token");identity.Profile=Codec.Id(result.Body,"profile_key");
    }
    private async Task<JsonObject> Mutation(FixtureIdentity identity,object fields)
    {var p=await Call("GET","/v1/profile",identity.Token);if(p.StatusCode!=200)throw new InvalidOperationException("E01profile status="+p.StatusCode);var b=Codec.Obj(fields);b["command_id"]=Guid.NewGuid().ToString("D");b["expected_revision"]=Codec.Long(p.Body,"revision");return b;}
    private async Task<Peer> Connect(FixtureIdentity identity,Guid match,List<Peer> cleanup)
    {
        var ticket=await Call("POST","/v1/matches/"+match+"/connect-ticket",identity.Token,new JsonObject());if(ticket.StatusCode!=200)throw new InvalidOperationException("E01connectticket failed");
        var peer=new Peer(identity,match,wire);cleanup.Add(peer);await peer.Open(Codec.String(ticket.Body,"connect_ticket"));return peer;
    }
    private async Task<JsonObject> Send(Peer peer,string action,JsonObject payload)
    {
        for(int attempt=0;attempt<4;attempt++)
        {
            var snapshot=await Call("GET","/v1/matches/"+peer.Match,peer.Identity.Token);if(snapshot.StatusCode!=200)throw new InvalidOperationException("E01snapshot status="+snapshot.StatusCode);
            var result=await peer.Command(Codec.Obj(new{type="command",contract_version=Codec.ContractVersion,match_id=peer.Match,command_id=Guid.NewGuid(),expected_revision=Codec.Long(snapshot.Body,"revision"),action,payload}));
            if(result["accepted"]!.GetValue<bool>()||result["error"]?["code"]?.GetValue<string>()!="stale_revision")return result;
        }
        throw new InvalidOperationException("E01command repeatedly stale; no hidden new fixture retry");
    }
    private async Task<(Guid Id,List<Peer> Peers)> Room(FixtureIdentity[] people,string mode,List<Peer> cleanup,bool ready=true)
    {
        Guid match=Guid.Empty;string? room=null;string version=wire.Document["rules"]![mode]!["version"]!.GetValue<string>();
        foreach(var person in people)
        {
            var joined=await Call("POST","/v1/matches",person.Token,await Mutation(person,new{mode,participants=people.Length,rules_version=version,room_code=room}));
            if(joined.StatusCode!=200)throw new InvalidOperationException("E01join status="+joined.StatusCode+" code="+joined.Body["code"]);match=Codec.Id(joined.Body,"match_id");room=Codec.String(joined.Body,"room_code");
        }
        List<Peer> peers=[];foreach(var person in people)peers.Add(await Connect(person,match,cleanup));
        if(ready)foreach(var p in peers){var accepted=await Send(p,"ready",new JsonObject());if(!accepted["accepted"]!.GetValue<bool>())throw new InvalidOperationException("E01ready "+accepted["error"]?["code"]);}
        return(match,peers);
    }
    private static AutomaticsBlueprint Program(bool shield)=>new(){Modules=shield?["move","impulse","shield"]:["move","impulse"],Cards=shield?[new(){Action="shield"},new(){Action="impulse"}]:[new(){Condition="enemy_within2",Action="impulse"},new(){Action="move"}]};
    private static bool Listening(int port)
    {using var client=new TcpClient();try{client.Connect(IPAddress.Loopback,port);return true;}catch(SocketException){return false;}}
    public async Task Run()
    {
        if(DateTimeOffset.UtcNow>=new DateTimeOffset(2026,10,24,23,59,0,TimeSpan.Zero))throw new InvalidOperationException("E01 expired");
        using(var free=new TcpListener(IPAddress.Loopback,18197)){free.Start();free.Stop();}
        E01RuntimeLedger.Claim(root,"session");E01RuntimeLedger.Claim(root,"api");
        List<FixtureIdentity> people=[];List<Peer> cleanup=[];var clock=new OffsetClock();byte[]? snapshot=null;JsonObject? durableRequest=null,durableReceipt=null;string? durableToken=null;Guid durableProfile=Guid.Empty;
        Console.WriteLine("E01_API_START_BEGIN cycle=1 endpoint=127.0.0.1:18197 PG18198 namespace=E01");
        try
        {
            await using(var store=await PostgresStore.Open(Options(Db)))
            {
                var engine=new R1Engine(store,clock,R1Policy.Approved(),wire,content,balance);await engine.Initialize();await engine.RecoverConnections();
                await using var app=R1Host.Build(engine,Path.Combine(root,"server/R1"),18197);await app.StartAsync();
                try
                {
                    var health=await Call("GET","/health/live");check(health.StatusCode==200,"E01runtime/own18197 actualHTTP listener");
                    var caps=await Call("GET","/v1/capabilities");wire.Validate("Capabilities",caps.Body);check(caps.Body["modes"]!.AsArray().Count==3,"E01runtime/active twoarenas+cooperative capabilities, no proposed mode gate");
                    for(int n=0;n<84;n++){var person=new FixtureIdentity();people.Add(person);await Login(person);}
                    var a=people[0];durableToken=a.Token;durableProfile=a.Profile;
                    var membership=await Call("POST","/v1/memberships",a.Token,await Mutation(a,new{scope="country",locality_id="ru"}));check(membership.StatusCode==200,"E01runtime/own source membership recorded");
                    var chalk=await Room(people.Take(2).ToArray(),"chalk",cleanup);var view=await Call("GET","/v1/matches/"+chalk.Id,a.Token);int starter=view.Body["chalk"]!["current_seat"]!.GetValue<int>();
                    for(int column=0;column<4;column++){await Send(chalk.Peers[starter],"chalk.move",Codec.Obj(new{row=0,column}));if(column<3)await Send(chalk.Peers[1-starter],"chalk.move",Codec.Obj(new{row=4,column}));}
                    check(await store.Read(w=>w.Receipts.Values.Where(r=>r.SourceKey=="match:"+chalk.Id).Sum(r=>r.Xp))==30,"E01runtime/actual2socket Chalk settled realapproved30XP once");
                    var automatic=await Room(people.Take(2).ToArray(),"automatics",cleanup,false);
                    for(int n=0;n<2;n++)
                    {
                        var blueprint=Codec.Obj(Program(n==0));var program=await Send(automatic.Peers[n],"automatics.submit",Codec.Obj(new{rules_version=ApprovedRules.Automatics,blueprint,blueprint_sha256=Codec.CanonicalHash(blueprint)}));
                        check(program["accepted"]!.GetValue<bool>(),"E01runtime/typedfreeprogram accepted seat"+n);
                        var ready=await Send(automatic.Peers[n],"ready",new JsonObject());check(ready["accepted"]!.GetValue<bool>(),"E01runtime/sequential selfready before peer program supported seat"+n);
                    }
                    // Real wall-clock ticks run while 20 rooms/80 sockets are prepared and exercised.
                    var watch=Stopwatch.StartNew();List<List<Peer>> rooms=[];
                    for(int n=0;n<20;n++){var r=await Room(people.Skip(4+n*4).Take(4).ToArray(),"varezhka",cleanup);rooms.Add(r.Peers);}
                    List<double> endToEnd=[];int faults=0;
                    for(int p=0;p<4;p++)
                    {
                        var values=await Task.WhenAll(rooms.Select(async peers=>{var sw=Stopwatch.StartNew();var reply=await Send(peers[p],"support",Codec.Obj(new{preset="good_luck"}));return(Ms:sw.Elapsed.TotalMilliseconds,Ok:reply["accepted"]!.GetValue<bool>());}));endToEnd.AddRange(values.Select(v=>v.Ms));faults+=values.Count(v=>!v.Ok);
                    }
                    endToEnd.Sort();Console.WriteLine("E01_LOAD "+Codec.Obj(new{rooms=20,sockets=80,samples=endToEnd.Count,failures=faults,end_to_end_p50_ms=endToEnd[40],end_to_end_p95_ms=endToEnd[75],end_to_end_max_ms=endToEnd[^1],definition="HTTP current-revision fetch plus WS ACK, real wallclock; no productioncapacityclaim"}).ToJsonString());
                    check(faults==0&&rooms.SelectMany(r=>r).Count(p=>p.Opened)==80,"E01runtime/20rooms80actualsockets80commands no transportfailure");
                    while(await store.Read(w=>w.Matches[automatic.Id].State)!="settled")
                    {if(watch.Elapsed>TimeSpan.FromSeconds(60))throw new InvalidOperationException("E01real30secondAutomatics result deadline");await Task.Delay(100);}
                    var autoResult=await Call("GET","/v1/matches/"+automatic.Id+"/result",people[1].Token);var replay=await Call("GET","/v1/matches/"+automatic.Id+"/replay",a.Token);
                    check(autoResult.StatusCode==200&&Codec.String(autoResult.Body["result"]!.AsObject(),"outcome")=="win"&&replay.Body["ticks"]!.AsArray().Count==60,"E01runtime/real30second simultaneoushumanprogram battle+serverreplay actualHTTP");
                    double[] steps=engine.ServerStepMeasurements().Order().ToArray();Console.WriteLine("E01_SERVER_STEP "+Codec.Obj(new{samples=steps.Length,p50_ms=steps[steps.Length/2],p95_ms=steps[(int)Math.Ceiling(steps.Length*.95)-1],max_ms=steps[^1],definition="pure authoritative Automatics step CPU only; excludes persistence/lock/socket/endtoend"}).ToJsonString());
                    check(steps.Length==60,"E01runtime/serverstep latency measured separately from endtoend command latency");
                    foreach(var r in rooms)foreach(var peer in r)await peer.DisposeAsync();
                    // Finish one actual2socket cooperative room with controlled offset; not physical or real-user proof.
                    var coop=await Room(people.Take(2).ToArray(),"varezhka",cleanup);
                    for(int round=0;round<3;round++)
                    {
                        for(int step=0;step<6;step++)
                        {
                            var views=await Task.WhenAll(coop.Peers.Select(p=>Call("GET","/v1/matches/"+coop.Id,p.Identity.Token)));int observer=views[0].Body["varezhka"]!["observer_seat"]!.GetValue<int>(),executor=views[0].Body["varezhka"]!["executor_seat"]!.GetValue<int>();
                            check(views.Count(v=>v.Body.ContainsKey("private_clue"))==1,"E01runtime/private observer clue r"+round+"s"+step);
                            string direction=Codec.String(views[observer].Body["private_clue"]!.AsObject(),"direction");await Send(coop.Peers[observer],"varezhka.signal",Codec.Obj(new{direction}));await Send(coop.Peers[executor],"varezhka.choose",Codec.Obj(new{direction}));
                        }
                        clock.Advance(TimeSpan.FromSeconds(10));
                    }
                    check(await store.Read(w=>w.Receipts.Values.Where(r=>r.SourceKey=="match:"+coop.Id).Sum(r=>r.Xp))==60,"E01runtime/cooperativeactual2socket3crossings30XPeachcontributor");
                    var lease=await Call("POST","/v1/activity/start",a.Token,await Mutation(a,new{device_key=a.Fingerprint,region_id="chalk_quarters",capability="android.step_counter.ready"}));
                    long begin=clock.GetUtcNow().ToUnixTimeMilliseconds()+1000;await Call("POST","/v1/profile/care",a.Token,await Mutation(a,new{event_id=Guid.NewGuid(),action="feed"}));clock.Advance(TimeSpan.FromMinutes(3));
                    var finish=Codec.Obj(new{command_id=Guid.NewGuid(),expected_revision=Codec.Long(lease.Body,"revision"),event_id=Guid.NewGuid(),lease_id=Codec.Id(lease.Body,"lease_id"),segments=new[]{new{segment_id=Guid.NewGuid(),source="android.step_counter",boot_id="android-boot-count:41",phase="measured",gap_reason="None",start_utc_ms=begin,end_utc_ms=begin+120000,measured_steps=200,unattributed_steps=0,checkpoints=new[]{new{counter=500L,event_elapsed_nanos=1_000_000_000L,observed_elapsed_nanos=1_000_000_000L,observed_utc_ms=begin},new{counter=700L,event_elapsed_nanos=121_000_000_000L,observed_elapsed_nanos=121_000_000_000L,observed_utc_ms=begin+120000}}}}});
                    var activity=await Call("POST","/v1/activity/finish",a.Token,finish);var repeatedActivity=await Call("POST","/v1/activity/finish",a.Token,finish);
                    check(activity.StatusCode==200&&Codec.Long(activity.Body,"xp_delta")==20&&JsonNode.DeepEquals(activity.Body,repeatedActivity.Body),"E01runtime/actualHTTP+PG stale immutable finish after care reconciles200 SYNTHETIC measured steps once, not phone evidence");
                    var leaseStatus=await Call("GET","/v1/activity/leases/"+Codec.String(lease.Body,"lease_id"),a.Token);wire.Validate("LeaseStatus",leaseStatus.Body);check(Codec.String(leaseStatus.Body,"state")=="completed","E01runtime/private lease reconciliation status durable");
                    durableRequest=await Mutation(a,new{event_id=Guid.NewGuid(),action="feed"});bool armed=true,unknown=false;
                    await using(var faultStore=await PostgresStore.Open(Options(Db),point=>{if(point=="after_commit"&&armed){armed=false;throw new IOException("E01 controlled lost completion after confirmed commit");}}))
                    {
                        var faultEngine=new R1Engine(faultStore,clock,R1Policy.Approved(),wire,content,balance);
                        try{await faultEngine.Request("POST","/v1/profile/care",a.Token,durableRequest);}catch(IOException){unknown=true;Console.WriteLine("E01_EXPECTED_POSTCOMMIT_COMPLETION_UNKNOWN retained; reconciling SAME command, no new event");}
                    }
                    var granted=await Call("POST","/v1/profile/care",a.Token,durableRequest);durableReceipt=granted.Body;
                    check(unknown&&granted.StatusCode==200,"E01runtime/injected actualPG postcommit lost completion reconciled through HTTP same command journal");
                    var same=await Task.WhenAll(Enumerable.Range(0,8).Select(_=>Call("POST","/v1/profile/care",a.Token,(JsonObject)durableRequest.DeepClone())));check(same.All(r=>r.StatusCode==200&&JsonNode.DeepEquals(r.Body,durableReceipt)),"E01runtime/concurrent HTTP journal duplicate reconciles exactly once in PG");
                    foreach(var peer in cleanup)await peer.DisposeAsync();snapshot=await store.Backup();
                    await using var restored=await PostgresStore.Open(Options(Db+"_restore01"));await restored.RestoreAdditive(snapshot);
                    check(await restored.Read(w=>w.Receipts.Count)==await store.Read(w=>w.Receipts.Count)&&await restored.Read(w=>w.Scores.Count)==await store.Read(w=>w.Scores.Count),"E01runtime/freshowned sibling restore preserves receipts/approved scoreledger");
                    check(await restored.Read(w=>w.Sessions.Values.All(s=>s.Revoked)),"E01runtime/fresh restore revokes old bearer tokens");
                }
                finally{foreach(var peer in cleanup)await peer.DisposeAsync();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(45));await app.StopAsync(stop.Token);Console.WriteLine("E01_API_STOP_COMPLETE cycle=1");}
            }
            check(!Listening(18197),"E01runtime/API closed before exactowned PG restart");await Pg("restart");
            Console.WriteLine("E01_API_START_BEGIN cycle=2 endpoint=127.0.0.1:18197");
            E01RuntimeLedger.Claim(root,"api");
            await using(var store=await PostgresStore.Open(Options(Db)))
            {
                var engine=new R1Engine(store,clock,R1Policy.Approved(),wire,content,balance);await engine.Initialize();await engine.RecoverConnections();await using var app=R1Host.Build(engine,Path.Combine(root,"server/R1"),18197);await app.StartAsync();
                try
                {
                    var retry=await Call("POST","/v1/profile/care",durableToken,durableRequest);check(retry.StatusCode==200&&JsonNode.DeepEquals(retry.Body,durableReceipt),"E01runtime/native PG+API restart exact savedreceipt unchanged");
                    check((await Call("GET","/v1/outbox",durableToken)).Body["pending_receipts"]!.AsArray().Count>0,"E01runtime/durable pendingoutbox after native restart");
                    var owner=people[0];await Login(owner,"account_manage",durableProfile);var deleted=await Call("DELETE","/v1/profile",owner.Token,new JsonObject());byte[] fences=await GuardedRestore.ExportFences(store);
                    await using var fresh=await PostgresStore.Open(Options(Db+"_restore02"));await GuardedRestore.Restore(fresh,snapshot!,fences);
                    check(deleted.StatusCode==200&&!await fresh.Read(w=>w.Profiles.ContainsKey(durableProfile)),"E01runtime/latest sameorigin fences prevent oldbackup resurrection on FRESH sibling");
                    check((await Call("GET","/v1/profile",durableToken)).StatusCode==401,"E01runtime/deleted oldsession revoked and no state fallback");
                    await using var connection=new NpgsqlConnection("Host=127.0.0.1;Port=18198;Database=dv_r1_20261021_e01;Username=dv_r1_fixture;Pooling=false;IncludeErrorDetail=false");await connection.OpenAsync();await using var count=new NpgsqlCommand("SELECT count(*) FROM r1_scores_v2",connection);long normalized=(long)(await count.ExecuteScalarAsync()??-1L);
                    check(normalized==await store.Read(w=>(long)w.Scores.Count(s=>s.PolicyVersion==ApprovedRules.Scores)),"E01runtime/additive normalized unique scoremirror agrees with authoritative state after deletion");
                }
                finally{using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(45));await app.StopAsync(stop.Token);Console.WriteLine("E01_API_STOP_COMPLETE cycle=2");}
            }
        }
        finally
        {foreach(var peer in cleanup)await peer.DisposeAsync();await Pg("stop");foreach(var p in people)p.Dispose();http.Dispose();check(!Listening(18197)&&!Listening(18198),"E01runtime/exactown API+PG listeners closed; data/failed receipts retained");}
    }
    private async Task Pg(string action)
    {
        const string binary="X:/Program Files/PostgreSQL/17/bin/pg_ctl.exe";if(!Directory.Exists(Data)||Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(binary))).ToLowerInvariant()!="fc644446b0236e623e3e6fe2699446259efb8e61bd9aba838d6394a2be6987b8")throw new InvalidOperationException("E01ownedPGpin/path changed");
        if(action=="restart")E01RuntimeLedger.Claim(root,"pg");
        var info=new ProcessStartInfo(binary){UseShellExecute=false,CreateNoWindow=true};foreach(string arg in new[]{action,"-D",Data,"-m","fast","-w","-t","90"})info.ArgumentList.Add(arg);
        if(action=="restart"){info.ArgumentList.Add("-l");info.ArgumentList.Add(Path.Combine(root,"builds/DV-R1-SERVER/E01/pg-restart01.log"));}
        using var process=Process.Start(info)??throw new InvalidOperationException("E01PGcontrol not started");using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(120));await process.WaitForExitAsync(timeout.Token);Console.WriteLine("E01_PG_"+action.ToUpperInvariant()+" exit="+process.ExitCode);if(process.ExitCode!=0)throw new InvalidOperationException("E01PGcontrol failed; no foreignadoption or retry");
    }
    private sealed class Peer(FixtureIdentity identity,Guid match,WireContract wire):IAsyncDisposable
    {
        public FixtureIdentity Identity {get;}=identity;public Guid Match {get;}=match;private readonly ClientWebSocket socket=new();private readonly CancellationTokenSource stop=new();private Task reader=Task.CompletedTask;private bool disposed;
        private readonly ConcurrentDictionary<Guid,TaskCompletionSource<JsonObject>> replies=[];private readonly TaskCompletionSource first=new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool Opened=>socket.State==WebSocketState.Open;
        public async Task Open(string ticket)
        {socket.Options.AddSubProtocol("dvoroviki.r1.v1");await socket.ConnectAsync(new Uri("ws://127.0.0.1:18197/v1/ws"),stop.Token);await socket.SendAsync(JsonSerializer.SerializeToUtf8Bytes(Codec.Obj(new{type="connect",contract_version=Codec.ContractVersion,connect_ticket=ticket}),Codec.Json),WebSocketMessageType.Text,true,stop.Token);reader=Read();await first.Task.WaitAsync(TimeSpan.FromSeconds(20));}
        private async Task Read()
        {
            try
            {
                byte[] buffer=new byte[16384];while(!stop.IsCancellationRequested)
                {
                    using var bytes=new MemoryStream();WebSocketReceiveResult result;do{result=await socket.ReceiveAsync(buffer,stop.Token);if(result.MessageType==WebSocketMessageType.Close)throw new WebSocketException("closed");bytes.Write(buffer,0,result.Count);if(bytes.Length>65536)throw new InvalidOperationException("E01oversizedserverframe");}while(!result.EndOfMessage);
                    var body=StrictJson.Parse(bytes.ToArray());string type=Codec.String(body,"type");if(type=="snapshot"){wire.Validate("MatchSnapshot",body);first.TrySetResult();}
                    else{wire.Validate("MatchReply",body);if(replies.TryRemove(Codec.Id(body,"command_id"),out var reply))reply.TrySetResult(body);}
                }
            }
            catch(Exception e){first.TrySetException(e);foreach(var p in replies.Values)p.TrySetException(new InvalidOperationException("E01socket ended before ACK: "+e.GetType().Name));}
        }
        public async Task<JsonObject> Command(JsonObject body)
        {var result=new TaskCompletionSource<JsonObject>(TaskCreationOptions.RunContinuationsAsynchronously);replies[Codec.Id(body,"command_id")]=result;await socket.SendAsync(JsonSerializer.SerializeToUtf8Bytes(body,Codec.Json),WebSocketMessageType.Text,true,stop.Token);return await result.Task.WaitAsync(TimeSpan.FromSeconds(30));}
        public async ValueTask DisposeAsync(){if(disposed)return;disposed=true;stop.Cancel();socket.Abort();await reader;socket.Dispose();stop.Dispose();}
    }
}
