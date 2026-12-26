using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;

namespace Dvoroviki.ReceiptPrototype
{
    internal static class ActivityRequestParsing
    {
        private static readonly string[] StartProperties =
            { "schema_version", "profile_id", "device_id", "capability", "region_id", "revision" };
        private static readonly string[] FinishProperties =
            { "schema_version", "event_id", "profile_id", "device_id", "segments" };
        private static readonly string[] SegmentProperties =
            { "segment_id", "source", "boot_id", "phase", "gap_reason", "start_utc_ms",
                "end_utc_ms", "measured_steps", "unattributed_steps", "checkpoints" };
        private static readonly string[] CheckpointProperties =
            { "counter", "event_elapsed_nanos", "observed_elapsed_nanos", "observed_utc_ms" };

        internal static async Task<ActivityStartInput> ReadStart(HttpRequest request)
        {
            using JsonDocument document = await ReadDocument(request).ConfigureAwait(false);
            JsonElement root = document.RootElement;
            if (!Exact(root, StartProperties) || !Long(root, "schema_version", out long schema) ||
                schema != ActivityPrototypeContract.SchemaVersion ||
                !GuidValue(root, "profile_id", out Guid profile) ||
                !GuidValue(root, "device_id", out Guid device) ||
                !String(root, "capability", out string capability) ||
                !String(root, "region_id", out string region) ||
                !Long(root, "revision", out long revision) || revision < 1)
                throw ApiException.BadRequest("schema_invalid");
            return new ActivityStartInput((int)schema, profile, device, capability, region, revision);
        }

        internal static async Task<ActivityFinishInput> ReadFinish(HttpRequest request, Guid leaseId)
        {
            if (leaseId == Guid.Empty) throw ApiException.BadRequest("schema_invalid");
            using JsonDocument document = await ReadDocument(request).ConfigureAwait(false);
            JsonElement root = document.RootElement;
            if (!Exact(root, FinishProperties) || !Long(root, "schema_version", out long schema) ||
                schema != ActivityPrototypeContract.SchemaVersion ||
                !GuidValue(root, "event_id", out Guid eventId) ||
                !GuidValue(root, "profile_id", out Guid profileId) ||
                !GuidValue(root, "device_id", out Guid deviceId) ||
                !root.TryGetProperty("segments", out JsonElement array) ||
                array.ValueKind != JsonValueKind.Array ||
                array.GetArrayLength() < 1 || array.GetArrayLength() > 128)
                throw ApiException.BadRequest("schema_invalid");
            var segments = new List<ActivitySegmentInput>();
            foreach (JsonElement element in array.EnumerateArray())
                segments.Add(ReadSegment(element));
            return new ActivityFinishInput((int)schema, eventId, profileId, deviceId,
                leaseId, segments.ToArray());
        }

        private static ActivitySegmentInput ReadSegment(JsonElement element)
        {
            if (!Exact(element, SegmentProperties) ||
                !GuidValue(element, "segment_id", out Guid segmentId) ||
                !String(element, "source", out string source) ||
                !String(element, "boot_id", out string bootId, allowEmpty: true) ||
                !String(element, "phase", out string phase) ||
                !String(element, "gap_reason", out string gapReason) ||
                !Long(element, "start_utc_ms", out long start) ||
                !Long(element, "end_utc_ms", out long end) ||
                !Long(element, "measured_steps", out long measured) ||
                !Long(element, "unattributed_steps", out long unattributed) ||
                !element.TryGetProperty("checkpoints", out JsonElement array) ||
                array.ValueKind != JsonValueKind.Array || array.GetArrayLength() > 512)
                throw ApiException.BadRequest("schema_invalid");
            var points = new List<ActivityCheckpointInput>();
            foreach (JsonElement point in array.EnumerateArray())
            {
                if (!Exact(point, CheckpointProperties) ||
                    !Long(point, "counter", out long counter) ||
                    !Long(point, "event_elapsed_nanos", out long eventElapsed) ||
                    !Long(point, "observed_elapsed_nanos", out long observedElapsed) ||
                    !Long(point, "observed_utc_ms", out long utcMs))
                    throw ApiException.BadRequest("schema_invalid");
                points.Add(new ActivityCheckpointInput(counter, eventElapsed, observedElapsed, utcMs));
            }
            var segment = new ActivitySegmentInput(segmentId, source, bootId, phase, gapReason,
                start, end, measured, unattributed, points.ToArray());
            if (bootId.Length == 0 && !ActivityReceiptService.IsMissingBaselineSentinel(segment))
                throw ApiException.BadRequest("source_invalid");
            return segment;
        }

        private static async Task<JsonDocument> ReadDocument(HttpRequest request)
        {
            if (request.ContentLength > 1_048_576)
                throw ApiException.BadRequest("schema_invalid");
            try { return await JsonDocument.ParseAsync(request.Body).ConfigureAwait(false); }
            catch (JsonException) { throw ApiException.BadRequest("schema_invalid"); }
        }

        private static bool Exact(JsonElement element, IEnumerable<string> names)
        {
            if (element.ValueKind != JsonValueKind.Object) return false;
            var remaining = new HashSet<string>(names, StringComparer.Ordinal);
            foreach (JsonProperty property in element.EnumerateObject())
                if (!remaining.Remove(property.Name)) return false;
            return remaining.Count == 0;
        }

        private static bool Long(JsonElement parent, string name, out long value)
        {
            value = 0;
            return parent.TryGetProperty(name, out JsonElement element) &&
                element.ValueKind == JsonValueKind.Number && element.TryGetInt64(out value);
        }

        private static bool GuidValue(JsonElement parent, string name, out Guid value)
        {
            value = Guid.Empty;
            return String(parent, name, out string text) &&
                Guid.TryParse(text, out value) && value != Guid.Empty;
        }

        private static bool String(JsonElement parent, string name, out string value,
            bool allowEmpty = false)
        {
            value = string.Empty;
            if (!parent.TryGetProperty(name, out JsonElement element) ||
                element.ValueKind != JsonValueKind.String)
                return false;
            string? text = element.GetString();
            if (text == null ||
                (text.Length == 0 ? !allowEmpty : string.IsNullOrWhiteSpace(text))) return false;
            value = text;
            return true;
        }
    }
}
