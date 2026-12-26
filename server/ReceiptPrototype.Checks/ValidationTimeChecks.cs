using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json.Nodes;
using System.Threading.Tasks;

namespace Dvoroviki.ReceiptPrototype.Checks
{
    internal static partial class Program
    {
        private static async Task RunValidationAndTimeChecks()
        {
            await Run("Invalid answer changes no state and corrected retry succeeds", InvalidThenCorrected);
            await Run("Command and schema validation reject unsafe payloads", CommandAndSchemaValidation);
            await Run("Wrong schema JSON types return full 400 and preserve state", WrongSchemaTypes);
            await Run("Unsupported ticket kinds and content are explicit", UnsupportedTicketInputs);
            await Run("Scope mismatch and expired ticket do not mutate state", ScopeAndExpiry);
            await Run("Accepted receipt retries after ticket expiry", AcceptedRetryAfterExpiry);
            await Run("Ticket day and versions stay pinned across rollover", PinnedDayAndVersions);
            await Run("Issued ticket pins real rules and puzzle geometry", PinnedRulesAndPuzzleGeometry);
            await Run("Last puzzle quota rewards once then returns zero receipt", LastQuota);
            await Run("Repeat solved puzzle returns zero receipt", RepeatPuzzle);
        }

        private static async Task InvalidThenCorrected()
        {
            await using HttpTestHost host = await HttpTestHost.Start();
            string ticketId = Value<string>(Object(await host.Ticket(host.ProfileA, host.ProfileA, "PUZ-001"))["ticket_id"], "ticket");
            Guid eventId = HttpTestHost.Id(301);
            Error(HttpStatusCode.BadRequest, "answer_invalid", await host.Complete(
                host.ProfileA, eventId, host.ProfileA, ticketId, "PUZ-001", new[] { "R" }), "invalid answer");
            JsonObject unchanged = Object(await host.GetState(host.ProfileA, host.ProfileA));
            Equal(1L, Value<long>(unchanged["revision"], "revision"), "revision unchanged");
            Equal(0L, Value<long>(unchanged["wallet_sparks"], "wallet"), "wallet unchanged");
            Equal(0, Array(unchanged["solved_puzzle_ids"], "solved puzzles").Count, "solved puzzles unchanged");
            Equal(0, host.Server.Control.GetDiagnostics().CompletionCount, "completion count");
            Equal(0, host.Server.Control.GetDiagnostics().OutboxCount, "outbox count");
            Status(HttpStatusCode.OK, await host.Complete(
                host.ProfileA, eventId, host.ProfileA, ticketId, "PUZ-001", HttpTestHost.Solution("PUZ-001")), "corrected answer");
        }

        private static async Task CommandAndSchemaValidation()
        {
            await using HttpTestHost host = await HttpTestHost.Start();
            string ticketId = Value<string>(Object(await host.Ticket(host.ProfileA, host.ProfileA, "PUZ-001"))["ticket_id"], "ticket");
            Error(HttpStatusCode.BadRequest, "answer_invalid", await host.Complete(
                host.ProfileA, HttpTestHost.Id(302), host.ProfileA, ticketId, "PUZ-001", System.Array.Empty<string>()), "empty commands");
            Error(HttpStatusCode.BadRequest, "answer_invalid", await host.Complete(
                host.ProfileA, HttpTestHost.Id(303), host.ProfileA, ticketId, "PUZ-001",
                Enumerable.Repeat("D", 13).ToArray()), "too many commands");
            Error(HttpStatusCode.BadRequest, "answer_invalid", await host.Complete(
                host.ProfileA, HttpTestHost.Id(304), host.ProfileA, ticketId, "PUZ-001", new[] { "X" }), "unknown command");
            Error(HttpStatusCode.BadRequest, "schema_invalid", await host.Complete(
                host.ProfileA, HttpTestHost.Id(305), host.ProfileA, ticketId, "PUZ-001", HttpTestHost.Solution("PUZ-001"), 2), "wrong schema");

            string missingSchema = HttpTestHost.CompletionJson(
                HttpTestHost.Id(306), host.ProfileA, ticketId, "PUZ-001", HttpTestHost.Solution("PUZ-001"))
                .Replace("\"schema_version\":1,", string.Empty, StringComparison.Ordinal);
            Error(HttpStatusCode.BadRequest, "schema_invalid",
                await host.Send(HttpMethod.Post, "/v1/completions", host.ProfileA, missingSchema), "missing schema");

            string injected = HttpTestHost.CompletionJson(
                HttpTestHost.Id(307), host.ProfileA, ticketId, "PUZ-001", HttpTestHost.Solution("PUZ-001"));
            injected = injected.Insert(injected.Length - 1, ",\"xp_delta\":999");
            Error(HttpStatusCode.BadRequest, "schema_invalid",
                await host.Send(HttpMethod.Post, "/v1/completions", host.ProfileA, injected), "injected XP");

            string match = HttpTestHost.CompletionJson(
                HttpTestHost.Id(308), host.ProfileA, ticketId, "PUZ-001", HttpTestHost.Solution("PUZ-001"), 1, "match_settled");
            Error(HttpStatusCode.BadRequest, "unsupported_kind",
                await host.Send(HttpMethod.Post, "/v1/completions", host.ProfileA, match), "match settled");
        }

        private static async Task UnsupportedTicketInputs()
        {
            await using HttpTestHost host = await HttpTestHost.Start();
            Error(HttpStatusCode.BadRequest, "unsupported_kind",
                await host.Ticket(host.ProfileA, host.ProfileA, "PUZ-001", "story_completed"), "story ticket");
            Error(HttpStatusCode.BadRequest, "content_unavailable",
                await host.Ticket(host.ProfileA, host.ProfileA, "PUZ-999"), "unknown content");
            Error(HttpStatusCode.Forbidden, "test_profile_required",
                await host.Send(HttpMethod.Post, "/v1/tickets", null,
                    "{\"profile_id\":\"" + host.ProfileA + "\",\"kind\":\"puzzle_completed\",\"content_id\":\"PUZ-001\"}"),
                "missing scope");
        }

        private static async Task WrongSchemaTypes()
        {
            await using HttpTestHost host = await HttpTestHost.Start();
            string ticketId = Value<string>(Object(await host.Ticket(host.ProfileA, host.ProfileA, "PUZ-001"))["ticket_id"], "ticket");
            Guid eventId = HttpTestHost.Id(319);
            string valid = HttpTestHost.CompletionJson(
                eventId, host.ProfileA, ticketId, "PUZ-001", HttpTestHost.Solution("PUZ-001"));
            string[] wrongJsonValues = { "\"1\"", "null", "true", "[]", "{}" };
            foreach (string wrongJsonValue in wrongJsonValues)
            {
                string request = valid.Replace(
                    "\"schema_version\":1", "\"schema_version\":" + wrongJsonValue, StringComparison.Ordinal);
                Error(HttpStatusCode.BadRequest, "schema_invalid",
                    await host.Send(HttpMethod.Post, "/v1/completions", host.ProfileA, request),
                    "schema type " + wrongJsonValue);
            }

            JsonObject unchanged = Object(await host.GetState(host.ProfileA, host.ProfileA));
            Equal(1L, Value<long>(unchanged["revision"], "revision"), "wrong schema revision unchanged");
            Equal(0L, Value<long>(unchanged["wallet_sparks"], "wallet"), "wrong schema wallet unchanged");
            Equal(0, host.Server.Control.GetDiagnostics().CompletionCount, "wrong schema completion count");
            Equal(0, host.Server.Control.GetDiagnostics().OutboxCount, "wrong schema outbox count");

            JsonObject corrected = Object(await host.Complete(
                host.ProfileA, eventId, host.ProfileA, ticketId, "PUZ-001", HttpTestHost.Solution("PUZ-001")));
            Equal(40L, Value<long>(corrected["xp_delta"], "corrected XP"), "corrected same event XP");
            Equal(3L, Value<long>(corrected["sparks_delta"], "corrected sparks"), "corrected same event sparks");
        }

        private static async Task ScopeAndExpiry()
        {
            await using HttpTestHost host = await HttpTestHost.Start();
            string ticketId = Value<string>(Object(await host.Ticket(host.ProfileA, host.ProfileA, "PUZ-001"))["ticket_id"], "ticket");
            Error(HttpStatusCode.Forbidden, "forbidden", await host.Complete(
                host.ProfileB, HttpTestHost.Id(309), host.ProfileA, ticketId, "PUZ-001", HttpTestHost.Solution("PUZ-001")), "foreign scope");
            Error(HttpStatusCode.Forbidden, "forbidden", await host.Complete(
                host.ProfileB, HttpTestHost.Id(318), host.ProfileB, ticketId, "PUZ-001", HttpTestHost.Solution("PUZ-001")), "foreign ticket");
            host.Server.Control.SetUtcNow(new DateTimeOffset(2026, 9, 13, 8, 0, 0, TimeSpan.Zero));
            Error(HttpStatusCode.Conflict, "ticket_expired", await host.Complete(
                host.ProfileA, HttpTestHost.Id(310), host.ProfileA, ticketId, "PUZ-001", HttpTestHost.Solution("PUZ-001")), "expired ticket");
            JsonObject state = Object(await host.GetState(host.ProfileA, host.ProfileA));
            Equal(1L, Value<long>(state["revision"], "revision"), "revision unchanged");
            Equal(0, host.Server.Control.GetDiagnostics().CompletionCount, "completion count");
        }

        private static async Task AcceptedRetryAfterExpiry()
        {
            await using HttpTestHost host = await HttpTestHost.Start();
            string ticketId = Value<string>(Object(await host.Ticket(host.ProfileA, host.ProfileA, "PUZ-001"))["ticket_id"], "ticket");
            Guid eventId = HttpTestHost.Id(311);
            HttpResult accepted = await host.Complete(
                host.ProfileA, eventId, host.ProfileA, ticketId, "PUZ-001", HttpTestHost.Solution("PUZ-001"));
            string receiptId = Value<string>(Object(accepted)["receipt_id"], "receipt id");
            host.Server.Control.SetUtcNow(new DateTimeOffset(2026, 9, 14, 8, 0, 0, TimeSpan.Zero));
            HttpResult retry = await host.Complete(
                host.ProfileA, eventId, host.ProfileA, ticketId, "PUZ-001", HttpTestHost.Solution("PUZ-001"));
            Status(HttpStatusCode.OK, retry, "expired retry");
            Equal(receiptId, Value<string>(Object(retry)["receipt_id"], "retry receipt"), "receipt id");
        }

        private static async Task PinnedDayAndVersions()
        {
            DateTimeOffset issued = new DateTimeOffset(2026, 9, 12, 23, 59, 0, TimeSpan.Zero);
            await using HttpTestHost host = await HttpTestHost.Start(issued);
            JsonObject ticket = Object(await host.Ticket(host.ProfileA, host.ProfileA, "PUZ-001"));
            string ticketId = Value<string>(ticket["ticket_id"], "ticket");
            string oldContent = Value<string>(ticket["content_version"], "old content");
            string oldBalance = Value<string>(ticket["balance_version"], "old balance");
            host.Server.Control.SetCurrentVersions("puzzle-fixtures-0.2.0", "balance-test-0.2.0");
            host.Server.Control.SetUtcNow(new DateTimeOffset(2026, 9, 13, 0, 1, 0, TimeSpan.Zero));
            JsonObject receipt = Object(await host.Complete(
                host.ProfileA, HttpTestHost.Id(312), host.ProfileA, ticketId, "PUZ-001", HttpTestHost.Solution("PUZ-001")));
            Equal("2026-09-12", Value<string>(receipt["day_key"], "receipt day"), "ticket day pinned");
            Equal(oldContent, Value<string>(receipt["content_version"], "content version"), "content version pinned");
            Equal(oldBalance, Value<string>(receipt["balance_version"], "balance version"), "balance version pinned");
        }

        private static async Task PinnedRulesAndPuzzleGeometry()
        {
            await using HttpTestHost host = await HttpTestHost.Start();
            JsonObject originalTicket = Object(await host.Ticket(host.ProfileA, host.ProfileA, "PUZ-001"));
            string originalTicketId = Value<string>(originalTicket["ticket_id"], "original ticket");

            host.Server.Control.ReplaceCurrentPuzzleRules(
                version: "balance-test-0.2.0",
                xp: 999,
                sparks: 99,
                dailyLimit: 1,
                catalogUnique: 6,
                primarySharePercent: 50);
            host.Server.Control.ReplacePuzzle(
                "PUZ-001", 2, new[] { 0, 0 }, new[] { 1, 0 }, System.Array.Empty<int[]>());

            JsonObject originalReceipt = Object(await host.Complete(
                host.ProfileA,
                HttpTestHost.Id(320),
                host.ProfileA,
                originalTicketId,
                "PUZ-001",
                HttpTestHost.Solution("PUZ-001")));
            Equal("balance-0.1.0", Value<string>(originalReceipt["balance_version"], "original balance"), "original balance pinned");
            Equal(40L, Value<long>(originalReceipt["xp_delta"], "original XP"), "original XP pinned");
            Equal(3L, Value<long>(originalReceipt["sparks_delta"], "original sparks"), "original sparks pinned");
            JsonArray originalHeroDeltas = Array(originalReceipt["hero_xp_deltas"], "original hero deltas");
            Equal(32L, Value<long>(originalHeroDeltas[0]!["xp_delta"], "original active XP"), "original active share pinned");
            Equal(8L, Value<long>(originalHeroDeltas[1]!["xp_delta"], "original other XP"), "original other share pinned");

            JsonObject replacementTicket = Object(await host.Ticket(host.ProfileB, host.ProfileB, "PUZ-001"));
            JsonObject replacementReceipt = Object(await host.Complete(
                host.ProfileB,
                HttpTestHost.Id(321),
                host.ProfileB,
                Value<string>(replacementTicket["ticket_id"], "replacement ticket"),
                "PUZ-001",
                new[] { "R" }));
            Equal("balance-test-0.2.0", Value<string>(replacementReceipt["balance_version"], "replacement balance"), "replacement balance applied");
            Equal(999L, Value<long>(replacementReceipt["xp_delta"], "replacement XP"), "replacement XP applied");
            Equal(99L, Value<long>(replacementReceipt["sparks_delta"], "replacement sparks"), "replacement sparks applied");
        }

        private static async Task LastQuota()
        {
            await using HttpTestHost host = await HttpTestHost.Start();
            host.Server.Control.SeedRewardedPuzzleCount(host.ProfileA, "2026-09-12", 2);
            string firstTicket = Value<string>(Object(await host.Ticket(host.ProfileA, host.ProfileA, "PUZ-001"))["ticket_id"], "first ticket");
            JsonObject first = Object(await host.Complete(
                host.ProfileA, HttpTestHost.Id(313), host.ProfileA, firstTicket, "PUZ-001", HttpTestHost.Solution("PUZ-001")));
            Equal(40L, Value<long>(first["xp_delta"], "last quota XP"), "last quota XP");

            string secondTicket = Value<string>(Object(await host.Ticket(host.ProfileA, host.ProfileA, "PUZ-002"))["ticket_id"], "second ticket");
            Guid zeroEvent = HttpTestHost.Id(314);
            JsonObject second = Object(await host.Complete(
                host.ProfileA, zeroEvent, host.ProfileA, secondTicket, "PUZ-002", HttpTestHost.Solution("PUZ-002")));
            Equal(0L, Value<long>(second["xp_delta"], "exhausted XP"), "exhausted XP");
            Equal("daily_limit", Value<string>(Array(second["reasons"], "reasons")[0], "reason"), "quota reason");
            Equal(3L, Value<long>(second["state_revision"], "zero revision"), "zero receipt advances completion revision");
            string zeroReceiptId = Value<string>(second["receipt_id"], "zero receipt id");
            JsonObject zeroRetry = Object(await host.Complete(
                host.ProfileA, zeroEvent, host.ProfileA, secondTicket, "PUZ-002", HttpTestHost.Solution("PUZ-002")));
            Equal(zeroReceiptId, Value<string>(zeroRetry["receipt_id"], "zero retry receipt"), "zero receipt retry");
            Error(HttpStatusCode.Conflict, "ticket_completed", await host.Complete(
                host.ProfileA, HttpTestHost.Id(317), host.ProfileA, secondTicket, "PUZ-002", HttpTestHost.Solution("PUZ-002")),
                "zero receipt ticket reuse");
            Equal(2, host.Server.Control.GetDiagnostics().OutboxCount, "outbox count");
        }

        private static async Task RepeatPuzzle()
        {
            await using HttpTestHost host = await HttpTestHost.Start();
            string firstTicket = Value<string>(Object(await host.Ticket(host.ProfileA, host.ProfileA, "PUZ-001"))["ticket_id"], "first ticket");
            Status(HttpStatusCode.OK, await host.Complete(
                host.ProfileA, HttpTestHost.Id(315), host.ProfileA, firstTicket, "PUZ-001", HttpTestHost.Solution("PUZ-001")), "first solve");
            host.Server.Control.SetUtcNow(new DateTimeOffset(2026, 9, 13, 8, 0, 0, TimeSpan.Zero));
            string repeatTicket = Value<string>(Object(await host.Ticket(host.ProfileA, host.ProfileA, "PUZ-001"))["ticket_id"], "repeat ticket");
            JsonObject repeat = Object(await host.Complete(
                host.ProfileA, HttpTestHost.Id(316), host.ProfileA, repeatTicket, "PUZ-001", HttpTestHost.Solution("PUZ-001")));
            Equal(0L, Value<long>(repeat["xp_delta"], "repeat XP"), "repeat XP");
            Equal("repeat_solution", Value<string>(Array(repeat["reasons"], "reasons")[0], "reason"), "repeat reason");
        }
    }
}
