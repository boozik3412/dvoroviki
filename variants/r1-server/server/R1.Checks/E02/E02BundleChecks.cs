using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text.Json.Nodes;
using Dvoroviki.R1;

namespace Dvoroviki.R1.Checks;

public sealed partial class E02RuntimeChecks
{
    public async Task RunBundle()
    {
        if(Environment.ProcessorCount>2)throw new InvalidOperationException("CPU<=2 required");using(var free=new TcpListener(IPAddress.Loopback,18202)){free.Start();free.Stop();}
        E02ResourceLedger.Claim(root,"session");using var owner=new FixtureIdentity();string oldBytes;Guid receiptId;clock.Advance(TimeSpan.FromDays(-2));
        byte[] damaged;
        await using(var old=new MemoryStore())
        {
            var legacy=Engine(old,false);await legacy.Initialize();await FoundationChecks.Login(legacy,owner);var accepted=await new E02SourceChecks(root,check).SourceWalk(legacy,clock,owner,500);oldBytes=accepted.Body.ToJsonString(Codec.Json);receiptId=Codec.Id(accepted.Body,"receipt_id");
            await old.Transact(w=>{w.Leases.Values.Single().ReceiptId=Guid.NewGuid();return true;});damaged=await old.Backup();
        }
        await using(var store=await PostgresStore.Open(Options(Db+"_bundle01")))await store.RestoreAdditive(damaged);
        string bundle=Path.Combine(root,"builds/DV-R1-SERVER/E02/publish01");var info=new ProcessStartInfo("X:/Program Files/dotnet/dotnet.exe"){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=bundle};
        foreach(string arg in new[]{Path.Combine(bundle,"R1.dll"),"--owned-e02",Path.Combine(bundle,"content/r1-v001"),Path.Combine(bundle,"balance.json"),"18203",Db+"_bundle01",Path.Combine(bundle,"Contracts"),"--lifetime-seconds=20"})info.ArgumentList.Add(arg);
        E02ResourceLedger.Claim(root,"api");using var process=Process.Start(info)??throw new InvalidOperationException("Published E02 process not started");
        Console.WriteLine("E02_PUBLISHED_PROCESS pid="+process.Id+" lifetime20s actualR1.dll CPU<=2");
        try
        {
            var watch=Stopwatch.StartNew();bool ready=false;while(!process.HasExited&&watch.Elapsed<TimeSpan.FromSeconds(10))
            {try{ready=(await Call("GET","/health/live")).StatusCode==200;if(ready)break;}catch(HttpRequestException){}await Task.Delay(100);}
            check(ready,"E02bundle/actual published entry health ready on18202");if(!ready)throw new InvalidOperationException("Published entry not ready");
            await Login(owner);var caps=await Call("GET","/v1/expeditions/capabilities",owner.Token);wire.Validate("E02Capabilities",caps.Body);check(Codec.Long(caps.Body,"node_count")==12&&Codec.Long(caps.Body,"decor_count")==12,"E02bundle/published feature capabilities typed12nodes/12decor");
            var old=await Call("GET","/v1/receipts/"+receiptId,owner.Token);check(old.StatusCode==200&&old.Body.ToJsonString(Codec.Json)==oldBytes,"E02bundle/negative migration preserves exact old receipt bytes and wallet authority");
            var state=await Call("GET","/v1/expeditions",owner.Token);check(Codec.Long(state.Body,"total_weighted_progress")==0&&Codec.Long(state.Body,"unmapped_activity_receipts")==1,"E02bundle/CORRECTIVE damaged receipt-link input quarantined in actual published HTTP+PG");
            var map=await Call("GET","/v1/expeditions/catalogue",owner.Token);check(Codec.CanonicalHash(map.Body)==ExpeditionCatalogue.CanonicalMappingHash,"E02bundle/published runtime mapping canonical hash matches frozen ID adapter");
            string first=map.Body["nodes"]![0]!["node_id"]!.GetValue<string>();var node=await Post(owner,"/v1/expeditions/nodes/"+first+"/open",new{});check(node.StatusCode==409&&Codec.String(node.Body,"code")=="node_threshold_required","E02bundle/damaged history cannot open threshold node or mint a find");
            var profile=await Call("GET","/v1/profile",owner.Token);check(Codec.Long(profile.Body,"sparks")==5,"E02bundle/old earned wallet5 preserved, not inferred as progression or reset");
            var catalogue=await Call("GET","/v1/decor/catalog",owner.Token);string item=catalogue.Body["items"]![0]!["item_id"]!.GetValue<string>();var purchase=await Post(owner,"/v1/decor/purchases",new{event_id=Guid.NewGuid(),item_id=item});
            check(purchase.StatusCode==409&&Codec.String(purchase.Body,"code")=="insufficient_sparks","E02bundle/published economic path authoritative, no free unowned purchase");
        }
        finally
        {
            using var wait=new CancellationTokenSource(TimeSpan.FromSeconds(60));try{await process.WaitForExitAsync(wait.Token);}catch{lifecycleUnknown=true;throw;}
            Console.WriteLine("E02_PUBLISHED_EXIT wait_receipt=true exit="+process.ExitCode);check(process.ExitCode==0,"E02bundle/bounded published process graceful exit0");
            if(!lifecycleUnknown)await Pg("stop");http.Dispose();check(!Listening(18202)&&!Listening(18203),"E02bundle/own listeners closed, failed/successful data retained");
        }
    }
}
