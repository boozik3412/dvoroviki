using System;
using System.Net;
using System.Text.Json.Nodes;
using System.Threading.Tasks;

namespace Dvoroviki.ReceiptPrototype.Checks
{
    internal static partial class Program
    {
        private static async Task RunPuzzleFixtureChecks()
        {
            await Run("All six author puzzle solutions pass the server validator", AllAuthorSolutions);
            await Run("Listener is loopback and process restart resets in-memory data", LoopbackAndRestart);
        }

        private static async Task AllAuthorSolutions()
        {
            for (int index = 1; index <= 6; index++)
            {
                string puzzleId = "PUZ-" + index.ToString("000");
                await using HttpTestHost host = await HttpTestHost.Start();
                string ticketId = Value<string>(Object(await host.Ticket(host.ProfileA, host.ProfileA, puzzleId))["ticket_id"], "ticket");
                HttpResult result = await host.Complete(
                    host.ProfileA, HttpTestHost.Id(400 + index), host.ProfileA, ticketId, puzzleId, HttpTestHost.Solution(puzzleId));
                Status(HttpStatusCode.OK, result, puzzleId);
            }
        }

        private static async Task LoopbackAndRestart()
        {
            Guid profile;
            await using (HttpTestHost first = await HttpTestHost.Start())
            {
                profile = first.ProfileA;
                Check(first.Server.BaseAddress.Host == "127.0.0.1", "listener is not loopback");
                string ticketId = Value<string>(Object(await first.Ticket(profile, profile, "PUZ-001"))["ticket_id"], "ticket");
                Status(HttpStatusCode.OK, await first.Complete(
                    profile, HttpTestHost.Id(407), profile, ticketId, "PUZ-001", HttpTestHost.Solution("PUZ-001")), "first process");
            }

            await using HttpTestHost second = await HttpTestHost.Start();
            JsonObject state = Object(await second.GetState(profile, profile));
            Equal(1L, Value<long>(state["revision"], "revision"), "restart revision");
            Equal(0L, Value<long>(state["wallet_sparks"], "wallet"), "restart wallet");
        }
    }
}
