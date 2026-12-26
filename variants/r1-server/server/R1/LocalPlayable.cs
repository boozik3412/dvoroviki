using System.Diagnostics;
using System.ComponentModel;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Npgsql;

namespace Dvoroviki.R1;

// Local operator configuration, NOT a new wire contract or an authorization grant.
public sealed record PlayableConfig(string Lane,string Root,string Bundle,string ManifestSha256,string Session,int LifetimeSeconds=600,string? OutputRoot=null)
{
    public string Marker=>"DV-PLAYABLE-"+Lane+"-20261027";
    public int ApiPort=>Lane=="S01"?18310:18314;
    public int PgPort=>Lane=="S01"?18311:18315;
    public string Database=>Lane=="S01"?"dv_playable_s01":"dv_playable_c08";
    public string Data=>Path.Combine(Root,"pgdata");
    public string OutputDirectory=>OutputRoot??Root;
    public string Control=>Path.Combine(OutputDirectory,"control",Session);
    public string StopFile=>Path.Combine(Control,"stop");
    public static readonly DateTimeOffset Expiry=DateTimeOffset.Parse("2026-11-07T23:59:59Z",System.Globalization.CultureInfo.InvariantCulture);
    public void Validate(DateTimeOffset now)
    {
        if(!OperatingSystem.IsWindows()||Lane is not("S01" or "C08")||LifetimeSeconds is <1 or >1800||now.AddSeconds(LifetimeSeconds+120)>Expiry)
            throw new InvalidOperationException("PLAYABLE_CONFIG: lane/platform/lifetime/expiry mismatch");
        string allowed=Lane=="S01"?"X:/DvorovikiBuilds/dv-playable-s01-20261027":"X:/DvorovikiBuilds/dv-playable-c08-20261027/server";
        if(!string.Equals(Path.GetFullPath(Root).TrimEnd(Path.DirectorySeparatorChar),Path.GetFullPath(allowed),StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("PLAYABLE_CONFIG: exact owned data root required");
        if(OutputRoot is not null&&(Lane!="S01"||!string.Equals(Path.GetFullPath(OutputRoot).TrimEnd(Path.DirectorySeparatorChar),Path.GetFullPath(Path.Combine(allowed,"fix01")),StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("PLAYABLE_CONFIG: exact owned FIX01 output directory required");
        if(Session.Length is <1 or >60||Session.Any(c=>!(char.IsAsciiLetterOrDigit(c)||c=='-'))||ManifestSha256.Length!=64||ManifestSha256.Any(c=>!Uri.IsHexDigit(c)))
            throw new InvalidOperationException("PLAYABLE_CONFIG: invalid session/manifest pin");
        if(File.Exists(Path.Combine(Root,"UNKNOWN"))||File.Exists(Path.Combine(OutputDirectory,"UNKNOWN")))throw new InvalidOperationException("PLAYABLE_ENV: own lifecycle UNKNOWN; affected starts stopped");
        if(!Directory.Exists(Bundle)||!File.Exists(Path.Combine(Data,"PG_VERSION")))throw new InvalidOperationException("PLAYABLE_ENV: missing frozen bundle or initialized own data; no implicit init/reset");
        // This entry owns API only. PG is separately controlled by the lane operator's pinned pg_ctl.
        for(DirectoryInfo? d=new(Path.GetFullPath(Root));d is not null&&d.FullName.Length>=Path.GetPathRoot(Root)!.Length;d=d.Parent)
            if(d.Exists&&d.Attributes.HasFlag(FileAttributes.ReparsePoint))throw new InvalidOperationException("PLAYABLE_CONFIG: reparse-point data root refused");
        if(new DirectoryInfo(Data).Attributes.HasFlag(FileAttributes.ReparsePoint))throw new InvalidOperationException("PLAYABLE_ENV: linked data refused");
        foreach(string directory in new[]{OutputDirectory,Path.Combine(OutputDirectory,"control")})
            if(Directory.Exists(directory)&&new DirectoryInfo(directory).Attributes.HasFlag(FileAttributes.ReparsePoint))throw new InvalidOperationException("PLAYABLE_CONFIG: linked output/control refused");
        string ownership=Path.Combine(OutputDirectory,"PG-OWNERSHIP.json");
        if(!File.Exists(ownership))throw new InvalidOperationException("PLAYABLE_ENV: explicit own PG controller receipt required");
        var pg=JsonNode.Parse(File.ReadAllText(ownership))!.AsObject();
        if(pg["state"]?.GetValue<string>()!="OWNED_PG_CTL_START_EXIT0"||pg["lane"]?.GetValue<string>()!=Lane||pg["data"]?.GetValue<string>()!=Path.GetFullPath(Data)||pg["port"]?.GetValue<int>()!=PgPort)
            throw new InvalidOperationException("PLAYABLE_ENV: own PG controller binding mismatch; no process adoption");
        if(Directory.Exists(Control))throw new InvalidOperationException("PLAYABLE_CONFIG: session already used; preserve evidence and choose a new session");
    }
}

public static class LocalPlayable
{
    public const string ContractHash="a7fd5fe9faa613a98bf0e6d4b2e701a894b7bde4432fecea30e31510e11d74d3";
    public const string PgBin="X:/Program Files/PostgreSQL/17/bin";
    public static string Hash(string path)=>Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)));
    public static void Json(string path,object value)=>File.WriteAllText(path,JsonSerializer.Serialize(value,new JsonSerializerOptions{WriteIndented=true}));
    public static void VerifyBundle(PlayableConfig c)
    {
        string manifest=Path.Combine(c.Bundle,"MANIFEST.json");
        if(Hash(manifest)!=c.ManifestSha256)throw new InvalidOperationException("PLAYABLE_PIN: bundle manifest mismatch");
        var doc=JsonNode.Parse(File.ReadAllText(manifest))!.AsObject();
        foreach(var f in doc["files"]!.AsArray())
        {
            string relative=f!["path"]!.GetValue<string>(),target=Path.GetFullPath(Path.Combine(c.Bundle,relative));
            if(!target.StartsWith(Path.GetFullPath(c.Bundle)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)||Hash(target)!=f["sha256"]!.GetValue<string>())
                throw new InvalidOperationException("PLAYABLE_PIN: published file mismatch: "+relative);
        }
        if(Hash(Path.Combine(c.Bundle,"Contracts/contract-v1.3-e02-loadout02.json"))!=ContractHash||
           Hash(typeof(LocalPlayable).Assembly.Location)!=Hash(Path.Combine(c.Bundle,"R1.dll")))
            throw new InvalidOperationException("PLAYABLE_PIN: executing host/immutable E02 contract mismatch");
        foreach(var pin in new Dictionary<string,string>{["postgres.exe"]="94a8ea85cffd4a15c21290ca555a06438d3f7621b001bea6b1373c210d5a1746",["pg_ctl.exe"]="fc644446b0236e623e3e6fe2699446259efb8e61bd9aba838d6394a2be6987b8"})
            if(Hash(Path.Combine(PgBin,pin.Key))!=pin.Value)throw new InvalidOperationException("PLAYABLE_PIN: existing PG17 executable drift");
    }
    public static void FreePort(int port){using var listener=new TcpListener(IPAddress.Loopback,port);listener.Start();listener.Stop();}
    public static FileStream AcquireControl(PlayableConfig c)
    {
        // Validate before ALL filesystem effects. Rechecking existence is only a fast rejection;
        // CreateDirectoryW (not idempotent Directory.CreateDirectory) decides the concurrent winner.
        c.Validate(DateTimeOffset.UtcNow);VerifyBundle(c);
        Directory.CreateDirectory(Path.GetDirectoryName(c.Control)!);
        if(!CreateDirectoryW(Path.GetFullPath(c.Control),IntPtr.Zero))
        {
            int error=Marshal.GetLastWin32Error();
            if(error==183)throw new InvalidOperationException("PLAYABLE_CONFIG: session acquired by another owner; preserve evidence");
            throw new Win32Exception(error);
        }
        // A held nonshared marker keeps cooperative starts from owning/using this session.
        // If marker open fails, no ownership is returned and no final status may be written.
        return new FileStream(Path.Combine(c.Control,".owner"),FileMode.CreateNew,FileAccess.Write,FileShare.None);
    }
    [DllImport("kernel32.dll",EntryPoint="CreateDirectoryW",CharSet=CharSet.Unicode,SetLastError=true)]
    [return:MarshalAs(UnmanagedType.Bool)] private static extern bool CreateDirectoryW(string path,IntPtr securityAttributes);
    public static async Task<int> Run(string configPath)
    {
        if(!OperatingSystem.IsWindows()){Console.Error.WriteLine("PLAYABLE_CONFIG: Windows required");return 2;}
        PlayableConfig? c=null;FileStream? ownedControl=null;bool started=false;int result=0;
        try
        {
            c=JsonSerializer.Deserialize<PlayableConfig>(File.ReadAllText(configPath))??throw new InvalidOperationException("PLAYABLE_CONFIG: empty JSON");
            c.Validate(DateTimeOffset.UtcNow);VerifyBundle(c);FreePort(c.ApiPort);
            if(!OperatingSystem.IsWindows())throw new InvalidOperationException("PLAYABLE_CONFIG: Windows required");
            using var current=Process.GetCurrentProcess();current.ProcessorAffinity=new IntPtr(3);
            Environment.SetEnvironmentVariable("DOTNET_PROCESSOR_COUNT","2");
            await using(var connection=new NpgsqlConnection(new NpgsqlConnectionStringBuilder{Host="127.0.0.1",Port=c.PgPort,Database="postgres",Username="dv_r1_fixture",Pooling=false,Timeout=2,CommandTimeout=10}.ConnectionString))
            {
                await connection.OpenAsync();
                await using(var directory=new NpgsqlCommand("SELECT current_setting('data_directory')",connection))
                    if(!string.Equals(Path.GetFullPath((string)(await directory.ExecuteScalarAsync()??"")),Path.GetFullPath(c.Data),StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("PLAYABLE_PG: connected data directory differs from own controller binding; no database effects");
                ownedControl=AcquireControl(c);
                await using var exists=new NpgsqlCommand("SELECT count(*) FROM pg_database WHERE datname=$1",connection);exists.Parameters.AddWithValue(c.Database);
                if((long)(await exists.ExecuteScalarAsync()??0L)==0)
                {await using var create=new NpgsqlCommand(c.Lane=="S01"?"CREATE DATABASE dv_playable_s01":"CREATE DATABASE dv_playable_c08",connection);await create.ExecuteNonQueryAsync();}
            }
            await using var store=await PostgresStore.Open(new PostgresOptions("127.0.0.1",c.PgPort,c.Database,"dv_r1_fixture",null,c.Marker));
            var engine=new R1Engine(store,TimeProvider.System,R1Policy.Approved(true),new WireContract(Path.Combine(c.Bundle,"Contracts")),new ContentCatalogue(Path.Combine(c.Bundle,"content/r1-v001")),R1Balance.Load(Path.Combine(c.Bundle,"balance.json")));
            await engine.Initialize();await engine.RecoverConnections();
            await using var app=R1Host.Build(engine,c.Bundle,c.ApiPort);
            using var lifetime=new CancellationTokenSource(TimeSpan.FromSeconds(c.LifetimeSeconds));
            await app.StartAsync(lifetime.Token);
            started=true;
            using(var http=new HttpClient{BaseAddress=new Uri("http://127.0.0.1:"+c.ApiPort),Timeout=TimeSpan.FromSeconds(10)})
            {
                var health=JsonNode.Parse(await http.GetStringAsync("/health/live"));var caps=JsonNode.Parse(await http.GetStringAsync("/v1/capabilities"));
                Json(Path.Combine(c.Control,"READY.json"),new{state="RUNNING_SYNTHETIC_LOOPBACK",lane=c.Lane,api=http.BaseAddress,contract_revision="r1-wire-1.3.0-e02.2-team-loadout01",contract_sha256=ContractHash,manifest_sha256=c.ManifestSha256,health,capabilities=caps,pid=Environment.ProcessId,postgres="SEPARATE_OWN_PG_CTL_CONTROLLER",stop_file=c.StopFile,deadline_utc=DateTimeOffset.UtcNow.AddSeconds(c.LifetimeSeconds)});
            }
            Console.WriteLine("PLAYABLE_READY lane="+c.Lane+" api=127.0.0.1:"+c.ApiPort+" contract=r1-wire-1.3.0-e02.2-team-loadout01 synthetic_only=true");
            try{while(!lifetime.IsCancellationRequested&&!File.Exists(c.StopFile))await Task.Delay(200,lifetime.Token);}catch(OperationCanceledException)when(lifetime.IsCancellationRequested){}
            using var shutdown=new CancellationTokenSource(TimeSpan.FromSeconds(15));await app.StopAsync(shutdown.Token);
        }
        catch(Exception e)
        {
            // Safe diagnostics only: no config values, connection strings, auth/session data or private snapshots.
            string diagnostic=e is InvalidOperationException&&e.Message.StartsWith("PLAYABLE_",StringComparison.Ordinal)?e.Message:e.GetType().Name;
            Console.Error.WriteLine("PLAYABLE_FAILED "+diagnostic);result=2;
        }
        finally
        {
            try
            {
                if(ownedControl is not null&&c is not null)
                {
                    string path=Path.Combine(Path.GetDirectoryName(ownedControl.Name)!,"STOPPED.json");
                    using var status=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.Read);
                    JsonSerializer.Serialize(status,new{state="API_STOPPED",started,retained_data=c.Data,api_stopped=true,exit_code=result,postgres="STOP_SEPARATELY_WITH_OWN_CONTROLLER"});
                }
            }
            finally{ownedControl?.Dispose();}
        }
        return result;
    }
}

// Small local-fixture lifecycle seam: original handle, immediate drains, bounded wait; no kill or PID reconstruction.
public sealed class LocalNative : IAsyncDisposable
{
    private readonly Process process=new();
    private readonly FileStream stdout,stderr;
    private readonly Task outDrain,errDrain;
    private readonly DateTimeOffset deadline;
    private readonly string receipt;
    private readonly long? handle;
    private readonly DateTime? start;
    private bool finished;
    private int? exit;
    public bool HasExited=>process.HasExited;
    public int Id=>process.Id;
    public LocalNative(string executable,string[] args,string logDirectory,string label,int seconds)
    {
        Directory.CreateDirectory(logDirectory);receipt=Path.Combine(logDirectory,label+".process.json");
        if(File.Exists(receipt))throw new InvalidOperationException("PLAYABLE_CONFIG: native receipt already exists");
        stdout=new FileStream(Path.Combine(logDirectory,label+".stdout.log"),FileMode.CreateNew,FileAccess.Write,FileShare.Read);
        stderr=new FileStream(Path.Combine(logDirectory,label+".stderr.log"),FileMode.CreateNew,FileAccess.Write,FileShare.Read);
        process.StartInfo=new ProcessStartInfo(executable){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,WorkingDirectory=logDirectory};
        foreach(string arg in args)process.StartInfo.ArgumentList.Add(arg);
        process.StartInfo.Environment["DOTNET_PROCESSOR_COUNT"]="2";
        deadline=DateTimeOffset.UtcNow.AddSeconds(seconds);if(deadline>PlayableConfig.Expiry)deadline=PlayableConfig.Expiry;
        if(!process.Start())throw new InvalidOperationException("PLAYABLE_ENV: native start false");
        // Drains start before optional receipt/identity observation. Reporting never abandons the retained object.
        outDrain=process.StandardOutput.BaseStream.CopyToAsync(stdout);errDrain=process.StandardError.BaseStream.CopyToAsync(stderr);
        try{handle=process.Handle.ToInt64();start=process.StartTime.ToUniversalTime();LocalPlayable.Json(receipt,new{state="RUNNING",pid=process.Id,original_handle=handle,start_utc=start,deadline_utc=deadline,executable,args});}
        catch(Exception e)when(e is IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {Console.Error.WriteLine("PLAYABLE_IDENTITY_OR_REPORT_FAILED: retained native wait/drain still required");}
    }
    public async Task<int> Finish(int maxWaitSeconds=1800)
    {
        if(finished)return exit!.Value;
        TimeSpan remaining=deadline-DateTimeOffset.UtcNow;if(remaining>TimeSpan.FromSeconds(maxWaitSeconds))remaining=TimeSpan.FromSeconds(maxWaitSeconds);if(remaining<TimeSpan.FromSeconds(1))remaining=TimeSpan.FromSeconds(1);
        using var bound=new CancellationTokenSource(remaining);await process.WaitForExitAsync(bound.Token);
        await Task.WhenAll(outDrain,errDrain).WaitAsync(TimeSpan.FromSeconds(10));await stdout.DisposeAsync();await stderr.DisposeAsync();
        exit=process.ExitCode;finished=true;
        if(handle is null||start is null)throw new InvalidOperationException("PLAYABLE_COMPLETION_UNKNOWN: original native identity missing after bounded terminal wait/drain");
        LocalPlayable.Json(receipt,new{state="KNOWN_TERMINAL",pid=process.Id,original_handle=handle,start_utc=start,exit_code=exit,exit_wait_observed=true,drains_complete=true,finished_utc=DateTimeOffset.UtcNow});
        return exit.Value;
    }
    public async ValueTask DisposeAsync(){if(!finished)await Finish();process.Dispose();}
}
