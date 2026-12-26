using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Dvoroviki.ReceiptPrototype;

namespace Dvoroviki.ReceiptPrototype.PostgresChecks
{
    internal enum PostgresServerFault
    {
        None,
        BeforeCommit,
        AfterCommit
    }

    internal sealed class PostgresServerExitEvidence
    {
        private readonly string standardOutput;
        private readonly string standardError;

        internal PostgresServerExitEvidence(
            int processId,
            DateTime startTimeUtc,
            DateTime exitTimeUtc,
            int exitCode,
            bool listenerPublished,
            string standardOutput,
            string standardError)
        {
            ProcessId = processId;
            StartTimeUtc = startTimeUtc;
            ExitTimeUtc = exitTimeUtc;
            ExitCode = exitCode;
            ListenerPublished = listenerPublished;
            this.standardOutput = standardOutput ?? string.Empty;
            this.standardError = standardError ?? string.Empty;
        }

        internal int ProcessId { get; }
        internal DateTime StartTimeUtc { get; }
        internal DateTime ExitTimeUtc { get; }
        internal int ExitCode { get; }
        internal bool ListenerPublished { get; }

        internal bool OutputContains(string value)
        {
            if (string.IsNullOrEmpty(value)) return false;
            return standardOutput.Contains(value, StringComparison.Ordinal) ||
                standardError.Contains(value, StringComparison.Ordinal);
        }
    }

    internal sealed class PostgresServerProcess : IAsyncDisposable
    {
        private const string AddressPrefix = "INTERNAL ReceiptPrototype listening on ";
        private static readonly string[] PostgreSqlEnvironmentKeys =
        {
            "PGHOST", "PGHOSTADDR", "PGPORT", "PGDATABASE", "PGUSER", "PGPASSWORD",
            "PGPASSFILE", "PGSERVICE", "PGSERVICEFILE", "PGOPTIONS", "PGAPPNAME",
            "PGSSLMODE", "PGSSLROOTCERT", "PGSSLCERT", "PGSSLKEY"
        };
        private static readonly IReadOnlyDictionary<string, string[]> Solutions =
            new Dictionary<string, string[]>(StringComparer.Ordinal)
            {
                ["PUZ-001"] = new[] { "D", "D", "D", "R", "R", "R" },
                ["PUZ-002"] = new[] { "U", "U", "U", "R", "R", "R" },
                ["PUZ-003"] = new[] { "R", "R", "R", "D", "D", "D" },
                ["PUZ-004"] = new[] { "D", "D", "D", "L", "L", "L" },
                ["PUZ-005"] = new[] { "D", "R", "R", "R", "D", "D" },
                ["PUZ-006"] = new[] { "U", "R", "R", "R", "U", "U" }
            };

        private readonly Process process;
        private readonly int processId;
        private readonly HttpClient client;
        private readonly DateTime startTimeUtc;
        private readonly string startupOutput;
        private readonly Task<string> remainingOutputTask;
        private readonly Task<string> standardErrorTask;
        private PostgresServerExitEvidence? exitEvidence;
        private int disposed;

        private PostgresServerProcess(
            Process process,
            Uri baseAddress,
            DateTime startTimeUtc,
            string startupOutput,
            Task<string> remainingOutputTask,
            Task<string> standardErrorTask)
        {
            this.process = process;
            processId = process.Id;
            this.startTimeUtc = startTimeUtc;
            this.startupOutput = startupOutput;
            this.remainingOutputTask = remainingOutputTask;
            this.standardErrorTask = standardErrorTask;
            BaseAddress = baseAddress;
            client = new HttpClient { BaseAddress = baseAddress, Timeout = TimeSpan.FromSeconds(10) };
        }

        internal Uri BaseAddress { get; }
        internal int ProcessId => processId;
        internal DateTime StartTimeUtc => startTimeUtc;
        internal bool IsRunning => !process.HasExited;
        internal bool CapturedProcessExited { get; private set; }
        internal bool PortRebindVerified { get; private set; }
        internal bool CleanupIdentityPreserved { get; private set; }

        internal static string[] Solution(string puzzleId) => (string[])Solutions[puzzleId].Clone();

        internal static async Task<PostgresServerProcess> StartAsync(
            PostgresTestCluster cluster,
            string contentDirectory,
            PostgresServerFault fault,
            Guid eventId)
        {
            if (cluster == null) throw new ArgumentNullException(nameof(cluster));
            if ((fault == PostgresServerFault.None) != (eventId == Guid.Empty))
                throw new ArgumentException("A process fault requires exactly one non-empty event id.");

            var arguments = new List<string>
            {
                "--storage", "postgres-fixture",
                "--postgres-port", cluster.Port.ToString(CultureInfo.InvariantCulture),
                "--postgres-database", "postgres",
                "--postgres-user", "dvoroviki_fixture",
                "--postgres-marker", cluster.FixtureMarker.ToString("D"),
                "--fixture-content-directory", Path.GetFullPath(contentDirectory)
            };
            switch (fault)
            {
                case PostgresServerFault.None:
                    break;
                case PostgresServerFault.BeforeCommit:
                    arguments.Add("--terminate-before-commit-event");
                    arguments.Add(eventId.ToString("D"));
                    break;
                case PostgresServerFault.AfterCommit:
                    arguments.Add("--terminate-after-commit-event");
                    arguments.Add(eventId.ToString("D"));
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(fault));
            }

            Process child = StartChild(arguments);
            DateTime startTime = child.StartTime.ToUniversalTime();
            Task<string> errorTask = child.StandardError.ReadToEndAsync();
            var startup = new StringBuilder();
            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
                while (true)
                {
                    string? line = await child.StandardOutput.ReadLineAsync(timeout.Token).ConfigureAwait(false);
                    if (line == null)
                    {
                        await child.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
                        throw new InvalidOperationException(
                            "ReceiptPrototype exited before publishing its listener. exit=" +
                            child.ExitCode.ToString(CultureInfo.InvariantCulture));
                    }
                    startup.AppendLine(line);
                    if (!line.StartsWith(AddressPrefix, StringComparison.Ordinal)) continue;
                    var address = new Uri(line.Substring(AddressPrefix.Length));
                    Task<string> outputTask = child.StandardOutput.ReadToEndAsync();
                    return new PostgresServerProcess(
                        child, address, startTime, startup.ToString(), outputTask, errorTask);
                }
            }
            catch
            {
                await KillCapturedChildAsync(child).ConfigureAwait(false);
                try { await errorTask.ConfigureAwait(false); }
                catch { }
                child.Dispose();
                throw;
            }
        }

        internal static async Task<PostgresServerExitEvidence> RunRejectedAsync(
            IReadOnlyList<string> arguments)
        {
            if (arguments == null) throw new ArgumentNullException(nameof(arguments));
            Process child = StartChild(arguments);
            DateTime startTime = child.StartTime.ToUniversalTime();
            Task<string> outputTask = child.StandardOutput.ReadToEndAsync();
            Task<string> errorTask = child.StandardError.ReadToEndAsync();
            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
                try
                {
                    await child.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    await KillCapturedChildAsync(child).ConfigureAwait(false);
                    throw new InvalidOperationException(
                        "Rejected ReceiptPrototype child did not terminate before listener startup.");
                }
                string output = await outputTask.ConfigureAwait(false);
                string error = await errorTask.ConfigureAwait(false);
                return new PostgresServerExitEvidence(
                    child.Id,
                    startTime,
                    child.ExitTime.ToUniversalTime(),
                    child.ExitCode,
                    OutputPublishesListener(output),
                    output,
                    error);
            }
            finally
            {
                if (!child.HasExited) await KillCapturedChildAsync(child).ConfigureAwait(false);
                child.Dispose();
            }
        }

        internal Task<HttpFixtureResult> TicketAsync(Guid profileId, string puzzleId) => SendAsync(
            HttpMethod.Post,
            "/v1/tickets",
            profileId,
            JsonSerializer.Serialize(new
            {
                profile_id = profileId,
                kind = "puzzle_completed",
                content_id = puzzleId
            }));

        internal Task<HttpFixtureResult> CompleteAsync(
            Guid eventId,
            Guid profileId,
            Guid ticketId,
            string puzzleId,
            string[] commands) => SendAsync(
                HttpMethod.Post,
                "/v1/completions",
                profileId,
                JsonSerializer.Serialize(new
                {
                    schema_version = 1,
                    event_id = eventId,
                    profile_id = profileId,
                    kind = "puzzle_completed",
                    authorization_id = ticketId,
                    occurred_at = new DateTimeOffset(2026, 9, 14, 8, 1, 0, TimeSpan.Zero),
                    payload = new { puzzle_id = puzzleId, commands }
                }));

        internal async Task<PostgresServerExitEvidence> WaitForExitAsync(TimeSpan timeout)
        {
            if (exitEvidence != null) return exitEvidence;
            using var timeoutSource = new CancellationTokenSource(timeout);
            try
            {
                await process.WaitForExitAsync(timeoutSource.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw new InvalidOperationException("ReceiptPrototype child did not terminate within the crash timeout.");
            }
            return await CaptureExitEvidenceAsync().ConfigureAwait(false);
        }

        private async Task<HttpFixtureResult> SendAsync(
            HttpMethod method,
            string path,
            Guid profileId,
            string body)
        {
            using var request = new HttpRequestMessage(method, path);
            request.Headers.Add(PrototypeHeaders.TestProfileScope, profileId.ToString("D"));
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");
            using HttpResponseMessage response = await client.SendAsync(request).ConfigureAwait(false);
            return new HttpFixtureResult(
                response.StatusCode,
                await response.Content.ReadAsStringAsync().ConfigureAwait(false));
        }

        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref disposed, 1) != 0) return;
            client.Dispose();
            Exception? cleanupError = null;
            try
            {
                if (!process.HasExited)
                    await KillCapturedChildAsync(process).ConfigureAwait(false);
                await CaptureExitEvidenceAsync().ConfigureAwait(false);
                CapturedProcessExited = ProcessIdentityIsAbsent(processId, startTimeUtc);
                if (!CapturedProcessExited)
                    throw new InvalidOperationException("Captured ReceiptPrototype child identity is still alive.");
                CleanupIdentityPreserved = true;
                VerifyPortCanRebind(BaseAddress.Port);
                PortRebindVerified = true;
                Console.WriteLine(
                    "APP_STOP process_id=" + processId.ToString(CultureInfo.InvariantCulture) +
                    " address=" + BaseAddress.AbsoluteUri +
                    " captured_process_exited=true port_rebind_verified=true cleanup_identity_preserved=true");
            }
            catch (Exception error)
            {
                cleanupError = error;
            }
            finally
            {
                process.Dispose();
            }
            if (cleanupError != null) throw cleanupError;
        }

        private async Task<PostgresServerExitEvidence> CaptureExitEvidenceAsync()
        {
            if (exitEvidence != null) return exitEvidence;
            if (!process.HasExited)
                throw new InvalidOperationException("ReceiptPrototype exit evidence requested while child is running.");
            string output = startupOutput + await remainingOutputTask.ConfigureAwait(false);
            string error = await standardErrorTask.ConfigureAwait(false);
            exitEvidence = new PostgresServerExitEvidence(
                processId,
                startTimeUtc,
                process.ExitTime.ToUniversalTime(),
                process.ExitCode,
                listenerPublished: true,
                output,
                error);
            return exitEvidence;
        }

        private static Process StartChild(IReadOnlyList<string> arguments)
        {
            string executableName = OperatingSystem.IsWindows() ? "ReceiptPrototype.exe" : "ReceiptPrototype";
            string executable = Path.Combine(AppContext.BaseDirectory, executableName);
            if (!File.Exists(executable))
                throw new InvalidOperationException("ReceiptPrototype process artifact is missing.");
            var start = new ProcessStartInfo(executable)
            {
                WorkingDirectory = AppContext.BaseDirectory,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            foreach (string key in PostgreSqlEnvironmentKeys) start.Environment.Remove(key);
            foreach (string argument in arguments) start.ArgumentList.Add(argument);
            return Process.Start(start)
                ?? throw new InvalidOperationException("ReceiptPrototype child process did not start.");
        }

        private static async Task KillCapturedChildAsync(Process child)
        {
            if (child.HasExited) return;
            child.Kill(entireProcessTree: true);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            try
            {
                await child.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw new InvalidOperationException("Captured ReceiptPrototype child did not exit after forced cleanup.");
            }
        }

        private static bool ProcessIdentityIsAbsent(int capturedProcessId, DateTime capturedStartTimeUtc)
        {
            try
            {
                using Process candidate = Process.GetProcessById(capturedProcessId);
                return candidate.StartTime.ToUniversalTime() != capturedStartTimeUtc;
            }
            catch (ArgumentException)
            {
                return true;
            }
        }

        private static void VerifyPortCanRebind(int port)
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

        private static bool OutputPublishesListener(string output)
        {
            using var reader = new StringReader(output);
            while (reader.ReadLine() is string line)
                if (line.StartsWith(AddressPrefix, StringComparison.Ordinal)) return true;
            return false;
        }
    }
}
