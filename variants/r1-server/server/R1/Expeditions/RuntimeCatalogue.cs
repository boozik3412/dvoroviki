using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace Dvoroviki.R1;

public sealed record FrozenCard(string Path,string Sha256,JsonObject Body);
public sealed record ExpeditionRegion(Guid Id,string Key,string Label,int Order);
public sealed record ExpeditionItem(string Id,string Kind,string Title,string? Placement,int PriceSparks,string? SourceCatalogId);
public sealed record ExpeditionNode(Guid Id,Guid EventId,ExpeditionRegion Region,int Order,int Threshold,FrozenCard Source,string[] FindIds);

/// <summary>Explicit technical adapter. Frozen editorial payloads and their null runtime IDs are never mutated.</summary>
public sealed class ExpeditionCatalogue
{
    public const string Version="r1-expedition-map-20261022.1";
    public const string Rules="r1-expeditions-20261022.1";
    public const string CanonicalMappingHash="14f0da1ebecd3560d755046ac6231def555b9d74ecdb563ced4bd21186385bea";
    public const string SourceCommit="039d277131ad6540c747fcb884de06b744dd6a72";
    public List<ExpeditionRegion> Regions {get;}=[];
    public List<ExpeditionNode> Nodes {get;}=[];
    public Dictionary<string,ExpeditionItem> Items {get;}=new(StringComparer.Ordinal);
    public string ModuleId {get;}=Stable("module:chalk_trace").ToString("D");
    public string TalismanId {get;}=Stable("souvenir:chalk_quarters").ToString("D");
    public static Guid Stable(string key)
    {
        byte[] bytes=SHA256.HashData(Encoding.UTF8.GetBytes(Version+"|"+key));bytes[6]=(byte)((bytes[6]&15)|128);bytes[8]=(byte)((bytes[8]&63)|128);
        return new Guid(bytes.AsSpan(0,16),bigEndian:true);
    }
    public ExpeditionCatalogue(IReadOnlyList<FrozenCard> events,IReadOnlyList<FrozenCard> decor)
    {
        string[] keys=["chalk_quarters","puddle_islands","leaf_city"];
        string[] labels=["Меловые кварталы","Острова луж","Листовой город"];
        for(int n=0;n<3;n++)Regions.Add(new(Stable("region:"+keys[n]),keys[n],labels[n],n+1));
        foreach(var card in decor)
        {
            var d=card.Body;string local=Codec.String(d,"catalog_id"),placement=Codec.String(d,"placement");int price=(int)Codec.Long(d,"price_sparks");
            if(d["runtime_item_id"] is not null||Codec.Long(d,"cash_price")!=0||Codec.String(d,"functional_effect")!="none"||placement is not("floor" or "wall" or "shelf" or "ceiling")||price is not(30 or 60 or 120))throw new InvalidOperationException("Unexpected frozen decor contract");
            string id=Stable("decor:"+local).ToString("D");Items.Add(id,new(id,"decor",Codec.String(d,"title"),placement,price,local));
        }
        if(decor.Count!=12||new[]{30,60,120}.Any(price=>Items.Values.Count(i=>i.PriceSparks==price)!=4))throw new InvalidOperationException("Expected12 decor with four each30/60/120");
        Items.Add(ModuleId,new(ModuleId,"module","Меловой след",null,0,null));
        foreach(var region in Regions)
        {
            string sticker=Stable("sticker:"+region.Key).ToString("D"),fragment=Stable("fragment:"+region.Key).ToString("D"),souvenir=Stable("souvenir:"+region.Key).ToString("D");
            var regional=events.Where(e=>Codec.String(e.Body,"region_key")==region.Key).OrderBy(e=>Codec.Long(e.Body,"node_order")).ToArray();
            if(regional.Length!=4)throw new InvalidOperationException("Expected four events per region");
            string Label(int order,int find)=>Codec.OptionalString(regional[order-1].Body["payload"]!["guaranteed_finds"]![find]!.AsObject(),"working_label")??(order==4?"Фрагмент истории":"Наклейка в журнал");
            Items.Add(sticker,new(sticker,"sticker",Label(1,0),null,0,null));Items.Add(fragment,new(fragment,"story_fragment","Фрагмент истории",null,0,null));
            Items.Add(souvenir,new(souvenir,region.Order==1?"talisman":"souvenir",region.Order==1?"Первый маршрут":Label(4,1),null,0,null));
            string roomLocal=region.Order switch{1=>"HQ-R1-005",2=>"HQ-R1-011",_=>"HQ-R1-006"};string room=Items.Values.Single(i=>i.SourceCatalogId==roomLocal).Id;
            for(int n=0;n<4;n++)
            {
                var card=regional[n];var payload=card.Body["payload"]!.AsObject();int threshold=new[]{500,1500,3000,5000}[n];string source=Codec.String(card.Body,"event_id");
                if(Codec.Long(card.Body,"node_order")!=n+1||Codec.Long(payload["threshold"]!.AsObject(),"value")!=threshold||payload["runtime_schema"]!.GetValue<bool>()||payload["runtime_event_id"] is not null||!payload["reply_variants_equivalent"]!.GetValue<bool>()||payload["reply_variants"]!.AsArray().Count!=2||Codec.Long(payload,"additional_xp")!=0||Codec.Long(payload,"additional_sparks")!=0||payload["guaranteed_finds"]!.AsArray().Count!=(n==3?2:1))throw new InvalidOperationException("Frozen event adapter invariants differ");
                if(n==3&&string.IsNullOrWhiteSpace(Codec.OptionalString(payload,"story_fragment")))throw new InvalidOperationException("Missing final story fragment");
                string[] finds=n switch{0=>[sticker],1=>[room],2=>[ModuleId],_=>[fragment,souvenir]};
                Nodes.Add(new(Stable("node:"+region.Key+":"+(n+1)),Stable("event:"+source),region,n+1,threshold,card,finds));
            }
        }
        if(events.Count!=12||Nodes.Select(n=>n.Id).Distinct().Count()!=12)throw new InvalidOperationException("Incomplete expedition runtime adapter");
        if(Codec.CanonicalHash(Mapping())!=CanonicalMappingHash)throw new InvalidOperationException("Immutable runtime mapping changed without a new version");
    }
    public ExpeditionRegion? Region(string key)=>Regions.SingleOrDefault(r=>r.Key==key||r.Id.ToString("D")==key);
    public JsonObject Mapping()=>Codec.Obj(new{mapping_version=Version,rules_version=Rules,source_commit=SourceCommit,production_usable=false,
        id_algorithm="UUIDv8(first16 SHA256(UTF8(mapping_version+'|'+technical_key))),big-endian,version/variant bits fixed",regions=Regions,
        nodes=Nodes.Select(n=>new{node_id=n.Id,runtime_event_id=n.EventId,region_id=n.Region.Id,source_event_id=Codec.String(n.Source.Body,"event_id"),source_path=n.Source.Path,source_sha256=n.Source.Sha256,node_order=n.Order,threshold=n.Threshold,item_ids=n.FindIds}).ToArray(),items=Items.Values.OrderBy(i=>i.Id).ToArray(),
        equipment_examples=new{module_item_id=ModuleId,talisman_item_id=TalismanId,numeric_bonus=0},
        semantics="Room find and identically titled decor share one item; module repeats are already-owned with no conversion; first souvenir is the existing powerless First Route talisman. Editorial/art/rights acceptance remains separate."});
}
