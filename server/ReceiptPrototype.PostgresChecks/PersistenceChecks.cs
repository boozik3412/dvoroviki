using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Runtime.ExceptionServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Dvoroviki.ReceiptPrototype;
using Npgsql;

namespace Dvoroviki.ReceiptPrototype.PostgresChecks
{
    internal static partial class Program
    {
        private static void RegisterPersistenceChecks(RunnerOptions options)
        {
            if (!string.Equals(options.Group, "persistence", StringComparison.Ordinal)) return;
            if (string.IsNullOrWhiteSpace(options.PostgresBin))
                throw new ArgumentException("persistence requires --postgres-bin.");
            if (string.IsNullOrWhiteSpace(options.RunRoot))
                throw new ArgumentException("persistence requires --run-root.");

            string serverRoot = ServerRoot();
            string postgresBin = Path.GetFullPath(options.PostgresBin);
            string runRoot = Path.GetFullPath(options.RunRoot);

            Add("persistence", "Ticket snapshots survive an application process restart", () =>
                WithPersistenceClusterAsync(serverRoot, postgresBin, runRoot, async cluster =>
                {
                    string content = CopyCanonicalContent(serverRoot, cluster.RunDirectory, "ticket-content");
                    Guid ticketId;
                    DateTimeOffset issuedAt;
                    DateTimeOffset expiresAt;
                    await using (HttpFixtureClient processA = await HttpFixtureClient.StartAsync(cluster, content))
                    {
                        HttpFixtureResult ticket = await processA.TicketAsync(SyntheticProfiles.ProfileA, "PUZ-001");
                        PersistenceStatus(HttpStatusCode.Created, ticket, "ticket before restart");
                        JsonObject json = PersistenceObject(ticket);
                        ticketId = PersistenceValue<Guid>(json["ticket_id"], "ticket_id");
                        issuedAt = PersistenceValue<DateTimeOffset>(json["issued_at"], "issued_at");
                        expiresAt = PersistenceValue<DateTimeOffset>(json["expires_at"], "expires_at");
                    }

                    await using (HttpFixtureClient processB = await HttpFixtureClient.StartAsync(cluster, content))
                    {
                        HttpFixtureResult readiness = await processB.HealthAsync("/health/ready");
                        PersistenceStatus(HttpStatusCode.OK, readiness, "PostgreSQL readiness after restart");
                        Equal("ready", PersistenceValue<string>(PersistenceObject(readiness)["status"], "ready status"),
                            "PostgreSQL readiness status");
                        Equal(2, PersistenceValue<int>(PersistenceObject(readiness)["schema_version"], "schema version"),
                            "PostgreSQL readiness schema version");
                        HttpFixtureResult secondTicket = await processB.TicketAsync(
                            SyntheticProfiles.ProfileB, "PUZ-002");
                        PersistenceStatus(HttpStatusCode.Created, secondTicket, "ProfileB ticket after restart");
                        Guid secondTicketId = PersistenceValue<Guid>(
                            PersistenceObject(secondTicket)["ticket_id"], "ProfileB ticket_id");
                        Check(secondTicketId != ticketId, "ticket id collision after application restart");
                        await using NpgsqlDataSource dataSource = cluster.CreateDataSource();
                        await using (NpgsqlCommand command = dataSource.CreateCommand(
                            "SELECT profile_id, kind, content_id, content_version, balance_version, day_key, " +
                            "issued_at, expires_at, hero_ids, active_hero_index, rules_json, puzzle_json " +
                            "FROM dvoroviki_receipt.tickets WHERE ticket_id = @ticket_id"))
                        {
                            command.Parameters.Add(new NpgsqlParameter<Guid>("ticket_id", ticketId));
                            await using NpgsqlDataReader reader = await command.ExecuteReaderAsync(CancellationToken.None);
                            Check(await reader.ReadAsync(CancellationToken.None),
                                "Persisted ticket row is missing after restart.");
                            Equal(SyntheticProfiles.ProfileA, reader.GetGuid(0), "ticket profile");
                            Equal("puzzle_completed", reader.GetString(1), "ticket kind");
                            Equal("PUZ-001", reader.GetString(2), "ticket content id");
                            Equal("puzzle-fixtures-0.1.0", reader.GetString(3), "ticket content version");
                            Equal("balance-0.1.0", reader.GetString(4), "ticket balance version");
                            Equal(issuedAt.UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                                reader.GetFieldValue<DateOnly>(5).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                                "ticket day");
                            Equal(PostgresTimestamp(issuedAt), reader.GetFieldValue<DateTimeOffset>(6), "ticket issued_at");
                            Equal(PostgresTimestamp(expiresAt), reader.GetFieldValue<DateTimeOffset>(7), "ticket expires_at");
                            Guid[] heroes = reader.GetFieldValue<Guid[]>(8);
                            Equal(2, heroes.Length, "ticket hero count");
                            Equal(Guid.Parse("00000000-0000-4000-8000-000000000011"), heroes[0],
                                "ticket primary hero");
                            Equal(Guid.Parse("00000000-0000-4000-8000-000000000012"), heroes[1],
                                "ticket secondary hero");
                            Equal(0, reader.GetInt32(9), "ticket active hero index");
                            string rules = reader.GetString(10);
                            string puzzle = reader.GetString(11);
                            Check(rules.Contains("\"primary_share_percent\": 80", StringComparison.Ordinal) ||
                                  rules.Contains("\"primary_share_percent\":80", StringComparison.Ordinal),
                                "Ticket did not retain the complete rules snapshot.");
                            Check(puzzle.Contains("\"id\": \"PUZ-001\"", StringComparison.Ordinal) ||
                                  puzzle.Contains("\"id\":\"PUZ-001\"", StringComparison.Ordinal),
                                "Ticket did not retain the puzzle geometry snapshot.");
                            Check(!await reader.ReadAsync(CancellationToken.None),
                                "Ticket id returned more than one row.");
                        }
                        Equal(2L, await PersistenceScalarAsync<long>(dataSource,
                            "SELECT count(*) FROM dvoroviki_receipt.tickets"), "ticket row count after restart");
                        Equal(2L, await PersistenceScalarAsync<long>(dataSource,
                            "SELECT count(DISTINCT ticket_id) FROM dvoroviki_receipt.tickets"),
                            "distinct ticket id count after restart");

                        await using (NpgsqlCommand drift = dataSource.CreateCommand(
                            "ALTER TABLE dvoroviki_receipt.receipts " +
                            "DROP CONSTRAINT receipts_profile_id_event_id_key"))
                        {
                            await drift.ExecuteNonQueryAsync(CancellationToken.None);
                        }
                        HttpFixtureResult driftReadiness = await processB.HealthAsync("/health/ready");
                        PersistenceStatus(HttpStatusCode.ServiceUnavailable, driftReadiness,
                            "constraint drift readiness");
                        JsonObject driftJson = PersistenceObject(driftReadiness);
                        Equal(1, driftJson.Count, "constraint drift readiness field count");
                        Equal("not_ready", PersistenceValue<string>(driftJson["status"],
                            "constraint drift readiness status"), "constraint drift readiness status");
                        Check(!driftReadiness.Body.Contains("constraint", StringComparison.OrdinalIgnoreCase) &&
                              !driftReadiness.Body.Contains("postgres", StringComparison.OrdinalIgnoreCase),
                            "Constraint drift readiness leaked database details.");
                    }
                }));

            Add("persistence", "Rewarded receipt, state revision and outbox survive restart", () =>
                WithPersistenceClusterAsync(serverRoot, postgresBin, runRoot, async cluster =>
                {
                    string content = CopyCanonicalContent(serverRoot, cluster.RunDirectory, "reward-content");
                    Guid receiptId;
                    string rewardedDayKey;
                    await using (HttpFixtureClient processA = await HttpFixtureClient.StartAsync(cluster, content))
                    {
                        Guid ticketId = await IssueTicketIdAsync(processA, SyntheticProfiles.ProfileA, "PUZ-001");
                        HttpFixtureResult completion = await processA.CompleteAsync(
                            TestGuid(4101), SyntheticProfiles.ProfileA, ticketId, "PUZ-001",
                            HttpFixtureClient.Solution("PUZ-001"));
                        PersistenceStatus(HttpStatusCode.OK, completion, "rewarded completion");
                        JsonObject json = PersistenceObject(completion);
                        receiptId = PersistenceValue<Guid>(json["receipt_id"], "receipt_id");
                        rewardedDayKey = PersistenceValue<string>(json["day_key"], "rewarded day_key");
                        Equal(40L, PersistenceValue<long>(json["xp_delta"], "xp_delta"), "rewarded xp");
                        Equal(3L, PersistenceValue<long>(json["sparks_delta"], "sparks_delta"), "rewarded sparks");
                    }

                    await using (HttpFixtureClient processB = await HttpFixtureClient.StartAsync(cluster, content))
                    {
                        HttpFixtureResult receipt = await processB.GetReceiptAsync(SyntheticProfiles.ProfileA, receiptId);
                        PersistenceStatus(HttpStatusCode.OK, receipt, "rewarded receipt after restart");
                        Equal(receiptId, PersistenceValue<Guid>(PersistenceObject(receipt)["receipt_id"], "receipt_id"),
                            "rewarded receipt id");
                        HttpFixtureResult state = await processB.GetStateAsync(SyntheticProfiles.ProfileA);
                        PersistenceStatus(HttpStatusCode.OK, state, "rewarded state after restart");
                        JsonObject stateJson = PersistenceObject(state);
                        Equal(2L, PersistenceValue<long>(stateJson["revision"], "revision"), "rewarded revision");
                        Equal(3L, PersistenceValue<long>(stateJson["wallet_sparks"], "wallet_sparks"), "rewarded wallet");
                        Equal(1, PersistenceValue<int>(stateJson["outbox_count"], "outbox_count"), "rewarded outbox");
                        AssertProfilePuzzleState(stateJson, rewardedDayKey, 32L, 8L, 1, "rewarded state");
                        await using NpgsqlDataSource dataSource = cluster.CreateDataSource();
                        Equal(1L, await PersistenceScalarAsync<long>(dataSource,
                            "SELECT count(*) FROM dvoroviki_receipt.receipts"), "rewarded receipt rows");
                        Equal(1L, await PersistenceScalarAsync<long>(dataSource,
                            "SELECT count(*) FROM dvoroviki_receipt.outbox"), "rewarded outbox rows");
                    }
                    await RunActivityPersistenceScenario(cluster, content);
                }));

            Add("persistence", "Zero reward still persists receipt, revision and outbox", () =>
                WithPersistenceClusterAsync(serverRoot, postgresBin, runRoot, async cluster =>
                {
                    string content = CopyCanonicalContent(serverRoot, cluster.RunDirectory, "zero-content");
                    Guid zeroReceiptId;
                    string rewardedDayKey;
                    await using (HttpFixtureClient processA = await HttpFixtureClient.StartAsync(cluster, content))
                    {
                        Guid firstTicket = await IssueTicketIdAsync(processA, SyntheticProfiles.ProfileA, "PUZ-001");
                        HttpFixtureResult rewarded = await processA.CompleteAsync(
                            TestGuid(4201), SyntheticProfiles.ProfileA, firstTicket, "PUZ-001",
                            HttpFixtureClient.Solution("PUZ-001"));
                        PersistenceStatus(HttpStatusCode.OK, rewarded, "first reward");
                        rewardedDayKey = PersistenceValue<string>(PersistenceObject(rewarded)["day_key"],
                            "zero setup day_key");
                        Guid repeatTicket = await IssueTicketIdAsync(processA, SyntheticProfiles.ProfileA, "PUZ-001");
                        HttpFixtureResult zero = await processA.CompleteAsync(
                            TestGuid(4202), SyntheticProfiles.ProfileA, repeatTicket, "PUZ-001",
                            HttpFixtureClient.Solution("PUZ-001"));
                        PersistenceStatus(HttpStatusCode.OK, zero, "zero reward");
                        JsonObject json = PersistenceObject(zero);
                        zeroReceiptId = PersistenceValue<Guid>(json["receipt_id"], "zero receipt_id");
                        Equal(0L, PersistenceValue<long>(json["xp_delta"], "zero xp_delta"), "zero xp");
                        Equal(0L, PersistenceValue<long>(json["sparks_delta"], "zero sparks_delta"), "zero sparks");
                    }

                    await using (HttpFixtureClient processB = await HttpFixtureClient.StartAsync(cluster, content))
                    {
                        HttpFixtureResult receipt = await processB.GetReceiptAsync(SyntheticProfiles.ProfileA, zeroReceiptId);
                        PersistenceStatus(HttpStatusCode.OK, receipt, "zero receipt after restart");
                        HttpFixtureResult state = await processB.GetStateAsync(SyntheticProfiles.ProfileA);
                        JsonObject json = PersistenceObject(state);
                        Equal(3L, PersistenceValue<long>(json["revision"], "zero revision"), "zero revision");
                        Equal(3L, PersistenceValue<long>(json["wallet_sparks"], "zero wallet"), "zero wallet");
                        Equal(2, PersistenceValue<int>(json["outbox_count"], "zero outbox"), "zero outbox");
                        AssertProfilePuzzleState(json, rewardedDayKey, 32L, 8L, 1, "zero state");
                        await using NpgsqlDataSource dataSource = cluster.CreateDataSource();
                        Equal(2L, await PersistenceScalarAsync<long>(dataSource,
                            "SELECT count(*) FROM dvoroviki_receipt.receipts"), "zero receipt rows");
                        Equal(2L, await PersistenceScalarAsync<long>(dataSource,
                            "SELECT count(*) FROM dvoroviki_receipt.outbox"), "zero outbox rows");
                    }
                }));

            Add("persistence", "Canonical retry returns the immutable receipt after ticket expiry", () =>
                WithPersistenceClusterAsync(serverRoot, postgresBin, runRoot, async cluster =>
                {
                    string content = CopyCanonicalContent(serverRoot, cluster.RunDirectory, "retry-content");
                    Guid ticketId;
                    Guid receiptId;
                    Guid eventId = TestGuid(4301);
                    await using (HttpFixtureClient processA = await HttpFixtureClient.StartAsync(cluster, content))
                    {
                        ticketId = await IssueTicketIdAsync(processA, SyntheticProfiles.ProfileA, "PUZ-001");
                        HttpFixtureResult accepted = await processA.CompleteAsync(eventId, SyntheticProfiles.ProfileA,
                            ticketId, "PUZ-001", HttpFixtureClient.Solution("PUZ-001"));
                        PersistenceStatus(HttpStatusCode.OK, accepted, "accepted receipt before expiry");
                        receiptId = PersistenceValue<Guid>(PersistenceObject(accepted)["receipt_id"], "receipt_id");
                    }

                    await using (NpgsqlDataSource dataSource = cluster.CreateDataSource())
                    {
                        await PersistenceExecuteAsync(dataSource,
                            "UPDATE dvoroviki_receipt.tickets SET issued_at = @issued_at, expires_at = @expires_at " +
                            "WHERE ticket_id = @ticket_id",
                            new NpgsqlParameter<DateTimeOffset>("issued_at",
                                new DateTimeOffset(2026, 9, 1, 8, 0, 0, TimeSpan.Zero)),
                            new NpgsqlParameter<DateTimeOffset>("expires_at",
                                new DateTimeOffset(2026, 9, 1, 9, 0, 0, TimeSpan.Zero)),
                            new NpgsqlParameter<Guid>("ticket_id", ticketId));
                    }

                    await using (HttpFixtureClient processB = await HttpFixtureClient.StartAsync(cluster, content))
                    {
                        DateTimeOffset retryOccurredAt =
                            new DateTimeOffset(2026, 9, 14, 9, 2, 3, TimeSpan.Zero);
                        HttpFixtureResult retry = await processB.CompleteAsync(eventId, SyntheticProfiles.ProfileA,
                            ticketId, "PUZ-001", HttpFixtureClient.Solution("PUZ-001"), retryOccurredAt);
                        PersistenceStatus(HttpStatusCode.OK, retry, "retry after expiry");
                        JsonObject retryJson = PersistenceObject(retry);
                        Equal(receiptId, PersistenceValue<Guid>(retryJson["receipt_id"], "retry receipt_id"),
                            "immutable retry receipt");
                        Equal(2L, PersistenceValue<long>(retryJson["state_revision"], "retry state_revision"),
                            "retry profile revision");
                        await using NpgsqlDataSource dataSource = cluster.CreateDataSource();
                        Equal(1L, await PersistenceScalarAsync<long>(dataSource,
                            "SELECT count(*) FROM dvoroviki_receipt.tickets"), "retry ticket row count");
                        Equal(1L, await PersistenceScalarAsync<long>(dataSource,
                            "SELECT count(*) FROM dvoroviki_receipt.receipts"), "retry receipt row count");
                        Equal(1L, await PersistenceScalarAsync<long>(dataSource,
                            "SELECT count(*) FROM dvoroviki_receipt.outbox"), "retry outbox row count");
                        Equal(2L, await PersistenceScalarAsync<long>(dataSource,
                            "SELECT revision FROM dvoroviki_receipt.profiles WHERE profile_id = @profile_id",
                            new NpgsqlParameter<Guid>("profile_id", SyntheticProfiles.ProfileA)),
                            "retry durable profile revision");
                    }
                }));

            Add("persistence", "Invalid answer leaves no durable mutation and correction succeeds after restart", () =>
                WithPersistenceClusterAsync(serverRoot, postgresBin, runRoot, async cluster =>
                {
                    string content = CopyCanonicalContent(serverRoot, cluster.RunDirectory, "invalid-content");
                    Guid ticketId;
                    Guid eventId = TestGuid(4401);
                    await using (HttpFixtureClient processA = await HttpFixtureClient.StartAsync(cluster, content))
                    {
                        ticketId = await IssueTicketIdAsync(processA, SyntheticProfiles.ProfileA, "PUZ-001");
                        HttpFixtureResult rejected = await processA.CompleteAsync(eventId, SyntheticProfiles.ProfileA,
                            ticketId, "PUZ-001", new[] { "R" });
                        PersistenceStatus(HttpStatusCode.BadRequest, rejected, "invalid answer");
                        Equal("answer_invalid", PersistenceValue<string>(PersistenceObject(rejected)["code"], "error code"),
                            "invalid answer code");
                    }

                    await using (NpgsqlDataSource dataSource = cluster.CreateDataSource())
                    {
                        Equal(0L, await PersistenceScalarAsync<long>(dataSource,
                            "SELECT count(*) FROM dvoroviki_receipt.receipts"), "invalid receipt rows");
                        Equal(0L, await PersistenceScalarAsync<long>(dataSource,
                            "SELECT count(*) FROM dvoroviki_receipt.outbox"), "invalid outbox rows");
                        Equal(1L, await PersistenceScalarAsync<long>(dataSource,
                            "SELECT revision FROM dvoroviki_receipt.profiles WHERE profile_id = @profile_id",
                            new NpgsqlParameter<Guid>("profile_id", SyntheticProfiles.ProfileA)), "invalid revision");
                        Equal(false, await PersistenceScalarAsync<bool>(dataSource,
                            "SELECT completed_event_id IS NOT NULL FROM dvoroviki_receipt.tickets WHERE ticket_id = @ticket_id",
                            new NpgsqlParameter<Guid>("ticket_id", ticketId)), "invalid ticket completion");
                    }

                    await using (HttpFixtureClient processB = await HttpFixtureClient.StartAsync(cluster, content))
                    {
                        HttpFixtureResult corrected = await processB.CompleteAsync(eventId, SyntheticProfiles.ProfileA,
                            ticketId, "PUZ-001", HttpFixtureClient.Solution("PUZ-001"));
                        PersistenceStatus(HttpStatusCode.OK, corrected, "corrected answer after restart");
                        Equal(2L, PersistenceValue<long>(PersistenceObject(corrected)["state_revision"], "state_revision"),
                            "corrected revision");
                    }
                }));

            Add("persistence", "Old ticket uses persisted rules and map after fixture replacement", () =>
                WithPersistenceClusterAsync(serverRoot, postgresBin, runRoot, async cluster =>
                {
                    string canonical = CopyCanonicalContent(serverRoot, cluster.RunDirectory, "snapshot-a");
                    string changed = CopyChangedContent(serverRoot, cluster.RunDirectory, "snapshot-b");
                    Guid ticketId;
                    await using (HttpFixtureClient processA = await HttpFixtureClient.StartAsync(cluster, canonical))
                    {
                        ticketId = await IssueTicketIdAsync(processA, SyntheticProfiles.ProfileA, "PUZ-001");
                    }

                    await using (HttpFixtureClient processB = await HttpFixtureClient.StartAsync(cluster, changed))
                    {
                        HttpFixtureResult accepted = await processB.CompleteAsync(TestGuid(4501),
                            SyntheticProfiles.ProfileA, ticketId, "PUZ-001", HttpFixtureClient.Solution("PUZ-001"));
                        PersistenceStatus(HttpStatusCode.OK, accepted, "old ticket under changed fixture");
                        JsonObject json = PersistenceObject(accepted);
                        Equal(40L, PersistenceValue<long>(json["xp_delta"], "snapshot xp"), "snapshot xp");
                        Equal(3L, PersistenceValue<long>(json["sparks_delta"], "snapshot sparks"), "snapshot sparks");
                        Equal("balance-0.1.0", PersistenceValue<string>(json["balance_version"], "balance_version"),
                            "snapshot balance version");
                        JsonArray deltas = json["hero_xp_deltas"] as JsonArray
                            ?? throw new InvalidOperationException("hero_xp_deltas is not an array.");
                        Equal(32L, PersistenceValue<long>(deltas[0]?["xp_delta"], "primary xp_delta"), "primary share");
                        Equal(8L, PersistenceValue<long>(deltas[1]?["xp_delta"], "secondary xp_delta"), "secondary share");
                        await using NpgsqlDataSource dataSource = cluster.CreateDataSource();
                        Equal("40", await PersistenceScalarAsync<string>(dataSource,
                            "SELECT rules_json #>> '{puzzles,xp}' FROM dvoroviki_receipt.tickets WHERE ticket_id = @ticket_id",
                            new NpgsqlParameter<Guid>("ticket_id", ticketId)), "persisted rules xp");
                        Equal("1", await PersistenceScalarAsync<string>(dataSource,
                            "SELECT puzzle_json #>> '{blocked,0,0}' FROM dvoroviki_receipt.tickets WHERE ticket_id = @ticket_id",
                            new NpgsqlParameter<Guid>("ticket_id", ticketId)), "persisted first blocked x");
                    }
                }));

            Add("persistence", "Repeated schema seed preserves existing progress", () =>
                WithPersistenceClusterAsync(serverRoot, postgresBin, runRoot, async cluster =>
                {
                    string content = CopyCanonicalContent(serverRoot, cluster.RunDirectory, "seed-content");
                    await using (HttpFixtureClient processA = await HttpFixtureClient.StartAsync(cluster, content))
                    {
                        Guid ticketId = await IssueTicketIdAsync(processA, SyntheticProfiles.ProfileA, "PUZ-001");
                        PersistenceStatus(HttpStatusCode.OK, await processA.CompleteAsync(TestGuid(4601),
                            SyntheticProfiles.ProfileA, ticketId, "PUZ-001", HttpFixtureClient.Solution("PUZ-001")),
                            "seed setup completion");
                    }

                    await using (NpgsqlDataSource dataSource = cluster.CreateDataSource())
                        await PostgresSchema.ApplyAsync(dataSource, cluster.FixtureMarker, CancellationToken.None);

                    await using (HttpFixtureClient processB = await HttpFixtureClient.StartAsync(cluster, content))
                    {
                        HttpFixtureResult state = await processB.GetStateAsync(SyntheticProfiles.ProfileA);
                        PersistenceStatus(HttpStatusCode.OK, state, "state after repeated seed");
                        JsonObject json = PersistenceObject(state);
                        Equal(2L, PersistenceValue<long>(json["revision"], "seed revision"), "seed revision");
                        Equal(3L, PersistenceValue<long>(json["wallet_sparks"], "seed wallet"), "seed wallet");
                        Equal(1, PersistenceValue<int>(json["outbox_count"], "seed outbox"), "seed outbox");
                    }
                }));
        }

        private static async Task WithPersistenceClusterAsync(
            string serverRoot,
            string postgresBin,
            string runRoot,
            Func<PostgresTestCluster, Task> body)
        {
            PostgresTestCluster cluster = await PostgresTestCluster.StartAsync(
                serverRoot, postgresBin, runRoot, Guid.NewGuid(), CancellationToken.None);
            Exception? bodyError = null;
            try
            {
                await cluster.VerifyIdentityAsync(CancellationToken.None);
                await cluster.VerifyDurabilityAsync(CancellationToken.None);
                await body(cluster);
            }
            catch (Exception error)
            {
                bodyError = error;
            }

            Exception? cleanupError = null;
            try
            {
                await cluster.DisposeAsync();
            }
            catch (Exception error)
            {
                cleanupError = error;
            }

            if (bodyError != null && cleanupError != null)
                throw new AggregateException("Persistence body and owned PostgreSQL cleanup both failed.", bodyError, cleanupError);
            if (bodyError != null) ExceptionDispatchInfo.Capture(bodyError).Throw();
            if (cleanupError != null) ExceptionDispatchInfo.Capture(cleanupError).Throw();
            Check(cluster.CapturedPostmasterExited, "Persistence cleanup left captured postmaster alive.");
            Check(cluster.PortRebindVerified, "Persistence cleanup did not verify port rebind.");
            Check(cluster.CleanupIdentityPreserved, "Persistence cleanup lost exact process identity.");
        }

        private static string CopyCanonicalContent(string serverRoot, string runDirectory, string name)
        {
            string destination = Path.Combine(runDirectory, name);
            Directory.CreateDirectory(destination);
            string repositoryRoot = Directory.GetParent(serverRoot)?.FullName
                ?? throw new InvalidOperationException("Repository root is unavailable.");
            File.Copy(Path.Combine(repositoryRoot, "data", "balance.json"), Path.Combine(destination, "balance.json"));
            File.Copy(Path.Combine(repositoryRoot, "data", "puzzle_fixtures.json"),
                Path.Combine(destination, "puzzle_fixtures.json"));
            return destination;
        }

        private static string CopyChangedContent(string serverRoot, string runDirectory, string name)
        {
            string destination = CopyCanonicalContent(serverRoot, runDirectory, name);
            string balancePath = Path.Combine(destination, "balance.json");
            JsonObject balance = JsonNode.Parse(File.ReadAllText(balancePath)) as JsonObject
                ?? throw new InvalidOperationException("Copied balance.json is not an object.");
            balance["version"] = "balance-task4-replacement";
            JsonObject puzzleRules = balance["puzzles"] as JsonObject
                ?? throw new InvalidOperationException("Copied puzzle rules are missing.");
            puzzleRules["xp"] = 90;
            puzzleRules["sparks"] = 7;
            JsonObject heroRules = balance["hero"] as JsonObject
                ?? throw new InvalidOperationException("Copied hero rules are missing.");
            heroRules["primary_share_percent"] = 50;
            File.WriteAllText(balancePath, balance.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));

            string puzzlesPath = Path.Combine(destination, "puzzle_fixtures.json");
            JsonArray puzzles = JsonNode.Parse(File.ReadAllText(puzzlesPath)) as JsonArray
                ?? throw new InvalidOperationException("Copied puzzle fixtures are not an array.");
            JsonObject first = puzzles[0] as JsonObject
                ?? throw new InvalidOperationException("Copied first puzzle is missing.");
            first["blocked"] = new JsonArray
            {
                new JsonArray(0, 1),
                new JsonArray(1, 1),
                new JsonArray(2, 1)
            };
            first["solution"] = new JsonArray("R", "R", "R", "D", "D", "D");
            File.WriteAllText(puzzlesPath, puzzles.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
            return destination;
        }

        private static async Task<Guid> IssueTicketIdAsync(
            HttpFixtureClient client,
            Guid profileId,
            string puzzleId)
        {
            HttpFixtureResult result = await client.TicketAsync(profileId, puzzleId);
            PersistenceStatus(HttpStatusCode.Created, result, "ticket " + puzzleId);
            return PersistenceValue<Guid>(PersistenceObject(result)["ticket_id"], "ticket_id");
        }

        private static Guid TestGuid(int value) =>
            Guid.Parse($"00000000-0000-4000-8000-{value:000000000000}");

        private static DateTimeOffset PostgresTimestamp(DateTimeOffset value)
        {
            DateTimeOffset utc = value.ToUniversalTime();
            return new DateTimeOffset(utc.Ticks - (utc.Ticks % 10), TimeSpan.Zero);
        }

        private static void PersistenceStatus(HttpStatusCode expected, HttpFixtureResult actual, string context)
        {
            if (actual.StatusCode != expected)
                throw new InvalidOperationException(context + ": expected " + expected + ", got " +
                    actual.StatusCode + " body=" + actual.Body);
        }

        private static JsonObject PersistenceObject(HttpFixtureResult result) => result.Json as JsonObject
            ?? throw new InvalidOperationException("Expected JSON object response, got: " + result.Body);

        private static T PersistenceValue<T>(JsonNode? node, string context)
        {
            if (node == null) throw new InvalidOperationException(context + " is missing.");
            return node.GetValue<T>();
        }

        private static void AssertProfilePuzzleState(
            JsonObject state,
            string dayKey,
            long primaryXp,
            long secondaryXp,
            int rewardedCount,
            string context)
        {
            JsonArray heroes = state["heroes"] as JsonArray
                ?? throw new InvalidOperationException(context + " heroes is not an array.");
            Equal(2, heroes.Count, context + " hero count");
            Equal(primaryXp, PersistenceValue<long>(heroes[0]?["total_xp"], context + " primary total_xp"),
                context + " primary total_xp");
            Equal(secondaryXp, PersistenceValue<long>(heroes[1]?["total_xp"], context + " secondary total_xp"),
                context + " secondary total_xp");
            JsonArray solved = state["solved_puzzle_ids"] as JsonArray
                ?? throw new InvalidOperationException(context + " solved ids is not an array.");
            Equal(1, solved.Count, context + " solved count");
            Equal("PUZ-001", PersistenceValue<string>(solved[0], context + " solved id"), context + " solved id");
            JsonObject rewarded = state["rewarded_puzzles_by_day"] as JsonObject
                ?? throw new InvalidOperationException(context + " rewarded quota is not an object.");
            Equal(1, rewarded.Count, context + " rewarded day count");
            Equal(rewardedCount, PersistenceValue<int>(rewarded[dayKey], context + " rewarded quota"),
                context + " rewarded quota");
        }

        private static async Task PersistenceExecuteAsync(
            NpgsqlDataSource dataSource,
            string sql,
            params NpgsqlParameter[] parameters)
        {
            await using NpgsqlCommand command = dataSource.CreateCommand(sql);
            foreach (NpgsqlParameter parameter in parameters) command.Parameters.Add(parameter);
            int affected = await command.ExecuteNonQueryAsync(CancellationToken.None);
            Check(affected > 0, "Persistence SQL mutation affected no rows.");
        }

        private static async Task<T> PersistenceScalarAsync<T>(
            NpgsqlDataSource dataSource,
            string sql,
            params NpgsqlParameter[] parameters)
        {
            await using NpgsqlCommand command = dataSource.CreateCommand(sql);
            foreach (NpgsqlParameter parameter in parameters) command.Parameters.Add(parameter);
            object? value = await command.ExecuteScalarAsync(CancellationToken.None);
            if (value == null || value is DBNull)
                throw new InvalidOperationException("Persistence scalar query returned no value.");
            return (T)value;
        }
    }
}
