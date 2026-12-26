using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Npgsql;

namespace Dvoroviki.ReceiptPrototype
{
    public sealed class ContainerConfiguration
    {
        private const string InvalidConfiguration = "Container configuration is invalid.";
        private static readonly string[] AllowedEnvironmentNameArray =
        {
            "DV_PG_HOST",
            "DV_PG_PORT",
            "DV_PG_DATABASE",
            "DV_PG_USERNAME",
            "DV_PG_PASSWORD_FILE",
            "DV_PG_SCHEMA_MARKER"
        };
        private readonly string password;

        private ContainerConfiguration(Guid schemaMarker, string password)
        {
            SchemaMarker = schemaMarker;
            this.password = password;
        }

        public static IReadOnlyList<string> AllowedEnvironmentNames { get; } =
            new ReadOnlyCollection<string>(AllowedEnvironmentNameArray);
        public string PostgresHost => "postgres";
        public int PostgresPort => 5432;
        public string PostgresDatabase => "dvoroviki_internal";
        public string PostgresUsername => "dvoroviki_internal";
        public string PasswordFile => "/run/secrets/postgres_password";
        public Guid SchemaMarker { get; }
        public string ListenerHost => IPAddress.Any.ToString();
        public int ListenerPort => 8080;
        public string ContentDirectory => "/app/content";
        public string BalancePath => "/app/content/balance.json";
        public string PuzzleFixturesPath => "/app/content/puzzle_fixtures.json";

        public static ContainerConfiguration ParseForTests(
            string[] args,
            IReadOnlyDictionary<string, string> environment,
            Func<string, byte[]> secretReader)
        {
            return Parse(args, environment, secretReader);
        }

        internal static ContainerConfiguration LoadForProcess(string[] args)
        {
            return Parse(args, ReadApplicationEnvironment(), ReadSecretFile);
        }

        internal NpgsqlDataSource CreateDataSource()
        {
            var builder = new NpgsqlConnectionStringBuilder
            {
                Host = PostgresHost,
                Port = PostgresPort,
                Database = PostgresDatabase,
                Username = PostgresUsername,
                Password = password,
                SslMode = SslMode.Disable,
                IncludeErrorDetail = false,
                Timeout = 10,
                CommandTimeout = 30,
                Pooling = true
            };
            return NpgsqlDataSource.Create(builder.ConnectionString);
        }

        private static ContainerConfiguration Parse(
            string[] args,
            IReadOnlyDictionary<string, string> environment,
            Func<string, byte[]> secretReader)
        {
            if (args == null || args.Length != 1 ||
                !string.Equals(args[0], "--container", StringComparison.Ordinal))
                throw new InvalidOperationException(InvalidConfiguration);
            if (environment == null || secretReader == null)
                throw new InvalidOperationException(InvalidConfiguration);

            foreach (string key in environment.Keys)
            {
                if (key.StartsWith("DV_", StringComparison.Ordinal) &&
                    !AllowedEnvironmentNameArray.Contains(key, StringComparer.Ordinal))
                    throw new InvalidOperationException(InvalidConfiguration);
            }

            RequireExact(environment, "DV_PG_HOST", "postgres");
            RequireExact(environment, "DV_PG_PORT", "5432");
            RequireExact(environment, "DV_PG_DATABASE", "dvoroviki_internal");
            RequireExact(environment, "DV_PG_USERNAME", "dvoroviki_internal");
            RequireExact(environment, "DV_PG_PASSWORD_FILE", "/run/secrets/postgres_password");
            if (!environment.TryGetValue("DV_PG_SCHEMA_MARKER", out string? markerText) ||
                !Guid.TryParseExact(markerText, "D", out Guid marker) ||
                marker == Guid.Empty ||
                !string.Equals(markerText, marker.ToString("D"), StringComparison.Ordinal))
                throw new InvalidOperationException(InvalidConfiguration);

            byte[] secretBytes;
            try
            {
                secretBytes = secretReader("/run/secrets/postgres_password");
            }
            catch
            {
                throw new InvalidOperationException(InvalidConfiguration);
            }
            string secret = DecodeSecret(secretBytes);
            return new ContainerConfiguration(marker, secret);
        }

        private static void RequireExact(
            IReadOnlyDictionary<string, string> environment,
            string name,
            string expected)
        {
            if (!environment.TryGetValue(name, out string? value) ||
                !string.Equals(value, expected, StringComparison.Ordinal))
                throw new InvalidOperationException(InvalidConfiguration);
        }

        private static string DecodeSecret(byte[] bytes)
        {
            if (bytes == null || bytes.Length < 1 || bytes.Length > 1024)
                throw new InvalidOperationException(InvalidConfiguration);
            string value;
            try
            {
                value = new UTF8Encoding(false, true).GetString(bytes);
            }
            catch (DecoderFallbackException)
            {
                throw new InvalidOperationException(InvalidConfiguration);
            }
            if (value.EndsWith("\r\n", StringComparison.Ordinal))
                value = value.Substring(0, value.Length - 2);
            else if (value.EndsWith("\n", StringComparison.Ordinal))
                value = value.Substring(0, value.Length - 1);
            if (string.IsNullOrWhiteSpace(value) || value.IndexOf('\0') >= 0 ||
                value.IndexOf('\r') >= 0 || value.IndexOf('\n') >= 0)
                throw new InvalidOperationException(InvalidConfiguration);
            return value;
        }

        private static IReadOnlyDictionary<string, string> ReadApplicationEnvironment()
        {
            var result = new Dictionary<string, string>(StringComparer.Ordinal);
            IDictionary values = Environment.GetEnvironmentVariables();
            foreach (DictionaryEntry item in values)
            {
                if (item.Key is not string key || !key.StartsWith("DV_", StringComparison.Ordinal)) continue;
                result[key] = item.Value?.ToString() ?? string.Empty;
            }
            return result;
        }

        private static byte[] ReadSecretFile(string path)
        {
            try
            {
                var info = new FileInfo(path);
                if (!info.Exists || (info.Attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0 ||
                    info.Length < 1 || info.Length > 1024)
                    throw new InvalidOperationException(InvalidConfiguration);
                if (OperatingSystem.IsWindows())
                {
                    if ((info.Attributes & FileAttributes.ReadOnly) == 0)
                        throw new InvalidOperationException(InvalidConfiguration);
                }
                else
                {
                    UnixFileMode mode = File.GetUnixFileMode(path);
                    UnixFileMode writeBits = UnixFileMode.UserWrite | UnixFileMode.GroupWrite | UnixFileMode.OtherWrite;
                    if ((mode & writeBits) != 0)
                        throw new InvalidOperationException(InvalidConfiguration);
                }
                return File.ReadAllBytes(path);
            }
            catch
            {
                throw new InvalidOperationException(InvalidConfiguration);
            }
        }
    }

    public static class ContainerHealthProbe
    {
        public static HealthProbeResult Live() =>
            new HealthProbeResult((int)HttpStatusCode.OK, "live", null);

        public static async ValueTask<HealthProbeResult> ReadyAsync(
            Func<CancellationToken, ValueTask<bool>> readiness,
            CancellationToken cancellationToken)
        {
            if (readiness == null) throw new ArgumentNullException(nameof(readiness));
            try
            {
                bool ready = await readiness(cancellationToken).ConfigureAwait(false);
                return ready
                    ? new HealthProbeResult((int)HttpStatusCode.OK, "ready", 2)
                    : new HealthProbeResult((int)HttpStatusCode.ServiceUnavailable, "not_ready", null);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch
            {
                return new HealthProbeResult((int)HttpStatusCode.ServiceUnavailable, "not_ready", null);
            }
        }
    }

    internal enum PrototypeProcessMode
    {
        InMemory,
        PostgresFixture,
        Container
    }

    internal sealed class PrototypeProcessConfiguration
    {
        private PrototypeProcessConfiguration(PrototypeProcessMode mode, PrototypeServerOptions options)
        {
            Mode = mode;
            Options = options;
        }

        internal PrototypeProcessMode Mode { get; }
        internal PrototypeServerOptions Options { get; }
        internal string ModeLabel => Mode switch
        {
            PrototypeProcessMode.InMemory => "in-memory",
            PrototypeProcessMode.PostgresFixture => "postgres-fixture",
            PrototypeProcessMode.Container => "container",
            _ => throw new InvalidOperationException("Unknown process mode.")
        };

        internal static PrototypeProcessConfiguration Parse(string[] args)
        {
            if (args == null) throw new InvalidOperationException("Process arguments are invalid.");
            if (args.Length == 0)
                return new PrototypeProcessConfiguration(
                    PrototypeProcessMode.InMemory,
                    new PrototypeServerOptions(AppContext.BaseDirectory));
            if (string.Equals(args[0], "--container", StringComparison.Ordinal))
            {
                ContainerConfiguration container = ContainerConfiguration.LoadForProcess(args);
                return new PrototypeProcessConfiguration(
                    PrototypeProcessMode.Container,
                    PrototypeServerOptions.CreateForContainer(container));
            }
            return ParsePostgresFixture(args);
        }

        private static PrototypeProcessConfiguration ParsePostgresFixture(string[] args)
        {
            if ((args.Length != 12 && args.Length != 14) || args.Length % 2 != 0)
                throw new InvalidOperationException("Process arguments are invalid.");
            var values = new Dictionary<string, string>(StringComparer.Ordinal);
            for (int index = 0; index < args.Length; index += 2)
            {
                string name = args[index];
                string value = args[index + 1];
                if (string.IsNullOrWhiteSpace(value) || !values.TryAdd(name, value))
                    throw new InvalidOperationException("Process arguments are invalid.");
            }
            string[] requiredNames =
            {
                "--storage", "--postgres-port", "--postgres-database", "--postgres-user",
                "--postgres-marker", "--fixture-content-directory"
            };
            string[] faultNames =
            {
                "--terminate-before-commit-event",
                "--terminate-after-commit-event"
            };
            int faultCount = faultNames.Count(values.ContainsKey);
            if (values.Keys.Any(name =>
                    !requiredNames.Contains(name, StringComparer.Ordinal) &&
                    !faultNames.Contains(name, StringComparer.Ordinal)) ||
                requiredNames.Any(name => !values.ContainsKey(name)) ||
                faultCount > 1 ||
                args.Length != (faultCount == 0 ? 12 : 14) ||
                !string.Equals(values["--storage"], "postgres-fixture", StringComparison.Ordinal) ||
                !string.Equals(values["--postgres-database"], "postgres", StringComparison.Ordinal) ||
                !string.Equals(values["--postgres-user"], "dvoroviki_fixture", StringComparison.Ordinal) ||
                !int.TryParse(values["--postgres-port"], NumberStyles.None, CultureInfo.InvariantCulture, out int port) ||
                !Guid.TryParseExact(values["--postgres-marker"], "D", out Guid marker) ||
                marker == Guid.Empty ||
                !string.Equals(values["--postgres-marker"], marker.ToString("D"), StringComparison.Ordinal))
                throw new InvalidOperationException("Process arguments are invalid.");

            PrototypeProcessFaultOptions processFaults = PrototypeProcessFaultOptions.None;
            if (values.TryGetValue("--terminate-before-commit-event", out string? beforeEvent))
                processFaults = PrototypeProcessFaultOptions.TerminateBeforeCommit(ParseFaultEvent(beforeEvent));
            else if (values.TryGetValue("--terminate-after-commit-event", out string? afterEvent))
                processFaults = PrototypeProcessFaultOptions.TerminateAfterCommit(ParseFaultEvent(afterEvent));

            string contentDirectory = ValidateOwnedFixtureContent(values["--fixture-content-directory"]);
            var postgres = new PostgresPrototypeOptions(port, "postgres", "dvoroviki_fixture", marker);
            return new PrototypeProcessConfiguration(
                PrototypeProcessMode.PostgresFixture,
                PrototypeServerOptions.CreateForPostgresFixture(contentDirectory, postgres, processFaults));
        }

        private static Guid ParseFaultEvent(string value)
        {
            if (!Guid.TryParseExact(value, "D", out Guid eventId) ||
                eventId == Guid.Empty ||
                !string.Equals(value, eventId.ToString("D"), StringComparison.Ordinal))
                throw new InvalidOperationException("Process arguments are invalid.");
            return eventId;
        }

        private static string ValidateOwnedFixtureContent(string value)
        {
            string fullPath = Path.GetFullPath(value);
            if (!Directory.Exists(fullPath) ||
                !File.Exists(Path.Combine(fullPath, "balance.json")) ||
                !File.Exists(Path.Combine(fullPath, "puzzle_fixtures.json")))
                throw new InvalidOperationException("Process arguments are invalid.");
            string ownedBuildRoot = FindOwnedBuildRoot();
            string rootWithSeparator = Path.TrimEndingDirectorySeparator(ownedBuildRoot) + Path.DirectorySeparatorChar;
            StringComparison comparison = OperatingSystem.IsWindows()
                ? StringComparison.OrdinalIgnoreCase
                : StringComparison.Ordinal;
            if (!fullPath.StartsWith(rootWithSeparator, comparison))
                throw new InvalidOperationException("Process arguments are invalid.");
            return fullPath;
        }

        private static string FindOwnedBuildRoot()
        {
            DirectoryInfo? current = new DirectoryInfo(Path.GetFullPath(AppContext.BaseDirectory));
            while (current != null)
            {
                if (string.Equals(current.Name, "DV-Q011", StringComparison.OrdinalIgnoreCase) &&
                    current.Parent != null &&
                    string.Equals(current.Parent.Name, "builds", StringComparison.OrdinalIgnoreCase))
                    return current.FullName;
                current = current.Parent;
            }
            throw new InvalidOperationException("Process arguments are invalid.");
        }
    }
}
