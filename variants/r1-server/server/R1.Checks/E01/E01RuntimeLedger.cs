using System.Text.Json.Nodes;
using Dvoroviki.R1;

namespace Dvoroviki.R1.Checks;

// Append-only allocation receipts. A failed start consumes its allocation; never infer a reset.
public static class E01RuntimeLedger
{
    public static void Claim(string root,string resource)
    {
        if(DateTimeOffset.UtcNow>=DateTimeOffset.Parse("2026-10-24T23:59:00Z"))throw new InvalidOperationException("E01 authority expired");
        if(resource is not("api" or "pg" or "session"))throw new InvalidOperationException("Unknown resource");
        string path=Path.Combine(root,"reports/DV-R1-SERVER/E01/runtime-allocations.jsonl");
        int count=File.Exists(path)?File.ReadLines(path).Count(line=>Codec.String(StrictJson.Parse(System.Text.Encoding.UTF8.GetBytes(line)),"resource")==resource):0;
        if(count>=16)throw new InvalidOperationException("E01 resource exhausted: "+resource);
        File.AppendAllText(path,Codec.Obj(new{resource,allocation=count+1,utc=Codec.Utc(DateTimeOffset.UtcNow),authority="R1-SERVER-20261021-E01"}).ToJsonString()+"\n");
        Console.WriteLine("E01_RESOURCE_ALLOCATED "+resource+"="+(count+1)+"/16");
    }
}
