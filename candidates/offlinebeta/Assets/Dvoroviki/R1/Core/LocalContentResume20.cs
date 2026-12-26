#nullable enable
using System;
using System.IO;
using System.Linq;
using Dvoroviki.R1.Content;
using Newtonsoft.Json.Linq;

namespace Dvoroviki.R1.Client
{
    public sealed class ReadingPreferences20
    {
        private ReadingPreferences20(int percent,bool evening,bool canSave,bool exists)
        { TextPercent=percent;Evening=evening;CanSave=canSave;Exists=exists; }
        public int TextPercent { get; }
        public bool Evening { get; }
        public bool CanSave { get; }
        public bool Exists { get; }
        public static ReadingPreferences20 Read(JObject? value)
        {
            if(value==null)return new ReadingPreferences20(100,false,true,false);
            bool valid=value.Properties().Select(p=>p.Name).OrderBy(x=>x,StringComparer.Ordinal)
                .SequenceEqual(new[]{"evening","schema","text_percent"}) && LocalContentResume20.Number(value["schema"])==1 &&
                new long?[]{78,89,100,111,125,150}.Contains(LocalContentResume20.Number(value["text_percent"])) && value["evening"]?.Type==JTokenType.Boolean;
            return valid ? new ReadingPreferences20((int)value["text_percent"]!,(bool)value["evening"]!,true,true)
                : new ReadingPreferences20(100,false,false,true); // No rewrite of malformed/future settings.
        }
        public static JObject Create(int percent,bool evening)
        {
            if(percent!=78 && percent!=89 && percent!=100 && percent!=111 && percent!=125 && percent!=150)throw new ArgumentOutOfRangeException(nameof(percent));
            return new JObject { ["schema"]=1,["text_percent"]=percent,["evening"]=evening };
        }
    }
    public enum LocalResumeState20 { Missing, Ready, Completed, Incompatible, Invalid }
    public sealed class LocalContentResume20
    {
        public const string ContentVersion="r1-v001"; // Exact version accepted by the current catalogue parser.
        private LocalContentResume20(LocalResumeState20 state,int page=0,string? presentation=null)
        { State=state;Page=page;Presentation=presentation; }
        public LocalResumeState20 State { get; }
        public int Page { get; }
        public string? Presentation { get; }
        internal static long? Number(JToken? token)
        {
            return token?.Type==JTokenType.Integer && long.TryParse(token.ToString(Newtonsoft.Json.Formatting.None),
                System.Globalization.NumberStyles.Integer,System.Globalization.CultureInfo.InvariantCulture,out long number) ? number : (long?)null;
        }
        public static long Order(JToken? record)
        { long? order=record is JObject value ? Number(value["resume_order"]) : null;return order.HasValue && order.Value>=0 ? order.Value : 0; }
        public static long NextOrder(JObject records)
        { long max=records.Properties().Select(p=>p.Value is JObject ? Order(p.Value) : 0).DefaultIfEmpty(0).Max();return checked(max+1); }
        public static void RequireWritableVersion(JToken? token)
        {
            if(token==null)return;
            if(!(token is JObject record))throw new InvalidDataException("Malformed saved content retained.");
            if(record!=null && record["content_version"]!=null &&
                (record["content_version"]!.Type!=JTokenType.String || (string?)record["content_version"]!=ContentVersion))
                throw new InvalidDataException("Saved content version differs; original record retained.");
        }
        private static bool Current(JObject record) => record["content_version"]==null ||
            record["content_version"]!.Type==JTokenType.String && (string?)record["content_version"]==ContentVersion;
        public static LocalContentResume20 Story(R1Story story,JToken? token)
        {
            if(token==null)return new LocalContentResume20(LocalResumeState20.Missing);
            if(!(token is JObject value))return new LocalContentResume20(LocalResumeState20.Invalid);
            if(!Current(value))return new LocalContentResume20(LocalResumeState20.Incompatible);
            if(value["completed"]?.Type!=JTokenType.Boolean || value["presentation"]?.Type!=JTokenType.String ||
                value["family"]?.Type!=JTokenType.String || value["page"]?.Type!=JTokenType.Integer)
                return new LocalContentResume20(LocalResumeState20.Invalid);
            var presentation=story.Presentations.FirstOrDefault(p=>p.Id==(string?)value["presentation"]);
            if(presentation==null || (string?)value["family"]!=story.Family)return new LocalContentResume20(LocalResumeState20.Incompatible);
            long? page=Number(value["page"]);
            if(!page.HasValue || page.Value<0 || page.Value>=presentation.Pages.Count)return new LocalContentResume20(LocalResumeState20.Invalid);
            return new LocalContentResume20((bool)value["completed"]! ? LocalResumeState20.Completed : LocalResumeState20.Ready,(int)page.Value,presentation.Id);
        }
        public static LocalContentResume20 Puzzle(R1Puzzle puzzle,JToken? token)
        {
            if(token==null)return new LocalContentResume20(LocalResumeState20.Missing);
            if(!(token is JObject value))return new LocalContentResume20(LocalResumeState20.Invalid);
            if(!Current(value))return new LocalContentResume20(LocalResumeState20.Incompatible);
            if(value["solved"]?.Type!=JTokenType.Boolean || !(value["answer"] is JObject answer))return new LocalContentResume20(LocalResumeState20.Invalid);
            // Validate partial drafts, not the puzzle solution. An unfinished sequence is legal.
            try
            {
                if(puzzle.Route!=null)
                {
                    StrictContentJson.Keys(answer,"commands");string[] commands=StrictContentJson.Strings(answer["commands"],0,12);
                    if(commands.Any(x=>!new[]{"U","R","D","L"}.Contains(x)))return new LocalContentResume20(LocalResumeState20.Invalid);
                }
                else if(puzzle.Energy!=null)
                {
                    StrictContentJson.Keys(answer,"edges");var selected=StrictContentJson.Array(answer["edges"],0,puzzle.Energy.MaximumEdges)
                        .Select(x=>StrictContentJson.Strings(x,2,2)).ToArray();
                    if(selected.Any(x=>!puzzle.Energy.Edges.Any(e=>e.A==x[0]&&e.B==x[1]||e.A==x[1]&&e.B==x[0])) ||
                        selected.Select(x=>string.Join(":",x.OrderBy(s=>s,StringComparer.Ordinal))).Distinct().Count()!=selected.Length)
                        return new LocalContentResume20(LocalResumeState20.Invalid);
                }
                else
                {
                    StrictContentJson.Keys(answer,"order");string[] order=StrictContentJson.Strings(answer["order"],0,puzzle.Sequence!.Cards.Count);
                    if(order.Distinct().Count()!=order.Length || order.Any(x=>!puzzle.Sequence.Cards.Any(c=>c.Id==x)))return new LocalContentResume20(LocalResumeState20.Invalid);
                }
            }
            catch(Exception error) when(error is InvalidDataException || error is Newtonsoft.Json.JsonException || error is OverflowException)
            { return new LocalContentResume20(LocalResumeState20.Invalid); }
            return new LocalContentResume20((bool)value["solved"]! ? LocalResumeState20.Completed : LocalResumeState20.Ready);
        }
        public static string UnavailableCaption(LocalResumeState20 state) => state==LocalResumeState20.Incompatible
            ? "Сохранённое относится к другой версии или подаче. Запись оставлена без изменений. Можно выбрать другой материал."
            : "Сохранённое пока не удалось открыть. Запись оставлена без изменений. Можно выбрать другой материал.";
    }
}
