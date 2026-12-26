using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Dvoroviki.Progression;

namespace Dvoroviki.R1;

public sealed class ContentCatalogue
{
    private readonly Dictionary<string,JsonObject> entries=[];
    private readonly JsonArray files=[];
    public ExpeditionCatalogue Expeditions {get;}
    public string Version {get;}="r1-v001";
    public ContentCatalogue(string directory)
    {
        string absolute=Path.GetFullPath(directory);var pinned=JsonNode.Parse(File.ReadAllText(Path.Combine(absolute,"manifest.json")))!.AsObject();
        foreach(var node in pinned["file_pins"]!.AsArray())
        {
            var pin=node!.AsObject();string path=Codec.String(pin,"path"),prefix="content/r1-v001/";
            if(!path.StartsWith(prefix,StringComparison.Ordinal))throw new InvalidOperationException("Content pin outside catalogue");
            string target=Path.GetFullPath(Path.Combine(absolute,path[prefix.Length..]));
            if(!target.StartsWith(absolute+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("Content pin escapes input directory");
            byte[] data=File.ReadAllBytes(target);
            if(data.LongLength!=Codec.Long(pin,"bytes")||Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant()!=Codec.String(pin,"sha256"))throw new InvalidOperationException("Content hash/size mismatch");
        }
        List<FrozenCard> eventCards=[],decorCards=[];
        foreach(string path in Directory.EnumerateFiles(directory,"*.json",SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            byte[] bytes=File.ReadAllBytes(path);JsonObject item=JsonNode.Parse(bytes)!.AsObject();
            if(item["content_version"] is not null && item["content_version"]!.GetValue<string>()!=Version)throw new InvalidOperationException("Mixed content versions");
            string relative=Path.GetRelativePath(directory,path).Replace('\\','/');
            if(relative.StartsWith("events/",StringComparison.Ordinal))eventCards.Add(new(relative,Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant(),item));
            if(relative.StartsWith("decor/",StringComparison.Ordinal))decorCards.Add(new(relative,Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant(),item));
            files.Add(Codec.Obj(new{path=relative,sha256=Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant(),status="draft",rights_state="rights_review_pending"}));
            if(item["puzzle_id"] is JsonNode puzzle && relative.StartsWith("puzzles/",StringComparison.Ordinal))entries.Add(puzzle.GetValue<string>(),item);
            if(item["story_id"] is JsonNode story && relative.StartsWith("stories/",StringComparison.Ordinal))
            {entries[story.GetValue<string>()]=item;entries[item["content_id"]!.GetValue<string>()]=item;}
        }
        if(entries.Values.Distinct().Count(e=>e["story_id"] is not null)!=12||entries.Values.Count(e=>e["puzzle_id"] is not null)!=36)throw new InvalidOperationException("Incomplete R1 starter catalogue");
        Expeditions=new ExpeditionCatalogue(eventCards,decorCards);
    }
    public JsonObject Manifest()=>Codec.Obj(new{schema_version=1,content_version=Version,files,production_usable=false});
    public JsonObject Find(string id,string version,string kind,string? presentation)
    {
        if(version!=Version)throw new ApiFault("content_version_unsupported");
        if(!entries.TryGetValue(id,out var item))throw new ApiFault("content_not_found",404);
        if(kind=="story")
        {
            if(item["story_id"] is null)throw new ApiFault("content_kind_mismatch",400);
            string age=presentation=="7_9"?"7-9":"10-12";
            var selected=item["presentations"]!.AsArray().Select(p=>p!.AsObject()).Single(p=>Codec.String(p,"age_band")==age);
            return Codec.Obj(new{story_family=item["story_family"]!.GetValue<string>(),presentation=selected});
        }
        if(item["puzzle_id"] is null)throw new ApiFault("content_kind_mismatch",400);
        return (JsonObject)item.DeepClone();
    }
    public static string Evaluate(JsonObject content,string kind,JsonObject answer)
    {
        if(kind=="story")
        {
            string[] expected=content["presentation"]!["pages"]!.AsArray().OrderBy(p=>p!["order"]!.GetValue<int>()).Select(p=>p!["id"]!.GetValue<string>()).ToArray();
            if(answer["presented_page_ids"] is not JsonArray pages||!pages.Select(p=>p!.GetValue<string>()).SequenceEqual(expected))return "pages_incomplete";
            var options=content["presentation"]!["factual_question"]!["options"]!.AsArray();
            var option=options.SingleOrDefault(o=>o!["id"]!.GetValue<string>()==Codec.OptionalString(answer,"answer_id"));
            return option is null?"invalid":option["is_correct"]!.GetValue<bool>()?"solved":"unsolved";
        }
        JsonObject d=content["definition"]!.AsObject();
        return Codec.String(content,"puzzle_type") switch
        {
            "route"=>Route(d,answer),"energy_network"=>Energy(d,answer),"lyuma_sequence"=>Sequence(d,answer),_=>"invalid"
        };
    }
    private static (int X,int Y) Cell(JsonNode cell)=>(cell[0]!.GetValue<int>(),cell[1]!.GetValue<int>());
    private static string Route(JsonObject d,JsonObject answer)
    {
        var start=Cell(d["start"]!);var goal=Cell(d["goal"]!);int size=d["size"]!.GetValue<int>();
        var blocked=d["blocked"]!.AsArray().Select(c=>Cell(c!)).ToHashSet();
        List<string> commands=[];
        if(answer["commands"] is JsonArray a)commands=a.Select(c=>c!.GetValue<string>()).ToList();
        else if(answer["path"] is JsonArray path)
        {
            var previous=start;
            if(path.Count==0)return "invalid";
            var first=path[0]!.AsObject();if((first["column"]!.GetValue<int>(),first["row"]!.GetValue<int>())!=start)return "invalid";
            foreach(var node in path.Skip(1))
            {
                var p=node!.AsObject();var next=(X:p["column"]!.GetValue<int>(),Y:p["row"]!.GetValue<int>());
                commands.Add((next.X-previous.X,next.Y-previous.Y) switch {(1,0)=>"R",(-1,0)=>"L",(0,1)=>"D",(0,-1)=>"U",_=>"?"});previous=next;
            }
        }
        else return "invalid";
        if(commands.Count is <1 or >12 || commands.Any(c=>c is not("U" or "R" or "D" or "L")))return "invalid";
        var pos=start;
        foreach(string c in commands)
        {
            pos=c switch {"U"=>(pos.X,pos.Y-1),"R"=>(pos.X+1,pos.Y),"D"=>(pos.X,pos.Y+1),_=>(pos.X-1,pos.Y)};
            if(pos.X<0||pos.Y<0||pos.X>=size||pos.Y>=size||blocked.Contains(pos))return "unsolved";
        }
        return pos==goal?"solved":"unsolved";
    }
    private static string EdgeKey(string a,string b)=>string.CompareOrdinal(a,b)<0?a+"|"+b:b+"|"+a;
    private static string Energy(JsonObject d,JsonObject answer)
    {
        var allowed=d["edges"]!.AsArray().Select(e=>EdgeKey(e![0]!.GetValue<string>(),e[1]!.GetValue<string>())).ToHashSet();
        List<(string A,string B)> edges=[];
        if(answer["edges"] is JsonArray pairs)
        {foreach(var p in pairs){if(p is not JsonArray pair||pair.Count!=2)return "invalid";edges.Add((pair[0]!.GetValue<string>(),pair[1]!.GetValue<string>()));}}
        else if(answer["selected_edges"] is JsonArray selected)
            edges=selected.Select(e=>(e!["from"]!.GetValue<string>(),e["to"]!.GetValue<string>())).ToList();
        else return "invalid";
        if(edges.Count>d["max_edges"]!.GetValue<int>()||edges.Select(e=>EdgeKey(e.A,e.B)).Distinct().Count()!=edges.Count||edges.Any(e=>!allowed.Contains(EdgeKey(e.A,e.B))))return "invalid";
        var reached=new HashSet<string>{d["source"]!.GetValue<string>()};bool changed;
        do{changed=false;foreach(var e in edges){if(reached.Contains(e.A))changed|=reached.Add(e.B);if(reached.Contains(e.B))changed|=reached.Add(e.A);}}while(changed);
        return d["targets"]!.AsArray().All(t=>reached.Contains(t!.GetValue<string>()))?"solved":"unsolved";
    }
    private static string Sequence(JsonObject d,JsonObject answer)
    {
        if(answer["order"] is not JsonArray order)return "invalid"; // No guessed multiple-choice answer for an ordering puzzle.
        string[] cards=d["cards"]!.AsArray().Select(c=>c!["id"]!.GetValue<string>()).ToArray();
        string[] values=order.Select(c=>c!.GetValue<string>()).ToArray();
        if(values.Length!=cards.Length||values.Distinct().Count()!=cards.Length||values.Except(cards).Any())return "invalid";
        return d["precedence"]!.AsArray().All(p=>Array.IndexOf(values,p![0]!.GetValue<string>())<Array.IndexOf(values,p[1]!.GetValue<string>()))?"solved":"unsolved";
    }
}
public static class R1Balance
{
    // Domain inputs frozen by data/balance.json at the assignment's domain tree. Legacy arena numbers are deliberately zeroed and unused.
    public static BalanceRules Load(string path)
    {
        JsonObject b=JsonNode.Parse(File.ReadAllText(path))!.AsObject();var hero=b["hero"]!.AsObject();var steps=b["steps"]!.AsObject();
        var story=b["stories"]!.AsObject();var puzzle=b["puzzles"]!.AsObject();
        return new BalanceRules(Codec.String(b,"version"),new HeroRules((int)Codec.Long(hero,"max_level"),Codec.Long(hero,"xp_coefficient"),(int)Codec.Long(hero,"primary_share_percent")),
            new StepRules(steps["bands"]!.AsArray().Select(n=>new StepBand(n!["count"]!.GetValue<long>(),n["quarter_weight"]!.GetValue<int>())),Codec.Long(steps,"xp_divisor"),Codec.Long(steps,"sparks_divisor")),
            new StoryRules(story["xp"]!.AsArray().Select(x=>x!.GetValue<long>()),Codec.Long(story,"sparks"),(int)Codec.Long(story,"daily_limit"),(int)Codec.Long(story,"catalog_families")),
            new PuzzleRules(Codec.Long(puzzle,"xp"),Codec.Long(puzzle,"sparks"),(int)Codec.Long(puzzle,"daily_limit"),(int)Codec.Long(puzzle,"catalog_unique")),
            new LegacyCompetitionRules(0,0,0,0,0),new LegacyCompetitionRules(0,0,0,0,0),new CareRules(0,0,(int)Codec.Long(b["care"]!.AsObject(),"trust_daily_cap")));
    }
}
