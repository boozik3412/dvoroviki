#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Dvoroviki.R1.Client;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Dvoroviki.R1.Content
{
    internal static class StrictContentJson
    {
        public static JObject Pinned(byte[] bytes, string hash)
        {
            if (bytes == null || bytes.Length > 1024 * 1024 || MvpMigration.Hash(bytes) != hash)
                throw new InvalidDataException("Content hash or size mismatch.");
            return Object(new UTF8Encoding(false, true).GetString(bytes));
        }
        public static JObject Object(string json, int maximumCharacters = 1024 * 1024)
        {
            if (json == null || json.Length > maximumCharacters) throw new InvalidDataException("JSON exceeds bounds.");
            // Json.NET otherwise permits comments; the producer's contract is strict JSON.
            using (var scan = Reader(json))
                while (scan.Read()) if (scan.TokenType == JsonToken.Comment) throw new InvalidDataException("JSON comments are not accepted.");
            using (var reader = Reader(json))
            {
                var value = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
                if (reader.Read()) throw new InvalidDataException("Trailing JSON content.");
                return value;
            }
        }
        private static JsonTextReader Reader(string json) => new JsonTextReader(new StringReader(json))
        { DateParseHandling = DateParseHandling.None, FloatParseHandling = FloatParseHandling.Decimal, MaxDepth = 32 };
        public static void Keys(JObject value, params string[] expected)
        {
            var actual = new HashSet<string>(value.Properties().Select(x => x.Name), StringComparer.Ordinal);
            if (!actual.SetEquals(expected)) throw new InvalidDataException("Content fields do not match the pinned schema.");
        }
        public static JObject Obj(JToken? token) => token as JObject ?? throw new InvalidDataException("Expected an object.");
        public static JArray Array(JToken? token, int minimum = 0, int maximum = 128)
        {
            if (!(token is JArray values) || values.Count < minimum || values.Count > maximum) throw new InvalidDataException("Invalid array size/type.");
            return values;
        }
        public static string Text(JToken? token, int maximum = 20000)
        {
            if (token == null || token.Type != JTokenType.String) throw new InvalidDataException("Expected text.");
            string value = token.Value<string>()!;
            if (string.IsNullOrWhiteSpace(value) || value.Length > maximum) throw new InvalidDataException("Invalid text length.");
            return value;
        }
        public static int Integer(JToken? token, int minimum, int maximum)
        {
            if (token == null || token.Type != JTokenType.Integer) throw new InvalidDataException("Expected an integer, not a boolean or float.");
            long value = token.Value<long>();
            if (value < minimum || value > maximum) throw new InvalidDataException("Integer outside bounds.");
            return (int)value;
        }
        public static bool Boolean(JToken? token)
        { if (token == null || token.Type != JTokenType.Boolean) throw new InvalidDataException("Expected a boolean."); return token.Value<bool>(); }
        public static string[] Strings(JToken? token, int minimum = 0, int maximum = 128) => Array(token, minimum, maximum).Select(x => Text(x)).ToArray();
        public static void Common(JObject document)
        {
            if (Text(document["schema_version"]) != "r1-content-1" || Text(document["content_version"]) != "r1-v001" ||
                Text(document["locale"]) != "ru" || !Boolean(document["free"])) throw new InvalidDataException("Unsupported content version/channel.");
            JObject status = Obj(document["status"]);
            string[] keys = { "content", "editorial", "rights", "age", "owner", "art", "audio", "runtime" };
            string[] values = { "draft", "editorial_pending", "rights_review_pending", "specialist_review_pending", "pending", "not_delivered", "not_delivered", "NOT_RUN" };
            Keys(status, keys);
            for (int i = 0; i < keys.Length; i++) if (Text(status[keys[i]]) != values[i]) throw new InvalidDataException("Unrecognised content approval state.");
        }
    }
}
