using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Dvoroviki.ReceiptPrototype;

namespace Dvoroviki.ReceiptPrototype.PostgresChecks
{
    internal static partial class Program
    {
        private static void RegisterContainerContractChecks()
        {
            Add("container-contract", "Valid synthetic config exposes exact fixed listener and content", () =>
            {
                Guid marker = Guid.Parse("11111111-2222-4333-8444-555555555555");
                IReadOnlyDictionary<string, string> environment = ValidContainerEnvironment(marker);
                string? requestedPath = null;
                ContainerConfiguration config = ContainerConfiguration.ParseForTests(
                    new[] { "--container" }, environment, path =>
                    {
                        requestedPath = path;
                        return Encoding.UTF8.GetBytes("synthetic-test-password\n");
                    });
                Equal("postgres", config.PostgresHost, "container postgres host");
                Equal(5432, config.PostgresPort, "container postgres port");
                Equal("dvoroviki_internal", config.PostgresDatabase, "container database");
                Equal("dvoroviki_internal", config.PostgresUsername, "container username");
                Equal("/run/secrets/postgres_password", config.PasswordFile, "container password file");
                Equal("/run/secrets/postgres_password", requestedPath, "secret reader path");
                Equal(marker, config.SchemaMarker, "container schema marker");
                Equal("0.0.0.0", config.ListenerHost, "container listener host");
                Equal(8080, config.ListenerPort, "container listener port");
                Equal("/app/content", config.ContentDirectory, "container content directory");
                Equal("/app/content/balance.json", config.BalancePath, "container balance path");
                Equal("/app/content/puzzle_fixtures.json", config.PuzzleFixturesPath,
                    "container puzzle fixtures path");
                return Task.CompletedTask;
            });

            Add("container-contract", "Container rejects missing, unknown and wrong fixed DV configuration", async () =>
            {
                Guid marker = Guid.Parse("11111111-2222-4333-8444-555555555555");
                var cases = new List<IReadOnlyDictionary<string, string>>();
                foreach (string required in ContainerConfiguration.AllowedEnvironmentNames)
                {
                    var missing = new Dictionary<string, string>(ValidContainerEnvironment(marker), StringComparer.Ordinal);
                    missing.Remove(required);
                    cases.Add(missing);
                }
                var unknown = new Dictionary<string, string>(ValidContainerEnvironment(marker), StringComparer.Ordinal)
                {
                    ["DV_UNKNOWN"] = "not-used"
                };
                cases.Add(unknown);
                cases.Add(ChangedEnvironment(marker, "DV_PG_HOST", "127.0.0.1"));
                cases.Add(ChangedEnvironment(marker, "DV_PG_PORT", "15432"));
                cases.Add(ChangedEnvironment(marker, "DV_PG_DATABASE", "postgres"));
                cases.Add(ChangedEnvironment(marker, "DV_PG_USERNAME", "postgres"));
                cases.Add(ChangedEnvironment(marker, "DV_PG_PASSWORD_FILE", "relative-secret"));
                foreach (IReadOnlyDictionary<string, string> candidate in cases)
                {
                    await RejectContainerAsync(() => ContainerConfiguration.ParseForTests(
                        new[] { "--container" }, candidate, _ => Encoding.UTF8.GetBytes("synthetic")));
                }
            });

            Add("container-contract", "Container rejects noncanonical marker and malformed secret bytes", async () =>
            {
                Guid marker = Guid.Parse("11111111-2222-4333-8444-555555555555");
                foreach (string invalidMarker in new[]
                {
                    string.Empty,
                    Guid.Empty.ToString("D"),
                    marker.ToString("N"),
                    "aaaaaaaa-bbbb-4ccc-8ddd-eeeeeeeeeeee".ToUpperInvariant(),
                    "not-a-guid"
                })
                {
                    await RejectContainerAsync(() => ContainerConfiguration.ParseForTests(
                        new[] { "--container" }, ChangedEnvironment(marker, "DV_PG_SCHEMA_MARKER", invalidMarker),
                        _ => Encoding.UTF8.GetBytes("synthetic")));
                }

                byte[][] invalidSecrets =
                {
                    Array.Empty<byte>(),
                    new byte[1025],
                    new byte[] { 0xff, 0xfe },
                    Encoding.UTF8.GetBytes("abc\0def"),
                    Encoding.UTF8.GetBytes("abc\ndef"),
                    Encoding.UTF8.GetBytes(" \r\n")
                };
                foreach (byte[] bytes in invalidSecrets)
                {
                    await RejectContainerAsync(() => ContainerConfiguration.ParseForTests(
                        new[] { "--container" }, ValidContainerEnvironment(marker), _ => bytes));
                }
            });

            Add("container-contract", "Container rejects mixed or unknown command-line arguments", async () =>
            {
                Guid marker = Guid.Parse("11111111-2222-4333-8444-555555555555");
                IReadOnlyDictionary<string, string> environment = ValidContainerEnvironment(marker);
                foreach (string[] args in new[]
                {
                    Array.Empty<string>(),
                    new[] { "--container", "--storage", "postgres-fixture" },
                    new[] { "--container", "--postgres-port", "15432" },
                    new[] { "--container", "--connection-string", "synthetic" },
                    new[] { "--container", "--unknown" }
                })
                {
                    await RejectContainerAsync(() => ContainerConfiguration.ParseForTests(
                        args, environment, _ => Encoding.UTF8.GetBytes("synthetic")));
                }
            });

            Add("container-contract", "Ambient PostgreSQL and host settings cannot override container config", () =>
            {
                Guid marker = Guid.Parse("11111111-2222-4333-8444-555555555555");
                var environment = new Dictionary<string, string>(ValidContainerEnvironment(marker), StringComparer.Ordinal)
                {
                    ["PGHOST"] = "ambient-host",
                    ["PGPORT"] = "9999",
                    ["PGPASSWORD"] = "ambient-password",
                    ["DATABASE_URL"] = "postgres://ambient",
                    ["ASPNETCORE_URLS"] = "http://127.0.0.1:9998",
                    ["DOTENV_CONFIG_PATH"] = ".env"
                };
                ContainerConfiguration config = ContainerConfiguration.ParseForTests(
                    new[] { "--container" }, environment, _ => Encoding.UTF8.GetBytes("synthetic"));
                Equal("postgres", config.PostgresHost, "ambient-proof host");
                Equal(5432, config.PostgresPort, "ambient-proof port");
                Equal("0.0.0.0", config.ListenerHost, "ambient-proof listener");
                return Task.CompletedTask;
            });

            Add("container-contract", "Health probe shapes are exact and readiness errors are sanitized", async () =>
            {
                HealthProbeResult live = ContainerHealthProbe.Live();
                Equal((int)HttpStatusCode.OK, live.StatusCode, "live status code");
                Equal("{\"status\":\"live\"}", JsonSerializer.Serialize(live), "live response");

                HealthProbeResult ready = await ContainerHealthProbe.ReadyAsync(
                    _ => new ValueTask<bool>(true), CancellationToken.None);
                Equal((int)HttpStatusCode.OK, ready.StatusCode, "ready status code");
                Equal("{\"status\":\"ready\",\"schema_version\":2}", JsonSerializer.Serialize(ready), "ready response");

                HealthProbeResult falseResult = await ContainerHealthProbe.ReadyAsync(
                    _ => new ValueTask<bool>(false), CancellationToken.None);
                Equal((int)HttpStatusCode.ServiceUnavailable, falseResult.StatusCode, "false readiness status");
                Equal("{\"status\":\"not_ready\"}", JsonSerializer.Serialize(falseResult), "false readiness response");

                HealthProbeResult failed = await ContainerHealthProbe.ReadyAsync(
                    _ => ValueTask.FromException<bool>(new InvalidOperationException(
                        "sensitive-host sensitive-user sensitive-marker sensitive-secret-path")),
                    CancellationToken.None);
                string failedJson = JsonSerializer.Serialize(failed);
                Equal((int)HttpStatusCode.ServiceUnavailable, failed.StatusCode, "failed readiness status");
                Equal("{\"status\":\"not_ready\"}", failedJson, "failed readiness response");
                Check(!failedJson.Contains("sensitive", StringComparison.Ordinal),
                    "Readiness response leaked exception details.");
            });

            Add("container-contract", "Default in-memory server does not expose PostgreSQL health routes", async () =>
            {
                string repositoryRoot = Directory.GetParent(ServerRoot())?.FullName
                    ?? throw new InvalidOperationException("Repository root is unavailable.");
                var options = new PrototypeServerOptions(Path.Combine(repositoryRoot, "data"));
                await using RunningPrototypeServer server = await PrototypeServer.StartAsync(options);
                using var client = new HttpClient { BaseAddress = server.BaseAddress };
                using HttpResponseMessage live = await client.GetAsync("/health/live");
                Equal(HttpStatusCode.NotFound, live.StatusCode, "default live route status");
                using HttpResponseMessage ready = await client.GetAsync("/health/ready");
                Equal(HttpStatusCode.NotFound, ready.StatusCode, "default ready route status");
            });

            Add("container-contract", "Default process does not claim a PostgreSQL schema version", async () =>
            {
                await using DefaultModeProcess process = await DefaultModeProcess.StartAsync();
                Check(process.StartupMetadata.Contains("mode=in-memory", StringComparison.Ordinal),
                    "Default process did not identify in-memory mode.");
                Check(process.StartupMetadata.Contains("schema_version=not_applicable", StringComparison.Ordinal),
                    "Default process claimed an applicable PostgreSQL schema version.");
                Check(!process.StartupMetadata.Contains("schema_version=2", StringComparison.Ordinal),
                    "Default process falsely claimed PostgreSQL schema version 2.");
            });

            Add("container-contract", "Ambient Development cannot change the effective host environment", async () =>
            {
                string? previousDotnet = Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT");
                string? previousAspNet = Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT");
                try
                {
                    Environment.SetEnvironmentVariable("DOTNET_ENVIRONMENT", "Development");
                    Environment.SetEnvironmentVariable("ASPNETCORE_ENVIRONMENT", "Development");
                    string repositoryRoot = Directory.GetParent(ServerRoot())?.FullName
                        ?? throw new InvalidOperationException("Repository root is unavailable.");
                    var options = new PrototypeServerOptions(Path.Combine(repositoryRoot, "data"));
                    await using RunningPrototypeServer server = await PrototypeServer.StartAsync(options);
                    Equal("Production", ReadEffectiveEnvironmentName(server), "effective host environment");
                }
                finally
                {
                    Environment.SetEnvironmentVariable("DOTNET_ENVIRONMENT", previousDotnet);
                    Environment.SetEnvironmentVariable("ASPNETCORE_ENVIRONMENT", previousAspNet);
                }
            });
        }

        private static IReadOnlyDictionary<string, string> ValidContainerEnvironment(Guid marker) =>
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["DV_PG_HOST"] = "postgres",
                ["DV_PG_PORT"] = "5432",
                ["DV_PG_DATABASE"] = "dvoroviki_internal",
                ["DV_PG_USERNAME"] = "dvoroviki_internal",
                ["DV_PG_PASSWORD_FILE"] = "/run/secrets/postgres_password",
                ["DV_PG_SCHEMA_MARKER"] = marker.ToString("D")
            };

        private static IReadOnlyDictionary<string, string> ChangedEnvironment(
            Guid marker,
            string key,
            string value)
        {
            var result = new Dictionary<string, string>(ValidContainerEnvironment(marker), StringComparer.Ordinal)
            {
                [key] = value
            };
            return result;
        }

        private static async Task RejectContainerAsync(Func<ContainerConfiguration> action)
        {
            try
            {
                action();
            }
            catch (InvalidOperationException error)
            {
                Check(!error.Message.Contains("synthetic", StringComparison.Ordinal),
                    "Container rejection leaked a synthetic secret/config value.");
                return;
            }
            await Task.CompletedTask;
            throw new InvalidOperationException("Expected container configuration rejection.");
        }

        private static string ReadEffectiveEnvironmentName(RunningPrototypeServer server)
        {
            FieldInfo appField = typeof(RunningPrototypeServer).GetField(
                "app", BindingFlags.Instance | BindingFlags.NonPublic)
                ?? throw new InvalidOperationException("Running server application field is unavailable.");
            object app = appField.GetValue(server)
                ?? throw new InvalidOperationException("Running server application is unavailable.");
            PropertyInfo environmentProperty = app.GetType().GetProperty(
                "Environment", BindingFlags.Instance | BindingFlags.Public)
                ?? throw new InvalidOperationException("Running server environment is unavailable.");
            object environment = environmentProperty.GetValue(app)
                ?? throw new InvalidOperationException("Running server environment value is unavailable.");
            PropertyInfo nameProperty = environment.GetType().GetProperty(
                "EnvironmentName", BindingFlags.Instance | BindingFlags.Public)
                ?? throw new InvalidOperationException("Host environment name is unavailable.");
            return nameProperty.GetValue(environment) as string
                ?? throw new InvalidOperationException("Host environment name value is unavailable.");
        }
    }

    internal sealed class DefaultModeProcess : IAsyncDisposable
    {
        private const string AddressPrefix = "INTERNAL ReceiptPrototype listening on ";
        private readonly Process process;
        private int disposed;

        private DefaultModeProcess(Process process, string startupMetadata)
        {
            this.process = process;
            StartupMetadata = startupMetadata;
        }

        internal string StartupMetadata { get; }

        internal static async Task<DefaultModeProcess> StartAsync()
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
            Process child = Process.Start(start)
                ?? throw new InvalidOperationException("Default ReceiptPrototype child process did not start.");
            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
                string? address = await child.StandardOutput.ReadLineAsync(timeout.Token);
                if (address == null || !address.StartsWith(AddressPrefix, StringComparison.Ordinal))
                    throw new InvalidOperationException("Default process did not publish the expected listener line.");
                string? metadata = await child.StandardOutput.ReadLineAsync(timeout.Token);
                if (metadata == null)
                    throw new InvalidOperationException("Default process did not publish startup metadata.");
                return new DefaultModeProcess(child, metadata);
            }
            catch
            {
                await StopAsync(child);
                child.Dispose();
                throw;
            }
        }

        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref disposed, 1) != 0) return;
            await StopAsync(process);
            process.Dispose();
        }

        private static async Task StopAsync(Process child)
        {
            if (child.HasExited) return;
            child.Kill(entireProcessTree: true);
            await child.WaitForExitAsync();
        }
    }
}
