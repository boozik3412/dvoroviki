using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Runtime.ExceptionServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Dvoroviki.ReceiptPrototype;
using Npgsql;

namespace Dvoroviki.ReceiptPrototype.PostgresChecks
{
    internal static partial class Program
    {
        static Program()
        {
            RegisterCrashChecks();
        }

        private static void RegisterCrashChecks()
        {
            Add("crash", "Process termination flags reject invalid modes and forms before listener", async () =>
            {
                CrashRunnerContext context = ReadCrashRunnerContext();
                await WithCrashClusterAsync(context, async cluster =>
                {
                    string content = CopyCanonicalContent(
                        context.ServerRoot, cluster.RunDirectory, "parser-content");
                    const string eventText = "aaaaaaaa-bbbb-4ccc-8ddd-eeeeeeee0001";
                    string[] fixture = BuildFixtureArguments(
                        cluster.Port, cluster.FixtureMarker, content);
                    var cases = new List<string[]>
                    {
                        new[] { "--terminate-before-commit-event", eventText },
                        new[] { "--container", "--terminate-after-commit-event", eventText },
                        fixture.Concat(new[]
                        {
                            "--terminate-before-commit-event", eventText,
                            "--terminate-after-commit-event", eventText
                        }).ToArray(),
                        fixture.Concat(new[]
                        {
                            "--terminate-before-commit-event", eventText,
                            "--terminate-before-commit-event", eventText
                        }).ToArray(),
                        fixture.Concat(new[]
                        {
                            "--terminate-before-commit-event", eventText.ToUpperInvariant()
                        }).ToArray(),
                        fixture.Concat(new[]
                        {
                            "--terminate-after-commit-event", Guid.Empty.ToString("D")
                        }).ToArray(),
                        fixture.Concat(new[]
                        {
                            "--terminate-after-commit-event", string.Empty
                        }).ToArray()
                    };

                    foreach (string[] arguments in cases)
                    {
                        PostgresServerExitEvidence rejected =
                            await PostgresServerProcess.RunRejectedAsync(arguments).ConfigureAwait(false);
                        Equal(2, rejected.ExitCode, "rejected process exit code");
                        Check(!rejected.ListenerPublished,
                            "Rejected process published a listener before validating termination flags.");
                        Check(!rejected.OutputContains(eventText) &&
                              !rejected.OutputContains(eventText.ToUpperInvariant()),
                            "Rejected process output exposed a termination event value.");
                    }
                }).ConfigureAwait(false);
            });

            Add("crash", "Termination before commit rolls back every durable mutation and clean retry accepts once", async () =>
            {
                CrashRunnerContext context = ReadCrashRunnerContext();
                await WithCrashClusterAsync(context, async cluster =>
                {
                    string content = CopyCanonicalContent(
                        context.ServerRoot, cluster.RunDirectory, "before-commit-content");
                    Guid eventId = CrashGuid(5101);
                    Guid ticketId;
                    await using (PostgresServerProcess setup = await PostgresServerProcess.StartAsync(
                        cluster, content, PostgresServerFault.None, Guid.Empty).ConfigureAwait(false))
                    {
                        ticketId = await CrashIssueTicketIdAsync(
                            setup, SyntheticProfiles.ProfileA, "PUZ-001").ConfigureAwait(false);
                    }

                    CrashDatabaseSnapshot before;
                    await using (NpgsqlDataSource dataSource = cluster.CreateDataSource())
                    {
                        before = await ReadCrashSnapshotAsync(
                            dataSource, SyntheticProfiles.ProfileA, ticketId, eventId).ConfigureAwait(false);
                    }

                    PostgresServerExitEvidence exit;
                    await using (PostgresServerProcess crashing = await PostgresServerProcess.StartAsync(
                        cluster, content, PostgresServerFault.BeforeCommit, eventId).ConfigureAwait(false))
                    {
                        exit = await CompleteAndRequireTerminationAsync(
                            crashing,
                            eventId,
                            SyntheticProfiles.ProfileA,
                            ticketId,
                            "PUZ-001").ConfigureAwait(false);
                        Equal(91, exit.ExitCode, "before-commit process exit code");
                        Check(!exit.OutputContains(eventId.ToString("D")),
                            "Before-commit process output exposed the termination event value.");
                    }

                    CrashDatabaseSnapshot rolledBack;
                    await using (NpgsqlDataSource dataSource = cluster.CreateDataSource())
                    {
                        rolledBack = await ReadCrashSnapshotAsync(
                            dataSource, SyntheticProfiles.ProfileA, ticketId, eventId).ConfigureAwait(false);
                    }
                    Equal(before.ProfileRevision, rolledBack.ProfileRevision, "rollback profile revision");
                    Equal(before.ProfileStateJson, rolledBack.ProfileStateJson, "rollback profile state");
                    Equal<Guid?>(null, rolledBack.CompletedEventId, "rollback ticket completion");
                    Equal(0L, rolledBack.ReceiptCount, "rollback receipt rows");
                    Equal(0L, rolledBack.OutboxCount, "rollback outbox rows");
                    Equal<Guid?>(null, rolledBack.ReceiptId, "rollback receipt id");

                    Guid receiptId;
                    await using (PostgresServerProcess retry = await PostgresServerProcess.StartAsync(
                        cluster, content, PostgresServerFault.None, Guid.Empty).ConfigureAwait(false))
                    {
                        HttpFixtureResult accepted = await retry.CompleteAsync(
                            eventId,
                            SyntheticProfiles.ProfileA,
                            ticketId,
                            "PUZ-001",
                            PostgresServerProcess.Solution("PUZ-001")).ConfigureAwait(false);
                        PersistenceStatus(HttpStatusCode.OK, accepted, "before-commit clean retry");
                        JsonElement receipt = CrashJsonObject(accepted);
                        receiptId = CrashJsonGuid(receipt, "receipt_id");
                        Equal(40L, CrashJsonInt64(receipt, "xp_delta"), "before-commit retry xp");
                        Equal(3L, CrashJsonInt64(receipt, "sparks_delta"), "before-commit retry sparks");
                        Equal(2L, CrashJsonInt64(receipt, "state_revision"),
                            "before-commit retry revision");
                    }

                    CrashDatabaseSnapshot acceptedState;
                    await using (NpgsqlDataSource dataSource = cluster.CreateDataSource())
                    {
                        acceptedState = await ReadCrashSnapshotAsync(
                            dataSource, SyntheticProfiles.ProfileA, ticketId, eventId).ConfigureAwait(false);
                    }
                    Equal(2L, acceptedState.ProfileRevision, "before-commit accepted revision");
                    Equal(eventId, acceptedState.CompletedEventId, "before-commit accepted ticket event");
                    Equal(1L, acceptedState.ReceiptCount, "before-commit accepted receipt rows");
                    Equal(1L, acceptedState.OutboxCount, "before-commit accepted outbox rows");
                    Equal(receiptId, acceptedState.ReceiptId, "before-commit accepted receipt id");
                    Equal(40L, acceptedState.ReceiptXp, "before-commit accepted receipt xp");
                    Equal(3L, acceptedState.ReceiptSparks, "before-commit accepted receipt sparks");

                    WriteCrashEvidence(Path.Combine(cluster.RunDirectory, "crash-before-commit.json"), new
                    {
                        proof = "process_termination_before_commit_rollback",
                        child_process_id = exit.ProcessId,
                        child_start_time_utc = exit.StartTimeUtc,
                        child_exit_time_utc = exit.ExitTimeUtc,
                        child_exit_code = exit.ExitCode,
                        rollback_revision = rolledBack.ProfileRevision,
                        rollback_receipt_count = rolledBack.ReceiptCount,
                        rollback_outbox_count = rolledBack.OutboxCount,
                        retry_receipt_id = receiptId,
                        final_revision = acceptedState.ProfileRevision,
                        final_receipt_count = acceptedState.ReceiptCount,
                        final_outbox_count = acceptedState.OutboxCount
                    });
                    Console.WriteLine(
                        "CRASH_BEFORE process_id=" + exit.ProcessId.ToString(CultureInfo.InvariantCulture) +
                        " start_utc=" + exit.StartTimeUtc.ToString("O", CultureInfo.InvariantCulture) +
                        " exit_utc=" + exit.ExitTimeUtc.ToString("O", CultureInfo.InvariantCulture) +
                        " exit_code=" + exit.ExitCode.ToString(CultureInfo.InvariantCulture));
                }).ConfigureAwait(false);
            });

            Add("crash", "Termination after commit preserves one receipt and clean retry returns its exact id", async () =>
            {
                CrashRunnerContext context = ReadCrashRunnerContext();
                await WithCrashClusterAsync(context, async cluster =>
                {
                    string content = CopyCanonicalContent(
                        context.ServerRoot, cluster.RunDirectory, "after-commit-content");
                    Guid eventId = CrashGuid(5201);
                    Guid ticketId;
                    await using (PostgresServerProcess setup = await PostgresServerProcess.StartAsync(
                        cluster, content, PostgresServerFault.None, Guid.Empty).ConfigureAwait(false))
                    {
                        ticketId = await CrashIssueTicketIdAsync(
                            setup, SyntheticProfiles.ProfileA, "PUZ-001").ConfigureAwait(false);
                    }

                    PostgresServerExitEvidence exit;
                    await using (PostgresServerProcess crashing = await PostgresServerProcess.StartAsync(
                        cluster, content, PostgresServerFault.AfterCommit, eventId).ConfigureAwait(false))
                    {
                        exit = await CompleteAndRequireTerminationAsync(
                            crashing,
                            eventId,
                            SyntheticProfiles.ProfileA,
                            ticketId,
                            "PUZ-001").ConfigureAwait(false);
                        Equal(92, exit.ExitCode, "after-commit process exit code");
                        Check(!exit.OutputContains(eventId.ToString("D")),
                            "After-commit process output exposed the termination event value.");
                    }

                    CrashDatabaseSnapshot committed;
                    await using (NpgsqlDataSource dataSource = cluster.CreateDataSource())
                    {
                        committed = await ReadCrashSnapshotAsync(
                            dataSource, SyntheticProfiles.ProfileA, ticketId, eventId).ConfigureAwait(false);
                    }
                    Equal(2L, committed.ProfileRevision, "after-commit profile revision");
                    Equal(eventId, committed.CompletedEventId, "after-commit ticket event");
                    Equal(1L, committed.ReceiptCount, "after-commit receipt rows");
                    Equal(1L, committed.OutboxCount, "after-commit outbox rows");
                    Check(committed.ReceiptId.HasValue, "After-commit durable receipt id is missing.");
                    Equal(40L, committed.ReceiptXp, "after-commit receipt xp");
                    Equal(3L, committed.ReceiptSparks, "after-commit receipt sparks");
                    Equal(2L, committed.ReceiptStateRevision, "after-commit receipt revision");

                    Guid retryReceiptId;
                    await using (PostgresServerProcess retry = await PostgresServerProcess.StartAsync(
                        cluster, content, PostgresServerFault.None, Guid.Empty).ConfigureAwait(false))
                    {
                        HttpFixtureResult response = await retry.CompleteAsync(
                            eventId,
                            SyntheticProfiles.ProfileA,
                            ticketId,
                            "PUZ-001",
                            PostgresServerProcess.Solution("PUZ-001")).ConfigureAwait(false);
                        PersistenceStatus(HttpStatusCode.OK, response, "after-commit clean retry");
                        JsonElement receipt = CrashJsonObject(response);
                        retryReceiptId = CrashJsonGuid(receipt, "receipt_id");
                        Equal(committed.ReceiptId!.Value, retryReceiptId, "after-commit immutable receipt id");
                        Equal(40L, CrashJsonInt64(receipt, "xp_delta"), "after-commit retry xp");
                        Equal(3L, CrashJsonInt64(receipt, "sparks_delta"), "after-commit retry sparks");
                        Equal(2L, CrashJsonInt64(receipt, "state_revision"),
                            "after-commit retry revision");
                    }

                    CrashDatabaseSnapshot retried;
                    await using (NpgsqlDataSource dataSource = cluster.CreateDataSource())
                    {
                        retried = await ReadCrashSnapshotAsync(
                            dataSource, SyntheticProfiles.ProfileA, ticketId, eventId).ConfigureAwait(false);
                    }
                    Equal(committed.ProfileRevision, retried.ProfileRevision, "after-commit retry revision");
                    Equal(committed.ProfileStateJson, retried.ProfileStateJson, "after-commit retry state");
                    Equal(1L, retried.ReceiptCount, "after-commit retry receipt rows");
                    Equal(1L, retried.OutboxCount, "after-commit retry outbox rows");
                    Equal(retryReceiptId, retried.ReceiptId, "after-commit retry DB receipt id");

                    WriteCrashEvidence(Path.Combine(cluster.RunDirectory, "crash-after-commit.json"), new
                    {
                        proof = "process_termination_after_commit_idempotent_retry",
                        child_process_id = exit.ProcessId,
                        child_start_time_utc = exit.StartTimeUtc,
                        child_exit_time_utc = exit.ExitTimeUtc,
                        child_exit_code = exit.ExitCode,
                        durable_receipt_id = committed.ReceiptId,
                        committed_revision = committed.ProfileRevision,
                        committed_receipt_count = committed.ReceiptCount,
                        committed_outbox_count = committed.OutboxCount,
                        retry_receipt_id = retryReceiptId,
                        retry_revision = retried.ProfileRevision
                    });
                    Console.WriteLine(
                        "CRASH_AFTER process_id=" + exit.ProcessId.ToString(CultureInfo.InvariantCulture) +
                        " start_utc=" + exit.StartTimeUtc.ToString("O", CultureInfo.InvariantCulture) +
                        " exit_utc=" + exit.ExitTimeUtc.ToString("O", CultureInfo.InvariantCulture) +
                        " exit_code=" + exit.ExitCode.ToString(CultureInfo.InvariantCulture));
                }).ConfigureAwait(false);
            });

            Add("crash", "Stopped-no-current Dispose is terminal after immediate-stop evidence failure", async () =>
            {
                CrashRunnerContext context = ReadCrashRunnerContext();
                PostgresTestCluster cluster = await PostgresTestCluster.StartAsync(
                    context.ServerRoot,
                    context.PostgresBin,
                    context.RunRoot,
                    Guid.NewGuid(),
                    CancellationToken.None).ConfigureAwait(false);
                int oldProcessId = cluster.PostmasterPid;
                DateTime oldStartTimeUtc = cluster.PostmasterStartTimeUtc;
                await using (NpgsqlDataSource dataSource = cluster.CreateDataSource())
                {
                    await PostgresSchema.ApplyAsync(
                        dataSource, cluster.FixtureMarker, CancellationToken.None).ConfigureAwait(false);
                }
                string immediateEvidencePath = Path.Combine(
                    cluster.RunDirectory, "lifecycle-immediate-stop.json");
                File.WriteAllText(immediateEvidencePath, "occupied by stopped-no-current RED check");

                Exception? restartError = null;
                try
                {
                    await cluster.RestartImmediateAsync(CancellationToken.None).ConfigureAwait(false);
                }
                catch (Exception error)
                {
                    restartError = error;
                }
                if (restartError is not IOException)
                {
                    throw new InvalidOperationException(
                        "Expected immediate-stop evidence CreateNew failure after old process exit; got " +
                        (restartError == null
                            ? "no error"
                            : restartError.GetType().Name + ": " + restartError.Message));
                }
                Check(!File.Exists(Path.Combine(cluster.DataDirectory, "postmaster.pid")),
                    "Stopped-no-current path retained postmaster.pid.");
                Check(CrashProcessIdentityIsAbsent(oldProcessId, oldStartTimeUtc),
                    "Stopped-no-current path retained the old captured postmaster.");
                VerifyCrashPortCanRebind(cluster.Port);

                Exception? disposeError = null;
                try
                {
                    await cluster.DisposeAsync().ConfigureAwait(false);
                    await cluster.DisposeAsync().ConfigureAwait(false);
                }
                catch (Exception error)
                {
                    disposeError = error;
                }
                if (disposeError != null)
                    throw new InvalidOperationException(
                        "Stopped-no-current Dispose failed after old postmaster exit: " + disposeError.Message,
                        disposeError);
                Check(cluster.CapturedPostmasterExited,
                    "Stopped-no-current Dispose did not preserve captured exit proof.");
                Check(cluster.PortRebindVerified,
                    "Stopped-no-current Dispose did not preserve port rebind proof.");
                Check(cluster.CleanupIdentityPreserved,
                    "Stopped-no-current Dispose did not preserve identity proof.");
            });

            Add("crash", "Successful restart reported nonzero fast-stops the proven new postmaster", async () =>
            {
                CrashRunnerContext context = ReadCrashRunnerContext();
                PostgresTestCluster cluster = await StartCrashSchemaClusterAsync(context).ConfigureAwait(false);
                var seam = new PostgresImmediateRestartTestSeam(
                    forceNonzeroAfterSuccessfulRestart: true,
                    forcePostCaptureVerificationFailure: false);
                Exception? restartError = null;
                try
                {
                    await cluster.RestartImmediateAsync(CancellationToken.None, seam).ConfigureAwait(false);
                }
                catch (Exception error)
                {
                    restartError = error;
                }
                Check(restartError != null,
                    "Expected deterministic nonzero restart result.");
                string restartText = restartError!.ToString();
                Check(restartText.Contains(
                    "deterministic nonzero pg_ctl restart result", StringComparison.Ordinal),
                    "Original deterministic restart error was not preserved.");
                Check(restartText.Contains(
                    "exact-identity fast cleanup completed", StringComparison.Ordinal),
                    "Successful new-postmaster cleanup outcome was not preserved.");
                AssertFailedRestartCleanup(cluster, "start_result_nonzero");
                await cluster.DisposeAsync().ConfigureAwait(false);
                await cluster.DisposeAsync().ConfigureAwait(false);
            });

            Add("crash", "Post-capture verification failure fast-stops the proven new postmaster", async () =>
            {
                CrashRunnerContext context = ReadCrashRunnerContext();
                PostgresTestCluster cluster = await StartCrashSchemaClusterAsync(context).ConfigureAwait(false);
                var seam = new PostgresImmediateRestartTestSeam(
                    forceNonzeroAfterSuccessfulRestart: false,
                    forcePostCaptureVerificationFailure: true);
                Exception? restartError = null;
                try
                {
                    await cluster.RestartImmediateAsync(CancellationToken.None, seam).ConfigureAwait(false);
                }
                catch (Exception error)
                {
                    restartError = error;
                }
                Check(restartError != null,
                    "Expected deterministic post-capture verification failure.");
                string restartText = restartError!.ToString();
                Check(restartText.Contains(
                    "deterministic post-capture restart verification failure", StringComparison.Ordinal),
                    "Original deterministic post-capture error was not preserved.");
                Check(restartText.Contains(
                    "exact-identity fast cleanup completed", StringComparison.Ordinal),
                    "Successful post-capture cleanup outcome was not preserved.");
                AssertFailedRestartCleanup(cluster, "post_capture_verification");
                await cluster.DisposeAsync().ConfigureAwait(false);
                await cluster.DisposeAsync().ConfigureAwait(false);
            });

            Add("crash", "Owned PostgreSQL immediate restart recovers committed receipt and idempotent retry", async () =>
            {
                CrashRunnerContext context = ReadCrashRunnerContext();
                await WithCrashClusterAsync(context, async cluster =>
                {
                    string content = CopyCanonicalContent(
                        context.ServerRoot, cluster.RunDirectory, "postgres-recovery-content");
                    Guid eventId = CrashGuid(5301);
                    Guid ticketId;
                    Guid receiptId;
                    await using (PostgresServerProcess process = await PostgresServerProcess.StartAsync(
                        cluster, content, PostgresServerFault.None, Guid.Empty).ConfigureAwait(false))
                    {
                        ticketId = await CrashIssueTicketIdAsync(
                            process, SyntheticProfiles.ProfileA, "PUZ-001").ConfigureAwait(false);
                        HttpFixtureResult response = await process.CompleteAsync(
                            eventId,
                            SyntheticProfiles.ProfileA,
                            ticketId,
                            "PUZ-001",
                            PostgresServerProcess.Solution("PUZ-001")).ConfigureAwait(false);
                        PersistenceStatus(HttpStatusCode.OK, response, "pre-recovery completion");
                        receiptId = CrashJsonGuid(CrashJsonObject(response), "receipt_id");
                    }

                    CrashDatabaseSnapshot beforeRestart;
                    await using (NpgsqlDataSource dataSource = cluster.CreateDataSource())
                    {
                        beforeRestart = await ReadCrashSnapshotAsync(
                            dataSource, SyntheticProfiles.ProfileA, ticketId, eventId).ConfigureAwait(false);
                    }

                    PostgresImmediateRestartEvidence recovery = await cluster.RestartImmediateAsync(
                        CancellationToken.None).ConfigureAwait(false);
                    Check(recovery.OldProcessId != recovery.NewProcessId ||
                          recovery.OldStartTimeUtc != recovery.NewStartTimeUtc,
                        "Immediate recovery did not capture a distinct PostgreSQL process identity.");
                    Equal(cluster.DataDirectory, recovery.DataDirectory, "immediate recovery datadir");
                    Equal(cluster.Port, recovery.Port, "immediate recovery port");
                    Equal(cluster.PostgresSha256, recovery.PostgresSha256, "immediate recovery executable SHA");
                    Equal(recovery.NewProcessId, cluster.PostmasterPid, "immediate recovery current PID");
                    Equal(recovery.NewStartTimeUtc, cluster.PostmasterStartTimeUtc,
                        "immediate recovery current start time");
                    Check(File.Exists(recovery.ImmediateStopEvidencePath),
                        "Immediate-stop lifecycle evidence is missing.");
                    Check(File.Exists(recovery.RestartEvidencePath),
                        "Immediate-restart lifecycle evidence is missing.");
                    Check(File.Exists(recovery.RecoveryLogPath),
                        "Immediate-restart PostgreSQL log is missing.");
                    await cluster.VerifyIdentityAsync(CancellationToken.None).ConfigureAwait(false);
                    await cluster.VerifyDurabilityAsync(CancellationToken.None).ConfigureAwait(false);

                    await using (PostgresServerProcess retry = await PostgresServerProcess.StartAsync(
                        cluster, content, PostgresServerFault.None, Guid.Empty).ConfigureAwait(false))
                    {
                        HttpFixtureResult response = await retry.CompleteAsync(
                            eventId,
                            SyntheticProfiles.ProfileA,
                            ticketId,
                            "PUZ-001",
                            PostgresServerProcess.Solution("PUZ-001")).ConfigureAwait(false);
                        PersistenceStatus(HttpStatusCode.OK, response, "post-recovery retry");
                        JsonElement receipt = CrashJsonObject(response);
                        Equal(receiptId, CrashJsonGuid(receipt, "receipt_id"),
                            "post-recovery immutable receipt id");
                        Equal(2L, CrashJsonInt64(receipt, "state_revision"),
                            "post-recovery immutable revision");
                    }

                    CrashDatabaseSnapshot afterRestart;
                    await using (NpgsqlDataSource dataSource = cluster.CreateDataSource())
                    {
                        afterRestart = await ReadCrashSnapshotAsync(
                            dataSource, SyntheticProfiles.ProfileA, ticketId, eventId).ConfigureAwait(false);
                    }
                    Equal(beforeRestart.ProfileRevision, afterRestart.ProfileRevision,
                        "post-recovery profile revision");
                    Equal(beforeRestart.ProfileStateJson, afterRestart.ProfileStateJson,
                        "post-recovery profile state");
                    Equal(1L, afterRestart.ReceiptCount, "post-recovery receipt rows");
                    Equal(1L, afterRestart.OutboxCount, "post-recovery outbox rows");
                    Equal(receiptId, afterRestart.ReceiptId, "post-recovery DB receipt id");

                    WriteCrashEvidence(Path.Combine(cluster.RunDirectory, "crash-postgres-recovery.json"), new
                    {
                        proof = "process_level_postgresql_immediate_recovery_not_physical_power_loss",
                        data_directory = recovery.DataDirectory,
                        port = recovery.Port,
                        postgres_sha256 = recovery.PostgresSha256,
                        old_postmaster_pid = recovery.OldProcessId,
                        old_postmaster_start_time_utc = recovery.OldStartTimeUtc,
                        immediate_stop_time_utc = recovery.ImmediateStopTimeUtc,
                        new_postmaster_pid = recovery.NewProcessId,
                        new_postmaster_start_time_utc = recovery.NewStartTimeUtc,
                        recovery_log_path = recovery.RecoveryLogPath,
                        receipt_id = receiptId,
                        final_revision = afterRestart.ProfileRevision,
                        final_receipt_count = afterRestart.ReceiptCount,
                        final_outbox_count = afterRestart.OutboxCount
                    });
                    Console.WriteLine(
                        "PG_IMMEDIATE_RECOVERY old_pid=" +
                        recovery.OldProcessId.ToString(CultureInfo.InvariantCulture) +
                        " old_start_utc=" + recovery.OldStartTimeUtc.ToString("O", CultureInfo.InvariantCulture) +
                        " new_pid=" + recovery.NewProcessId.ToString(CultureInfo.InvariantCulture) +
                        " new_start_utc=" + recovery.NewStartTimeUtc.ToString("O", CultureInfo.InvariantCulture) +
                        " port=" + recovery.Port.ToString(CultureInfo.InvariantCulture));
                }).ConfigureAwait(false);
            });
        }

        private static CrashRunnerContext ReadCrashRunnerContext()
        {
            string[] args = Environment.GetCommandLineArgs().Skip(1).ToArray();
            RunnerOptions options = ParseArguments(args);
            if (!string.Equals(options.Group, "crash", StringComparison.Ordinal))
                throw new InvalidOperationException("Crash runner context is available only for the crash group.");
            if (string.IsNullOrWhiteSpace(options.PostgresBin))
                throw new ArgumentException("crash requires --postgres-bin.");
            if (string.IsNullOrWhiteSpace(options.RunRoot))
                throw new ArgumentException("crash requires --run-root.");
            return new CrashRunnerContext(
                ServerRoot(),
                Path.GetFullPath(options.PostgresBin),
                Path.GetFullPath(options.RunRoot));
        }

        private static async Task WithCrashClusterAsync(
            CrashRunnerContext context,
            Func<PostgresTestCluster, Task> body)
        {
            PostgresTestCluster cluster = await PostgresTestCluster.StartAsync(
                context.ServerRoot,
                context.PostgresBin,
                context.RunRoot,
                Guid.NewGuid(),
                CancellationToken.None).ConfigureAwait(false);
            Exception? bodyError = null;
            try
            {
                await cluster.VerifyIdentityAsync(CancellationToken.None).ConfigureAwait(false);
                await cluster.VerifyDurabilityAsync(CancellationToken.None).ConfigureAwait(false);
                await body(cluster).ConfigureAwait(false);
            }
            catch (Exception error)
            {
                bodyError = error;
            }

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
                throw new AggregateException(
                    "Crash body and owned PostgreSQL cleanup both failed.", bodyError, cleanupError);
            if (bodyError != null) ExceptionDispatchInfo.Capture(bodyError).Throw();
            if (cleanupError != null) ExceptionDispatchInfo.Capture(cleanupError).Throw();
            Check(cluster.CapturedPostmasterExited,
                "Crash cleanup left the current captured postmaster alive.");
            Check(cluster.PortRebindVerified,
                "Crash cleanup did not prove final owned port rebind.");
            Check(cluster.CleanupIdentityPreserved,
                "Crash cleanup did not preserve final exact process identity.");
        }

        private static async Task<PostgresServerExitEvidence> CompleteAndRequireTerminationAsync(
            PostgresServerProcess process,
            Guid eventId,
            Guid profileId,
            Guid ticketId,
            string puzzleId)
        {
            Exception? requestFailure = null;
            HttpFixtureResult? unexpectedResponse = null;
            try
            {
                unexpectedResponse = await process.CompleteAsync(
                    eventId,
                    profileId,
                    ticketId,
                    puzzleId,
                    PostgresServerProcess.Solution(puzzleId)).ConfigureAwait(false);
            }
            catch (HttpRequestException error)
            {
                requestFailure = error;
            }
            catch (TaskCanceledException error)
            {
                requestFailure = error;
            }

            if (unexpectedResponse != null)
                throw new InvalidOperationException(
                    "Faulted ReceiptPrototype child returned an HTTP response instead of terminating.");
            Check(requestFailure != null,
                "Faulted ReceiptPrototype child did not interrupt the HTTP request.");
            return await process.WaitForExitAsync(TimeSpan.FromSeconds(20)).ConfigureAwait(false);
        }

        private static async Task<PostgresTestCluster> StartCrashSchemaClusterAsync(
            CrashRunnerContext context)
        {
            PostgresTestCluster cluster = await PostgresTestCluster.StartAsync(
                context.ServerRoot,
                context.PostgresBin,
                context.RunRoot,
                Guid.NewGuid(),
                CancellationToken.None).ConfigureAwait(false);
            try
            {
                await using NpgsqlDataSource dataSource = cluster.CreateDataSource();
                await PostgresSchema.ApplyAsync(
                    dataSource, cluster.FixtureMarker, CancellationToken.None).ConfigureAwait(false);
                return cluster;
            }
            catch
            {
                await cluster.DisposeAsync().ConfigureAwait(false);
                throw;
            }
        }

        private static void AssertFailedRestartCleanup(
            PostgresTestCluster cluster,
            string expectedFailureStage)
        {
            string evidencePath = Path.Combine(
                cluster.RunDirectory, "lifecycle-restart-failure-cleanup.json");
            Check(File.Exists(evidencePath),
                "Failed-restart cleanup evidence is missing.");
            using JsonDocument evidence = JsonDocument.Parse(File.ReadAllText(evidencePath));
            JsonElement root = evidence.RootElement;
            Equal(expectedFailureStage, root.GetProperty("failure_stage").GetString(),
                "failed-restart stage");
            Equal("fast", root.GetProperty("cleanup_mode").GetString(),
                "failed-restart cleanup mode");
            Equal(true, root.GetProperty("captured_postmaster_exited").GetBoolean(),
                "failed-restart captured exit");
            Equal(true, root.GetProperty("postmaster_pid_removed").GetBoolean(),
                "failed-restart pidfile removal");
            Equal(true, root.GetProperty("port_rebind_verified").GetBoolean(),
                "failed-restart port rebind");
            Equal(true, root.GetProperty("ownership_identity_preserved").GetBoolean(),
                "failed-restart identity proof");
            int processId = root.GetProperty("new_postmaster_pid").GetInt32();
            DateTime startTimeUtc = root.GetProperty("new_postmaster_start_time_utc").GetDateTime();
            Check(CrashProcessIdentityIsAbsent(processId, startTimeUtc),
                "Failed-restart cleanup left the proven new postmaster alive.");
            Check(!File.Exists(Path.Combine(cluster.DataDirectory, "postmaster.pid")),
                "Failed-restart cleanup left postmaster.pid.");
            VerifyCrashPortCanRebind(cluster.Port);
        }

        private static async Task<Guid> CrashIssueTicketIdAsync(
            PostgresServerProcess process,
            Guid profileId,
            string puzzleId)
        {
            HttpFixtureResult response = await process.TicketAsync(profileId, puzzleId).ConfigureAwait(false);
            PersistenceStatus(HttpStatusCode.Created, response, "crash ticket " + puzzleId);
            return CrashJsonGuid(CrashJsonObject(response), "ticket_id");
        }

        private static async Task<CrashDatabaseSnapshot> ReadCrashSnapshotAsync(
            NpgsqlDataSource dataSource,
            Guid profileId,
            Guid ticketId,
            Guid eventId)
        {
            const string sql =
                "SELECT p.revision, p.state_json, t.completed_event_id, " +
                "(SELECT count(*) FROM dvoroviki_receipt.receipts AS r " +
                " WHERE r.profile_id = @profile_id AND r.event_id = @event_id), " +
                "(SELECT count(*) FROM dvoroviki_receipt.outbox AS o " +
                " JOIN dvoroviki_receipt.receipts AS r ON r.receipt_id = o.receipt_id " +
                " WHERE r.profile_id = @profile_id AND r.event_id = @event_id), " +
                "(SELECT r.receipt_id FROM dvoroviki_receipt.receipts AS r " +
                " WHERE r.profile_id = @profile_id AND r.event_id = @event_id), " +
                "(SELECT (r.receipt_json ->> 'xp_delta')::bigint FROM dvoroviki_receipt.receipts AS r " +
                " WHERE r.profile_id = @profile_id AND r.event_id = @event_id), " +
                "(SELECT (r.receipt_json ->> 'sparks_delta')::bigint FROM dvoroviki_receipt.receipts AS r " +
                " WHERE r.profile_id = @profile_id AND r.event_id = @event_id), " +
                "(SELECT r.state_revision FROM dvoroviki_receipt.receipts AS r " +
                " WHERE r.profile_id = @profile_id AND r.event_id = @event_id) " +
                "FROM dvoroviki_receipt.profiles AS p " +
                "JOIN dvoroviki_receipt.tickets AS t ON t.ticket_id = @ticket_id " +
                "WHERE p.profile_id = @profile_id AND t.profile_id = p.profile_id";
            await using NpgsqlCommand command = dataSource.CreateCommand(sql);
            command.Parameters.Add(new NpgsqlParameter<Guid>("profile_id", profileId));
            command.Parameters.Add(new NpgsqlParameter<Guid>("event_id", eventId));
            command.Parameters.Add(new NpgsqlParameter<Guid>("ticket_id", ticketId));
            await using NpgsqlDataReader reader = await command.ExecuteReaderAsync(CancellationToken.None)
                .ConfigureAwait(false);
            Check(await reader.ReadAsync(CancellationToken.None).ConfigureAwait(false),
                "Crash snapshot query returned no row.");
            var result = new CrashDatabaseSnapshot(
                reader.GetInt64(0),
                reader.GetString(1),
                reader.IsDBNull(2) ? (Guid?)null : reader.GetGuid(2),
                reader.GetInt64(3),
                reader.GetInt64(4),
                reader.IsDBNull(5) ? (Guid?)null : reader.GetGuid(5),
                reader.IsDBNull(6) ? (long?)null : reader.GetInt64(6),
                reader.IsDBNull(7) ? (long?)null : reader.GetInt64(7),
                reader.IsDBNull(8) ? (long?)null : reader.GetInt64(8));
            Check(!await reader.ReadAsync(CancellationToken.None).ConfigureAwait(false),
                "Crash snapshot query returned more than one row.");
            return result;
        }

        private static string[] BuildFixtureArguments(int port, Guid marker, string contentDirectory) =>
            new[]
            {
                "--storage", "postgres-fixture",
                "--postgres-port", port.ToString(CultureInfo.InvariantCulture),
                "--postgres-database", "postgres",
                "--postgres-user", "dvoroviki_fixture",
                "--postgres-marker", marker.ToString("D"),
                "--fixture-content-directory", Path.GetFullPath(contentDirectory)
            };

        private static JsonElement CrashJsonObject(HttpFixtureResult response)
        {
            using JsonDocument document = JsonDocument.Parse(response.Body);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
                throw new InvalidOperationException("Crash HTTP response is not a JSON object.");
            return document.RootElement.Clone();
        }

        private static Guid CrashJsonGuid(JsonElement value, string name)
        {
            if (!value.TryGetProperty(name, out JsonElement property) || !property.TryGetGuid(out Guid result))
                throw new InvalidOperationException("Crash HTTP response is missing GUID property " + name + ".");
            return result;
        }

        private static long CrashJsonInt64(JsonElement value, string name)
        {
            if (!value.TryGetProperty(name, out JsonElement property) || !property.TryGetInt64(out long result))
                throw new InvalidOperationException("Crash HTTP response is missing integer property " + name + ".");
            return result;
        }

        private static Guid CrashGuid(int value) =>
            Guid.Parse($"00000000-0000-4000-8000-{value:000000000000}");

        private static bool CrashProcessIdentityIsAbsent(int processId, DateTime startTimeUtc)
        {
            try
            {
                using Process process = Process.GetProcessById(processId);
                return process.StartTime.ToUniversalTime() != startTimeUtc;
            }
            catch (ArgumentException)
            {
                return true;
            }
        }

        private static void VerifyCrashPortCanRebind(int port)
        {
            var listener = new TcpListener(IPAddress.Loopback, port);
            try
            {
                listener.Start();
            }
            finally
            {
                listener.Stop();
            }
        }

        private static void WriteCrashEvidence<T>(string path, T value)
        {
            using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            JsonSerializer.Serialize(stream, value, new JsonSerializerOptions { WriteIndented = true });
        }

        private sealed class CrashRunnerContext
        {
            internal CrashRunnerContext(string serverRoot, string postgresBin, string runRoot)
            {
                ServerRoot = serverRoot;
                PostgresBin = postgresBin;
                RunRoot = runRoot;
            }

            internal string ServerRoot { get; }
            internal string PostgresBin { get; }
            internal string RunRoot { get; }
        }

        private sealed class CrashDatabaseSnapshot
        {
            internal CrashDatabaseSnapshot(
                long profileRevision,
                string profileStateJson,
                Guid? completedEventId,
                long receiptCount,
                long outboxCount,
                Guid? receiptId,
                long? receiptXp,
                long? receiptSparks,
                long? receiptStateRevision)
            {
                ProfileRevision = profileRevision;
                ProfileStateJson = profileStateJson;
                CompletedEventId = completedEventId;
                ReceiptCount = receiptCount;
                OutboxCount = outboxCount;
                ReceiptId = receiptId;
                ReceiptXp = receiptXp;
                ReceiptSparks = receiptSparks;
                ReceiptStateRevision = receiptStateRevision;
            }

            internal long ProfileRevision { get; }
            internal string ProfileStateJson { get; }
            internal Guid? CompletedEventId { get; }
            internal long ReceiptCount { get; }
            internal long OutboxCount { get; }
            internal Guid? ReceiptId { get; }
            internal long? ReceiptXp { get; }
            internal long? ReceiptSparks { get; }
            internal long? ReceiptStateRevision { get; }
        }
    }
}
