using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Dvoroviki.R1;

public static class Codec
{
    public const string ContractVersion = "r1-wire-1.3.0";
    public static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };
    public static JsonObject Obj(object value) => JsonSerializer.SerializeToNode(value, Json)!.AsObject();
    public static T Clone<T>(T value) => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(value, Json), Json)!;
    public static string String(JsonObject body, string key) => body[key]?.GetValue<string>() ?? throw new ApiFault("invalid_schema", 400);
    public static string? OptionalString(JsonObject body, string key) => body[key]?.GetValue<string>();
    public static bool Integer(JsonNode? value,out long number)=>long.TryParse(value is JsonValue v&&v.GetValueKind()==JsonValueKind.Number?v.ToJsonString():null,NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out number);
    public static long Long(JsonObject body,string key)=>Integer(body[key],out long number)?number:throw new ApiFault("invalid_schema",400);
    public static Guid Id(JsonObject body, string key)
    {
        if (!Guid.TryParse(String(body,key),out Guid id) || id == Guid.Empty) throw new ApiFault("invalid_schema",400);
        return id;
    }
    public static string Utc(DateTimeOffset time) => time.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'",CultureInfo.InvariantCulture);
    public static string Day(DateTimeOffset time) => time.UtcDateTime.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);
    public static string CanonicalHash(JsonNode body)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream)) WriteCanonical(writer,body);
        return Convert.ToHexString(SHA256.HashData(stream.ToArray())).ToLowerInvariant();
    }
    private static void WriteCanonical(Utf8JsonWriter writer,JsonNode? value)
    {
        if(value is JsonObject o)
        {
            writer.WriteStartObject();
            foreach(var p in o.OrderBy(p=>p.Key,StringComparer.Ordinal)) {writer.WritePropertyName(p.Key);WriteCanonical(writer,p.Value);}
            writer.WriteEndObject();
        }
        else if(value is JsonArray a) {writer.WriteStartArray();foreach(var v in a)WriteCanonical(writer,v);writer.WriteEndArray();}
        else if(value is null) writer.WriteNullValue(); else value.WriteTo(writer,Json);
    }
    public static ApiReply Error(string code,int status=409,bool retryable=false,long? revision=null,JsonObject? snapshot=null)
        => new(status,Obj(new {code,message_key="r1.error."+code,retryable,request_id=Guid.NewGuid(),current_revision=revision,snapshot}));
}
public sealed class WireContract
{
    private readonly JsonObject definitions;
    public JsonObject Document {get;}
    public WireContract(string directory)
    {
        var pointer=JsonNode.Parse(File.ReadAllText(Path.Combine(directory,"current.json")))!.AsObject();
        string file=Codec.String(pointer,"file");
        if(file is not("contract-v1.3-e01-r3.json" or "contract-v1.3-e02.json" or "contract-v1.3-e02-loadout01.json" or "contract-v1.3-e02-loadout02.json")||Codec.String(pointer,"contract_version")!=Codec.ContractVersion)throw new InvalidOperationException("Current wire pointer/version mismatch");
        byte[] bytes=File.ReadAllBytes(Path.Combine(directory,file));
        if(Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant()!=Codec.String(pointer,"sha256"))throw new InvalidOperationException("Current wire hash mismatch");
        Document=JsonNode.Parse(bytes)!.AsObject();
        if(Codec.String(Document,"contract_revision")!=Codec.String(pointer,"contract_revision"))throw new InvalidOperationException("Current canonical wire revision mismatch");
        definitions=Document["$defs"]!.AsObject();
    }
    public JsonObject Route(string method,string path)
    {
        foreach(var node in Document["http"]!.AsArray())
        {
            var route=node!.AsObject();if(Codec.String(route,"method")!=method)continue;
            string[] expected=Codec.String(route,"path").Split('/'),actual=path.Split('/');if(expected.Length!=actual.Length)continue;
            bool match=true;
            for(int n=0;n<expected.Length;n++)
                if(expected[n].StartsWith('{')){if(!Guid.TryParseExact(actual[n],"D",out Guid id)||id==Guid.Empty)match=false;}
                else if(expected[n]!=actual[n])match=false;
            if(match)return route;
        }
        throw new ApiFault("not_found",404);
    }
    public void ValidateHttp(string method,string path,JsonObject body,Dictionary<string,string> query)
    {
        var route=Route(method,path);var q=Codec.Obj(query);
        if(!Valid(route["query"]!,q,0))throw new ApiFault("invalid_schema",400);
        if(route["request"] is JsonNode requestSchema&&!Valid(requestSchema,body,0))throw new ApiFault("invalid_schema",400);
    }
    public void ValidateResponse(string method,string path,ApiReply reply)
    {
        var route=Route(method,path);JsonNode schema=reply.StatusCode>=400?route["error_response"]!:route["response"]!;
        if(!Valid(schema,reply.Body,0))throw new InvalidOperationException("Handler response violates canonical wire: "+method+" "+Codec.String(route,"path"));
    }
    public void Validate(string type,JsonNode value)
    {
        if(!definitions.TryGetPropertyValue(type,out var schema) || schema is null || !Valid(schema,value,0))
            throw new ApiFault("invalid_schema",400);
    }
    private bool Valid(JsonNode schema,JsonNode? value,int depth)
    {
        if(depth>32)return false;
        if(schema["$ref"] is JsonValue reference)
        {
            string name=reference.GetValue<string>().Replace("#/$defs/","",StringComparison.Ordinal);
            return definitions[name] is JsonNode target && Valid(target,value,depth+1);
        }
        if(schema["oneOf"] is JsonArray alternatives) return alternatives.Count(s=>s is not null && Valid(s,value,depth+1))==1;
        if(schema["const"] is JsonNode constant && !JsonNode.DeepEquals(constant,value))return false;
        if(schema["enum"] is JsonArray choices && !choices.Any(c=>JsonNode.DeepEquals(c,value)))return false;
        if(schema["type"] is JsonArray types) return types.Any(t=>t is not null && ValidWithType(schema,value,t.GetValue<string>(),depth));
        return ValidWithType(schema,value,schema["type"]?.GetValue<string>()??"",depth);
    }
    private bool ValidWithType(JsonNode schema,JsonNode? value,string type,int depth)
    {
        if(type=="null")return value is null;
        if(value is null)return false;
        if(type=="object")
        {
            if(value is not JsonObject o)return false;
            var props=schema["properties"]?.AsObject()??new JsonObject();
            foreach(var key in schema["required"]?.AsArray()??new JsonArray())if(key is not null && !o.ContainsKey(key.GetValue<string>()))return false;
            foreach(var p in o)
                if(props[p.Key] is JsonNode child) {if(!Valid(child,p.Value,depth+1))return false;}
                else if(schema["additionalProperties"]?.GetValue<bool>()==false)return false;
            return true;
        }
        if(type=="array")
        {
            if(value is not JsonArray a || a.Count>(schema["maxItems"]?.GetValue<int>()??int.MaxValue)||a.Count<(schema["minItems"]?.GetValue<int>()??0))return false;
            if(schema["items"] is JsonNode child)foreach(var item in a)if(!Valid(child,item,depth+1))return false;
            return true;
        }
        if(type=="string")
        {
            if(value is not JsonValue v || !v.TryGetValue<string>(out string? text) || text is null || text.Length>(schema["maxLength"]?.GetValue<int>()??int.MaxValue))return false;
            string? format=schema["format"]?.GetValue<string>();
            if(format=="uuid")return Guid.TryParseExact(text,"D",out _);
            if(format=="date-time")return DateTimeOffset.TryParse(text,CultureInfo.InvariantCulture,DateTimeStyles.RoundtripKind,out DateTimeOffset date) && date.Offset==TimeSpan.Zero;
            return true;
        }
        if(type=="integer")
        {
            if(!Codec.Integer(value,out long number))return false;
            return number>=(schema["minimum"]?.GetValue<long>()??long.MinValue) && number<=(schema["maximum"]?.GetValue<long>()??long.MaxValue);
        }
        if(type=="boolean")return value is JsonValue b && b.TryGetValue<bool>(out _);
        return type=="";
    }
}
