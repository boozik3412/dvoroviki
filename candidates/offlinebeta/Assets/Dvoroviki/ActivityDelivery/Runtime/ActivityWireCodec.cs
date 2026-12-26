#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Dvoroviki.Activity.Client;
using UnityEngine;

namespace Dvoroviki.ActivityDelivery.Client
{
    public sealed class ActivityLeaseContext
    {
        internal ActivityLeaseContext(Guid leaseId, Guid profileId, Guid deviceId,
            string regionId, long profileRevision, DateTimeOffset issuedAt,
            DateTimeOffset expiresAt, string rulesVersion, Guid[] heroes, Guid activeHero)
        {
            LeaseId = leaseId; ProfileId = profileId; DeviceId = deviceId;
            RegionId = regionId; ProfileRevision = profileRevision;
            IssuedAt = issuedAt; ExpiresAt = expiresAt; RulesVersion = rulesVersion;
            HeroIds = (Guid[])heroes.Clone(); ActiveHeroId = activeHero;
        }
        public Guid LeaseId { get; }
        public Guid ProfileId { get; }
        public Guid DeviceId { get; }
        public string RegionId { get; }
        public long ProfileRevision { get; }
        public DateTimeOffset IssuedAt { get; }
        public DateTimeOffset ExpiresAt { get; }
        public string RulesVersion { get; }
        public Guid[] HeroIds { get; }
        public Guid ActiveHeroId { get; }
    }

    /// <summary>Narrow INTERNAL schema-v1 codec; response types have no schema field.</summary>
    public static class ActivityWireCodec
    {
        private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);
        private const int MaximumResponseBytes = 65_536;

        public static byte[] StartBytes(SyntheticCarrier carrier, long revision)
        {
            if (revision < 1) throw new ArgumentOutOfRangeException(nameof(revision));
            var request = new StartRequest
            {
                schema_version = 1,
                profile_id = ActivityDeliveryFixtures.ProfileFor(carrier).ToString("D"),
                device_id = ActivityDeliveryFixtures.Device.ToString("D"),
                capability = "ready", region_id = ActivityDeliveryFixtures.Region,
                revision = revision
            };
            return StrictUtf8.GetBytes(JsonUtility.ToJson(request));
        }

        public static bool TryLease(byte[]? response, SyntheticCarrier carrier,
            long expectedRevision, out ActivityLeaseContext? lease, out string reason)
        {
            lease = null;
            if (!TryReadExact(response, out LeaseResponse? wire) || wire == null)
            { reason = "lease_json_invalid"; return false; }
            Guid profile = ActivityDeliveryFixtures.ProfileFor(carrier);
            if (!CanonicalGuid(wire.lease_id, out Guid leaseId) ||
                wire.profile_id != profile.ToString("D") ||
                wire.device_id != ActivityDeliveryFixtures.Device.ToString("D") ||
                wire.region_id != ActivityDeliveryFixtures.Region ||
                wire.profile_revision != expectedRevision || expectedRevision < 1 ||
                string.IsNullOrWhiteSpace(wire.rules_version) ||
                wire.rules_version.Length > 64 ||
                wire.bound_hero_ids == null || wire.bound_hero_ids.Length < 1 ||
                wire.bound_hero_ids.Length > 3 ||
                !CanonicalGuid(wire.active_hero_id, out Guid activeHero) ||
                !Utc(wire.issued_at, out DateTimeOffset issued) ||
                !Utc(wire.expires_at, out DateTimeOffset expires) ||
                !Utc(wire.server_time, out DateTimeOffset serverTime) ||
                serverTime != issued || expires - issued != TimeSpan.FromHours(24))
            { reason = "lease_binding_invalid"; return false; }
            var heroes = new Guid[wire.bound_hero_ids.Length];
            var unique = new HashSet<Guid>();
            bool activeBound = false;
            for (int index = 0; index < heroes.Length; index++)
            {
                if (!CanonicalGuid(wire.bound_hero_ids[index], out Guid hero) ||
                    !unique.Add(hero))
                { reason = "lease_heroes_invalid"; return false; }
                heroes[index] = hero;
                if (hero == activeHero) activeBound = true;
            }
            if (!activeBound) { reason = "active_hero_foreign"; return false; }
            lease = new ActivityLeaseContext(leaseId, profile, ActivityDeliveryFixtures.Device,
                wire.region_id, wire.profile_revision, issued, expires,
                wire.rules_version, heroes, activeHero);
            reason = string.Empty;
            return true;
        }

        public static byte[] FinishBytes(ActivityLeaseContext lease, Guid eventId,
            ActivitySegmentMapping mapping)
        {
            if (lease == null || eventId == Guid.Empty || mapping == null || !mapping.CanSend)
                throw new ArgumentException("A proven lease, event and segment are required.");
            WireActivitySegment segment = JsonUtility.FromJson<WireActivitySegment>(mapping.WireJson);
            if (segment == null) throw new InvalidOperationException("Mapped segment is missing.");
            var request = new FinishRequest
            {
                schema_version = 1, event_id = eventId.ToString("D"),
                profile_id = lease.ProfileId.ToString("D"),
                device_id = lease.DeviceId.ToString("D"),
                segments = new[] { segment }
            };
            return StrictUtf8.GetBytes(JsonUtility.ToJson(request));
        }

        public static bool TryReceipt(byte[]? response, ActivityLeaseContext lease,
            Guid eventId, long measuredSteps, string expectedDayKey,
            out ActivityReceiptView? receipt,
            out string reason)
        {
            receipt = null;
            if (lease == null || eventId == Guid.Empty || measuredSteps < 0 ||
                !TryReadExact(response, out ReceiptResponse? wire) || wire == null)
            { reason = "receipt_json_invalid"; return false; }
            if (!CanonicalGuid(wire.receipt_id, out Guid receiptId) ||
                wire.event_id != eventId.ToString("D") ||
                wire.lease_id != lease.LeaseId.ToString("D") ||
                (wire.status != "accepted" && wire.status != "pending_review") ||
                wire.xp_delta < 0 || wire.sparks_delta < 0 ||
                wire.expedition_delta < 0 || wire.accepted_steps_delta < 0 ||
                wire.accepted_steps_delta > measuredSteps ||
                wire.accepted_steps_today < wire.accepted_steps_delta ||
                wire.region_progress < wire.expedition_delta ||
                wire.state_revision <= lease.ProfileRevision ||
                wire.balance_version != lease.RulesVersion ||
                wire.day_key != expectedDayKey ||
                !DateTime.TryParseExact(wire.day_key, "yyyy-MM-dd",
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out _) ||
                wire.reasons == null || wire.reasons.Length < 1 || wire.reasons.Length > 16 ||
                wire.hero_xp_deltas == null ||
                wire.hero_xp_deltas.Length != lease.HeroIds.Length)
            { reason = "receipt_binding_invalid"; return false; }
            if (wire.status == "pending_review" &&
                (wire.xp_delta != 0 || wire.sparks_delta != 0 ||
                 wire.expedition_delta != 0 || wire.accepted_steps_delta != 0))
            { reason = "pending_positive_delta"; return false; }
            foreach (string entry in wire.reasons)
                if (string.IsNullOrWhiteSpace(entry) || entry.Length > 64)
                { reason = "receipt_reason_invalid"; return false; }
            var unique = new HashSet<Guid>();
            long heroXp = 0;
            foreach (HeroDelta item in wire.hero_xp_deltas)
            {
                if (item == null || !CanonicalGuid(item.hero_id, out Guid hero) ||
                    Array.IndexOf(lease.HeroIds, hero) < 0 || !unique.Add(hero) ||
                    item.xp_delta < 0 || item.total_xp < item.xp_delta || item.level < 1)
                { reason = "receipt_hero_invalid"; return false; }
                try { heroXp = checked(heroXp + item.xp_delta); }
                catch (OverflowException) { reason = "receipt_xp_overflow"; return false; }
            }
            if (heroXp != wire.xp_delta)
            { reason = "receipt_xp_mismatch"; return false; }
            receipt = new ActivityReceiptView(receiptId, wire.status, wire.state_revision,
                wire.xp_delta, wire.sparks_delta, wire.expedition_delta,
                wire.accepted_steps_delta);
            reason = string.Empty;
            return true;
        }

        internal static string DayKey(ActivityLeaseContext lease, LocalStepSegment segment)
        {
            if (lease == null || segment == null)
                throw new ArgumentNullException(nameof(segment));
            long start = segment.checkpoints != null && segment.checkpoints.Length > 0 ?
                segment.checkpoints[0].observed_utc_ms : lease.IssuedAt.ToUnixTimeMilliseconds();
            if (start <= 0 || start > 253_402_300_799_999L)
                throw new ArgumentOutOfRangeException(nameof(segment));
            return DateTimeOffset.FromUnixTimeMilliseconds(start).UtcDateTime
                .ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        internal static bool TryReadExact<T>(byte[]? bytes, out T? value) where T : class
        {
            value = null;
            if (bytes == null || bytes.Length < 2 || bytes.Length > MaximumResponseBytes)
                return false;
            string json;
            try { json = StrictUtf8.GetString(bytes); }
            catch (DecoderFallbackException) { return false; }
            if (json[0] != '{' || json[json.Length - 1] != '}') return false;
            try
            {
                value = JsonUtility.FromJson<T>(json);
                return value != null && string.Equals(JsonUtility.ToJson(value), json,
                    StringComparison.Ordinal);
            }
            catch (ArgumentException) { value = null; return false; }
        }

        private static bool CanonicalGuid(string? text, out Guid value)
        {
            value = Guid.Empty;
            return Guid.TryParseExact(text, "D", out value) && value != Guid.Empty &&
                string.Equals(value.ToString("D"), text, StringComparison.Ordinal);
        }

        private static bool Utc(string? text, out DateTimeOffset value)
        {
            value = default;
            return DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture,
                DateTimeStyles.None, out value) && value.Offset == TimeSpan.Zero;
        }

        [Serializable] private sealed class StartRequest
        {
            public int schema_version;
            public string profile_id = string.Empty, device_id = string.Empty;
            public string capability = string.Empty, region_id = string.Empty;
            public long revision;
        }

        [Serializable] private sealed class FinishRequest
        {
            public int schema_version;
            public string event_id = string.Empty, profile_id = string.Empty, device_id = string.Empty;
            public WireActivitySegment[] segments = Array.Empty<WireActivitySegment>();
        }

        [Serializable] private sealed class LeaseResponse
        {
            public string lease_id = string.Empty, profile_id = string.Empty, device_id = string.Empty;
            public string region_id = string.Empty, issued_at = string.Empty, expires_at = string.Empty;
            public string server_time = string.Empty, rules_version = string.Empty;
            public long profile_revision;
            public string[] bound_hero_ids = Array.Empty<string>();
            public string active_hero_id = string.Empty;
        }

        [Serializable] private sealed class HeroDelta
        {
            public string hero_id = string.Empty;
            public long xp_delta, total_xp;
            public int level;
        }

        [Serializable] private sealed class ReceiptResponse
        {
            public string receipt_id = string.Empty, event_id = string.Empty, lease_id = string.Empty;
            public string status = string.Empty;
            public long xp_delta, sparks_delta, expedition_delta, accepted_steps_delta;
            public long accepted_steps_today, region_progress;
            public HeroDelta[] hero_xp_deltas = Array.Empty<HeroDelta>();
            public string[] reasons = Array.Empty<string>();
            public string balance_version = string.Empty, day_key = string.Empty;
            public long state_revision;
        }
    }
}
