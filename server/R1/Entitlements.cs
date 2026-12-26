using System.Collections.Concurrent;

namespace Dvoroviki.R1;

public sealed record VerifiedPurchase(string Provider,string ReferenceHash,Guid AccountId,string ProductId,string State,string Effect);
public interface IEntitlementProvider
{
    Task<VerifiedPurchase?> Verify(string provider,string reference,Guid accountId,CancellationToken cancel=default);
    Task<IReadOnlyList<VerifiedPurchase>> Restore(Guid accountId,CancellationToken cancel=default);
}
public sealed class ClosedEntitlementProvider:IEntitlementProvider
{
    public Task<VerifiedPurchase?> Verify(string provider,string reference,Guid accountId,CancellationToken cancel=default)=>throw new ApiFault("provider_configuration_required",403);
    public Task<IReadOnlyList<VerifiedPurchase>> Restore(Guid accountId,CancellationToken cancel=default)=>throw new ApiFault("provider_configuration_required",403);
}
// Explicit injected test double. No public endpoint can mint or refund its opaque receipts.
public sealed class FixtureEntitlementProvider:IEntitlementProvider
{
    private readonly ConcurrentDictionary<string,VerifiedPurchase> receipts=[];
    public string Issue(Guid account,string product)
    {
        string effect=product switch{"fixture.cosmetic.ribbon"=>"cosmetic","fixture.story.album"=>"story",_=>throw new ArgumentException("Unknown fixture product")};
        string token=AuthCrypto.NewSecret(),hash=AuthCrypto.HashSecret(token);receipts[hash]=new VerifiedPurchase("fixture",hash,account,product,"active",effect);return token;
    }
    public void Refund(string reference)
    {string hash=AuthCrypto.HashSecret(reference);receipts[hash]=receipts[hash] with{State="refunded"};}
    public Task<VerifiedPurchase?> Verify(string provider,string reference,Guid accountId,CancellationToken cancel=default)
    {
        var purchase=receipts.GetValueOrDefault(AuthCrypto.HashSecret(reference));
        return Task.FromResult(provider=="fixture"&&purchase?.AccountId==accountId?purchase:null);
    }
    public Task<IReadOnlyList<VerifiedPurchase>> Restore(Guid accountId,CancellationToken cancel=default)=>Task.FromResult<IReadOnlyList<VerifiedPurchase>>(receipts.Values.Where(r=>r.AccountId==accountId).ToArray());
}
