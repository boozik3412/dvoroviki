using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Runtime.ExceptionServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Npgsql;

namespace Dvoroviki.ReceiptPrototype.PostgresChecks
{
    internal sealed class PostgresTestClusterStartTestSeam
    {
        internal PostgresTestClusterStartTestSeam(
            bool forceNonzeroAfterSuccessfulStart,
            TimeSpan? holdPostmasterPidFileExclusiveAfterSuccessfulStart = null)
        {
            TimeSpan holdDuration = holdPostmasterPidFileExclusiveAfterSuccessfulStart ?? TimeSpan.Zero;
            if (holdDuration < TimeSpan.Zero || holdDuration > TimeSpan.FromSeconds(2))
                throw new ArgumentOutOfRangeException(nameof(holdPostmasterPidFileExclusiveAfterSuccessfulStart));
            ForceNonzeroAfterSuccessfulStart = forceNonzeroAfterSuccessfulStart;
            HoldPostmasterPidFileExclusiveAfterSuccessfulStart = holdDuration;
        }

        internal bool ForceNonzeroAfterSuccessfulStart { get; }
        internal TimeSpan HoldPostmasterPidFileExclusiveAfterSuccessfulStart { get; }
        internal bool ExclusivePostmasterPidFileLeaseAcquired { get; private set; }

        internal async Task<Task> BeginPostmasterPidFileHoldIfRequestedAsync(
            string path,
            CancellationToken cancellationToken)
        {
            if (HoldPostmasterPidFileExclusiveAfterSuccessfulStart == TimeSpan.Zero)
                return Task.CompletedTask;

            Stopwatch wait = Stopwatch.StartNew();
            while (wait.Elapsed < TimeSpan.FromSeconds(2))
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None);
                    ExclusivePostmasterPidFileLeaseAcquired = true;
                    return ReleaseAsync(stream, HoldPostmasterPidFileExclusiveAfterSuccessfulStart);
                }
                catch (IOException)
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(25), cancellationToken).ConfigureAwait(false);
                }
            }
            return Task.CompletedTask;
        }

        private static async Task ReleaseAsync(FileStream stream, TimeSpan holdDuration)
        {
            try
            {
                await Task.Delay(holdDuration).ConfigureAwait(false);
            }
            finally
            {
                stream.Dispose();
            }
        }
    }

    internal sealed class PostgresImmediateRestartEvidence
    {
        internal PostgresImmediateRestartEvidence(
            string dataDirectory,
            int port,
            string postgresSha256,
            int oldProcessId,
            DateTime oldStartTimeUtc,
            DateTime immediateStopTimeUtc,
            int newProcessId,
            DateTime newStartTimeUtc,
            string recoveryLogPath,
            string immediateStopEvidencePath,
            string restartEvidencePath)
        {
            DataDirectory = dataDirectory;
            Port = port;
            PostgresSha256 = postgresSha256;
            OldProcessId = oldProcessId;
            OldStartTimeUtc = oldStartTimeUtc;
            ImmediateStopTimeUtc = immediateStopTimeUtc;
            NewProcessId = newProcessId;
            NewStartTimeUtc = newStartTimeUtc;
            RecoveryLogPath = recoveryLogPath;
            ImmediateStopEvidencePath = immediateStopEvidencePath;
            RestartEvidencePath = restartEvidencePath;
        }

        internal string DataDirectory { get; }
        internal int Port { get; }
        internal string PostgresSha256 { get; }
        internal int OldProcessId { get; }
        internal DateTime OldStartTimeUtc { get; }
        internal DateTime ImmediateStopTimeUtc { get; }
        internal int NewProcessId { get; }
        internal DateTime NewStartTimeUtc { get; }
        internal string RecoveryLogPath { get; }
        internal string ImmediateStopEvidencePath { get; }
        internal string RestartEvidencePath { get; }
    }

    internal sealed class PostgresImmediateRestartTestSeam
    {
        internal PostgresImmediateRestartTestSeam(
            bool forceNonzeroAfterSuccessfulRestart,
            bool forcePostCaptureVerificationFailure)
        {
            if (forceNonzeroAfterSuccessfulRestart && forcePostCaptureVerificationFailure)
                throw new ArgumentException("Only one immediate-restart failure seam may be enabled.");
            ForceNonzeroAfterSuccessfulRestart = forceNonzeroAfterSuccessfulRestart;
            ForcePostCaptureVerificationFailure = forcePostCaptureVerificationFailure;
        }

        internal bool ForceNonzeroAfterSuccessfulRestart { get; }
        internal bool ForcePostCaptureVerificationFailure { get; }
    }

    internal enum PostgresClusterLifecyclePhase
    {
        RunningOld,
        StoppedNoCurrent,
        RestartIdentityUnproven,
        RunningNew
    }

    internal sealed class PostgresTestCluster : IAsyncDisposable
    {
        private const string FixtureDatabase = "postgres";
        private const string FixtureUsername = "dvoroviki_fixture";
        private const string MarkerFileName = "dvoroviki-owned-cluster.json";
        private static readonly TimeSpan PostmasterIdentityReadTimeout = TimeSpan.FromSeconds(5);
        private static readonly TimeSpan PostmasterIdentityRetryDelay = TimeSpan.FromMilliseconds(50);
        private static readonly string[] PostgreSqlEnvironmentKeys =
        {
            "PGHOST",
            "PGHOSTADDR",
            "PGPORT",
            "PGDATABASE",
            "PGUSER",
            "PGPASSWORD",
            "PGPASSFILE",
            "PGSERVICE",
            "PGSERVICEFILE",
            "PGOPTIONS",
            "PGAPPNAME",
            "PGSSLMODE",
            "PGSSLROOTCERT",
            "PGSSLCERT",
            "PGSSLKEY"
        };

        private readonly string postgresBin;
        private readonly string pgCtlPath;
        private readonly string runMarkerPath;
        private readonly string dataMarkerPath;
        private Process? postmasterProcess;
        private PostgresClusterLifecyclePhase lifecyclePhase;
        private int cleanupState;
        private int lifecycleTransition;

        private PostgresTestCluster(
            string postgresBin,
            string pgCtlPath,
            string runDirectory,
            string dataDirectory,
            string logPath,
            Guid fixtureMarker,
            int port,
            string postgresSha256,
            Process postmasterProcess,
            DateTime postmasterStartTimeUtc)
        {
            this.postgresBin = postgresBin;
            this.pgCtlPath = pgCtlPath;
            RunDirectory = runDirectory;
            RunId = Path.GetFileName(runDirectory);
            DataDirectory = dataDirectory;
            LogPath = logPath;
            FixtureMarker = fixtureMarker;
            Port = port;
            PostgresSha256 = postgresSha256;
            this.postmasterProcess = postmasterProcess;
            lifecyclePhase = PostgresClusterLifecyclePhase.RunningOld;
            PostmasterPid = postmasterProcess.Id;
            PostmasterStartTimeUtc = postmasterStartTimeUtc;
            runMarkerPath = Path.Combine(runDirectory, MarkerFileName);
            dataMarkerPath = Path.Combine(dataDirectory, MarkerFileName);
        }

        internal string RunDirectory { get; }
        internal string RunId { get; }
        internal string DataDirectory { get; }
        internal string LogPath { get; private set; }
        internal Guid FixtureMarker { get; }
        internal int Port { get; }
        internal string PostgresSha256 { get; }
        internal int PostmasterPid { get; private set; }
        internal DateTime PostmasterStartTimeUtc { get; private set; }
        internal bool CapturedPostmasterExited { get; private set; }
        internal bool PortRebindVerified { get; private set; }
        internal bool CleanupIdentityPreserved { get; private set; }

        internal static async Task<PostgresTestCluster> StartAsync(
            string serverRoot,
            string postgresBin,
            string runRoot,
            Guid fixtureMarker,
            CancellationToken cancellationToken,
            PostgresTestClusterStartTestSeam? testSeam = null)
        {
            if (fixtureMarker == Guid.Empty) throw new ArgumentOutOfRangeException(nameof(fixtureMarker));
            string exactServerRoot = Path.GetFullPath(serverRoot);
            string exactPostgresBin = Path.GetFullPath(postgresBin);
            string exactRunRoot = Path.GetFullPath(runRoot);
            ValidateRunRoot(exactServerRoot, exactRunRoot);

            string lockPath = Path.Combine(exactServerRoot, "test-scripts", "postgres-toolchain-lock.json");
            PostgresToolchainLock toolchain = PostgresToolchainLock.Load(lockPath);
            toolchain.VerifyStaticContract(exactServerRoot);
            if (!string.Equals(Path.TrimEndingDirectorySeparator(exactPostgresBin),
                Path.TrimEndingDirectorySeparator(Path.GetFullPath(toolchain.PostgresBin)),
                StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("PostgreSQL bin directory does not match the pinned toolchain.");
            }

            string[] requiredExecutables =
            {
                "postgres.exe",
                "initdb.exe",
                "pg_ctl.exe",
                "pg_isready.exe",
                "psql.exe"
            };
            foreach (string executableName in requiredExecutables)
                await toolchain.VerifyExecutableAsync(executableName).ConfigureAwait(false);

            Directory.CreateDirectory(exactRunRoot);
            for (int attempt = 0; attempt < 3; attempt++)
            {
                int port = ReservePort();
                string runId = DateTime.UtcNow.ToString("yyyyMMdd-HHmmssfff", CultureInfo.InvariantCulture) +
                    "-" + Guid.NewGuid().ToString("N").Substring(0, 12);
                string runDirectory = Path.Combine(exactRunRoot, runId);
                string dataDirectory = Path.Combine(runDirectory, "data");
                try
                {
                    return await StartOnceAsync(
                        toolchain,
                        exactPostgresBin,
                        runId,
                        runDirectory,
                        dataDirectory,
                        fixtureMarker,
                        port,
                        cancellationToken,
                        testSeam).ConfigureAwait(false);
                }
                catch (PortReservationLostException) when (attempt < 2)
                {
                }
            }

            throw new InvalidOperationException("PostgreSQL could not reserve an owned non-5432 loopback port.");
        }

        internal static Task VerifyPinnedExecutableAsync(
            PostgresToolchainLock toolchain,
            string executableName,
            string expectedSha256)
        {
            if (toolchain == null) throw new ArgumentNullException(nameof(toolchain));
            return toolchain.VerifyExecutableAsync(executableName, expectedSha256);
        }

        internal static void ValidatePort(int port)
        {
            if (port < 1024 || port > 65535)
                throw new InvalidOperationException("Owned PostgreSQL port must be between 1024 and 65535.");
            if (port == 5432)
                throw new InvalidOperationException("Owned PostgreSQL port 5432 is forbidden.");
        }

        internal static void ValidateFreshRunDirectory(string runDirectory, string dataDirectory)
        {
            string exactRun = Path.GetFullPath(runDirectory);
            string exactData = Path.GetFullPath(dataDirectory);
            if (!IsWithin(exactRun, exactData))
                throw new InvalidOperationException("Owned PostgreSQL datadir must be inside its run directory.");
            if (Directory.Exists(exactRun) || File.Exists(exactRun))
                throw new InvalidOperationException("Owned PostgreSQL run directory must be absent before initialization.");
            if (Directory.Exists(exactData) || File.Exists(exactData))
                throw new InvalidOperationException("Owned PostgreSQL datadir must be absent before initialization.");
        }

        internal static void ValidateDurabilityValues(
            string fsync,
            string synchronousCommit,
            string fullPageWrites)
        {
            if (!string.Equals(fsync, "on", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("PostgreSQL fsync must be on.");
            if (!string.Equals(synchronousCommit, "on", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("PostgreSQL synchronous_commit must be on.");
            if (!string.Equals(fullPageWrites, "on", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("PostgreSQL full_page_writes must be on.");
        }

        internal NpgsqlDataSource CreateDataSource()
        {
            ThrowIfDisposed();
            RequireRunningPostmaster();
            return CreateDataSourceCore();
        }

        private NpgsqlDataSource CreateDataSourceCore()
        {
            var builder = new NpgsqlConnectionStringBuilder
            {
                Host = IPAddress.Loopback.ToString(),
                Port = Port,
                Database = FixtureDatabase,
                Username = FixtureUsername,
                SslMode = SslMode.Disable,
                IncludeErrorDetail = false,
                Timeout = 10,
                CommandTimeout = 30,
                Pooling = false
            };
            return NpgsqlDataSource.Create(builder.ConnectionString);
        }

        internal async Task VerifyIdentityAsync(CancellationToken cancellationToken)
        {
            ThrowIfDisposed();
            RequireRunningPostmaster();
            ValidateOwnershipMarkers();
            ValidatePostgresExecutableSha();
            ValidateCapturedProcessIdentity(requireRunning: true);
            PostmasterIdentity pidIdentity = await ReadPostmasterIdentityAsync(
                DataDirectory, cancellationToken).ConfigureAwait(false);
            ValidatePostmasterIdentity(pidIdentity);
            await VerifyConnectedIdentityAsync(cancellationToken).ConfigureAwait(false);
        }

        internal async Task VerifyDurabilityAsync(CancellationToken cancellationToken)
        {
            ThrowIfDisposed();
            RequireRunningPostmaster();
            await using NpgsqlDataSource dataSource = CreateDataSource();
            string fsync = await ScalarAsync<string>(dataSource, "SHOW fsync", cancellationToken).ConfigureAwait(false);
            string synchronousCommit = await ScalarAsync<string>(
                dataSource, "SHOW synchronous_commit", cancellationToken).ConfigureAwait(false);
            string fullPageWrites = await ScalarAsync<string>(
                dataSource, "SHOW full_page_writes", cancellationToken).ConfigureAwait(false);
            ValidateDurabilityValues(fsync, synchronousCommit, fullPageWrites);
        }

        internal async Task<PostgresImmediateRestartEvidence> RestartImmediateAsync(
            CancellationToken cancellationToken,
            PostgresImmediateRestartTestSeam? testSeam = null)
        {
            ThrowIfDisposed();
            if (Volatile.Read(ref cleanupState) != 0)
                throw new InvalidOperationException("Owned PostgreSQL cleanup has already started.");
            if (lifecyclePhase != PostgresClusterLifecyclePhase.RunningOld)
                throw new InvalidOperationException("Owned PostgreSQL immediate restart is not available in this lifecycle phase.");
            if (Interlocked.CompareExchange(ref lifecycleTransition, 1, 0) != 0)
                throw new InvalidOperationException("Owned PostgreSQL lifecycle transition is already in progress.");

            try
            {
                await VerifyIdentityAsync(cancellationToken).ConfigureAwait(false);
                await VerifyDatabaseMarkerAsync(cancellationToken).ConfigureAwait(false);

                int oldProcessId = PostmasterPid;
                DateTime oldStartTimeUtc = PostmasterStartTimeUtc;
                Process oldPostmaster = RequireRunningPostmaster();
                string immediateStopEvidencePath = Path.Combine(
                    RunDirectory, "lifecycle-immediate-stop.json");
                string restartEvidencePath = Path.Combine(
                    RunDirectory, "lifecycle-immediate-restart.json");

                ProcessResult stop = await RunProcessAsync(
                    pgCtlPath,
                    postgresBin,
                    new[] { "stop", "-D", DataDirectory, "-m", "immediate", "-w", "-t", "60" },
                    TimeSpan.FromSeconds(70),
                    cancellationToken).ConfigureAwait(false);
                if (stop.ExitCode != 0)
                    throw new InvalidOperationException(
                        "Owned PostgreSQL immediate stop failed: " + stop.SafeSummary());

                await WaitForCapturedExitAsync(
                    oldPostmaster,
                    TimeSpan.FromSeconds(60),
                    cancellationToken,
                    "Captured PostgreSQL postmaster did not exit after immediate stop.").ConfigureAwait(false);
                await WaitForPostmasterPidRemovalAsync(DataDirectory).ConfigureAwait(false);
                if (File.Exists(Path.Combine(DataDirectory, "postmaster.pid")))
                    throw new InvalidOperationException(
                        "Owned PostgreSQL postmaster.pid remained after immediate stop.");
                VerifyCapturedPidIsAbsent(oldProcessId, oldStartTimeUtc);
                VerifyPortCanRebind(Port);
                DateTime immediateStopTimeUtc = DateTime.UtcNow;
                MarkStoppedNoCurrent(oldPostmaster, oldProcessId, oldStartTimeUtc);
                WriteJsonCreateNew(
                    immediateStopEvidencePath,
                    new LifecycleImmediateStopEvidence(
                        RunId,
                        oldProcessId,
                        oldStartTimeUtc,
                        immediateStopTimeUtc,
                        "immediate",
                        true,
                        true,
                        true,
                        true));

                string recoveryLogPath = Path.Combine(
                    RunDirectory,
                    "postgres-recovery-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmssfff", CultureInfo.InvariantCulture) +
                    "-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".log");
                if (File.Exists(recoveryLogPath))
                    throw new InvalidOperationException("Owned PostgreSQL recovery log path was reused.");

                ProcessResult? start = null;
                Exception? startInvocationError = null;
                try
                {
                    start = await RunProcessAsync(
                        pgCtlPath,
                        postgresBin,
                        new[]
                        {
                            "start", "-D", DataDirectory,
                            "-l", recoveryLogPath,
                            "-w", "-t", "60",
                            "-o", "-h 127.0.0.1 -p " + Port.ToString(CultureInfo.InvariantCulture)
                        },
                        TimeSpan.FromSeconds(70),
                        cancellationToken,
                        captureOutput: false).ConfigureAwait(false);
                }
                catch (Exception error)
                {
                    startInvocationError = error;
                }
                if (start?.ExitCode == 0 && testSeam?.ForceNonzeroAfterSuccessfulRestart == true)
                {
                    start = new ProcessResult(
                        1,
                        string.Empty,
                        "deterministic nonzero pg_ctl restart result");
                }
                if (startInvocationError != null || start == null || start.ExitCode != 0)
                {
                    Exception restartError = startInvocationError ?? new InvalidOperationException(
                        "Owned PostgreSQL immediate restart failed: " + start!.SafeSummary());
                    await ThrowAfterFailedRestartAsync(
                        restartError,
                        recoveryLogPath,
                        oldProcessId,
                        oldStartTimeUtc).ConfigureAwait(false);
                    throw new InvalidOperationException("Unreachable failed-restart continuation.");
                }

                PostmasterIdentity newIdentity;
                Process? newPostmaster = null;
                try
                {
                    newIdentity = await ReadPostmasterIdentityAsync(
                        DataDirectory, cancellationToken).ConfigureAwait(false);
                    newPostmaster = CapturePostmaster(newIdentity, DataDirectory, Port);
                    ValidateLocalRestartCandidate(
                        newIdentity, newPostmaster, oldProcessId, oldStartTimeUtc);
                }
                catch (Exception identityError)
                {
                    newPostmaster?.Dispose();
                    lifecyclePhase = PostgresClusterLifecyclePhase.RestartIdentityUnproven;
                    throw new InvalidOperationException(
                        "Owned PostgreSQL restart identity was not proven; cleanup was not attempted.",
                        identityError);
                }

                Exception? verificationError = null;
                try
                {
                    if (testSeam?.ForcePostCaptureVerificationFailure == true)
                    {
                        throw new InvalidOperationException(
                            "deterministic post-capture restart verification failure");
                    }
                    await VerifyConnectedIdentityAsync(cancellationToken).ConfigureAwait(false);
                    await VerifyDatabaseMarkerAsync(cancellationToken).ConfigureAwait(false);
                }
                catch (Exception error)
                {
                    verificationError = error;
                }
                if (verificationError != null)
                {
                    await ThrowAfterProvenRestartFailureAsync(
                        verificationError,
                        "post_capture_verification",
                        newIdentity,
                        newPostmaster,
                        recoveryLogPath).ConfigureAwait(false);
                    throw new InvalidOperationException("Unreachable verification-failure continuation.");
                }

                int newProcessId = newPostmaster.Id;
                DateTime newStartTimeUtc = newPostmaster.StartTime.ToUniversalTime();
                postmasterProcess = newPostmaster;
                lifecyclePhase = PostgresClusterLifecyclePhase.RunningNew;
                PostmasterPid = newProcessId;
                PostmasterStartTimeUtc = newStartTimeUtc;
                LogPath = recoveryLogPath;
                CapturedPostmasterExited = false;
                PortRebindVerified = false;
                CleanupIdentityPreserved = false;

                WriteJsonCreateNew(
                    restartEvidencePath,
                    new LifecycleImmediateRestartEvidence(
                        RunId,
                        FixtureMarker,
                        Path.GetFullPath(DataDirectory),
                        Port,
                        PostgresSha256,
                        oldProcessId,
                        oldStartTimeUtc,
                        newProcessId,
                        newStartTimeUtc,
                        recoveryLogPath,
                        true,
                        true));
                return new PostgresImmediateRestartEvidence(
                    Path.GetFullPath(DataDirectory),
                    Port,
                    PostgresSha256,
                    oldProcessId,
                    oldStartTimeUtc,
                    immediateStopTimeUtc,
                    newProcessId,
                    newStartTimeUtc,
                    recoveryLogPath,
                    immediateStopEvidencePath,
                    restartEvidencePath);
            }
            finally
            {
                Volatile.Write(ref lifecycleTransition, 0);
            }
        }

        private async Task ThrowAfterFailedRestartAsync(
            Exception restartError,
            string recoveryLogPath,
            int oldProcessId,
            DateTime oldStartTimeUtc)
        {
            PostmasterIdentity? identity;
            try
            {
                identity = await ReadRestartIdentityIfPresentAsync().ConfigureAwait(false);
            }
            catch (Exception identityError)
            {
                lifecyclePhase = PostgresClusterLifecyclePhase.RestartIdentityUnproven;
                throw new AggregateException(
                    "Owned PostgreSQL restart failed and new postmaster identity was not proven; cleanup was not attempted.",
                    restartError,
                    identityError);
            }

            if (identity == null)
            {
                try
                {
                    VerifyPortCanRebind(Port);
                }
                catch (Exception portError)
                {
                    lifecyclePhase = PostgresClusterLifecyclePhase.RestartIdentityUnproven;
                    throw new AggregateException(
                        "Owned PostgreSQL restart failed without a readable pidfile and the port remained occupied; cleanup was not attempted.",
                        restartError,
                        portError);
                }
                throw new InvalidOperationException(
                    "Owned PostgreSQL immediate restart failed; no new postmaster was present and the owned port was free.",
                    restartError);
            }

            Process? candidate = null;
            try
            {
                candidate = CapturePostmaster(identity, DataDirectory, Port);
                ValidateLocalRestartCandidate(identity, candidate, oldProcessId, oldStartTimeUtc);
            }
            catch (Exception identityError)
            {
                candidate?.Dispose();
                lifecyclePhase = PostgresClusterLifecyclePhase.RestartIdentityUnproven;
                throw new AggregateException(
                    "Owned PostgreSQL restart failed and live process identity was not proven; cleanup was not attempted.",
                    restartError,
                    identityError);
            }

            Exception effectiveError = restartError;
            try
            {
                await VerifyConnectedIdentityAsync(CancellationToken.None).ConfigureAwait(false);
                await VerifyDatabaseMarkerAsync(CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception verificationError)
            {
                effectiveError = new AggregateException(
                    "Restart result and connected database verification both failed.",
                    restartError,
                    verificationError);
            }

            await ThrowAfterProvenRestartFailureAsync(
                effectiveError,
                "start_result_nonzero",
                identity,
                candidate,
                recoveryLogPath).ConfigureAwait(false);
        }

        private async Task ThrowAfterProvenRestartFailureAsync(
            Exception primaryError,
            string failureStage,
            PostmasterIdentity identity,
            Process candidate,
            string recoveryLogPath)
        {
            Exception? cleanupError = null;
            try
            {
                await StopProvenRestartCandidateAsync(
                    failureStage,
                    identity,
                    candidate,
                    recoveryLogPath).ConfigureAwait(false);
            }
            catch (Exception error)
            {
                cleanupError = error;
                PreserveProvenCandidateForCleanup(candidate, recoveryLogPath);
            }

            if (cleanupError != null)
            {
                throw new AggregateException(
                    "Owned PostgreSQL restart failure and exact-identity cleanup both failed.",
                    primaryError,
                    cleanupError);
            }
            throw new InvalidOperationException(
                "Owned PostgreSQL immediate restart failed; exact-identity fast cleanup completed.",
                primaryError);
        }

        private async Task StopProvenRestartCandidateAsync(
            string failureStage,
            PostmasterIdentity identity,
            Process candidate,
            string recoveryLogPath)
        {
            int processId = candidate.Id;
            DateTime startTimeUtc = candidate.StartTime.ToUniversalTime();
            ValidateLocalRestartCandidate(
                identity, candidate, PostmasterPid, PostmasterStartTimeUtc);
            PostmasterIdentity currentIdentity = await ReadPostmasterIdentityAsync(
                DataDirectory, CancellationToken.None).ConfigureAwait(false);
            ValidatePostmasterIdentity(
                currentIdentity, processId, startTimeUtc, DataDirectory, Port);

            ProcessResult stop = await RunProcessAsync(
                pgCtlPath,
                postgresBin,
                new[] { "stop", "-D", DataDirectory, "-m", "fast", "-w", "-t", "60" },
                TimeSpan.FromSeconds(70),
                CancellationToken.None).ConfigureAwait(false);
            if (stop.ExitCode != 0)
                throw new InvalidOperationException(
                    "Proven restarted PostgreSQL fast stop failed: " + stop.SafeSummary());
            await WaitForCapturedExitAsync(
                candidate,
                TimeSpan.FromSeconds(60),
                CancellationToken.None,
                "Proven restarted PostgreSQL postmaster did not exit after fast stop.").ConfigureAwait(false);
            await WaitForPostmasterPidRemovalAsync(DataDirectory).ConfigureAwait(false);
            if (File.Exists(Path.Combine(DataDirectory, "postmaster.pid")))
                throw new InvalidOperationException(
                    "Proven restarted PostgreSQL postmaster.pid remained after fast stop.");
            VerifyCapturedPidIsAbsent(processId, startTimeUtc);
            VerifyPortCanRebind(Port);
            LogPath = recoveryLogPath;
            MarkStoppedNoCurrent(candidate, processId, startTimeUtc);
            WriteJsonCreateNew(
                Path.Combine(RunDirectory, "lifecycle-restart-failure-cleanup.json"),
                new LifecycleRestartFailureCleanupEvidence(
                    RunId,
                    failureStage,
                    processId,
                    startTimeUtc,
                    DateTime.UtcNow,
                    "fast",
                    true,
                    true,
                    true,
                    true));
        }

        private async Task<PostmasterIdentity?> ReadRestartIdentityIfPresentAsync()
        {
            string pidPath = Path.Combine(DataDirectory, "postmaster.pid");
            Stopwatch wait = Stopwatch.StartNew();
            while (wait.Elapsed < PostmasterIdentityReadTimeout)
            {
                if (File.Exists(pidPath))
                {
                    return await ReadPostmasterIdentityAsync(
                        DataDirectory, CancellationToken.None).ConfigureAwait(false);
                }
                await Task.Delay(PostmasterIdentityRetryDelay).ConfigureAwait(false);
            }
            return null;
        }

        private void ValidateLocalRestartCandidate(
            PostmasterIdentity identity,
            Process candidate,
            int oldProcessId,
            DateTime oldStartTimeUtc)
        {
            ValidateOwnershipMarkers();
            ValidatePostgresExecutableSha();
            DateTime startTimeUtc = candidate.StartTime.ToUniversalTime();
            ValidatePostmasterIdentity(
                identity, candidate.Id, startTimeUtc, DataDirectory, Port);
            if (candidate.Id == oldProcessId && startTimeUtc == oldStartTimeUtc)
                throw new InvalidOperationException("Restarted PostgreSQL reused the old live process identity.");
            if (candidate.HasExited ||
                !string.Equals(candidate.ProcessName, "postgres", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Restarted PostgreSQL process identity is invalid.");
        }

        private void PreserveProvenCandidateForCleanup(Process candidate, string recoveryLogPath)
        {
            bool hasExited;
            try
            {
                hasExited = candidate.HasExited;
            }
            catch (InvalidOperationException)
            {
                if (lifecyclePhase == PostgresClusterLifecyclePhase.StoppedNoCurrent)
                    return;
                lifecyclePhase = PostgresClusterLifecyclePhase.RestartIdentityUnproven;
                return;
            }

            if (!hasExited)
            {
                postmasterProcess = candidate;
                lifecyclePhase = PostgresClusterLifecyclePhase.RunningNew;
                PostmasterPid = candidate.Id;
                PostmasterStartTimeUtc = candidate.StartTime.ToUniversalTime();
                LogPath = recoveryLogPath;
                CapturedPostmasterExited = false;
                PortRebindVerified = false;
                CleanupIdentityPreserved = false;
                return;
            }

            int processId = candidate.Id;
            DateTime startTimeUtc = candidate.StartTime.ToUniversalTime();
            try { candidate.Dispose(); }
            catch (InvalidOperationException) { }
            try
            {
                if (File.Exists(Path.Combine(DataDirectory, "postmaster.pid")))
                    throw new InvalidOperationException("Stopped restart candidate retained postmaster.pid.");
                VerifyPortCanRebind(Port);
                postmasterProcess = null;
                PostmasterPid = processId;
                PostmasterStartTimeUtc = startTimeUtc;
                LogPath = recoveryLogPath;
                lifecyclePhase = PostgresClusterLifecyclePhase.StoppedNoCurrent;
                CapturedPostmasterExited = true;
                PortRebindVerified = true;
                CleanupIdentityPreserved = true;
            }
            catch (InvalidOperationException)
            {
                lifecyclePhase = PostgresClusterLifecyclePhase.RestartIdentityUnproven;
            }
        }

        private static async Task WaitForCapturedExitAsync(
            Process process,
            TimeSpan timeout,
            CancellationToken cancellationToken,
            string failureMessage)
        {
            using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutSource.CancelAfter(timeout);
            try
            {
                await process.WaitForExitAsync(timeoutSource.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw new InvalidOperationException(failureMessage);
            }
        }

        private void MarkStoppedNoCurrent(Process stoppedProcess, int processId, DateTime startTimeUtc)
        {
            if (ReferenceEquals(postmasterProcess, stoppedProcess)) postmasterProcess = null;
            PostmasterPid = processId;
            PostmasterStartTimeUtc = startTimeUtc;
            lifecyclePhase = PostgresClusterLifecyclePhase.StoppedNoCurrent;
            CapturedPostmasterExited = true;
            PortRebindVerified = true;
            CleanupIdentityPreserved = true;
            stoppedProcess.Dispose();
        }

        public async ValueTask DisposeAsync()
        {
            if (Volatile.Read(ref lifecycleTransition) != 0)
                throw new InvalidOperationException("Owned PostgreSQL lifecycle transition is in progress.");
            int observed = Interlocked.CompareExchange(ref cleanupState, 1, 0);
            if (observed == 2) return;
            if (observed != 0)
                throw new InvalidOperationException("Owned PostgreSQL cleanup is already in progress.");

            if (lifecyclePhase == PostgresClusterLifecyclePhase.RestartIdentityUnproven)
            {
                Volatile.Write(ref cleanupState, 0);
                throw new InvalidOperationException(
                    "Restarted PostgreSQL identity is unproven; cleanup was not attempted.");
            }

            if (lifecyclePhase == PostgresClusterLifecyclePhase.StoppedNoCurrent)
            {
                Exception? stoppedEvidenceError = null;
                try
                {
                    WriteJsonCreateNew(
                        Path.Combine(RunDirectory, "lifecycle-stop.json"),
                        new LifecycleStopEvidence(
                            RunId,
                            PostmasterPid,
                            PostmasterStartTimeUtc,
                            DateTime.UtcNow,
                            "already_stopped",
                            CapturedPostmasterExited,
                            PortRebindVerified,
                            CleanupIdentityPreserved));
                }
                catch (Exception error)
                {
                    stoppedEvidenceError = error;
                }
                finally
                {
                    Volatile.Write(ref cleanupState, 2);
                }
                if (stoppedEvidenceError != null)
                    ExceptionDispatchInfo.Capture(stoppedEvidenceError).Throw();
                return;
            }

            Process currentPostmaster = RequireRunningPostmaster();
            int currentProcessId = PostmasterPid;
            DateTime currentStartTimeUtc = PostmasterStartTimeUtc;
            try
            {
                ValidateOwnershipMarkers();
                ValidateCapturedProcessIdentity(requireRunning: true);
                PostmasterIdentity pidIdentity = await ReadPostmasterIdentityAsync(
                    DataDirectory, CancellationToken.None).ConfigureAwait(false);
                ValidatePostmasterIdentity(pidIdentity);
                CleanupIdentityPreserved = true;

                ProcessResult stop = await RunProcessAsync(
                    pgCtlPath,
                    postgresBin,
                    new[] { "stop", "-D", DataDirectory, "-m", "fast", "-w", "-t", "60" },
                    TimeSpan.FromSeconds(70),
                    CancellationToken.None).ConfigureAwait(false);
                if (stop.ExitCode != 0)
                    throw new InvalidOperationException("Owned PostgreSQL fast stop failed: " + stop.SafeSummary());

                using var exitTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
                try
                {
                    await currentPostmaster.WaitForExitAsync(exitTimeout.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    throw new InvalidOperationException("Captured PostgreSQL postmaster did not exit after fast stop.");
                }
                CapturedPostmasterExited = true;

                if (File.Exists(Path.Combine(DataDirectory, "postmaster.pid")))
                    throw new InvalidOperationException("Owned PostgreSQL postmaster.pid remained after fast stop.");
                VerifyCapturedPidIsAbsent();
                VerifyPortCanRebind(Port);
                PortRebindVerified = true;
                MarkStoppedNoCurrent(currentPostmaster, currentProcessId, currentStartTimeUtc);
            }
            catch
            {
                Volatile.Write(ref cleanupState, 0);
                throw;
            }

            Exception? terminalError = null;
            try
            {
                WriteJsonCreateNew(
                    Path.Combine(RunDirectory, "lifecycle-stop.json"),
                    new LifecycleStopEvidence(
                        RunId,
                        PostmasterPid,
                        PostmasterStartTimeUtc,
                        DateTime.UtcNow,
                        "fast",
                        CapturedPostmasterExited,
                        PortRebindVerified,
                        CleanupIdentityPreserved));
            }
            catch (Exception error)
            {
                terminalError = error;
            }

            Volatile.Write(ref cleanupState, 2);

            if (terminalError != null) ExceptionDispatchInfo.Capture(terminalError).Throw();
        }

        private static async Task<PostgresTestCluster> StartOnceAsync(
            PostgresToolchainLock toolchain,
            string postgresBin,
            string runId,
            string runDirectory,
            string dataDirectory,
            Guid fixtureMarker,
            int port,
            CancellationToken cancellationToken,
            PostgresTestClusterStartTestSeam? testSeam)
        {
            ValidatePort(port);
            ValidateFreshRunDirectory(runDirectory, dataDirectory);
            Directory.CreateDirectory(runDirectory);
            string logPath = Path.Combine(runDirectory, "postgres.log");
            string initdbPath = toolchain.GetExecutable("initdb.exe").Path;
            string pgCtlPath = toolchain.GetExecutable("pg_ctl.exe").Path;
            string pgIsReadyPath = toolchain.GetExecutable("pg_isready.exe").Path;
            string postgresSha256 = toolchain.GetExecutable("postgres.exe").Sha256;

            ProcessResult initdb = await RunProcessAsync(
                initdbPath,
                postgresBin,
                new[]
                {
                    "-D", dataDirectory,
                    "-U", FixtureUsername,
                    "-E", "UTF8",
                    "--no-locale",
                    "--auth-host=trust",
                    "--auth-local=trust"
                },
                TimeSpan.FromSeconds(60),
                cancellationToken).ConfigureAwait(false);
            if (initdb.ExitCode != 0)
                throw new InvalidOperationException("Owned PostgreSQL initdb failed: " + initdb.SafeSummary());

            var marker = new OwnedClusterMarker(
                1, runId, fixtureMarker, Path.GetFullPath(dataDirectory), port, postgresSha256);
            WriteMarker(Path.Combine(runDirectory, MarkerFileName), marker);
            WriteMarker(Path.Combine(dataDirectory, MarkerFileName), marker);

            ProcessResult start = await RunProcessAsync(
                pgCtlPath,
                postgresBin,
                new[]
                {
                    "start", "-D", dataDirectory,
                    "-l", logPath,
                    "-w", "-t", "60",
                    "-o", "-h 127.0.0.1 -p " + port.ToString(CultureInfo.InvariantCulture)
                },
                TimeSpan.FromSeconds(70),
                cancellationToken,
                captureOutput: false).ConfigureAwait(false);
            Task pidFileLeaseRelease = start.ExitCode == 0 && testSeam != null
                ? await testSeam.BeginPostmasterPidFileHoldIfRequestedAsync(
                    Path.Combine(dataDirectory, "postmaster.pid"), cancellationToken).ConfigureAwait(false)
                : Task.CompletedTask;
            if (start.ExitCode == 0 && testSeam?.ForceNonzeroAfterSuccessfulStart == true)
            {
                start = new ProcessResult(
                    1,
                    string.Empty,
                    "deterministic nonzero pg_ctl start result");
            }
            if (start.ExitCode != 0)
            {
                await WaitForPostmasterPidRemovalAsync(dataDirectory).ConfigureAwait(false);
                var startError = new InvalidOperationException(
                    "Owned PostgreSQL start failed: " + start.SafeSummary());
                string pidPath = Path.Combine(dataDirectory, "postmaster.pid");
                if (!File.Exists(pidPath))
                {
                    string combinedStartEvidence = start.StandardOutput + "\n" + start.StandardError + "\n" +
                        ReadOwnedLogBestEffort(logPath);
                    if (IsAddressAlreadyInUse(combinedStartEvidence))
                        throw new PortReservationLostException();
                    throw startError;
                }

                PostmasterIdentity failedIdentity;
                try
                {
                    failedIdentity = await ReadPostmasterIdentityAsync(
                        dataDirectory, cancellationToken).ConfigureAwait(false);
                }
                catch (Exception identityError)
                {
                    throw new AggregateException(
                        "Owned PostgreSQL start failed and postmaster.pid identity was not proven; cleanup was not attempted.",
                        startError,
                        identityError);
                }

                Process failedPostmaster;
                try
                {
                    failedPostmaster = CapturePostmaster(failedIdentity, dataDirectory, port);
                }
                catch (Exception identityError)
                {
                    if (IsProcessAbsent(failedIdentity.ProcessId))
                    {
                        string combinedStartEvidence = start.StandardOutput + "\n" + start.StandardError + "\n" +
                            ReadOwnedLogBestEffort(logPath);
                        if (IsAddressAlreadyInUse(combinedStartEvidence))
                            throw new PortReservationLostException();
                    }
                    throw new AggregateException(
                        "Owned PostgreSQL start failed and live process identity was not proven; cleanup was not attempted.",
                        startError,
                        identityError);
                }

                var failedCluster = new PostgresTestCluster(
                    postgresBin,
                    pgCtlPath,
                    runDirectory,
                    dataDirectory,
                    logPath,
                    fixtureMarker,
                    port,
                    postgresSha256,
                    failedPostmaster,
                    failedPostmaster.StartTime.ToUniversalTime());
                Exception? startEvidenceError = null;
                try
                {
                    failedCluster.ValidateOwnershipMarkers();
                    try
                    {
                        failedCluster.WriteLifecycleStartEvidence();
                    }
                    catch (Exception error)
                    {
                        startEvidenceError = error;
                    }

                    try
                    {
                        await failedCluster.DisposeAsync().ConfigureAwait(false);
                    }
                    catch (Exception cleanupError)
                    {
                        var errors = new List<Exception> { startError };
                        if (startEvidenceError != null) errors.Add(startEvidenceError);
                        errors.Add(cleanupError);
                        throw new AggregateException(
                            "Owned PostgreSQL start failed and exact-identity cleanup also reported an error.",
                            errors);
                    }
                }
                catch
                {
                    if (!failedCluster.CapturedPostmasterExited)
                        failedPostmaster.Dispose();
                    throw;
                }

                if (startEvidenceError != null)
                {
                    throw new AggregateException(
                        "Owned PostgreSQL start failed; exact-identity fast cleanup completed but start evidence failed.",
                        startError,
                        startEvidenceError);
                }
                throw new InvalidOperationException(
                    "Owned PostgreSQL start failed; exact-identity fast cleanup completed.",
                    startError);
            }

            PostmasterIdentity identity;
            try
            {
                identity = await ReadPostmasterIdentityAsync(
                    dataDirectory, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                await pidFileLeaseRelease.ConfigureAwait(false);
            }
            Process postmaster = CapturePostmaster(identity, dataDirectory, port);
            var cluster = new PostgresTestCluster(
                postgresBin,
                pgCtlPath,
                runDirectory,
                dataDirectory,
                logPath,
                fixtureMarker,
                port,
                postgresSha256,
                postmaster,
                postmaster.StartTime.ToUniversalTime());
            try
            {
                cluster.WriteLifecycleStartEvidence();
                ProcessResult ready = await RunProcessAsync(
                    pgIsReadyPath,
                    postgresBin,
                    new[]
                    {
                        "-h", "127.0.0.1",
                        "-p", port.ToString(CultureInfo.InvariantCulture),
                        "-d", FixtureDatabase,
                        "-U", FixtureUsername
                    },
                    TimeSpan.FromSeconds(15),
                    cancellationToken).ConfigureAwait(false);
                if (ready.ExitCode != 0)
                    throw new InvalidOperationException("Owned PostgreSQL pg_isready failed: " + ready.SafeSummary());
                await cluster.VerifyIdentityAsync(cancellationToken).ConfigureAwait(false);
                return cluster;
            }
            catch (Exception startupError)
            {
                try
                {
                    await cluster.DisposeAsync().ConfigureAwait(false);
                }
                catch (Exception cleanupError)
                {
                    throw new AggregateException(
                        "Owned PostgreSQL startup and exact-identity cleanup both failed.", startupError, cleanupError);
                }
                throw;
            }
        }

        private static async Task<T> ScalarAsync<T>(
            NpgsqlDataSource dataSource,
            string sql,
            CancellationToken cancellationToken)
        {
            await using NpgsqlCommand command = dataSource.CreateCommand(sql);
            object? value = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
            if (value == null || value is DBNull)
                throw new InvalidOperationException("PostgreSQL identity query returned no value.");
            return (T)value;
        }

        private async Task VerifyConnectedIdentityAsync(CancellationToken cancellationToken)
        {
            await using NpgsqlDataSource dataSource = CreateDataSourceCore();
            string dataDirectoryHex = await ScalarAsync<string>(dataSource,
                "SELECT encode(current_setting('data_directory')::bytea, 'hex')", cancellationToken)
                .ConfigureAwait(false);
            string port = await ScalarAsync<string>(dataSource, "SHOW port", cancellationToken)
                .ConfigureAwait(false);
            string address = await ScalarAsync<string>(
                dataSource, "SELECT host(inet_server_addr())", cancellationToken).ConfigureAwait(false);
            string database = await ScalarAsync<string>(
                dataSource, "SELECT current_database()", cancellationToken).ConfigureAwait(false);
            string username = await ScalarAsync<string>(
                dataSource, "SELECT current_user", cancellationToken).ConfigureAwait(false);

            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            string normalizedDataDirectory = Path.GetFullPath(DataDirectory).Replace('\\', '/');
            byte[] expectedDataDirectoryBytes = Encoding.GetEncoding(
                CultureInfo.CurrentCulture.TextInfo.ANSICodePage,
                EncoderFallback.ExceptionFallback,
                DecoderFallback.ExceptionFallback).GetBytes(normalizedDataDirectory);
            string expectedDataDirectoryHex = Convert.ToHexString(expectedDataDirectoryBytes).ToLowerInvariant();
            if (!string.Equals(expectedDataDirectoryHex, dataDirectoryHex, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Connected PostgreSQL data_directory is not the owned datadir.");
            if (!string.Equals(Port.ToString(CultureInfo.InvariantCulture), port, StringComparison.Ordinal))
                throw new InvalidOperationException("Connected PostgreSQL port is not the owned port.");
            if (!string.Equals(IPAddress.Loopback.ToString(), address, StringComparison.Ordinal))
                throw new InvalidOperationException(
                    "Connected PostgreSQL listener is not 127.0.0.1; got " + address + ".");
            if (!string.Equals(FixtureDatabase, database, StringComparison.Ordinal))
                throw new InvalidOperationException("Connected PostgreSQL database is not the fixture database.");
            if (!string.Equals(FixtureUsername, username, StringComparison.Ordinal))
                throw new InvalidOperationException("Connected PostgreSQL user is not the fixture user.");
        }

        private async Task VerifyDatabaseMarkerAsync(CancellationToken cancellationToken)
        {
            await using NpgsqlDataSource dataSource = CreateDataSourceCore();
            int version = await ScalarAsync<int>(dataSource,
                "SELECT version FROM dvoroviki_receipt.schema_version WHERE singleton = TRUE",
                cancellationToken).ConfigureAwait(false);
            Guid marker = await ScalarAsync<Guid>(dataSource,
                "SELECT fixture_marker FROM dvoroviki_receipt.schema_version WHERE singleton = TRUE",
                cancellationToken).ConfigureAwait(false);
            if (version != 1 || marker != FixtureMarker)
                throw new InvalidOperationException(
                    "Connected PostgreSQL schema marker does not match the owned cluster.");
        }

        private void ValidatePostgresExecutableSha()
        {
            string path = Path.Combine(postgresBin, "postgres.exe");
            using FileStream stream = File.OpenRead(path);
            string actual = Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
            if (!string.Equals(actual, PostgresSha256, StringComparison.Ordinal))
                throw new InvalidOperationException(
                    "Owned PostgreSQL executable SHA changed; lifecycle action was not attempted.");
        }

        private void ValidateOwnershipMarkers()
        {
            ValidateMarker(runMarkerPath);
            ValidateMarker(dataMarkerPath);
        }

        private void WriteLifecycleStartEvidence()
        {
            WriteJsonCreateNew(
                Path.Combine(RunDirectory, "lifecycle-start.json"),
                new LifecycleStartEvidence(
                    RunId,
                    FixtureMarker,
                    Path.GetFullPath(DataDirectory),
                    Port,
                    PostgresSha256,
                    PostmasterPid,
                    PostmasterStartTimeUtc,
                    true));
        }

        private void ValidateMarker(string markerPath)
        {
            if (!File.Exists(markerPath))
                throw new InvalidOperationException("Owned PostgreSQL marker is missing; cleanup was not attempted.");
            OwnedClusterMarker? marker = JsonSerializer.Deserialize<OwnedClusterMarker>(File.ReadAllText(markerPath));
            if (marker == null || marker.SchemaVersion != 1 ||
                !string.Equals(marker.RunId, RunId, StringComparison.Ordinal) ||
                marker.FixtureMarker != FixtureMarker ||
                marker.Port != Port || !PathsEqual(marker.DataDirectory, DataDirectory) ||
                !string.Equals(marker.PostgresSha256, PostgresSha256, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("Owned PostgreSQL marker changed; cleanup was not attempted.");
            }
        }

        private void ValidateCapturedProcessIdentity(bool requireRunning)
        {
            Process current;
            try
            {
                current = Process.GetProcessById(PostmasterPid);
            }
            catch (ArgumentException)
            {
                if (requireRunning)
                    throw new InvalidOperationException("Captured PostgreSQL postmaster exited before owned cleanup.");
                return;
            }

            using (current)
            {
                DateTime startTime = current.StartTime.ToUniversalTime();
                if (startTime != PostmasterStartTimeUtc ||
                    !string.Equals(current.ProcessName, "postgres", StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException("Captured PostgreSQL process identity changed; cleanup was not attempted.");
                }
                if (requireRunning && current.HasExited)
                    throw new InvalidOperationException("Captured PostgreSQL postmaster exited before owned cleanup.");
            }
        }

        private void ValidatePostmasterIdentity(PostmasterIdentity identity)
        {
            ValidatePostmasterIdentity(
                identity,
                PostmasterPid,
                PostmasterStartTimeUtc,
                DataDirectory,
                Port);
        }

        private static void ValidatePostmasterIdentity(
            PostmasterIdentity identity,
            int expectedProcessId,
            DateTime expectedStartTimeUtc,
            string expectedDataDirectory,
            int expectedPort)
        {
            if (identity.ProcessId != expectedProcessId ||
                !PathsEqual(identity.DataDirectory, expectedDataDirectory) ||
                identity.Port != expectedPort)
            {
                throw new InvalidOperationException("Owned PostgreSQL postmaster.pid identity changed; cleanup was not attempted.");
            }
            DateTimeOffset recordedStart = DateTimeOffset.FromUnixTimeSeconds(identity.StartEpochSeconds);
            if (Math.Abs((recordedStart.UtcDateTime - expectedStartTimeUtc).TotalSeconds) > 5)
                throw new InvalidOperationException("Owned PostgreSQL start time does not match postmaster.pid.");
        }

        private void VerifyCapturedPidIsAbsent()
        {
            VerifyCapturedPidIsAbsent(PostmasterPid, PostmasterStartTimeUtc);
        }

        private static void VerifyCapturedPidIsAbsent(int processId, DateTime startTimeUtc)
        {
            try
            {
                using Process current = Process.GetProcessById(processId);
                DateTime startTime = current.StartTime.ToUniversalTime();
                if (startTime == startTimeUtc)
                    throw new InvalidOperationException("Captured PostgreSQL postmaster still exists after fast stop.");
                throw new InvalidOperationException("Captured PostgreSQL PID was reused; cleanup proof is ambiguous.");
            }
            catch (ArgumentException)
            {
            }
        }

        private static Process CapturePostmaster(PostmasterIdentity identity, string dataDirectory, int port)
        {
            if (!PathsEqual(identity.DataDirectory, dataDirectory) || identity.Port != port)
                throw new InvalidOperationException("PostgreSQL postmaster.pid does not identify the owned datadir and port.");
            Process process;
            try
            {
                process = Process.GetProcessById(identity.ProcessId);
            }
            catch (ArgumentException error)
            {
                throw new InvalidOperationException("Owned PostgreSQL postmaster process is unavailable.", error);
            }
            if (process.HasExited || !string.Equals(process.ProcessName, "postgres", StringComparison.OrdinalIgnoreCase))
            {
                process.Dispose();
                throw new InvalidOperationException("Owned PostgreSQL postmaster process identity is invalid.");
            }
            DateTimeOffset recordedStart = DateTimeOffset.FromUnixTimeSeconds(identity.StartEpochSeconds);
            if (Math.Abs((recordedStart.UtcDateTime - process.StartTime.ToUniversalTime()).TotalSeconds) > 5)
            {
                process.Dispose();
                throw new InvalidOperationException("Owned PostgreSQL postmaster start time is inconsistent.");
            }
            return process;
        }

        private static bool IsProcessAbsent(int processId)
        {
            try
            {
                using Process process = Process.GetProcessById(processId);
                return false;
            }
            catch (ArgumentException)
            {
                return true;
            }
        }

        private static async Task<PostmasterIdentity> ReadPostmasterIdentityAsync(
            string dataDirectory,
            CancellationToken cancellationToken)
        {
            string path = Path.Combine(dataDirectory, "postmaster.pid");
            Stopwatch wait = Stopwatch.StartNew();
            IOException? lastReadError = null;
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    return ParsePostmasterIdentity(File.ReadAllBytes(path));
                }
                catch (IOException error)
                {
                    lastReadError = error;
                    TimeSpan remaining = PostmasterIdentityReadTimeout - wait.Elapsed;
                    if (remaining <= TimeSpan.Zero)
                    {
                        throw new InvalidOperationException(
                            "Owned PostgreSQL postmaster.pid remained unreadable for 5 seconds; " +
                            "process identity was not proven and cleanup was not attempted.",
                            lastReadError);
                    }

                    TimeSpan delay = remaining < PostmasterIdentityRetryDelay
                        ? remaining
                        : PostmasterIdentityRetryDelay;
                    try
                    {
                        await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        throw new OperationCanceledException(
                            "PostgreSQL postmaster.pid read was cancelled before process identity was proven; " +
                            "cleanup was not attempted.",
                            lastReadError,
                            cancellationToken);
                    }
                }
            }
        }

        private static PostmasterIdentity ParsePostmasterIdentity(byte[] bytes)
        {
            string text;
            try
            {
                text = new UTF8Encoding(false, true).GetString(bytes);
            }
            catch (DecoderFallbackException)
            {
                Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
                text = Encoding.GetEncoding(
                    1251,
                    EncoderFallback.ExceptionFallback,
                    DecoderFallback.ExceptionFallback).GetString(bytes);
            }
            string[] lines = text.Split('\n').Select(line => line.TrimEnd('\r')).ToArray();
            if (lines.Length < 4 ||
                !int.TryParse(lines[0], NumberStyles.None, CultureInfo.InvariantCulture, out int processId) ||
                !long.TryParse(lines[2], NumberStyles.None, CultureInfo.InvariantCulture, out long startEpochSeconds) ||
                !int.TryParse(lines[3], NumberStyles.None, CultureInfo.InvariantCulture, out int port))
            {
                throw new InvalidOperationException("Owned PostgreSQL postmaster.pid is malformed.");
            }
            return new PostmasterIdentity(processId, lines[1], startEpochSeconds, port);
        }

        private static void ValidateRunRoot(string serverRoot, string runRoot)
        {
            string repositoryRoot = Directory.GetParent(serverRoot)?.FullName ??
                throw new InvalidOperationException("Server directory has no repository parent.");
            string allowedRoot = Path.Combine(repositoryRoot, "builds", "DV-Q011");
            if (!IsWithin(allowedRoot, runRoot))
                throw new InvalidOperationException("Owned PostgreSQL run root must be inside builds/DV-Q011.");
            if (File.Exists(runRoot))
                throw new InvalidOperationException("Owned PostgreSQL run root cannot be a file.");
        }

        private static int ReservePort()
        {
            for (int attempt = 0; attempt < 10; attempt++)
            {
                var listener = new TcpListener(IPAddress.Loopback, 0);
                try
                {
                    listener.Start();
                    int port = ((IPEndPoint)listener.LocalEndpoint).Port;
                    if (port != 5432 && port >= 1024) return port;
                }
                finally
                {
                    listener.Stop();
                }
            }
            throw new InvalidOperationException("Unable to reserve a non-5432 loopback port.");
        }

        private static void VerifyPortCanRebind(int port)
        {
            var listener = new TcpListener(IPAddress.Loopback, port);
            try
            {
                listener.Start();
            }
            catch (SocketException error)
            {
                throw new InvalidOperationException("Owned PostgreSQL port cannot be rebound after cleanup.", error);
            }
            finally
            {
                listener.Stop();
            }
        }

        private static async Task WaitForPostmasterPidRemovalAsync(string dataDirectory)
        {
            string pidPath = Path.Combine(dataDirectory, "postmaster.pid");
            for (int attempt = 0; attempt < 20 && File.Exists(pidPath); attempt++)
                await Task.Delay(100).ConfigureAwait(false);
        }

        private static bool IsAddressAlreadyInUse(string value) =>
            value.IndexOf("address already in use", StringComparison.OrdinalIgnoreCase) >= 0 ||
            value.IndexOf("could not bind", StringComparison.OrdinalIgnoreCase) >= 0;

        private static string ReadOwnedLogBestEffort(string path)
        {
            if (!File.Exists(path)) return string.Empty;
            try
            {
                using var stream = new FileStream(
                    path,
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete);
                using var reader = new StreamReader(stream);
                return reader.ReadToEnd();
            }
            catch (IOException)
            {
                return string.Empty;
            }
        }

        private static async Task<ProcessResult> RunProcessAsync(
            string fileName,
            string workingDirectory,
            IReadOnlyList<string> arguments,
            TimeSpan timeout,
            CancellationToken cancellationToken,
            bool captureOutput = true)
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = fileName,
                WorkingDirectory = workingDirectory,
                UseShellExecute = false,
                RedirectStandardOutput = captureOutput,
                RedirectStandardError = captureOutput,
                CreateNoWindow = true
            };
            foreach (string argument in arguments) startInfo.ArgumentList.Add(argument);
            foreach (string key in PostgreSqlEnvironmentKeys) startInfo.Environment.Remove(key);

            using var process = new Process { StartInfo = startInfo };
            if (!process.Start())
                throw new InvalidOperationException("Failed to start owned PostgreSQL command: " + Path.GetFileName(fileName));
            Task<string> outputTask = captureOutput
                ? process.StandardOutput.ReadToEndAsync()
                : Task.FromResult(string.Empty);
            Task<string> errorTask = captureOutput
                ? process.StandardError.ReadToEndAsync()
                : Task.FromResult(string.Empty);
            using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutSource.CancelAfter(timeout);
            try
            {
                await process.WaitForExitAsync(timeoutSource.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                try { process.Kill(true); }
                catch (InvalidOperationException) { }
                throw new InvalidOperationException("Owned PostgreSQL command timed out: " + Path.GetFileName(fileName));
            }
            string output = await outputTask.ConfigureAwait(false);
            string error = await errorTask.ConfigureAwait(false);
            return new ProcessResult(process.ExitCode, output, error);
        }

        private static void WriteMarker(string path, OwnedClusterMarker marker)
        {
            WriteJsonCreateNew(path, marker);
        }

        private static void WriteJsonCreateNew<T>(string path, T value)
        {
            using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            JsonSerializer.Serialize(stream, value, new JsonSerializerOptions { WriteIndented = true });
        }

        private static bool PathsEqual(string left, string right) =>
            string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(left)),
                Path.TrimEndingDirectorySeparator(Path.GetFullPath(right)), StringComparison.OrdinalIgnoreCase);

        private static bool IsWithin(string root, string candidate)
        {
            string prefix = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)) + Path.DirectorySeparatorChar;
            return Path.GetFullPath(candidate).StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
        }

        private void ThrowIfDisposed()
        {
            if (Volatile.Read(ref cleanupState) == 2)
                throw new ObjectDisposedException(nameof(PostgresTestCluster));
        }

        private Process RequireRunningPostmaster()
        {
            if ((lifecyclePhase != PostgresClusterLifecyclePhase.RunningOld &&
                 lifecyclePhase != PostgresClusterLifecyclePhase.RunningNew) ||
                postmasterProcess == null)
                throw new InvalidOperationException("Owned PostgreSQL cluster has no current proven postmaster.");
            return postmasterProcess;
        }

        private sealed class PortReservationLostException : Exception
        {
        }

        private sealed class ProcessResult
        {
            internal ProcessResult(int exitCode, string standardOutput, string standardError)
            {
                ExitCode = exitCode;
                StandardOutput = standardOutput;
                StandardError = standardError;
            }

            internal int ExitCode { get; }
            internal string StandardOutput { get; }
            internal string StandardError { get; }

            internal string SafeSummary()
            {
                string output = StandardOutput.Trim();
                string error = StandardError.Trim();
                return "exit=" + ExitCode.ToString(CultureInfo.InvariantCulture) +
                    "; output=" + output + "; error=" + error;
            }
        }

        private sealed class PostmasterIdentity
        {
            internal PostmasterIdentity(int processId, string dataDirectory, long startEpochSeconds, int port)
            {
                ProcessId = processId;
                DataDirectory = dataDirectory;
                StartEpochSeconds = startEpochSeconds;
                Port = port;
            }

            internal int ProcessId { get; }
            internal string DataDirectory { get; }
            internal long StartEpochSeconds { get; }
            internal int Port { get; }
        }

        private sealed class OwnedClusterMarker
        {
            [JsonConstructor]
            public OwnedClusterMarker(
                int schemaVersion,
                string runId,
                Guid fixtureMarker,
                string dataDirectory,
                int port,
                string postgresSha256)
            {
                SchemaVersion = schemaVersion;
                RunId = runId;
                FixtureMarker = fixtureMarker;
                DataDirectory = dataDirectory;
                Port = port;
                PostgresSha256 = postgresSha256;
            }

            [JsonPropertyName("schema_version")] public int SchemaVersion { get; }
            [JsonPropertyName("run_id")] public string RunId { get; }
            [JsonPropertyName("fixture_marker")] public Guid FixtureMarker { get; }
            [JsonPropertyName("data_directory")] public string DataDirectory { get; }
            [JsonPropertyName("port")] public int Port { get; }
            [JsonPropertyName("postgres_sha256")] public string PostgresSha256 { get; }
        }

        private sealed class LifecycleStartEvidence
        {
            internal LifecycleStartEvidence(
                string runId,
                Guid fixtureMarker,
                string dataDirectory,
                int port,
                string postgresSha256,
                int postmasterPid,
                DateTime postmasterStartTimeUtc,
                bool processHandleCaptured)
            {
                RunId = runId;
                FixtureMarker = fixtureMarker;
                DataDirectory = dataDirectory;
                Port = port;
                PostgresSha256 = postgresSha256;
                PostmasterPid = postmasterPid;
                PostmasterStartTimeUtc = postmasterStartTimeUtc;
                ProcessHandleCaptured = processHandleCaptured;
            }

            [JsonPropertyName("run_id")] public string RunId { get; }
            [JsonPropertyName("fixture_marker")] public Guid FixtureMarker { get; }
            [JsonPropertyName("data_directory")] public string DataDirectory { get; }
            [JsonPropertyName("port")] public int Port { get; }
            [JsonPropertyName("postgres_sha256")] public string PostgresSha256 { get; }
            [JsonPropertyName("postmaster_pid")] public int PostmasterPid { get; }
            [JsonPropertyName("postmaster_start_time_utc")] public DateTime PostmasterStartTimeUtc { get; }
            [JsonPropertyName("process_handle_captured")] public bool ProcessHandleCaptured { get; }
        }

        private sealed class LifecycleImmediateStopEvidence
        {
            internal LifecycleImmediateStopEvidence(
                string runId,
                int postmasterPid,
                DateTime postmasterStartTimeUtc,
                DateTime stoppedAtUtc,
                string stopMode,
                bool capturedPostmasterExited,
                bool postmasterPidRemoved,
                bool portRebindVerified,
                bool ownershipIdentityPreserved)
            {
                RunId = runId;
                PostmasterPid = postmasterPid;
                PostmasterStartTimeUtc = postmasterStartTimeUtc;
                StoppedAtUtc = stoppedAtUtc;
                StopMode = stopMode;
                CapturedPostmasterExited = capturedPostmasterExited;
                PostmasterPidRemoved = postmasterPidRemoved;
                PortRebindVerified = portRebindVerified;
                OwnershipIdentityPreserved = ownershipIdentityPreserved;
            }

            [JsonPropertyName("run_id")] public string RunId { get; }
            [JsonPropertyName("postmaster_pid")] public int PostmasterPid { get; }
            [JsonPropertyName("postmaster_start_time_utc")] public DateTime PostmasterStartTimeUtc { get; }
            [JsonPropertyName("stopped_at_utc")] public DateTime StoppedAtUtc { get; }
            [JsonPropertyName("stop_mode")] public string StopMode { get; }
            [JsonPropertyName("captured_postmaster_exited")] public bool CapturedPostmasterExited { get; }
            [JsonPropertyName("postmaster_pid_removed")] public bool PostmasterPidRemoved { get; }
            [JsonPropertyName("port_rebind_verified")] public bool PortRebindVerified { get; }
            [JsonPropertyName("ownership_identity_preserved")] public bool OwnershipIdentityPreserved { get; }
        }

        private sealed class LifecycleImmediateRestartEvidence
        {
            internal LifecycleImmediateRestartEvidence(
                string runId,
                Guid fixtureMarker,
                string dataDirectory,
                int port,
                string postgresSha256,
                int oldPostmasterPid,
                DateTime oldPostmasterStartTimeUtc,
                int newPostmasterPid,
                DateTime newPostmasterStartTimeUtc,
                string recoveryLogPath,
                bool processHandleCaptured,
                bool databaseIdentityVerified)
            {
                RunId = runId;
                FixtureMarker = fixtureMarker;
                DataDirectory = dataDirectory;
                Port = port;
                PostgresSha256 = postgresSha256;
                OldPostmasterPid = oldPostmasterPid;
                OldPostmasterStartTimeUtc = oldPostmasterStartTimeUtc;
                NewPostmasterPid = newPostmasterPid;
                NewPostmasterStartTimeUtc = newPostmasterStartTimeUtc;
                RecoveryLogPath = recoveryLogPath;
                ProcessHandleCaptured = processHandleCaptured;
                DatabaseIdentityVerified = databaseIdentityVerified;
            }

            [JsonPropertyName("run_id")] public string RunId { get; }
            [JsonPropertyName("fixture_marker")] public Guid FixtureMarker { get; }
            [JsonPropertyName("data_directory")] public string DataDirectory { get; }
            [JsonPropertyName("port")] public int Port { get; }
            [JsonPropertyName("postgres_sha256")] public string PostgresSha256 { get; }
            [JsonPropertyName("old_postmaster_pid")] public int OldPostmasterPid { get; }
            [JsonPropertyName("old_postmaster_start_time_utc")] public DateTime OldPostmasterStartTimeUtc { get; }
            [JsonPropertyName("new_postmaster_pid")] public int NewPostmasterPid { get; }
            [JsonPropertyName("new_postmaster_start_time_utc")] public DateTime NewPostmasterStartTimeUtc { get; }
            [JsonPropertyName("recovery_log_path")] public string RecoveryLogPath { get; }
            [JsonPropertyName("process_handle_captured")] public bool ProcessHandleCaptured { get; }
            [JsonPropertyName("database_identity_verified")] public bool DatabaseIdentityVerified { get; }
        }

        private sealed class LifecycleRestartFailureCleanupEvidence
        {
            internal LifecycleRestartFailureCleanupEvidence(
                string runId,
                string failureStage,
                int newPostmasterPid,
                DateTime newPostmasterStartTimeUtc,
                DateTime stoppedAtUtc,
                string cleanupMode,
                bool capturedPostmasterExited,
                bool postmasterPidRemoved,
                bool portRebindVerified,
                bool ownershipIdentityPreserved)
            {
                RunId = runId;
                FailureStage = failureStage;
                NewPostmasterPid = newPostmasterPid;
                NewPostmasterStartTimeUtc = newPostmasterStartTimeUtc;
                StoppedAtUtc = stoppedAtUtc;
                CleanupMode = cleanupMode;
                CapturedPostmasterExited = capturedPostmasterExited;
                PostmasterPidRemoved = postmasterPidRemoved;
                PortRebindVerified = portRebindVerified;
                OwnershipIdentityPreserved = ownershipIdentityPreserved;
            }

            [JsonPropertyName("run_id")] public string RunId { get; }
            [JsonPropertyName("failure_stage")] public string FailureStage { get; }
            [JsonPropertyName("new_postmaster_pid")] public int NewPostmasterPid { get; }
            [JsonPropertyName("new_postmaster_start_time_utc")] public DateTime NewPostmasterStartTimeUtc { get; }
            [JsonPropertyName("stopped_at_utc")] public DateTime StoppedAtUtc { get; }
            [JsonPropertyName("cleanup_mode")] public string CleanupMode { get; }
            [JsonPropertyName("captured_postmaster_exited")] public bool CapturedPostmasterExited { get; }
            [JsonPropertyName("postmaster_pid_removed")] public bool PostmasterPidRemoved { get; }
            [JsonPropertyName("port_rebind_verified")] public bool PortRebindVerified { get; }
            [JsonPropertyName("ownership_identity_preserved")] public bool OwnershipIdentityPreserved { get; }
        }

        private sealed class LifecycleStopEvidence
        {
            internal LifecycleStopEvidence(
                string runId,
                int postmasterPid,
                DateTime postmasterStartTimeUtc,
                DateTime stoppedAtUtc,
                string stopMode,
                bool capturedPostmasterExited,
                bool portRebindVerified,
                bool cleanupIdentityPreserved)
            {
                RunId = runId;
                PostmasterPid = postmasterPid;
                PostmasterStartTimeUtc = postmasterStartTimeUtc;
                StoppedAtUtc = stoppedAtUtc;
                StopMode = stopMode;
                CapturedPostmasterExited = capturedPostmasterExited;
                PortRebindVerified = portRebindVerified;
                CleanupIdentityPreserved = cleanupIdentityPreserved;
            }

            [JsonPropertyName("run_id")] public string RunId { get; }
            [JsonPropertyName("postmaster_pid")] public int PostmasterPid { get; }
            [JsonPropertyName("postmaster_start_time_utc")] public DateTime PostmasterStartTimeUtc { get; }
            [JsonPropertyName("stopped_at_utc")] public DateTime StoppedAtUtc { get; }
            [JsonPropertyName("stop_mode")] public string StopMode { get; }
            [JsonPropertyName("captured_postmaster_exited")] public bool CapturedPostmasterExited { get; }
            [JsonPropertyName("port_rebind_verified")] public bool PortRebindVerified { get; }
            [JsonPropertyName("cleanup_identity_preserved")] public bool CleanupIdentityPreserved { get; }
        }
    }
}
