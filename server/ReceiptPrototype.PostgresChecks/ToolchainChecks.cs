using System;
using System.IO;
using System.Threading.Tasks;

namespace Dvoroviki.ReceiptPrototype.PostgresChecks
{
    internal static partial class Program
    {
        private static void RegisterToolchainChecks()
        {
            string serverRoot = ServerRoot();
            string lockPath = Path.Combine(serverRoot, "test-scripts", "postgres-toolchain-lock.json");

            Add("toolchain", "PostgreSQL toolchain lock matches the static project contract", () =>
            {
                PostgresToolchainLock value = PostgresToolchainLock.Load(lockPath);
                value.VerifyStaticContract(serverRoot);
                return Task.CompletedTask;
            });
            Add("toolchain", "PostgreSQL toolchain lock selects .NET SDK 10.0.401", async () =>
            {
                PostgresToolchainLock value = PostgresToolchainLock.Load(lockPath);
                await value.VerifyDotnetSdkAsync(serverRoot).ConfigureAwait(false);
            });
            AddExecutableCheck(lockPath, "postgres.exe", "postgres (PostgreSQL) 17.2");
            AddExecutableCheck(lockPath, "initdb.exe", "initdb (PostgreSQL) 17.2");
            AddExecutableCheck(lockPath, "pg_ctl.exe", "pg_ctl (PostgreSQL) 17.2");
            AddExecutableCheck(lockPath, "pg_isready.exe", "pg_isready (PostgreSQL) 17.2");
            AddExecutableCheck(lockPath, "psql.exe", "psql (PostgreSQL) 17.2");
            Add("toolchain", "Locked Npgsql graph and assembly match the isolated cache", () =>
            {
                PostgresToolchainLock value = PostgresToolchainLock.Load(lockPath);
                value.VerifyPackageLocks(serverRoot);
                value.VerifyNpgsqlAssembly(serverRoot);
                return Task.CompletedTask;
            });
            Add("toolchain", "PostgreSQL toolchain lock rejects a changed executable", async () =>
            {
                PostgresToolchainLock value = PostgresToolchainLock.Load(lockPath);
                string pinned = value.GetExecutable("postgres.exe").Sha256;
                string wrong = "00" + pinned.Substring(2);
                await RejectAsync(
                    () => value.VerifyExecutableAsync("postgres.exe", wrong),
                    "PostgreSQL executable hash mismatch").ConfigureAwait(false);
            });
            Add("toolchain", "PostgreSQL toolchain lock rejects a non-official NuGet source", () =>
                RejectAsync(
                    () => PostgresToolchainLock.ValidateNuGetSourceAsync("https://example.invalid/v3/index.json"),
                    "NuGet source mismatch"));
            Add("toolchain", "PostgreSQL toolchain lock rejects an Npgsql version range", () =>
                RejectAsync(
                    () => PostgresToolchainLock.ValidateNpgsqlVersionAsync("[10.0.3,11.0.0)"),
                    "Npgsql version must be an exact version"));
            Add("toolchain", "PostgreSQL toolchain lock rejects a missing package lock", () =>
            {
                PostgresToolchainLock value = PostgresToolchainLock.Load(lockPath);
                string missingRoot = Path.Combine(Path.GetTempPath(), "dvoroviki-missing-lock-" + Guid.NewGuid().ToString("N"));
                return RejectAsync(
                    () => value.VerifyPackageLocksAsync(missingRoot),
                    "Required package lock file is missing");
            });
        }

        private static void AddExecutableCheck(string lockPath, string executableName, string expectedVersion)
        {
            Add("toolchain", executableName + " matches pinned version and SHA-256", async () =>
            {
                PostgresToolchainLock value = PostgresToolchainLock.Load(lockPath);
                Equal(expectedVersion, value.GetExecutable(executableName).VersionOutput, executableName + " pinned version");
                await value.VerifyExecutableAsync(executableName).ConfigureAwait(false);
            });
        }
    }
}
