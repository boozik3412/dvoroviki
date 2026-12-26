using System.Text.Json.Nodes;

namespace Dvoroviki.R1;

public sealed partial class R1Engine
{
    private ExpeditionCatalogue ExpeditionCatalog=>content.Expeditions;
    private ExpeditionProfileData Expedition(World w,PlayerData p)
    {
        var state=p.Expedition??=new ExpeditionProfileData();
        if(state.SchemaVersion!=1||state.MappingVersion!=ExpeditionCatalogue.Version)throw new ApiFault("upgrade_required");
        if(state.TotalWeightedProgress<0||p.Sparks<0)throw new ApiFault("state_unproven",503);
        if(!state.HistoryReconciled)
        {
            foreach(var receipt in w.Receipts.Values.Where(r=>r.ProfileId==p.Id&&r.Kind=="activity"&&r.Status=="accepted"&&r.Expedition>0))
                if(receipt.SourceKey.StartsWith("lease:",StringComparison.Ordinal)&&Guid.TryParseExact(receipt.SourceKey[6..],"D",out var id)&&w.Leases.TryGetValue(id,out var lease))AdvanceExpedition(p,lease,receipt);
            state.HistoryReconciled=true;
        }
        return state;
    }
    private void AdvanceExpedition(PlayerData p,LeaseData lease,ReceiptData receipt)
    {
        if(!policy.ExpeditionsEnabled||receipt.ProfileId!=p.Id||lease.ProfileId!=p.Id||receipt.Kind!="activity"||receipt.Status!="accepted"||receipt.Expedition<=0||receipt.SourceKey!="lease:"+lease.Id)return;
        var state=p.Expedition??=new ExpeditionProfileData();if(state.Sources.ContainsKey(receipt.Id))return;
        var region=ExpeditionCatalog.Region(lease.RegionId);bool linked=region is not null&&lease.ReceiptId==receipt.Id;
        state.Sources.Add(receipt.Id,new ExpeditionSourceData{LeaseId=lease.Id,RegionKey=region?.Key??lease.RegionId,WeightedDelta=receipt.Expedition,Mapped=linked});
        if(linked)state.TotalWeightedProgress=checked(state.TotalWeightedProgress+receipt.Expedition);
    }
    private void InitializeExpeditions(World w)
    {if(policy.ExpeditionsEnabled)foreach(var p in w.Profiles.Values)_=Expedition(w,p);}
    private bool RegionUnlocked(ExpeditionProfileData state,ExpeditionRegion region)=>region.Order==1||NodeResolved(state,ExpeditionCatalog.Nodes.Single(n=>n.Region.Order==region.Order-1&&n.Order==4));
    private static bool NodeResolved(ExpeditionProfileData state,ExpeditionNode node)=>state.Nodes.TryGetValue(node.Id,out var data)&&data.ReceiptId is not null;
    private string NodeState(ExpeditionProfileData state,ExpeditionNode node)
    {
        if(state.Nodes.TryGetValue(node.Id,out var existing))return existing.ReceiptId is null?"opened":"resolved";
        if(!RegionUnlocked(state,node.Region))return "locked_region";
        if(state.TotalWeightedProgress<(node.Region.Order-1)*5000L+node.Threshold)return "locked_progress";
        if(node.Order>1&&!NodeResolved(state,ExpeditionCatalog.Nodes.Single(n=>n.Region.Id==node.Region.Id&&n.Order==node.Order-1)))return "locked_previous";
        return "available";
    }
    private ExpeditionLoadout CaptureExpeditionLoadout(World w,PlayerData p)
    {
        var state=Expedition(w,p);return new ExpeditionLoadout{Heroes=Squad(p).Select(id=>{var gear=state.Gear.GetValueOrDefault(id);return new BoundHeroGear(id,gear?.ModuleItemId,gear?.TalismanItemId);}).ToList()};
    }
    private JsonObject ExpeditionView(World w,PlayerData p)
    {
        var state=Expedition(w,p);
        return Codec.Obj(new{revision=p.Revision,rules_version=ExpeditionCatalogue.Rules,mapping_version=ExpeditionCatalogue.Version,total_weighted_progress=state.TotalWeightedProgress,
            unmapped_activity_receipts=state.Sources.Values.Count(s=>!s.Mapped),regions=ExpeditionCatalog.Regions.Select(region=>new{region_id=region.Id,region_key=region.Key,title=region.Label,order=region.Order,
                state=RegionUnlocked(state,region)?ExpeditionCatalog.Nodes.Where(n=>n.Region.Id==region.Id).All(n=>NodeResolved(state,n))?"completed":"unlocked":"locked",
                progress=Math.Clamp(state.TotalWeightedProgress-(region.Order-1)*5000L,0,5000),nodes=ExpeditionCatalog.Nodes.Where(n=>n.Region.Id==region.Id).Select(n=>new{node_id=n.Id,runtime_event_id=n.EventId,order=n.Order,threshold=n.Threshold,state=NodeState(state,n),receipt_id=state.Nodes.GetValueOrDefault(n.Id)?.ReceiptId}).ToArray()}).ToArray()});
    }
    private JsonObject ExpeditionEventView(World w,PlayerData p,ExpeditionNode node,int? selectedReply=null)
    {
        var state=Expedition(w,p);if(!state.Nodes.TryGetValue(node.Id,out var opened))throw new ApiFault("node_not_open");var source=node.Source.Body["payload"]!.AsObject();
        return Codec.Obj(new{revision=p.Revision,node_id=node.Id,runtime_event_id=node.EventId,region_id=node.Region.Id,rules_version=ExpeditionCatalogue.Rules,mapping_version=ExpeditionCatalogue.Version,
            source_event_id=Codec.String(node.Source.Body,"event_id"),source_sha256=node.Source.Sha256,content_version=content.Version,production_usable=false,state=opened.ReceiptId is null?"opened":"resolved",
            title=Codec.String(source,"display_title"),panels=source["panels"],reply_variants=source["reply_variants"],outcome_text=Codec.String(source,"outcome_text"),story_fragment=source["story_fragment"],
            finds=node.FindIds.Select((id,n)=>new{item_id=id,category=Codec.String(source["guaranteed_finds"]![n]!.AsObject(),"category"),title=ExpeditionCatalog.Items[id].Title,already_owned=p.Inventory.Contains(id)}).ToArray(),
            selected_reply_order=selectedReply??opened.ChoiceOrder,repeat_available=opened.ReceiptId is not null,receipt_id=opened.ReceiptId});
    }
    private JsonObject InventoryView(World w,PlayerData p)
    {
        var state=Expedition(w,p);return Codec.Obj(new{revision=p.Revision,mapping_version=ExpeditionCatalogue.Version,item_ids=OwnedItems(w,p),
            items=ExpeditionCatalog.Items.Values.Where(i=>p.Inventory.Contains(i.Id)).Select(ItemView).ToArray(),equipment=p.Heroes.Select(h=>{var g=state.Gear.GetValueOrDefault(h.Id);return new BoundHeroGear(h.Id,g?.ModuleItemId,g?.TalismanItemId);}).ToArray()});
    }
    private static JsonObject ItemView(ExpeditionItem item)=>Codec.Obj(new{item_id=item.Id,kind=item.Kind,title=item.Title,placement=item.Placement,price_sparks=item.PriceSparks,source_catalog_id=item.SourceCatalogId,numeric_bonus=0,cash_price=0,art_state="not_delivered"});
    private JsonObject HeadquartersDecorView(World w,PlayerData p)
    {var state=Expedition(w,p);return Codec.Obj(new{revision=p.Revision,mapping_version=ExpeditionCatalogue.Version,placements=state.Placements.OrderBy(pair=>pair.Key,StringComparer.Ordinal).Select(pair=>new{item_id=pair.Key,placement=pair.Value}).ToArray()});}
    private ApiReply ExpeditionHttp(World w,PlayerData p,string method,string path,JsonObject body,Dictionary<string,string> query)
    {
        if(!policy.ExpeditionsEnabled)throw new ApiFault("expedition_feature_unavailable");var state=Expedition(w,p);
        if(method=="GET")
        {
            if(path=="/v1/expeditions")return new(200,ExpeditionView(w,p));
            if(path=="/v1/expeditions/capabilities")return new(200,Codec.Obj(new{rules_version=ExpeditionCatalogue.Rules,mapping_version=ExpeditionCatalogue.Version,features=new[]{"expeditions","node_events","find_inventory","hero_equipment","earned_decor","hq_placement"},region_count=3,node_count=12,decor_count=12,equipment_slots=new[]{"module","talisman"},numeric_bonus=0,production_usable=false}));
            if(path=="/v1/expeditions/catalogue")return new(200,ExpeditionCatalog.Mapping());
            if(path=="/v1/inventory")return new(200,InventoryView(w,p));
            if(path=="/v1/decor/catalog")return new(200,Codec.Obj(new{revision=p.Revision,mapping_version=ExpeditionCatalogue.Version,production_usable=false,items=ExpeditionCatalog.Items.Values.Where(i=>i.Kind=="decor").Select(i=>{var view=ItemView(i);view["owned"]=p.Inventory.Contains(i.Id);return view;}).ToArray()}));
            if(path=="/v1/headquarters/decor")return new(200,HeadquartersDecorView(w,p));
            string[] parts=path.Split('/',StringSplitOptions.RemoveEmptyEntries);
            if(parts.Length==4&&parts[1]=="expeditions"&&parts[2]=="activity"&&Guid.TryParseExact(parts[3],"D",out Guid leaseId))
            {
                if(!w.Leases.TryGetValue(leaseId,out var lease)||lease.ProfileId!=p.Id)throw new ApiFault("not_found",404);
                var region=ExpeditionCatalog.Region(lease.RegionId);return new(200,Codec.Obj(new{lease_id=lease.Id,region_key=lease.RegionId,region_id=region?.Id,
                    loadout_binding_state=lease.ExpeditionLoadout is null?"legacy_unbound":"bound",mapping_version=lease.ExpeditionLoadout?.MappingVersion,
                    heroes=lease.ExpeditionLoadout?.Heroes??[]}));
            }
            if(parts.Length==4&&parts[1]=="expeditions"&&parts[2]=="events"&&Guid.TryParseExact(parts[3],"D",out Guid eventId))
            {var node=ExpeditionCatalog.Nodes.SingleOrDefault(n=>n.EventId==eventId)??throw new ApiFault("not_found",404);int? selected=query.TryGetValue("reply_order",out var raw)?int.Parse(raw,System.Globalization.CultureInfo.InvariantCulture):null;return new(200,ExpeditionEventView(w,p,node,selected));}
        }
        if(method!="POST")throw new ApiFault("not_found",404);
        return Command(w,p.Id,path,body,next=>
        {
            var player=next.Profiles[p.Id];var data=Expedition(next,player);string[] parts=path.Split('/',StringSplitOptions.RemoveEmptyEntries);
            if(parts.Length==5&&parts[1]=="expeditions"&&parts[2]=="nodes"&&parts[4]=="open"&&Guid.TryParseExact(parts[3],"D",out Guid nodeId))
            {
                var node=ExpeditionCatalog.Nodes.SingleOrDefault(n=>n.Id==nodeId)??throw new ApiFault("not_found",404);
                if(data.Nodes.ContainsKey(node.Id))return new(200,ExpeditionEventView(next,player,node));
                Revision(player.Revision,body);string current=NodeState(data,node);if(current!="available")throw new ApiFault(current=="locked_region"?"region_locked":current=="locked_previous"?"previous_node_required":"node_threshold_required");
                data.Nodes.Add(node.Id,new(){Opened=Now});player.Revision++;return new(200,ExpeditionEventView(next,player,node));
            }
            if(parts.Length==5&&parts[1]=="expeditions"&&parts[2]=="events"&&parts[4]=="resolve"&&Guid.TryParseExact(parts[3],"D",out Guid runtimeEvent))
            {
                var node=ExpeditionCatalog.Nodes.SingleOrDefault(n=>n.EventId==runtimeEvent)??throw new ApiFault("not_found",404);if(!data.Nodes.TryGetValue(node.Id,out var opened))throw new ApiFault("node_not_open");
                return ExpeditionOperationCommand(next,player,body,"expedition_node:"+node.Id,()=>
                {
                    if(opened.ReceiptId is not null)throw new ApiFault("node_already_resolved");int choice=(int)Codec.Long(body,"reply_order");var detail=new ExpeditionOperation{Kind="expedition_node",RegionId=node.Region.Id,NodeId=node.Id,RuntimeEventId=node.EventId,ChoiceOrder=choice,WalletAfter=player.Sparks};
                    for(int n=0;n<node.FindIds.Length;n++){string item=node.FindIds[n];bool added=!player.Inventory.Contains(item);if(added)player.Inventory.Add(item);detail.Finds.Add(new(item,Codec.String(node.Source.Body["payload"]!["guaranteed_finds"]![n]!.AsObject(),"category"),added));}
                    var receipt=GrantExpeditionOperation(next,player,body,"expedition_node:"+node.Id,detail,"node_find_no_extra_progress");opened.ReceiptId=receipt.Id;opened.ChoiceOrder=choice;return receipt;
                });
            }
            if(path=="/v1/decor/purchases")
            {
                string item=Codec.Id(body,"item_id").ToString("D");var catalogue=DecorItem(item);
                return ExpeditionOperationCommand(next,player,body,"decor_purchase:"+item,()=>
                {
                    bool owned=player.Inventory.Contains(item);long spend=owned?0:catalogue.PriceSparks;if(player.Sparks<spend)throw new ApiFault("insufficient_sparks");player.Sparks-=spend;if(!owned)player.Inventory.Add(item);
                    var receipt=GrantExpeditionOperation(next,player,body,"decor_purchase:"+item,new(){Kind="decor_purchase",ItemId=item,SpentSparks=spend,WalletAfter=player.Sparks},owned?"already_owned_no_charge":"permanent_decor_purchase");data.DecorPurchases[item]=receipt.Id;return receipt;
                });
            }
            if(path is "/v1/headquarters/decor/place" or "/v1/headquarters/decor/remove")
            {
                string item=Codec.Id(body,"item_id").ToString("D");var catalogue=DecorItem(item);bool placing=path.EndsWith("place",StringComparison.Ordinal);string source=(placing?"decor_place:":"decor_remove:")+Codec.Id(body,"event_id");
                return ExpeditionOperationCommand(next,player,body,source,()=>
                {
                    if(!player.Inventory.Contains(item))throw new ApiFault("item_not_owned",403);string? placement=placing?Codec.String(body,"placement"):null;
                    if(placing){if(placement!=catalogue.Placement)throw new ApiFault("placement_incompatible",400);data.Placements[item]=placement??throw new ApiFault("invalid_schema",400);}else data.Placements.Remove(item);
                    return GrantExpeditionOperation(next,player,body,source,new(){Kind=placing?"decor_place":"decor_remove",ItemId=item,Placement=placement,WalletAfter=player.Sparks},"cosmetic_only");
                });
            }
            if(path=="/v1/inventory/equip")
            {
                Guid hero=Codec.Id(body,"hero_id");string source="hero_equipment:"+Codec.Id(body,"event_id");
                return ExpeditionOperationCommand(next,player,body,source,()=>
                {
                    if(player.Heroes.All(h=>h.Id!=hero))throw new ApiFault("hero_not_owned",403);
                    string? module=EquipmentItem(player,body,"module_item_id","module"),talisman=EquipmentItem(player,body,"talisman_item_id","talisman");
                    if(next.Leases.Values.Any(l=>l.ProfileId==p.Id&&l.ReceiptId is null&&l.Expires>Now)||next.Tickets.Values.Any(t=>t.ProfileId==p.Id&&t.ReceiptId is null&&t.Expires>Now)||next.Matches.Values.Any(m=>m.State is "running" or "waiting" or "ready"&&m.Seats.Any(s=>s.ProfileId==p.Id)))throw new ApiFault("activity_in_progress");
                    data.Gear[hero]=new(){ModuleItemId=module,TalismanItemId=talisman};return GrantExpeditionOperation(next,player,body,source,new(){Kind="hero_equipment",HeroGear=new(hero,module,talisman),WalletAfter=player.Sparks},"powerless_equipment");
                });
            }
            throw new ApiFault("not_found",404);
        });
    }
    private ExpeditionItem DecorItem(string id)=>ExpeditionCatalog.Items.TryGetValue(id,out var item)&&item.Kind=="decor"?item:throw new ApiFault("decor_item_invalid",400);
    private string? EquipmentItem(PlayerData p,JsonObject body,string field,string kind)
    {
        if(body[field] is null)return null;string id=Codec.Id(body,field).ToString("D");if(!p.Inventory.Contains(id))throw new ApiFault("item_not_owned",403);
        if(!ExpeditionCatalog.Items.TryGetValue(id,out var item)||item.Kind!=kind)throw new ApiFault("equipment_slot_incompatible",400);return id;
    }
    private static string ExpeditionBusinessHash(JsonObject body,string source)
    {var normalized=(JsonObject)body.DeepClone();normalized["source_key"]=source;return EventHash(normalized);}
    private ApiReply ExpeditionOperationCommand(World w,PlayerData p,JsonObject body,string source,Func<ReceiptData> action)
    {
        Guid eventId=Codec.Id(body,"event_id");string hash=ExpeditionBusinessHash(body,source);
        var receipt=w.Receipts.Values.SingleOrDefault(r=>r.ProfileId==p.Id&&r.SourceKey==source);
        receipt??=w.Receipts.Values.SingleOrDefault(r=>r.ProfileId==p.Id&&r.EventId==eventId);
        if(receipt is not null){if(receipt.SourceKey!=source||receipt.PayloadHash!=hash)throw new ApiFault("duplicate_payload");return new(200,ReceiptView(receipt));}
        Revision(p.Revision,body);return new(200,ReceiptView(action()));
    }
    private ReceiptData GrantExpeditionOperation(World w,PlayerData p,JsonObject body,string source,ExpeditionOperation operation,string reason)
    {
        var receipt=Grant(w,p,Codec.Id(body,"event_id"),source,operation.Kind,0,0,0,0,[reason],Squad(p),p.ActiveHeroId,Codec.Day(Now),ExpeditionBusinessHash(body,source),rewardState:"granted",rulesVersion:ExpeditionCatalogue.Rules);
        receipt.Operation=operation;return receipt;
    }
}
