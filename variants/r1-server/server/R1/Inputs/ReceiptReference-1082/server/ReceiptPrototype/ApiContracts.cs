using System;
using System.Collections.Generic;
using System.Net;
using System.Text.Json.Serialization;
using Npgsql;

namespace Dvoroviki.ReceiptPrototype
{
    public static class PrototypeHeaders
    {
        public const string TestProfileScope = "X-Dvoroviki-Test-Profile";
    }

    public static class SyntheticProfiles
    {
        public static readonly Guid ProfileA = Guid.Parse("00000000-0000-4000-8000-000000000001");
        public static readonly Guid ProfileB = Guid.Parse("00000000-0000-4000-8000-000000000002");
        internal static readonly Guid HeroA1 = Guid.Parse("00000000-0000-4000-8000-000000000011");
        internal static readonly Guid HeroA2 = Guid.Parse("00000000-0000-4000-8000-000000000012");
        internal static readonly Guid HeroB1 = Guid.Parse("00000000-0000-4000-8000-000000000021");

        internal static bool Contains(Guid profileId)
        {
            return profileId == ProfileA || profileId == ProfileB;
        }
    }

    internal enum PrototypeProcessFaultStage
    {
        None,
        BeforeCommit,
        AfterCommit
    }

    internal sealed class PrototypeProcessFaultOptions
    {
        private const int BeforeCommitExitCode = 91;
        private const int AfterCommitExitCode = 92;

        private PrototypeProcessFaultOptions(PrototypeProcessFaultStage stage, Guid eventId)
        {
            if ((stage == PrototypeProcessFaultStage.None) != (eventId == Guid.Empty))
                throw new ArgumentException("A process fault requires exactly one non-empty event id.");
            Stage = stage;
            EventId = eventId;
        }

        internal static PrototypeProcessFaultOptions None { get; } =
            new PrototypeProcessFaultOptions(PrototypeProcessFaultStage.None, Guid.Empty);

        internal PrototypeProcessFaultStage Stage { get; }
        internal Guid EventId { get; }

        internal static PrototypeProcessFaultOptions TerminateBeforeCommit(Guid eventId) =>
            new PrototypeProcessFaultOptions(PrototypeProcessFaultStage.BeforeCommit, eventId);

        internal static PrototypeProcessFaultOptions TerminateAfterCommit(Guid eventId) =>
            new PrototypeProcessFaultOptions(PrototypeProcessFaultStage.AfterCommit, eventId);

        internal void TerminateBeforeCommitIfMatched(Guid eventId)
        {
            if (Stage == PrototypeProcessFaultStage.BeforeCommit && EventId == eventId)
                TerminateCurrentProcess(BeforeCommitExitCode);
        }

        internal void TerminateAfterCommitIfMatched(Guid eventId)
        {
            if (Stage == PrototypeProcessFaultStage.AfterCommit && EventId == eventId)
                TerminateCurrentProcess(AfterCommitExitCode);
        }

        private static void TerminateCurrentProcess(int exitCode)
        {
            Environment.Exit(exitCode);
            throw new InvalidOperationException("Current process termination returned unexpectedly.");
        }
    }

    public sealed class PrototypeServerOptions
    {
        public PrototypeServerOptions(string dataDirectory)
            : this(
                dataDirectory,
                new SystemPrototypeClock(),
                null,
                Guid.Empty,
                PrototypeProcessFaultOptions.None,
                IPAddress.Loopback,
                0)
        {
        }

        public static PrototypeServerOptions CreateForFixture(string dataDirectory, DateTimeOffset initialUtcNow)
        {
            return new PrototypeServerOptions(
                dataDirectory,
                new ManualPrototypeClock(initialUtcNow),
                null,
                Guid.Empty,
                PrototypeProcessFaultOptions.None,
                IPAddress.Loopback,
                0);
        }

        private PrototypeServerOptions(
            string dataDirectory,
            IPrototypeClock clock,
            Func<NpgsqlDataSource>? dataSourceFactory,
            Guid schemaMarker,
            PrototypeProcessFaultOptions processFaults,
            IPAddress listenerAddress,
            int listenerPort)
        {
            if (string.IsNullOrWhiteSpace(dataDirectory)) throw new ArgumentException("Data directory is required.", nameof(dataDirectory));
            DataDirectory = dataDirectory;
            Clock = clock ?? throw new ArgumentNullException(nameof(clock));
            DataSourceFactory = dataSourceFactory;
            SchemaMarker = schemaMarker;
            ProcessFaults = processFaults ?? throw new ArgumentNullException(nameof(processFaults));
            ListenerAddress = listenerAddress ?? throw new ArgumentNullException(nameof(listenerAddress));
            if (listenerPort < 0 || listenerPort > 65535)
                throw new ArgumentOutOfRangeException(nameof(listenerPort));
            ListenerPort = listenerPort;
        }

        public string DataDirectory { get; }
        internal IPrototypeClock Clock { get; }
        internal Func<NpgsqlDataSource>? DataSourceFactory { get; }
        internal Guid SchemaMarker { get; }
        internal PrototypeProcessFaultOptions ProcessFaults { get; }
        internal IPAddress ListenerAddress { get; }
        internal int ListenerPort { get; }

        internal static PrototypeServerOptions CreateForPostgresFixture(
            string dataDirectory,
            PostgresPrototypeOptions postgres,
            PrototypeProcessFaultOptions processFaults)
        {
            if (postgres == null) throw new ArgumentNullException(nameof(postgres));
            return new PrototypeServerOptions(
                dataDirectory,
                new SystemPrototypeClock(),
                postgres.CreateDataSource,
                postgres.FixtureMarker,
                processFaults,
                IPAddress.Loopback,
                0);
        }

        internal static PrototypeServerOptions CreateForContainer(ContainerConfiguration container)
        {
            if (container == null) throw new ArgumentNullException(nameof(container));
            return new PrototypeServerOptions(
                container.ContentDirectory,
                new SystemPrototypeClock(),
                container.CreateDataSource,
                container.SchemaMarker,
                PrototypeProcessFaultOptions.None,
                IPAddress.Any,
                container.ListenerPort);
        }
    }

    public sealed class PostgresPrototypeOptions
    {
        public PostgresPrototypeOptions(int port, string database, string username, Guid fixtureMarker)
        {
            if (port < 1024 || port > 65535 || port == 5432)
                throw new ArgumentOutOfRangeException(nameof(port));
            if (string.IsNullOrWhiteSpace(database))
                throw new ArgumentException("Database is required.", nameof(database));
            if (string.IsNullOrWhiteSpace(username))
                throw new ArgumentException("Username is required.", nameof(username));
            if (fixtureMarker == Guid.Empty)
                throw new ArgumentOutOfRangeException(nameof(fixtureMarker));
            Port = port;
            Database = database;
            Username = username;
            FixtureMarker = fixtureMarker;
        }

        public int Port { get; }
        public string Database { get; }
        public string Username { get; }
        public Guid FixtureMarker { get; }

        internal NpgsqlDataSource CreateDataSource()
        {
            var builder = new NpgsqlConnectionStringBuilder
            {
                Host = IPAddress.Loopback.ToString(),
                Port = Port,
                Database = Database,
                Username = Username,
                SslMode = SslMode.Disable,
                IncludeErrorDetail = false,
                Timeout = 10,
                CommandTimeout = 30,
                Pooling = true
            };
            return NpgsqlDataSource.Create(builder.ConnectionString);
        }
    }

    public sealed class HealthProbeResult
    {
        internal HealthProbeResult(int statusCode, string status, int? schemaVersion)
        {
            StatusCode = statusCode;
            Status = status;
            SchemaVersion = schemaVersion;
        }

        [JsonIgnore] public int StatusCode { get; }
        [JsonPropertyName("status")] public string Status { get; }
        [JsonPropertyName("schema_version")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? SchemaVersion { get; }
    }

    public sealed class StoreDiagnostics
    {
        internal StoreDiagnostics(int ticketCount, int completionCount, int receiptCount, int outboxCount)
        {
            TicketCount = ticketCount;
            CompletionCount = completionCount;
            ReceiptCount = receiptCount;
            OutboxCount = outboxCount;
        }

        public int TicketCount { get; }
        public int CompletionCount { get; }
        public int ReceiptCount { get; }
        public int OutboxCount { get; }
    }

    internal sealed class ApiErrorResponse
    {
        internal ApiErrorResponse(string code, bool retryable, string requestId)
        {
            Code = code;
            MessageKey = "receipt_prototype." + code;
            Retryable = retryable;
            RequestId = requestId;
        }

        [JsonPropertyName("code")] public string Code { get; }
        [JsonPropertyName("message_key")] public string MessageKey { get; }
        [JsonPropertyName("retryable")] public bool Retryable { get; }
        [JsonPropertyName("request_id")] public string RequestId { get; }
    }

    internal sealed class TicketResponse
    {
        internal TicketResponse(TicketRecord ticket)
        {
            TicketId = ticket.Id;
            ProfileId = ticket.ProfileId;
            Kind = ticket.Kind;
            ContentId = ticket.ContentId;
            ContentVersion = ticket.ContentVersion;
            BalanceVersion = ticket.RulesSnapshot.Version;
            DayKey = ticket.DayKey;
            IssuedAt = ticket.IssuedAt;
            ExpiresAt = ticket.ExpiresAt;
            var heroes = new Guid[ticket.HeroIds.Length];
            Array.Copy(ticket.HeroIds, heroes, heroes.Length);
            BoundHeroIds = Array.AsReadOnly(heroes);
            ActiveHeroId = heroes[ticket.ActiveHeroIndex];
        }

        [JsonPropertyName("ticket_id")] public Guid TicketId { get; }
        [JsonPropertyName("profile_id")] public Guid ProfileId { get; }
        [JsonPropertyName("kind")] public string Kind { get; }
        [JsonPropertyName("content_id")] public string ContentId { get; }
        [JsonPropertyName("content_version")] public string ContentVersion { get; }
        [JsonPropertyName("balance_version")] public string BalanceVersion { get; }
        [JsonPropertyName("day_key")] public string DayKey { get; }
        [JsonPropertyName("issued_at")] public DateTimeOffset IssuedAt { get; }
        [JsonPropertyName("expires_at")] public DateTimeOffset ExpiresAt { get; }
        [JsonPropertyName("bound_hero_ids")] public IReadOnlyList<Guid> BoundHeroIds { get; }
        [JsonPropertyName("active_hero_id")] public Guid ActiveHeroId { get; }
    }

    internal sealed class HeroDeltaResponse
    {
        internal HeroDeltaResponse(Guid heroId, long xpDelta, long totalXp, int level)
        {
            HeroId = heroId;
            XpDelta = xpDelta;
            TotalXp = totalXp;
            Level = level;
        }

        [JsonPropertyName("hero_id")] public Guid HeroId { get; }
        [JsonPropertyName("xp_delta")] public long XpDelta { get; }
        [JsonPropertyName("total_xp")] public long TotalXp { get; }
        [JsonPropertyName("level")] public int Level { get; }
    }

    internal sealed class ReceiptResponse
    {
        internal ReceiptResponse(ReceiptRecord receipt)
        {
            ReceiptId = receipt.Id;
            EventId = receipt.EventId;
            Status = "accepted";
            XpDelta = receipt.XpDelta;
            SparksDelta = receipt.SparksDelta;
            ExpeditionDelta = 0;
            TrustDelta = 0;
            HeroXpDeltas = Array.AsReadOnly((HeroDeltaResponse[])receipt.HeroDeltas.Clone());
            Reasons = Array.AsReadOnly((string[])receipt.Reasons.Clone());
            BalanceVersion = receipt.BalanceVersion;
            ContentVersion = receipt.ContentVersion;
            DayKey = receipt.DayKey;
            StateRevision = receipt.StateRevision;
        }

        [JsonPropertyName("receipt_id")] public Guid ReceiptId { get; }
        [JsonPropertyName("event_id")] public Guid EventId { get; }
        [JsonPropertyName("status")] public string Status { get; }
        [JsonPropertyName("xp_delta")] public long XpDelta { get; }
        [JsonPropertyName("sparks_delta")] public long SparksDelta { get; }
        [JsonPropertyName("expedition_delta")] public long ExpeditionDelta { get; }
        [JsonPropertyName("trust_delta")] public long TrustDelta { get; }
        [JsonPropertyName("hero_xp_deltas")] public IReadOnlyList<HeroDeltaResponse> HeroXpDeltas { get; }
        [JsonPropertyName("reasons")] public IReadOnlyList<string> Reasons { get; }
        [JsonPropertyName("balance_version")] public string BalanceVersion { get; }
        [JsonPropertyName("content_version")] public string ContentVersion { get; }
        [JsonPropertyName("day_key")] public string DayKey { get; }
        [JsonPropertyName("state_revision")] public long StateRevision { get; }
    }

    internal sealed class HeroStateResponse
    {
        internal HeroStateResponse(HeroRecord hero, Dvoroviki.Progression.BalanceRules rules)
        {
            HeroId = hero.Id;
            TotalXp = hero.TotalXp;
            Level = Dvoroviki.Progression.HeroProgression.LevelFor(hero.TotalXp, rules);
        }

        [JsonPropertyName("hero_id")] public Guid HeroId { get; }
        [JsonPropertyName("total_xp")] public long TotalXp { get; }
        [JsonPropertyName("level")] public int Level { get; }
    }

    internal sealed class ProfileStateResponse
    {
        internal ProfileStateResponse(ProfileStateSnapshot snapshot)
        {
            if (snapshot == null) throw new ArgumentNullException(nameof(snapshot));
            ProfileRecord profile = snapshot.Profile;
            Dvoroviki.Progression.BalanceRules rules = snapshot.Rules;
            ProfileId = profile.Id;
            Revision = profile.Revision;
            WalletSparks = profile.WalletSparks;
            var heroes = new HeroStateResponse[profile.Heroes.Length];
            for (int index = 0; index < heroes.Length; index++) heroes[index] = new HeroStateResponse(profile.Heroes[index], rules);
            Heroes = Array.AsReadOnly(heroes);
            RewardedPuzzlesByDay = new Dictionary<string, int>(profile.RewardedPuzzlesByDay, StringComparer.Ordinal);
            var solved = new string[profile.SolvedPuzzleIds.Count];
            profile.SolvedPuzzleIds.CopyTo(solved);
            Array.Sort(solved, StringComparer.Ordinal);
            SolvedPuzzleIds = Array.AsReadOnly(solved);
            OutboxCount = snapshot.OutboxCount;
        }

        [JsonPropertyName("profile_id")] public Guid ProfileId { get; }
        [JsonPropertyName("revision")] public long Revision { get; }
        [JsonPropertyName("wallet_sparks")] public long WalletSparks { get; }
        [JsonPropertyName("heroes")] public IReadOnlyList<HeroStateResponse> Heroes { get; }
        [JsonPropertyName("rewarded_puzzles_by_day")] public IReadOnlyDictionary<string, int> RewardedPuzzlesByDay { get; }
        [JsonPropertyName("solved_puzzle_ids")] public IReadOnlyList<string> SolvedPuzzleIds { get; }
        [JsonPropertyName("outbox_count")] public int OutboxCount { get; }
    }
}
