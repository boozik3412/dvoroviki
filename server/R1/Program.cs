namespace Dvoroviki.R1;

public static class Program
{
    public static async Task<int> Main(string[] args)
    {
        if(args.Length!=6||args[0]!="--owned-fixture")
        {Console.Error.WriteLine("Usage: R1 --owned-fixture <content-dir> <balance-json> <pg-port> <owned-database> <contracts-dir>; loopback18190, synthetic only. PostgreSQL role=dv_r1_fixture; no credentials in argv.");return 2;}
        if(!int.TryParse(args[3],out int port)||port is <1024 or >65535){Console.Error.WriteLine("Invalid owned PG port");return 2;}
        await using var store=await PostgresStore.Open(new PostgresOptions("127.0.0.1",port,args[4],"dv_r1_fixture",null,"R1-SERVER-20261020-A01"));
        var engine=new R1Engine(store,TimeProvider.System,new R1Policy(),new WireContract(args[5]),new ContentCatalogue(args[1]),R1Balance.Load(args[2]));
        await engine.Initialize();await engine.RecoverConnections();
        await using var app=R1Host.Build(engine,AppContext.BaseDirectory);await app.RunAsync();return 0;
    }
}
