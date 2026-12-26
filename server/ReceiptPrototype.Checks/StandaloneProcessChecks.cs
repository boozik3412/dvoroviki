using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Dvoroviki.ReceiptPrototype;

namespace Dvoroviki.ReceiptPrototype.Checks
{
    internal static partial class Program
    {
        private static async Task RunStandaloneProcessChecks()
        {
            await Run("Ambient Kestrel endpoint cannot add a listener", AmbientKestrelEndpointIsIgnored);
            await Run("Standalone system clock advances between operations", StandaloneSystemClockAdvances);
        }

        private static async Task AmbientKestrelEndpointIsIgnored()
        {
            int ambientPort = ReserveLoopbackPort();
            var environment = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["Kestrel__Endpoints__ReviewRegression__Url"] = "http://127.0.0.1:" + ambientPort
            };
            await using StandaloneServerProcess server = await StandaloneServerProcess.Start(environment);
            Equal("127.0.0.1", server.BaseAddress.Host, "standalone host");
            Check(server.BaseAddress.Port != ambientPort, "ambient endpoint became the prototype base address");
            Check(CanBindLoopback(ambientPort), "ambient Kestrel endpoint opened an additional listener");
        }

        private static async Task StandaloneSystemClockAdvances()
        {
            await using StandaloneServerProcess server = await StandaloneServerProcess.Start();
            using var client = new HttpClient { BaseAddress = server.BaseAddress };
            HttpResult first = await IssueStandaloneTicket(client, SyntheticProfiles.ProfileA, "PUZ-001");
            Status(HttpStatusCode.Created, first, "first system-clock ticket");
            DateTimeOffset firstIssuedAt = Value<DateTimeOffset>(Object(first)["issued_at"], "first issued_at");
            DateTimeOffset deadline = DateTimeOffset.UtcNow.AddSeconds(2);
            while (DateTimeOffset.UtcNow <= firstIssuedAt && DateTimeOffset.UtcNow < deadline)
                await Task.Delay(1);
            Check(DateTimeOffset.UtcNow > firstIssuedAt, "system UTC did not advance during the test window");

            HttpResult second = await IssueStandaloneTicket(client, SyntheticProfiles.ProfileB, "PUZ-002");
            Status(HttpStatusCode.Created, second, "second system-clock ticket");
            DateTimeOffset secondIssuedAt = Value<DateTimeOffset>(Object(second)["issued_at"], "second issued_at");
            Check(secondIssuedAt > firstIssuedAt,
                "standalone issued_at stayed frozen at " + firstIssuedAt.ToString("O"));
        }

        private static async Task<HttpResult> IssueStandaloneTicket(HttpClient client, Guid profileId, string puzzleId)
        {
            string json = JsonSerializer.Serialize(new
            {
                profile_id = profileId,
                kind = "puzzle_completed",
                content_id = puzzleId
            });
            using var request = new HttpRequestMessage(HttpMethod.Post, "/v1/tickets");
            request.Headers.Add(PrototypeHeaders.TestProfileScope, profileId.ToString());
            request.Content = new StringContent(json, Encoding.UTF8, "application/json");
            using HttpResponseMessage response = await client.SendAsync(request);
            return new HttpResult(response.StatusCode, await response.Content.ReadAsStringAsync());
        }

        private static int ReserveLoopbackPort()
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            try { return ((IPEndPoint)listener.LocalEndpoint).Port; }
            finally { listener.Stop(); }
        }

        private static bool CanBindLoopback(int port)
        {
            var listener = new TcpListener(IPAddress.Loopback, port);
            try
            {
                listener.Start();
                return true;
            }
            catch (SocketException)
            {
                return false;
            }
            finally
            {
                listener.Stop();
            }
        }
    }

    internal sealed class StandaloneServerProcess : IAsyncDisposable
    {
        private const string AddressPrefix = "INTERNAL ReceiptPrototype listening on ";
        private readonly Process process;

        private StandaloneServerProcess(Process process, Uri baseAddress)
        {
            this.process = process;
            BaseAddress = baseAddress;
        }

        internal Uri BaseAddress { get; }

        internal static async Task<StandaloneServerProcess> Start(IReadOnlyDictionary<string, string>? environment = null)
        {
            string executable = Path.Combine(AppContext.BaseDirectory, "ReceiptPrototype.exe");
            if (!File.Exists(executable)) throw new InvalidOperationException("Standalone server executable is missing: " + executable);
            var start = new ProcessStartInfo(executable)
            {
                WorkingDirectory = AppContext.BaseDirectory,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            if (environment != null)
                foreach (KeyValuePair<string, string> item in environment)
                    start.Environment[item.Key] = item.Value;
            Process child = Process.Start(start) ?? throw new InvalidOperationException("Failed to start standalone server process.");
            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                while (true)
                {
                    string? line = await child.StandardOutput.ReadLineAsync(timeout.Token);
                    if (line == null)
                    {
                        string error = await child.StandardError.ReadToEndAsync(timeout.Token);
                        throw new InvalidOperationException(
                            "Standalone server exited before publishing its address. exit=" + child.ExitCode + " stderr=" + error);
                    }
                    if (line.StartsWith(AddressPrefix, StringComparison.Ordinal))
                        return new StandaloneServerProcess(child, new Uri(line.Substring(AddressPrefix.Length)));
                }
            }
            catch
            {
                await Stop(child);
                child.Dispose();
                throw;
            }
        }

        public async ValueTask DisposeAsync()
        {
            await Stop(process);
            process.Dispose();
        }

        private static async Task Stop(Process child)
        {
            if (!child.HasExited)
            {
                child.Kill(true);
                await child.WaitForExitAsync();
            }
        }
    }
}
