using System;
using System.Linq;
using System.Net;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Dvoroviki.ReceiptPrototype;

namespace Dvoroviki.ReceiptPrototype.Checks
{
    internal static partial class Program
    {
        private static async Task RunIdempotencyAndRaceChecks()
        {
            await Run("Identical retry returns the same immutable receipt", IdenticalRetry);
            await Run("JSON property order and occurred_at do not change event identity", CanonicalJson);
            await Run("Changed payload for accepted event is duplicate_payload", ChangedPayload);
            await Run("A different event cannot reuse a completed ticket", DifferentEventSameTicket);
            await Run("Fault after commit returns 503 then saved receipt", FaultAfterCommit);
            await Run("Concurrent identical event creates one receipt", ConcurrentSameEvent);
            await Run("Concurrent different payloads for one event create one winner", ConcurrentDifferentPayload);
            await Run("Concurrent events for one ticket create one winner", ConcurrentDifferentEvents);
            await Run("Concurrent ticket issue preserves one unfinished ticket", ConcurrentTickets);
        }

        private static async Task IdenticalRetry()
        {
            await using HttpTestHost host = await HttpTestHost.Start();
            string ticketId = Value<string>(Object(await host.Ticket(host.ProfileA, host.ProfileA, "PUZ-001"))["ticket_id"], "ticket");
            Guid eventId = HttpTestHost.Id(201);
            HttpResult first = await host.Complete(host.ProfileA, eventId, host.ProfileA, ticketId, "PUZ-001", HttpTestHost.Solution("PUZ-001"));
            HttpResult second = await host.Complete(host.ProfileA, eventId, host.ProfileA, ticketId, "PUZ-001", HttpTestHost.Solution("PUZ-001"));
            Status(HttpStatusCode.OK, first, "first");
            Status(HttpStatusCode.OK, second, "retry");
            JsonObject a = Object(first);
            JsonObject b = Object(second);
            Equal(Value<string>(a["receipt_id"], "first receipt"), Value<string>(b["receipt_id"], "retry receipt"), "receipt id");
            Equal(Value<long>(a["state_revision"], "first revision"), Value<long>(b["state_revision"], "retry revision"), "revision");
            StoreDiagnostics d = host.Server.Control.GetDiagnostics();
            Equal(1, d.ReceiptCount, "receipt count");
            Equal(1, d.OutboxCount, "outbox count");
        }

        private static async Task CanonicalJson()
        {
            await using HttpTestHost host = await HttpTestHost.Start();
            string ticketId = Value<string>(Object(await host.Ticket(host.ProfileA, host.ProfileA, "PUZ-001"))["ticket_id"], "ticket");
            Guid eventId = HttpTestHost.Id(202);
            HttpResult first = await host.Complete(host.ProfileA, eventId, host.ProfileA, ticketId, "PUZ-001", HttpTestHost.Solution("PUZ-001"));
            string reordered = HttpTestHost.ReorderedCompletionJson(
                eventId, host.ProfileA, ticketId, "PUZ-001", HttpTestHost.Solution("PUZ-001"));
            HttpResult second = await host.Send(System.Net.Http.HttpMethod.Post, "/v1/completions", host.ProfileA, reordered);
            Status(HttpStatusCode.OK, second, "reordered retry");
            Equal(Value<string>(Object(first)["receipt_id"], "first receipt"),
                Value<string>(Object(second)["receipt_id"], "second receipt"), "canonical receipt");
        }

        private static async Task ChangedPayload()
        {
            await using HttpTestHost host = await HttpTestHost.Start();
            string ticketId = Value<string>(Object(await host.Ticket(host.ProfileA, host.ProfileA, "PUZ-001"))["ticket_id"], "ticket");
            Guid eventId = HttpTestHost.Id(203);
            Status(HttpStatusCode.OK, await host.Complete(
                host.ProfileA, eventId, host.ProfileA, ticketId, "PUZ-001", HttpTestHost.Solution("PUZ-001")), "first");
            Error(HttpStatusCode.Conflict, "duplicate_payload", await host.Complete(
                host.ProfileA, eventId, host.ProfileA, ticketId, "PUZ-001", HttpTestHost.AlternativePuzzleOneSolution()), "changed payload");
        }

        private static async Task DifferentEventSameTicket()
        {
            await using HttpTestHost host = await HttpTestHost.Start();
            string ticketId = Value<string>(Object(await host.Ticket(host.ProfileA, host.ProfileA, "PUZ-001"))["ticket_id"], "ticket");
            Status(HttpStatusCode.OK, await host.Complete(host.ProfileA, HttpTestHost.Id(204), host.ProfileA,
                ticketId, "PUZ-001", HttpTestHost.Solution("PUZ-001")), "first");
            Error(HttpStatusCode.Conflict, "ticket_completed", await host.Complete(host.ProfileA, HttpTestHost.Id(205), host.ProfileA,
                ticketId, "PUZ-001", HttpTestHost.Solution("PUZ-001")), "second event");
        }

        private static async Task FaultAfterCommit()
        {
            await using HttpTestHost host = await HttpTestHost.Start();
            string ticketId = Value<string>(Object(await host.Ticket(host.ProfileA, host.ProfileA, "PUZ-001"))["ticket_id"], "ticket");
            Guid eventId = HttpTestHost.Id(206);
            host.Server.Control.ArmAfterCommitFault(eventId);
            Error(HttpStatusCode.ServiceUnavailable, "after_commit_fault", await host.Complete(
                host.ProfileA, eventId, host.ProfileA, ticketId, "PUZ-001", HttpTestHost.Solution("PUZ-001")), "fault");
            HttpResult retry = await host.Complete(
                host.ProfileA, eventId, host.ProfileA, ticketId, "PUZ-001", HttpTestHost.Solution("PUZ-001"));
            Status(HttpStatusCode.OK, retry, "retry");
            Equal(40L, Value<long>(Object(retry)["xp_delta"], "retry XP"), "retry XP");
            StoreDiagnostics d = host.Server.Control.GetDiagnostics();
            Equal(1, d.ReceiptCount, "receipt count");
            Equal(1, d.OutboxCount, "outbox count");
        }

        private static async Task ConcurrentSameEvent()
        {
            await using HttpTestHost host = await HttpTestHost.Start();
            string ticketId = Value<string>(Object(await host.Ticket(host.ProfileA, host.ProfileA, "PUZ-001"))["ticket_id"], "ticket");
            Guid eventId = HttpTestHost.Id(207);
            Task<HttpResult>[] calls = Enumerable.Range(0, 8).Select(_ => host.Complete(
                host.ProfileA, eventId, host.ProfileA, ticketId, "PUZ-001", HttpTestHost.Solution("PUZ-001"))).ToArray();
            HttpResult[] results = await Task.WhenAll(calls);
            Check(results.All(item => item.StatusCode == HttpStatusCode.OK), "not all identical calls succeeded");
            string[] receipts = results.Select(item => Value<string>(Object(item)["receipt_id"], "receipt")).Distinct().ToArray();
            Equal(1, receipts.Length, "distinct receipt ids");
            Equal(1, host.Server.Control.GetDiagnostics().OutboxCount, "outbox count");
        }

        private static async Task ConcurrentDifferentPayload()
        {
            await using HttpTestHost host = await HttpTestHost.Start();
            string ticketId = Value<string>(Object(await host.Ticket(host.ProfileA, host.ProfileA, "PUZ-001"))["ticket_id"], "ticket");
            Guid eventId = HttpTestHost.Id(208);
            HttpResult[] results = await Task.WhenAll(
                host.Complete(host.ProfileA, eventId, host.ProfileA, ticketId, "PUZ-001", HttpTestHost.Solution("PUZ-001")),
                host.Complete(host.ProfileA, eventId, host.ProfileA, ticketId, "PUZ-001", HttpTestHost.AlternativePuzzleOneSolution()));
            Equal(1, results.Count(item => item.StatusCode == HttpStatusCode.OK), "success count");
            Equal(1, results.Count(item => item.StatusCode == HttpStatusCode.Conflict &&
                Value<string>(Object(item)["code"], "code") == "duplicate_payload"), "duplicate count");
            Equal(1, host.Server.Control.GetDiagnostics().ReceiptCount, "receipt count");
        }

        private static async Task ConcurrentDifferentEvents()
        {
            await using HttpTestHost host = await HttpTestHost.Start();
            string ticketId = Value<string>(Object(await host.Ticket(host.ProfileA, host.ProfileA, "PUZ-001"))["ticket_id"], "ticket");
            HttpResult[] results = await Task.WhenAll(
                host.Complete(host.ProfileA, HttpTestHost.Id(209), host.ProfileA, ticketId, "PUZ-001", HttpTestHost.Solution("PUZ-001")),
                host.Complete(host.ProfileA, HttpTestHost.Id(210), host.ProfileA, ticketId, "PUZ-001", HttpTestHost.Solution("PUZ-001")));
            Equal(1, results.Count(item => item.StatusCode == HttpStatusCode.OK), "success count");
            Equal(1, results.Count(item => item.StatusCode == HttpStatusCode.Conflict &&
                Value<string>(Object(item)["code"], "code") == "ticket_completed"), "ticket conflict count");
        }

        private static async Task ConcurrentTickets()
        {
            await using HttpTestHost host = await HttpTestHost.Start();
            HttpResult[] results = await Task.WhenAll(
                host.Ticket(host.ProfileA, host.ProfileA, "PUZ-001"),
                host.Ticket(host.ProfileA, host.ProfileA, "PUZ-002"));
            Equal(1, results.Count(item => item.StatusCode == HttpStatusCode.Created), "created tickets");
            Equal(1, results.Count(item => item.StatusCode == HttpStatusCode.Conflict &&
                Value<string>(Object(item)["code"], "code") == "ticket_in_progress"), "ticket conflicts");
            Equal(1, host.Server.Control.GetDiagnostics().TicketCount, "stored ticket count");
        }
    }
}
