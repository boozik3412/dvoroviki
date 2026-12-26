using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace Dvoroviki.ReceiptPrototype.PostgresChecks
{
    internal static partial class Program
    {
        private sealed class CheckCase
        {
            internal CheckCase(string group, string name, Func<Task> body)
            {
                Group = group;
                Name = name;
                Body = body;
            }

            internal string Group { get; }
            internal string Name { get; }
            internal Func<Task> Body { get; }
        }

        private sealed class RunnerOptions
        {
            internal RunnerOptions(string group, string? postgresBin, string? runRoot)
            {
                Group = group;
                PostgresBin = postgresBin;
                RunRoot = runRoot;
            }

            internal string Group { get; }
            internal string? PostgresBin { get; }
            internal string? RunRoot { get; }
        }

        private static readonly List<CheckCase> Checks = new List<CheckCase>();

        private static async Task<int> Main(string[] args)
        {
            RunnerOptions options;
            try
            {
                options = ParseArguments(args);
            }
            catch (Exception error)
            {
                Console.Error.WriteLine("argument_error=" + error.Message);
                return 2;
            }

            RegisterToolchainChecks();
            RegisterClusterSchemaChecks(options);
            RegisterPersistenceChecks(options);
            RegisterConcurrencyChecks(options);
            RegisterContainerContractChecks();
            RegisterSourceContractChecks();
            CheckCase[] selected = Checks.Where(item =>
                string.Equals(item.Group, options.Group, StringComparison.Ordinal)).ToArray();
            if (selected.Length == 0)
            {
                Console.Error.WriteLine($"group={options.Group} selected=0 executed=0 passed=0 failed=1 skipped=0");
                return 2;
            }

            int passed = 0;
            int failed = 0;
            foreach (CheckCase check in selected)
            {
                try
                {
                    await check.Body().ConfigureAwait(false);
                    passed++;
                    Console.WriteLine("PASS " + check.Name);
                }
                catch (Exception error)
                {
                    failed++;
                    Console.WriteLine("FAIL " + check.Name + ": " + error.Message);
                }
            }

            Console.WriteLine($"group={options.Group} selected={selected.Length} executed={selected.Length} passed={passed} failed={failed} skipped=0");
            return failed == 0 ? 0 : 1;
        }

        private static RunnerOptions ParseArguments(string[] args)
        {
            if (args.Length < 2 || args.Length % 2 != 0)
                throw new ArgumentException("Expected --group <name> with optional --postgres-bin <path> and --run-root <path>.");

            string? group = null;
            string? postgresBin = null;
            string? runRoot = null;
            for (int index = 0; index < args.Length; index += 2)
            {
                string name = args[index];
                string value = args[index + 1];
                if (string.IsNullOrWhiteSpace(value))
                    throw new ArgumentException(name + " requires a non-empty value.");
                switch (name)
                {
                    case "--group":
                        if (group != null) throw new ArgumentException("--group may be supplied only once.");
                        group = value;
                        break;
                    case "--postgres-bin":
                        if (postgresBin != null) throw new ArgumentException("--postgres-bin may be supplied only once.");
                        postgresBin = value;
                        break;
                    case "--run-root":
                        if (runRoot != null) throw new ArgumentException("--run-root may be supplied only once.");
                        runRoot = value;
                        break;
                    default:
                        throw new ArgumentException("Unknown argument: " + name);
                }
            }

            if (group == null) throw new ArgumentException("--group is required.");
            return new RunnerOptions(group, postgresBin, runRoot);
        }

        private static void Add(string group, string name, Func<Task> body)
        {
            Checks.Add(new CheckCase(group, name, body));
        }

        private static void Equal<T>(T expected, T actual, string context)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
                throw new InvalidOperationException($"{context}: expected {expected}, got {actual}");
        }

        private static void Check(bool condition, string message)
        {
            if (!condition)
                throw new InvalidOperationException(message);
        }

        private static async Task RejectAsync(Func<Task> action, string expectedMessage)
        {
            try
            {
                await action().ConfigureAwait(false);
            }
            catch (InvalidOperationException error)
            {
                if (!error.Message.Contains(expectedMessage, StringComparison.Ordinal))
                {
                    throw new InvalidOperationException(
                        $"rejection message: expected fragment '{expectedMessage}', got '{error.Message}'");
                }
                return;
            }

            throw new InvalidOperationException("Expected rejection containing: " + expectedMessage);
        }

        private static string ServerRoot()
        {
            string current = Path.GetFullPath(Directory.GetCurrentDirectory());
            if (!File.Exists(Path.Combine(current, "global.json")))
                throw new InvalidOperationException("Runner working directory must be the server directory.");
            return current;
        }
    }
}
