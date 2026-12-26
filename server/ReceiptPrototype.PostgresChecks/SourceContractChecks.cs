using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Dvoroviki.ReceiptPrototype;

namespace Dvoroviki.ReceiptPrototype.PostgresChecks
{
    internal static partial class Program
    {
        private static void RegisterSourceContractChecks()
        {
            Add("source-contract", "Process modes keep default, PostgreSQL fixture and container parsing disjoint", () =>
            {
                string source = ReadContractFile("server/ReceiptPrototype/ContainerConfiguration.cs");
                RequireContains(source, "enum PrototypeProcessMode", "process mode enum");
                RequireContains(source, "InMemory,", "in-memory process mode");
                RequireContains(source, "PostgresFixture,", "PostgreSQL fixture process mode");
                RequireContains(source, "Container", "container process mode");
                RequireContains(source, "if (args.Length == 0)", "default in-memory parser branch");
                RequireContains(source, "string.Equals(args[0], \"--container\"", "container parser branch");
                RequireContains(source, "return ParsePostgresFixture(args);", "fixture parser branch");
                foreach (string argument in new[]
                {
                    "--storage", "--postgres-port", "--postgres-database", "--postgres-user",
                    "--postgres-marker", "--fixture-content-directory"
                })
                {
                    RequireContains(source, "\"" + argument + "\"", "fixture argument " + argument);
                }
                Check(!source.Contains("--connection-string", StringComparison.Ordinal),
                    "Production parser exposes a connection-string argument.");
                return Task.CompletedTask;
            });

            Add("source-contract", "Container source constants, whitelist and health routes are exact", async () =>
            {
                Guid marker = Guid.Parse("11111111-2222-4333-8444-555555555555");
                var environment = new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["DV_PG_HOST"] = "postgres",
                    ["DV_PG_PORT"] = "5432",
                    ["DV_PG_DATABASE"] = "dvoroviki_internal",
                    ["DV_PG_USERNAME"] = "dvoroviki_internal",
                    ["DV_PG_PASSWORD_FILE"] = "/run/secrets/postgres_password",
                    ["DV_PG_SCHEMA_MARKER"] = marker.ToString("D")
                };
                string[] expectedNames = environment.Keys.ToArray();
                Check(expectedNames.SequenceEqual(ContainerConfiguration.AllowedEnvironmentNames,
                        StringComparer.Ordinal),
                    "Container environment whitelist or order changed.");
                ContainerConfiguration config = ContainerConfiguration.ParseForTests(
                    new[] { "--container" }, environment,
                    _ => Encoding.UTF8.GetBytes("synthetic-source-contract-password\n"));
                Equal("postgres", config.PostgresHost, "container host");
                Equal(5432, config.PostgresPort, "container port");
                Equal("dvoroviki_internal", config.PostgresDatabase, "container database");
                Equal("dvoroviki_internal", config.PostgresUsername, "container username");
                Equal("/run/secrets/postgres_password", config.PasswordFile, "container password file");
                Equal(marker, config.SchemaMarker, "container marker");
                Equal("0.0.0.0", config.ListenerHost, "container listener host");
                Equal(8080, config.ListenerPort, "container listener port");
                Equal("/app/content", config.ContentDirectory, "container content directory");

                string server = ReadContractFile("server/ReceiptPrototype/PrototypeServer.cs");
                RequireContains(server, "builder.Configuration.Sources.Clear();", "ambient host configuration clear");
                RequireContains(server, "server.Listen(options.ListenerAddress, options.ListenerPort)",
                    "explicit Kestrel listener");
                RequireContains(server, "app.MapGet(\"/health/live\"", "live health route");
                RequireContains(server, "app.MapGet(\"/health/ready\"", "ready health route");
                RequireContains(server, "if (options.DataSourceFactory != null) MapHealthRoutes(app, store);",
                    "PostgreSQL-only health route gate");

                HealthProbeResult live = ContainerHealthProbe.Live();
                Equal(200, live.StatusCode, "live status");
                HealthProbeResult ready = await ContainerHealthProbe.ReadyAsync(
                    _ => new ValueTask<bool>(true), default);
                Equal(200, ready.StatusCode, "ready status");
                Equal(2, ready.SchemaVersion, "ready schema version");
            });

            Add("source-contract", "Schema v1→v2 is additive and the puzzle seed remains non-destructive", () =>
            {
                string schema = ReadContractFile("server/ReceiptPrototype/Storage/PostgresSchema.cs");
                string sql = ReadContractFile("server/ReceiptPrototype/Storage/001_initial.sql");
                string activity = ReadContractFile("server/ReceiptPrototype/Storage/002_activity.sql");
                RequireContains(schema, "private const int CurrentVersion = 2;", "schema version");
                RequireContains(schema, "pg_advisory_xact_lock(@lock_key)", "schema advisory lock");
                foreach (string relation in new[]
                {
                    "activity_leases:r", "activity_outbox:r", "activity_receipts:r",
                    "outbox:r", "profiles:r", "receipts:r", "schema_version:r", "tickets:r"
                })
                {
                    RequireContains(schema, "\"" + relation + "\"", "expected relation " + relation);
                }
                RequireContains(schema, "ON CONFLICT (profile_id) DO NOTHING", "non-destructive profile seed");
                Equal(5, Regex.Matches(sql, @"(?im)^CREATE TABLE ").Count, "schema table count");
                Equal(3, Regex.Matches(activity, @"(?im)^CREATE TABLE ").Count, "activity table count");
                RequireContains(activity, "ADD COLUMN activity_json jsonb NOT NULL", "additive activity state");
                RequireContains(activity, "UNIQUE (profile_id, active_slot)", "one profile lease");
                RequireContains(activity, "UNIQUE (device_id, active_slot)", "one device lease");
                RequireContains(activity, "UNIQUE (profile_id, event_id)", "activity idempotency");
                RequireContains(sql, "UNIQUE (profile_id, event_id)", "event idempotency constraint");
                RequireContains(sql, "ticket_id uuid NOT NULL UNIQUE", "single ticket completion constraint");
                RequireContains(sql, "receipt_id uuid PRIMARY KEY REFERENCES", "single outbox row constraint");
                AssertNoDestructiveSql(schema + "\n" + sql + "\n" + activity);
                Check(!sql.Contains("IF NOT EXISTS", StringComparison.OrdinalIgnoreCase),
                    "Initial schema silently repairs an existing partial schema.");
                return Task.CompletedTask;
            });

            Add("source-contract", "Process fault hooks retain exact fixture-only flags and exit codes", () =>
            {
                string parser = ReadContractFile("server/ReceiptPrototype/ContainerConfiguration.cs");
                string contracts = ReadContractFile("server/ReceiptPrototype/ApiContracts.cs");
                string store = ReadContractFile("server/ReceiptPrototype/Storage/PostgresReceiptStore.cs");
                string server = ReadContractFile("server/ReceiptPrototype/PrototypeServer.cs");
                Equal(2, CountOrdinal(parser, "\"--terminate-before-commit-event\""),
                    "before-commit parser flag count");
                Equal(2, CountOrdinal(parser, "\"--terminate-after-commit-event\""),
                    "after-commit parser flag count");
                RequireContains(parser, "faultCount > 1", "single process fault gate");
                RequireContains(parser, "PrototypeServerOptions.CreateForPostgresFixture",
                    "fault-bound fixture creation");
                RequireContains(contracts, "private const int BeforeCommitExitCode = 91;",
                    "before-commit exit code");
                RequireContains(contracts, "private const int AfterCommitExitCode = 92;",
                    "after-commit exit code");
                RequireContains(store, "processFaults.TerminateBeforeCommitIfMatched(input.EventId);",
                    "before-commit store boundary");
                RequireContains(server, "processFaults.TerminateAfterCommitIfMatched(input.EventId);",
                    "after-commit HTTP boundary");
                return Task.CompletedTask;
            });

            Add("source-contract", "Project and portable publish inputs stay framework-dependent and pinned", () =>
            {
                string project = ReadContractFile("server/ReceiptPrototype/ReceiptPrototype.csproj");
                RequireContains(project, "<TargetFramework>net10.0</TargetFramework>", "target framework");
                RequireContains(project, "<PackageReference Include=\"Npgsql\" Version=\"10.0.3\" />",
                    "exact Npgsql version");
                RequireContains(project, "<TreatWarningsAsErrors>true</TreatWarningsAsErrors>",
                    "warnings-as-errors gate");
                RequireContains(project, "Link=\"balance.json\"", "balance publish input");
                RequireContains(project, "Link=\"puzzle_fixtures.json\"", "puzzle publish input");
                Check(!project.Contains("<RuntimeIdentifier>", StringComparison.Ordinal) &&
                      !project.Contains("<SelfContained>", StringComparison.Ordinal),
                    "Project hard-codes a RID-specific or self-contained publish.");
                return Task.CompletedTask;
            });

            Add("source-contract", "Final orchestrator contains the full matrix and exact portable payload gate", () =>
            {
                string script = ReadContractFile("server/test-scripts/run-dv-q011.ps1");
                foreach (string token in new[]
                {
                    "[string]$DeploymentPackageDirectory",
                    "[switch]$SourcePrecommitOnly",
                    "function Resolve-ApplicationCommand",
                    "Resolve-ApplicationCommand 'dotnet'",
                    "Resolve-ApplicationCommand 'python'",
                    "Resolve-ApplicationCommand 'pwsh'",
                    "Resolve-ApplicationCommand 'git'",
                    "[int]$ExpectedCount = -1",
                    "Invoke-BaselineGuard",
                    "'toolchain'",
                    "'cluster-schema'",
                    "'persistence'",
                    "'crash'",
                    "'concurrency'",
                    "'container-contract'",
                    "'source-contract'",
                    "Progression.Checks/Progression.Checks.csproj",
                    "ChalkDuel.Checks/ChalkDuel.Checks.csproj",
                    "scripts/check_project.py",
                    "scripts/simulate_balance.py",
                    "scripts/render_registers.py",
                    "Invoke-PortableProcessSmoke",
                    "prepare-payload.ps1",
                    "-p:UseAppHost=false",
                    "-p:DebugType=None",
                    "-p:DebugSymbols=false",
                    "-p:StaticWebAssetsEnabled=false",
                    "-p:IsTransformWebConfigDisabled=true",
                    "git diff --check",
                    "Invoke-OwnedCleanupAudit"
                })
                {
                    RequireContains(script, token, "orchestrator token " + token);
                }
                RequireOrdered(script, new[]
                {
                    "'toolchain'", "'cluster-schema'", "'persistence'", "'crash'",
                    "'concurrency'", "'container-contract'", "'source-contract'"
                }, "PostgreSQL check group order");
                RequireContains(script, "if (-not $SourcePrecommitOnly)", "source-precommit branch");
                Check(!script.Contains("$ExpectedCount.Value", StringComparison.Ordinal),
                    "PowerShell boxes Nullable<int> as int, so ExpectedCount.Value is unsafe.");
                return Task.CompletedTask;
            });

            Add("source-contract", "Cleanup requires zero pidfiles and classifies lifecycle evidence", () =>
            {
                string script = ReadContractFile("server/test-scripts/run-dv-q011.ps1");
                foreach (string token in new[]
                {
                    "Assert-True ($postmasterPidFiles.Count -eq 0)",
                    "owned_cluster_starts",
                    "valid_lifecycle_stop_receipts",
                    "intentional_invalid_stop_receipts",
                    "remaining_postmaster_pid_files = 0",
                    "occupied by deterministic evidence failure check",
                    "Assert-True ($lifecycleStartFiles.Count -eq $lifecycleStopTotal)",
                    "Source-precommit lifecycle accounting must be exactly 0/0/0.",
                    "Full lifecycle accounting must be exactly 30/29/1.",
                    "lifecycle_receipts_complete = $true"
                })
                {
                    RequireContains(script, token, "cleanup contract token " + token);
                }
                Check(!script.Contains("Get-Content -LiteralPath $pidFile.FullName -TotalCount 1",
                        StringComparison.Ordinal),
                    "Cleanup audit reads stale pidfile process identities instead of rejecting pidfiles.");
                return Task.CompletedTask;
            });

            Add("source-contract", "Schema fingerprint is shared by startup and readiness with drift proofs", () =>
            {
                string schema = ReadContractFile("server/ReceiptPrototype/Storage/PostgresSchema.cs");
                string store = ReadContractFile("server/ReceiptPrototype/Storage/PostgresReceiptStore.cs");
                string cluster = ReadContractFile("server/ReceiptPrototype.PostgresChecks/ClusterSchemaChecks.cs");
                string persistence = ReadContractFile("server/ReceiptPrototype.PostgresChecks/PersistenceChecks.cs");
                foreach (string token in new[]
                {
                    "ExpectedCatalogSignature",
                    "ReadCatalogSignatureAsync",
                    "ValidateCatalogAsync",
                    "public static async ValueTask<bool> IsReadyAsync",
                    "pg_catalog.pg_attribute",
                    "pg_catalog.pg_constraint",
                    "pg_catalog.format_type",
                    "pg_catalog.pg_get_expr",
                    "con.conkey",
                    "con.confkey",
                    "idx.indisvalid",
                    "idx.indisready",
                    "idx.indisunique",
                    "idx.indimmediate",
                    "idx.indisprimary",
                    "idx.indisexclusion",
                    "pg_catalog.pg_namespace AS ref_namespace",
                    "ref_namespace.nspname",
                    "dvoroviki_receipt.profiles",
                    "dvoroviki_receipt.tickets"
                })
                {
                    RequireContains(schema, token, "schema fingerprint token " + token);
                }
                RequireContains(store, "PostgresSchema.IsReadyAsync(dataSource, schemaMarker",
                    "store readiness delegation");
                RequireContains(cluster,
                    "Exact schema fingerprint rejects five-table lookalike without required constraints",
                    "malformed complete-schema check");
                RequireContains(cluster, "FOREIGN KEY (profile_id) REFERENCES public.profiles(profile_id)",
                    "same-name foreign-namespace FK drift check");
                RequireContains(persistence, "ALTER TABLE dvoroviki_receipt.receipts ",
                    "runtime constraint drift table");
                RequireContains(persistence, "DROP CONSTRAINT receipts_profile_id_event_id_key",
                    "runtime constraint drift mutation");
                RequireContains(persistence, "constraint drift readiness", "runtime drift readiness assertion");
                return Task.CompletedTask;
            });

            Add("source-contract", "Deployment payload consumes every member from a reviewed package lock", () =>
            {
                string lockText = ReadContractFile("server/test-scripts/deployment-package-lock.json");
                using JsonDocument document = JsonDocument.Parse(lockText);
                JsonElement root = document.RootElement;
                Equal(1, root.GetProperty("schema_version").GetInt32(), "deployment lock schema version");
                Equal("DV-DEPLOY001", root.GetProperty("package").GetString(), "deployment lock package");
                Equal("765d4af8572eaf4ef18b5d8871eba896a699939d",
                    root.GetProperty("reviewed_merge").GetString(), "deployment reviewed merge");
                Equal("15f04ea93839e586720c45aed77f7bba2895bbbe",
                    root.GetProperty("reviewed_tree").GetString(), "deployment reviewed tree");
                string[] expectedMembers =
                {
                    ".dockerignore", "Dockerfile", "README.md", "compose.yaml", "healthcheck.sh",
                    "image-lock.json", "manage.sh", "prepare-payload.ps1", "reserve-target.sh"
                };
                JsonElement[] members = root.GetProperty("members").EnumerateArray().ToArray();
                string[] actualMembers = members.Select(item => item.GetProperty("path").GetString() ?? string.Empty)
                    .OrderBy(item => item, StringComparer.Ordinal).ToArray();
                Equal(string.Join("\n", expectedMembers), string.Join("\n", actualMembers),
                    "deployment lock member set");
                foreach (JsonElement member in members)
                {
                    Check(Regex.IsMatch(member.GetProperty("sha256").GetString() ?? string.Empty,
                            "^[0-9a-f]{64}$", RegexOptions.CultureInvariant),
                        "Deployment lock member hash is invalid.");
                }
                foreach (KeyValuePair<string, string> expected in new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["README.md"] = "32a13faabd98f68b1694d88f7cc98c5c616c4b51495d8a45774c8fa169fa5ff2",
                    ["compose.yaml"] = "0152605999eb3048bc58101d233637a643e1a2f4a8e6579d216c06495affd8f8",
                    ["manage.sh"] = "ed28411a69c630dbd725aedc1b2789265efd969d58f16546a2238c452b97752a"
                })
                {
                    JsonElement member = members.Single(item => item.GetProperty("path").GetString() == expected.Key);
                    Equal(expected.Value, member.GetProperty("sha256").GetString(),
                        "reviewed deployment member " + expected.Key);
                }

                string script = ReadContractFile("server/test-scripts/run-dv-q011.ps1");
                foreach (string token in new[]
                {
                    "deployment-package-lock.json",
                    "Verify-DeploymentPackage",
                    "deployment_package_lock_sha256",
                    "deployment_package_provenance",
                    "deployment_package_files",
                    "prepared_package_files"
                })
                {
                    RequireContains(script, token, "deployment package lock token " + token);
                }
                RequireContains(script, "765d4af8572eaf4ef18b5d8871eba896a699939d",
                    "orchestrator reviewed merge");
                RequireContains(script, "15f04ea93839e586720c45aed77f7bba2895bbbe",
                    "orchestrator reviewed tree");
                return Task.CompletedTask;
            });

            Add("source-contract", "Durable retry changes occurred_at and restart ticket ids cannot collide", () =>
            {
                string client = ReadContractFile("server/ReceiptPrototype.PostgresChecks/HttpFixtureClient.cs");
                string persistence = ReadContractFile("server/ReceiptPrototype.PostgresChecks/PersistenceChecks.cs");
                RequireContains(client, "DateTimeOffset? occurredAt = null", "optional completion occurred_at");
                RequireContains(client, "occurred_at = occurredAt ??", "completion occurred_at fallback");
                foreach (string token in new[]
                {
                    "retryOccurredAt",
                    "processB.TicketAsync(",
                    "SyntheticProfiles.ProfileB, \"PUZ-002\"",
                    "ticket id collision",
                    "SELECT count(DISTINCT ticket_id)",
                    "retry profile revision"
                })
                {
                    RequireContains(persistence, token, "persistence retry/collision token " + token);
                }
                return Task.CompletedTask;
            });

            Add("source-contract", "Full orchestration freezes a clean source and checks both diff indexes", () =>
            {
                string script = ReadContractFile("server/test-scripts/run-dv-q011.ps1");
                foreach (string token in new[]
                {
                    "function Invoke-GitDiffChecks",
                    "git-diff-cached-check",
                    "'diff', '--cached', '--check'",
                    "$endSourceState = Get-GitSourceState 'end'",
                    "Full final candidate requires a clean source tree at start.",
                    "Source revision changed during DV-Q011 orchestration.",
                    "Full final candidate source tree changed during orchestration.",
                    "source_revision_at_end",
                    "source_dirty_at_end"
                })
                {
                    RequireContains(script, token, "source freeze token " + token);
                }
                return Task.CompletedTask;
            });

            Add("source-contract", "Portable smoke rejects stderr and preserves operation plus cleanup failures", () =>
            {
                string script = ReadContractFile("server/test-scripts/run-dv-q011.ps1");
                RequireContains(script, "Portable process wrote unexpected stderr.",
                    "portable stderr hard gate");
                RequireContains(script, "Portable process operation and cleanup both failed.",
                    "portable operation-cleanup aggregate");
                RequireContains(script, "ExceptionDispatchInfo", "portable original error preservation");
                return Task.CompletedTask;
            });

            Add("source-contract", "README records all three modes, current counts and external deployment boundary", () =>
            {
                string readme = ReadContractFile("server/ReceiptPrototype/README.md");
                foreach (string token in new[]
                {
                    "10.0.401", "Npgsql 10.0.3", "passed=26 failed=0",
                    "toolchain 12", "cluster-schema 14", "persistence 7", "crash 7",
                    "concurrency 6", "container-contract 9", "source-contract",
                    "`source-contract` (\u0441\u0435\u0439\u0447\u0430\u0441 14)", "30/29/1",
                    "--storage postgres-fixture", "--container", "0.0.0.0:8080",
                    "127.0.0.1:18080:8080", "/app/content", "DV_PG_PASSWORD_FILE",
                    "ReceiptPrototype.dll", "ReceiptPrototype.deps.json",
                    "ReceiptPrototype.runtimeconfig.json", "Progression.dll", "Npgsql.dll",
                    "balance.json", "puzzle_fixtures.json", "UseAppHost=false",
                    "StaticWebAssetsEnabled=false", "prepare-payload.ps1"
                })
                {
                    RequireContains(readme, token, "README token " + token);
                }
                return Task.CompletedTask;
            });

            Add("source-contract", "Production source contains no destructive SQL or ambient secret fallback", () =>
            {
                string projectRoot = Path.Combine(RepositoryRootForContract(), "server", "ReceiptPrototype");
                string[] files = Directory.GetFiles(projectRoot, "*", SearchOption.AllDirectories)
                    .Where(path => path.EndsWith(".cs", StringComparison.Ordinal) ||
                                   path.EndsWith(".sql", StringComparison.Ordinal) ||
                                   path.EndsWith(".csproj", StringComparison.Ordinal))
                    .OrderBy(path => path, StringComparer.Ordinal)
                    .ToArray();
                Check(files.Length > 0, "No production source files were selected for the safety scan.");
                string source = string.Join("\n", files.Select(File.ReadAllText));
                AssertNoDestructiveSql(source);
                foreach (string forbidden in new[]
                {
                    "\".env\"", "'.env'", "DOTENV_", "PGHOST", "PGPORT", "PGPASSWORD", "PGPASSFILE", "PGSERVICE",
                    "ASPNETCORE_URLS", "--connection-string", "GetConnectionString("
                })
                {
                    Check(!source.Contains(forbidden, StringComparison.OrdinalIgnoreCase),
                        "Production source contains forbidden ambient configuration token: " + forbidden);
                }
                return Task.CompletedTask;
            });
        }

        private static string RepositoryRootForContract() =>
            Directory.GetParent(ServerRoot())?.FullName
            ?? throw new InvalidOperationException("Repository root is unavailable.");

        private static string ReadContractFile(string repositoryRelativePath)
        {
            string repository = RepositoryRootForContract();
            string path = Path.GetFullPath(Path.Combine(
                repository, repositoryRelativePath.Replace('/', Path.DirectorySeparatorChar)));
            string prefix = Path.TrimEndingDirectorySeparator(repository) + Path.DirectorySeparatorChar;
            StringComparison comparison = OperatingSystem.IsWindows()
                ? StringComparison.OrdinalIgnoreCase
                : StringComparison.Ordinal;
            if (!path.StartsWith(prefix, comparison) || !File.Exists(path))
                throw new InvalidOperationException("Contract source file is unavailable: " + repositoryRelativePath);
            return File.ReadAllText(path);
        }

        private static void RequireContains(string text, string expected, string context)
        {
            if (!text.Contains(expected, StringComparison.Ordinal))
                throw new InvalidOperationException(context + " is missing: " + expected);
        }

        private static int CountOrdinal(string text, string value)
        {
            int count = 0;
            int index = 0;
            while ((index = text.IndexOf(value, index, StringComparison.Ordinal)) >= 0)
            {
                count++;
                index += value.Length;
            }
            return count;
        }

        private static void RequireOrdered(string text, IReadOnlyList<string> values, string context)
        {
            int index = -1;
            foreach (string value in values)
            {
                int next = text.IndexOf(value, index + 1, StringComparison.Ordinal);
                if (next < 0 || next <= index)
                    throw new InvalidOperationException(context + " is missing or out of order at " + value);
                index = next;
            }
        }

        private static void AssertNoDestructiveSql(string text)
        {
            string normalized = text.Replace("\r\n", "\n", StringComparison.Ordinal);
            const string additiveActivityColumn =
                "ALTER TABLE dvoroviki_receipt.profiles\n" +
                "    ADD COLUMN activity_json jsonb NOT NULL DEFAULT '{}'::jsonb;";
            normalized = normalized.Replace(additiveActivityColumn, string.Empty, StringComparison.Ordinal);
            Match match = Regex.Match(normalized,
                @"(?i)\bDROP\b|\bTRUNCATE\b|\bDELETE\s+FROM\b|\bALTER\s+TABLE\b");
            if (match.Success)
                throw new InvalidOperationException("Destructive SQL token is forbidden: " + match.Value);
        }
    }
}
