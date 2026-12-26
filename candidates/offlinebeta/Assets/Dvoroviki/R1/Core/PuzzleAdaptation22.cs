#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using Dvoroviki.R1.Content;
namespace Dvoroviki.R1.Client
{
    public static class PuzzleAdaptation22Facts
    {
        public const string First = "first_solution22";
        public const string Viewed = "walkthrough_viewed22";
        public static bool ReadViewed(JObject record)
        {
            JToken? value=record[Viewed];
            if(value==null)return false;
            if(!(value is JObject fact) || !fact.Properties().Select(x=>x.Name).OrderBy(x=>x,StringComparer.Ordinal).SequenceEqual(new[]{"content_version","schema","viewed"}) ||
                LocalContentResume20.Number(fact["schema"])!=1 || fact["content_version"]?.Type!=JTokenType.String ||
                (string?)fact["content_version"]!=LocalContentResume20.ContentVersion || fact["viewed"]?.Type!=JTokenType.Boolean)
                throw new InvalidDataException("Unknown walkthrough fact retained.");
            return (bool)fact["viewed"]!;
        }
        public static JObject EncodeViewed(bool viewed)=>new JObject { ["schema"]=1,["content_version"]=LocalContentResume20.ContentVersion,["viewed"]=viewed };
        public static bool TryStamp(JObject record,long order,bool secondHint,bool viewed)
        {
            // Preserve unknown metadata. A successfully saved solution must not be rejected by auxiliary tracking.
            if(record.Property(First)!=null)return false;
            bool savedView;try { savedView=ReadViewed(record); }catch(InvalidDataException){return false;}
            record[Viewed]=EncodeViewed(viewed || savedView);
            record[First]=new JObject { ["schema"]=1,["order"]=order,["second_hint"]=secondHint,["walkthrough"]=viewed || savedView };
            return true;
        }
        public static (long Order,bool SecondHint,bool Walkthrough)? ReadFirst(JObject record)
        {
            if(record[Viewed]!=null)ReadViewed(record);
            JToken? token=record[First];if(token==null)return null;
            if(!(token is JObject value) || !value.Properties().Select(x=>x.Name).OrderBy(x=>x,StringComparer.Ordinal)
                .SequenceEqual(new[]{"order","schema","second_hint","walkthrough"}) || LocalContentResume20.Number(value["schema"])!=1 ||
                value["second_hint"]?.Type!=JTokenType.Boolean || value["walkthrough"]?.Type!=JTokenType.Boolean || record["solved"]?.Type!=JTokenType.Boolean || !(bool)record["solved"]!)
                throw new InvalidDataException("Unknown first-completion fact retained.");
            long? order=LocalContentResume20.Number(value["order"]);
            if(!order.HasValue || order.Value<1)throw new InvalidDataException("Invalid first-completion order retained.");
            if((bool)value["walkthrough"]! && !ReadViewed(record))throw new InvalidDataException("Unbound walkthrough fact retained.");
            return (order.Value,(bool)value["second_hint"]!,(bool)value["walkthrough"]!);
        }
    }
    public sealed class PuzzleAdaptation22Offer
    {
        internal PuzzleAdaptation22Offer(string type,JObject value)
        { Type=type;From=(string)value["from"]!;To=(string)value["to"]!;Event=(string)value["event"]!;Direction=(string)value["direction"]!; }
        public string Type { get; }
        public string From { get; }
        public string To { get; }
        public string Event { get; }
        public string Direction { get; }
    }
    public sealed class PuzzleAdaptation22View
    {
        internal PuzzleAdaptation22View(string type,JObject value)
        { Selected=(string?)value["selected"];Good=(int)value["good"]!;Explained=(int)value["explained"]!;Offer=value["offer"] is JObject offer?new PuzzleAdaptation22Offer(type,offer):null; }
        public string? Selected { get; }
        public int Good { get; }
        public int Explained { get; }
        public PuzzleAdaptation22Offer? Offer { get; }
    }
    public sealed class PuzzleAdaptation22Snapshot
    {
        private readonly JObject types;
        internal PuzzleAdaptation22Snapshot(JObject record,bool saved)
        { types=(JObject)record["types"]!.DeepClone();SavedChanges=saved;Seen=((JArray)record["seen"]!).Count; }
        public bool SavedChanges { get; }
        public int Seen { get; }
        public PuzzleAdaptation22View For(string type)=>new PuzzleAdaptation22View(type,(JObject)types[type]!);
    }
    // Local material selection only. No answers, error history, time telemetry or reward commands in this record.
    public sealed class PuzzleAdaptation22Store
    {
        public const string RecordName="puzzle-adaptation22";
        private static readonly string[] Kinds={"route","energy_network","lyuma_sequence"};
        private static readonly string[] Levels={"intro","practice","challenge"};
        private readonly R1LocalProfile local;
        private readonly Dictionary<string,R1Puzzle> catalogue;
        public PuzzleAdaptation22Store(R1LocalProfile local,IEnumerable<R1Puzzle> puzzles)
        {
            this.local=local;catalogue=puzzles.ToDictionary(p=>p.Id,StringComparer.Ordinal);
            if(catalogue.Count==0 || catalogue.Values.Any(p=>!Kinds.Contains(p.Type)||!Levels.Contains(p.Difficulty)))
                throw new InvalidDataException("Unsupported adaptation catalogue.");
        }
        public bool Available(string type,string level)=>Kinds.Contains(type)&&Levels.Contains(level)&&catalogue.Values.Any(p=>p.Type==type&&p.Difficulty==level);
        private string? Adjacent(string type,string level,int direction)
        { int index=Array.IndexOf(Levels,level)+direction;return index>=0&&index<Levels.Length&&Available(type,Levels[index])?Levels[index]:null; }
        private static bool Keys(JObject o,params string[] names)=>o.Properties().Select(x=>x.Name).OrderBy(x=>x,StringComparer.Ordinal).SequenceEqual(names.OrderBy(x=>x,StringComparer.Ordinal));
        private JObject Empty()
        {
            var types=new JObject();foreach(string kind in Kinds)types[kind]=new JObject { ["selected"]=null,["good"]=0,["explained"]=0,["offer"]=null };
            return new JObject { ["schema"]=1,["slot"]=local.Slot,["content_version"]=LocalContentResume20.ContentVersion,["types"]=types,["seen"]=new JArray() };
        }
        private JObject Load()
        {
            JObject? record=local.ReadPuzzleAdaptation22();if(record==null)return Empty();
            if(!Keys(record,"schema","slot","content_version","types","seen") || LocalContentResume20.Number(record["schema"])!=1 ||
                record["slot"]?.Type!=JTokenType.String || (string?)record["slot"]!=local.Slot ||
                record["content_version"]?.Type!=JTokenType.String || (string?)record["content_version"]!=LocalContentResume20.ContentVersion ||
                !(record["types"] is JObject types) || !Keys(types,Kinds) || !(record["seen"] is JArray seen) || seen.Count>catalogue.Count)
                throw new InvalidDataException("Unsupported adaptation record retained.");
            var ids=new HashSet<string>(StringComparer.Ordinal);
            foreach(JToken id in seen)if(id.Type!=JTokenType.String || !catalogue.ContainsKey((string)id) || !ids.Add((string)id))throw new InvalidDataException("Invalid adaptation completion flags retained.");
            foreach(string type in Kinds)
            {
                if(!(types[type] is JObject value) || !Keys(value,"selected","good","explained","offer"))throw new InvalidDataException("Invalid adaptation type state retained.");
                if(value["selected"]?.Type!=JTokenType.Null && (value["selected"]?.Type!=JTokenType.String || !Available(type,(string)value["selected"]!)))throw new InvalidDataException("Unavailable saved level retained.");
                long? good=LocalContentResume20.Number(value["good"]),explained=LocalContentResume20.Number(value["explained"]);
                if(!good.HasValue||good.Value<0||good.Value>3||!explained.HasValue||explained.Value<0||explained.Value>2)throw new InvalidDataException("Invalid adaptation thresholds retained.");
                if(value["offer"]?.Type==JTokenType.Null)continue;
                if(!(value["offer"] is JObject offer) || !Keys(offer,"from","to","event","direction") || offer.Properties().Any(x=>x.Value.Type!=JTokenType.String))throw new InvalidDataException("Invalid proposal retained.");
                string from=(string)offer["from"]!,to=(string)offer["to"]!,eventId=(string)offer["event"]!,direction=(string)offer["direction"]!;
                if(!Available(type,from)||!ids.Contains(eventId)||catalogue[eventId].Type!=type||catalogue[eventId].Difficulty!=from ||
                    direction!="harder"&&direction!="simpler" || Adjacent(type,from,direction=="harder"?1:-1)!=to)
                    throw new InvalidDataException("Unavailable or mismatched proposal retained.");
            }
            return record;
        }
        private bool Project(JObject state)
        {
            JObject? puzzles=local.ReadFeatureRecord("puzzles");if(puzzles==null)return false;
            var events=new List<(string Id,R1Puzzle Puzzle,long Order,bool Second,bool Viewed)>();
            foreach(var item in catalogue)
            {
                JToken? token=puzzles[item.Key];if(token==null)continue;
                if(!(token is JObject record))continue; // Existing puzzle-entry validator owns malformed base progress.
                if(record["content_version"]?.Type!=JTokenType.String || (string?)record["content_version"]!=LocalContentResume20.ContentVersion)continue;
                var first=PuzzleAdaptation22Facts.ReadFirst(record);if(!first.HasValue)continue;
                if(!PuzzleHelp21.Read(record).CanSave || LocalContentResume20.Puzzle(item.Value,record).State!=LocalResumeState20.Completed)throw new InvalidDataException("Invalid adaptive completion retained.");
                events.Add((item.Key,item.Value,first.Value.Order,first.Value.SecondHint,first.Value.Walkthrough));
            }
            if(events.Select(x=>x.Order).Distinct().Count()!=events.Count)throw new InvalidDataException("Ambiguous completion ordering retained.");
            var seen=(JArray)state["seen"]!;var known=new HashSet<string>(seen.Select(x=>(string)x!),StringComparer.Ordinal);bool changed=false;
            foreach(var item in events.OrderBy(x=>x.Order).ThenBy(x=>x.Id,StringComparer.Ordinal))
            {
                if(!known.Add(item.Id))continue;
                seen.Add(item.Id);changed=true;var value=(JObject)state["types"]![item.Puzzle.Type]!;
                if(value["selected"]!.Type==JTokenType.Null)value["selected"]=item.Puzzle.Difficulty; // Remember actual material, never open another task.
                if(value["offer"]!.Type!=JTokenType.Null)continue; // One optional offer, no queued nagging.
                int good=item.Second?0:Math.Min(3,(int)value["good"]!+1),explained=Math.Min(2,(int)value["explained"]!+(item.Viewed?1:0));
                value["good"]=good;value["explained"]=explained;
                string? simpler=explained==2?Adjacent(item.Puzzle.Type,item.Puzzle.Difficulty,-1):null;
                string? harder=good==3?Adjacent(item.Puzzle.Type,item.Puzzle.Difficulty,1):null;
                string? next=simpler??harder;
                if(next!=null)
                {
                    value["offer"]=new JObject { ["from"]=item.Puzzle.Difficulty,["to"]=next,["event"]=item.Id,["direction"]=simpler!=null?"simpler":"harder" };
                    value["good"]=0;value["explained"]=0;
                }
            }
            return changed;
        }
        public PuzzleAdaptation22Snapshot Synchronize()
        {
            JObject state=Load();bool changed=Project(state);if(changed)local.WritePuzzleAdaptation22(state);
            return new PuzzleAdaptation22Snapshot(state,changed);
        }
        public PuzzleAdaptation22Snapshot Choose(string type,string level)
        {
            if(!Available(type,level))throw new ArgumentOutOfRangeException(nameof(level));
            JObject state=Load();Project(state);var value=(JObject)state["types"]![type]!;
            if(value["offer"]!.Type!=JTokenType.Null){value["good"]=0;value["explained"]=0;value["offer"]=null;}
            value["selected"]=level;local.WritePuzzleAdaptation22(state);return new PuzzleAdaptation22Snapshot(state,true);
        }
        public PuzzleAdaptation22Snapshot Decide(string type,string expectedEvent,bool accept)
        {
            if(!Kinds.Contains(type))throw new ArgumentOutOfRangeException(nameof(type));
            JObject state=Load();bool changed=Project(state);var value=(JObject)state["types"]![type]!;
            if(value["offer"] is JObject offer && (string?)offer["event"]==expectedEvent)
            {
                if(accept)value["selected"]=offer["to"]!.DeepClone();
                value["offer"]=null;value["good"]=0;value["explained"]=0;changed=true;
            }
            if(changed)local.WritePuzzleAdaptation22(state);
            return new PuzzleAdaptation22Snapshot(state,changed);
        }
    }
}
