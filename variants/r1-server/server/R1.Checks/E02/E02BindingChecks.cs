using Dvoroviki.R1;

namespace Dvoroviki.R1.Checks;

public sealed partial class E02SourceChecks
{
    private async Task ReceiptBinding()
    {
        await using var store=new MemoryStore();var clock=new FixtureClock(new DateTimeOffset(2026,10,22,1,0,0,TimeSpan.Zero));var legacy=E02Engine(store,clock,false);await legacy.Initialize();using var p=new FixtureIdentity();await FoundationChecks.Login(legacy,p);
        await SourceWalk(legacy,clock,p,500);await store.Transact(w=>{w.Leases.Values.Single().ReceiptId=Guid.NewGuid();return true;}); // Explicit damaged legacy-input fixture, never real data.
        var e=E02Engine(store,clock);await e.Initialize();var state=await FoundationChecks.Call(e,"GET","/v1/expeditions",p.Token);
        check(Codec.Long(state.Body,"total_weighted_progress")==0&&Codec.Long(state.Body,"unmapped_activity_receipts")==1,"E02/mismatched receipt-to-lease fence quarantines legacy source, never mints guessed progress");
    }
}
