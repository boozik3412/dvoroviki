using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Dvoroviki.ReceiptPrototype;

namespace Dvoroviki.ReceiptPrototype.Checks
{
    internal sealed class HttpResult
    {
        internal HttpResult(HttpStatusCode statusCode, string body)
        {
            StatusCode = statusCode;
            Body = body;
            Json = string.IsNullOrWhiteSpace(body) ? null : JsonNode.Parse(body);
        }

        internal HttpStatusCode StatusCode { get; }
        internal string Body { get; }
        internal JsonNode? Json { get; }
    }

    internal sealed class HttpTestHost : IAsyncDisposable
    {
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

        private HttpTestHost(RunningPrototypeServer server)
        {
            Server = server;
            Client = new HttpClient { BaseAddress = server.BaseAddress };
        }

        internal RunningPrototypeServer Server { get; }
        internal HttpClient Client { get; }
        internal Guid ProfileA => SyntheticProfiles.ProfileA;
        internal Guid ProfileB => SyntheticProfiles.ProfileB;

        internal static async Task<HttpTestHost> Start(DateTimeOffset? now = null)
        {
            PrototypeServerOptions options = PrototypeServerOptions.CreateForFixture(
                AppContext.BaseDirectory,
                now ?? new DateTimeOffset(2026, 9, 12, 8, 0, 0, TimeSpan.Zero));
            return new HttpTestHost(await PrototypeServer.StartAsync(options));
        }

        internal static Guid Id(int value)
        {
            return Guid.Parse($"00000000-0000-4000-8000-{value:000000000000}");
        }

        internal static string[] Solution(string puzzleId)
        {
            return (string[])Solutions[puzzleId].Clone();
        }

        internal static string[] AlternativePuzzleOneSolution()
        {
            return new[] { "D", "D", "R", "D", "R", "R" };
        }

        internal async Task<HttpResult> Ticket(Guid scope, Guid profile, string puzzleId, string kind = "puzzle_completed")
        {
            string json = JsonSerializer.Serialize(new
            {
                profile_id = profile,
                kind,
                content_id = puzzleId
            });
            return await Send(HttpMethod.Post, "/v1/tickets", scope, json);
        }

        internal async Task<HttpResult> Complete(
            Guid scope,
            Guid eventId,
            Guid profile,
            string ticketId,
            string puzzleId,
            string[] commands,
            int schemaVersion = 1,
            string kind = "puzzle_completed",
            DateTimeOffset? occurredAt = null)
        {
            string json = CompletionJson(eventId, profile, ticketId, puzzleId, commands, schemaVersion, kind, occurredAt);
            return await Send(HttpMethod.Post, "/v1/completions", scope, json);
        }

        internal static string CompletionJson(
            Guid eventId,
            Guid profile,
            string ticketId,
            string puzzleId,
            string[] commands,
            int schemaVersion = 1,
            string kind = "puzzle_completed",
            DateTimeOffset? occurredAt = null)
        {
            return JsonSerializer.Serialize(new
            {
                schema_version = schemaVersion,
                event_id = eventId,
                profile_id = profile,
                kind,
                authorization_id = ticketId,
                occurred_at = occurredAt ?? new DateTimeOffset(2026, 9, 12, 8, 1, 0, TimeSpan.Zero),
                payload = new { puzzle_id = puzzleId, commands }
            });
        }

        internal static string ReorderedCompletionJson(
            Guid eventId,
            Guid profile,
            string ticketId,
            string puzzleId,
            string[] commands)
        {
            string commandJson = JsonSerializer.Serialize(commands);
            return "{\n" +
                   $"  \"payload\": {{ \"commands\": {commandJson}, \"puzzle_id\": \"{puzzleId}\" }},\n" +
                   "  \"occurred_at\": \"2026-09-12T09:30:00Z\",\n" +
                   $"  \"authorization_id\": \"{ticketId}\",\n" +
                   "  \"kind\": \"puzzle_completed\",\n" +
                   $"  \"profile_id\": \"{profile}\",\n" +
                   $"  \"event_id\": \"{eventId}\",\n" +
                   "  \"schema_version\": 1\n}";
        }

        internal async Task<HttpResult> GetState(Guid scope, Guid profile)
        {
            return await Send(HttpMethod.Get, "/v1/profiles/" + profile + "/state", scope, null);
        }

        internal async Task<HttpResult> GetReceipt(Guid scope, string receiptId)
        {
            return await Send(HttpMethod.Get, "/v1/receipts/" + receiptId, scope, null);
        }

        internal async Task<HttpResult> Send(HttpMethod method, string path, Guid? scope, string? json)
        {
            using var request = new HttpRequestMessage(method, path);
            if (scope.HasValue) request.Headers.Add(PrototypeHeaders.TestProfileScope, scope.Value.ToString());
            if (json != null) request.Content = new StringContent(json, Encoding.UTF8, "application/json");
            using HttpResponseMessage response = await Client.SendAsync(request);
            return new HttpResult(response.StatusCode, await response.Content.ReadAsStringAsync());
        }

        public async ValueTask DisposeAsync()
        {
            Client.Dispose();
            await Server.DisposeAsync();
        }
    }
}
