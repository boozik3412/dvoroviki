#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Dvoroviki.R1.InternalChannel01
{
    // Standalone pure validation proposal, NOT compiled/installed in C08/S0105 here.
    // Newtonsoft.Json is already a pinned C08 dependency; no new package or service.
    public sealed class ChannelFault : IOException
    {
        public ChannelFault(string code) : base(code) { Code = code; }
        public string Code { get; }
    }
    public sealed class OperatorEvidence
    {
        public bool DedicatedAndroidBuild;
        public bool ExplicitInternalChoice;
        public bool AndroidCandidateGrantVerified;
        public bool TransportLeaseVerified;
        public bool BackendGrantVerified;
        public string ChannelId = "";
        public string ServerManifestSha256 = "";
        public DateTimeOffset ExpiresUtc;
    }
    public sealed class SessionProjection
    {
        // Projection of a successfully decoded, possession-authenticated session; never a bearer.
        public string ProfileKey = "";
        public string Purpose = "";
        public string AgePolicyState = "";
        public bool FixtureOnly;
        public DateTimeOffset ExpiresUtc;
    }
    public sealed class ProfileBinding
    {
        public string ProfileKey = "";
        public string Origin = "";
        public string ChannelId = "";
    }
    public static class InternalChannelContractV1
    {
        public const string ChannelId = "dv-r1-s0105-internal-usb01";
        public const string Origin = "http://127.0.0.1:18314";
        public const string WsUri = "ws://127.0.0.1:18314/v1/ws";
        public const string Envelope = "r1-wire-1.3.0";
        public const string Manifest = "4596d335e85713a221706d401b34731934e0e166b3a5c05b2f4a9203c4003c3d";
        public const string Bundle = "4865829fe37e71b671738b34e6ef806b0bb623ee1893c45913ec5c0eea35a507";
        public const string ContractHash = "a7fd5fe9faa613a98bf0e6d4b2e701a894b7bde4432fecea30e31510e11d74d3";
        public static readonly DateTimeOffset NotAfter = DateTimeOffset.Parse("2026-11-25T23:59:59Z", CultureInfo.InvariantCulture);
        private static readonly string[] Modes = { "chalk", "automatics", "varezhka" };
        private static readonly string[] Scopes = { "home", "yard", "school", "district", "city", "country" };
        private static readonly string[] Categories = { "chalk", "automatics", "varezhka", "adventure" };
        private static readonly string[] Gates = { "real_users_age_consent_channel", "production_content_approval", "store_provider", "pilot_acceptance" };
        private static void Need(bool ok, string code) { if (!ok) throw new ChannelFault(code); }
        private static void Keys(JObject o, params string[] names)
        { Need(o.Properties().Select(p => p.Name).OrderBy(x => x, StringComparer.Ordinal).SequenceEqual(names.OrderBy(x => x, StringComparer.Ordinal)), "descriptor_shape"); }
        private static void Equal(JToken? value, object expected)
        { Need(value != null && JToken.DeepEquals(value, JToken.FromObject(expected)), "descriptor_mismatch"); }
        private static JObject Object(JObject o, string key)
        { var child = o[key] as JObject; Need(child != null, "descriptor_shape"); return child!; }
        public static string Sha256(byte[] bytes)
        { using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant(); }
        public static JObject ParsePinnedDescriptor(byte[] bytes, string trustedBuildSha256)
        {
            // trustedBuildSha256 MUST come from frozen candidate composition, not from this JSON/user URL.
            Need(bytes.Length > 0 && bytes.Length <= 32768 && trustedBuildSha256.Length == 64 && Sha256(bytes) == trustedBuildSha256, "descriptor_pin_mismatch");
            JObject d;
            try
            {
                using (var reader = new JsonTextReader(new StringReader(new UTF8Encoding(false, true).GetString(bytes))) { DateParseHandling = DateParseHandling.None, MaxDepth = 16 })
                {
                    d = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
                    Need(!reader.Read(), "descriptor_shape");
                }
            }
            catch (JsonException) { throw new ChannelFault("descriptor_shape"); }
            Keys(d, "schema_version", "channel_id", "environment", "activation", "not_after_utc", "transport", "accepted_backend", "capability_requirements", "coverage", "profile_policy");
            Equal(d["schema_version"], "s01-internal-android-channel/1"); Equal(d["channel_id"], ChannelId);
            Equal(d["environment"], "internal_synthetic"); Equal(d["activation"], "proposal_requires_fresh_owner_grants"); Equal(d["not_after_utc"], "2026-11-25T23:59:59Z");
            var t = Object(d, "transport"); Keys(t, "kind", "http_origin", "websocket_uri", "cleartext_scope", "remote_testers_supported", "redirects", "proxy");
            Equal(t["kind"], "owner_controlled_usb_reverse_proposal"); Equal(t["http_origin"], Origin); Equal(t["websocket_uri"], WsUri);
            Equal(t["cleartext_scope"], "explicit_internal_loopback_only"); Equal(t["remote_testers_supported"], false); Equal(t["redirects"], false); Equal(t["proxy"], false);
            var b = Object(d, "accepted_backend"); Keys(b, "bundle_sha256", "manifest_sha256", "source_commit", "wire_envelope", "contract_revision", "contract_sha256", "websocket_subprotocol");
            Equal(b["bundle_sha256"], Bundle); Equal(b["manifest_sha256"], Manifest); Equal(b["source_commit"], "e36d58ad1a078fa96839f6a55528ca5cafa5f69c");
            Equal(b["wire_envelope"], Envelope); Equal(b["contract_revision"], "r1-wire-1.3.0-e02.2-team-loadout01"); Equal(b["contract_sha256"], ContractHash); Equal(b["websocket_subprotocol"], "dvoroviki.r1.v1");
            var c = Object(d, "capability_requirements"); Keys(c, "fixture_only", "real_users_enabled", "modes", "policy_gates");
            Equal(c["fixture_only"], true); Equal(c["real_users_enabled"], false); Equal(c["modes"], Modes); Equal(c["policy_gates"], Gates);
            var coverage = Object(d, "coverage"); Keys(coverage, "arenas", "cooperative", "cooperative_participants", "rating_scopes", "rating_categories", "nearby");
            Equal(coverage["arenas"], new[] { "chalk", "automatics" }); Equal(coverage["cooperative"], "varezhka"); Equal(coverage["cooperative_participants"], new[] { 2, 3, 4 });
            Equal(coverage["rating_scopes"], Scopes); Equal(coverage["rating_categories"], Categories); Equal(coverage["nearby"], "offline_same_device_2_to_6_zero_network_reward");
            var p = Object(d, "profile_policy"); Keys(p, "authority", "age_policy_state", "real_enrollment", "mandatory_parent_account", "family_new_features");
            Equal(p["authority"], "signed_synthetic_possession"); Equal(p["age_policy_state"], "unknown"); Equal(p["real_enrollment"], "not_supported");
            Equal(p["mandatory_parent_account"], false); Equal(p["family_new_features"], "not_in_scope_DV_T032_spec_pending"); return d;
        }
        public static void ValidateOrigin(string value)
        { Need(value == Origin || value == Origin + "/", "endpoint_denied"); }
        public static void ValidateOperator(OperatorEvidence e, DateTimeOffset now)
        {
            Need(e.DedicatedAndroidBuild && e.ExplicitInternalChoice && e.AndroidCandidateGrantVerified && e.TransportLeaseVerified && e.BackendGrantVerified, "channel_inactive");
            Need(e.ChannelId == ChannelId && e.ServerManifestSha256 == Manifest, "channel_binding_mismatch");
            Need(e.ExpiresUtc > now && e.ExpiresUtc <= NotAfter && now < NotAfter, "channel_expired");
        }
        public static void ValidateCapabilities(JObject? caps)
        {
            Need(caps != null, "capabilities_missing");
            var modes = caps!["modes"] as JArray; var gates = caps["policy_gates"] as JArray;
            Need(caps["contract_version"]?.Type == JTokenType.String && (string?)caps["contract_version"] == Envelope &&
                caps["fixture_only"]?.Type == JTokenType.Boolean && (bool)caps["fixture_only"]! &&
                caps["real_users_enabled"]?.Type == JTokenType.Boolean && !(bool)caps["real_users_enabled"]!, "capabilities_mismatch");
            Need(modes != null && modes.Count == 3 && modes.All(x => x.Type == JTokenType.String) &&
                new HashSet<string>(modes.Select(x => (string?)x ?? ""), StringComparer.Ordinal).SetEquals(Modes), "capabilities_mismatch");
            Need(gates != null && gates.All(x => x.Type == JTokenType.String) && Gates.All(g => gates.Select(x => (string?)x ?? "").Contains(g)), "capabilities_mismatch");
        }
        private static bool ProfileId(string value)
        { return Guid.TryParseExact(value, "D", out var id) && id != Guid.Empty && id.ToString("D") == value; }
        public static void ValidateIdentity(SessionProjection session, string profileReplyKey, ProfileBinding? saved, DateTimeOffset now)
        {
            Need(session.FixtureOnly && session.Purpose == "profile_login" && session.AgePolicyState == "unknown" && session.ExpiresUtc > now, "session_denied");
            Need(ProfileId(session.ProfileKey) && session.ProfileKey == profileReplyKey, "profile_mismatch");
            if (saved != null) { ValidateOrigin(saved.Origin); Need(saved.ChannelId == ChannelId && saved.ProfileKey == session.ProfileKey, "profile_mismatch"); }
        }
        public static void ValidateMembership(string profileKey, string snapshotProfileKey, string requestedScope, string membershipScope, string requestedCommunityId, string membershipCommunityId, bool active)
        { Need(ProfileId(profileKey) && profileKey == snapshotProfileKey && Scopes.Contains(requestedScope) && requestedScope == membershipScope &&
            ProfileId(requestedCommunityId) && requestedCommunityId == membershipCommunityId && active, "membership_required"); }
        public static void ValidateInviteRole(string scope, bool ownOrganizer, bool organizerVerified)
        {
            Need((scope == "home" || scope == "yard" || scope == "school") && ownOrganizer, "role_denied");
            Need(scope != "school" || organizerVerified, "organizer_verification_required");
        }
        public static void ValidateReplay(ProfileBinding saved, ProfileBinding current, string savedCommandId, string retryCommandId, string savedEventId, string retryEventId, string oldPayloadSha256, string newPayloadSha256)
        {
            ValidateOrigin(saved.Origin); ValidateOrigin(current.Origin);
            Need(saved.ChannelId == ChannelId && current.ChannelId == saved.ChannelId && ProfileId(saved.ProfileKey) && saved.ProfileKey == current.ProfileKey, "replay_profile_mismatch");
            Need(ProfileId(savedCommandId) && savedCommandId == retryCommandId && ProfileId(savedEventId) && savedEventId == retryEventId &&
                oldPayloadSha256.Length == 64 && oldPayloadSha256.All(c => "0123456789abcdef".IndexOf(c) >= 0) && oldPayloadSha256 == newPayloadSha256, "replay_payload_mismatch");
        }
        public static string RecoveryAction(string code)
        {
            if (code == "network_timeout" || code == "network_unavailable") return "preserve_pending_reauthenticate_query_same_identity";
            if (code == "completion_unknown") return "manual_reconciliation_no_automatic_resubmit";
            if (code == "session_expired" || code == "session_revoked") return "signed_reauth_same_profile_no_queue_clear";
            if (code == "duplicate_payload") return "reject_changed_payload_keep_original";
            if (code == "stale_revision") return "refresh_authoritative_keep_frozen_intent";
            return "keep_local_state_surface_error_no_reward";
        }
    }
}
