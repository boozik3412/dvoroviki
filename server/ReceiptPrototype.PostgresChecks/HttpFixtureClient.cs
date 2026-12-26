using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Dvoroviki.ReceiptPrototype;

namespace Dvoroviki.ReceiptPrototype.PostgresChecks
{
    internal sealed class HttpFixtureResult
    {
        internal HttpFixtureResult(HttpStatusCode statusCode, string body)
        {
            StatusCode = statusCode;
            Body = body;
            Json = string.IsNullOrWhiteSpace(body) ? null : JsonNode.Parse(body);
        }

        internal HttpStatusCode StatusCode { get; }
        internal string Body { get; }
        internal JsonNode? Json { get; }
    }

    internal sealed class HttpFixtureClient : IAsyncDisposable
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
        private readonly HttpClient client;
        private int disposed;

        private HttpFixtureClient(Process process, Uri baseAddress)
        {
            this.process = process;
            BaseAddress = baseAddress;
            client = new HttpClient { BaseAddress = baseAddress, Timeout = TimeSpan.FromSeconds(10) };
        }

        internal Uri BaseAddress { get; }
        internal int ProcessId => process.Id;

        internal static async Task<HttpFixtureClient> StartAsync(
            PostgresTestCluster cluster,
            string contentDirectory)
        {
            if (cluster == null) throw new ArgumentNullException(nameof(cluster));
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
            start.ArgumentList.Add("--storage");
            start.ArgumentList.Add("postgres-fixture");
            start.ArgumentList.Add("--postgres-port");
            start.ArgumentList.Add(cluster.Port.ToString(System.Globalization.CultureInfo.InvariantCulture));
            start.ArgumentList.Add("--postgres-database");
            start.ArgumentList.Add("postgres");
            start.ArgumentList.Add("--postgres-user");
            start.ArgumentList.Add("dvoroviki_fixture");
            start.ArgumentList.Add("--postgres-marker");
            start.ArgumentList.Add(cluster.FixtureMarker.ToString("D"));
            start.ArgumentList.Add("--fixture-content-directory");
            start.ArgumentList.Add(Path.GetFullPath(contentDirectory));

            Process child = Process.Start(start)
                ?? throw new InvalidOperationException("ReceiptPrototype child process did not start.");
            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
                while (true)
                {
                    string? line = await child.StandardOutput.ReadLineAsync(timeout.Token).ConfigureAwait(false);
                    if (line == null)
                        throw new InvalidOperationException(
                            "ReceiptPrototype exited before publishing its listener. exit=" + child.ExitCode);
                    if (!line.StartsWith(AddressPrefix, StringComparison.Ordinal)) continue;
                    var result = new HttpFixtureClient(child, new Uri(line.Substring(AddressPrefix.Length)));
                    Console.WriteLine("APP_START process_id=" + child.Id + " address=" + result.BaseAddress);
                    return result;
                }
            }
            catch
            {
                await StopAsync(child).ConfigureAwait(false);
                child.Dispose();
                throw;
            }
        }

        internal static string[] Solution(string puzzleId) => (string[])Solutions[puzzleId].Clone();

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
            string[] commands,
            DateTimeOffset? occurredAt = null) => SendAsync(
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
                    occurred_at = occurredAt ?? new DateTimeOffset(2026, 9, 14, 8, 1, 0, TimeSpan.Zero),
                    payload = new { puzzle_id = puzzleId, commands }
                }));

        internal Task<HttpFixtureResult> ActivityStartAsync(Guid scope, Guid profileId,
            Guid deviceId, long revision) => SendAsync(
                HttpMethod.Post, "/v1/activity/start", scope,
                JsonSerializer.Serialize(new
                {
                    schema_version = 1, profile_id = profileId, device_id = deviceId,
                    capability = "ready", region_id = "region-fixture-01", revision
                }));

        internal Task<HttpFixtureResult> ActivityFinishAsync(Guid scope, Guid leaseId,
            string body) => SendAsync(HttpMethod.Post,
                "/v1/activity/" + leaseId + "/finish", scope, body);

        internal Task<HttpFixtureResult> GetStateAsync(Guid profileId) => SendAsync(
            HttpMethod.Get, "/v1/profiles/" + profileId + "/state", profileId, null);

        internal Task<HttpFixtureResult> GetReceiptAsync(Guid profileId, Guid receiptId) => SendAsync(
            HttpMethod.Get, "/v1/receipts/" + receiptId, profileId, null);

        internal Task<HttpFixtureResult> HealthAsync(string path) => SendAsync(HttpMethod.Get, path, null, null);

        private async Task<HttpFixtureResult> SendAsync(
            HttpMethod method,
            string path,
            Guid? profileId,
            string? body)
        {
            using var request = new HttpRequestMessage(method, path);
            if (profileId.HasValue)
                request.Headers.Add(PrototypeHeaders.TestProfileScope, profileId.Value.ToString("D"));
            if (body != null) request.Content = new StringContent(body, Encoding.UTF8, "application/json");
            using HttpResponseMessage response = await client.SendAsync(request).ConfigureAwait(false);
            return new HttpFixtureResult(response.StatusCode,
                await response.Content.ReadAsStringAsync().ConfigureAwait(false));
        }

        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref disposed, 1) != 0) return;
            client.Dispose();
            int processId = process.Id;
            await StopAsync(process).ConfigureAwait(false);
            process.Dispose();
            Console.WriteLine("APP_STOP process_id=" + processId + " mode=forced_test_restart");
        }

        private static async Task StopAsync(Process child)
        {
            if (child.HasExited) return;
            child.Kill(entireProcessTree: true);
            await child.WaitForExitAsync().ConfigureAwait(false);
        }
    }
}
