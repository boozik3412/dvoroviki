// Derived from frozen generated C04 DTO, source1a541bc003a54a8f98dee40b6b40ff72e6aca236.
// TEAM-LOADOUT01: required own-profile equipped state plus exact paired revision/pins; native compile NOT_RUN.
#nullable enable
using System;
using Newtonsoft.Json;

namespace Dvoroviki.R1.Wire
{
    public interface IMatchPayload { }
    public interface ICompletionAnswer { }
    public interface IMembershipView { }
    public static class WireContractPin
    {
        public const string Version = "r1-wire-1.3.0";
        public const string Revision = "r1-wire-1.3.0-e02.2-team-loadout01";
        public const string ResourceName = "R1Wire/contract-v1.3-e02-loadout02";
        public const string SourceRelativePath = "server/R1/Contracts/contract-v1.3-e02-loadout02.json";
        public const string VarezhkaRules = "varezhka-r1-1";
        public const string AutomaticsRules = "automatics-r1-20261021.1";
        public const string ChalkRules = "chalk-duel-0.1.0";
        public const string CompatibleCompletionSha256 = "699c112340e790fbf3fa5eb6e971df53fead378b597a91b4f2ef28841eace4dc";
        public const string Sha256 = "a7fd5fe9faa613a98bf0e6d4b2e701a894b7bde4432fecea30e31510e11d74d3";
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class Error
    {
        [JsonProperty("code", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @code = "";
        [JsonProperty("message_key", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @message_key = "";
        [JsonProperty("retryable", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public bool @retryable;
        [JsonProperty("request_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @request_id = "";
        [JsonProperty("current_revision", Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
        public long? @current_revision;
        [JsonProperty("snapshot", Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
        public MatchSnapshot? @snapshot;
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class ChallengeRequest
    {
        [JsonProperty("public_key_spki_base64", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @public_key_spki_base64 = "";
        [JsonProperty("client_nonce", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @client_nonce = "";
        [JsonProperty("purpose", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @purpose = "";
        [JsonProperty("profile_key", Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
        public string? @profile_key;
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class Challenge
    {
        [JsonProperty("challenge_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @challenge_id = "";
        [JsonProperty("challenge", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @challenge = "";
        [JsonProperty("client_nonce", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @client_nonce = "";
        [JsonProperty("expires_utc", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @expires_utc = "";
        [JsonProperty("algorithm", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @algorithm = "ES256-SPKI-P1363";
        [JsonProperty("signing_text", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @signing_text = "";
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class SessionRequest
    {
        [JsonProperty("challenge_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @challenge_id = "";
        [JsonProperty("signature_base64", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @signature_base64 = "";
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class Session
    {
        [JsonProperty("access_token", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @access_token = "";
        [JsonProperty("token_type", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @token_type = "Bearer";
        [JsonProperty("expires_utc", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @expires_utc = "";
        [JsonProperty("purpose", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @purpose = "";
        [JsonProperty("profile_key", Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
        public string? @profile_key;
        [JsonProperty("revision", Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
        public long? @revision;
        [JsonProperty("fixture_only", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public bool @fixture_only;
        [JsonProperty("age_policy_state", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @age_policy_state = "";
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class RecoveryRequest
    {
        [JsonProperty("recovery_code", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @recovery_code = "";
        [JsonProperty("new_public_key_spki_base64", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @new_public_key_spki_base64 = "";
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class RecoveryKit
    {
        [JsonProperty("recovery_code", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @recovery_code = "";
        [JsonProperty("one_time", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public bool @one_time;
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class ProfileCreate
    {
        [JsonProperty("command_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @command_id = "";
        [JsonProperty("expected_revision", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @expected_revision;
        [JsonProperty("alias_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @alias_id = "";
        [JsonProperty("age_band", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @age_band = "";
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class ProfileSummary
    {
        [JsonProperty("profile_key", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @profile_key = "";
        [JsonProperty("alias_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @alias_id = "";
        [JsonProperty("revision", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @revision;
        [JsonProperty("deletion_state", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @deletion_state = "";
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class ProfileList
    {
        [JsonProperty("profiles", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public ProfileSummary[] @profiles = Array.Empty<ProfileSummary>();
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class Hero
    {
        [JsonProperty("hero_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @hero_id = "";
        [JsonProperty("archetype", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @archetype = "";
        [JsonProperty("xp", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @xp;
        [JsonProperty("level", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @level;
        [JsonProperty("stage", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @stage;
        [JsonProperty("trust", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @trust;
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class ProfileState
    {
        [JsonProperty("revision", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @revision;
        [JsonProperty("profile_key", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @profile_key = "";
        [JsonProperty("heroes", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public Hero[] @heroes = Array.Empty<Hero>();
        [JsonProperty("active_hero_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @active_hero_id = "";
        [JsonProperty("sparks", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @sparks;
        [JsonProperty("meaningful_days", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @meaningful_days;
        [JsonProperty("inventory", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string[] @inventory = Array.Empty<string>();
        [JsonProperty("equipped_item_ids", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string[] @equipped_item_ids = Array.Empty<string>();
        [JsonProperty("pending_receipts", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public Receipt[] @pending_receipts = Array.Empty<Receipt>();
        [JsonProperty("policy_gates", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string[] @policy_gates = Array.Empty<string>();
        [JsonProperty("migration", Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
        public MigrationBinding? @migration;
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class Loadout
    {
        [JsonProperty("command_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @command_id = "";
        [JsonProperty("expected_revision", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @expected_revision;
        [JsonProperty("hero_ids", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string[] @hero_ids = Array.Empty<string>();
        [JsonProperty("active_hero_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @active_hero_id = "";
        [JsonProperty("equipped_item_ids", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string[] @equipped_item_ids = Array.Empty<string>();
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class Care
    {
        [JsonProperty("command_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @command_id = "";
        [JsonProperty("expected_revision", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @expected_revision;
        [JsonProperty("event_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @event_id = "";
        [JsonProperty("action", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @action = "";
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class TicketRequest
    {
        [JsonProperty("command_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @command_id = "";
        [JsonProperty("expected_revision", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @expected_revision;
        [JsonProperty("kind", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @kind = "";
        [JsonProperty("content_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @content_id = "";
        [JsonProperty("content_version", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @content_version = "";
        [JsonProperty("presentation", Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
        public string? @presentation;
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class Ticket
    {
        [JsonProperty("ticket_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @ticket_id = "";
        [JsonProperty("kind", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @kind = "";
        [JsonProperty("content_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @content_id = "";
        [JsonProperty("content_version", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @content_version = "";
        [JsonProperty("rules_version", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @rules_version = "";
        [JsonProperty("issued_utc", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @issued_utc = "";
        [JsonProperty("expires_utc", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @expires_utc = "";
        [JsonProperty("day_key", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @day_key = "";
        [JsonProperty("revision", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @revision;
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class Cell
    {
        [JsonProperty("row", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @row;
        [JsonProperty("column", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @column;
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class Edge
    {
        [JsonProperty("from", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @from = "";
        [JsonProperty("to", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @to = "";
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class StoryAnswer : ICompletionAnswer
    {
        [JsonProperty("answer_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @answer_id = "";
        [JsonProperty("presented_page_ids", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string[] @presented_page_ids = Array.Empty<string>();
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class RouteAnswer : ICompletionAnswer
    {
        [JsonProperty("path", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public Cell[] @path = Array.Empty<Cell>();
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class EnergyAnswer : ICompletionAnswer
    {
        [JsonProperty("selected_edges", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public Edge[] @selected_edges = Array.Empty<Edge>();
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class SequenceAnswer : ICompletionAnswer
    {
        [JsonProperty("order", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string[] @order = Array.Empty<string>();
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class Completion
    {
        [JsonProperty("command_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @command_id = "";
        [JsonProperty("expected_revision", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @expected_revision;
        [JsonProperty("event_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @event_id = "";
        [JsonProperty("ticket_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @ticket_id = "";
        [JsonProperty("kind", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @kind = "";
        [JsonProperty("occurred_utc", Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
        public string? @occurred_utc;
        [JsonProperty("answer", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public ICompletionAnswer @answer = null!;
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class Receipt
    {
        [JsonProperty("receipt_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @receipt_id = "";
        [JsonProperty("event_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @event_id = "";
        [JsonProperty("status", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @status = "";
        [JsonProperty("xp_delta", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @xp_delta;
        [JsonProperty("sparks_delta", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @sparks_delta;
        [JsonProperty("expedition_delta", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @expedition_delta;
        [JsonProperty("trust_delta", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @trust_delta;
        [JsonProperty("reasons", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string[] @reasons = Array.Empty<string>();
        [JsonProperty("rules_version", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @rules_version = "";
        [JsonProperty("revision", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @revision;
        [JsonProperty("reward_state", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @reward_state = "";
        [JsonProperty("hero_xp", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public ReceiptHeroXpItem[] @hero_xp = Array.Empty<ReceiptHeroXpItem>();
        [JsonProperty("reward_policy_version", Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
        public string? @reward_policy_version;
        [JsonProperty("score_policy_version", Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
        public string? @score_policy_version;
        [JsonProperty("operation", Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
        public E02Operation? @operation;
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class ActivityStart
    {
        [JsonProperty("command_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @command_id = "";
        [JsonProperty("expected_revision", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @expected_revision;
        [JsonProperty("device_key", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @device_key = "";
        [JsonProperty("region_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @region_id = "";
        [JsonProperty("capability", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @capability = "";
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class ActivityLease
    {
        [JsonProperty("lease_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @lease_id = "";
        [JsonProperty("issued_utc", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @issued_utc = "";
        [JsonProperty("expires_utc", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @expires_utc = "";
        [JsonProperty("delivery_until_utc", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @delivery_until_utc = "";
        [JsonProperty("rules_version", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @rules_version = "";
        [JsonProperty("revision", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @revision;
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class Checkpoint
    {
        [JsonProperty("counter", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @counter;
        [JsonProperty("event_elapsed_nanos", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @event_elapsed_nanos;
        [JsonProperty("observed_elapsed_nanos", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @observed_elapsed_nanos;
        [JsonProperty("observed_utc_ms", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @observed_utc_ms;
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class Segment
    {
        [JsonProperty("segment_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @segment_id = "";
        [JsonProperty("source", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @source = "android.step_counter";
        [JsonProperty("boot_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @boot_id = "";
        [JsonProperty("phase", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @phase = "";
        [JsonProperty("gap_reason", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @gap_reason = "";
        [JsonProperty("start_utc_ms", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @start_utc_ms;
        [JsonProperty("end_utc_ms", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @end_utc_ms;
        [JsonProperty("measured_steps", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @measured_steps;
        [JsonProperty("unattributed_steps", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @unattributed_steps;
        [JsonProperty("checkpoints", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public Checkpoint[] @checkpoints = Array.Empty<Checkpoint>();
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class ActivityFinish
    {
        [JsonProperty("command_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @command_id = "";
        [JsonProperty("expected_revision", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @expected_revision;
        [JsonProperty("event_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @event_id = "";
        [JsonProperty("lease_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @lease_id = "";
        [JsonProperty("segments", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public Segment[] @segments = Array.Empty<Segment>();
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class MatchJoin
    {
        [JsonProperty("command_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @command_id = "";
        [JsonProperty("expected_revision", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @expected_revision;
        [JsonProperty("mode", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @mode = "";
        [JsonProperty("participants", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @participants;
        [JsonProperty("room_code", Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
        public string? @room_code;
        [JsonProperty("rules_version", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @rules_version = "";
        [JsonProperty("practice", Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
        public bool? @practice;
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class MatchReference
    {
        [JsonProperty("match_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @match_id = "";
        [JsonProperty("state", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @state = "";
        [JsonProperty("revision", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @revision;
        [JsonProperty("room_code", Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
        public string? @room_code;
        [JsonProperty("seat", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @seat;
        [JsonProperty("rules_version", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @rules_version = "";
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class ConnectTicket
    {
        [JsonProperty("connect_ticket", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @connect_ticket = "";
        [JsonProperty("expires_utc", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @expires_utc = "";
        [JsonProperty("match_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @match_id = "";
        [JsonProperty("protocol", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @protocol = "dvoroviki.r1.v1";
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class ConnectFrame
    {
        [JsonProperty("type", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @type = "connect";
        [JsonProperty("contract_version", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @contract_version = "r1-wire-1.3.0";
        [JsonProperty("connect_ticket", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @connect_ticket = "";
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class ChalkMove : IMatchPayload
    {
        [JsonProperty("row", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @row;
        [JsonProperty("column", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @column;
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class Direction : IMatchPayload
    {
        [JsonProperty("direction", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @direction = "";
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class Preset : IMatchPayload
    {
        [JsonProperty("preset", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @preset = "";
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class AutomaticSubmission : IMatchPayload
    {
        [JsonProperty("rules_version", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @rules_version = "automatics-r1-20261021.1";
        [JsonProperty("blueprint_sha256", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @blueprint_sha256 = "";
        [JsonProperty("blueprint", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public AutomaticsBlueprint @blueprint = null!;
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class MatchCommand
    {
        [JsonProperty("type", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @type = "command";
        [JsonProperty("contract_version", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @contract_version = "r1-wire-1.3.0";
        [JsonProperty("match_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @match_id = "";
        [JsonProperty("command_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @command_id = "";
        [JsonProperty("expected_revision", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @expected_revision;
        [JsonProperty("action", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @action = "";
        [JsonProperty("payload", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public IMatchPayload @payload = null!;
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class Seat
    {
        [JsonProperty("seat", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @seat;
        [JsonProperty("alias", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @alias = "";
        [JsonProperty("connected", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public bool @connected;
        [JsonProperty("ready", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public bool @ready;
        [JsonProperty("role", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @role = "";
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class MatchResult
    {
        [JsonProperty("outcome", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @outcome = "";
        [JsonProperty("reason", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @reason = "";
        [JsonProperty("winner_seat", Required = Required.AllowNull, NullValueHandling = NullValueHandling.Ignore)]
        public long? @winner_seat;
        [JsonProperty("receipt_id", Required = Required.AllowNull, NullValueHandling = NullValueHandling.Ignore)]
        public string? @receipt_id;
        [JsonProperty("reward_state", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @reward_state = "";
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class ChalkView
    {
        [JsonProperty("size", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @size = 5;
        [JsonProperty("line_length", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @line_length = 4;
        [JsonProperty("board", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string[] @board = Array.Empty<string>();
        [JsonProperty("current_seat", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @current_seat;
        [JsonProperty("clocks_ms", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long[] @clocks_ms = Array.Empty<long>();
        [JsonProperty("winning_line", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public Cell[] @winning_line = Array.Empty<Cell>();
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class VarezhkaView
    {
        [JsonProperty("round_index", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @round_index;
        [JsonProperty("step_index", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @step_index;
        [JsonProperty("round_remaining_ms", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @round_remaining_ms;
        [JsonProperty("completed_crossings", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @completed_crossings;
        [JsonProperty("executor_seat", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @executor_seat;
        [JsonProperty("observer_seat", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @observer_seat;
        [JsonProperty("last_message", Required = Required.AllowNull, NullValueHandling = NullValueHandling.Ignore)]
        public string? @last_message;
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class PrivateClue
    {
        [JsonProperty("direction", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @direction = "";
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class MatchSnapshot
    {
        [JsonProperty("type", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @type = "snapshot";
        [JsonProperty("contract_version", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @contract_version = "r1-wire-1.3.0";
        [JsonProperty("match_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @match_id = "";
        [JsonProperty("mode", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @mode = "";
        [JsonProperty("state", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @state = "";
        [JsonProperty("revision", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @revision;
        [JsonProperty("server_time", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @server_time = "";
        [JsonProperty("self_seat", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @self_seat;
        [JsonProperty("seats", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public Seat[] @seats = Array.Empty<Seat>();
        [JsonProperty("chalk", Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
        public ChalkView? @chalk;
        [JsonProperty("varezhka", Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
        public VarezhkaView? @varezhka;
        [JsonProperty("private_clue", Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
        public PrivateClue? @private_clue;
        [JsonProperty("result", Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
        public MatchResult? @result;
        [JsonProperty("automatics", Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
        public AutomaticsView? @automatics;
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class MatchReply
    {
        [JsonProperty("type", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @type = "";
        [JsonProperty("command_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @command_id = "";
        [JsonProperty("accepted", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public bool @accepted;
        [JsonProperty("error", Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
        public Error? @error;
        [JsonProperty("snapshot", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public MatchSnapshot @snapshot = null!;
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class MembershipRequest
    {
        [JsonProperty("command_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @command_id = "";
        [JsonProperty("expected_revision", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @expected_revision;
        [JsonProperty("scope", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @scope = "";
        [JsonProperty("invite_code", Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
        public string? @invite_code;
        [JsonProperty("locality_id", Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
        public string? @locality_id;
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class InviteRequest
    {
        [JsonProperty("command_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @command_id = "";
        [JsonProperty("expected_revision", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @expected_revision;
        [JsonProperty("community_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @community_id = "";
        [JsonProperty("role", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @role = "member";
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class Invite
    {
        [JsonProperty("invite_code", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @invite_code = "";
        [JsonProperty("expires_utc", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @expires_utc = "";
        [JsonProperty("scope", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @scope = "";
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class CommunityCreate
    {
        [JsonProperty("command_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @command_id = "";
        [JsonProperty("expected_revision", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @expected_revision;
        [JsonProperty("scope", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @scope = "";
        [JsonProperty("catalog_name_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @catalog_name_id = "";
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class Membership : IMembershipView
    {
        [JsonProperty("membership_key", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @membership_key = "";
        [JsonProperty("community_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @community_id = "";
        [JsonProperty("scope", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @scope = "";
        [JsonProperty("state", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @state = "";
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class LeaderboardRow
    {
        [JsonProperty("alias", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @alias = "";
        [JsonProperty("avatar_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @avatar_id = "";
        [JsonProperty("score_rounded", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @score_rounded;
        [JsonProperty("rank", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @rank;
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class Leaderboard
    {
        [JsonProperty("scope", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @scope = "";
        [JsonProperty("season_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @season_id = "";
        [JsonProperty("state", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @state = "";
        [JsonProperty("published_day", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @published_day = "";
        [JsonProperty("rows", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public LeaderboardRow[] @rows = Array.Empty<LeaderboardRow>();
        [JsonProperty("category", Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
        public string? @category;
        [JsonProperty("score_policy_version", Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
        public string? @score_policy_version;
        [JsonProperty("cutoff_utc", Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
        public string? @cutoff_utc;
        [JsonProperty("publication_revision", Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
        public long? @publication_revision;
        [JsonProperty("self_score_exact", Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
        public long? @self_score_exact;
        [JsonProperty("group_score_rounded", Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
        public long? @group_score_rounded;
        [JsonProperty("context_id", Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
        public string? @context_id;
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class Block
    {
        [JsonProperty("command_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @command_id = "";
        [JsonProperty("expected_revision", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @expected_revision;
        [JsonProperty("target_alias", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @target_alias = "";
        [JsonProperty("context_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @context_id = "";
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class Report
    {
        [JsonProperty("command_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @command_id = "";
        [JsonProperty("expected_revision", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @expected_revision;
        [JsonProperty("target_alias", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @target_alias = "";
        [JsonProperty("context_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @context_id = "";
        [JsonProperty("reason", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @reason = "";
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class Share
    {
        [JsonProperty("command_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @command_id = "";
        [JsonProperty("expected_revision", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @expected_revision;
        [JsonProperty("receipt_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @receipt_id = "";
        [JsonProperty("community_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @community_id = "";
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class OutboxAck
    {
        [JsonProperty("command_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @command_id = "";
        [JsonProperty("expected_revision", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @expected_revision;
        [JsonProperty("receipt_ids", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string[] @receipt_ids = Array.Empty<string>();
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class Migration
    {
        [JsonProperty("command_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @command_id = "";
        [JsonProperty("expected_revision", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @expected_revision;
        [JsonProperty("migration_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @migration_id = "";
        [JsonProperty("format", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @format = "mvp002-v2";
        [JsonProperty("profile_slot", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @profile_slot = "";
        [JsonProperty("local_payload_base64", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @local_payload_base64 = "";
        [JsonProperty("sha256", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @sha256 = "";
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class PurchaseVerify
    {
        [JsonProperty("command_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @command_id = "";
        [JsonProperty("expected_revision", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @expected_revision;
        [JsonProperty("provider", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @provider = "";
        [JsonProperty("receipt_ref", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @receipt_ref = "";
        [JsonProperty("product_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @product_id = "";
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class Entitlement
    {
        [JsonProperty("entitlement_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @entitlement_id = "";
        [JsonProperty("product_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @product_id = "";
        [JsonProperty("state", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @state = "";
        [JsonProperty("effect", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @effect = "";
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class ContentManifest
    {
        [JsonProperty("schema_version", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @schema_version;
        [JsonProperty("content_version", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @content_version = "";
        [JsonProperty("files", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public ContentManifestFilesItem[] @files = Array.Empty<ContentManifestFilesItem>();
        [JsonProperty("production_usable", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public bool @production_usable;
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class Capabilities
    {
        [JsonProperty("contract_version", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @contract_version = "r1-wire-1.3.0";
        [JsonProperty("fixture_only", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public bool @fixture_only;
        [JsonProperty("real_users_enabled", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public bool @real_users_enabled;
        [JsonProperty("policy_gates", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string[] @policy_gates = Array.Empty<string>();
        [JsonProperty("modes", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string[] @modes = Array.Empty<string>();
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class Empty : IMatchPayload
    {
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class MutationResult
    {
        [JsonProperty("revision", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @revision;
        [JsonProperty("status", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @status = "";
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class RouteCommandsAnswer : ICompletionAnswer
    {
        [JsonProperty("commands", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string[] @commands = Array.Empty<string>();
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class EnergyPairsAnswer : ICompletionAnswer
    {
        [JsonProperty("edges", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string[][] @edges = Array.Empty<string[]>();
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class MvpNeeds
    {
        [JsonProperty("satiety", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @satiety;
        [JsonProperty("energy", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @energy;
        [JsonProperty("mood", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @mood;
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class MvpCareReceipt
    {
        [JsonProperty("kind", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @kind = "";
        [JsonProperty("reaction", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @reaction = "";
        [JsonProperty("needs", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public MvpNeeds @needs = null!;
        [JsonProperty("trustDelta", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @trustDelta;
        [JsonProperty("xpDelta", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @xpDelta = 0;
        [JsonProperty("sparksDelta", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @sparksDelta = 0;
        [JsonProperty("expeditionProgressDelta", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @expeditionProgressDelta = 0;
        [JsonProperty("appliedRevision", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @appliedRevision;
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class MvpCareEvent
    {
        [JsonProperty("profileId", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @profileId = "";
        [JsonProperty("heroId", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @heroId = "";
        [JsonProperty("eventId", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @eventId = "";
        [JsonProperty("kind", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @kind = "";
        [JsonProperty("occurredAtUtc", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @occurredAtUtc = "";
        [JsonProperty("receipt", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public MvpCareReceipt @receipt = null!;
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class MvpDailyCounter
    {
        [JsonProperty("profileId", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @profileId = "";
        [JsonProperty("day", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @day = "";
        [JsonProperty("careTrustAwarded", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @careTrustAwarded;
        [JsonProperty("totalSyntheticTrustAwarded", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @totalSyntheticTrustAwarded;
        [JsonProperty("paidCareKinds", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string[] @paidCareKinds = Array.Empty<string>();
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class MvpSnapshot
    {
        [JsonProperty("schemaVersion", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @schemaVersion = 2;
        [JsonProperty("profileId", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @profileId = "";
        [JsonProperty("assignmentId", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @assignmentId = "";
        [JsonProperty("heroId", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @heroId = "";
        [JsonProperty("archetype", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @archetype = "Impulse";
        [JsonProperty("bondState", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @bondState = "";
        [JsonProperty("totalXp", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @totalXp = 0;
        [JsonProperty("level", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @level = 1;
        [JsonProperty("heroTrust", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @heroTrust;
        [JsonProperty("walletSparks", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @walletSparks = 0;
        [JsonProperty("cosmeticIds", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string[] @cosmeticIds = Array.Empty<string>();
        [JsonProperty("needs", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public MvpNeeds @needs = null!;
        [JsonProperty("revision", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @revision;
        [JsonProperty("lastObservedAtUtc", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @lastObservedAtUtc = "";
        [JsonProperty("eventLedger", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public MvpCareEvent[] @eventLedger = Array.Empty<MvpCareEvent>();
        [JsonProperty("dailyCounters", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public MvpDailyCounter[] @dailyCounters = Array.Empty<MvpDailyCounter>();
        [JsonProperty("careEventCount", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @careEventCount;
        [JsonProperty("observationCount", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @observationCount;
        [JsonProperty("decayAnchorUtc", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @decayAnchorUtc = "";
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class MigrationBinding
    {
        [JsonProperty("migration_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @migration_id = "";
        [JsonProperty("profile_slot", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @profile_slot = "";
        [JsonProperty("source_profile_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @source_profile_id = "";
        [JsonProperty("source_assignment_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @source_assignment_id = "";
        [JsonProperty("source_hero_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @source_hero_id = "";
        [JsonProperty("server_hero_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @server_hero_id = "";
        [JsonProperty("source_sha256", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @source_sha256 = "";
        [JsonProperty("synthetic_only", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public bool @synthetic_only = true;
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class HeroChoice
    {
        [JsonProperty("command_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @command_id = "";
        [JsonProperty("expected_revision", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @expected_revision;
        [JsonProperty("archetype", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @archetype = "";
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class NearbyCompletion
    {
        [JsonProperty("command_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @command_id = "";
        [JsonProperty("expected_revision", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @expected_revision;
        [JsonProperty("participants", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @participants;
        [JsonProperty("outcome", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @outcome = "";
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class FamilyCreate
    {
        [JsonProperty("command_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @command_id = "";
        [JsonProperty("expected_revision", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @expected_revision;
        [JsonProperty("catalog_name_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @catalog_name_id = "";
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class FamilyJoin
    {
        [JsonProperty("command_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @command_id = "";
        [JsonProperty("expected_revision", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @expected_revision;
        [JsonProperty("invite_code", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @invite_code = "";
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class InvitationPreference
    {
        [JsonProperty("command_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @command_id = "";
        [JsonProperty("expected_revision", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @expected_revision;
        [JsonProperty("enabled", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public bool @enabled;
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class InvitePreviewRequest
    {
        [JsonProperty("invite_code", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @invite_code = "";
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class FamilyMembership : IMembershipView
    {
        [JsonProperty("membership_key", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @membership_key = "";
        [JsonProperty("group_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @group_id = "";
        [JsonProperty("state", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @state = "";
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class FamilyInvite
    {
        [JsonProperty("invite_code", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @invite_code = "";
        [JsonProperty("expires_utc", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @expires_utc = "";
        [JsonProperty("group_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @group_id = "";
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class GroupMember
    {
        [JsonProperty("alias", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @alias = "";
        [JsonProperty("avatar_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @avatar_id = "";
        [JsonProperty("role", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @role = "";
        [JsonProperty("membership_key", Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
        public string? @membership_key;
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class GroupView
    {
        [JsonProperty("community_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @community_id = "";
        [JsonProperty("scope", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @scope = "";
        [JsonProperty("catalog_name_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @catalog_name_id = "";
        [JsonProperty("organizer_verified", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public bool @organizer_verified;
        [JsonProperty("members", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public GroupMember[] @members = Array.Empty<GroupMember>();
        [JsonProperty("private_group", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public bool @private_group;
        [JsonProperty("visibility_notice", Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
        public string? @visibility_notice;
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class MembershipList
    {
        [JsonProperty("memberships", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public IMembershipView[] @memberships = Array.Empty<IMembershipView>();
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class Localities
    {
        [JsonProperty("fixture_only", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public bool @fixture_only = true;
        [JsonProperty("country_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @country_id = "ru";
        [JsonProperty("districts", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public LocalitiesDistrictsItem[] @districts = Array.Empty<LocalitiesDistrictsItem>();
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class SharedCard
    {
        [JsonProperty("shared_event_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @shared_event_id = "";
        [JsonProperty("author_alias", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @author_alias = "";
        [JsonProperty("kind", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @kind = "";
        [JsonProperty("avatar_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @avatar_id = "";
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class SharedFeed
    {
        [JsonProperty("cards", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public SharedCard[] @cards = Array.Empty<SharedCard>();
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class ShareResult
    {
        [JsonProperty("revision", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @revision;
        [JsonProperty("status", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @status = "";
        [JsonProperty("shared_event_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @shared_event_id = "";
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class EntitlementList
    {
        [JsonProperty("entitlements", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public Entitlement[] @entitlements = Array.Empty<Entitlement>();
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class CareState
    {
        [JsonProperty("revision", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @revision;
        [JsonProperty("hunger", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @hunger;
        [JsonProperty("energy", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @energy;
        [JsonProperty("mood", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @mood;
        [JsonProperty("bond_state", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @bond_state = "";
        [JsonProperty("redraw_available", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public bool @redraw_available;
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class NearbyResult
    {
        [JsonProperty("revision", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @revision;
        [JsonProperty("status", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @status = "manual_guest_no_progress";
        [JsonProperty("xp_delta", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @xp_delta = 0;
        [JsonProperty("sparks_delta", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @sparks_delta = 0;
        [JsonProperty("steps_delta", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @steps_delta = 0;
        [JsonProperty("season_delta", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @season_delta = 0;
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class EmptyQuery
    {
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class ProfileListQuery
    {
        [JsonProperty("after", Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
        public string? @after;
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class LeaderboardQuery
    {
        [JsonProperty("scope", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @scope = "";
        [JsonProperty("community_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @community_id = "";
        [JsonProperty("category", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @category = "";
        [JsonProperty("season_id", Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
        public string? @season_id;
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class SharedFeedQuery
    {
        [JsonProperty("community_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @community_id = "";
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class AutomaticsCard
    {
        [JsonProperty("condition", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @condition = "";
        [JsonProperty("threshold", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @threshold;
        [JsonProperty("action", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @action = "";
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class AutomaticsBlueprint
    {
        [JsonProperty("modules", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string[] @modules = Array.Empty<string>();
        [JsonProperty("cards", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public AutomaticsCard[] @cards = Array.Empty<AutomaticsCard>();
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class RobotState
    {
        [JsonProperty("hp", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @hp;
        [JsonProperty("energy", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @energy;
        [JsonProperty("x", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @x;
        [JsonProperty("y", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @y;
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class AutomaticsView
    {
        [JsonProperty("rules_version", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @rules_version = "";
        [JsonProperty("tick", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @tick;
        [JsonProperty("robots", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public RobotState[] @robots = Array.Empty<RobotState>();
        [JsonProperty("self_blueprint", Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
        public AutomaticsBlueprint? @self_blueprint;
        [JsonProperty("blueprint_hashes", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string[] @blueprint_hashes = Array.Empty<string>();
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class RobotTick
    {
        [JsonProperty("hp_before", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @hp_before;
        [JsonProperty("refilled_energy", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @refilled_energy;
        [JsonProperty("selected_card", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @selected_card;
        [JsonProperty("action", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @action = "";
        [JsonProperty("reason", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @reason = "";
        [JsonProperty("hp_after", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @hp_after;
        [JsonProperty("energy_after", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @energy_after;
        [JsonProperty("x", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @x;
        [JsonProperty("y", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @y;
        [JsonProperty("shield", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @shield;
        [JsonProperty("repair", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @repair;
        [JsonProperty("incoming_damage", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @incoming_damage;
        [JsonProperty("blocked_damage", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @blocked_damage;
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class AutomaticsTick
    {
        [JsonProperty("tick", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @tick;
        [JsonProperty("robots", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public RobotTick[] @robots = Array.Empty<RobotTick>();
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class MatchReplay
    {
        [JsonProperty("match_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @match_id = "";
        [JsonProperty("rules_version", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @rules_version = "";
        [JsonProperty("state", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @state = "";
        [JsonProperty("ticks", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public AutomaticsTick[] @ticks = Array.Empty<AutomaticsTick>();
        [JsonProperty("programs", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public MatchReplayProgramsItem[] @programs = Array.Empty<MatchReplayProgramsItem>();
        [JsonProperty("moves", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public MatchReplayMovesItem[] @moves = Array.Empty<MatchReplayMovesItem>();
        [JsonProperty("initial_state", Required = Required.AllowNull, NullValueHandling = NullValueHandling.Ignore)]
        public AutomaticsState? @initial_state;
        [JsonProperty("winner_seat", Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
        public long? @winner_seat;
        [JsonProperty("result_reason", Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
        public string? @result_reason;
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class LeaseStatus
    {
        [JsonProperty("lease_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @lease_id = "";
        [JsonProperty("revision", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @revision;
        [JsonProperty("start_revision", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @start_revision;
        [JsonProperty("state", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @state = "";
        [JsonProperty("issued_utc", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @issued_utc = "";
        [JsonProperty("expires_utc", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @expires_utc = "";
        [JsonProperty("receipt_id", Required = Required.AllowNull, NullValueHandling = NullValueHandling.Ignore)]
        public string? @receipt_id;
        [JsonProperty("rules_version", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @rules_version = "";
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class Legacy12MatchReply
    {
        [JsonProperty("type", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @type = "";
        [JsonProperty("command_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @command_id = "";
        [JsonProperty("accepted", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public bool @accepted;
        [JsonProperty("error", Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
        public Legacy12Error? @error;
        [JsonProperty("snapshot", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public Legacy12MatchSnapshot @snapshot = null!;
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class Legacy12Error
    {
        [JsonProperty("code", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @code = "";
        [JsonProperty("message_key", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @message_key = "";
        [JsonProperty("retryable", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public bool @retryable;
        [JsonProperty("request_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @request_id = "";
        [JsonProperty("current_revision", Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
        public long? @current_revision;
        [JsonProperty("snapshot", Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
        public Legacy12MatchSnapshot? @snapshot;
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class Legacy12MatchSnapshot
    {
        [JsonProperty("type", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @type = "snapshot";
        [JsonProperty("contract_version", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @contract_version = "r1-wire-1.2.0";
        [JsonProperty("match_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @match_id = "";
        [JsonProperty("mode", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @mode = "";
        [JsonProperty("state", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @state = "";
        [JsonProperty("revision", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @revision;
        [JsonProperty("server_time", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @server_time = "";
        [JsonProperty("self_seat", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @self_seat;
        [JsonProperty("seats", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public Legacy12Seat[] @seats = Array.Empty<Legacy12Seat>();
        [JsonProperty("chalk", Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
        public Legacy12ChalkView? @chalk;
        [JsonProperty("varezhka", Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
        public Legacy12VarezhkaView? @varezhka;
        [JsonProperty("private_clue", Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
        public Legacy12PrivateClue? @private_clue;
        [JsonProperty("result", Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
        public Legacy12MatchResult? @result;
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class Legacy12Seat
    {
        [JsonProperty("seat", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @seat;
        [JsonProperty("alias", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @alias = "";
        [JsonProperty("connected", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public bool @connected;
        [JsonProperty("ready", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public bool @ready;
        [JsonProperty("role", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @role = "";
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class Legacy12ChalkView
    {
        [JsonProperty("size", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @size = 5;
        [JsonProperty("line_length", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @line_length = 4;
        [JsonProperty("board", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string[] @board = Array.Empty<string>();
        [JsonProperty("current_seat", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @current_seat;
        [JsonProperty("clocks_ms", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long[] @clocks_ms = Array.Empty<long>();
        [JsonProperty("winning_line", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public Legacy12Cell[] @winning_line = Array.Empty<Legacy12Cell>();
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class Legacy12Cell
    {
        [JsonProperty("row", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @row;
        [JsonProperty("column", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @column;
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class Legacy12VarezhkaView
    {
        [JsonProperty("round_index", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @round_index;
        [JsonProperty("step_index", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @step_index;
        [JsonProperty("round_remaining_ms", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @round_remaining_ms;
        [JsonProperty("completed_crossings", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @completed_crossings;
        [JsonProperty("executor_seat", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @executor_seat;
        [JsonProperty("observer_seat", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @observer_seat;
        [JsonProperty("last_message", Required = Required.AllowNull, NullValueHandling = NullValueHandling.Ignore)]
        public string? @last_message;
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class Legacy12PrivateClue
    {
        [JsonProperty("direction", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @direction = "";
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class Legacy12MatchResult
    {
        [JsonProperty("outcome", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @outcome = "";
        [JsonProperty("reason", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @reason = "";
        [JsonProperty("winner_seat", Required = Required.AllowNull, NullValueHandling = NullValueHandling.Ignore)]
        public long? @winner_seat;
        [JsonProperty("receipt_id", Required = Required.AllowNull, NullValueHandling = NullValueHandling.Ignore)]
        public string? @receipt_id;
        [JsonProperty("reward_state", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @reward_state = "";
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class Legacy12MatchCommand
    {
        [JsonProperty("type", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @type = "command";
        [JsonProperty("contract_version", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @contract_version = "r1-wire-1.2.0";
        [JsonProperty("match_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @match_id = "";
        [JsonProperty("command_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @command_id = "";
        [JsonProperty("expected_revision", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @expected_revision;
        [JsonProperty("action", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @action = "";
        [JsonProperty("payload", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public IMatchPayload @payload = null!;
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class Legacy12ChalkMove : IMatchPayload
    {
        [JsonProperty("row", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @row;
        [JsonProperty("column", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @column;
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class Legacy12Direction : IMatchPayload
    {
        [JsonProperty("direction", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @direction = "";
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class Legacy12Preset : IMatchPayload
    {
        [JsonProperty("preset", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @preset = "";
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class Legacy12AutomaticSubmission : IMatchPayload
    {
        [JsonProperty("rules_version", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @rules_version = "";
        [JsonProperty("blueprint_sha256", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @blueprint_sha256 = "";
        [JsonProperty("program_base64", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @program_base64 = "";
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class Legacy11MatchReply
    {
        [JsonProperty("type", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @type = "";
        [JsonProperty("command_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @command_id = "";
        [JsonProperty("accepted", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public bool @accepted;
        [JsonProperty("error", Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
        public Legacy11Error? @error;
        [JsonProperty("snapshot", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public Legacy11MatchSnapshot @snapshot = null!;
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class Legacy11Error
    {
        [JsonProperty("code", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @code = "";
        [JsonProperty("message_key", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @message_key = "";
        [JsonProperty("retryable", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public bool @retryable;
        [JsonProperty("request_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @request_id = "";
        [JsonProperty("current_revision", Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
        public long? @current_revision;
        [JsonProperty("snapshot", Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
        public Legacy11MatchSnapshot? @snapshot;
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class Legacy11MatchSnapshot
    {
        [JsonProperty("type", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @type = "snapshot";
        [JsonProperty("contract_version", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @contract_version = "r1-wire-1.1.0";
        [JsonProperty("match_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @match_id = "";
        [JsonProperty("mode", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @mode = "";
        [JsonProperty("state", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @state = "";
        [JsonProperty("revision", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @revision;
        [JsonProperty("server_time", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @server_time = "";
        [JsonProperty("self_seat", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @self_seat;
        [JsonProperty("seats", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public Legacy11Seat[] @seats = Array.Empty<Legacy11Seat>();
        [JsonProperty("chalk", Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
        public Legacy11ChalkView? @chalk;
        [JsonProperty("varezhka", Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
        public Legacy11VarezhkaView? @varezhka;
        [JsonProperty("private_clue", Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
        public Legacy11PrivateClue? @private_clue;
        [JsonProperty("result", Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
        public Legacy11MatchResult? @result;
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class Legacy11Seat
    {
        [JsonProperty("seat", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @seat;
        [JsonProperty("alias", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @alias = "";
        [JsonProperty("connected", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public bool @connected;
        [JsonProperty("ready", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public bool @ready;
        [JsonProperty("role", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @role = "";
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class Legacy11ChalkView
    {
        [JsonProperty("size", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @size = 5;
        [JsonProperty("line_length", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @line_length = 4;
        [JsonProperty("board", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string[] @board = Array.Empty<string>();
        [JsonProperty("current_seat", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @current_seat;
        [JsonProperty("clocks_ms", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long[] @clocks_ms = Array.Empty<long>();
        [JsonProperty("winning_line", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public Legacy11Cell[] @winning_line = Array.Empty<Legacy11Cell>();
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class Legacy11Cell
    {
        [JsonProperty("row", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @row;
        [JsonProperty("column", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @column;
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class Legacy11VarezhkaView
    {
        [JsonProperty("round_index", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @round_index;
        [JsonProperty("step_index", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @step_index;
        [JsonProperty("round_remaining_ms", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @round_remaining_ms;
        [JsonProperty("completed_crossings", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @completed_crossings;
        [JsonProperty("executor_seat", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @executor_seat;
        [JsonProperty("observer_seat", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @observer_seat;
        [JsonProperty("last_message", Required = Required.AllowNull, NullValueHandling = NullValueHandling.Ignore)]
        public string? @last_message;
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class Legacy11PrivateClue
    {
        [JsonProperty("direction", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @direction = "";
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class Legacy11MatchResult
    {
        [JsonProperty("outcome", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @outcome = "";
        [JsonProperty("reason", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @reason = "";
        [JsonProperty("winner_seat", Required = Required.AllowNull, NullValueHandling = NullValueHandling.Ignore)]
        public long? @winner_seat;
        [JsonProperty("receipt_id", Required = Required.AllowNull, NullValueHandling = NullValueHandling.Ignore)]
        public string? @receipt_id;
        [JsonProperty("reward_state", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @reward_state = "";
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class Legacy11MatchCommand
    {
        [JsonProperty("type", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @type = "command";
        [JsonProperty("contract_version", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @contract_version = "r1-wire-1.1.0";
        [JsonProperty("match_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @match_id = "";
        [JsonProperty("command_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @command_id = "";
        [JsonProperty("expected_revision", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @expected_revision;
        [JsonProperty("action", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @action = "";
        [JsonProperty("payload", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public IMatchPayload @payload = null!;
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class Legacy11ChalkMove : IMatchPayload
    {
        [JsonProperty("row", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @row;
        [JsonProperty("column", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @column;
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class Legacy11Direction : IMatchPayload
    {
        [JsonProperty("direction", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @direction = "";
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class Legacy11Preset : IMatchPayload
    {
        [JsonProperty("preset", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @preset = "";
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class Legacy11AutomaticSubmission : IMatchPayload
    {
        [JsonProperty("rules_version", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @rules_version = "";
        [JsonProperty("blueprint_sha256", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @blueprint_sha256 = "";
        [JsonProperty("program_base64", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @program_base64 = "";
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class AutomaticsState
    {
        [JsonProperty("tick", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @tick;
        [JsonProperty("robots", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public RobotState[] @robots = Array.Empty<RobotState>();
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class E02NodeOpen
    {
        [JsonProperty("command_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @command_id = "";
        [JsonProperty("expected_revision", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @expected_revision;
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class E02EventResolve
    {
        [JsonProperty("command_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @command_id = "";
        [JsonProperty("event_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @event_id = "";
        [JsonProperty("expected_revision", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @expected_revision;
        [JsonProperty("reply_order", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @reply_order;
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class E02ItemMutation
    {
        [JsonProperty("command_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @command_id = "";
        [JsonProperty("event_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @event_id = "";
        [JsonProperty("expected_revision", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @expected_revision;
        [JsonProperty("item_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @item_id = "";
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class E02Place
    {
        [JsonProperty("command_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @command_id = "";
        [JsonProperty("event_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @event_id = "";
        [JsonProperty("expected_revision", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @expected_revision;
        [JsonProperty("item_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @item_id = "";
        [JsonProperty("placement", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @placement = "";
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class E02Equip
    {
        [JsonProperty("command_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @command_id = "";
        [JsonProperty("event_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @event_id = "";
        [JsonProperty("expected_revision", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @expected_revision;
        [JsonProperty("hero_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @hero_id = "";
        [JsonProperty("module_item_id", Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
        public string? @module_item_id;
        [JsonProperty("talisman_item_id", Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
        public string? @talisman_item_id;
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class E02EventQuery
    {
        [JsonProperty("reply_order", Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
        public string? @reply_order;
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class E02Gear
    {
        [JsonProperty("hero_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @hero_id = "";
        [JsonProperty("module_item_id", Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
        public string? @module_item_id;
        [JsonProperty("talisman_item_id", Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
        public string? @talisman_item_id;
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class E02NodeState
    {
        [JsonProperty("node_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @node_id = "";
        [JsonProperty("runtime_event_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @runtime_event_id = "";
        [JsonProperty("order", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @order;
        [JsonProperty("threshold", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @threshold;
        [JsonProperty("state", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @state = "";
        [JsonProperty("receipt_id", Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
        public string? @receipt_id;
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class E02RegionState
    {
        [JsonProperty("region_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @region_id = "";
        [JsonProperty("region_key", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @region_key = "";
        [JsonProperty("title", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @title = "";
        [JsonProperty("order", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @order;
        [JsonProperty("state", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @state = "";
        [JsonProperty("progress", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @progress;
        [JsonProperty("nodes", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public E02NodeState[] @nodes = Array.Empty<E02NodeState>();
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class E02State
    {
        [JsonProperty("revision", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @revision;
        [JsonProperty("rules_version", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @rules_version = "";
        [JsonProperty("mapping_version", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @mapping_version = "";
        [JsonProperty("total_weighted_progress", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @total_weighted_progress;
        [JsonProperty("unmapped_activity_receipts", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @unmapped_activity_receipts;
        [JsonProperty("regions", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public E02RegionState[] @regions = Array.Empty<E02RegionState>();
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class E02Capabilities
    {
        [JsonProperty("rules_version", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @rules_version = "";
        [JsonProperty("mapping_version", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @mapping_version = "";
        [JsonProperty("features", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string[] @features = Array.Empty<string>();
        [JsonProperty("region_count", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @region_count = 3;
        [JsonProperty("node_count", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @node_count = 12;
        [JsonProperty("decor_count", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @decor_count = 12;
        [JsonProperty("equipment_slots", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string[] @equipment_slots = Array.Empty<string>();
        [JsonProperty("numeric_bonus", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @numeric_bonus = 0;
        [JsonProperty("production_usable", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public bool @production_usable = false;
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class E02Item
    {
        [JsonProperty("item_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @item_id = "";
        [JsonProperty("kind", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @kind = "";
        [JsonProperty("title", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @title = "";
        [JsonProperty("placement", Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
        public string? @placement;
        [JsonProperty("price_sparks", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @price_sparks;
        [JsonProperty("source_catalog_id", Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
        public string? @source_catalog_id;
        [JsonProperty("numeric_bonus", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @numeric_bonus = 0;
        [JsonProperty("cash_price", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @cash_price = 0;
        [JsonProperty("art_state", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @art_state = "not_delivered";
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class E02DecorItem
    {
        [JsonProperty("item_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @item_id = "";
        [JsonProperty("kind", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @kind = "";
        [JsonProperty("title", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @title = "";
        [JsonProperty("placement", Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
        public string? @placement;
        [JsonProperty("price_sparks", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @price_sparks;
        [JsonProperty("source_catalog_id", Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
        public string? @source_catalog_id;
        [JsonProperty("numeric_bonus", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @numeric_bonus = 0;
        [JsonProperty("cash_price", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @cash_price = 0;
        [JsonProperty("art_state", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @art_state = "not_delivered";
        [JsonProperty("owned", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public bool @owned;
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class E02Inventory
    {
        [JsonProperty("revision", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @revision;
        [JsonProperty("mapping_version", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @mapping_version = "";
        [JsonProperty("item_ids", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string[] @item_ids = Array.Empty<string>();
        [JsonProperty("items", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public E02Item[] @items = Array.Empty<E02Item>();
        [JsonProperty("equipment", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public E02Gear[] @equipment = Array.Empty<E02Gear>();
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class E02DecorCatalogue
    {
        [JsonProperty("revision", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @revision;
        [JsonProperty("mapping_version", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @mapping_version = "";
        [JsonProperty("production_usable", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public bool @production_usable = false;
        [JsonProperty("items", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public E02DecorItem[] @items = Array.Empty<E02DecorItem>();
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class E02Placement
    {
        [JsonProperty("item_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @item_id = "";
        [JsonProperty("placement", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @placement = "";
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class E02Headquarters
    {
        [JsonProperty("revision", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @revision;
        [JsonProperty("mapping_version", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @mapping_version = "";
        [JsonProperty("placements", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public E02Placement[] @placements = Array.Empty<E02Placement>();
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class E02Panel
    {
        [JsonProperty("order", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @order;
        [JsonProperty("text", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @text = "";
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class E02Reply
    {
        [JsonProperty("order", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @order;
        [JsonProperty("text", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @text = "";
        [JsonProperty("fragment_available", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public bool @fragment_available;
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class E02EventFind
    {
        [JsonProperty("item_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @item_id = "";
        [JsonProperty("category", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @category = "";
        [JsonProperty("title", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @title = "";
        [JsonProperty("already_owned", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public bool @already_owned;
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class E02Event
    {
        [JsonProperty("revision", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @revision;
        [JsonProperty("node_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @node_id = "";
        [JsonProperty("runtime_event_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @runtime_event_id = "";
        [JsonProperty("region_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @region_id = "";
        [JsonProperty("rules_version", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @rules_version = "";
        [JsonProperty("mapping_version", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @mapping_version = "";
        [JsonProperty("source_event_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @source_event_id = "";
        [JsonProperty("source_sha256", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @source_sha256 = "";
        [JsonProperty("content_version", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @content_version = "";
        [JsonProperty("production_usable", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public bool @production_usable = false;
        [JsonProperty("state", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @state = "";
        [JsonProperty("title", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @title = "";
        [JsonProperty("panels", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public E02Panel[] @panels = Array.Empty<E02Panel>();
        [JsonProperty("reply_variants", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public E02Reply[] @reply_variants = Array.Empty<E02Reply>();
        [JsonProperty("outcome_text", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @outcome_text = "";
        [JsonProperty("story_fragment", Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
        public string? @story_fragment;
        [JsonProperty("finds", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public E02EventFind[] @finds = Array.Empty<E02EventFind>();
        [JsonProperty("selected_reply_order", Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
        public long? @selected_reply_order;
        [JsonProperty("repeat_available", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public bool @repeat_available;
        [JsonProperty("receipt_id", Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
        public string? @receipt_id;
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class E02FindAward
    {
        [JsonProperty("item_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @item_id = "";
        [JsonProperty("category", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @category = "";
        [JsonProperty("added", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public bool @added;
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class E02Operation
    {
        [JsonProperty("kind", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @kind = "";
        [JsonProperty("mapping_version", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @mapping_version = "";
        [JsonProperty("region_id", Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
        public string? @region_id;
        [JsonProperty("node_id", Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
        public string? @node_id;
        [JsonProperty("runtime_event_id", Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
        public string? @runtime_event_id;
        [JsonProperty("choice_order", Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
        public long? @choice_order;
        [JsonProperty("item_id", Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
        public string? @item_id;
        [JsonProperty("spent_sparks", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @spent_sparks;
        [JsonProperty("wallet_after", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @wallet_after;
        [JsonProperty("finds", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public E02FindAward[] @finds = Array.Empty<E02FindAward>();
        [JsonProperty("placement", Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
        public string? @placement;
        [JsonProperty("hero_gear", Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
        public E02Gear? @hero_gear;
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class E02MapRegion
    {
        [JsonProperty("id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @id = "";
        [JsonProperty("key", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @key = "";
        [JsonProperty("label", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @label = "";
        [JsonProperty("order", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @order;
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class E02MapNode
    {
        [JsonProperty("node_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @node_id = "";
        [JsonProperty("runtime_event_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @runtime_event_id = "";
        [JsonProperty("region_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @region_id = "";
        [JsonProperty("source_event_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @source_event_id = "";
        [JsonProperty("source_path", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @source_path = "";
        [JsonProperty("source_sha256", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @source_sha256 = "";
        [JsonProperty("node_order", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @node_order;
        [JsonProperty("threshold", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @threshold;
        [JsonProperty("item_ids", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string[] @item_ids = Array.Empty<string>();
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class E02MapItem
    {
        [JsonProperty("id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @id = "";
        [JsonProperty("kind", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @kind = "";
        [JsonProperty("title", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @title = "";
        [JsonProperty("placement", Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
        public string? @placement;
        [JsonProperty("price_sparks", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @price_sparks;
        [JsonProperty("source_catalog_id", Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
        public string? @source_catalog_id;
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class E02Mapping
    {
        [JsonProperty("mapping_version", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @mapping_version = "";
        [JsonProperty("rules_version", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @rules_version = "";
        [JsonProperty("source_commit", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @source_commit = "";
        [JsonProperty("production_usable", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public bool @production_usable = false;
        [JsonProperty("id_algorithm", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @id_algorithm = "";
        [JsonProperty("regions", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public E02MapRegion[] @regions = Array.Empty<E02MapRegion>();
        [JsonProperty("nodes", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public E02MapNode[] @nodes = Array.Empty<E02MapNode>();
        [JsonProperty("items", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public E02MapItem[] @items = Array.Empty<E02MapItem>();
        [JsonProperty("equipment_examples", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public E02MappingEquipmentExamples @equipment_examples = null!;
        [JsonProperty("semantics", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @semantics = "";
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class E02ActivitySnapshot
    {
        [JsonProperty("lease_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @lease_id = "";
        [JsonProperty("region_key", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @region_key = "";
        [JsonProperty("region_id", Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
        public string? @region_id;
        [JsonProperty("loadout_binding_state", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @loadout_binding_state = "";
        [JsonProperty("mapping_version", Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
        public string? @mapping_version;
        [JsonProperty("heroes", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public E02Gear[] @heroes = Array.Empty<E02Gear>();
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class ReceiptHeroXpItem
    {
        [JsonProperty("hero_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @hero_id = "";
        [JsonProperty("xp", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @xp;
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class ContentManifestFilesItem
    {
        [JsonProperty("path", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @path = "";
        [JsonProperty("sha256", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @sha256 = "";
        [JsonProperty("status", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @status = "";
        [JsonProperty("rights_state", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @rights_state = "";
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class LocalitiesDistrictsItem
    {
        [JsonProperty("locality_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @locality_id = "";
        [JsonProperty("city_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @city_id = "";
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class MatchReplayProgramsItem
    {
        [JsonProperty("seat", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @seat;
        [JsonProperty("blueprint_sha256", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @blueprint_sha256 = "";
        [JsonProperty("blueprint", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public AutomaticsBlueprint @blueprint = null!;
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class MatchReplayMovesItem
    {
        [JsonProperty("seat", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @seat;
        [JsonProperty("row", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @row;
        [JsonProperty("column", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @column;
    }
    [Serializable, JsonObject(MemberSerialization.OptIn)]
    public sealed class E02MappingEquipmentExamples
    {
        [JsonProperty("module_item_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @module_item_id = "";
        [JsonProperty("talisman_item_id", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public string @talisman_item_id = "";
        [JsonProperty("numeric_bonus", Required = Required.Always, NullValueHandling = NullValueHandling.Ignore)]
        public long @numeric_bonus = 0;
    }
}
