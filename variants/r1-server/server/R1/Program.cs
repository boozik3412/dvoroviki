namespace Dvoroviki.R1;

public static class Program
{
    public static async Task<int> Main(string[] args)
    {
        if(args.Length==2&&args[0]=="--local-playable")return await LocalPlayable.Run(args[1]);
        if(args.Length is <6 or >7||args[0] is not("--owned-fixture" or "--owned-e01" or "--owned-e02"))
        {Console.Error.WriteLine("Usage: R1 --owned-e02 <content-dir> <balance-json> 18203 <owned-E02-database> <contracts-dir> [--lifetime-seconds=1..3600]; loopback18202, synthetic only, CPU<=2. Historical entry modes are not renewed grants. Role=dv_r1_fixture; no credentials in argv.");return 2;}
        if(!int.TryParse(args[3],out int port)||port is <1024 or >65535){Console.Error.WriteLine("Invalid owned PG port");return 2;}
        bool e01=args[0]=="--owned-e01";
        bool e02=args[0]=="--owned-e02";int apiPort=e02?18202:e01?18197:18190;
        int lifetime=3600;
        if(args.Length==7&&(!(e01||e02)||!args[6].StartsWith("--lifetime-seconds=",StringComparison.Ordinal)||!int.TryParse(args[6][19..],out lifetime)||lifetime is <1 or >3600))return 2;
        if(e01&&(port!=18198||DateTimeOffset.UtcNow>=new DateTimeOffset(2026,10,24,23,59,0,TimeSpan.Zero)))return 2;
        if(e02)
        {
            if(port!=18203||DateTimeOffset.UtcNow>=new DateTimeOffset(2026,10,29,0,20,13,TimeSpan.Zero)||!OperatingSystem.IsWindows())return 2;
            using var process=System.Diagnostics.Process.GetCurrentProcess();long allowed=process.ProcessorAffinity.ToInt64(),chosen=0;int count=0;
            for(int bit=0;bit<63&&count<2;bit++)if((allowed&(1L<<bit))!=0){chosen|=1L<<bit;count++;}process.ProcessorAffinity=new IntPtr(chosen);
            Environment.SetEnvironmentVariable("DOTNET_PROCESSOR_COUNT","2");
        }
        if(e01||e02){using var free=new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback,apiPort);free.Start();free.Stop();}
        await using var store=await PostgresStore.Open(new PostgresOptions("127.0.0.1",port,args[4],"dv_r1_fixture",null,e02?"R1-SERVER-20261022-E02":e01?"R1-SERVER-20261021-E01":"R1-SERVER-20261020-A01"));
        var engine=new R1Engine(store,TimeProvider.System,e01||e02?R1Policy.Approved(e02):new R1Policy(),new WireContract(args[5]),new ContentCatalogue(args[1]),R1Balance.Load(args[2]));
        await engine.Initialize();await engine.RecoverConnections();
        await using var app=R1Host.Build(engine,AppContext.BaseDirectory,apiPort);
        if(e01||e02){using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(lifetime));await app.RunAsync(stop.Token);}else await app.RunAsync();return 0;
    }
}
