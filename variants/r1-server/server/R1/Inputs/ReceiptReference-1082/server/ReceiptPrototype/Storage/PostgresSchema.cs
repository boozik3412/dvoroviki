using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Npgsql;
using NpgsqlTypes;

namespace Dvoroviki.ReceiptPrototype
{
    public static class PostgresSchema
    {
        private const int CurrentVersion = 2;
        private const long SchemaAdvisoryLockKey = 49222237011001L;
        private static readonly string[] ExpectedRelationsV1 =
        {
            "outbox:r",
            "profiles:r",
            "receipts:r",
            "schema_version:r",
            "tickets:r"
        };
        private static readonly string[] ExpectedRelationsV2 =
        {
            "activity_leases:r",
            "activity_outbox:r",
            "activity_receipts:r",
            "outbox:r",
            "profiles:r",
            "receipts:r",
            "schema_version:r",
            "tickets:r"
        };
        private static readonly string ExpectedCatalogSignatureV1 = BuildExpectedCatalogSignature();
        private static readonly string ExpectedCatalogSignatureV2 = BuildExpectedCatalogSignatureV2();

        public static async Task ApplyAsync(
            NpgsqlDataSource dataSource,
            Guid fixtureMarker,
            CancellationToken cancellationToken)
        {
            if (dataSource == null) throw new ArgumentNullException(nameof(dataSource));
            if (fixtureMarker == Guid.Empty) throw new ArgumentOutOfRangeException(nameof(fixtureMarker));

            await using NpgsqlConnection connection = await dataSource.OpenConnectionAsync(cancellationToken)
                .ConfigureAwait(false);
            await using NpgsqlTransaction transaction = await connection.BeginTransactionAsync(
                IsolationLevel.ReadCommitted, cancellationToken).ConfigureAwait(false);
            await AcquireSchemaLockAsync(connection, transaction, cancellationToken).ConfigureAwait(false);

            SchemaShape shape = await ReadSchemaShapeAsync(connection, transaction, cancellationToken)
                .ConfigureAwait(false);
            if (!shape.SchemaExists)
            {
                if (shape.Relations.Length != 0)
                    throw new InvalidOperationException("PostgreSQL receipt schema is partial or unknown.");
                await ExecuteAsync(connection, transaction, LoadInitialSql(), cancellationToken).ConfigureAwait(false);
                await InsertMetadataAsync(connection, transaction, fixtureMarker, 1, cancellationToken)
                    .ConfigureAwait(false);
                shape = await ReadSchemaShapeAsync(connection, transaction, cancellationToken)
                    .ConfigureAwait(false);
            }
            if (shape.Relations.SequenceEqual(ExpectedRelationsV1, StringComparer.Ordinal))
            {
                await ValidateCatalogAsync(connection, transaction, ExpectedCatalogSignatureV1,
                    cancellationToken).ConfigureAwait(false);
                SchemaMetadata original = await ReadMetadataAsync(connection, transaction,
                    cancellationToken).ConfigureAwait(false);
                if (original.Version != 1 || original.FixtureMarker != fixtureMarker)
                    throw new InvalidOperationException("PostgreSQL receipt v1 marker/version mismatch.");
                await ExecuteAsync(connection, transaction, LoadActivitySql(), cancellationToken)
                    .ConfigureAwait(false);
                await UpdateVersionAsync(connection, transaction, cancellationToken)
                    .ConfigureAwait(false);
            }
            else if (!shape.Relations.SequenceEqual(ExpectedRelationsV2, StringComparer.Ordinal))
                throw new InvalidOperationException("PostgreSQL receipt schema is partial or unknown.");

            await ValidateCatalogAsync(connection, transaction, ExpectedCatalogSignatureV2,
                cancellationToken).ConfigureAwait(false);
            SchemaMetadata metadata = await ReadMetadataAsync(connection, transaction, cancellationToken)
                .ConfigureAwait(false);
            if (metadata.Version != CurrentVersion)
                throw new InvalidOperationException("PostgreSQL receipt schema version mismatch.");
            if (metadata.FixtureMarker != fixtureMarker)
                throw new InvalidOperationException("PostgreSQL receipt fixture marker mismatch.");

            await SeedProfilesAsync(connection, transaction, cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }

        public static async ValueTask<bool> IsReadyAsync(
            NpgsqlDataSource dataSource,
            Guid fixtureMarker,
            CancellationToken cancellationToken)
        {
            if (dataSource == null) throw new ArgumentNullException(nameof(dataSource));
            if (fixtureMarker == Guid.Empty) throw new ArgumentOutOfRangeException(nameof(fixtureMarker));
            try
            {
                await using NpgsqlConnection connection = await dataSource.OpenConnectionAsync(cancellationToken)
                    .ConfigureAwait(false);
                await using NpgsqlTransaction transaction = await connection.BeginTransactionAsync(
                    IsolationLevel.ReadCommitted, cancellationToken).ConfigureAwait(false);
                SchemaShape shape = await ReadSchemaShapeAsync(connection, transaction, cancellationToken)
                    .ConfigureAwait(false);
                if (!shape.SchemaExists ||
                    !shape.Relations.SequenceEqual(ExpectedRelationsV2, StringComparer.Ordinal))
                    return false;
                await ValidateCatalogAsync(connection, transaction, ExpectedCatalogSignatureV2,
                    cancellationToken).ConfigureAwait(false);
                SchemaMetadata metadata = await ReadMetadataAsync(connection, transaction, cancellationToken)
                    .ConfigureAwait(false);
                bool ready = metadata.Version == CurrentVersion && metadata.FixtureMarker == fixtureMarker;
                await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
                return ready;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch
            {
                return false;
            }
        }

        private static async Task AcquireSchemaLockAsync(
            NpgsqlConnection connection,
            NpgsqlTransaction transaction,
            CancellationToken cancellationToken)
        {
            await using var command = new NpgsqlCommand(
                "SELECT pg_advisory_xact_lock(@lock_key)", connection, transaction);
            command.Parameters.Add(new NpgsqlParameter<long>("lock_key", SchemaAdvisoryLockKey));
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        private static async Task<SchemaShape> ReadSchemaShapeAsync(
            NpgsqlConnection connection,
            NpgsqlTransaction transaction,
            CancellationToken cancellationToken)
        {
            bool schemaExists;
            await using (var schemaCommand = new NpgsqlCommand(
                "SELECT to_regnamespace(@schema_name) IS NOT NULL", connection, transaction))
            {
                schemaCommand.Parameters.Add(new NpgsqlParameter<string>("schema_name", "dvoroviki_receipt"));
                object? value = await schemaCommand.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
                schemaExists = value is bool exists && exists;
            }

            var relations = new List<string>();
            await using (var relationCommand = new NpgsqlCommand(
                "SELECT c.relname, c.relkind::text " +
                "FROM pg_catalog.pg_class AS c " +
                "JOIN pg_catalog.pg_namespace AS n ON n.oid = c.relnamespace " +
                "WHERE n.nspname = @schema_name AND c.relkind IN ('r', 'p', 'v', 'm', 'S', 'f') " +
                "ORDER BY c.relname", connection, transaction))
            {
                relationCommand.Parameters.Add(new NpgsqlParameter<string>("schema_name", "dvoroviki_receipt"));
                await using NpgsqlDataReader reader = await relationCommand.ExecuteReaderAsync(cancellationToken)
                    .ConfigureAwait(false);
                while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                    relations.Add(reader.GetString(0) + ":" + reader.GetString(1));
            }
            return new SchemaShape(schemaExists, relations.ToArray());
        }

        private static async Task<SchemaMetadata> ReadMetadataAsync(
            NpgsqlConnection connection,
            NpgsqlTransaction transaction,
            CancellationToken cancellationToken)
        {
            await using var command = new NpgsqlCommand(
                "SELECT version, fixture_marker " +
                "FROM dvoroviki_receipt.schema_version WHERE singleton = TRUE", connection, transaction);
            await using NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                throw new InvalidOperationException("PostgreSQL receipt schema metadata row is missing.");
            int version = reader.GetInt32(0);
            Guid marker = reader.GetGuid(1);
            if (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                throw new InvalidOperationException("PostgreSQL receipt schema metadata is ambiguous.");
            return new SchemaMetadata(version, marker);
        }

        private static async Task ValidateCatalogAsync(
            NpgsqlConnection connection,
            NpgsqlTransaction transaction,
            string expectedSignature,
            CancellationToken cancellationToken)
        {
            string actual = await ReadCatalogSignatureAsync(connection, transaction, cancellationToken)
                .ConfigureAwait(false);
            if (!string.Equals(expectedSignature, actual, StringComparison.Ordinal))
                throw new InvalidOperationException("PostgreSQL receipt schema fingerprint mismatch.");
        }

        private static async Task<string> ReadCatalogSignatureAsync(
            NpgsqlConnection connection,
            NpgsqlTransaction transaction,
            CancellationToken cancellationToken)
        {
            var lines = new List<string>();
            await using (var relationCommand = new NpgsqlCommand(
                "SELECT c.relname, c.relkind::text, c.relpersistence::text " +
                "FROM pg_catalog.pg_class AS c " +
                "JOIN pg_catalog.pg_namespace AS n ON n.oid = c.relnamespace " +
                "WHERE n.nspname = @schema_name AND c.relkind IN ('r', 'p', 'v', 'm', 'S', 'f') " +
                "ORDER BY c.relname", connection, transaction))
            {
                relationCommand.Parameters.Add(new NpgsqlParameter<string>("schema_name", "dvoroviki_receipt"));
                await using NpgsqlDataReader reader = await relationCommand.ExecuteReaderAsync(cancellationToken)
                    .ConfigureAwait(false);
                while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                    lines.Add(RelationLine(reader.GetString(0), reader.GetString(1), reader.GetString(2)));
            }

            await using (var columnCommand = new NpgsqlCommand(
                "SELECT c.relname, a.attnum, a.attname, " +
                "pg_catalog.format_type(a.atttypid, a.atttypmod), a.attnotnull, " +
                "COALESCE(pg_catalog.pg_get_expr(d.adbin, d.adrelid, false), ''), " +
                "a.attidentity::text, a.attgenerated::text " +
                "FROM pg_catalog.pg_class AS c " +
                "JOIN pg_catalog.pg_namespace AS n ON n.oid = c.relnamespace " +
                "JOIN pg_catalog.pg_attribute AS a ON a.attrelid = c.oid " +
                "LEFT JOIN pg_catalog.pg_attrdef AS d ON d.adrelid = c.oid AND d.adnum = a.attnum " +
                "WHERE n.nspname = @schema_name AND c.relkind = 'r' " +
                "AND a.attnum > 0 AND NOT a.attisdropped " +
                "ORDER BY c.relname, a.attnum", connection, transaction))
            {
                columnCommand.Parameters.Add(new NpgsqlParameter<string>("schema_name", "dvoroviki_receipt"));
                await using NpgsqlDataReader reader = await columnCommand.ExecuteReaderAsync(cancellationToken)
                    .ConfigureAwait(false);
                while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                {
                    lines.Add(ColumnLine(
                        reader.GetString(0),
                        reader.GetInt16(1),
                        reader.GetString(2),
                        reader.GetString(3),
                        reader.GetBoolean(4),
                        NormalizeCatalogExpression(reader.GetString(5)),
                        reader.GetString(6),
                        reader.GetString(7)));
                }
            }

            await using (var constraintCommand = new NpgsqlCommand(
                "SELECT rel.relname, con.contype::text, " +
                "CASE WHEN con.contype IN ('p', 'u', 'f') THEN COALESCE((" +
                "SELECT string_agg(att.attname, ',' ORDER BY key.ordinality) " +
                "FROM unnest(con.conkey) WITH ORDINALITY AS key(attnum, ordinality) " +
                "JOIN pg_catalog.pg_attribute AS att " +
                "ON att.attrelid = con.conrelid AND att.attnum = key.attnum), '') ELSE '' END, " +
                "CASE WHEN con.contype = 'f' THEN " +
                "COALESCE(ref_namespace.nspname || '.' || ref.relname, '') ELSE '' END, " +
                "CASE WHEN con.contype = 'f' THEN COALESCE((" +
                "SELECT string_agg(att.attname, ',' ORDER BY key.ordinality) " +
                "FROM unnest(con.confkey) WITH ORDINALITY AS key(attnum, ordinality) " +
                "JOIN pg_catalog.pg_attribute AS att " +
                "ON att.attrelid = con.confrelid AND att.attnum = key.attnum), '') ELSE '' END, " +
                "COALESCE(pg_catalog.pg_get_expr(con.conbin, con.conrelid, false), ''), " +
                "con.condeferrable, con.condeferred, con.convalidated, " +
                "CASE WHEN con.contype IN ('p', 'u') THEN COALESCE(idx.indnullsnotdistinct, false) " +
                "ELSE false END, " +
                "CASE WHEN con.contype = 'f' THEN con.confupdtype::text ELSE '' END, " +
                "CASE WHEN con.contype = 'f' THEN con.confdeltype::text ELSE '' END, " +
                "CASE WHEN con.contype = 'f' THEN con.confmatchtype::text ELSE '' END, " +
                "con.connoinherit, " +
                "CASE WHEN con.contype IN ('p', 'u') THEN COALESCE(idx.indisvalid, false) ELSE false END, " +
                "CASE WHEN con.contype IN ('p', 'u') THEN COALESCE(idx.indisready, false) ELSE false END, " +
                "CASE WHEN con.contype IN ('p', 'u') THEN COALESCE(idx.indisunique, false) ELSE false END, " +
                "CASE WHEN con.contype IN ('p', 'u') THEN COALESCE(idx.indimmediate, false) ELSE false END, " +
                "CASE WHEN con.contype IN ('p', 'u') THEN COALESCE(idx.indisprimary, false) ELSE false END, " +
                "CASE WHEN con.contype IN ('p', 'u') THEN COALESCE(idx.indisexclusion, false) ELSE false END " +
                "FROM pg_catalog.pg_constraint AS con " +
                "JOIN pg_catalog.pg_class AS rel ON rel.oid = con.conrelid " +
                "JOIN pg_catalog.pg_namespace AS n ON n.oid = con.connamespace " +
                "LEFT JOIN pg_catalog.pg_class AS ref ON ref.oid = con.confrelid " +
                "LEFT JOIN pg_catalog.pg_namespace AS ref_namespace ON ref_namespace.oid = ref.relnamespace " +
                "LEFT JOIN pg_catalog.pg_index AS idx ON idx.indexrelid = con.conindid " +
                "WHERE n.nspname = @schema_name AND con.contype IN ('p', 'u', 'f', 'c')",
                connection, transaction))
            {
                constraintCommand.Parameters.Add(new NpgsqlParameter<string>("schema_name", "dvoroviki_receipt"));
                await using NpgsqlDataReader reader = await constraintCommand.ExecuteReaderAsync(cancellationToken)
                    .ConfigureAwait(false);
                while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                {
                    lines.Add(ConstraintLine(
                        reader.GetString(0),
                        reader.GetString(1),
                        reader.GetString(2),
                        reader.GetString(3),
                        reader.GetString(4),
                        NormalizeCatalogExpression(reader.GetString(5)),
                        reader.GetBoolean(6),
                        reader.GetBoolean(7),
                        reader.GetBoolean(8),
                        reader.GetBoolean(9),
                        reader.GetString(10),
                        reader.GetString(11),
                        reader.GetString(12),
                        reader.GetBoolean(13),
                        reader.GetBoolean(14),
                        reader.GetBoolean(15),
                        reader.GetBoolean(16),
                        reader.GetBoolean(17),
                        reader.GetBoolean(18),
                        reader.GetBoolean(19)));
                }
            }

            lines.Sort(StringComparer.Ordinal);
            return string.Join("\n", lines);
        }

        private static async Task InsertMetadataAsync(
            NpgsqlConnection connection,
            NpgsqlTransaction transaction,
            Guid fixtureMarker,
            int version,
            CancellationToken cancellationToken)
        {
            await using var command = new NpgsqlCommand(
                "INSERT INTO dvoroviki_receipt.schema_version " +
                "(singleton, version, fixture_marker, applied_at) " +
                "VALUES (TRUE, @version, @fixture_marker, CURRENT_TIMESTAMP)", connection, transaction);
            command.Parameters.Add(new NpgsqlParameter<int>("version", version));
            command.Parameters.Add(new NpgsqlParameter<Guid>("fixture_marker", fixtureMarker));
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        private static async Task UpdateVersionAsync(
            NpgsqlConnection connection, NpgsqlTransaction transaction,
            CancellationToken cancellationToken)
        {
            await using var command = new NpgsqlCommand(
                "UPDATE dvoroviki_receipt.schema_version SET version = @version " +
                "WHERE singleton = TRUE AND version = 1", connection, transaction);
            command.Parameters.Add(new NpgsqlParameter<int>("version", CurrentVersion));
            if (await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) != 1)
                throw new InvalidOperationException("PostgreSQL receipt v1→v2 version update failed.");
        }

        private static async Task SeedProfilesAsync(
            NpgsqlConnection connection,
            NpgsqlTransaction transaction,
            CancellationToken cancellationToken)
        {
            ProfileRecord[] profiles =
            {
                new ProfileRecord(SyntheticProfiles.ProfileA, 1, 0,
                    new[]
                    {
                        new HeroRecord(SyntheticProfiles.HeroA1, 0),
                        new HeroRecord(SyntheticProfiles.HeroA2, 0)
                    }, 0),
                new ProfileRecord(SyntheticProfiles.ProfileB, 1, 0,
                    new[] { new HeroRecord(SyntheticProfiles.HeroB1, 0) }, 0)
            };
            foreach (ProfileRecord profile in profiles)
            {
                string stateJson = JsonSerializer.Serialize(ProfileStateDocument.FromDomain(profile));
                await using var command = new NpgsqlCommand(
                    "INSERT INTO dvoroviki_receipt.profiles (profile_id, revision, state_json) " +
                    "VALUES (@profile_id, @revision, @state_json) " +
                    "ON CONFLICT (profile_id) DO NOTHING", connection, transaction);
                command.Parameters.Add(new NpgsqlParameter<Guid>("profile_id", profile.Id));
                command.Parameters.Add(new NpgsqlParameter<long>("revision", profile.Revision));
                command.Parameters.Add(new NpgsqlParameter("state_json", NpgsqlDbType.Jsonb) { Value = stateJson });
                await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }
        }

        private static async Task ExecuteAsync(
            NpgsqlConnection connection,
            NpgsqlTransaction transaction,
            string sql,
            CancellationToken cancellationToken)
        {
            await using var command = new NpgsqlCommand(sql, connection, transaction);
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        private static string BuildExpectedCatalogSignature()
        {
            var lines = new List<string>
            {
                RelationLine("outbox", "r", "p"),
                RelationLine("profiles", "r", "p"),
                RelationLine("receipts", "r", "p"),
                RelationLine("schema_version", "r", "p"),
                RelationLine("tickets", "r", "p"),

                ColumnLine("outbox", 1, "receipt_id", "uuid", true, string.Empty, string.Empty, string.Empty),
                ColumnLine("outbox", 2, "profile_id", "uuid", true, string.Empty, string.Empty, string.Empty),
                ColumnLine("outbox", 3, "created_at", "timestamp with time zone", true,
                    string.Empty, string.Empty, string.Empty),

                ColumnLine("profiles", 1, "profile_id", "uuid", true, string.Empty, string.Empty, string.Empty),
                ColumnLine("profiles", 2, "revision", "bigint", true, string.Empty, string.Empty, string.Empty),
                ColumnLine("profiles", 3, "state_json", "jsonb", true, string.Empty, string.Empty, string.Empty),

                ColumnLine("receipts", 1, "receipt_id", "uuid", true, string.Empty, string.Empty, string.Empty),
                ColumnLine("receipts", 2, "profile_id", "uuid", true, string.Empty, string.Empty, string.Empty),
                ColumnLine("receipts", 3, "ticket_id", "uuid", true, string.Empty, string.Empty, string.Empty),
                ColumnLine("receipts", 4, "event_id", "uuid", true, string.Empty, string.Empty, string.Empty),
                ColumnLine("receipts", 5, "payload_hash", "text", true, string.Empty, string.Empty, string.Empty),
                ColumnLine("receipts", 6, "receipt_json", "jsonb", true, string.Empty, string.Empty, string.Empty),
                ColumnLine("receipts", 7, "state_revision", "bigint", true, string.Empty, string.Empty, string.Empty),

                ColumnLine("schema_version", 1, "singleton", "boolean", true, "true", string.Empty, string.Empty),
                ColumnLine("schema_version", 2, "version", "integer", true, string.Empty, string.Empty, string.Empty),
                ColumnLine("schema_version", 3, "fixture_marker", "uuid", true,
                    string.Empty, string.Empty, string.Empty),
                ColumnLine("schema_version", 4, "applied_at", "timestamp with time zone", true,
                    string.Empty, string.Empty, string.Empty),

                ColumnLine("tickets", 1, "ticket_id", "uuid", true, string.Empty, string.Empty, string.Empty),
                ColumnLine("tickets", 2, "profile_id", "uuid", true, string.Empty, string.Empty, string.Empty),
                ColumnLine("tickets", 3, "kind", "text", true, string.Empty, string.Empty, string.Empty),
                ColumnLine("tickets", 4, "content_id", "text", true, string.Empty, string.Empty, string.Empty),
                ColumnLine("tickets", 5, "content_version", "text", true, string.Empty, string.Empty, string.Empty),
                ColumnLine("tickets", 6, "balance_version", "text", true, string.Empty, string.Empty, string.Empty),
                ColumnLine("tickets", 7, "day_key", "date", true, string.Empty, string.Empty, string.Empty),
                ColumnLine("tickets", 8, "issued_at", "timestamp with time zone", true,
                    string.Empty, string.Empty, string.Empty),
                ColumnLine("tickets", 9, "expires_at", "timestamp with time zone", true,
                    string.Empty, string.Empty, string.Empty),
                ColumnLine("tickets", 10, "hero_ids", "uuid[]", true, string.Empty, string.Empty, string.Empty),
                ColumnLine("tickets", 11, "active_hero_index", "integer", true,
                    string.Empty, string.Empty, string.Empty),
                ColumnLine("tickets", 12, "rules_json", "jsonb", true, string.Empty, string.Empty, string.Empty),
                ColumnLine("tickets", 13, "puzzle_json", "jsonb", true, string.Empty, string.Empty, string.Empty),
                ColumnLine("tickets", 14, "completed_event_id", "uuid", false,
                    string.Empty, string.Empty, string.Empty),

                ConstraintLine("outbox", "f", "profile_id", "dvoroviki_receipt.profiles", "profile_id",
                    updateAction: "a", deleteAction: "a", matchType: "s"),
                ConstraintLine("outbox", "f", "receipt_id", "dvoroviki_receipt.receipts", "receipt_id",
                    updateAction: "a", deleteAction: "a", matchType: "s"),
                ConstraintLine("outbox", "p", "receipt_id"),

                ConstraintLine("profiles", "c", checkExpression: "revision>=1", noInherit: false),
                ConstraintLine("profiles", "p", "profile_id"),

                ConstraintLine("receipts", "c", checkExpression: "length(payload_hash)=64", noInherit: false),
                ConstraintLine("receipts", "c", checkExpression: "state_revision>=2", noInherit: false),
                ConstraintLine("receipts", "f", "profile_id", "dvoroviki_receipt.profiles", "profile_id",
                    updateAction: "a", deleteAction: "a", matchType: "s"),
                ConstraintLine("receipts", "f", "ticket_id", "dvoroviki_receipt.tickets", "ticket_id",
                    updateAction: "a", deleteAction: "a", matchType: "s"),
                ConstraintLine("receipts", "p", "receipt_id"),
                ConstraintLine("receipts", "u", "profile_id,event_id"),
                ConstraintLine("receipts", "u", "ticket_id"),

                ConstraintLine("schema_version", "c", checkExpression: "singleton", noInherit: false),
                ConstraintLine("schema_version", "c", checkExpression: "version>0", noInherit: false),
                ConstraintLine("schema_version", "p", "singleton"),

                ConstraintLine("tickets", "c", checkExpression: "active_hero_index>=0", noInherit: false),
                ConstraintLine("tickets", "c", checkExpression: "expires_at>issued_at", noInherit: false),
                ConstraintLine("tickets", "f", "profile_id", "dvoroviki_receipt.profiles", "profile_id",
                    updateAction: "a", deleteAction: "a", matchType: "s"),
                ConstraintLine("tickets", "p", "ticket_id")
            };
            lines.Sort(StringComparer.Ordinal);
            return string.Join("\n", lines);
        }

        private static string BuildExpectedCatalogSignatureV2()
        {
            var lines = new List<string>(ExpectedCatalogSignatureV1.Split('\n'))
            {
                RelationLine("activity_leases", "r", "p"),
                RelationLine("activity_outbox", "r", "p"),
                RelationLine("activity_receipts", "r", "p"),
                ColumnLine("profiles", 4, "activity_json", "jsonb", true,
                    "'{}'::jsonb", string.Empty, string.Empty),

                ColumnLine("activity_leases", 1, "lease_id", "uuid", true, "", "", ""),
                ColumnLine("activity_leases", 2, "profile_id", "uuid", true, "", "", ""),
                ColumnLine("activity_leases", 3, "device_id", "uuid", true, "", "", ""),
                ColumnLine("activity_leases", 4, "region_id", "text", true, "", "", ""),
                ColumnLine("activity_leases", 5, "profile_revision", "bigint", true, "", "", ""),
                ColumnLine("activity_leases", 6, "issued_at", "timestamp with time zone", true, "", "", ""),
                ColumnLine("activity_leases", 7, "expires_at", "timestamp with time zone", true, "", "", ""),
                ColumnLine("activity_leases", 8, "hero_ids", "uuid[]", true, "", "", ""),
                ColumnLine("activity_leases", 9, "active_hero_index", "integer", true, "", "", ""),
                ColumnLine("activity_leases", 10, "rules_json", "jsonb", true, "", "", ""),
                ColumnLine("activity_leases", 11, "active_slot", "integer", false, "", "", ""),
                ColumnLine("activity_leases", 12, "completed_event_id", "uuid", false, "", "", ""),

                ColumnLine("activity_receipts", 1, "receipt_id", "uuid", true, "", "", ""),
                ColumnLine("activity_receipts", 2, "profile_id", "uuid", true, "", "", ""),
                ColumnLine("activity_receipts", 3, "lease_id", "uuid", true, "", "", ""),
                ColumnLine("activity_receipts", 4, "event_id", "uuid", true, "", "", ""),
                ColumnLine("activity_receipts", 5, "payload_hash", "text", true, "", "", ""),
                ColumnLine("activity_receipts", 6, "receipt_json", "jsonb", true, "", "", ""),
                ColumnLine("activity_receipts", 7, "state_revision", "bigint", true, "", "", ""),

                ColumnLine("activity_outbox", 1, "receipt_id", "uuid", true, "", "", ""),
                ColumnLine("activity_outbox", 2, "profile_id", "uuid", true, "", "", ""),
                ColumnLine("activity_outbox", 3, "created_at", "timestamp with time zone", true, "", "", ""),

                ConstraintLine("activity_leases", "c", checkExpression: "active_hero_index>=0", noInherit: false),
                ConstraintLine("activity_leases", "c", checkExpression: "active_slot=1", noInherit: false),
                ConstraintLine("activity_leases", "c", checkExpression: "expires_at>issued_at", noInherit: false),
                ConstraintLine("activity_leases", "c", checkExpression: "profile_revision>=1", noInherit: false),
                ConstraintLine("activity_leases", "f", "profile_id", "dvoroviki_receipt.profiles", "profile_id",
                    updateAction: "a", deleteAction: "a", matchType: "s"),
                ConstraintLine("activity_leases", "p", "lease_id"),
                ConstraintLine("activity_leases", "u", "device_id,active_slot"),
                ConstraintLine("activity_leases", "u", "profile_id,active_slot"),

                ConstraintLine("activity_receipts", "c", checkExpression: "length(payload_hash)=64", noInherit: false),
                ConstraintLine("activity_receipts", "c", checkExpression: "state_revision>=2", noInherit: false),
                ConstraintLine("activity_receipts", "f", "lease_id", "dvoroviki_receipt.activity_leases", "lease_id",
                    updateAction: "a", deleteAction: "a", matchType: "s"),
                ConstraintLine("activity_receipts", "f", "profile_id", "dvoroviki_receipt.profiles", "profile_id",
                    updateAction: "a", deleteAction: "a", matchType: "s"),
                ConstraintLine("activity_receipts", "p", "receipt_id"),
                ConstraintLine("activity_receipts", "u", "lease_id"),
                ConstraintLine("activity_receipts", "u", "profile_id,event_id"),

                ConstraintLine("activity_outbox", "f", "profile_id", "dvoroviki_receipt.profiles", "profile_id",
                    updateAction: "a", deleteAction: "a", matchType: "s"),
                ConstraintLine("activity_outbox", "f", "receipt_id", "dvoroviki_receipt.activity_receipts", "receipt_id",
                    updateAction: "a", deleteAction: "a", matchType: "s"),
                ConstraintLine("activity_outbox", "p", "receipt_id")
            };
            lines.Sort(StringComparer.Ordinal);
            return string.Join("\n", lines);
        }

        private static string RelationLine(string name, string kind, string persistence) =>
            string.Join("|", "relation", name, kind, persistence);

        private static string ColumnLine(
            string relation,
            int ordinal,
            string name,
            string type,
            bool notNull,
            string defaultExpression,
            string identity,
            string generated) =>
            string.Join("|", "column", relation, ordinal.ToString(System.Globalization.CultureInfo.InvariantCulture),
                name, type, notNull ? "1" : "0", defaultExpression, identity, generated);

        private static string ConstraintLine(
            string relation,
            string type,
            string localColumns = "",
            string referencedRelation = "",
            string referencedColumns = "",
            string checkExpression = "",
            bool deferrable = false,
            bool deferred = false,
            bool validated = true,
            bool nullsNotDistinct = false,
            string updateAction = "",
            string deleteAction = "",
            string matchType = "",
            bool noInherit = true,
            bool? indexValid = null,
            bool? indexReady = null,
            bool? indexUnique = null,
            bool? indexImmediate = null,
            bool? indexPrimary = null,
            bool? indexExclusion = null)
        {
            bool indexedConstraint = type == "p" || type == "u";
            return string.Join("|", "constraint", relation, type, localColumns, referencedRelation,
                referencedColumns, checkExpression, deferrable ? "1" : "0", deferred ? "1" : "0",
                validated ? "1" : "0", nullsNotDistinct ? "1" : "0", updateAction, deleteAction,
                matchType, noInherit ? "1" : "0", (indexValid ?? indexedConstraint) ? "1" : "0",
                (indexReady ?? indexedConstraint) ? "1" : "0",
                (indexUnique ?? indexedConstraint) ? "1" : "0",
                (indexImmediate ?? indexedConstraint) ? "1" : "0",
                (indexPrimary ?? (type == "p")) ? "1" : "0",
                (indexExclusion ?? false) ? "1" : "0");
        }

        private static string NormalizeCatalogExpression(string value)
        {
            var builder = new StringBuilder(value.Length);
            foreach (char character in value)
                if (!char.IsWhiteSpace(character)) builder.Append(character);
            string normalized = builder.ToString();
            while (HasSingleOuterParentheses(normalized))
                normalized = normalized.Substring(1, normalized.Length - 2);
            return normalized;
        }

        private static bool HasSingleOuterParentheses(string value)
        {
            if (value.Length < 2 || value[0] != '(' || value[value.Length - 1] != ')') return false;
            int depth = 0;
            for (int index = 0; index < value.Length; index++)
            {
                if (value[index] == '(') depth++;
                else if (value[index] == ')') depth--;
                if (depth == 0 && index != value.Length - 1) return false;
                if (depth < 0) return false;
            }
            return depth == 0;
        }

        private static string LoadInitialSql()
        {
            Assembly assembly = typeof(PostgresSchema).Assembly;
            string[] names = assembly.GetManifestResourceNames()
                .Where(name => name.EndsWith(".Storage.001_initial.sql", StringComparison.Ordinal))
                .ToArray();
            if (names.Length != 1)
                throw new InvalidOperationException("Exactly one embedded PostgreSQL schema resource is required.");
            using Stream stream = assembly.GetManifestResourceStream(names[0])
                ?? throw new InvalidOperationException("Embedded PostgreSQL schema resource is unavailable.");
            using var reader = new StreamReader(stream);
            string sql = reader.ReadToEnd();
            if (string.IsNullOrWhiteSpace(sql))
                throw new InvalidOperationException("Embedded PostgreSQL schema resource is empty.");
            return sql;
        }

        private static string LoadActivitySql()
        {
            Assembly assembly = typeof(PostgresSchema).Assembly;
            string[] names = assembly.GetManifestResourceNames()
                .Where(name => name.EndsWith(".Storage.002_activity.sql", StringComparison.Ordinal))
                .ToArray();
            if (names.Length != 1)
                throw new InvalidOperationException("Exactly one embedded activity migration is required.");
            using Stream stream = assembly.GetManifestResourceStream(names[0])
                ?? throw new InvalidOperationException("Embedded activity migration is unavailable.");
            using var reader = new StreamReader(stream);
            string sql = reader.ReadToEnd();
            if (string.IsNullOrWhiteSpace(sql))
                throw new InvalidOperationException("Embedded activity migration is empty.");
            return sql;
        }

        private sealed class SchemaShape
        {
            internal SchemaShape(bool schemaExists, string[] relations)
            {
                SchemaExists = schemaExists;
                Relations = relations;
            }

            internal bool SchemaExists { get; }
            internal string[] Relations { get; }
        }

        private sealed class SchemaMetadata
        {
            internal SchemaMetadata(int version, Guid fixtureMarker)
            {
                Version = version;
                FixtureMarker = fixtureMarker;
            }

            internal int Version { get; }
            internal Guid FixtureMarker { get; }
        }
    }
}
