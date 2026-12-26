using System.Text.Json.Nodes;
using Dvoroviki.R1;

namespace Dvoroviki.R1.Checks;

public static class E02ResourceLedger
{
    public static void Claim(string root,string resource)
    {
        if(DateTimeOffset.UtcNow>=DateTimeOffset.Parse("2026-10-29T00:20:13Z"))throw new InvalidOperationException("E02 expired");
        if(resource is not("api" or "pg" or "session"))throw new InvalidOperationException("Unknown E02 resource");
        string path=Path.Combine(root,"reports/DV-R1-SERVER/E02/runtime-allocations.jsonl");
        int used=File.Exists(path)?File.ReadLines(path).Count(line=>Codec.String(StrictJson.Parse(System.Text.Encoding.UTF8.GetBytes(line)),"resource")==resource):0;
        if(used>=16)throw new InvalidOperationException("E02 cap exhausted: "+resource);
        File.AppendAllText(path,Codec.Obj(new{resource,allocation=used+1,utc=Codec.Utc(DateTimeOffset.UtcNow),authority="R1-SERVER-20261022-E02"}).ToJsonString()+"\n");
        Console.WriteLine("E02_ALLOCATED "+resource+"="+(used+1)+"/16");
    }
}
