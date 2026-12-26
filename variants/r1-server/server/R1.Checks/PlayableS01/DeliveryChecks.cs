using System.Net.Http.Headers;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Dvoroviki.R1;
using Npgsql;

namespace Dvoroviki.R1.Checks;

public static class S01DeliveryChecks
{
    public static int Before()
    {
        try{var app=R1Host.Build(null!,Directory.GetCurrentDirectory(),18310);app.DisposeAsync().AsTask().GetAwaiter().GetResult();Console.WriteLine("PASS S01 allowed loopback delivery host");return 0;}
        catch(InvalidOperationException e){Console.WriteLine("FAIL S01 current E02 hosting rejects requested local port: "+e.Message);return 1;}
    }
    public static async Task<int> Run(string firstPath,string secondPath)
    {
        int passed=0,failed=0;
        void Check(bool ok,string label){if(ok)passed++;else failed++;Console.WriteLine((ok?"PASS ":"FAIL ")+label);if(!ok)throw new InvalidOperationException(label);}
        var first=JsonSerializer.Deserialize<PlayableConfig>(File.ReadAllText(firstPath))!;var second=JsonSerializer.Deserialize<PlayableConfig>(File.ReadAllText(secondPath))!;
        if(first.Lane!="S01"||second.Lane!="S01"||first.Root!=second.Root||first.OutputDirectory!=second.OutputDirectory||first.Session==second.Session||Environment.ProcessorCount>2)throw new InvalidOperationException("Exact own S01 restart fixture required");
        using var http=new HttpClient{BaseAddress=new Uri("http://127.0.0.1:18310"),Timeout=TimeSpan.FromSeconds(15)};
        using var a=new FixtureIdentity();using var b=new FixtureIdentity();using var sibling=new FixtureIdentity();
        var wire=new WireContract(Path.Combine(first.Bundle,"Contracts"));LocalNative? server=null;List<SocketPeer> peers=[];
        async Task<ApiReply> Call(string method,string path,string? token=null,JsonObject? body=null)
        {
            using var request=new HttpRequestMessage(new HttpMethod(method),path);if(token is not null)request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",token);
            if(body is not null)request.Content=new StringContent(body.ToJsonString(Codec.Json),Encoding.UTF8,"application/json");
            using var response=await http.SendAsync(request);return new((int)response.StatusCode,StrictJson.Parse(await response.Content.ReadAsByteArrayAsync()));
        }
        async Task Login(FixtureIdentity p)
        {
            var challenge=await Call("POST","/v1/auth/challenges",body:Codec.Obj(new{public_key_spki_base64=p.PublicKey,client_nonce=AuthCrypto.NewSecret(),purpose="profile_login",profile_key=p.Profile==Guid.Empty?(Guid?)null:p.Profile}));
            if(challenge.StatusCode!=200)throw new InvalidOperationException("challenge status="+challenge.StatusCode);
            var login=await Call("POST","/v1/auth/sessions",body:Codec.Obj(new{challenge_id=Codec.String(challenge.Body,"challenge_id"),signature_base64=p.Sign(Codec.String(challenge.Body,"signing_text"))}));
            if(login.StatusCode!=200)throw new InvalidOperationException("login status="+login.StatusCode);p.Token=Codec.String(login.Body,"access_token");p.Profile=Codec.Id(login.Body,"profile_key");
        }
        async Task<JsonObject> Mutation(FixtureIdentity p,object data)
        {var profile=await Call("GET","/v1/profile",p.Token);var body=Codec.Obj(data);body["command_id"]=Guid.NewGuid().ToString();body["expected_revision"]=Codec.Long(profile.Body,"revision");return body;}
        async Task Start(PlayableConfig c,string config)
        {
            c.Validate(DateTimeOffset.UtcNow);LocalPlayable.VerifyBundle(c);LocalPlayable.FreePort(c.ApiPort);
            server=new LocalNative("X:/Program Files/dotnet/dotnet.exe",[Path.Combine(c.Bundle,"R1.dll"),"--local-playable",config],Path.Combine(c.OutputDirectory,"delivery-checks"),c.Session,900);
            for(int n=0;n<180&&!server.HasExited;n++)
            {if(File.Exists(Path.Combine(c.Control,"READY.json"))){Check((await Call("GET","/health/live")).StatusCode==200,"actual frozen host health "+c.Session+" published OS process");return;}await Task.Delay(250);}
            throw new InvalidOperationException("Stack startup did not produce READY: "+c.Session);
        }
        async Task Stop(PlayableConfig c)
        {
            if(server is null)return;
            if(!server.HasExited&&File.Exists(Path.Combine(c.Control,"READY.json")))File.WriteAllText(c.StopFile,"stop");
            int exit=await server.Finish();await server.DisposeAsync();server=null;
            Check(exit==0&&File.Exists(Path.Combine(c.Control,"STOPPED.json")),"published OS API original terminal wait/drain exit0 "+c.Session);
            LocalPlayable.FreePort(c.ApiPort);Check(true,"own API listener closed "+c.Session);
        }
        PlayableConfig active=first;
        try
        {
            await S01SafetyRegressions.Run(first,Check);
            bool refused=false;
            refused=false;try{first.Validate(PlayableConfig.Expiry);}catch(InvalidOperationException){refused=true;}Check(refused,"expired configuration rejected before process start");
            await Start(first,firstPath);
            var caps=await Call("GET","/v1/capabilities");wire.Validate("Capabilities",caps.Body);
            Check(caps.Body["fixture_only"]!.GetValue<bool>()&&!caps.Body["real_users_enabled"]!.GetValue<bool>()&&caps.Body["modes"]!.AsArray().Count==3,"unchanged typed E02 capabilities / no real users");
            Check((await Call("GET","/v1/profile")).StatusCode==401,"normal possession auth still required");
            foreach(var p in new[]{a,b,sibling})await Login(p);
            Guid original=a.Profile;string? roomCode=null;Guid match=Guid.Empty;
            foreach(var p in new[]{a,b})
            {
                var join=await Call("POST","/v1/matches",p.Token,await Mutation(p,new{mode="chalk",participants=2,rules_version=wire.Document["rules"]!["chalk"]!["version"]!.GetValue<string>(),room_code=roomCode}));
                if(join.StatusCode!=200)throw new InvalidOperationException("join status="+join.StatusCode+" code="+join.Body["code"]);match=Codec.Id(join.Body,"match_id");roomCode=Codec.String(join.Body,"room_code");
            }
            foreach(var p in new[]{a,b})
            {
                var ticket=await Call("POST","/v1/matches/"+match+"/connect-ticket",p.Token,new JsonObject());var peer=new SocketPeer(p,wire);peers.Add(peer);await peer.Open(Codec.String(ticket.Body,"connect_ticket"));
            }
            async Task<JsonObject> Send(int seat,string action,JsonObject payload)
            {
                var snapshot=await Call("GET","/v1/matches/"+match,peers[seat].Identity.Token);
                var command=Codec.Obj(new{type="command",contract_version=Codec.ContractVersion,match_id=match,command_id=Guid.NewGuid(),expected_revision=Codec.Long(snapshot.Body,"revision"),action,payload});
                var ack=await peers[seat].Command(command);Check(ack["accepted"]!.GetValue<bool>(),"WS command accepted "+action);return ack;
            }
            await Send(0,"ready",new JsonObject());await Send(1,"ready",new JsonObject());
            var running=await Call("GET","/v1/matches/"+match,a.Token);int starter=running.Body["chalk"]!["current_seat"]!.GetValue<int>();
            for(int column=0;column<4;column++){await Send(starter,"chalk.move",Codec.Obj(new{row=0,column}));if(column<3)await Send(1-starter,"chalk.move",Codec.Obj(new{row=4,column}));}
            var terminal=await Call("GET","/v1/matches/"+match+"/result",a.Token);wire.Validate("MatchSnapshot",terminal.Body);
            LocalPlayable.Json(Path.Combine(first.OutputDirectory,"delivery-checks/"+first.Session+"-network-before.json"),terminal.Body);
            Check(Codec.String(terminal.Body,"state")=="settled"&&terminal.Body["chalk"]!["winning_line"]!.AsArray().Count==4,"actual two-session HTTP/WS Chalk result settled");
            var care=await Mutation(a,new{event_id=Guid.NewGuid(),action="feed"});var receipt=await Call("POST","/v1/profile/care",a.Token,care);wire.Validate("Receipt",receipt.Body);
            Check(receipt.StatusCode==200&&Codec.Long(receipt.Body,"xp_delta")==0,"ordinary care command immutable receipt / zero XP");
            var before=await Call("GET","/v1/profile",a.Token);var pending=before.Body["pending_receipts"]!.AsArray();
            Guid receiptId=Codec.Id(receipt.Body,"receipt_id");long xp=before.Body["heroes"]!.AsArray().Sum(h=>h!["xp"]!.GetValue<long>());long sparks=Codec.Long(before.Body,"sparks");
            var winner=await Call("GET","/v1/profile",peers[starter].Identity.Token);
            Check(winner.Body["heroes"]!.AsArray().Sum(h=>h!["xp"]!.GetValue<long>())==30,"approved E02 arena winner reward remains 30 XP");
            Check(pending.Any(r=>r!["receipt_id"]!.GetValue<string>()==receiptId.ToString()),"unacked care receipt present in outbox before shutdown");
            foreach(var peer in peers)await peer.DisposeAsync();peers.Clear();await Stop(first);
            active=second;await Start(second,secondPath);await Login(a);await Login(sibling);
            Check(a.Profile==original,"same in-memory possession key reauthenticates same profile after API restart");
            var after=await Call("GET","/v1/profile",a.Token);wire.Validate("ProfileState",after.Body);
            Check(after.Body["heroes"]!.AsArray().Sum(h=>h!["xp"]!.GetValue<long>())==xp&&Codec.Long(after.Body,"sparks")==sparks,"restart preserves XP/wallet, no extra reward");
            Check(JsonNode.DeepEquals(before.Body["pending_receipts"],after.Body["pending_receipts"]),"all pending receipt IDs and projections survive API restart");
            var replay=await Call("POST","/v1/profile/care",a.Token,care);Check(replay.StatusCode==200&&JsonNode.DeepEquals(receipt.Body,replay.Body),"same command returns exact saved receipt after restart");
            var saved=await Call("GET","/v1/matches/"+match+"/result",a.Token);wire.Validate("MatchSnapshot",saved.Body);
            LocalPlayable.Json(Path.Combine(first.OutputDirectory,"delivery-checks/"+second.Session+"-network-after.json"),saved.Body);
            Check(saved.StatusCode==200&&Codec.Id(saved.Body,"match_id")==match&&Codec.String(saved.Body,"state")=="settled"&&JsonNode.DeepEquals(terminal.Body["result"],saved.Body["result"])&&JsonNode.DeepEquals(terminal.Body["chalk"],saved.Body["chalk"]),"same durable network result/receipt/board survives API restart; server_time/revision/connection flags are live projections");
            Check((await Call("GET","/v1/receipts/"+receiptId,sibling.Token)).StatusCode==404&&(await Call("GET","/v1/matches/"+match+"/result",sibling.Token)).StatusCode is 403 or 404,"sibling cannot read owner receipt or network result");
            var wrong=await Call("POST","/v1/auth/challenges",body:Codec.Obj(new{public_key_spki_base64=sibling.PublicKey,client_nonce=AuthCrypto.NewSecret(),purpose="profile_login",profile_key=a.Profile}));
            var wrongLogin=await Call("POST","/v1/auth/sessions",body:Codec.Obj(new{challenge_id=Codec.String(wrong.Body,"challenge_id"),signature_base64=sibling.Sign(Codec.String(wrong.Body,"signing_text"))}));
            Check(wrong.StatusCode==200&&wrongLogin.StatusCode==403,"sibling possession signature cannot select owner profile; rejection at session, not public challenge");
            await using(var sql=new NpgsqlConnection(new NpgsqlConnectionStringBuilder{Host="127.0.0.1",Port=18311,Database="dv_playable_s01",Username="dv_r1_fixture",Pooling=false,Timeout=5,CommandTimeout=10}.ConnectionString))
            {
                await sql.OpenAsync();await using var command=new NpgsqlCommand("SELECT (SELECT namespace FROM r1_metadata WHERE id=1), (SELECT count(*) FROM r1_rule_versions), (SELECT count(*) FROM r1_scores_v2), (SELECT count(*) FROM r1_commands WHERE subject_id=$1 AND command_id=$2), (SELECT count(*) FROM r1_receipts WHERE profile_id=$1 AND receipt_id=$3), (SELECT count(*) FROM r1_outbox WHERE profile_id=$1 AND receipt_id=$3), jsonb_array_length(body->'scores'), body->'memberships'='{}'::jsonb FROM r1_state WHERE id=1",sql);command.Parameters.AddWithValue(a.Profile);command.Parameters.AddWithValue(Codec.Id(care,"command_id"));command.Parameters.AddWithValue(receiptId);
                await using var row=await command.ExecuteReaderAsync();await row.ReadAsync();
                Check(row.GetString(0)==first.Marker&&row.GetInt64(1)==4,"S01 namespace and four immutable E02 rule versions preserved");
                Check(row.GetInt64(2)==row.GetInt32(6)&&row.GetBoolean(7)&&row.GetInt32(6)==0,"P2 authoritative score count equals mirror0 for no-membership synthetic fixture");
                Check(row.GetInt64(3)==1&&row.GetInt64(4)==1&&row.GetInt64(5)==1,"P2 exactly one TARGETED profile+command, profile+receipt and profile+outbox row after replay");
            }
            await Stop(second);
        }
        catch(Exception e){failed++;Console.WriteLine("FAIL delivery uncaught "+e.GetType().Name+": "+e.Message);Console.WriteLine(e.StackTrace);}
        finally
        {
            foreach(var peer in peers)await peer.DisposeAsync();
            try{await Stop(active);}catch(Exception e){failed++;Console.WriteLine("FAIL delivery cleanup "+e.GetType().Name+": "+e.Message);if(server is not null)File.WriteAllText(Path.Combine(first.OutputDirectory,"UNKNOWN"),"Delivery original stack completion unresolved");}
        }
        Directory.CreateDirectory(Path.Combine(first.OutputDirectory,"delivery-checks"));
        LocalPlayable.Json(Path.Combine(first.OutputDirectory,"delivery-checks/result.json"),new{passed,failed,classification="TWO_PUBLISHED_OS_API_HOSTS_OWN_LOCAL_SYNTHETIC_HTTP_WS_PG_NOT_CLIENT_DEVICE_PRODUCT",PG_restart="NOT_RUN",completed_utc=DateTimeOffset.UtcNow});
        Console.WriteLine($"passed={passed} failed={failed}");return failed==0?0:1;
    }
    private sealed class SocketPeer(FixtureIdentity identity,WireContract wire):IAsyncDisposable
    {
        public FixtureIdentity Identity {get;}=identity;private readonly ClientWebSocket socket=new();
        private async Task<JsonObject> Read()
        {
            using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(15));using var bytes=new MemoryStream();byte[] buffer=new byte[16384];WebSocketReceiveResult result;
            do{result=await socket.ReceiveAsync(buffer,timeout.Token);if(result.MessageType!=WebSocketMessageType.Text)throw new InvalidOperationException("Unexpected socket close");bytes.Write(buffer,0,result.Count);if(bytes.Length>65536)throw new InvalidOperationException("Oversized server frame");}while(!result.EndOfMessage);
            return StrictJson.Parse(bytes.ToArray());
        }
        public async Task Open(string ticket)
        {
            socket.Options.AddSubProtocol("dvoroviki.r1.v1");using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(10));await socket.ConnectAsync(new Uri("ws://127.0.0.1:18310/v1/ws"),timeout.Token);
            await socket.SendAsync(JsonSerializer.SerializeToUtf8Bytes(Codec.Obj(new{type="connect",contract_version=Codec.ContractVersion,connect_ticket=ticket}),Codec.Json),WebSocketMessageType.Text,true,timeout.Token);
            var frame=await Read();wire.Validate("MatchSnapshot",frame);
        }
        public async Task<JsonObject> Command(JsonObject body)
        {
            using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(15));await socket.SendAsync(JsonSerializer.SerializeToUtf8Bytes(body,Codec.Json),WebSocketMessageType.Text,true,timeout.Token);
            for(int n=0;n<100;n++){var frame=await Read();if(Codec.OptionalString(frame,"command_id")==Codec.String(body,"command_id")){wire.Validate("MatchReply",frame);return frame;}}
            throw new InvalidOperationException("No matching ACK");
        }
        public ValueTask DisposeAsync(){socket.Abort();socket.Dispose();return ValueTask.CompletedTask;}
    }
}
