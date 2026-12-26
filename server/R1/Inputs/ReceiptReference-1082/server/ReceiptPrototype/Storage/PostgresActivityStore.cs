using System;
using System.Collections.Generic;
using System.Data;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Npgsql;
using NpgsqlTypes;

namespace Dvoroviki.ReceiptPrototype
{
    internal sealed partial class PostgresReceiptStore
    {
        private readonly ActivityReceiptService activityService = new ActivityReceiptService();

        public async ValueTask<ActivityLeaseRecord> CreateActivityLeaseAsync(
            Guid scope, ActivityStartInput input, CancellationToken cancellationToken)
        {
            ThrowIfDisposed();
            if (input == null) throw new ArgumentNullException(nameof(input));
            RequireScope(scope, input.ProfileId);
            activityService.ValidateStart(input);
            await using NpgsqlConnection connection = await dataSource.OpenConnectionAsync(cancellationToken)
                .ConfigureAwait(false);
            await using NpgsqlTransaction transaction = await connection.BeginTransactionAsync(
                IsolationLevel.ReadCommitted, cancellationToken).ConfigureAwait(false);
            ProfileRecord profile = await LoadProfileForUpdateAsync(connection, transaction,
                input.ProfileId, cancellationToken).ConfigureAwait(false);
            DateTimeOffset now = clock.UtcNow.ToUniversalTime();
            await ReleaseExpiredActivitySlotsAsync(connection, transaction, input.ProfileId,
                input.DeviceId, now, cancellationToken).ConfigureAwait(false);
            await LockActivityDeviceAsync(connection, transaction, input.DeviceId,
                cancellationToken).ConfigureAwait(false);
            if (await HasActiveActivityLeaseAsync(connection, transaction, input.ProfileId,
                input.DeviceId, cancellationToken).ConfigureAwait(false))
                throw ApiException.Conflict("active_lease");
            if (profile.Revision != input.Revision) throw ApiException.Conflict("revision_conflict");
            var heroes = new Guid[profile.Heroes.Length];
            for (int index = 0; index < heroes.Length; index++) heroes[index] = profile.Heroes[index].Id;
            var lease = new ActivityLeaseRecord(Guid.NewGuid(), profile.Id, input.DeviceId,
                input.RegionId, profile.Revision, now, now.AddHours(24), heroes,
                profile.ActiveHeroIndex, BalanceRulesSnapshot.FromDomain(currentRules));
            try
            {
                await InsertActivityLeaseAsync(connection, transaction, lease, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (PostgresException error) when (error.SqlState == "23505")
            {
                throw ApiException.Conflict("active_lease");
            }
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return lease;
        }

        public async ValueTask<ActivityReceiptRecord> FinishActivityAsync(
            Guid scope, ActivityFinishInput input, CancellationToken cancellationToken)
        {
            ThrowIfDisposed();
            if (input == null) throw new ArgumentNullException(nameof(input));
            RequireScope(scope, input.ProfileId);
            await using NpgsqlConnection connection = await dataSource.OpenConnectionAsync(cancellationToken)
                .ConfigureAwait(false);
            await using NpgsqlTransaction transaction = await connection.BeginTransactionAsync(
                IsolationLevel.ReadCommitted, cancellationToken).ConfigureAwait(false);
            ProfileRecord current = await LoadProfileForUpdateAsync(connection, transaction,
                input.ProfileId, cancellationToken).ConfigureAwait(false);
            await LockActivityDeviceAsync(connection, transaction, input.DeviceId,
                cancellationToken).ConfigureAwait(false);
            if (await FindReceiptByEventAsync(connection, transaction, input.ProfileId,
                input.EventId, cancellationToken).ConfigureAwait(false) != null)
                throw ApiException.Conflict("duplicate_payload");
            (string hash, ActivityReceiptRecord receipt)? existing =
                await FindActivityReceiptByEventAsync(connection, transaction, input.ProfileId,
                    input.EventId, cancellationToken).ConfigureAwait(false);
            if (existing.HasValue)
            {
                if (existing.Value.hash != input.PayloadHash)
                    throw ApiException.Conflict("duplicate_payload");
                await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
                return existing.Value.receipt;
            }
            ActivityLeaseRecord lease = await LoadActivityLeaseForUpdateAsync(connection,
                transaction, input.LeaseId, cancellationToken).ConfigureAwait(false);
            ActivityStateDocument state = await LoadActivityStateAsync(connection,
                transaction, input.ProfileId, cancellationToken).ConfigureAwait(false);
            ActivityIntervalRecord[] historical = await LoadActivityHistoryAsync(connection,
                transaction, cancellationToken).ConfigureAwait(false);
            DateTimeOffset now = clock.UtcNow.ToUniversalTime();
            ActivityMutation mutation = activityService.Evaluate(current, state, lease,
                input, Guid.NewGuid(), now, historical);
            await UpdateActivityProfileAsync(connection, transaction, mutation.Profile,
                mutation.State, cancellationToken).ConfigureAwait(false);
            await CompleteActivityLeaseAsync(connection, transaction, mutation.Lease,
                cancellationToken).ConfigureAwait(false);
            await InsertActivityReceiptAsync(connection, transaction, mutation.Receipt,
                input.PayloadHash, cancellationToken).ConfigureAwait(false);
            await InsertActivityOutboxAsync(connection, transaction, mutation.Receipt,
                now, cancellationToken).ConfigureAwait(false);
            processFaults.TerminateBeforeCommitIfMatched(input.EventId);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return mutation.Receipt;
        }

        private static async Task LockActivityDeviceAsync(NpgsqlConnection connection,
            NpgsqlTransaction transaction, Guid deviceId, CancellationToken cancellationToken)
        {
            await using var command = new NpgsqlCommand(
                "SELECT pg_advisory_xact_lock(CAST(hashtext(CAST(@device_id AS text)) AS bigint))",
                connection, transaction);
            command.Parameters.Add(new NpgsqlParameter<Guid>("device_id", deviceId));
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        private static async Task ReleaseExpiredActivitySlotsAsync(NpgsqlConnection connection,
            NpgsqlTransaction transaction, Guid profileId, Guid deviceId,
            DateTimeOffset now, CancellationToken cancellationToken)
        {
            await using var command = new NpgsqlCommand(
                "UPDATE dvoroviki_receipt.activity_leases SET active_slot = NULL " +
                "WHERE active_slot = 1 AND expires_at <= @now " +
                "AND (profile_id = @profile_id OR device_id = @device_id)", connection, transaction);
            command.Parameters.Add(new NpgsqlParameter<DateTimeOffset>("now", now));
            command.Parameters.Add(new NpgsqlParameter<Guid>("profile_id", profileId));
            command.Parameters.Add(new NpgsqlParameter<Guid>("device_id", deviceId));
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        private static async Task<bool> HasActiveActivityLeaseAsync(NpgsqlConnection connection,
            NpgsqlTransaction transaction, Guid profileId, Guid deviceId,
            CancellationToken cancellationToken)
        {
            await using var command = new NpgsqlCommand(
                "SELECT EXISTS (SELECT 1 FROM dvoroviki_receipt.activity_leases " +
                "WHERE active_slot = 1 AND (profile_id = @profile_id OR device_id = @device_id))",
                connection, transaction);
            command.Parameters.Add(new NpgsqlParameter<Guid>("profile_id", profileId));
            command.Parameters.Add(new NpgsqlParameter<Guid>("device_id", deviceId));
            return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is true;
        }

        private static async Task InsertActivityLeaseAsync(NpgsqlConnection connection,
            NpgsqlTransaction transaction, ActivityLeaseRecord lease,
            CancellationToken cancellationToken)
        {
            await using var command = new NpgsqlCommand(
                "INSERT INTO dvoroviki_receipt.activity_leases " +
                "(lease_id,profile_id,device_id,region_id,profile_revision,issued_at,expires_at," +
                "hero_ids,active_hero_index,rules_json,active_slot,completed_event_id) " +
                "VALUES (@lease_id,@profile_id,@device_id,@region_id,@profile_revision,@issued_at," +
                "@expires_at,@hero_ids,@active_hero_index,@rules_json,1,NULL)", connection, transaction);
            command.Parameters.Add(new NpgsqlParameter<Guid>("lease_id", lease.Id));
            command.Parameters.Add(new NpgsqlParameter<Guid>("profile_id", lease.ProfileId));
            command.Parameters.Add(new NpgsqlParameter<Guid>("device_id", lease.DeviceId));
            command.Parameters.Add(new NpgsqlParameter<string>("region_id", lease.RegionId));
            command.Parameters.Add(new NpgsqlParameter<long>("profile_revision", lease.ProfileRevision));
            command.Parameters.Add(new NpgsqlParameter<DateTimeOffset>("issued_at", lease.IssuedAt));
            command.Parameters.Add(new NpgsqlParameter<DateTimeOffset>("expires_at", lease.ExpiresAt));
            command.Parameters.Add(new NpgsqlParameter("hero_ids", NpgsqlDbType.Array | NpgsqlDbType.Uuid)
            { Value = lease.HeroIds });
            command.Parameters.Add(new NpgsqlParameter<int>("active_hero_index", lease.ActiveHeroIndex));
            command.Parameters.Add(JsonParameter("rules_json", Serialize(lease.RulesSnapshot)));
            if (await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) != 1)
                throw new InvalidOperationException("Activity lease insert affected an unexpected row count.");
        }

        private static async Task<ActivityLeaseRecord> LoadActivityLeaseForUpdateAsync(
            NpgsqlConnection connection, NpgsqlTransaction transaction, Guid leaseId,
            CancellationToken cancellationToken)
        {
            await using var command = new NpgsqlCommand(
                "SELECT profile_id,device_id,region_id,profile_revision,issued_at,expires_at," +
                "hero_ids,active_hero_index,rules_json,completed_event_id " +
                "FROM dvoroviki_receipt.activity_leases WHERE lease_id=@lease_id FOR UPDATE",
                connection, transaction);
            command.Parameters.Add(new NpgsqlParameter<Guid>("lease_id", leaseId));
            await using NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken)
                .ConfigureAwait(false);
            if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                throw ApiException.Conflict("authorization_invalid");
            var lease = new ActivityLeaseRecord(leaseId, reader.GetGuid(0), reader.GetGuid(1),
                reader.GetString(2), reader.GetInt64(3), reader.GetFieldValue<DateTimeOffset>(4),
                reader.GetFieldValue<DateTimeOffset>(5), reader.GetFieldValue<Guid[]>(6),
                reader.GetInt32(7), DeserializeRules(reader.GetString(8)),
                reader.IsDBNull(9) ? null : reader.GetGuid(9));
            if (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                throw new InvalidOperationException("Persisted activity lease id is ambiguous.");
            return lease;
        }

        private static async Task<bool> HasActivityEventAsync(NpgsqlConnection connection,
            NpgsqlTransaction transaction, Guid profileId, Guid eventId,
            CancellationToken cancellationToken)
        {
            await using var command = new NpgsqlCommand(
                "SELECT EXISTS (SELECT 1 FROM dvoroviki_receipt.activity_receipts " +
                "WHERE profile_id=@profile_id AND event_id=@event_id)", connection, transaction);
            command.Parameters.Add(new NpgsqlParameter<Guid>("profile_id", profileId));
            command.Parameters.Add(new NpgsqlParameter<Guid>("event_id", eventId));
            return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is true;
        }

        private static async Task<(string hash, ActivityReceiptRecord receipt)?>
            FindActivityReceiptByEventAsync(NpgsqlConnection connection,
                NpgsqlTransaction transaction, Guid profileId, Guid eventId,
                CancellationToken cancellationToken)
        {
            await using var command = new NpgsqlCommand(
                "SELECT receipt_id,payload_hash,receipt_json " +
                "FROM dvoroviki_receipt.activity_receipts " +
                "WHERE profile_id=@profile_id AND event_id=@event_id", connection, transaction);
            command.Parameters.Add(new NpgsqlParameter<Guid>("profile_id", profileId));
            command.Parameters.Add(new NpgsqlParameter<Guid>("event_id", eventId));
            await using NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken)
                .ConfigureAwait(false);
            if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false)) return null;
            Guid receiptId = reader.GetGuid(0);
            string hash = reader.GetString(1);
            ActivityReceiptRecord receipt = DeserializeActivityReceipt(reader.GetString(2),
                receiptId, profileId, eventId);
            if (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                throw new InvalidOperationException("Persisted activity event is ambiguous.");
            return (hash, receipt);
        }

        private static ActivityReceiptRecord DeserializeActivityReceipt(string json,
            Guid receiptId, Guid profileId, Guid eventId)
        {
            try
            {
                ActivityReceiptRecord receipt = JsonSerializer.Deserialize<ActivityReceiptRecord>(
                    json, JsonOptions) ?? throw new InvalidOperationException();
                if (receipt.ReceiptId != receiptId || receipt.ProfileId != profileId ||
                    receipt.EventId != eventId)
                    throw new InvalidOperationException();
                return receipt;
            }
            catch { throw new InvalidOperationException("Persisted activity receipt is invalid."); }
        }

        private static async Task<ActivityStateDocument> LoadActivityStateAsync(
            NpgsqlConnection connection, NpgsqlTransaction transaction, Guid profileId,
            CancellationToken cancellationToken)
        {
            await using var command = new NpgsqlCommand(
                "SELECT activity_json FROM dvoroviki_receipt.profiles WHERE profile_id=@profile_id",
                connection, transaction);
            command.Parameters.Add(new NpgsqlParameter<Guid>("profile_id", profileId));
            object? value = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
            if (value is not string json)
                throw new InvalidOperationException("Persisted activity state is missing.");
            try
            {
                ActivityStateDocument state = JsonSerializer.Deserialize<ActivityStateDocument>(
                    json, JsonOptions) ?? throw new InvalidOperationException();
                state.Validate();
                foreach (ActivityIntervalRecord interval in state.Intervals)
                    if (interval.ProfileId != profileId) throw new InvalidOperationException();
                return state;
            }
            catch { throw new InvalidOperationException("Persisted activity state is invalid."); }
        }

        private static async Task<ActivityIntervalRecord[]> LoadActivityHistoryAsync(
            NpgsqlConnection connection, NpgsqlTransaction transaction,
            CancellationToken cancellationToken)
        {
            var intervals = new List<ActivityIntervalRecord>();
            foreach (Guid profile in new[] { SyntheticProfiles.ProfileA, SyntheticProfiles.ProfileB })
            {
                ActivityStateDocument state = await LoadActivityStateAsync(connection, transaction,
                    profile, cancellationToken).ConfigureAwait(false);
                intervals.AddRange(state.Intervals);
            }
            return intervals.ToArray();
        }

        private static async Task UpdateActivityProfileAsync(NpgsqlConnection connection,
            NpgsqlTransaction transaction, ProfileRecord profile, ActivityStateDocument state,
            CancellationToken cancellationToken)
        {
            await using var command = new NpgsqlCommand(
                "UPDATE dvoroviki_receipt.profiles " +
                "SET revision=@revision,state_json=@state_json,activity_json=@activity_json " +
                "WHERE profile_id=@profile_id", connection, transaction);
            command.Parameters.Add(new NpgsqlParameter<long>("revision", profile.Revision));
            command.Parameters.Add(JsonParameter("state_json", Serialize(ProfileStateDocument.FromDomain(profile))));
            command.Parameters.Add(JsonParameter("activity_json", Serialize(state)));
            command.Parameters.Add(new NpgsqlParameter<Guid>("profile_id", profile.Id));
            if (await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) != 1)
                throw new InvalidOperationException("Activity profile update affected an unexpected row count.");
        }

        private static async Task CompleteActivityLeaseAsync(NpgsqlConnection connection,
            NpgsqlTransaction transaction, ActivityLeaseRecord lease,
            CancellationToken cancellationToken)
        {
            await using var command = new NpgsqlCommand(
                "UPDATE dvoroviki_receipt.activity_leases " +
                "SET completed_event_id=@event_id,active_slot=NULL " +
                "WHERE lease_id=@lease_id AND completed_event_id IS NULL", connection, transaction);
            command.Parameters.Add(new NpgsqlParameter<Guid>("event_id", lease.CompletedEventId
                ?? throw new InvalidOperationException("Completed activity lease has no event id.")));
            command.Parameters.Add(new NpgsqlParameter<Guid>("lease_id", lease.Id));
            if (await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) != 1)
                throw new InvalidOperationException("Activity lease completion affected an unexpected row count.");
        }

        private static async Task InsertActivityReceiptAsync(NpgsqlConnection connection,
            NpgsqlTransaction transaction, ActivityReceiptRecord receipt, string payloadHash,
            CancellationToken cancellationToken)
        {
            await using var command = new NpgsqlCommand(
                "INSERT INTO dvoroviki_receipt.activity_receipts " +
                "(receipt_id,profile_id,lease_id,event_id,payload_hash,receipt_json,state_revision) " +
                "VALUES (@receipt_id,@profile_id,@lease_id,@event_id,@payload_hash,@receipt_json,@state_revision)",
                connection, transaction);
            command.Parameters.Add(new NpgsqlParameter<Guid>("receipt_id", receipt.ReceiptId));
            command.Parameters.Add(new NpgsqlParameter<Guid>("profile_id", receipt.ProfileId));
            command.Parameters.Add(new NpgsqlParameter<Guid>("lease_id", receipt.LeaseId));
            command.Parameters.Add(new NpgsqlParameter<Guid>("event_id", receipt.EventId));
            command.Parameters.Add(new NpgsqlParameter<string>("payload_hash", payloadHash));
            command.Parameters.Add(JsonParameter("receipt_json", Serialize(receipt)));
            command.Parameters.Add(new NpgsqlParameter<long>("state_revision", receipt.StateRevision));
            if (await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) != 1)
                throw new InvalidOperationException("Activity receipt insert affected an unexpected row count.");
        }

        private static async Task InsertActivityOutboxAsync(NpgsqlConnection connection,
            NpgsqlTransaction transaction, ActivityReceiptRecord receipt, DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            await using var command = new NpgsqlCommand(
                "INSERT INTO dvoroviki_receipt.activity_outbox (receipt_id,profile_id,created_at) " +
                "VALUES (@receipt_id,@profile_id,@created_at)", connection, transaction);
            command.Parameters.Add(new NpgsqlParameter<Guid>("receipt_id", receipt.ReceiptId));
            command.Parameters.Add(new NpgsqlParameter<Guid>("profile_id", receipt.ProfileId));
            command.Parameters.Add(new NpgsqlParameter<DateTimeOffset>("created_at", now));
            if (await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) != 1)
                throw new InvalidOperationException("Activity outbox insert affected an unexpected row count.");
        }
    }
}
