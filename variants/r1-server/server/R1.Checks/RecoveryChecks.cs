using System.Diagnostics;
using System.Text.Json.Nodes;
using Dvoroviki.R1;

namespace Dvoroviki.R1.Checks;

public sealed partial class RuntimeChecks
{
    public async Task RunRecoveryOnly()
    {
        if(pgPort!=18191||!database.StartsWith("dv_r1_20261020_",StringComparison.Ordinal)||!restoreDatabase.StartsWith("dv_r1_20261020_",StringComparison.Ordinal)||Path.GetFullPath(pgData)!=Path.GetFullPath(Path.Combine(root,"builds/DV-R1-SERVER/runtime/pg01")))throw new InvalidOperationException("Exact owned recovery scope required");
        using var identity=new FixtureIdentity();using var peerIdentity=new FixtureIdentity();byte[] snapshot=[];JsonObject? command=null,receipt=null;string token="";Guid profile=Guid.Empty;
        try
        {
            Console.WriteLine("FIXTURE_APP_START_BEGIN recovery_cycle=1 endpoint=127.0.0.1:18190");
            await using(var store=await PostgresStore.Open(Options(database)))
            {
                var engine=new R1Engine(store,TimeProvider.System,new R1Policy(),wire,content,balance);await engine.Initialize();
                await using var app=R1Host.Build(engine,Path.Combine(root,"server/R1"));await app.StartAsync();
                try
                {
                    await Login(identity);await Login(peerIdentity);token=identity.Token;profile=identity.Profile;
                    command=await Mutation(identity,new{event_id=Guid.NewGuid(),action="feed"});var created=await Request("POST","/v1/profile/care",token,command);receipt=created.Body;
                    check(created.StatusCode==200,"recovery/actual HTTP receipt committed before native PG restart");
                    var rollback=await Mutation(identity,new{event_id=Guid.NewGuid(),action="wash"});bool beforeFault=false;
                    await using(var faulty=await PostgresStore.Open(Options(database),stage=>{if(stage=="before_commit")throw new IOException("FIXTURE_BEFORE_COMMIT");}))
                    {
                        var faultEngine=new R1Engine(faulty,TimeProvider.System,new R1Policy(),wire,content,balance);
                        try{await faultEngine.Request("POST","/v1/profile/care",token,rollback);}catch(IOException){beforeFault=true;}
                    }
                    check(beforeFault&&!await store.Read(w=>w.Receipts.Values.Any(r=>r.EventId==Codec.Id(rollback,"event_id"))),"recovery/pre-commit injected failure rolls back receipt/outbox/command atomically");
                    var unknown=await Mutation(identity,new{event_id=Guid.NewGuid(),action="rest"});bool afterFault=false;
                    await using(var faulty=await PostgresStore.Open(Options(database),stage=>{if(stage=="after_commit")throw new IOException("FIXTURE_AFTER_COMMIT");}))
                    {
                        var faultEngine=new R1Engine(faulty,TimeProvider.System,new R1Policy(),wire,content,balance);
                        try{await faultEngine.Request("POST","/v1/profile/care",token,unknown);}catch(IOException){afterFault=true;}
                    }
                    var reconciled=await Request("POST","/v1/profile/care",token,unknown);
                    check(afterFault&&reconciled.StatusCode==200&&await store.Read(w=>w.Receipts.Values.Count(r=>r.EventId==Codec.Id(unknown,"event_id")))==1,"recovery/unknown post-commit response reconciles by original command, no second reward");
                    List<NetPeer> cleanup=[];var room=await Room([identity,peerIdentity],"chalk",cleanup);
                    try
                    {
                        var start=await Request("GET","/v1/matches/"+room.Id,token);int active=start.Body["chalk"]!["current_seat"]!.GetValue<int>();long before=start.Body["chalk"]!["clocks_ms"]![active]!.GetValue<long>();
                        await Task.Delay(250);var after=await Request("GET","/v1/matches/"+room.Id,token);
                        check(after.Body["chalk"]!["clocks_ms"]![active]!.GetValue<long>()<before,"runtime/real system clock burns live turn time over actual sockets");
                    }
                    finally{foreach(var peer in cleanup)await peer.DisposeAsync();}
                    snapshot=await store.Backup();
                    await using var target=await PostgresStore.Open(Options(restoreDatabase));await target.RestoreAdditive(snapshot);
                    check(await target.Read(w=>w.Receipts.Count)==await store.Read(w=>w.Receipts.Count),"recovery/fresh owned PG target restores application backup without deleting source");
                    check(await target.Read(w=>w.Sessions.Values.All(s=>s.Revoked)),"recovery/restored backup keeps all previous bearers revoked");
                }
                finally{using var bound=new CancellationTokenSource(TimeSpan.FromSeconds(15));await app.StopAsync(bound.Token);Console.WriteLine("FIXTURE_APP_STOP_COMPLETE recovery_cycle=1");}
            }
            check(!CanConnect(18190),"recovery/API stopped before native PostgreSQL process restart");
            await PgRestart();
            Console.WriteLine("FIXTURE_APP_START_BEGIN recovery_cycle=2 endpoint=127.0.0.1:18190");
            await using(var store=await PostgresStore.Open(Options(database)))
            {
                var engine=new R1Engine(store,TimeProvider.System,new R1Policy(),wire,content,balance);await engine.Initialize();await engine.RecoverConnections();
                await using var app=R1Host.Build(engine,Path.Combine(root,"server/R1"));await app.StartAsync();
                try
                {
                    var retried=await Request("POST","/v1/profile/care",token,command);check(retried.StatusCode==200&&JsonNode.DeepEquals(retried.Body,receipt),"recovery/actual PG+API restart preserves exact command receipt and revision");
                    var outbox=await Request("GET","/v1/outbox",token);check(outbox.StatusCode==200&&outbox.Body["pending_receipts"]!.AsArray().Count>0,"recovery/unacked outbox persists and redelivers after native restart");
                    await Login(identity,"account_manage",profile);var deleted=await Request("DELETE","/v1/profile",identity.Token,new JsonObject());check(deleted.StatusCode==200,"recovery/recent account proof deletes own profile after restart");
                    await store.RestoreAdditive(snapshot);check(!await store.Read(w=>w.Profiles.ContainsKey(profile)),"recovery/older snapshot cannot resurrect known PostgreSQL tombstone");
                    check((await Request("GET","/v1/profile",token)).StatusCode==401,"recovery/deletion revokes pre-restart profile session");
                    check(await store.Read(w=>w.Receipts.Values.All(r=>r.ProfileId!=profile)&&w.Outbox.Values.All(r=>r.ProfileId!=profile)),"recovery/deletion removes own receipt/outbox payloads while preserving tombstone");
                }
                finally{using var bound=new CancellationTokenSource(TimeSpan.FromSeconds(15));await app.StopAsync(bound.Token);Console.WriteLine("FIXTURE_APP_STOP_COMPLETE recovery_cycle=2");}
            }
            check(!CanConnect(18190),"recovery/owned HTTP listener closed at completion");
        }
        finally
        {
            // Exact already-validated own datadir only; no PID adoption or service/global stop.
            var info=new ProcessStartInfo("X:/Program Files/PostgreSQL/17/bin/pg_ctl.exe"){UseShellExecute=false,CreateNoWindow=true};
            foreach(string arg in new[]{"stop","-D",Path.GetFullPath(pgData),"-m","fast","-w","-t","30"})info.ArgumentList.Add(arg);
            using var process=Process.Start(info)??throw new InvalidOperationException("Own PG stop not started");using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(45));await process.WaitForExitAsync(timeout.Token);
            Console.WriteLine("OWN_PG_STOP exit="+process.ExitCode);check(process.ExitCode==0,"recovery/exact owned PostgreSQL stopped, data retained");http.Dispose();
        }
    }
}
