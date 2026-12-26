using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;

namespace Dvoroviki.ReceiptPrototype.PostgresChecks
{
    internal sealed class PostgresExecutablePin
    {
        internal PostgresExecutablePin(string name, string path, string versionOutput, string sha256)
        {
            Name = name;
            Path = path;
            VersionOutput = versionOutput;
            Sha256 = sha256;
        }

        internal string Name { get; }
        internal string Path { get; }
        internal string VersionOutput { get; }
        internal string Sha256 { get; }
    }

    internal sealed class PostgresToolchainLock
    {
        private const string OfficialNuGetSource = "https://api.nuget.org/v3/index.json";
        private const string ExactNpgsqlVersion = "10.0.3";
        private static readonly string[] ExpectedExecutables =
        {
            "postgres.exe",
            "initdb.exe",
            "pg_ctl.exe",
            "pg_isready.exe",
            "psql.exe"
        };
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

        private readonly Dictionary<string, PostgresExecutablePin> executables;
        private readonly string[] projectFiles;
        private readonly string[] lockFiles;

        private PostgresToolchainLock(
            int schemaVersion,
            string dotnetSdk,
            string nuGetSource,
            string npgsqlVersion,
            string npgsqlPackageContentHash,
            string packageCacheRelativeToServer,
            string npgsqlAssemblyRelativeToPackageCache,
            string npgsqlAssemblySha256,
            string postgresVersion,
            string postgresBin,
            IEnumerable<PostgresExecutablePin> executablePins,
            string[] projectFiles,
            string[] lockFiles)
        {
            SchemaVersion = schemaVersion;
            DotnetSdk = dotnetSdk;
            NuGetSource = nuGetSource;
            NpgsqlVersion = npgsqlVersion;
            NpgsqlPackageContentHash = npgsqlPackageContentHash;
            PackageCacheRelativeToServer = packageCacheRelativeToServer;
            NpgsqlAssemblyRelativeToPackageCache = npgsqlAssemblyRelativeToPackageCache;
            NpgsqlAssemblySha256 = npgsqlAssemblySha256;
            PostgresVersion = postgresVersion;
            PostgresBin = postgresBin;
            executables = executablePins.ToDictionary(item => item.Name, StringComparer.OrdinalIgnoreCase);
            this.projectFiles = projectFiles;
            this.lockFiles = lockFiles;
        }

        internal int SchemaVersion { get; }
        internal string DotnetSdk { get; }
        internal string NuGetSource { get; }
        internal string NpgsqlVersion { get; }
        internal string NpgsqlPackageContentHash { get; }
        internal string PackageCacheRelativeToServer { get; }
        internal string NpgsqlAssemblyRelativeToPackageCache { get; }
        internal string NpgsqlAssemblySha256 { get; }
        internal string PostgresVersion { get; }
        internal string PostgresBin { get; }

        internal static PostgresToolchainLock Load(string path)
        {
            if (!File.Exists(path))
                throw new InvalidOperationException("PostgreSQL toolchain lock is missing: " + path);

            using FileStream stream = File.OpenRead(path);
            using JsonDocument document = JsonDocument.Parse(stream, new JsonDocumentOptions
            {
                AllowTrailingCommas = false,
                CommentHandling = JsonCommentHandling.Disallow
            });

            JsonElement root = document.RootElement;
            JsonElement nuget = RequiredObject(root, "nuget");
            JsonElement postgres = RequiredObject(root, "postgres");
            JsonElement executableArray = RequiredArray(postgres, "executables");
            List<PostgresExecutablePin> pins = new List<PostgresExecutablePin>();
            foreach (JsonElement item in executableArray.EnumerateArray())
            {
                pins.Add(new PostgresExecutablePin(
                    RequiredString(item, "name"),
                    RequiredString(item, "path"),
                    RequiredString(item, "version_output"),
                    RequiredString(item, "sha256")));
            }

            return new PostgresToolchainLock(
                RequiredInt32(root, "schema_version"),
                RequiredString(root, "dotnet_sdk"),
                RequiredString(nuget, "source"),
                RequiredString(nuget, "npgsql_version"),
                RequiredString(nuget, "npgsql_package_content_hash"),
                RequiredString(nuget, "package_cache_relative_to_server"),
                RequiredString(nuget, "npgsql_assembly_relative_to_package_cache"),
                RequiredString(nuget, "npgsql_assembly_sha256"),
                RequiredString(postgres, "version"),
                RequiredString(postgres, "bin"),
                pins,
                RequiredStrings(nuget, "project_files"),
                RequiredStrings(nuget, "lock_files"));
        }

        internal PostgresExecutablePin GetExecutable(string name)
        {
            if (!executables.TryGetValue(name, out PostgresExecutablePin? pin))
                throw new InvalidOperationException("PostgreSQL executable is not pinned: " + name);
            return pin;
        }

        internal void VerifyStaticContract(string serverRoot)
        {
            string exactServerRoot = Path.GetFullPath(serverRoot);
            if (SchemaVersion != 1)
                throw new InvalidOperationException("PostgreSQL toolchain lock schema mismatch.");
            if (!string.Equals(DotnetSdk, "10.0.401", StringComparison.Ordinal))
                throw new InvalidOperationException(".NET SDK lock mismatch.");
            if (!string.Equals(PostgresVersion, "17.2", StringComparison.Ordinal))
                throw new InvalidOperationException("PostgreSQL version lock mismatch.");

            ValidateNuGetSource(NuGetSource);
            ValidateNpgsqlVersion(NpgsqlVersion);
            ValidateSha256(NpgsqlAssemblySha256, "Npgsql assembly SHA-256");

            if (projectFiles.Length != 3 || projectFiles.Distinct(StringComparer.Ordinal).Count() != 3)
                throw new InvalidOperationException("Expected exactly three unique project files in the toolchain lock.");
            if (lockFiles.Length != 3 || lockFiles.Distinct(StringComparer.Ordinal).Count() != 3)
                throw new InvalidOperationException("Expected exactly three unique package lock files in the toolchain lock.");
            if (executables.Count != ExpectedExecutables.Length ||
                ExpectedExecutables.Any(name => !executables.ContainsKey(name)))
            {
                throw new InvalidOperationException("PostgreSQL executable pin set mismatch.");
            }

            string exactBin = Path.GetFullPath(PostgresBin);
            foreach (PostgresExecutablePin executable in executables.Values)
            {
                ValidateSha256(executable.Sha256, executable.Name + " SHA-256");
                string exactPath = Path.GetFullPath(executable.Path);
                if (!string.Equals(Path.GetDirectoryName(exactPath), exactBin, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("PostgreSQL executable is outside the pinned bin directory: " + executable.Name);
                if (!string.Equals(Path.GetFileName(exactPath), executable.Name, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("PostgreSQL executable path/name mismatch: " + executable.Name);
            }

            VerifyNuGetConfig(exactServerRoot);
            VerifyProjectFiles(exactServerRoot);
            ResolveWithinServerOrRepository(exactServerRoot, PackageCacheRelativeToServer);
        }

        internal async Task VerifyDotnetSdkAsync(string serverRoot)
        {
            string actual = await RunVersionCommandAsync(
                "dotnet",
                serverRoot,
                false).ConfigureAwait(false);
            if (!string.Equals(DotnetSdk, actual, StringComparison.Ordinal))
                throw new InvalidOperationException($".NET SDK version mismatch: expected {DotnetSdk}, got {actual}");
        }

        internal Task VerifyExecutableAsync(string name)
        {
            return VerifyExecutableAsync(name, GetExecutable(name).Sha256);
        }

        internal async Task VerifyExecutableAsync(string name, string expectedSha256)
        {
            PostgresExecutablePin executable = GetExecutable(name);
            string actualSha256 = ComputeSha256(executable.Path);
            if (!string.Equals(expectedSha256, actualSha256, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    $"PostgreSQL executable hash mismatch for {name}: expected {expectedSha256}, got {actualSha256}");
            }

            string actualVersion = await RunVersionCommandAsync(
                executable.Path,
                PostgresBin,
                true).ConfigureAwait(false);
            if (!string.Equals(executable.VersionOutput, actualVersion, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    $"PostgreSQL executable version mismatch for {name}: expected {executable.VersionOutput}, got {actualVersion}");
            }
        }

        internal void VerifyPackageLocks(string serverRoot)
        {
            foreach (string relativePath in lockFiles)
            {
                string path = ResolveWithinServer(serverRoot, relativePath);
                if (!File.Exists(path))
                    throw new InvalidOperationException("Required package lock file is missing: " + relativePath);

                using FileStream stream = File.OpenRead(path);
                using JsonDocument document = JsonDocument.Parse(stream);
                JsonElement root = document.RootElement;
                if (RequiredInt32(root, "version") != 1)
                    throw new InvalidOperationException("Unsupported package lock version: " + relativePath);
                JsonElement dependencies = RequiredObject(root, "dependencies");
                JsonElement framework = RequiredObject(dependencies, "net10.0");
                JsonElement npgsql = RequiredObject(framework, "Npgsql");
                string resolved = RequiredString(npgsql, "resolved");
                string contentHash = RequiredString(npgsql, "contentHash");
                if (!string.Equals(NpgsqlVersion, resolved, StringComparison.Ordinal))
                    throw new InvalidOperationException("Npgsql resolved version mismatch in " + relativePath);
                if (!string.Equals(NpgsqlPackageContentHash, contentHash, StringComparison.Ordinal))
                    throw new InvalidOperationException("Npgsql package content hash mismatch in " + relativePath);
            }
        }

        internal Task VerifyPackageLocksAsync(string serverRoot)
        {
            VerifyPackageLocks(serverRoot);
            return Task.CompletedTask;
        }

        internal void VerifyNpgsqlAssembly(string serverRoot)
        {
            string packageCache = ResolveWithinServerOrRepository(serverRoot, PackageCacheRelativeToServer);
            string assemblyPath = ResolveWithinRoot(packageCache, NpgsqlAssemblyRelativeToPackageCache);
            string actual = ComputeSha256(assemblyPath);
            if (!string.Equals(NpgsqlAssemblySha256, actual, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    $"Npgsql assembly hash mismatch: expected {NpgsqlAssemblySha256}, got {actual}");
            }
        }

        internal static Task ValidateNuGetSourceAsync(string source)
        {
            ValidateNuGetSource(source);
            return Task.CompletedTask;
        }

        internal static Task ValidateNpgsqlVersionAsync(string version)
        {
            ValidateNpgsqlVersion(version);
            return Task.CompletedTask;
        }

        private static void ValidateNuGetSource(string source)
        {
            if (!string.Equals(source, OfficialNuGetSource, StringComparison.Ordinal))
                throw new InvalidOperationException("NuGet source mismatch: expected the sole official v3 endpoint.");
        }

        private static void ValidateNpgsqlVersion(string version)
        {
            bool exactShape = version.Length > 0 && version.All(character =>
                char.IsDigit(character) || character == '.') && version.Count(character => character == '.') == 2;
            if (!exactShape)
                throw new InvalidOperationException("Npgsql version must be an exact version, not a range or wildcard.");
            if (!string.Equals(version, ExactNpgsqlVersion, StringComparison.Ordinal))
                throw new InvalidOperationException("Npgsql version mismatch: expected " + ExactNpgsqlVersion + ".");
        }

        private void VerifyProjectFiles(string serverRoot)
        {
            foreach (string relativePath in projectFiles)
            {
                string path = ResolveWithinServer(serverRoot, relativePath);
                if (!File.Exists(path))
                    throw new InvalidOperationException("Required project file is missing: " + relativePath);

                XDocument project = XDocument.Load(path, LoadOptions.None);
                XElement root = project.Root ?? throw new InvalidOperationException("Project XML has no root: " + relativePath);
                XElement? lockSetting = root.Descendants("RestorePackagesWithLockFile").SingleOrDefault();
                if (lockSetting == null || !string.Equals(lockSetting.Value.Trim(), "true", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Project does not require a package lock: " + relativePath);

                XElement[] npgsqlReferences = root.Descendants("PackageReference")
                    .Where(item => string.Equals((string?)item.Attribute("Include"), "Npgsql", StringComparison.Ordinal))
                    .ToArray();
                bool requiresDirectReference =
                    string.Equals(relativePath, "ReceiptPrototype/ReceiptPrototype.csproj", StringComparison.Ordinal) ||
                    string.Equals(relativePath, "ReceiptPrototype.PostgresChecks/ReceiptPrototype.PostgresChecks.csproj", StringComparison.Ordinal);
                if (requiresDirectReference && npgsqlReferences.Length != 1)
                    throw new InvalidOperationException("Expected one direct Npgsql reference in " + relativePath);
                if (!requiresDirectReference && npgsqlReferences.Length != 0)
                    throw new InvalidOperationException("Unexpected direct Npgsql reference in " + relativePath);
                foreach (XElement reference in npgsqlReferences)
                {
                    string version = (string?)reference.Attribute("Version") ?? string.Empty;
                    ValidateNpgsqlVersion(version);
                }
            }
        }

        private static void VerifyNuGetConfig(string serverRoot)
        {
            string path = ResolveWithinServer(serverRoot, "NuGet.Config");
            XDocument config = XDocument.Load(path, LoadOptions.None);
            XElement root = config.Root ?? throw new InvalidOperationException("NuGet.Config has no root element.");
            XElement? packageSources = root.Element("packageSources");
            if (packageSources == null)
                throw new InvalidOperationException("NuGet.Config has no packageSources element.");
            XElement[] children = packageSources.Elements().ToArray();
            if (children.Length != 1 || !string.Equals(children[0].Name.LocalName, "clear", StringComparison.Ordinal))
                throw new InvalidOperationException("NuGet.Config must contain only <clear /> and no package source.");
        }

        private static async Task<string> RunVersionCommandAsync(
            string fileName,
            string workingDirectory,
            bool clearPostgreSqlEnvironment)
        {
            ProcessStartInfo startInfo = new ProcessStartInfo
            {
                FileName = fileName,
                WorkingDirectory = workingDirectory,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            startInfo.ArgumentList.Add("--version");
            if (clearPostgreSqlEnvironment)
            {
                foreach (string key in PostgreSqlEnvironmentKeys)
                    startInfo.Environment.Remove(key);
            }

            using Process process = new Process { StartInfo = startInfo };
            if (!process.Start())
                throw new InvalidOperationException("Failed to start version command: " + fileName);
            Task<string> outputTask = process.StandardOutput.ReadToEndAsync();
            Task<string> errorTask = process.StandardError.ReadToEndAsync();
            using CancellationTokenSource timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            try
            {
                await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                try
                {
                    process.Kill(true);
                }
                catch (InvalidOperationException)
                {
                }
                throw new InvalidOperationException("Version command timed out: " + fileName);
            }

            string output = (await outputTask.ConfigureAwait(false)).Trim();
            string error = (await errorTask.ConfigureAwait(false)).Trim();
            if (process.ExitCode != 0)
            {
                throw new InvalidOperationException(
                    $"Version command failed for {fileName}: exit {process.ExitCode}; output={output}; error={error}");
            }
            string value = output.Length > 0 ? output : error;
            if (value.Length == 0 || value.Contains('\r') || value.Contains('\n'))
                throw new InvalidOperationException("Version command returned an invalid response: " + fileName);
            return value;
        }

        private static string ComputeSha256(string path)
        {
            if (!File.Exists(path))
                throw new InvalidOperationException("Pinned file is missing: " + path);
            using FileStream stream = File.OpenRead(path);
            return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
        }

        private static void ValidateSha256(string value, string context)
        {
            if (value.Length != 64 || value.Any(character =>
                !(character >= '0' && character <= '9') && !(character >= 'a' && character <= 'f')))
            {
                throw new InvalidOperationException(context + " is not a lowercase SHA-256 value.");
            }
        }

        private static string ResolveWithinServer(string serverRoot, string relativePath)
        {
            string exactRoot = Path.GetFullPath(serverRoot);
            string exactPath = ResolveWithinRoot(exactRoot, relativePath);
            if (!IsWithin(exactRoot, exactPath))
                throw new InvalidOperationException("Path escapes the server directory: " + relativePath);
            return exactPath;
        }

        private static string ResolveWithinServerOrRepository(string serverRoot, string relativePath)
        {
            string exactServerRoot = Path.GetFullPath(serverRoot);
            string repositoryRoot = Directory.GetParent(exactServerRoot)?.FullName ??
                throw new InvalidOperationException("Server directory has no repository parent.");
            string exactPath = ResolveWithinRoot(exactServerRoot, relativePath);
            if (!IsWithin(repositoryRoot, exactPath))
                throw new InvalidOperationException("Path escapes the repository: " + relativePath);
            return exactPath;
        }

        private static string ResolveWithinRoot(string root, string relativePath)
        {
            if (Path.IsPathRooted(relativePath))
                throw new InvalidOperationException("Expected a relative path: " + relativePath);
            return Path.GetFullPath(Path.Combine(root, relativePath.Replace('/', Path.DirectorySeparatorChar)));
        }

        private static bool IsWithin(string root, string candidate)
        {
            string prefix = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)) + Path.DirectorySeparatorChar;
            return candidate.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
        }

        private static JsonElement RequiredObject(JsonElement parent, string name)
        {
            if (!parent.TryGetProperty(name, out JsonElement value) || value.ValueKind != JsonValueKind.Object)
                throw new InvalidOperationException("Toolchain lock property must be an object: " + name);
            return value;
        }

        private static JsonElement RequiredArray(JsonElement parent, string name)
        {
            if (!parent.TryGetProperty(name, out JsonElement value) || value.ValueKind != JsonValueKind.Array)
                throw new InvalidOperationException("Toolchain lock property must be an array: " + name);
            return value;
        }

        private static string RequiredString(JsonElement parent, string name)
        {
            if (!parent.TryGetProperty(name, out JsonElement value) || value.ValueKind != JsonValueKind.String)
                throw new InvalidOperationException("Toolchain lock property must be a string: " + name);
            string? result = value.GetString();
            if (string.IsNullOrWhiteSpace(result))
                throw new InvalidOperationException("Toolchain lock property cannot be empty: " + name);
            return result;
        }

        private static int RequiredInt32(JsonElement parent, string name)
        {
            if (!parent.TryGetProperty(name, out JsonElement value) ||
                value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out int result))
            {
                throw new InvalidOperationException("Toolchain lock property must be an integer: " + name);
            }
            return result;
        }

        private static string[] RequiredStrings(JsonElement parent, string name)
        {
            JsonElement array = RequiredArray(parent, name);
            List<string> values = new List<string>();
            foreach (JsonElement item in array.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(item.GetString()))
                    throw new InvalidOperationException("Toolchain lock array contains a non-string value: " + name);
                values.Add(item.GetString()!);
            }
            return values.ToArray();
        }
    }
}
