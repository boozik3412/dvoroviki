using System;
using System.Collections.Generic;
using Dvoroviki.Progression;

namespace Dvoroviki.Progression.Checks
{
    internal static partial class Program
    {
        private static int passed;
        private static int failed;

        private static int Main()
        {
            BalanceRules rules;
            try
            {
                rules = BalanceLoader.Load();
            }
            catch (Exception error)
            {
                Console.WriteLine("FAIL load balance: " + error.Message);
                return 1;
            }

            Run("Balance version is explicit", () => Equal("balance-0.1.0", rules.Version, "version"));
            RunStepChecks(rules);
            RunHeroChecks(rules);
            RunContentChecks(rules);
            RunLegacyModelChecks(rules);
            RunSafetyChecks(rules);
            Console.WriteLine($"balance_version={rules.Version} passed={passed} failed={failed}");
            return failed == 0 ? 0 : 1;
        }

        private static void Run(string name, Action check)
        {
            try
            {
                check();
                passed++;
                Console.WriteLine("PASS " + name);
            }
            catch (Exception error)
            {
                failed++;
                Console.WriteLine("FAIL " + name + ": " + error.Message);
            }
        }

        private static void Equal<T>(T expected, T actual, string context)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
                throw new InvalidOperationException($"{context}: expected {expected}, got {actual}");
        }

        private static void EqualShares(long[] expected, SquadDistribution actual, string context)
        {
            Equal(expected.Length, actual.Shares.Count, context + " count");
            for (int index = 0; index < expected.Length; index++)
                Equal(expected[index], actual.Shares[index], context + " index " + index);
        }

        private static void Reward(long xp, long sparks, long progress, RewardDelta actual, string context)
        {
            Equal(xp, actual.Xp, context + " XP");
            Equal(sparks, actual.Sparks, context + " sparks");
            Equal(progress, actual.ExpeditionProgress, context + " progress");
        }

        private static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        private static void Throws<T>(Action action) where T : Exception
        {
            try
            {
                action();
            }
            catch (T)
            {
                return;
            }

            throw new InvalidOperationException("Expected " + typeof(T).Name);
        }
    }
}
