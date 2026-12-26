using System.Text.Json.Nodes;

namespace Dvoroviki.R1;

public sealed partial class R1Engine
{
    private async Task<ApiReply> PurchaseRequest(string method,string path,string? bearer,JsonObject body)
    {
        AccountData proof=await store.Read(w=>Manage(w,Authenticate(w,bearer)));
        if(method=="GET"&&path=="/v1/purchases")return await store.Read(w=>
        {var a=Manage(w,Authenticate(w,bearer));return new ApiReply(200,Codec.Obj(new{entitlements=w.Entitlements.Values.Where(e=>e.AccountId==a.Id).Select(EntitlementView).ToArray()}));});
        if(method!="POST")throw new ApiFault("not_found",404);
        if(path=="/v1/purchases/verify")
        {
            wire.Validate("PurchaseVerify",body);
            if(Codec.String(body,"provider")=="fixture"&&(!policy.FixtureValues||policy.Mode!="internal_fixture"))throw new ApiFault("provider_configuration_required",403);
            // External/provider I/O happens outside the database transaction and is re-authorized before applying.
            VerifiedPurchase? verified=await entitlementProvider.Verify(Codec.String(body,"provider"),Codec.String(body,"receipt_ref"),proof.Id);
            if(verified is null||verified.AccountId!=proof.Id||verified.ProductId!=Codec.String(body,"product_id"))throw new ApiFault("purchase_invalid",403);
            return await store.Transact(w=>
            {
                var a=Manage(w,Authenticate(w,bearer));
                return Command(w,a.Id,path,body,next=>
                {
                    var account=next.Accounts[a.Id];Revision(account.Revision,body);var item=ApplyPurchase(next,account,verified);account.Revision++;
                    return new ApiReply(200,EntitlementView(item));
                });
            });
        }
        if(path=="/v1/purchases/restore")
        {
            wire.Validate("Empty",body);var verified=await entitlementProvider.Restore(proof.Id);
            if(verified.Any(v=>v.AccountId!=proof.Id))throw new ApiFault("purchase_invalid",403);
            return await store.Transact(w=>
            {var account=Manage(w,Authenticate(w,bearer));foreach(var item in verified)ApplyPurchase(w,account,item);account.Revision++;return new ApiReply(200,Codec.Obj(new{revision=account.Revision,status="restored_provider_state"}));});
        }
        throw new ApiFault("not_found",404);
    }
    private static JsonObject EntitlementView(EntitlementData e)=>Codec.Obj(new{entitlement_id=e.Id,product_id=e.ProductId,state=e.State,effect=e.Effect});
    private static EntitlementData ApplyPurchase(World w,AccountData account,VerifiedPurchase purchase)
    {
        if(purchase.AccountId!=account.Id||purchase.Effect is not("cosmetic" or "story")||purchase.State is not("active" or "refunded" or "revoked")||purchase.ReferenceHash.Length!=64)throw new ApiFault("purchase_invalid",403);
        string key=purchase.Provider+"|"+purchase.ReferenceHash;
        bool changed=false;
        if(!w.Entitlements.TryGetValue(key,out var entitlement))
        {entitlement=new EntitlementData{Id=Guid.CreateVersion7(),AccountId=account.Id,ProductId=purchase.ProductId,ProviderReferenceHash=purchase.ReferenceHash,Effect=purchase.Effect,State=purchase.State};w.Entitlements.Add(key,entitlement);changed=true;}
        else
        {
            if(entitlement.AccountId!=account.Id||entitlement.ProductId!=purchase.ProductId||entitlement.Effect!=purchase.Effect)throw new ApiFault("purchase_invalid",403);
            if(purchase.State!="active"||entitlement.State=="active"){changed=entitlement.State!=purchase.State;entitlement.State=purchase.State;} // Refunded/revoked reference cannot reactivate by replay.
        }
        if(changed)foreach(var profile in w.Profiles.Values.Where(p=>p.AccountId==account.Id)){profile.Revision++;if(entitlement.State!="active")profile.Equipped.RemoveAll(id=>id==entitlement.ProductId);}
        return entitlement; // Never edits XP, currency, clocks, stats, quota or meaningful days.
    }
    private static List<string> OwnedItems(World w,PlayerData p)=>p.Inventory.Concat(w.Entitlements.Values.Where(e=>e.AccountId==p.AccountId&&e.State=="active"&&e.Effect=="cosmetic").Select(e=>e.ProductId)).Distinct(StringComparer.Ordinal).ToList();
}
