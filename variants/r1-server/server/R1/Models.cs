using System.Text.Json.Nodes;

namespace Dvoroviki.R1;

public sealed class World
{
    public int StateSchema { get; set; } = 1;
    public Guid OriginId {get;set;}
    public DateTimeOffset RuleActivationEpoch { get; set; }
    public Dictionary<string,int> GameCounters { get; set; } = [];
    public long StorageRevision { get; set; }
    public string AliasSecret { get; set; } = AuthCrypto.NewSecret();
    public DateTimeOffset SeasonEpoch { get; set; }
    public Dictionary<Guid, AccountData> Accounts { get; set; } = [];
    public Dictionary<string, ChallengeData> Challenges { get; set; } = [];
    public Dictionary<string, SessionData> Sessions { get; set; } = [];
    public Dictionary<string, RecoveryData> Recoveries { get; set; } = [];
    public Dictionary<Guid, PlayerData> Profiles { get; set; } = [];
    public Dictionary<Guid, TicketData> Tickets { get; set; } = [];
    public Dictionary<Guid, LeaseData> Leases { get; set; } = [];
    public Dictionary<Guid, ReceiptData> Receipts { get; set; } = [];
    public Dictionary<Guid, OutboxData> Outbox { get; set; } = [];
    public Dictionary<string, CommandData> Commands { get; set; } = [];
    public Dictionary<Guid, MatchData> Matches { get; set; } = [];
    public Dictionary<string, ConnectData> ConnectTickets { get; set; } = [];
    public Dictionary<Guid, CommunityData> Communities { get; set; } = [];
    public Dictionary<Guid, MembershipData> Memberships { get; set; } = [];
    public Dictionary<string, InviteData> Invites { get; set; } = [];
    public Dictionary<string, BoardData> Boards { get; set; } = [];
    public List<ScoreData> Scores { get; set; } = [];
    public HashSet<string> Blocks { get; set; } = [];
    public List<AbuseData> Reports { get; set; } = [];
    public Dictionary<Guid, SharedData> SharedEvents { get; set; } = [];
    public Dictionary<string, EntitlementData> Entitlements { get; set; } = [];
    public Dictionary<string, MigrationData> Migrations { get; set; } = [];
    public HashSet<Guid> DeletedProfiles { get; set; } = [];
    public HashSet<string> DeletedCredentials { get; set; } = [];
}
public sealed class AccountData
{
    public Guid Id { get; set; }
    public long Revision { get; set; } = 1;
    public string CredentialFingerprint { get; set; } = "";
    public string PublicSpki { get; set; } = "";
    public List<Guid> Profiles { get; set; } = [];
    public bool FixtureOnly { get; set; }
}
public sealed class ChallengeData
{
    public string Id { get; set; } = "";
    public string PublicSpki { get; set; } = "";
    public string Fingerprint { get; set; } = "";
    public string Purpose { get; set; } = "";
    public Guid? ProfileId { get; set; }
    public string SigningText { get; set; } = "";
    public string ClientNonce { get; set; } = "";
    public string RandomChallenge { get; set; } = "";
    public DateTimeOffset Expires { get; set; }
    public bool Consumed { get; set; }
}
public sealed class SessionData
{
    public Guid AccountId { get; set; }
    public Guid? ProfileId { get; set; }
    public string Purpose { get; set; } = "";
    public DateTimeOffset Issued { get; set; }
    public DateTimeOffset Expires { get; set; }
    public bool Revoked { get; set; }
}
public sealed class RecoveryData { public Guid AccountId { get; set; } public bool Consumed { get; set; } }
public sealed class PlayerData
{
    public ExpeditionProfileData? Expedition {get;set;}
    public Guid Id { get; set; }
    public Guid AccountId { get; set; }
    public string AliasId { get; set; } = "spark";
    public string AgeBand { get; set; } = "unknown";
    public long Revision { get; set; } = 1;
    public List<HeroData> Heroes { get; set; } = [];
    public Guid ActiveHeroId { get; set; }
    public List<Guid> SquadIds { get; set; } = [];
    public long Sparks { get; set; }
    public List<string> Inventory { get; set; } = [];
    public List<string> Equipped { get; set; } = [];
    public string BondState { get; set; } = "provisional";
    public bool RedrawUsed { get; set; }
    public HashSet<string> MeaningfulDays { get; set; } = [];
    public HashSet<string> SolvedPuzzles { get; set; } = [];
    public Dictionary<string, int> StoryFamilies { get; set; } = [];
    public Dictionary<string, int> Daily { get; set; } = [];
    public Dictionary<string, long> StepsByDay { get; set; } = [];
    public HashSet<string> CareMarks { get; set; } = [];
    public Dictionary<string, DateTimeOffset> LastMembershipSwitch { get; set; } = [];
    public HashSet<Guid> AppliedMigrations { get; set; } = [];
    public DateTimeOffset LastSeen { get; set; }
    public DateTimeOffset DecayAnchor { get; set; }
    public int Hunger { get; set; } = 70;
    public int Energy { get; set; } = 70;
    public int Mood { get; set; } = 70;
    public bool InvitationsEnabled { get; set; } = true;
    public List<DateTimeOffset> InviteFailures { get; set; } = [];
}
public sealed class HeroData
{
    public Guid Id { get; set; }
    public string Archetype { get; set; } = "impulse";
    public long Xp { get; set; }
    public int Level { get; set; } = 1;
    public int Stage { get; set; } = 1;
    public long Trust { get; set; }
}
public sealed class TicketData
{
    public ExpeditionLoadout? ExpeditionLoadout {get;set;}
    public SourceBinding? Binding { get; set; }
    public Guid Id { get; set; }
    public Guid ProfileId { get; set; }
    public string Kind { get; set; } = "";
    public string ContentId { get; set; } = "";
    public string FamilyId { get; set; } = "";
    public string ContentVersion { get; set; } = "";
    public string RulesVersion { get; set; } = "";
    public string Day { get; set; } = "";
    public DateTimeOffset Issued { get; set; }
    public DateTimeOffset Expires { get; set; }
    public List<Guid> HeroIds { get; set; } = [];
    public Guid ActiveHeroId { get; set; }
    public JsonObject ContentSnapshot { get; set; } = [];
    public Guid? ReceiptId { get; set; }
    public bool WithdrawnUnsafe { get; set; }
}
public sealed class LeaseData
{
    public ExpeditionLoadout? ExpeditionLoadout {get;set;}
    public SourceBinding? Binding { get; set; }
    public long StartRevision { get; set; }
    public Guid Id { get; set; }
    public Guid ProfileId { get; set; }
    public string DeviceKey { get; set; } = "";
    public string RegionId { get; set; } = "";
    public DateTimeOffset Issued { get; set; }
    public DateTimeOffset Expires { get; set; }
    public List<Guid> HeroIds { get; set; } = [];
    public Guid ActiveHeroId { get; set; }
    public Guid? ReceiptId { get; set; }
    public List<IntervalData> Intervals { get; set; } = [];
}
public sealed class IntervalData { public string BootId { get; set; } = ""; public long StartNanos { get; set; } public long EndNanos { get; set; } public long StartUtcMs { get; set; } public long EndUtcMs { get; set; } }
public sealed class ReceiptData
{
    public ExpeditionOperation? Operation {get;set;}
    public string RewardPolicyVersion { get; set; } = "";
    public string ScorePolicyVersion { get; set; } = "";
    public Guid Id { get; set; }
    public Guid ProfileId { get; set; }
    public Guid EventId { get; set; }
    public string SourceKey { get; set; } = "";
    public string PayloadHash { get; set; } = "";
    public string Kind { get; set; } = "";
    public string Status { get; set; } = "accepted";
    public long Xp { get; set; }
    public long Sparks { get; set; }
    public long Expedition { get; set; }
    public long Trust { get; set; }
    public List<string> Reasons { get; set; } = [];
    public string RulesVersion { get; set; } = "";
    public long Revision { get; set; }
    public string RewardState { get; set; } = "zero";
    public Dictionary<Guid, long> HeroXp { get; set; } = [];
    public DateTimeOffset Created { get; set; }
}
public sealed class OutboxData { public Guid ReceiptId { get; set; } public Guid ProfileId { get; set; } public bool Acked { get; set; } }
public sealed class CommandData { public string PayloadHash { get; set; } = ""; public int StatusCode { get; set; } public JsonObject Body { get; set; } = []; }
public sealed class MatchData
{
    public string RewardPolicyVersion { get; set; } = "";
    public string ScorePolicyVersion { get; set; } = "";
    public bool Practice { get; set; }
    public AutomaticsState? Automatics { get; set; }
    public List<AutomaticsTick> TickReplay { get; set; } = [];
    public Guid Id { get; set; }
    public string Mode { get; set; } = "";
    public string RulesVersion { get; set; } = "";
    public string State { get; set; } = "waiting";
    public string RoomCode { get; set; } = "";
    public int Capacity { get; set; }
    public long Revision { get; set; } = 1;
    public List<SeatData> Seats { get; set; } = [];
    public List<MoveData> Moves { get; set; } = [];
    public int StarterSeat { get; set; }
    public int CurrentSeat { get; set; }
    public long[] Clocks { get; set; } = [60000, 60000];
    public DateTimeOffset Anchor { get; set; }
    public string ResultReason { get; set; } = "";
    public int? WinnerSeat { get; set; }
    public DateTimeOffset Created { get; set; }
    public DateTimeOffset? Settled { get; set; }
    public int Round { get; set; }
    public int Step { get; set; }
    public int CompletedCrossings { get; set; }
    public int[] PrivateDirections { get; set; } = [];
    public string? LastMessage { get; set; }
    public string SeedCommitment { get; set; } = "";
    public Dictionary<Guid, Guid> Receipts { get; set; } = [];
}
public sealed class SeatData
{
    public ExpeditionLoadout? ExpeditionLoadout {get;set;}
    public SourceBinding? Binding { get; set; }
    public AutomaticsBlueprint? Blueprint { get; set; }
    public string BlueprintHash { get; set; } = "";
    public Guid ProfileId { get; set; }
    public string Alias { get; set; } = "";
    public bool Ready { get; set; }
    public bool Connected { get; set; }
    public string ConnectionId { get; set; } = "";
    public bool RoleUnavailable { get; set; }
    public List<DateTimeOffset> MessageTimes { get; set; } = [];
    public DateTimeOffset? Disconnected { get; set; }
    public int CorrectExecutorActions { get; set; }
    public int ObserverMessages { get; set; }
    public List<Guid> BoundHeroes { get; set; } = [];
    public Guid BoundActiveHero { get; set; }
}
public sealed class MoveData { public int Seat { get; set; } public int Row { get; set; } public int Column { get; set; } }
public sealed class ConnectData { public Guid ProfileId { get; set; } public Guid MatchId { get; set; } public string SessionHash { get; set; } = ""; public DateTimeOffset Expires { get; set; } public bool Consumed { get; set; } }
public sealed class CommunityData { public Guid Id { get; set; } public string Scope { get; set; } = ""; public string CatalogName { get; set; } = ""; public Guid Organizer { get; set; } public bool OrganizerVerified { get; set; } }
public sealed class MembershipData { public Guid Id { get; set; } public Guid ProfileId { get; set; } public Guid CommunityId { get; set; } public string Scope { get; set; } = ""; public string State { get; set; } = "active"; public DateTimeOffset Since { get; set; } }
public sealed class InviteData { public Guid CommunityId { get; set; } public DateTimeOffset Expires { get; set; } public bool Consumed { get; set; } public Guid Issuer { get; set; } }
public sealed class ScoreData { public Guid ProfileId { get; set; } public Guid CommunityId { get; set; } public string Scope { get; set; } = ""; public string Season { get; set; } = ""; public string Day { get; set; } = ""; public long Score { get; set; } public string Category { get; set; }="";public string SourceKey { get;set;}="";public DateTimeOffset Accepted { get;set;} public string PolicyVersion { get;set;}="";}
public sealed class BoardData { public string Scope { get; set; } = ""; public Guid CommunityId { get; set; } public string Season { get; set; } = ""; public string Day { get; set; } = ""; public JsonArray Rows { get; set; } = []; public string State { get; set; } = "not_published"; public string Category {get;set;}="";public DateTimeOffset Cutoff {get;set;} public long PublishedRevision {get;set;}=1;public Dictionary<Guid,long> Raw {get;set;}=[];}
public sealed class MembershipPin {public Guid CommunityId {get;set;} public string Scope {get;set;}="";}
public sealed class SourceBinding
{
    public string RewardVersion {get;set;}="";public string ScoreVersion {get;set;}="";public string Day {get;set;}="";public string Season {get;set;}="";
    public DateTimeOffset Started {get;set;} public List<MembershipPin> Memberships {get;set;}=[];
}
public sealed class AbuseData { public Guid Reporter { get; set; } public Guid Target { get; set; } public string Context { get; set; } = ""; public string Reason { get; set; } = ""; public DateTimeOffset At { get; set; } }
public sealed class SharedData { public Guid Id { get; set; } public Guid Author { get; set; } public Guid CommunityId { get; set; } public Guid ReceiptId { get; set; } public bool Hidden { get; set; } }
public sealed class EntitlementData { public Guid Id { get; set; } public Guid AccountId { get; set; } public string ProductId { get; set; } = ""; public string State { get; set; } = "active"; public string Effect { get; set; } = "cosmetic"; public string ProviderReferenceHash { get; set; } = ""; }
public sealed class MigrationData
{
    public Guid Id {get;set;} public Guid ProfileId {get;set;} public Guid ServerHeroId {get;set;}
    public string PayloadHash {get;set;}=""; public string Slot {get;set;}="";
    public string SourceProfileId {get;set;}=""; public string SourceAssignmentId {get;set;}=""; public string SourceHeroId {get;set;}="";
}
public sealed record ApiReply(int StatusCode, JsonObject Body);
public sealed class ApiFault(string code, int status = 409, bool retryable = false) : Exception(code)
{
    public string Code { get; } = code;
    public int Status { get; } = status;
    public bool Retryable { get; } = retryable;
}
public sealed class R1Policy
{
    public bool ExpeditionsEnabled {get;init;}
    public bool OwnerApproved {get;init;}
    public static R1Policy Approved(bool expeditions=false)=>new(){OwnerApproved=true,ExpeditionsEnabled=expeditions,ArenaPolicyVersion=ApprovedRules.Rewards,ChalkWinXp=30,CoopSuccessXp=30,CoopIncompleteXp=0,ArenaDailyLimit=5,PairDailyLimit=2,ScorePolicyVersion=ApprovedRules.Scores,AutomaticsVersion=ApprovedRules.Automatics,SecondHeroLevel=4,ThirdHeroLevel=6};
    public string Mode { get; init; } = "internal_fixture";
    public string ArenaPolicyVersion { get; init; } = "";
    public long? ChalkWinXp { get; init; }
    public long? CoopSuccessXp { get; init; }
    public long? CoopIncompleteXp { get; init; }
    public int? ArenaDailyLimit { get; init; }
    public int? PairDailyLimit { get; init; }
    public string ScorePolicyVersion { get; init; } = "";
    public string AutomaticsVersion { get; init; } = "";
    public int? SecondHeroLevel { get; init; }
    public int? ThirdHeroLevel { get; init; }
    public bool FixtureValues { get; init; }
    public bool ArenaConfigured => ArenaPolicyVersion.Length > 0 && ChalkWinXp is > 0 && CoopSuccessXp is >= 0 && CoopIncompleteXp is >= 0 && ArenaDailyLimit is > 0 && PairDailyLimit is > 0;
}
