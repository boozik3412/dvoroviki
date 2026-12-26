using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text.Json.Nodes;
using Dvoroviki.R1;

namespace Dvoroviki.R1.Checks;

public sealed partial class E01RuntimeChecks
{
    public async Task RunBundle()
    {
        using(var free=new TcpListener(IPAddress.Loopback,18197)){free.Start();free.Stop();}
        E01RuntimeLedger.Claim(root,"session");E01RuntimeLedger.Claim(root,"api");
        string bundle=Path.Combine(root,"builds/DV-R1-SERVER/E01/publish01");List<Peer> peers=[];using var identity=new FixtureIdentity();
        var info=new ProcessStartInfo("X:/Program Files/dotnet/dotnet.exe"){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=bundle};
        foreach(string arg in new[]{Path.Combine(bundle,"R1.dll"),"--owned-e01",Path.Combine(bundle,"content/r1-v001"),Path.Combine(bundle,"balance.json"),"18198",Db+"_bundle02",Path.Combine(bundle,"Contracts"),"--lifetime-seconds=15"})info.ArgumentList.Add(arg);
        using var server=Process.Start(info)??throw new InvalidOperationException("Bundle process not started");
        Console.WriteLine("E01_BUNDLE_PROCESS pid="+server.Id+" bounded15s; published R1.dll entry, not test-host embedding");
        try
        {
            var watch=Stopwatch.StartNew();bool live=false;
            while(!server.HasExited&&watch.Elapsed<TimeSpan.FromSeconds(10))
            {try{live=(await Call("GET","/health/live")).StatusCode==200;if(live)break;}catch(HttpRequestException){}await Task.Delay(100);}
            check(live,"E01bundle/published CLI own18197 health ready");if(!live)throw new InvalidOperationException("Published entry not ready");
            var caps=await Call("GET","/v1/capabilities");wire.Validate("Capabilities",caps.Body);check(caps.Body["modes"]!.AsArray().Count==3&&!caps.Body["real_users_enabled"]!.GetValue<bool>(),"E01bundle/published active rules and external gates");
            await Login(identity);
            var room=await Call("POST","/v1/matches",identity.Token,await Mutation(identity,new{mode="automatics",participants=2,rules_version=ApprovedRules.Automatics}));Guid match=Codec.Id(room.Body,"match_id");var peer=await Connect(identity,match,peers);
            var invalid=await Send(peer,"ready",new JsonObject());check(!invalid["accepted"]!.GetValue<bool>()&&Codec.String(invalid["error"]!.AsObject(),"code")=="program_required","E01bundle/unprogrammed robot cannot ready");
            var cancel=await Send(peer,"cancel",new JsonObject());var replay=await Call("GET","/v1/matches/"+match+"/replay",identity.Token);wire.Validate("MatchReplay",replay.Body);
            check(cancel["accepted"]!.GetValue<bool>()&&replay.StatusCode==200&&replay.Body["programs"]!.AsArray().Count==0,"E01bundle/corrected preprogram cancellation replay typed, no invented blueprint");
            check((await Call("GET","/v1/profile",identity.Token)).Body["heroes"]![0]!["xp"]!.GetValue<long>()==0,"E01bundle/ready rejection and waiting cancel grant0XP");
        }
        finally
        {
            foreach(var peer in peers)await peer.DisposeAsync();
            using var wait=new CancellationTokenSource(TimeSpan.FromSeconds(60));await server.WaitForExitAsync(wait.Token);
            Console.WriteLine("E01_BUNDLE_EXIT wait_receipt=true code="+server.ExitCode);check(server.ExitCode==0,"E01bundle/published bounded process graceful terminal exit0");
            await Pg("stop");check(!Listening(18197)&&!Listening(18198),"E01bundle/both own listeners closed, fresh sibling retained");http.Dispose();
        }
    }
}
