#nullable enable
using System;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Dvoroviki.R1.Wire
{
    internal sealed class MembershipConverter : JsonConverter
    {
        public override bool CanWrite => false;
        public override bool CanConvert(Type objectType) => objectType == typeof(IMembershipView);
        public override object ReadJson(JsonReader reader, Type objectType, object? existingValue, JsonSerializer serializer)
        {
            JObject value = JObject.Load(reader);
            if (value["community_id"] != null && value["group_id"] == null) return value.ToObject<Membership>(serializer)!;
            if (value["group_id"] != null && value["community_id"] == null) return value.ToObject<FamilyMembership>(serializer)!;
            throw new JsonSerializationException("Ambiguous membership projection.");
        }
        public override void WriteJson(JsonWriter writer, object? value, JsonSerializer serializer) => throw new NotSupportedException("Read-only membership union.");
    }
}
