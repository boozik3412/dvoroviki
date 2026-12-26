namespace Dvoroviki.R1;

public sealed class ExpeditionProfileData
{
    public int SchemaVersion {get;set;}=1;
    public string MappingVersion {get;set;}=ExpeditionCatalogue.Version;
    public long TotalWeightedProgress {get;set;}
    public bool HistoryReconciled {get;set;}
    public Dictionary<Guid,ExpeditionSourceData> Sources {get;set;}=[];
    public Dictionary<Guid,ExpeditionNodeData> Nodes {get;set;}=[];
    public Dictionary<string,Guid> DecorPurchases {get;set;}=new(StringComparer.Ordinal);
    public Dictionary<string,string> Placements {get;set;}=new(StringComparer.Ordinal);
    public Dictionary<Guid,HeroGearData> Gear {get;set;}=[];
}
public sealed class ExpeditionSourceData
{
    public Guid LeaseId {get;set;} public string RegionKey {get;set;}="";
    public long WeightedDelta {get;set;} public bool Mapped {get;set;}
}
public sealed class ExpeditionNodeData
{
    public DateTimeOffset Opened {get;set;} public Guid? ReceiptId {get;set;} public int? ChoiceOrder {get;set;}
}
public sealed class HeroGearData
{
    public string? ModuleItemId {get;set;} public string? TalismanItemId {get;set;}
}
public sealed record BoundHeroGear(Guid HeroId,string? ModuleItemId,string? TalismanItemId);
public sealed class ExpeditionLoadout
{
    public string MappingVersion {get;set;}=ExpeditionCatalogue.Version;
    public List<BoundHeroGear> Heroes {get;set;}=[];
}
public sealed record FindAward(string ItemId,string Category,bool Added);
public sealed class ExpeditionOperation
{
    public string Kind {get;set;}="";
    public string MappingVersion {get;set;}=ExpeditionCatalogue.Version;
    public Guid? RegionId {get;set;} public Guid? NodeId {get;set;} public Guid? RuntimeEventId {get;set;}
    public int? ChoiceOrder {get;set;} public string? ItemId {get;set;}
    public long SpentSparks {get;set;} public long WalletAfter {get;set;}
    public List<FindAward> Finds {get;set;}=[];
    public string? Placement {get;set;} public BoundHeroGear? HeroGear {get;set;}
}
