using System;
using System.Net;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Dvoroviki.ReceiptPrototype;

namespace Dvoroviki.ReceiptPrototype.Checks
{
    internal static partial class Program
    {
        private static async Task RunHappyPathChecks()
        {
            await Run("HTTP ticket to receipt updates synthetic state atomically", HappyPath);
            await Run("GET receipt and state enforce synthetic profile scope", ReceiptAndStateScope);
            await Run("HTTP responses do not expose mutable store collections", ResponseCollectionsAreCopies);
        }

        private static async Task HappyPath()
        {
            await using HttpTestHost host = await HttpTestHost.Start();
            HttpResult initial = await host.GetState(host.ProfileA, host.ProfileA);
            Status(HttpStatusCode.OK, initial, "initial state");
            JsonObject initialState = Object(initial);
            Equal(1L, Value<long>(initialState["revision"], "initial revision"), "initial revision");
            Equal(0L, Value<long>(initialState["wallet_sparks"], "initial wallet"), "initial wallet");

            HttpResult ticket = await host.Ticket(host.ProfileA, host.ProfileA, "PUZ-001");
            Status(HttpStatusCode.Created, ticket, "ticket");
            JsonObject ticketBody = Object(ticket);
            string ticketId = Value<string>(ticketBody["ticket_id"], "ticket id");
            Equal("balance-0.1.0", Value<string>(ticketBody["balance_version"], "ticket balance"), "ticket balance");
            Equal("2026-09-12", Value<string>(ticketBody["day_key"], "ticket day"), "ticket day");
            Equal(2, Array(ticketBody["bound_hero_ids"], "bound heroes").Count, "bound heroes");
            DateTimeOffset issuedAt = Value<DateTimeOffset>(ticketBody["issued_at"], "issued at");
            DateTimeOffset expiresAt = Value<DateTimeOffset>(ticketBody["expires_at"], "expires at");
            Equal(TimeSpan.FromHours(24), expiresAt - issuedAt, "ticket lifetime");
            Equal(1L, Value<long>(Object(await host.GetState(host.ProfileA, host.ProfileA))["revision"], "ticket revision"),
                "ticket issue does not change revision");

            HttpResult completed = await host.Complete(
                host.ProfileA, HttpTestHost.Id(101), host.ProfileA, ticketId, "PUZ-001", HttpTestHost.Solution("PUZ-001"));
            Status(HttpStatusCode.OK, completed, "completion");
            JsonObject receipt = Object(completed);
            Equal(40L, Value<long>(receipt["xp_delta"], "receipt XP"), "receipt XP");
            Equal(3L, Value<long>(receipt["sparks_delta"], "receipt sparks"), "receipt sparks");
            Equal(2L, Value<long>(receipt["state_revision"], "receipt revision"), "receipt revision");
            JsonArray heroDeltas = Array(receipt["hero_xp_deltas"], "hero deltas");
            Equal(32L, Value<long>(heroDeltas[0]!["xp_delta"], "active delta"), "active delta");
            Equal(8L, Value<long>(heroDeltas[1]!["xp_delta"], "other delta"), "other delta");

            HttpResult stateResult = await host.GetState(host.ProfileA, host.ProfileA);
            JsonObject state = Object(stateResult);
            Equal(2L, Value<long>(state["revision"], "state revision"), "state revision");
            Equal(3L, Value<long>(state["wallet_sparks"], "wallet"), "wallet");
            JsonArray heroes = Array(state["heroes"], "heroes");
            Equal(32L, Value<long>(heroes[0]!["total_xp"], "active total"), "active total");
            Equal(8L, Value<long>(heroes[1]!["total_xp"], "other total"), "other total");
            Equal(1, Array(state["solved_puzzle_ids"], "solved").Count, "solved count");
            Equal(1L, Value<long>(state["outbox_count"], "outbox"), "outbox count");
            StoreDiagnostics diagnostics = host.Server.Control.GetDiagnostics();
            Equal(1, diagnostics.ReceiptCount, "receipt count");
            Equal(1, diagnostics.CompletionCount, "completion count");
            Equal(1, diagnostics.OutboxCount, "outbox count direct");
            // Keep the reviewed runner's 26 top-level cases unchanged; these
            // nested INTERNAL activity cases retain distinct failure labels.
            await RunActivitySuite();
        }

        private static async Task ReceiptAndStateScope()
        {
            await using HttpTestHost host = await HttpTestHost.Start();
            HttpResult ticket = await host.Ticket(host.ProfileA, host.ProfileA, "PUZ-001");
            string ticketId = Value<string>(Object(ticket)["ticket_id"], "ticket id");
            JsonObject receipt = Object(await host.Complete(
                host.ProfileA, HttpTestHost.Id(102), host.ProfileA, ticketId, "PUZ-001", HttpTestHost.Solution("PUZ-001")));
            string receiptId = Value<string>(receipt["receipt_id"], "receipt id");

            Status(HttpStatusCode.OK, await host.GetReceipt(host.ProfileA, receiptId), "own receipt");
            Error(HttpStatusCode.Forbidden, "forbidden", await host.GetReceipt(host.ProfileB, receiptId), "foreign receipt");
            Error(HttpStatusCode.Forbidden, "forbidden", await host.GetState(host.ProfileB, host.ProfileA), "foreign state");
            Error(HttpStatusCode.NotFound, "receipt_not_found",
                await host.GetReceipt(host.ProfileA, HttpTestHost.Id(999).ToString()), "unknown receipt");
        }

        private static async Task ResponseCollectionsAreCopies()
        {
            await using HttpTestHost host = await HttpTestHost.Start();
            HttpResult ticket = await host.Ticket(host.ProfileA, host.ProfileA, "PUZ-001");
            string ticketId = Value<string>(Object(ticket)["ticket_id"], "ticket id");
            HttpResult completed = await host.Complete(
                host.ProfileA, HttpTestHost.Id(103), host.ProfileA, ticketId, "PUZ-001", HttpTestHost.Solution("PUZ-001"));
            JsonObject localReceipt = Object(completed);
            Array(localReceipt["reasons"], "reasons").Add("client_mutation");
            string receiptId = Value<string>(localReceipt["receipt_id"], "receipt id");
            JsonObject freshReceipt = Object(await host.GetReceipt(host.ProfileA, receiptId));
            Equal(1, Array(freshReceipt["reasons"], "fresh reasons").Count, "receipt reasons immutable");

            JsonObject localState = Object(await host.GetState(host.ProfileA, host.ProfileA));
            Array(localState["solved_puzzle_ids"], "local solved").Clear();
            JsonObject freshState = Object(await host.GetState(host.ProfileA, host.ProfileA));
            Equal(1, Array(freshState["solved_puzzle_ids"], "fresh solved").Count, "state solved immutable");
        }
    }
}
