using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Dvoroviki.R1;
using Microsoft.AspNetCore.Builder;

namespace Dvoroviki.R1.Checks;

public sealed partial class RuntimeChecks(string root,int pgPort,string database,string restoreDatabase,string pgData,Action<bool,string> check)
{
    private readonly HttpClient http=new(){BaseAddress=new Uri("http://127.0.0.1:18190"),Timeout=TimeSpan.FromSeconds(15)};
    private readonly WireContract wire=new(Path.Combine(root,"server/R1/Contracts"));
    private readonly ContentCatalogue content=new(Path.Combine(root,"server/R1/Inputs/Content-039d2771/content/r1-v001"));
    private readonly Dvoroviki.Progression.BalanceRules balance=R1Balance.Load(Path.Combine(root,"data/balance.json"));
    private PostgresOptions Options(string db)=>new("127.0.0.1",pgPort,db,"dv_r1_fixture",null,"R1-SERVER-20261020-A01");
    private async Task<ApiReply> Request(string method,string path,string? token=null,JsonObject? body=null)
    {
        using var message=new HttpRequestMessage(new HttpMethod(method),path);
        if(token is not null)message.Headers.Authorization=new AuthenticationHeaderValue("Bearer",token);
        if(body is not null)message.Content=new StringContent(body.ToJsonString(Codec.Json),Encoding.UTF8,"application/json");
        using var response=await http.SendAsync(message);return new ApiReply((int)response.StatusCode,StrictJson.Parse(await response.Content.ReadAsByteArrayAsync()));
    }
    private async Task Login(FixtureIdentity identity,string purpose="profile_login",Guid? profile=null)
    {
        var challenge=await Request("POST","/v1/auth/challenges",body:Codec.Obj(new{public_key_spki_base64=identity.PublicKey,client_nonce=AuthCrypto.NewSecret(),purpose,profile_key=profile}));
        if(challenge.StatusCode!=200)throw new InvalidOperationException("HTTP challenge failed status="+challenge.StatusCode);
        var session=await Request("POST","/v1/auth/sessions",body:Codec.Obj(new{challenge_id=Codec.String(challenge.Body,"challenge_id"),signature_base64=identity.Sign(Codec.String(challenge.Body,"signing_text"))}));
        if(session.StatusCode!=200)throw new InvalidOperationException("HTTP session failed status="+session.StatusCode);
        identity.Token=Codec.String(session.Body,"access_token");identity.Profile=Codec.Id(session.Body,"profile_key");
    }
    private async Task<JsonObject> Mutation(FixtureIdentity identity,object fields)
    {
        var profile=await Request("GET","/v1/profile",identity.Token);if(profile.StatusCode!=200)throw new InvalidOperationException("HTTP profile failed status="+profile.StatusCode);
        var body=Codec.Obj(fields);body["command_id"]=Guid.NewGuid().ToString("D");body["expected_revision"]=Codec.Long(profile.Body,"revision");return body;
    }
    private async Task<NetPeer> Peer(FixtureIdentity identity,Guid match)
    {
        var result=await Request("POST","/v1/matches/"+match+"/connect-ticket",identity.Token,new JsonObject());
        if(result.StatusCode!=200)throw new InvalidOperationException("HTTP connect ticket failed status="+result.StatusCode);
        var peer=new NetPeer(identity,match,wire);try{await peer.Open(Codec.String(result.Body,"connect_ticket"));return peer;}catch{await peer.DisposeAsync();throw;}
    }
    private async Task<(Guid Id,NetPeer[] Peers)> Room(FixtureIdentity[] players,string mode,List<NetPeer> cleanup)
    {
        Guid id=Guid.Empty;string? code=null;
        foreach(var player in players)
        {
            var result=await Request("POST","/v1/matches",player.Token,await Mutation(player,new{mode,participants=players.Length,rules_version=mode=="chalk"?Dvoroviki.ChalkDuel.Game.RulesVersion:R1Engine.VarezhkaRules,room_code=code}));
            if(result.StatusCode!=200)throw new InvalidOperationException("HTTP join failed status="+result.StatusCode+" code="+result.Body["code"]);
            id=Codec.Id(result.Body,"match_id");code=Codec.String(result.Body,"room_code");
        }
        List<NetPeer> peers=[];foreach(var player in players){var peer=await Peer(player,id);peers.Add(peer);cleanup.Add(peer);}
        foreach(var peer in peers)
        {var ack=await Send(peer,"ready",new JsonObject());if(!ack["accepted"]!.GetValue<bool>())throw new InvalidOperationException("Network ready rejected");}
        return(id,peers.ToArray());
    }
    private async Task<JsonObject> Send(NetPeer peer,string action,JsonObject payload)
    {
        var snapshot=await Request("GET","/v1/matches/"+peer.Match,peer.Identity.Token);
        if(snapshot.StatusCode!=200)throw new InvalidOperationException("Network snapshot failed");
        return await peer.Command(Codec.Obj(new{type="command",contract_version=Codec.ContractVersion,match_id=peer.Match,command_id=Guid.NewGuid(),expected_revision=Codec.Long(snapshot.Body,"revision"),action,payload}));
    }
    public async Task Run()
    {
        if(pgPort!=18191||!database.StartsWith("dv_r1_20261020_",StringComparison.Ordinal)||!restoreDatabase.StartsWith("dv_r1_20261020_",StringComparison.Ordinal))throw new InvalidOperationException("Exact owned local fixture targets required");
        string expected=Path.GetFullPath(Path.Combine(root,"builds/DV-R1-SERVER/runtime/pg01"));if(Path.GetFullPath(pgData)!=expected)throw new InvalidOperationException("Exact owned PG datadir required");
        using(var probe=new TcpListener(IPAddress.Loopback,18190)){probe.Start();probe.Stop();}check(true,"runtime/pre-effect owned API18190 free");
        Console.WriteLine("FIXTURE_APP_START_BEGIN cycle=1 endpoint=127.0.0.1:18190 db="+database);
        var clock=new FixtureClock(DateTimeOffset.UtcNow);List<FixtureIdentity> identities=[];List<NetPeer> peers=[];byte[]? backup=null;
        Guid durableProfile=Guid.Empty;string? durableToken=null;JsonObject? durableCommand=null;JsonObject? durableReceipt=null;
        await using(var store=await PostgresStore.Open(Options(database)))
        {
            var engine=new R1Engine(store,clock,MatchChecks.FixturePolicy(),wire,content,balance);await engine.Initialize();await engine.RecoverConnections();
            await using var app=R1Host.Build(engine,Path.Combine(root,"server/R1"));await app.StartAsync();
            try
            {
                var live=await Request("GET","/health/live");check(live.StatusCode==200,"runtime/actual loopback HTTP listener responds");
                var caps=await Request("GET","/v1/capabilities");wire.Validate("Capabilities",caps.Body);check(!caps.Body["real_users_enabled"]!.GetValue<bool>(),"runtime/capabilities keep real users disabled");
                check((await Request("GET","/v1/profile")).StatusCode==401,"runtime/no synthetic profile header substitutes for possession session");
                using(var duplicate=new HttpRequestMessage(HttpMethod.Post,"/v1/auth/challenges")){duplicate.Content=new StringContent("{\"purpose\":\"profile_login\",\"purpose\":\"account_manage\"}",Encoding.UTF8,"application/json");using var result=await http.SendAsync(duplicate);check((int)result.StatusCode==400,"runtime/duplicate JSON properties rejected before auth");}
                for(int n=0;n<4;n++){var i=new FixtureIdentity();identities.Add(i);await Login(i);}
                var a=identities[0];durableProfile=a.Profile;durableToken=a.Token;
                var room=await Room(identities.Take(2).ToArray(),"chalk",peers);
                var initial=await Request("GET","/v1/matches/"+room.Id,a.Token);int starter=initial.Body["chalk"]!["current_seat"]!.GetValue<int>();
                check(Codec.String(initial.Body,"state")=="running"&&room.Peers.All(p=>p.IsOpen),"runtime/chalk two concurrent authenticated ClientWebSockets, no bot");
                var wrong=await Send(room.Peers[1-starter],"chalk.move",Codec.Obj(new{row=0,column=0}));wire.Validate("MatchReply",wrong);
                check(!wrong["accepted"]!.GetValue<bool>(),"runtime/WS wrong turn rejected with typed authorized snapshot");
                var snapshot=await Request("GET","/v1/matches/"+room.Id,room.Peers[starter].Identity.Token);
                var command=Codec.Obj(new{type="command",contract_version=Codec.ContractVersion,match_id=room.Id,command_id=Guid.NewGuid(),expected_revision=Codec.Long(snapshot.Body,"revision"),action="chalk.move",payload=new{row=0,column=0}});
                var ack=await room.Peers[starter].Command(command);var replay=await room.Peers[starter].Command(command);
                check(JsonNode.DeepEquals(ack,replay),"runtime/WS repeated command returns exact persisted ACK");
                for(int column=0;column<3;column++){await Send(room.Peers[1-starter],"chalk.move",Codec.Obj(new{row=4,column}));await Send(room.Peers[starter],"chalk.move",Codec.Obj(new{row=0,column=column+1}));}
                var terminal=await Request("GET","/v1/matches/"+room.Id+"/result",a.Token);wire.Validate("MatchSnapshot",terminal.Body);
                check(Codec.String(terminal.Body,"state")=="settled"&&terminal.Body["chalk"]!["winning_line"]!.AsArray().Count==4,"runtime/chalk result persists through actual HTTP/WS transport");
                var care=await Mutation(a,new{event_id=Guid.NewGuid(),action="feed"});durableCommand=care;
                var receipt=await Request("POST","/v1/profile/care",a.Token,care);durableReceipt=receipt.Body;wire.Validate("Receipt",receipt.Body);
                check(receipt.StatusCode==200,"runtime/HTTP care receipt committed to isolated PostgreSQL");
                var race=await Mutation(a,new{event_id=Guid.NewGuid(),action="wash"});
                var raced=await Task.WhenAll(Enumerable.Range(0,8).Select(_=>Request("POST","/v1/profile/care",a.Token,(JsonObject)race.DeepClone())));
                check(raced.All(r=>r.StatusCode==200&&JsonNode.DeepEquals(r.Body,raced[0].Body)),"runtime/PG concurrent duplicate commands yield one receipt/revision");
                var coop=await Room(identities.ToArray(),"varezhka",peers);
                var views=await Task.WhenAll(coop.Peers.Select(p=>Request("GET","/v1/matches/"+coop.Id,p.Identity.Token)));
                int observer=views[0].Body["varezhka"]!["observer_seat"]!.GetValue<int>(),executor=views[0].Body["varezhka"]!["executor_seat"]!.GetValue<int>();
                check(views.Count(v=>v.Body.ContainsKey("private_clue"))==1,"runtime/varezhka private clue not broadcast to executor/support clients");
                string direction=Codec.String(views[observer].Body["private_clue"]!.AsObject(),"direction");
                await Send(coop.Peers[observer],"varezhka.signal",Codec.Obj(new{direction}));await Send(coop.Peers[executor],"varezhka.choose",Codec.Obj(new{direction}));
                check((await Request("GET","/v1/matches/"+coop.Id,a.Token)).Body["varezhka"]!["step_index"]!.GetValue<int>()==1,"runtime/varezhka separate clients contribute to one authoritative state");
                foreach(var peer in coop.Peers)await peer.DisposeAsync();
                var closing=Stopwatch.StartNew();
                while(await store.Read(w=>w.Matches[coop.Id].Seats.Any(s=>s.Connected)))
                {if(closing.Elapsed>TimeSpan.FromSeconds(10))throw new InvalidOperationException("Server disconnect confirmation missing; fixture cannot infer connection loss");await Task.Delay(20);}
                clock.Advance(TimeSpan.FromSeconds(11));await engine.Tick();
                check(await store.Read(w=>w.Matches[coop.Id].State)=="interrupted","runtime/disconnected cooperative room closes with no synthetic teammate");
                // EXP03 transport fixture: 20 actual rooms x4 independently authenticated sockets. Controlled game clock, real Stopwatch latency.
                for(int n=identities.Count;n<84;n++){var i=new FixtureIdentity();identities.Add(i);await Login(i);}
                List<NetPeer[]> loadRooms=[];
                for(int n=0;n<20;n++){var load=await Room(identities.Skip(4+n*4).Take(4).ToArray(),"varezhka",peers);loadRooms.Add(load.Peers);}
                List<double> latencies=[];int failures=0;
                for(int turn=0;turn<4;turn++)
                {
                    var values=await Task.WhenAll(loadRooms.Select(async roomPeers=>
                    {var watch=Stopwatch.StartNew();var result=await Send(roomPeers[turn],"support",Codec.Obj(new{preset="good_luck"}));return(Ms:watch.Elapsed.TotalMilliseconds,Accepted:result["accepted"]!.GetValue<bool>());}));
                    latencies.AddRange(values.Select(v=>v.Ms));failures+=values.Count(v=>!v.Accepted);
                }
                latencies.Sort();double p95=latencies[(int)Math.Ceiling(latencies.Count*.95)-1];
                Console.WriteLine($"EXP03 fixture_only=true rooms=20 participants=80 samples={latencies.Count} failures={failures} p50_ms={latencies[latencies.Count/2]:F3} p95_ms={p95:F3} max_ms={latencies[^1]:F3} clock=controlled transport=actual_HTTP_WS store=PostgreSQL production_capacity=NOT_ESTABLISHED");
                check(failures==0&&loadRooms.Sum(r=>r.Count(p=>p.IsOpen))==80,"runtime/EXP03 20roomsx4 actual sockets complete80 commands without transport failure");
                foreach(var peer in peers)await peer.DisposeAsync();await engine.Tick();backup=await store.Backup();
                await using var restored=await PostgresStore.Open(Options(restoreDatabase));await restored.RestoreAdditive(backup);
                check(await restored.Read(w=>w.Receipts.Count)==await store.Read(w=>w.Receipts.Count),"runtime/PG fresh owned database restores full application snapshot");
                check(await restored.Read(w=>w.Sessions.Values.All(s=>s.Revoked)),"runtime/PG restore does not reactivate saved bearers");
            }
            finally
            {
                foreach(var peer in peers)await peer.DisposeAsync();using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(15));await app.StopAsync(timeout.Token);
                Console.WriteLine("FIXTURE_APP_STOP_COMPLETE cycle=1");
            }
        }
        check(!CanConnect(18190),"runtime/first owned HTTP fixture stopped before PG restart");
        await PgRestart();
        Console.WriteLine("FIXTURE_APP_START_BEGIN cycle=2 endpoint=127.0.0.1:18190 db="+database);
        await using(var store=await PostgresStore.Open(Options(database)))
        {
            var engine=new R1Engine(store,TimeProvider.System,new R1Policy(),wire,content,balance);await engine.Initialize();await engine.RecoverConnections();
            await using var app=R1Host.Build(engine,Path.Combine(root,"server/R1"));await app.StartAsync();
            try
            {
                var retry=await Request("POST","/v1/profile/care",durableToken,durableCommand);check(retry.StatusCode==200&&JsonNode.DeepEquals(retry.Body,durableReceipt),"runtime/PG+host restart preserves command/receipt identity exactly once");
                check(await store.Read(w=>w.Profiles.ContainsKey(durableProfile)),"runtime/PG restart preserves profile and ledger");
                var pending=await Request("GET","/v1/outbox",durableToken);check(pending.StatusCode==200&&pending.Body["pending_receipts"]!.AsArray().Count>0,"runtime/durable outbox redelivers pending receipts after restart");
                var owner=identities[0];await Login(owner,"account_manage",owner.Profile);string manage=owner.Token;
                var deleted=await Request("DELETE","/v1/profile",manage,new JsonObject());check(deleted.StatusCode==200,"runtime/authorized profile deletion committed");
                await store.RestoreAdditive(backup!);check(!await store.Read(w=>w.Profiles.ContainsKey(durableProfile)),"runtime/PG older backup cannot resurrect known profile tombstone");
                check((await Request("GET","/v1/profile",durableToken)).StatusCode==401,"runtime/deletion revokes previously valid profile bearer");
            }
            finally{using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(15));await app.StopAsync(timeout.Token);Console.WriteLine("FIXTURE_APP_STOP_COMPLETE cycle=2");}
        }
        check(!CanConnect(18190),"runtime/own HTTP listener closed after checks");foreach(var identity in identities)identity.Dispose();http.Dispose();
    }
    private static bool CanConnect(int port)
    {using var socket=new TcpClient();try{socket.Connect(IPAddress.Loopback,port);return true;}catch(SocketException){return false;}}
    private async Task PgRestart()
    {
        const string binary="X:/Program Files/PostgreSQL/17/bin/pg_ctl.exe";
        if(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(binary))).ToLowerInvariant()!="fc644446b0236e623e3e6fe2699446259efb8e61bd9aba838d6394a2be6987b8")throw new InvalidOperationException("PG binary pin changed");
        var info=new ProcessStartInfo(binary){UseShellExecute=false,CreateNoWindow=true};
        // pg_ctl's child must not inherit the helper stdout pipe: explicit owned log avoids ReadToEnd waiting for the postmaster lifetime.
        foreach(string arg in new[]{"restart","-D",Path.GetFullPath(pgData),"-l",Path.GetFullPath(Path.Combine(root,"builds/DV-R1-SERVER/runtime/pg01-restart02.log")),"-m","fast","-w","-t","30"})info.ArgumentList.Add(arg);
        using var process=Process.Start(info)??throw new InvalidOperationException("Own PG restart not started");
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(45));await process.WaitForExitAsync(timeout.Token);
        Console.WriteLine("OWN_PG_RESTART exit="+process.ExitCode);
        if(process.ExitCode!=0)throw new InvalidOperationException("Own PG restart failed; no retry or foreign process adoption");
    }
    private sealed class NetPeer(FixtureIdentity identity,Guid match,WireContract wire):IAsyncDisposable
    {
        public FixtureIdentity Identity {get;}=identity;public Guid Match {get;}=match;private readonly ClientWebSocket socket=new();private readonly CancellationTokenSource stop=new();
        private readonly ConcurrentDictionary<Guid,TaskCompletionSource<JsonObject>> pending=[];private Task reader=Task.CompletedTask;private bool disposed;
        public bool IsOpen=>socket.State==WebSocketState.Open;
        public async Task Open(string ticket)
        {
            socket.Options.AddSubProtocol("dvoroviki.r1.v1");await socket.ConnectAsync(new Uri("ws://127.0.0.1:18190/v1/ws"),stop.Token);
            await socket.SendAsync(JsonSerializer.SerializeToUtf8Bytes(Codec.Obj(new{type="connect",contract_version=Codec.ContractVersion,connect_ticket=ticket}),Codec.Json),WebSocketMessageType.Text,true,stop.Token);reader=Read();
            // Readiness is synchronized by HTTP snapshot+command validation, not a guessed sleep.
            using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(10));await connected.Task.WaitAsync(timeout.Token);
        }
        private readonly TaskCompletionSource connected=new(TaskCreationOptions.RunContinuationsAsynchronously);
        private async Task Read()
        {
            try
            {
                byte[] buffer=new byte[16384];
                while(!stop.IsCancellationRequested)
                {
                    using var bytes=new MemoryStream();WebSocketReceiveResult result;
                    do{result=await socket.ReceiveAsync(buffer,stop.Token);if(result.MessageType==WebSocketMessageType.Close)return;bytes.Write(buffer,0,result.Count);if(bytes.Length>65536)throw new InvalidOperationException("Oversized server frame");}while(!result.EndOfMessage);
                    var frame=StrictJson.Parse(bytes.ToArray());string? type=Codec.OptionalString(frame,"type");
                    if(type=="snapshot"){wire.Validate("MatchSnapshot",frame);connected.TrySetResult();}
                    else if(type is "ack" or "error")
                    {wire.Validate("MatchReply",frame);if(Guid.TryParse(Codec.OptionalString(frame,"command_id"),out Guid id)&&pending.TryRemove(id,out var waiting))waiting.TrySetResult(frame);}
                    else throw new InvalidOperationException("Unexpected server frame shape");
                }
            }
            catch(Exception e)when(e is WebSocketException or OperationCanceledException or ObjectDisposedException){connected.TrySetCanceled();foreach(var p in pending.Values)p.TrySetException(new InvalidOperationException("Socket closed before ACK"));}
            catch(Exception e){connected.TrySetException(e);foreach(var p in pending.Values)p.TrySetException(e);}
        }
        public async Task<JsonObject> Command(JsonObject command)
        {
            var completion=new TaskCompletionSource<JsonObject>(TaskCreationOptions.RunContinuationsAsynchronously);Guid id=Codec.Id(command,"command_id");if(!pending.TryAdd(id,completion))throw new InvalidOperationException("Concurrent same command in fixture");
            await socket.SendAsync(JsonSerializer.SerializeToUtf8Bytes(command,Codec.Json),WebSocketMessageType.Text,true,stop.Token);using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(15));return await completion.Task.WaitAsync(timeout.Token);
        }
        public async ValueTask DisposeAsync()
        {
            if(disposed)return;disposed=true;stop.Cancel();socket.Abort();try{await reader;}catch(OperationCanceledException){}socket.Dispose();stop.Dispose();
        }
    }
}
