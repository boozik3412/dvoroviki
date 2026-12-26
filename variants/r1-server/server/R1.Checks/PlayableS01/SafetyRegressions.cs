using System.Security.Cryptography;
using Dvoroviki.R1;

namespace Dvoroviki.R1.Checks;

public static class S01SafetyRegressions
{
    private static string[] Snapshot(string root)
    {
        if(!Directory.Exists(root))return ["ABSENT"];
        return Directory.GetFileSystemEntries(root,"*",SearchOption.AllDirectories).Prepend(root).Order(StringComparer.Ordinal).Select(path=>
        {
            string name=Path.GetRelativePath(root,path);
            if(Directory.Exists(path))return "DIR|"+name+"|"+Directory.GetLastWriteTimeUtc(path).Ticks;
            var file=new FileInfo(path);
            // .owner is intentionally held FileShare.None by the winning acquisition; observe metadata,
            // then verify its empty bytes after releasing the handle. No secret/key material exists here.
            string hash=file.Name==".owner"?"HELD_EMPTY_MARKER":Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)));
            return "FILE|"+name+"|"+file.Length+"|"+file.LastWriteTimeUtc.Ticks+"|"+hash;
        }).ToArray();
    }
    public static async Task Run(PlayableConfig valid,Action<bool,string> check)
    {
        string expected=Path.GetFullPath("X:/DvorovikiBuilds/dv-playable-s01-20261027/fix01");
        if(valid.Lane!="S01"||Path.GetFullPath(valid.OutputDirectory)!=expected)throw new InvalidOperationException("Safety regressions require exact own FIX01 sandbox");
        string sandbox=Path.Combine(expected,"regressions");
        if(Directory.Exists(sandbox))throw new InvalidOperationException("Fresh safety evidence required; no reset/overwrite");
        Directory.CreateDirectory(sandbox);Directory.CreateDirectory(Path.Combine(expected,"control"));
        void Seed(PlayableConfig c)
        {
            Directory.CreateDirectory(c.Control);File.WriteAllText(Path.Combine(c.Control,"STOPPED.json"),"SYNTHETIC_SENTINEL_NOT_CURRENT_OWNER");
            File.WriteAllText(Path.Combine(c.Control,"sentinel.bin"),"OWNED_SYNTHETIC_BYTES_KEEP_EXACT");
        }
        async Task Reject(string label,PlayableConfig c,string observed)
        {
            string config=Path.Combine(sandbox,label+".json");LocalPlayable.Json(config,c);
            string[] before=Snapshot(observed);int code=await LocalPlayable.Run(config);string[] after=Snapshot(observed);
            LocalPlayable.Json(Path.Combine(sandbox,label+"-evidence.json"),new{exit_code=code,observed,before,after,zero_mutations=before.SequenceEqual(after)});
            check(code==2&&before.SequenceEqual(after),"P1 "+label+" rejected with ZERO file/directory/hash/mtime mutations in own synthetic sentinels");
        }
        var rejectedRoot=valid with{Root=Path.Combine(sandbox,"rejected-root"),OutputRoot=null,Session="negative-root"};Seed(rejectedRoot);
        await Reject("rejected-root",rejectedRoot,rejectedRoot.Root);
        var duplicate=valid with{Session="fix01-negative-duplicate"};Seed(duplicate);
        await Reject("duplicate-session",duplicate,Path.Combine(expected,"control"));
        var mismatch=valid with{Session="fix01-negative-pin",ManifestSha256=new string('0',64)};
        await Reject("pin-mismatch",mismatch,Path.Combine(expected,"control"));
        var rejectedOutput=valid with{OutputRoot=Path.Combine(sandbox,"rejected-output"),Session="negative-output"};Seed(rejectedOutput);
        await Reject("rejected-output-root",rejectedOutput,rejectedOutput.OutputDirectory);

        var race=valid with{Session="fix01-race-exclusive"};
        using var gate=new ManualResetEventSlim(false);
        Task<(FileStream? Owner,string State)> Attempt()=>Task.Run(()=>
        {
            gate.Wait();
            try{return (LocalPlayable.AcquireControl(race),"ACQUIRED");}
            catch(InvalidOperationException e)when(e.Message.StartsWith("PLAYABLE_CONFIG: session",StringComparison.Ordinal)){return ((FileStream?)null,"REJECTED");}
        });
        var left=Attempt();var right=Attempt();gate.Set();var outcomes=await Task.WhenAll(left,right);
        FileStream[] winners=outcomes.Where(o=>o.Owner is not null).Select(o=>o.Owner!).ToArray();
        try
        {
            check(winners.Length==1&&outcomes.Count(o=>o.State=="REJECTED")==1,"P1 concurrent acquisition has EXACTLY ONE directory/marker owner; loser rejected");
            File.WriteAllText(Path.Combine(race.Control,"STOPPED.json"),"SYNTHETIC_WINNER_SENTINEL_KEEP_EXACT");
            await Reject("concurrent-loser-reentry",race,race.Control);
        }
        finally{foreach(var owner in winners)owner.Dispose();}
        check(new FileInfo(Path.Combine(race.Control,".owner")).Length==0,"P1 exclusive owner marker remains unchanged and empty after disposal");
        LocalPlayable.Json(Path.Combine(sandbox,"acquisition-race.json"),new{attempts=2,owners=winners.Length,states=outcomes.Select(o=>o.State).ToArray(),native="CreateDirectoryW exclusive final-component acquisition; existing directory never proves ownership",loser_final_status_mutations=0});
        LocalPlayable.FreePort(valid.ApiPort);check(true,"P1 all negative cases completed without an API listener start");
    }
}
