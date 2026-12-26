using System.Collections.Concurrent;
using System.Net;
using System.Net.WebSockets;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Logging;

namespace Dvoroviki.R1;

public static class R1Host
{
    public static ApiReply Capabilities(R1Engine engine)=>new(200,Codec.Obj(new{contract_version=Codec.ContractVersion,fixture_only=true,real_users_enabled=false,policy_gates=engine.PolicyGates(),modes=engine.AdvertisedModes()}));
    public static WebApplication Build(R1Engine engine,string contentRoot,int fixturePort=18190)
    {
        if(fixturePort is not(18190 or 18197 or 18202 or 18310 or 18314))throw new InvalidOperationException("Only explicitly named loopback fixture ports allowed; port support is not launch authority");
        var builder=WebApplication.CreateSlimBuilder(new WebApplicationOptions{Args=[],ContentRootPath=Path.GetFullPath(contentRoot)});
        builder.Logging.ClearProviders(); // No request bodies, bearer headers, recovery codes or private snapshots in logs.
        builder.Services.AddSingleton(_=>new R1SocketHub(engine));
        builder.WebHost.ConfigureKestrel(o=>{o.Listen(IPAddress.Loopback,fixturePort);o.Limits.MaxRequestBodySize=1_500_000;});
        var app=builder.Build();var hub=app.Services.GetRequiredService<R1SocketHub>();app.UseWebSockets(new WebSocketOptions{KeepAliveInterval=TimeSpan.FromSeconds(10)});
        app.Lifetime.ApplicationStopping.Register(hub.Stop);
        app.Use(async(context,next)=>
        {
            if(context.Request.Path!="/v1/ws"){await next(context);return;}
            if(!context.WebSockets.IsWebSocketRequest||context.Request.QueryString.HasValue||!context.WebSockets.WebSocketRequestedProtocols.Contains("dvoroviki.r1.v1"))
            {context.Response.StatusCode=400;return;}
            using WebSocket socket=await context.WebSockets.AcceptWebSocketAsync("dvoroviki.r1.v1");await hub.Serve(socket,context.RequestAborted);
        });
        var throttle=new ConcurrentDictionary<string,Queue<DateTimeOffset>>();
        app.Run(async context=>
        {
            ApiReply reply;
            try
            {
                string path=context.Request.Path.Value??"",method=context.Request.Method;
                if(context.Request.Query.Any(p=>p.Value.Count!=1))throw new ApiFault("invalid_schema",400);
                var query=context.Request.Query.ToDictionary(p=>p.Key,p=>p.Value.ToString(),StringComparer.Ordinal);
                string peer=context.Connection.RemoteIpAddress?.ToString()??"unknown";var queue=throttle.GetOrAdd(peer,_=>new Queue<DateTimeOffset>());
                lock(queue)
                {var now=DateTimeOffset.UtcNow;while(queue.TryPeek(out var old)&&now-old>=TimeSpan.FromSeconds(1))queue.Dequeue();if(queue.Count>=200)throw new ApiFault("request_rate_limited",429,true);queue.Enqueue(now);}
                if(path=="/health/live"&&method=="GET"){engine.ValidateHttp(method,path,new JsonObject(),query);reply=new ApiReply(200,Codec.Obj(new{revision=0,status="alive"}));}
                else if(path=="/v1/capabilities"&&method=="GET"){engine.ValidateHttp(method,path,new JsonObject(),query);reply=Capabilities(engine);}
                else
                {
                    JsonObject? body=null;
                    if(method is "POST" or "DELETE")
                    {
                        using var bytes=new MemoryStream();byte[] buffer=new byte[8192];int count;
                        while((count=await context.Request.Body.ReadAsync(buffer,context.RequestAborted))>0)
                        {if(bytes.Length+count>1_500_000)throw new ApiFault("body_too_large",413);bytes.Write(buffer,0,count);}
                        body=bytes.Length==0?new JsonObject():StrictJson.Parse(bytes.ToArray());
                    }
                    string? token=null;string header=context.Request.Headers.Authorization.ToString();
                    if(header.StartsWith("Bearer ",StringComparison.Ordinal))token=header[7..];
                    reply=await engine.Request(method,path,token,body,query);
                }
            }
            catch(ApiFault e){reply=Codec.Error(e.Code,e.Status,e.Retryable);}
            catch(OperationCanceledException)when(context.RequestAborted.IsCancellationRequested){return;}
            catch(Exception e)
            {
                Console.Error.WriteLine("R1 request completion unknown; diagnostic_type="+e.GetType().Name);
                reply=Codec.Error("completion_unknown",503,false); // Never auto-retry an unknown commit.
            }
            context.Response.StatusCode=reply.StatusCode;context.Response.ContentType="application/json; charset=utf-8";
            context.Response.Headers.CacheControl="no-store";context.Response.Headers["X-Content-Type-Options"]="nosniff";
            await context.Response.WriteAsync(reply.Body.ToJsonString(Codec.Json),context.RequestAborted);
        });
        app.Lifetime.ApplicationStarted.Register(()=>hub.Start());return app;
    }
}
public static class StrictJson
{
    public static JsonObject Parse(byte[] bytes)
    {
        try
        {
            using var document=JsonDocument.Parse(bytes,new JsonDocumentOptions{MaxDepth=32});
            void Unique(JsonElement node)
            {
                if(node.ValueKind==JsonValueKind.Object)
                {HashSet<string> names=[];foreach(var property in node.EnumerateObject()){if(!names.Add(property.Name))throw new ApiFault("invalid_schema",400);Unique(property.Value);}}
                else if(node.ValueKind==JsonValueKind.Array)foreach(var item in node.EnumerateArray())Unique(item);
            }
            Unique(document.RootElement);
            return JsonNode.Parse(document.RootElement.GetRawText()) as JsonObject??throw new ApiFault("invalid_schema",400);
        }
        catch(JsonException){throw new ApiFault("invalid_schema",400);}
    }
}
internal sealed class R1SocketHub(R1Engine engine):IAsyncDisposable
{
    private sealed class Client(WebSocket socket,R1Connection connection)
    {public WebSocket Socket {get;}=socket;public R1Connection Connection {get;}=connection;public SemaphoreSlim SendGate {get;}=new(1,1);}
    private readonly ConcurrentDictionary<string,Client> clients=[];
    private readonly CancellationTokenSource stop=new();
    private Task timerTask=Task.CompletedTask;
    public void Start()=>timerTask=Timer();
    public void Stop(){stop.Cancel();foreach(var c in clients.Values)c.Socket.Abort();}
    public async ValueTask DisposeAsync(){Stop();await timerTask;stop.Dispose();}
    private async Task Timer()
    {
        try
        {
            using var timer=new PeriodicTimer(TimeSpan.FromMilliseconds(250));
            while(await timer.WaitForNextTickAsync(stop.Token)){await engine.Tick();await Broadcast(clients.Values.ToArray());}
        }
        catch(OperationCanceledException)when(stop.IsCancellationRequested){}
        catch(Exception e){Console.Error.WriteLine("R1 tick stopped; diagnostic_type="+e.GetType().Name);Stop();}
    }
    private static async Task<JsonObject?> Receive(WebSocket socket,CancellationToken cancel)
    {
        using var bytes=new MemoryStream();byte[] buffer=new byte[4096];WebSocketReceiveResult result;
        do
        {
            result=await socket.ReceiveAsync(buffer,cancel);
            if(result.MessageType==WebSocketMessageType.Close)return null;
            if(result.MessageType!=WebSocketMessageType.Text||bytes.Length+result.Count>16384)throw new ApiFault("frame_invalid",400);
            bytes.Write(buffer,0,result.Count);
        }while(!result.EndOfMessage);
        return StrictJson.Parse(bytes.ToArray());
    }
    private async Task Send(Client client,JsonObject body)
    {
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(stop.Token);timeout.CancelAfter(TimeSpan.FromSeconds(2));
        await client.SendGate.WaitAsync(timeout.Token);
        try{await client.Socket.SendAsync(JsonSerializer.SerializeToUtf8Bytes(body,Codec.Json),WebSocketMessageType.Text,true,timeout.Token);}
        finally{client.SendGate.Release();}
    }
    private async Task Snapshot(Client client)
    {
        try{await Send(client,await engine.ConnectionSnapshot(client.Connection));}
        catch(Exception e)when(e is ApiFault or WebSocketException or OperationCanceledException or ObjectDisposedException)
        {clients.TryRemove(client.Connection.Id,out _);client.Socket.Abort();await engine.Disconnect(client.Connection);}
    }
    private async Task Broadcast(Client[] targets)
    {
        if(targets.Length==0)return;
        var views=await engine.ConnectionSnapshots(targets.Select(c=>c.Connection).ToArray());
        await Task.WhenAll(targets.Select(async client=>
        {
            try{if(!views.TryGetValue(client.Connection.Id,out var view))throw new ApiFault("session_revoked",401);await Send(client,view);}
            catch(Exception e)when(e is ApiFault or WebSocketException or OperationCanceledException or ObjectDisposedException)
            {clients.TryRemove(client.Connection.Id,out _);client.Socket.Abort();await engine.Disconnect(client.Connection);}
        }));
    }
    public async Task Serve(WebSocket socket,CancellationToken cancel)
    {
        Client? client=null;
        try
        {
            using(var connectTimeout=CancellationTokenSource.CreateLinkedTokenSource(cancel,stop.Token))
            {
                connectTimeout.CancelAfter(TimeSpan.FromSeconds(5));JsonObject? frame=await Receive(socket,connectTimeout.Token);if(frame is null)return;
                R1Connection connection=await engine.Connect(frame,Guid.NewGuid().ToString("N"));client=new Client(socket,connection);
            }
            foreach(var old in clients.Values.Where(c=>c.Connection.ProfileId==client.Connection.ProfileId&&c.Connection.MatchId==client.Connection.MatchId))old.Socket.Abort();
            clients[client.Connection.Id]=client;await Snapshot(client);Queue<DateTimeOffset> rate=[];
            while(!cancel.IsCancellationRequested&&!stop.IsCancellationRequested&&socket.State==WebSocketState.Open)
            {
                var frame=await Receive(socket,cancel);if(frame is null)break;
                var now=DateTimeOffset.UtcNow;while(rate.TryPeek(out var old)&&now-old>=TimeSpan.FromSeconds(1))rate.Dequeue();
                if(rate.Count>=20){await Send(client,Codec.Error("input_rate_limited",429,true).Body);continue;}rate.Enqueue(now);
                ApiReply reply;
                try{reply=await engine.MatchCommand(client.Connection,frame);}catch(ApiFault e){reply=Codec.Error(e.Code,e.Status,e.Retryable);}
                await Send(client,reply.Body);
                await Broadcast(clients.Values.Where(c=>c.Connection.Id!=client.Connection.Id&&c.Connection.MatchId==client.Connection.MatchId).ToArray());
            }
        }
        catch(Exception e)when(e is ApiFault or WebSocketException or OperationCanceledException or ObjectDisposedException)
        {if(e is ApiFault fault&&client is not null&&socket.State==WebSocketState.Open)try{await Send(client,Codec.Error(fault.Code,fault.Status).Body);}catch(Exception sendError)when(sendError is WebSocketException or OperationCanceledException or ObjectDisposedException){} }
        catch(Exception e){Console.Error.WriteLine("R1 socket completion unknown; diagnostic_type="+e.GetType().Name);}
        finally
        {
            if(client is not null){clients.TryRemove(client.Connection.Id,out _);await engine.Disconnect(client.Connection);}
            if(socket.State is WebSocketState.Open or WebSocketState.CloseReceived)
                try{using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(2));await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure,"closed",timeout.Token);}catch(Exception e)when(e is WebSocketException or OperationCanceledException){}
        }
    }
}
