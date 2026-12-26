using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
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
        private static void RegisterClusterSchemaChecks(RunnerOptions options)
        {
            if (!string.Equals(options.Group, "cluster-schema", StringComparison.Ordinal)) return;
            if (string.IsNullOrWhiteSpace(options.PostgresBin))
                throw new ArgumentException("cluster-schema requires --postgres-bin.");
            if (string.IsNullOrWhiteSpace(options.RunRoot))
                throw new ArgumentException("cluster-schema requires --run-root.");

            string serverRoot = ServerRoot();
            string postgresBin = Path.GetFullPath(options.PostgresBin);
            string runRoot = Path.GetFullPath(options.RunRoot);
            string lockPath = Path.Combine(serverRoot, "test-scripts", "postgres-toolchain-lock.json");

            Add("cluster-schema", "Owned cluster rejects a changed PostgreSQL executable SHA", async () =>
            {
                PostgresToolchainLock toolchain = PostgresToolchainLock.Load(lockPath);
                string pinned = toolchain.GetExecutable("postgres.exe").Sha256;
                string wrong = (pinned[0] == '0' ? "1" : "0") + pinned.Substring(1);
                await RejectAsync(
                    () => PostgresTestCluster.VerifyPinnedExecutableAsync(
                        toolchain, "postgres.exe", wrong),
                    "PostgreSQL executable hash mismatch").ConfigureAwait(false);
            });

            Add("cluster-schema", "Owned cluster rejects reserved PostgreSQL port 5432", () =>
                RejectAsync(() =>
                {
                    PostgresTestCluster.ValidatePort(5432);
                    return Task.CompletedTask;
                }, "port 5432 is forbidden"));

            Add("cluster-schema", "Owned cluster rejects a reused run directory and datadir", () =>
            {
                string reusedRun = Path.Combine(runRoot, "reused-" + Guid.NewGuid().ToString("N"));
                string reusedData = Path.Combine(reusedRun, "data");
                Directory.CreateDirectory(reusedData);
                return RejectAsync(() =>
                {
                    PostgresTestCluster.ValidateFreshRunDirectory(reusedRun, reusedData);
                    return Task.CompletedTask;
                }, "run directory must be absent");
            });

            Add("cluster-schema", "Durability gate rejects fsync off", () =>
                RejectAsync(() =>
                {
                    PostgresTestCluster.ValidateDurabilityValues("off", "on", "on");
                    return Task.CompletedTask;
                }, "fsync must be on"));

            Add("cluster-schema", "Cleanup rejects a changed owned run marker before stopping PostgreSQL", async () =>
            {
                PostgresTestCluster cluster = await PostgresTestCluster.StartAsync(
                    serverRoot, postgresBin, runRoot, Guid.NewGuid(), CancellationToken.None).ConfigureAwait(false);
                string dataMarkerPath = Path.Combine(cluster.DataDirectory, "dvoroviki-owned-cluster.json");
                string originalMarker = File.ReadAllText(dataMarkerPath);
                string originalRunId = "\"run_id\": \"" + Path.GetFileName(cluster.RunDirectory) + "\"";
                string changedRunId = "\"run_id\": \"foreign-" + Guid.NewGuid().ToString("N") + "\"";
                string changedMarker = originalMarker.Replace(
                    originalRunId, changedRunId, StringComparison.Ordinal);
                Check(!string.Equals(originalMarker, changedMarker, StringComparison.Ordinal),
                    "Test marker mutation did not change run_id.");
                File.WriteAllText(dataMarkerPath, changedMarker);
                try
                {
                    await RejectAsync(
                        () => cluster.DisposeAsync().AsTask(),
                        "marker changed").ConfigureAwait(false);
                    await cluster.VerifyDurabilityAsync(CancellationToken.None).ConfigureAwait(false);
                }
                finally
                {
                    File.WriteAllText(dataMarkerPath, originalMarker);
                    if (!cluster.CapturedPostmasterExited)
                        await cluster.DisposeAsync().ConfigureAwait(false);
                }

                Check(cluster.CapturedPostmasterExited, "Captured postmaster did not exit after cleanup retry.");
                Check(cluster.PortRebindVerified, "Owned port was not rebound after cleanup retry.");
                Check(cluster.CleanupIdentityPreserved, "Cleanup retry did not preserve owned identity.");
            });

            Add("cluster-schema", "Evidence write failure leaves proven cleanup terminal and idempotent", async () =>
            {
                PostgresTestCluster cluster = await PostgresTestCluster.StartAsync(
                    serverRoot, postgresBin, runRoot, Guid.NewGuid(), CancellationToken.None).ConfigureAwait(false);
                string stopEvidencePath = Path.Combine(cluster.RunDirectory, "lifecycle-stop.json");
                File.WriteAllText(stopEvidencePath, "occupied by deterministic evidence failure check");
                IOException? evidenceError = null;
                try
                {
                    try
                    {
                        await cluster.DisposeAsync().ConfigureAwait(false);
                    }
                    catch (IOException error)
                    {
                        evidenceError = error;
                    }

                    Check(evidenceError != null, "Expected lifecycle-stop evidence write failure.");
                    Check(cluster.CapturedPostmasterExited,
                        "Evidence failure occurred before captured postmaster exit was proven.");
                    Check(cluster.PortRebindVerified,
                        "Evidence failure occurred before owned port rebind was proven.");
                    Check(cluster.CleanupIdentityPreserved,
                        "Evidence failure occurred before owned identity was proven.");
                    Check(!File.Exists(Path.Combine(cluster.DataDirectory, "postmaster.pid")),
                        "Evidence failure left postmaster.pid after proven cleanup.");
                    await cluster.DisposeAsync().ConfigureAwait(false);
                }
                finally
                {
                    if (!cluster.CapturedPostmasterExited)
                        await cluster.DisposeAsync().ConfigureAwait(false);
                }
            });

            Add("cluster-schema", "Nonzero pg_ctl start result fast-stops a proven live owned postmaster", async () =>
            {
                Directory.CreateDirectory(runRoot);
                var before = new HashSet<string>(
                    Directory.GetDirectories(runRoot).Select(Path.GetFullPath),
                    StringComparer.OrdinalIgnoreCase);
                var seam = new PostgresTestClusterStartTestSeam(
                    forceNonzeroAfterSuccessfulStart: true);
                Exception? startError = null;
                try
                {
                    await PostgresTestCluster.StartAsync(
                        serverRoot,
                        postgresBin,
                        runRoot,
                        Guid.NewGuid(),
                        CancellationToken.None,
                        seam).ConfigureAwait(false);
                }
                catch (Exception error)
                {
                    startError = error;
                }

                if (startError == null)
                    throw new InvalidOperationException("Expected deterministic nonzero pg_ctl start failure.");
                string startErrorText = startError.ToString();
                Check(startErrorText.Contains(
                    "deterministic nonzero pg_ctl start result", StringComparison.Ordinal),
                    "Original nonzero pg_ctl start error was not preserved: " + startErrorText);
                Check(startErrorText.Contains(
                    "exact-identity fast cleanup completed", StringComparison.Ordinal),
                    "Successful failed-start cleanup outcome was not preserved.");

                string[] added = Directory.GetDirectories(runRoot)
                    .Select(Path.GetFullPath)
                    .Where(path => !before.Contains(path))
                    .ToArray();
                Equal(1, added.Length, "failed-start owned run count");
                string startEvidencePath = Path.Combine(added[0], "lifecycle-start.json");
                string stopEvidencePath = Path.Combine(added[0], "lifecycle-stop.json");
                Check(File.Exists(startEvidencePath), "Failed-start lifecycle start evidence is missing.");
                Check(File.Exists(stopEvidencePath), "Failed-start lifecycle stop evidence is missing.");
                using JsonDocument startEvidence = JsonDocument.Parse(File.ReadAllText(startEvidencePath));
                using JsonDocument stopEvidence = JsonDocument.Parse(File.ReadAllText(stopEvidencePath));
                int port = startEvidence.RootElement.GetProperty("port").GetInt32();
                Equal("fast", stopEvidence.RootElement.GetProperty("stop_mode").GetString(),
                    "failed-start stop mode");
                Equal(true, stopEvidence.RootElement.GetProperty("captured_postmaster_exited").GetBoolean(),
                    "failed-start process cleanup");
                Equal(true, stopEvidence.RootElement.GetProperty("port_rebind_verified").GetBoolean(),
                    "failed-start port cleanup");
                Check(!File.Exists(Path.Combine(added[0], "data", "postmaster.pid")),
                    "Failed-start cleanup left postmaster.pid.");
                var listener = new TcpListener(IPAddress.Loopback, port);
                try
                {
                    listener.Start();
                }
                finally
                {
                    listener.Stop();
                }
            });

            Add("cluster-schema", "Owned postmaster pid sharing violation is retried before identity capture", async () =>
            {
                var seam = new PostgresTestClusterStartTestSeam(
                    forceNonzeroAfterSuccessfulStart: false,
                    holdPostmasterPidFileExclusiveAfterSuccessfulStart: TimeSpan.FromMilliseconds(400));
                Stopwatch wait = Stopwatch.StartNew();
                PostgresTestCluster cluster = await PostgresTestCluster.StartAsync(
                    serverRoot,
                    postgresBin,
                    runRoot,
                    Guid.NewGuid(),
                    CancellationToken.None,
                    seam).ConfigureAwait(false);
                wait.Stop();
                Exception? bodyError = null;
                try
                {
                    Check(seam.ExclusivePostmasterPidFileLeaseAcquired,
                        "Deterministic postmaster.pid exclusive lease was not acquired.");
                    await cluster.VerifyIdentityAsync(CancellationToken.None).ConfigureAwait(false);
                    Check(wait.Elapsed >= TimeSpan.FromMilliseconds(200),
                        "Identity read did not wait for the deterministic pidfile sharing violation.");
                }
                catch (Exception error)
                {
                    bodyError = error;
                }

                await DisposeClusterPreservingErrorAsync(cluster, bodyError).ConfigureAwait(false);
                Check(cluster.CapturedPostmasterExited,
                    "Pidfile retry check did not fast-stop the captured postmaster.");
                Check(cluster.PortRebindVerified,
                    "Pidfile retry check did not rebind the owned port.");
                Check(!File.Exists(Path.Combine(cluster.DataDirectory, "postmaster.pid")),
                    "Pidfile retry check left postmaster.pid after cleanup.");
            });

            Add("cluster-schema", "Body and cleanup failures are preserved together", async () =>
            {
                PostgresTestCluster? capturedCluster = null;
                string? dataMarkerPath = null;
                string? originalMarker = null;
                Exception? combinedError = null;
                try
                {
                    await WithClusterAsync(serverRoot, postgresBin, runRoot, async (cluster, dataSource) =>
                    {
                        capturedCluster = cluster;
                        dataMarkerPath = Path.Combine(cluster.DataDirectory, "dvoroviki-owned-cluster.json");
                        originalMarker = File.ReadAllText(dataMarkerPath);
                        string originalRunId = "\"run_id\": \"" + cluster.RunId + "\"";
                        string changedMarker = originalMarker.Replace(
                            originalRunId,
                            "\"run_id\": \"foreign-combined-failure\"",
                            StringComparison.Ordinal);
                        Check(!string.Equals(originalMarker, changedMarker, StringComparison.Ordinal),
                            "Combined-failure marker mutation did not change run_id.");
                        File.WriteAllText(dataMarkerPath, changedMarker);
                        await Task.CompletedTask.ConfigureAwait(false);
                        throw new InvalidOperationException("deterministic body failure");
                    }).ConfigureAwait(false);
                }
                catch (Exception error)
                {
                    combinedError = error;
                }
                finally
                {
                    if (capturedCluster != null && dataMarkerPath != null && originalMarker != null)
                    {
                        File.WriteAllText(dataMarkerPath, originalMarker);
                        if (!capturedCluster.CapturedPostmasterExited)
                            await capturedCluster.DisposeAsync().ConfigureAwait(false);
                    }
                }

                if (combinedError == null)
                    throw new InvalidOperationException("Expected combined body and cleanup failure.");
                Check(combinedError is AggregateException,
                    "Body and cleanup failures were not returned as AggregateException: " + combinedError);
                string combinedText = combinedError.ToString();
                Check(combinedText.Contains("deterministic body failure", StringComparison.Ordinal),
                    "Combined failure lost the body exception.");
                Check(combinedText.Contains("marker changed", StringComparison.Ordinal),
                    "Combined failure lost the cleanup exception.");
            });

            Add("cluster-schema", "Fresh owned cluster applies schema twice and preserves seeded progress", async () =>
            {
                Guid marker = Guid.NewGuid();
                PostgresTestCluster cluster = await PostgresTestCluster.StartAsync(
                    serverRoot, postgresBin, runRoot, marker, CancellationToken.None).ConfigureAwait(false);
                Exception? bodyError = null;
                try
                {
                    await cluster.VerifyIdentityAsync(CancellationToken.None).ConfigureAwait(false);
                    await cluster.VerifyDurabilityAsync(CancellationToken.None).ConfigureAwait(false);
                    await using NpgsqlDataSource dataSource = cluster.CreateDataSource();
                    string v1Sql = File.ReadAllText(Path.Combine(serverRoot,
                        "ReceiptPrototype", "Storage", "001_initial.sql"));
                    await ExecuteAsync(dataSource, v1Sql).ConfigureAwait(false);
                    await ExecuteAsync(dataSource,
                        "INSERT INTO dvoroviki_receipt.schema_version " +
                        "(singleton,version,fixture_marker,applied_at) " +
                        "VALUES (TRUE,1,@fixture_marker,CURRENT_TIMESTAMP)",
                        new NpgsqlParameter<Guid>("fixture_marker", marker)).ConfigureAwait(false);
                    string v1Profile = JsonSerializer.Serialize(new
                    {
                        wallet_sparks = 3,
                        heroes = new[]
                        {
                            new { hero_id = Guid.Parse("00000000-0000-4000-8000-000000000011"), total_xp = 32 },
                            new { hero_id = Guid.Parse("00000000-0000-4000-8000-000000000012"), total_xp = 8 }
                        },
                        active_hero_index = 0,
                        solved_puzzle_ids = new[] { "PUZ-001" },
                        rewarded_puzzles_by_day = new Dictionary<string, int> { ["2026-09-12"] = 1 }
                    });
                    await ExecuteAsync(dataSource,
                        "INSERT INTO dvoroviki_receipt.profiles (profile_id,revision,state_json) " +
                        "VALUES (@profile_id,7,CAST(@state_json AS jsonb))",
                        new NpgsqlParameter<Guid>("profile_id", SyntheticProfiles.ProfileA),
                        new NpgsqlParameter<string>("state_json", v1Profile)).ConfigureAwait(false);
                    Guid oldTicket = Guid.NewGuid();
                    Guid oldReceipt = Guid.NewGuid();
                    Guid oldEvent = Guid.NewGuid();
                    await ExecuteAsync(dataSource,
                        "INSERT INTO dvoroviki_receipt.tickets " +
                        "(ticket_id,profile_id,kind,content_id,content_version,balance_version,day_key," +
                        "issued_at,expires_at,hero_ids,active_hero_index,rules_json,puzzle_json,completed_event_id) " +
                        "VALUES (@ticket_id,@profile_id,'puzzle_completed','PUZ-001'," +
                        "'puzzle-fixtures-0.1.0','balance-0.1.0',DATE '2026-09-12'," +
                        "TIMESTAMPTZ '2026-09-12 08:00:00+00',TIMESTAMPTZ '2026-09-13 08:00:00+00'," +
                        "ARRAY[@hero1,@hero2],0,'{}'::jsonb,'{}'::jsonb,@event_id)",
                        new NpgsqlParameter<Guid>("ticket_id", oldTicket),
                        new NpgsqlParameter<Guid>("profile_id", SyntheticProfiles.ProfileA),
                        new NpgsqlParameter<Guid>("hero1",
                            Guid.Parse("00000000-0000-4000-8000-000000000011")),
                        new NpgsqlParameter<Guid>("hero2",
                            Guid.Parse("00000000-0000-4000-8000-000000000012")),
                        new NpgsqlParameter<Guid>("event_id", oldEvent)).ConfigureAwait(false);
                    string v1Receipt = JsonSerializer.Serialize(new
                    {
                        receipt_id = oldReceipt, profile_id = SyntheticProfiles.ProfileA,
                        event_id = oldEvent, xp_delta = 40, sparks_delta = 3,
                        hero_deltas = new[]
                        {
                            new { hero_id = Guid.Parse("00000000-0000-4000-8000-000000000011"),
                                xp_delta = 32, total_xp = 32, level = 1 },
                            new { hero_id = Guid.Parse("00000000-0000-4000-8000-000000000012"),
                                xp_delta = 8, total_xp = 8, level = 1 }
                        },
                        reasons = new[] { "first_solution" }, balance_version = "balance-0.1.0",
                        content_version = "puzzle-fixtures-0.1.0", day_key = "2026-09-12",
                        state_revision = 7
                    });
                    await ExecuteAsync(dataSource,
                        "INSERT INTO dvoroviki_receipt.receipts " +
                        "(receipt_id,profile_id,ticket_id,event_id,payload_hash,receipt_json,state_revision) " +
                        "VALUES (@receipt_id,@profile_id,@ticket_id,@event_id,@hash," +
                        "CAST(@receipt_json AS jsonb),7)",
                        new NpgsqlParameter<Guid>("receipt_id", oldReceipt),
                        new NpgsqlParameter<Guid>("profile_id", SyntheticProfiles.ProfileA),
                        new NpgsqlParameter<Guid>("ticket_id", oldTicket),
                        new NpgsqlParameter<Guid>("event_id", oldEvent),
                        new NpgsqlParameter<string>("hash", new string('a', 64)),
                        new NpgsqlParameter<string>("receipt_json", v1Receipt)).ConfigureAwait(false);
                    await ExecuteAsync(dataSource,
                        "INSERT INTO dvoroviki_receipt.outbox (receipt_id,profile_id,created_at) " +
                        "VALUES (@receipt_id,@profile_id,CURRENT_TIMESTAMP)",
                        new NpgsqlParameter<Guid>("receipt_id", oldReceipt),
                        new NpgsqlParameter<Guid>("profile_id", SyntheticProfiles.ProfileA))
                        .ConfigureAwait(false);
                    await PostgresSchema.ApplyAsync(dataSource, marker, CancellationToken.None).ConfigureAwait(false);

                    Equal(2, await ScalarAsync<int>(dataSource,
                        "SELECT version FROM dvoroviki_receipt.schema_version WHERE singleton = TRUE").ConfigureAwait(false),
                        "schema version");
                    Equal(marker, await ScalarAsync<Guid>(dataSource,
                        "SELECT fixture_marker FROM dvoroviki_receipt.schema_version WHERE singleton = TRUE").ConfigureAwait(false),
                        "fixture marker");
                    Equal("activity_leases,activity_outbox,activity_receipts,outbox,profiles,receipts,schema_version,tickets",
                        await ScalarAsync<string>(dataSource,
                        "SELECT string_agg(tablename, ',' ORDER BY tablename) FROM pg_tables WHERE schemaname = @schema",
                        new NpgsqlParameter("schema", "dvoroviki_receipt")).ConfigureAwait(false),
                        "schema table set");
                    Equal(2L, await ScalarAsync<long>(dataSource,
                        "SELECT count(*) FROM dvoroviki_receipt.profiles").ConfigureAwait(false),
                        "seeded profile count");
                    Equal(1L, await ScalarAsync<long>(dataSource,
                        "SELECT count(*) FROM dvoroviki_receipt.tickets").ConfigureAwait(false),
                        "v1 ticket survived migration");
                    Equal(1L, await ScalarAsync<long>(dataSource,
                        "SELECT count(*) FROM dvoroviki_receipt.receipts").ConfigureAwait(false),
                        "v1 puzzle receipt survived migration");
                    Equal(1L, await ScalarAsync<long>(dataSource,
                        "SELECT count(*) FROM dvoroviki_receipt.outbox").ConfigureAwait(false),
                        "v1 outbox survived migration");
                    Equal("{}", await ScalarAsync<string>(dataSource,
                        "SELECT activity_json::text FROM dvoroviki_receipt.profiles " +
                        "WHERE profile_id=@profile_id",
                        new NpgsqlParameter<Guid>("profile_id", SyntheticProfiles.ProfileA))
                        .ConfigureAwait(false), "v2 activity state was additive");
                    string content = CopyCanonicalContent(serverRoot, cluster.RunDirectory,
                        "v1-migration-content");
                    await using (HttpFixtureClient app = await HttpFixtureClient.StartAsync(cluster, content))
                    {
                        HttpFixtureResult old = await app.GetReceiptAsync(
                            SyntheticProfiles.ProfileA, oldReceipt);
                        PersistenceStatus(HttpStatusCode.OK, old,
                            "v1 puzzle receipt readable after v2 migration");
                        Equal(oldReceipt, PersistenceValue<Guid>(PersistenceObject(old)["receipt_id"],
                            "v1 receipt id"), "v1 receipt identity preserved");
                        Equal(40L, PersistenceValue<long>(PersistenceObject(old)["xp_delta"],
                            "v1 receipt XP"), "v1 reward preserved");
                        JsonObject oldState = PersistenceObject(await app.GetStateAsync(
                            SyntheticProfiles.ProfileA));
                        Equal(7L, PersistenceValue<long>(oldState["revision"], "v1 revision"),
                            "v1 profile revision preserved");
                        Equal(3L, PersistenceValue<long>(oldState["wallet_sparks"], "v1 wallet"),
                            "v1 profile wallet preserved");
                    }

                    await ExecuteAsync(dataSource,
                        "UPDATE dvoroviki_receipt.profiles " +
                        "SET revision = @revision, state_json = jsonb_set(" +
                        "state_json, '{wallet_sparks}', to_jsonb(CAST(@wallet AS bigint)), false) " +
                        "WHERE profile_id = @profile_id",
                        new NpgsqlParameter("revision", 7L),
                        new NpgsqlParameter("wallet", 123L),
                        new NpgsqlParameter("profile_id", SyntheticProfiles.ProfileA)).ConfigureAwait(false);

                    await PostgresSchema.ApplyAsync(dataSource, marker, CancellationToken.None).ConfigureAwait(false);
                    Equal(7L, await ScalarAsync<long>(dataSource,
                        "SELECT revision FROM dvoroviki_receipt.profiles WHERE profile_id = @profile_id",
                        new NpgsqlParameter("profile_id", SyntheticProfiles.ProfileA)).ConfigureAwait(false),
                        "seeded revision after second apply");
                    Equal("123", await ScalarAsync<string>(dataSource,
                        "SELECT state_json ->> 'wallet_sparks' FROM dvoroviki_receipt.profiles WHERE profile_id = @profile_id",
                        new NpgsqlParameter("profile_id", SyntheticProfiles.ProfileA)).ConfigureAwait(false),
                        "seeded state after second apply");

                    // Test-only drift in this fresh owned database: preserve names/key shape,
                    // but redirect the tickets FK to a same-named relation in public.
                    Equal(true, await ScalarAsync<bool>(dataSource,
                        "SELECT to_regclass('public.profiles') IS NULL").ConfigureAwait(false),
                        "public profile relation absent before owned FK drift");
                    Equal("dvoroviki_receipt", await ScalarAsync<string>(dataSource,
                        "SELECT ref_namespace.nspname " +
                        "FROM pg_catalog.pg_constraint AS con " +
                        "JOIN pg_catalog.pg_class AS ref ON ref.oid = con.confrelid " +
                        "JOIN pg_catalog.pg_namespace AS ref_namespace ON ref_namespace.oid = ref.relnamespace " +
                        "WHERE con.conrelid = 'dvoroviki_receipt.tickets'::regclass " +
                        "AND con.conname = 'tickets_profile_id_fkey'").ConfigureAwait(false),
                        "original owned ticket FK namespace");
                    await ExecuteAsync(dataSource,
                        "CREATE TABLE public.profiles (profile_id uuid PRIMARY KEY); " +
                        "INSERT INTO public.profiles (profile_id) VALUES (@profile_id); " +
                        "ALTER TABLE dvoroviki_receipt.tickets DROP CONSTRAINT tickets_profile_id_fkey; " +
                        "ALTER TABLE dvoroviki_receipt.tickets ADD CONSTRAINT tickets_profile_id_fkey " +
                        "FOREIGN KEY (profile_id) REFERENCES public.profiles(profile_id)",
                        new NpgsqlParameter<Guid>("profile_id", SyntheticProfiles.ProfileA))
                        .ConfigureAwait(false);
                    Equal("public", await ScalarAsync<string>(dataSource,
                        "SELECT ref_namespace.nspname " +
                        "FROM pg_catalog.pg_constraint AS con " +
                        "JOIN pg_catalog.pg_class AS ref ON ref.oid = con.confrelid " +
                        "JOIN pg_catalog.pg_namespace AS ref_namespace ON ref_namespace.oid = ref.relnamespace " +
                        "WHERE con.conrelid = 'dvoroviki_receipt.tickets'::regclass " +
                        "AND con.conname = 'tickets_profile_id_fkey'").ConfigureAwait(false),
                        "test-only drift ticket FK namespace");
                    await RejectAsync(
                        () => PostgresSchema.ApplyAsync(dataSource, marker, CancellationToken.None),
                        "schema fingerprint mismatch").ConfigureAwait(false);
                    Equal(false, await InvokeSchemaReadinessAsync(dataSource, marker).ConfigureAwait(false),
                        "foreign namespace FK readiness");
                    Equal(7L, await ScalarAsync<long>(dataSource,
                        "SELECT revision FROM dvoroviki_receipt.profiles WHERE profile_id = @profile_id",
                        new NpgsqlParameter<Guid>("profile_id", SyntheticProfiles.ProfileA)).ConfigureAwait(false),
                        "foreign namespace rejection preserved profile progress");
                }
                catch (Exception error)
                {
                    bodyError = error;
                }
                await DisposeClusterPreservingErrorAsync(cluster, bodyError).ConfigureAwait(false);

                Check(cluster.CapturedPostmasterExited, "Captured postmaster did not exit during cleanup.");
                Check(cluster.PortRebindVerified, "Owned port was not rebound after cleanup.");
                Check(cluster.CleanupIdentityPreserved, "Owned process identity was not preserved during cleanup.");
                string startEvidencePath = Path.Combine(cluster.RunDirectory, "lifecycle-start.json");
                string stopEvidencePath = Path.Combine(cluster.RunDirectory, "lifecycle-stop.json");
                Check(File.Exists(startEvidencePath), "Owned lifecycle start evidence is missing.");
                Check(File.Exists(stopEvidencePath), "Owned lifecycle stop evidence is missing.");
                using JsonDocument startEvidence = JsonDocument.Parse(File.ReadAllText(startEvidencePath));
                using JsonDocument stopEvidence = JsonDocument.Parse(File.ReadAllText(stopEvidencePath));
                Equal(cluster.RunId, startEvidence.RootElement.GetProperty("run_id").GetString(),
                    "lifecycle start run id");
                Equal(cluster.PostmasterPid, startEvidence.RootElement.GetProperty("postmaster_pid").GetInt32(),
                    "lifecycle start postmaster pid");
                Equal(cluster.PostgresSha256, startEvidence.RootElement.GetProperty("postgres_sha256").GetString(),
                    "lifecycle start executable SHA");
                Equal("fast", stopEvidence.RootElement.GetProperty("stop_mode").GetString(),
                    "lifecycle stop mode");
                Equal(true, stopEvidence.RootElement.GetProperty("captured_postmaster_exited").GetBoolean(),
                    "lifecycle stop process proof");
                Equal(true, stopEvidence.RootElement.GetProperty("port_rebind_verified").GetBoolean(),
                    "lifecycle stop port proof");
                Equal(true, stopEvidence.RootElement.GetProperty("cleanup_identity_preserved").GetBoolean(),
                    "lifecycle stop identity proof");
            });

            Add("cluster-schema", "Schema gate rejects a different database fixture marker", async () =>
            {
                await WithClusterAsync(serverRoot, postgresBin, runRoot, async (cluster, dataSource) =>
                {
                    Guid firstMarker = cluster.FixtureMarker;
                    await PostgresSchema.ApplyAsync(dataSource, firstMarker, CancellationToken.None).ConfigureAwait(false);
                    Guid otherMarker = Guid.NewGuid();
                    await RejectAsync(
                        () => PostgresSchema.ApplyAsync(dataSource, otherMarker, CancellationToken.None),
                        "fixture marker mismatch").ConfigureAwait(false);
                    Equal(firstMarker, await ScalarAsync<Guid>(dataSource,
                        "SELECT fixture_marker FROM dvoroviki_receipt.schema_version WHERE singleton = TRUE").ConfigureAwait(false),
                        "marker after rejected apply");
                }).ConfigureAwait(false);
            });

            Add("cluster-schema", "Schema gate rejects an unknown schema version", async () =>
            {
                await WithClusterAsync(serverRoot, postgresBin, runRoot, async (cluster, dataSource) =>
                {
                    await PostgresSchema.ApplyAsync(dataSource, cluster.FixtureMarker, CancellationToken.None).ConfigureAwait(false);
                    await ExecuteAsync(dataSource,
                        "UPDATE dvoroviki_receipt.schema_version SET version = @version WHERE singleton = TRUE",
                        new NpgsqlParameter("version", 3)).ConfigureAwait(false);
                    await RejectAsync(
                        () => PostgresSchema.ApplyAsync(dataSource, cluster.FixtureMarker, CancellationToken.None),
                        "schema version mismatch").ConfigureAwait(false);
                }).ConfigureAwait(false);
            });

            Add("cluster-schema", "Exact schema fingerprint rejects five-table lookalike without required constraints",
                async () =>
            {
                await WithClusterAsync(serverRoot, postgresBin, runRoot, async (cluster, dataSource) =>
                {
                    await ExecuteAsync(dataSource,
                        "CREATE SCHEMA dvoroviki_receipt; " +
                        "CREATE TABLE dvoroviki_receipt.schema_version (" +
                        "singleton boolean NOT NULL DEFAULT TRUE, version integer NOT NULL, " +
                        "fixture_marker uuid NOT NULL, applied_at timestamptz NOT NULL); " +
                        "CREATE TABLE dvoroviki_receipt.profiles (" +
                        "profile_id uuid NOT NULL, revision bigint NOT NULL, state_json jsonb NOT NULL); " +
                        "CREATE TABLE dvoroviki_receipt.tickets (" +
                        "ticket_id uuid NOT NULL, profile_id uuid NOT NULL, kind text NOT NULL, " +
                        "content_id text NOT NULL, content_version text NOT NULL, balance_version text NOT NULL, " +
                        "day_key date NOT NULL, issued_at timestamptz NOT NULL, expires_at timestamptz NOT NULL, " +
                        "hero_ids uuid[] NOT NULL, active_hero_index integer NOT NULL, rules_json jsonb NOT NULL, " +
                        "puzzle_json jsonb NOT NULL, completed_event_id uuid NULL); " +
                        "CREATE TABLE dvoroviki_receipt.receipts (" +
                        "receipt_id uuid NOT NULL, profile_id uuid NOT NULL, ticket_id uuid NOT NULL, " +
                        "event_id uuid NOT NULL, payload_hash text NOT NULL, receipt_json jsonb NOT NULL, " +
                        "state_revision bigint NOT NULL); " +
                        "CREATE TABLE dvoroviki_receipt.outbox (" +
                        "receipt_id uuid NOT NULL, profile_id uuid NOT NULL, created_at timestamptz NOT NULL); " +
                        "INSERT INTO dvoroviki_receipt.schema_version " +
                        "(singleton, version, fixture_marker, applied_at) " +
                        "VALUES (TRUE, 1, @fixture_marker, CURRENT_TIMESTAMP)",
                        new NpgsqlParameter<Guid>("fixture_marker", cluster.FixtureMarker)).ConfigureAwait(false);

                    InvalidOperationException? applyError = null;
                    try
                    {
                        await PostgresSchema.ApplyAsync(
                            dataSource, cluster.FixtureMarker, CancellationToken.None).ConfigureAwait(false);
                    }
                    catch (InvalidOperationException error)
                    {
                        applyError = error;
                    }
                    if (applyError == null)
                        throw new InvalidOperationException(
                            "Five-table lookalike was accepted without exact constraints.");
                    Equal("PostgreSQL receipt schema fingerprint mismatch.", applyError.Message,
                        "lookalike apply rejection");
                    Equal(false, await InvokeSchemaReadinessAsync(
                        dataSource, cluster.FixtureMarker).ConfigureAwait(false),
                        "lookalike readiness");
                    Equal(0L, await ScalarAsync<long>(dataSource,
                        "SELECT count(*) FROM dvoroviki_receipt.profiles").ConfigureAwait(false),
                        "lookalike seed rows after rejection");
                }).ConfigureAwait(false);
            });

            Add("cluster-schema", "Schema gate rejects a partial schema without metadata", async () =>
            {
                await WithClusterAsync(serverRoot, postgresBin, runRoot, async (cluster, dataSource) =>
                {
                    await ExecuteAsync(dataSource,
                        "CREATE SCHEMA dvoroviki_receipt; " +
                        "CREATE TABLE dvoroviki_receipt.profiles (" +
                        "profile_id uuid PRIMARY KEY, revision bigint NOT NULL, state_json jsonb NOT NULL)").ConfigureAwait(false);
                    await RejectAsync(
                        () => PostgresSchema.ApplyAsync(dataSource, cluster.FixtureMarker, CancellationToken.None),
                        "schema is partial or unknown").ConfigureAwait(false);
                    Equal(false, await ScalarAsync<bool>(dataSource,
                        "SELECT to_regclass('dvoroviki_receipt.schema_version') IS NOT NULL").ConfigureAwait(false),
                        "schema metadata remained absent");
                }).ConfigureAwait(false);
            });
        }

        private static async Task WithClusterAsync(
            string serverRoot,
            string postgresBin,
            string runRoot,
            Func<PostgresTestCluster, NpgsqlDataSource, Task> body)
        {
            PostgresTestCluster cluster = await PostgresTestCluster.StartAsync(
                serverRoot, postgresBin, runRoot, Guid.NewGuid(), CancellationToken.None).ConfigureAwait(false);
            Exception? bodyError = null;
            try
            {
                await cluster.VerifyIdentityAsync(CancellationToken.None).ConfigureAwait(false);
                await cluster.VerifyDurabilityAsync(CancellationToken.None).ConfigureAwait(false);
                await using NpgsqlDataSource dataSource = cluster.CreateDataSource();
                await body(cluster, dataSource).ConfigureAwait(false);
            }
            catch (Exception error)
            {
                bodyError = error;
            }
            await DisposeClusterPreservingErrorAsync(cluster, bodyError).ConfigureAwait(false);

            Check(cluster.CapturedPostmasterExited, "Captured postmaster did not exit during cleanup.");
            Check(cluster.PortRebindVerified, "Owned port was not rebound after cleanup.");
            Check(cluster.CleanupIdentityPreserved, "Owned process identity was not preserved during cleanup.");
        }

        private static async Task DisposeClusterPreservingErrorAsync(
            PostgresTestCluster cluster,
            Exception? bodyError)
        {
            Exception? cleanupError = null;
            try
            {
                await cluster.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception error)
            {
                cleanupError = error;
            }

            if (bodyError != null && cleanupError != null)
            {
                throw new AggregateException(
                    "PostgreSQL check body and exact-identity cleanup both failed.",
                    bodyError,
                    cleanupError);
            }
            if (bodyError != null) ExceptionDispatchInfo.Capture(bodyError).Throw();
            if (cleanupError != null) ExceptionDispatchInfo.Capture(cleanupError).Throw();
        }

        private static async Task ExecuteAsync(
            NpgsqlDataSource dataSource,
            string sql,
            params NpgsqlParameter[] parameters)
        {
            await using NpgsqlCommand command = dataSource.CreateCommand(sql);
            foreach (NpgsqlParameter parameter in parameters) command.Parameters.Add(parameter);
            await command.ExecuteNonQueryAsync(CancellationToken.None).ConfigureAwait(false);
        }

        private static async Task<T> ScalarAsync<T>(
            NpgsqlDataSource dataSource,
            string sql,
            params NpgsqlParameter[] parameters)
        {
            await using NpgsqlCommand command = dataSource.CreateCommand(sql);
            foreach (NpgsqlParameter parameter in parameters) command.Parameters.Add(parameter);
            object? value = await command.ExecuteScalarAsync(CancellationToken.None).ConfigureAwait(false);
            if (value == null || value is DBNull)
                throw new InvalidOperationException("Scalar query returned no value.");
            return (T)value;
        }

        private static async Task<bool> InvokeSchemaReadinessAsync(
            NpgsqlDataSource dataSource,
            Guid fixtureMarker)
        {
            MethodInfo? method = typeof(PostgresSchema).GetMethod(
                "IsReadyAsync",
                BindingFlags.Public | BindingFlags.Static,
                binder: null,
                new[] { typeof(NpgsqlDataSource), typeof(Guid), typeof(CancellationToken) },
                modifiers: null);
            if (method == null)
                throw new InvalidOperationException("PostgresSchema.IsReadyAsync public API is missing.");
            object? invocation = method.Invoke(
                null, new object[] { dataSource, fixtureMarker, CancellationToken.None });
            if (invocation is not ValueTask<bool> readiness)
                throw new InvalidOperationException("PostgresSchema.IsReadyAsync returned an unexpected type.");
            return await readiness.ConfigureAwait(false);
        }
    }
}
