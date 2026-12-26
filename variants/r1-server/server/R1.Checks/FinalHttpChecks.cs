using System.Diagnostics;
using System.Text.Json.Nodes;
using Dvoroviki.R1;
using Npgsql;

namespace Dvoroviki.R1.Checks;

public sealed partial class RuntimeChecks
{
    public async Task RunFinalHttp()
    {
        bool pair=(database=="dv_r1_20261020_final04"&&restoreDatabase=="dv_r1_20261020_missing04")||(database=="dv_r1_20261020_final05"&&restoreDatabase=="dv_r1_20261020_missing05");
        if(pgPort!=18191||!pair||Path.GetFullPath(pgData)!=Path.GetFullPath(Path.Combine(root,"builds/DV-R1-SERVER/runtime/pg01")))throw new InvalidOperationException("Final owned fixture targets mismatch");
        using var identity=new FixtureIdentity();using var opponent=new FixtureIdentity();List<NetPeer> peers=[];
        try
        {
            Console.WriteLine("FIXTURE_APP_START_BEGIN final_cycle=1 endpoint=127.0.0.1:18190");
            await using var store=await PostgresStore.Open(Options(database));var clock=new FixtureClock(DateTimeOffset.UtcNow);
            var engine=new R1Engine(store,clock,new R1Policy(),wire,content,balance);await engine.Initialize();await engine.RecoverConnections();
            await using var app=R1Host.Build(engine,Path.Combine(root,"server/R1"));await app.StartAsync();
            try
            {
                await Login(identity);await Login(opponent);var state=await Request("GET","/v1/profile",identity.Token);wire.Validate("ProfileState",state.Body);
                check(state.StatusCode==200,"final/http auth/profile on frozen-code PostgreSQL fixture");
                var room=await Room([identity,opponent],"chalk",peers);var startView=await Request("GET","/v1/matches/"+room.Id,identity.Token);
                int starter=startView.Body["chalk"]!["current_seat"]!.GetValue<int>();
                var move=await Send(room.Peers[starter],"chalk.move",Codec.Obj(new{row=1,column=1}));wire.Validate("MatchReply",move);
                check(move["accepted"]!.GetValue<bool>(),"final/actual WS command and recipient projection after review fixes");
                await Send(room.Peers[0],"cancel",new JsonObject());foreach(var p in peers)await p.DisposeAsync();
                long start=clock.GetUtcNow().ToUnixTimeMilliseconds();
                async Task<ApiReply> Lease()=>await Request("POST","/v1/activity/start",identity.Token,await Mutation(identity,new{device_key=identity.Fingerprint,region_id="fixture-walk",capability="android.step_counter.ready"}));
                var lease=await Lease();
                // Sensor UTC is milliseconds. The test's first checkpoint occurs AFTER the returned lease,
                // not at a truncated millisecond before its sub-millisecond issue timestamp. Server validation stays strict.
                start=DateTimeOffset.Parse(Codec.String(lease.Body,"issued_utc"),System.Globalization.CultureInfo.InvariantCulture).ToUnixTimeMilliseconds()+1;
                clock.Advance(TimeSpan.FromMilliseconds(60001));
                JsonObject Segment(long utc)=>Codec.Obj(new{segment_id=Guid.NewGuid(),source="android.step_counter",boot_id="android-boot-count:9",phase="measured",gap_reason="None",start_utc_ms=utc,end_utc_ms=utc+60000,measured_steps=100,unattributed_steps=0,
                    checkpoints=new[]{new{counter=1,event_elapsed_nanos=1_000_000_000L,observed_elapsed_nanos=1_000_000_000L,observed_utc_ms=utc},new{counter=101,event_elapsed_nanos=61_000_000_000L,observed_elapsed_nanos=61_000_000_000L,observed_utc_ms=utc+60000}}});
                var first=await Request("POST","/v1/activity/finish",identity.Token,await Mutation(identity,new{event_id=Guid.NewGuid(),lease_id=Codec.Id(lease.Body,"lease_id"),segments=new[]{Segment(start)}}));
                Console.WriteLine("FINAL_ACTIVITY status="+first.StatusCode+" receipt_status="+first.Body["status"]+" xp="+first.Body["xp_delta"]+" reasons="+first.Body["reasons"]?.ToJsonString());
                check(first.StatusCode==200&&Codec.Long(first.Body,"xp_delta")==10,"final/HTTP native activity interval grants one measured authoritative reward");
                var next=await Lease();clock.Advance(TimeSpan.FromMinutes(1));var shifted=await Request("POST","/v1/activity/finish",identity.Token,await Mutation(identity,new{event_id=Guid.NewGuid(),lease_id=Codec.Id(next.Body,"lease_id"),segments=new[]{Segment(start+60000)}}));
                check(shifted.StatusCode==409&&Codec.String(shifted.Body,"code")=="overlap","final/PG native overlap rejects shifted-UTC interval across new lease/event");
                for(int n=0;n<10;n++){clock.Advance(TimeSpan.FromMinutes(1));await Request("GET","/v1/profile/care-state",identity.Token);}
                check(await store.Read(w=>w.Profiles[identity.Profile].Hunger)==69,"final/HTTP short observations preserve accumulated decay anchor");
                clock.Advance(TimeSpan.FromHours(2));await Login(identity,"profile_login",identity.Profile);var recovered=await Request("GET","/v1/profile/care-state",identity.Token);
                check(Codec.Long(recovered.Body,"hunger")>=60&&Codec.Long(recovered.Body,"energy")==80&&Codec.Long(recovered.Body,"mood")>=70,"final/HTTP offline return observes restored need floors");
                await using(var missing=await PostgresStore.Open(Options(restoreDatabase))){}
                // Deliberate loss of ONE empty owned-fixture root row; never an existing/user database. No DROP/TRUNCATE or data reconstruction.
                string connection=$"Host=127.0.0.1;Port=18191;Database={restoreDatabase};Username=dv_r1_fixture;Pooling=false";
                await using(var sqlConnection=new NpgsqlConnection(connection))
                {await sqlConnection.OpenAsync();await using var loss=new NpgsqlCommand("DELETE FROM r1_state WHERE id=1",sqlConnection);check(await loss.ExecuteNonQueryAsync()==1,"final/loss fixture removes exactly one own empty root row");}
                bool closed=false;try{await using var forbidden=await PostgresStore.Open(Options(restoreDatabase));}catch(InvalidOperationException e){closed=e.Message.Contains("no empty-profile fallback",StringComparison.Ordinal);}
                check(closed,"final/existing namespace with lost root fails closed instead of silently minting empty profiles");
            }
            finally{foreach(var peer in peers)await peer.DisposeAsync();using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(15));await app.StopAsync(timeout.Token);Console.WriteLine("FIXTURE_APP_STOP_COMPLETE final_cycle=1");}
        }
        finally
        {
            var info=new ProcessStartInfo("X:/Program Files/PostgreSQL/17/bin/pg_ctl.exe"){UseShellExecute=false,CreateNoWindow=true};
            foreach(string arg in new[]{"stop","-D",Path.GetFullPath(pgData),"-m","fast","-w","-t","30"})info.ArgumentList.Add(arg);
            using var process=Process.Start(info)??throw new InvalidOperationException("Own PG stop missing");using var bound=new CancellationTokenSource(TimeSpan.FromSeconds(45));await process.WaitForExitAsync(bound.Token);
            Console.WriteLine("OWN_PG_STOP exit="+process.ExitCode);check(process.ExitCode==0&&!CanConnect(18190)&&!CanConnect(18191),"final/owned API+PostgreSQL stopped and both listeners closed, data retained");http.Dispose();
        }
    }
}
