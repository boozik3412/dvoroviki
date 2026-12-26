using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;

namespace Dvoroviki.ReceiptPrototype
{
    internal sealed class TicketInput
    {
        internal TicketInput(Guid profileId, string kind, string contentId)
        {
            ProfileId = profileId;
            Kind = kind;
            ContentId = contentId;
        }

        internal Guid ProfileId { get; }
        internal string Kind { get; }
        internal string ContentId { get; }
    }

    internal sealed class CompletionInput
    {
        internal CompletionInput(int schemaVersion, Guid eventId, Guid profileId, string kind,
            Guid authorizationId, DateTimeOffset occurredAt, string puzzleId, string[] commands)
        {
            SchemaVersion = schemaVersion;
            EventId = eventId;
            ProfileId = profileId;
            Kind = kind;
            AuthorizationId = authorizationId;
            OccurredAt = occurredAt;
            PuzzleId = puzzleId;
            Commands = (string[])commands.Clone();
            PayloadHash = CreatePayloadHash();
        }

        internal int SchemaVersion { get; }
        internal Guid EventId { get; }
        internal Guid ProfileId { get; }
        internal string Kind { get; }
        internal Guid AuthorizationId { get; }
        internal DateTimeOffset OccurredAt { get; }
        internal string PuzzleId { get; }
        internal string[] Commands { get; }
        internal string PayloadHash { get; }

        private string CreatePayloadHash()
        {
            var buffer = new ArrayBufferWriter<byte>();
            using (var writer = new Utf8JsonWriter(buffer))
            {
                writer.WriteStartObject();
                writer.WriteNumber("schema_version", SchemaVersion);
                writer.WriteString("profile_id", ProfileId);
                writer.WriteString("kind", Kind);
                writer.WriteString("authorization_id", AuthorizationId);
                writer.WriteString("puzzle_id", PuzzleId);
                writer.WriteStartArray("commands");
                foreach (string command in Commands) writer.WriteStringValue(command);
                writer.WriteEndArray();
                writer.WriteEndObject();
            }
            return Convert.ToHexString(SHA256.HashData(buffer.WrittenSpan)).ToLowerInvariant();
        }
    }

    internal static class RequestParsing
    {
        private static readonly string[] TicketProperties = { "profile_id", "kind", "content_id" };
        private static readonly string[] CompletionProperties =
            { "schema_version", "event_id", "profile_id", "kind", "authorization_id", "occurred_at", "payload" };
        private static readonly string[] PayloadProperties = { "puzzle_id", "commands" };

        internal static async Task<TicketInput> ReadTicket(HttpRequest request)
        {
            using JsonDocument document = await ReadDocument(request);
            JsonElement root = document.RootElement;
            if (!HasExactProperties(root, TicketProperties) ||
                !TryGuid(root, "profile_id", out Guid profileId) ||
                !TryString(root, "kind", out string kind) ||
                !TryString(root, "content_id", out string contentId))
                throw ApiException.BadRequest("schema_invalid");
            return new TicketInput(profileId, kind, contentId);
        }

        internal static async Task<CompletionInput> ReadCompletion(HttpRequest request)
        {
            using JsonDocument document = await ReadDocument(request);
            JsonElement root = document.RootElement;
            if (!HasExactProperties(root, CompletionProperties) ||
                !root.TryGetProperty("schema_version", out JsonElement schemaElement) ||
                schemaElement.ValueKind != JsonValueKind.Number ||
                !schemaElement.TryGetInt32(out int schemaVersion) ||
                !TryGuid(root, "event_id", out Guid eventId) ||
                !TryGuid(root, "profile_id", out Guid profileId) ||
                !TryString(root, "kind", out string kind) ||
                !TryGuid(root, "authorization_id", out Guid authorizationId) ||
                !TryString(root, "occurred_at", out string occurredText) ||
                !DateTimeOffset.TryParse(occurredText, CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out DateTimeOffset occurredAt) ||
                !root.TryGetProperty("payload", out JsonElement payload) ||
                !HasExactProperties(payload, PayloadProperties) ||
                !TryString(payload, "puzzle_id", out string puzzleId) ||
                !payload.TryGetProperty("commands", out JsonElement commandsElement) ||
                commandsElement.ValueKind != JsonValueKind.Array)
                throw ApiException.BadRequest("schema_invalid");
            var commands = new List<string>();
            foreach (JsonElement item in commandsElement.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.String || item.GetString() == null)
                    throw ApiException.BadRequest("answer_invalid");
                commands.Add(item.GetString()!);
            }
            return new CompletionInput(schemaVersion, eventId, profileId, kind, authorizationId,
                occurredAt, puzzleId, commands.ToArray());
        }

        private static async Task<JsonDocument> ReadDocument(HttpRequest request)
        {
            try { return await JsonDocument.ParseAsync(request.Body); }
            catch (JsonException) { throw ApiException.BadRequest("schema_invalid"); }
        }

        private static bool HasExactProperties(JsonElement element, IEnumerable<string> names)
        {
            if (element.ValueKind != JsonValueKind.Object) return false;
            var remaining = new HashSet<string>(names, StringComparer.Ordinal);
            foreach (JsonProperty property in element.EnumerateObject())
                if (!remaining.Remove(property.Name)) return false;
            return remaining.Count == 0;
        }

        private static bool TryGuid(JsonElement parent, string name, out Guid value)
        {
            value = default;
            return TryString(parent, name, out string text) && Guid.TryParse(text, out value);
        }

        private static bool TryString(JsonElement parent, string name, out string value)
        {
            value = string.Empty;
            if (!parent.TryGetProperty(name, out JsonElement element) || element.ValueKind != JsonValueKind.String)
                return false;
            string? text = element.GetString();
            if (string.IsNullOrWhiteSpace(text)) return false;
            value = text;
            return true;
        }
    }

    internal sealed class ApiException : Exception
    {
        internal ApiException(int statusCode, string code, bool retryable = false) : base(code)
        {
            StatusCode = statusCode;
            Code = code;
            Retryable = retryable;
        }

        internal int StatusCode { get; }
        internal string Code { get; }
        internal bool Retryable { get; }
        internal static ApiException BadRequest(string code) => new ApiException(StatusCodes.Status400BadRequest, code);
        internal static ApiException Forbidden(string code) => new ApiException(StatusCodes.Status403Forbidden, code);
        internal static ApiException NotFound(string code) => new ApiException(StatusCodes.Status404NotFound, code);
        internal static ApiException Conflict(string code) => new ApiException(StatusCodes.Status409Conflict, code);
        internal static ApiException Unavailable(string code) => new ApiException(StatusCodes.Status503ServiceUnavailable, code, true);
    }
}
