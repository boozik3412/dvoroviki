using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Dvoroviki.Progression;
using Npgsql;
using NpgsqlTypes;

namespace Dvoroviki.ReceiptPrototype
{
    internal sealed partial class PostgresReceiptStore : IReceiptStore
    {
        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            PropertyNamingPolicy = null,
            WriteIndented = false
        };

        private readonly NpgsqlDataSource dataSource;
        private readonly IReadOnlyDictionary<string, PuzzleDefinition> puzzles;
        private readonly BalanceRules currentRules;
        private readonly IPrototypeClock clock;
        private readonly PuzzleReceiptService receiptService = new PuzzleReceiptService();
        private readonly Guid schemaMarker;
        private readonly PrototypeProcessFaultOptions processFaults;
        private int disposed;

        internal PostgresReceiptStore(
            NpgsqlDataSource dataSource,
            FixtureData data,
            IPrototypeClock clock,
            Guid schemaMarker,
            PrototypeProcessFaultOptions processFaults)
        {
            this.dataSource = dataSource ?? throw new ArgumentNullException(nameof(dataSource));
            if (data == null) throw new ArgumentNullException(nameof(data));
            this.clock = clock ?? throw new ArgumentNullException(nameof(clock));
            if (schemaMarker == Guid.Empty) throw new ArgumentOutOfRangeException(nameof(schemaMarker));
            this.schemaMarker = schemaMarker;
            this.processFaults = processFaults ?? throw new ArgumentNullException(nameof(processFaults));
            currentRules = data.Rules;
            puzzles = data.Puzzles;
        }

        public async ValueTask<TicketRecord> CreateTicketAsync(
            Guid scope,
            TicketInput input,
            CancellationToken cancellationToken)
        {
            ThrowIfDisposed();
            if (input == null) throw new ArgumentNullException(nameof(input));
            RequireScope(scope, input.ProfileId);
            if (!string.Equals(input.Kind, "puzzle_completed", StringComparison.Ordinal))
                throw ApiException.BadRequest("unsupported_kind");
            if (!puzzles.TryGetValue(input.ContentId, out PuzzleDefinition? puzzle))
                throw ApiException.BadRequest("content_unavailable");

            await using NpgsqlConnection connection = await dataSource.OpenConnectionAsync(cancellationToken)
                .ConfigureAwait(false);
            await using NpgsqlTransaction transaction = await connection.BeginTransactionAsync(
                IsolationLevel.ReadCommitted, cancellationToken).ConfigureAwait(false);
            ProfileRecord profile = await LoadProfileForUpdateAsync(
                connection, transaction, input.ProfileId, cancellationToken).ConfigureAwait(false);

            DateTimeOffset utcNow = clock.UtcNow.ToUniversalTime();
            if (await HasActiveTicketAsync(
                connection, transaction, input.ProfileId, input.Kind, utcNow, cancellationToken).ConfigureAwait(false))
                throw ApiException.Conflict("ticket_in_progress");

            var heroIds = new Guid[profile.Heroes.Length];
            for (int index = 0; index < heroIds.Length; index++) heroIds[index] = profile.Heroes[index].Id;
            var ticket = new TicketRecord(
                Guid.NewGuid(),
                profile.Id,
                input.Kind,
                input.ContentId,
                FixtureData.ContentVersion,
                BalanceRulesSnapshot.FromDomain(currentRules),
                PuzzleSnapshot.FromDomain(puzzle),
                DayKey(utcNow),
                utcNow,
                utcNow.AddHours(24),
                heroIds,
                profile.ActiveHeroIndex);
            await InsertTicketAsync(connection, transaction, ticket, cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return ticket;
        }

        public async ValueTask<ReceiptRecord> CompleteAsync(
            Guid scope,
            CompletionInput input,
            CancellationToken cancellationToken)
        {
            ThrowIfDisposed();
            if (input == null) throw new ArgumentNullException(nameof(input));
            RequireScope(scope, input.ProfileId);

            await using NpgsqlConnection connection = await dataSource.OpenConnectionAsync(cancellationToken)
                .ConfigureAwait(false);
            await using NpgsqlTransaction transaction = await connection.BeginTransactionAsync(
                IsolationLevel.ReadCommitted, cancellationToken).ConfigureAwait(false);
            ProfileRecord current = await LoadProfileForUpdateAsync(
                connection, transaction, input.ProfileId, cancellationToken).ConfigureAwait(false);

            if (await HasActivityEventAsync(connection, transaction, input.ProfileId,
                input.EventId, cancellationToken).ConfigureAwait(false))
                throw ApiException.Conflict("duplicate_payload");

            ExistingReceipt? existing = await FindReceiptByEventAsync(
                connection, transaction, input.ProfileId, input.EventId, cancellationToken).ConfigureAwait(false);
            if (existing != null)
            {
                if (!string.Equals(existing.PayloadHash, input.PayloadHash, StringComparison.Ordinal))
                    throw ApiException.Conflict("duplicate_payload");
                await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
                return existing.Receipt;
            }

            receiptService.ValidateNewCompletionEnvelope(input);
            TicketRecord ticket = await LoadTicketForUpdateAsync(
                connection, transaction, input.AuthorizationId, cancellationToken).ConfigureAwait(false);
            DateTimeOffset utcNow = clock.UtcNow.ToUniversalTime();
            CompletionMutation mutation = receiptService.EvaluateNewCompletion(
                current, ticket, input, Guid.NewGuid(), utcNow);

            await UpdateProfileAsync(connection, transaction, mutation.Profile, cancellationToken).ConfigureAwait(false);
            await CompleteTicketAsync(connection, transaction, mutation.Ticket, cancellationToken).ConfigureAwait(false);
            await InsertReceiptAsync(
                connection, transaction, mutation.Receipt, ticket.Id, input.PayloadHash, cancellationToken)
                .ConfigureAwait(false);
            await InsertOutboxAsync(
                connection, transaction, mutation.Receipt.Id, mutation.Profile.Id, utcNow, cancellationToken)
                .ConfigureAwait(false);
            processFaults.TerminateBeforeCommitIfMatched(input.EventId);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return mutation.Receipt;
        }

        public async ValueTask<ReceiptRecord> GetReceiptAsync(
            Guid scope,
            Guid receiptId,
            CancellationToken cancellationToken)
        {
            ThrowIfDisposed();
            RequireKnownScope(scope);
            await using NpgsqlConnection connection = await dataSource.OpenConnectionAsync(cancellationToken)
                .ConfigureAwait(false);
            await using NpgsqlTransaction transaction = await connection.BeginTransactionAsync(
                IsolationLevel.ReadCommitted, cancellationToken).ConfigureAwait(false);
            ReceiptRecord result;
            await using (var command = new NpgsqlCommand(
                "SELECT profile_id, event_id, receipt_json " +
                "FROM dvoroviki_receipt.receipts WHERE receipt_id = @receipt_id", connection, transaction))
            {
                command.Parameters.Add(new NpgsqlParameter<Guid>("receipt_id", receiptId));
                await using NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken)
                    .ConfigureAwait(false);
                if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                    throw ApiException.NotFound("receipt_not_found");
                Guid profileId = reader.GetGuid(0);
                Guid eventId = reader.GetGuid(1);
                string json = reader.GetString(2);
                if (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                    throw new InvalidOperationException("Persisted receipt id is ambiguous.");
                if (profileId != scope) throw ApiException.Forbidden("forbidden");
                result = DeserializeReceipt(json, receiptId, profileId, eventId);
            }
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return result;
        }

        public async ValueTask<ProfileStateSnapshot> GetProfileAsync(
            Guid scope,
            Guid profileId,
            CancellationToken cancellationToken)
        {
            ThrowIfDisposed();
            RequireScope(scope, profileId);
            await using NpgsqlConnection connection = await dataSource.OpenConnectionAsync(cancellationToken)
                .ConfigureAwait(false);
            await using NpgsqlTransaction transaction = await connection.BeginTransactionAsync(
                IsolationLevel.ReadCommitted, cancellationToken).ConfigureAwait(false);
            ProfileStateSnapshot result;
            await using (var command = new NpgsqlCommand(
                "SELECT p.revision, p.state_json, " +
                "(SELECT count(*) FROM dvoroviki_receipt.outbox AS o WHERE o.profile_id = p.profile_id) + " +
                "(SELECT count(*) FROM dvoroviki_receipt.activity_outbox AS ao WHERE ao.profile_id = p.profile_id) " +
                "FROM dvoroviki_receipt.profiles AS p WHERE p.profile_id = @profile_id", connection, transaction))
            {
                command.Parameters.Add(new NpgsqlParameter<Guid>("profile_id", profileId));
                await using NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken)
                    .ConfigureAwait(false);
                if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                    throw ApiException.Forbidden("forbidden");
                long revision = reader.GetInt64(0);
                string json = reader.GetString(1);
                long outbox = reader.GetInt64(2);
                if (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                    throw new InvalidOperationException("Persisted profile id is ambiguous.");
                result = new ProfileStateSnapshot(
                    DeserializeProfile(json, profileId, revision),
                    currentRules,
                    checked((int)outbox));
            }
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return result;
        }

        public async ValueTask<StoreDiagnostics> GetDiagnosticsAsync(CancellationToken cancellationToken)
        {
            ThrowIfDisposed();
            await using NpgsqlConnection connection = await dataSource.OpenConnectionAsync(cancellationToken)
                .ConfigureAwait(false);
            await using NpgsqlTransaction transaction = await connection.BeginTransactionAsync(
                IsolationLevel.ReadCommitted, cancellationToken).ConfigureAwait(false);
            StoreDiagnostics result;
            await using (var command = new NpgsqlCommand(
                "SELECT " +
                "(SELECT count(*) FROM dvoroviki_receipt.tickets), " +
                "(SELECT count(*) FROM dvoroviki_receipt.receipts) + " +
                "(SELECT count(*) FROM dvoroviki_receipt.activity_receipts), " +
                "(SELECT count(*) FROM dvoroviki_receipt.receipts) + " +
                "(SELECT count(*) FROM dvoroviki_receipt.activity_receipts), " +
                "(SELECT count(*) FROM dvoroviki_receipt.outbox) + " +
                "(SELECT count(*) FROM dvoroviki_receipt.activity_outbox)", connection, transaction))
            {
                await using NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken)
                    .ConfigureAwait(false);
                if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                    throw new InvalidOperationException("PostgreSQL diagnostics returned no row.");
                result = new StoreDiagnostics(
                    checked((int)reader.GetInt64(0)),
                    checked((int)reader.GetInt64(1)),
                    checked((int)reader.GetInt64(2)),
                    checked((int)reader.GetInt64(3)));
            }
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return result;
        }

        public async ValueTask<bool> IsReadyAsync(CancellationToken cancellationToken)
        {
            ThrowIfDisposed();
            return await PostgresSchema.IsReadyAsync(dataSource, schemaMarker, cancellationToken)
                .ConfigureAwait(false);
        }

        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref disposed, 1) != 0) return;
            await dataSource.DisposeAsync().ConfigureAwait(false);
        }

        private static async Task<ProfileRecord> LoadProfileForUpdateAsync(
            NpgsqlConnection connection,
            NpgsqlTransaction transaction,
            Guid profileId,
            CancellationToken cancellationToken)
        {
            await using var command = new NpgsqlCommand(
                "SELECT revision, state_json " +
                "FROM dvoroviki_receipt.profiles " +
                "WHERE profile_id = @profile_id " +
                "FOR UPDATE", connection, transaction);
            command.Parameters.Add(new NpgsqlParameter<Guid>("profile_id", profileId));
            await using NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken)
                .ConfigureAwait(false);
            if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                throw new InvalidOperationException("Persisted synthetic profile is missing.");
            long revision = reader.GetInt64(0);
            string json = reader.GetString(1);
            if (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                throw new InvalidOperationException("Persisted profile id is ambiguous.");
            return DeserializeProfile(json, profileId, revision);
        }

        private static async Task<bool> HasActiveTicketAsync(
            NpgsqlConnection connection,
            NpgsqlTransaction transaction,
            Guid profileId,
            string kind,
            DateTimeOffset utcNow,
            CancellationToken cancellationToken)
        {
            await using var command = new NpgsqlCommand(
                "SELECT EXISTS (" +
                "SELECT 1 FROM dvoroviki_receipt.tickets " +
                "WHERE profile_id = @profile_id AND kind = @kind " +
                "AND completed_event_id IS NULL AND expires_at > @utc_now)", connection, transaction);
            command.Parameters.Add(new NpgsqlParameter<Guid>("profile_id", profileId));
            command.Parameters.Add(new NpgsqlParameter<string>("kind", kind));
            command.Parameters.Add(new NpgsqlParameter<DateTimeOffset>("utc_now", utcNow));
            object? value = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
            return value is bool result && result;
        }

        private static async Task InsertTicketAsync(
            NpgsqlConnection connection,
            NpgsqlTransaction transaction,
            TicketRecord ticket,
            CancellationToken cancellationToken)
        {
            await using var command = new NpgsqlCommand(
                "INSERT INTO dvoroviki_receipt.tickets (" +
                "ticket_id, profile_id, kind, content_id, content_version, balance_version, day_key, " +
                "issued_at, expires_at, hero_ids, active_hero_index, rules_json, puzzle_json, completed_event_id) " +
                "VALUES (@ticket_id, @profile_id, @kind, @content_id, @content_version, @balance_version, @day_key, " +
                "@issued_at, @expires_at, @hero_ids, @active_hero_index, @rules_json, @puzzle_json, NULL)",
                connection, transaction);
            command.Parameters.Add(new NpgsqlParameter<Guid>("ticket_id", ticket.Id));
            command.Parameters.Add(new NpgsqlParameter<Guid>("profile_id", ticket.ProfileId));
            command.Parameters.Add(new NpgsqlParameter<string>("kind", ticket.Kind));
            command.Parameters.Add(new NpgsqlParameter<string>("content_id", ticket.ContentId));
            command.Parameters.Add(new NpgsqlParameter<string>("content_version", ticket.ContentVersion));
            command.Parameters.Add(new NpgsqlParameter<string>("balance_version", ticket.RulesSnapshot.Version));
            command.Parameters.Add(new NpgsqlParameter<DateOnly>("day_key",
                DateOnly.ParseExact(ticket.DayKey, "yyyy-MM-dd", CultureInfo.InvariantCulture)));
            command.Parameters.Add(new NpgsqlParameter<DateTimeOffset>("issued_at", ticket.IssuedAt));
            command.Parameters.Add(new NpgsqlParameter<DateTimeOffset>("expires_at", ticket.ExpiresAt));
            command.Parameters.Add(new NpgsqlParameter("hero_ids", NpgsqlDbType.Array | NpgsqlDbType.Uuid)
            {
                Value = ticket.HeroIds
            });
            command.Parameters.Add(new NpgsqlParameter<int>("active_hero_index", ticket.ActiveHeroIndex));
            command.Parameters.Add(JsonParameter("rules_json", Serialize(ticket.RulesSnapshot)));
            command.Parameters.Add(JsonParameter("puzzle_json", Serialize(ticket.PuzzleSnapshot)));
            int affected = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            if (affected != 1) throw new InvalidOperationException("PostgreSQL ticket insert affected an unexpected row count.");
        }

        private static async Task<ExistingReceipt?> FindReceiptByEventAsync(
            NpgsqlConnection connection,
            NpgsqlTransaction transaction,
            Guid profileId,
            Guid eventId,
            CancellationToken cancellationToken)
        {
            await using var command = new NpgsqlCommand(
                "SELECT receipt_id, payload_hash, receipt_json " +
                "FROM dvoroviki_receipt.receipts " +
                "WHERE profile_id = @profile_id AND event_id = @event_id", connection, transaction);
            command.Parameters.Add(new NpgsqlParameter<Guid>("profile_id", profileId));
            command.Parameters.Add(new NpgsqlParameter<Guid>("event_id", eventId));
            await using NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken)
                .ConfigureAwait(false);
            if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false)) return null;
            Guid receiptId = reader.GetGuid(0);
            string payloadHash = reader.GetString(1);
            ReceiptRecord receipt = DeserializeReceipt(reader.GetString(2), receiptId, profileId, eventId);
            if (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                throw new InvalidOperationException("Persisted profile event is ambiguous.");
            return new ExistingReceipt(payloadHash, receipt);
        }

        private static async Task<TicketRecord> LoadTicketForUpdateAsync(
            NpgsqlConnection connection,
            NpgsqlTransaction transaction,
            Guid ticketId,
            CancellationToken cancellationToken)
        {
            await using var command = new NpgsqlCommand(
                "SELECT profile_id, kind, content_id, content_version, balance_version, day_key, issued_at, expires_at, " +
                "hero_ids, active_hero_index, rules_json, puzzle_json, completed_event_id " +
                "FROM dvoroviki_receipt.tickets WHERE ticket_id = @ticket_id FOR UPDATE", connection, transaction);
            command.Parameters.Add(new NpgsqlParameter<Guid>("ticket_id", ticketId));
            await using NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken)
                .ConfigureAwait(false);
            if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                throw ApiException.Conflict("authorization_invalid");
            Guid profileId = reader.GetGuid(0);
            string kind = reader.GetString(1);
            string contentId = reader.GetString(2);
            string contentVersion = reader.GetString(3);
            string balanceVersion = reader.GetString(4);
            string dayKey = reader.GetFieldValue<DateOnly>(5).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            DateTimeOffset issuedAt = reader.GetFieldValue<DateTimeOffset>(6);
            DateTimeOffset expiresAt = reader.GetFieldValue<DateTimeOffset>(7);
            Guid[] heroIds = reader.GetFieldValue<Guid[]>(8);
            int activeHeroIndex = reader.GetInt32(9);
            BalanceRulesSnapshot rules = DeserializeRules(reader.GetString(10));
            PuzzleSnapshot puzzle = DeserializePuzzle(reader.GetString(11));
            Guid? completedEventId = reader.IsDBNull(12) ? null : reader.GetGuid(12);
            if (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                throw new InvalidOperationException("Persisted ticket id is ambiguous.");
            if (!string.Equals(balanceVersion, rules.Version, StringComparison.Ordinal))
                throw new InvalidOperationException("Persisted ticket balance version does not match its rules snapshot.");
            return new TicketRecord(ticketId, profileId, kind, contentId, contentVersion, rules, puzzle,
                dayKey, issuedAt, expiresAt, heroIds, activeHeroIndex, completedEventId);
        }

        private static async Task UpdateProfileAsync(
            NpgsqlConnection connection,
            NpgsqlTransaction transaction,
            ProfileRecord profile,
            CancellationToken cancellationToken)
        {
            await using var command = new NpgsqlCommand(
                "UPDATE dvoroviki_receipt.profiles " +
                "SET revision = @revision, state_json = @state_json " +
                "WHERE profile_id = @profile_id", connection, transaction);
            command.Parameters.Add(new NpgsqlParameter<long>("revision", profile.Revision));
            command.Parameters.Add(JsonParameter("state_json", Serialize(ProfileStateDocument.FromDomain(profile))));
            command.Parameters.Add(new NpgsqlParameter<Guid>("profile_id", profile.Id));
            int affected = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            if (affected != 1) throw new InvalidOperationException("PostgreSQL profile update affected an unexpected row count.");
        }

        private static async Task CompleteTicketAsync(
            NpgsqlConnection connection,
            NpgsqlTransaction transaction,
            TicketRecord ticket,
            CancellationToken cancellationToken)
        {
            await using var command = new NpgsqlCommand(
                "UPDATE dvoroviki_receipt.tickets SET completed_event_id = @event_id " +
                "WHERE ticket_id = @ticket_id AND completed_event_id IS NULL", connection, transaction);
            command.Parameters.Add(new NpgsqlParameter<Guid>("event_id",
                ticket.CompletedEventId ?? throw new InvalidOperationException("Completed ticket has no event id.")));
            command.Parameters.Add(new NpgsqlParameter<Guid>("ticket_id", ticket.Id));
            int affected = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            if (affected != 1) throw new InvalidOperationException("PostgreSQL ticket completion affected an unexpected row count.");
        }

        private static async Task InsertReceiptAsync(
            NpgsqlConnection connection,
            NpgsqlTransaction transaction,
            ReceiptRecord receipt,
            Guid ticketId,
            string payloadHash,
            CancellationToken cancellationToken)
        {
            await using var command = new NpgsqlCommand(
                "INSERT INTO dvoroviki_receipt.receipts (" +
                "receipt_id, profile_id, ticket_id, event_id, payload_hash, receipt_json, state_revision) " +
                "VALUES (@receipt_id, @profile_id, @ticket_id, @event_id, @payload_hash, @receipt_json, @state_revision)",
                connection, transaction);
            command.Parameters.Add(new NpgsqlParameter<Guid>("receipt_id", receipt.Id));
            command.Parameters.Add(new NpgsqlParameter<Guid>("profile_id", receipt.ProfileId));
            command.Parameters.Add(new NpgsqlParameter<Guid>("ticket_id", ticketId));
            command.Parameters.Add(new NpgsqlParameter<Guid>("event_id", receipt.EventId));
            command.Parameters.Add(new NpgsqlParameter<string>("payload_hash", payloadHash));
            command.Parameters.Add(JsonParameter("receipt_json", Serialize(ReceiptDocument.FromDomain(receipt))));
            command.Parameters.Add(new NpgsqlParameter<long>("state_revision", receipt.StateRevision));
            int affected = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            if (affected != 1) throw new InvalidOperationException("PostgreSQL receipt insert affected an unexpected row count.");
        }

        private static async Task InsertOutboxAsync(
            NpgsqlConnection connection,
            NpgsqlTransaction transaction,
            Guid receiptId,
            Guid profileId,
            DateTimeOffset createdAt,
            CancellationToken cancellationToken)
        {
            await using var command = new NpgsqlCommand(
                "INSERT INTO dvoroviki_receipt.outbox (receipt_id, profile_id, created_at) " +
                "VALUES (@receipt_id, @profile_id, @created_at)", connection, transaction);
            command.Parameters.Add(new NpgsqlParameter<Guid>("receipt_id", receiptId));
            command.Parameters.Add(new NpgsqlParameter<Guid>("profile_id", profileId));
            command.Parameters.Add(new NpgsqlParameter<DateTimeOffset>("created_at", createdAt));
            int affected = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            if (affected != 1) throw new InvalidOperationException("PostgreSQL outbox insert affected an unexpected row count.");
        }

        private static NpgsqlParameter JsonParameter(string name, string value) =>
            new NpgsqlParameter(name, NpgsqlDbType.Jsonb) { Value = value };

        private static string Serialize<T>(T value) => JsonSerializer.Serialize(value, JsonOptions);

        private static ProfileRecord DeserializeProfile(string json, Guid profileId, long revision)
        {
            try
            {
                ProfileStateDocument document = JsonSerializer.Deserialize<ProfileStateDocument>(json, JsonOptions)
                    ?? throw new InvalidOperationException();
                return document.ToDomain(profileId, revision);
            }
            catch
            {
                throw new InvalidOperationException("Persisted profile state is invalid.");
            }
        }

        private static BalanceRulesSnapshot DeserializeRules(string json)
        {
            try
            {
                BalanceRulesSnapshot snapshot = JsonSerializer.Deserialize<BalanceRulesSnapshot>(json, JsonOptions)
                    ?? throw new InvalidOperationException();
                snapshot.ToDomain();
                return snapshot;
            }
            catch
            {
                throw new InvalidOperationException("Persisted balance rules snapshot is invalid.");
            }
        }

        private static PuzzleSnapshot DeserializePuzzle(string json)
        {
            try
            {
                PuzzleSnapshot snapshot = JsonSerializer.Deserialize<PuzzleSnapshot>(json, JsonOptions)
                    ?? throw new InvalidOperationException();
                snapshot.ToDomain();
                return snapshot;
            }
            catch
            {
                throw new InvalidOperationException("Persisted puzzle snapshot is invalid.");
            }
        }

        private static ReceiptRecord DeserializeReceipt(
            string json,
            Guid receiptId,
            Guid profileId,
            Guid eventId)
        {
            try
            {
                ReceiptDocument document = JsonSerializer.Deserialize<ReceiptDocument>(json, JsonOptions)
                    ?? throw new InvalidOperationException();
                ReceiptRecord receipt = document.ToDomain();
                if (receipt.Id != receiptId || receipt.ProfileId != profileId || receipt.EventId != eventId)
                    throw new InvalidOperationException();
                return receipt;
            }
            catch
            {
                throw new InvalidOperationException("Persisted receipt is invalid.");
            }
        }

        private void ThrowIfDisposed()
        {
            if (Volatile.Read(ref disposed) != 0)
                throw new ObjectDisposedException(nameof(PostgresReceiptStore));
        }

        private static void RequireScope(Guid scope, Guid profileId)
        {
            RequireKnownScope(scope);
            if (scope != profileId) throw ApiException.Forbidden("forbidden");
        }

        private static void RequireKnownScope(Guid scope)
        {
            if (!SyntheticProfiles.Contains(scope)) throw ApiException.Forbidden("test_profile_required");
        }

        private static string DayKey(DateTimeOffset value) =>
            value.UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        private sealed class ExistingReceipt
        {
            internal ExistingReceipt(string payloadHash, ReceiptRecord receipt)
            {
                PayloadHash = payloadHash;
                Receipt = receipt;
            }

            internal string PayloadHash { get; }
            internal ReceiptRecord Receipt { get; }
        }

        private sealed class HeroDeltaDocument
        {
            [JsonConstructor]
            public HeroDeltaDocument(Guid heroId, long xpDelta, long totalXp, int level)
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

            internal static HeroDeltaDocument FromDomain(HeroDeltaResponse value) =>
                new HeroDeltaDocument(value.HeroId, value.XpDelta, value.TotalXp, value.Level);

            internal HeroDeltaResponse ToDomain()
            {
                if (HeroId == Guid.Empty || XpDelta < 0 || TotalXp < 0 || Level < 1)
                    throw new InvalidOperationException();
                return new HeroDeltaResponse(HeroId, XpDelta, TotalXp, Level);
            }
        }

        private sealed class ReceiptDocument
        {
            private readonly HeroDeltaDocument[] heroDeltas;
            private readonly string[] reasons;

            [JsonConstructor]
            public ReceiptDocument(
                Guid receiptId,
                Guid profileId,
                Guid eventId,
                long xpDelta,
                long sparksDelta,
                HeroDeltaDocument[] heroDeltas,
                string[] reasons,
                string balanceVersion,
                string contentVersion,
                string dayKey,
                long stateRevision)
            {
                ReceiptId = receiptId;
                ProfileId = profileId;
                EventId = eventId;
                XpDelta = xpDelta;
                SparksDelta = sparksDelta;
                this.heroDeltas = heroDeltas == null
                    ? throw new ArgumentNullException(nameof(heroDeltas))
                    : (HeroDeltaDocument[])heroDeltas.Clone();
                this.reasons = reasons == null
                    ? throw new ArgumentNullException(nameof(reasons))
                    : (string[])reasons.Clone();
                BalanceVersion = balanceVersion;
                ContentVersion = contentVersion;
                DayKey = dayKey;
                StateRevision = stateRevision;
            }

            [JsonPropertyName("receipt_id")] public Guid ReceiptId { get; }
            [JsonPropertyName("profile_id")] public Guid ProfileId { get; }
            [JsonPropertyName("event_id")] public Guid EventId { get; }
            [JsonPropertyName("xp_delta")] public long XpDelta { get; }
            [JsonPropertyName("sparks_delta")] public long SparksDelta { get; }
            [JsonPropertyName("hero_deltas")] public HeroDeltaDocument[] HeroDeltas =>
                (HeroDeltaDocument[])heroDeltas.Clone();
            [JsonPropertyName("reasons")] public string[] Reasons => (string[])reasons.Clone();
            [JsonPropertyName("balance_version")] public string BalanceVersion { get; }
            [JsonPropertyName("content_version")] public string ContentVersion { get; }
            [JsonPropertyName("day_key")] public string DayKey { get; }
            [JsonPropertyName("state_revision")] public long StateRevision { get; }

            internal static ReceiptDocument FromDomain(ReceiptRecord value)
            {
                var deltas = new HeroDeltaDocument[value.HeroDeltas.Length];
                for (int index = 0; index < deltas.Length; index++)
                    deltas[index] = HeroDeltaDocument.FromDomain(value.HeroDeltas[index]);
                return new ReceiptDocument(
                    value.Id,
                    value.ProfileId,
                    value.EventId,
                    value.XpDelta,
                    value.SparksDelta,
                    deltas,
                    value.Reasons,
                    value.BalanceVersion,
                    value.ContentVersion,
                    value.DayKey,
                    value.StateRevision);
            }

            internal ReceiptRecord ToDomain()
            {
                var deltas = new HeroDeltaResponse[heroDeltas.Length];
                for (int index = 0; index < deltas.Length; index++) deltas[index] = heroDeltas[index].ToDomain();
                if (reasons.Length == 0)
                    throw new InvalidOperationException();
                foreach (string reason in reasons)
                    if (string.IsNullOrWhiteSpace(reason)) throw new InvalidOperationException();
                return new ReceiptRecord(
                    ReceiptId,
                    ProfileId,
                    EventId,
                    XpDelta,
                    SparksDelta,
                    deltas,
                    reasons,
                    BalanceVersion,
                    ContentVersion,
                    DayKey,
                    StateRevision);
            }
        }
    }
}
