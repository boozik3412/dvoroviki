using System;
using System.Collections.Generic;
using System.Net;
using System.Text.Json.Nodes;
using System.Threading.Tasks;

namespace Dvoroviki.ReceiptPrototype.Checks
{
    internal static partial class Program
    {
        private static int passed;
        private static int failed;

        private static async Task<int> Main()
        {
            await RunHappyPathChecks();
            await RunIdempotencyAndRaceChecks();
            await RunValidationAndTimeChecks();
            await RunPuzzleFixtureChecks();
            await RunStandaloneProcessChecks();
            Console.WriteLine($"passed={passed} failed={failed}");
            return failed == 0 ? 0 : 1;
        }

        private static async Task Run(string name, Func<Task> check)
        {
            try
            {
                await check();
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

        private static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        private static JsonObject Object(HttpResult result)
        {
            return result.Json as JsonObject ?? throw new InvalidOperationException("response is not an object: " + result.Body);
        }

        private static JsonArray Array(JsonNode? node, string context)
        {
            return node as JsonArray ?? throw new InvalidOperationException(context + " is not an array");
        }

        private static T Value<T>(JsonNode? node, string context)
        {
            if (node == null) throw new InvalidOperationException(context + " is missing");
            return node.GetValue<T>();
        }

        private static void Status(HttpStatusCode expected, HttpResult actual, string context)
        {
            Equal(expected, actual.StatusCode, context + " status; body=" + actual.Body);
        }

        private static void Error(HttpStatusCode status, string code, HttpResult actual, string context)
        {
            Status(status, actual, context);
            JsonObject body = Object(actual);
            Equal(4, body.Count, context + " error property count");
            Equal(code, Value<string>(body["code"], context + " code"), context + " code");
            Check(!string.IsNullOrWhiteSpace(Value<string>(body["message_key"], context + " message_key")), context + " message key");
            Equal(status == HttpStatusCode.ServiceUnavailable,
                Value<bool>(body["retryable"], context + " retryable"), context + " retryable");
            Check(!string.IsNullOrWhiteSpace(Value<string>(body["request_id"], context + " request_id")), context + " request id");
        }
    }
}
