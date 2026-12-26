using Dvoroviki.R1;

namespace Dvoroviki.R1.Checks;

public sealed partial class E02SourceChecks(string root,Action<bool,string> check)
{
    public async Task Run()
    {
        await using var store=new MemoryStore();var clock=new FixtureClock(new DateTimeOffset(2026,10,22,1,0,0,TimeSpan.Zero));
        var engine=new R1Engine(store,clock,R1Policy.Approved(true),new WireContract(Path.Combine(root,"server/R1/Contracts")),
            new ContentCatalogue(Path.Combine(root,"server/R1/Inputs/Content-039d2771/content/r1-v001")),R1Balance.Load(Path.Combine(root,"data/balance.json")));
        await engine.Initialize();using var person=new FixtureIdentity();await FoundationChecks.Login(engine,person);
        var state=await FoundationChecks.Call(engine,"GET","/v1/expeditions",person.Token);
        check(state.StatusCode==200,"E02/new authoritative expedition state route available (actual="+state.StatusCode+")");
        await Journey();
        await MigrationAndConcurrency();
        await ReceiptBinding();
    }
}
