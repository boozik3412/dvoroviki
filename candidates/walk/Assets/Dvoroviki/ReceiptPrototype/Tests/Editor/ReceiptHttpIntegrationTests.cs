using System;
using System.Collections;
using Dvoroviki.ReceiptPrototype.Client;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.TestTools;

namespace Dvoroviki.ReceiptPrototype.Tests.Editor
{
    public sealed class ReceiptHttpIntegrationTests
    {
        [UnityTest]
        public IEnumerator LostResponseAndZeroRewardUseRealPrototypeWithoutDoubleCredit()
        {
            string baseUrl = Environment.GetEnvironmentVariable("DV_Q012_TEST_BASE_URL");
            Assert.That(baseUrl, Is.Not.Null.And.Not.Empty, "Owned loopback backend must be supplied by the test runner.");
            Assert.That(Uri.TryCreate(baseUrl, UriKind.Absolute, out Uri uri), Is.True);
            var transport = new ReceiptHttpTransport(baseUrl, uri.Port);
            string prefix = "dv-q012-http-test-" + Guid.NewGuid().ToString("N") + "/";
            string key = prefix + ReceiptDelivery.ProfileA.ToString("D");
            var delivery = new ReceiptDelivery(new PlayerPrefsReceiptJournalStore(prefix));
            try
            {
                using (UnityWebRequest ticket = transport.CreateRequest(ReceiptDelivery.ProfileA,
                    "POST", "/v1/tickets", TicketRequest()))
                {
                    yield return ticket.SendWebRequest();
                    Assert.That(ticket.responseCode, Is.EqualTo(201), ticket.error);
                    delivery.SaveTicket(ReceiptDelivery.ProfileA, ticket.downloadHandler.text);
                }

                Guid eventId = Guid.NewGuid();
                delivery.QueuePuzzle(ReceiptDelivery.ProfileA, "PUZ-001",
                    new[] { "D", "D", "D", "R", "R", "R" }, eventId, DateTimeOffset.UtcNow);
                string immutableRequest = delivery.PendingRequest(ReceiptDelivery.ProfileA);
                string firstReceipt;
                using (UnityWebRequest first = transport.CreateRequest(ReceiptDelivery.ProfileA,
                    "POST", "/v1/completions", immutableRequest))
                {
                    yield return first.SendWebRequest();
                    Assert.That(first.responseCode, Is.EqualTo(200), first.error);
                    firstReceipt = first.downloadHandler.text;
                }
                // The server committed, but the client lost the first response before journal acceptance.
                delivery = new ReceiptDelivery(new PlayerPrefsReceiptJournalStore(prefix));
                Assert.That(delivery.PendingRequest(ReceiptDelivery.ProfileA), Is.EqualTo(immutableRequest));
                using (UnityWebRequest retry = transport.CreateRequest(ReceiptDelivery.ProfileA,
                    "POST", "/v1/completions", delivery.PendingRequest(ReceiptDelivery.ProfileA)))
                {
                    yield return retry.SendWebRequest();
                    Assert.That(retry.responseCode, Is.EqualTo(200), retry.error);
                    Assert.That(retry.downloadHandler.text, Is.EqualTo(firstReceipt));
                    delivery.AcceptReceipt(ReceiptDelivery.ProfileA, retry.downloadHandler.text);
                }
                delivery = new ReceiptDelivery(new PlayerPrefsReceiptJournalStore(prefix));
                Assert.That(delivery.View(ReceiptDelivery.ProfileA).Phase, Is.EqualTo("needs_state"));
                using (UnityWebRequest state = transport.CreateRequest(ReceiptDelivery.ProfileA, "GET",
                    "/v1/profiles/" + ReceiptDelivery.ProfileA.ToString("D") + "/state", null))
                {
                    yield return state.SendWebRequest();
                    Assert.That(state.responseCode, Is.EqualTo(200), state.error);
                    StateProbe snapshot = JsonUtility.FromJson<StateProbe>(state.downloadHandler.text);
                    Assert.That(snapshot.wallet_sparks, Is.EqualTo(3));
                    Assert.That(snapshot.revision, Is.EqualTo(2));
                    Assert.That(snapshot.outbox_count, Is.EqualTo(1));
                    delivery.AcceptState(ReceiptDelivery.ProfileA, state.downloadHandler.text);
                }
                delivery.Acknowledge(ReceiptDelivery.ProfileA);
                Assert.That(new ReceiptDelivery(new PlayerPrefsReceiptJournalStore(prefix)).View(ReceiptDelivery.ProfileA).WalletSparks,
                    Is.EqualTo(3));

                using (UnityWebRequest ticket = transport.CreateRequest(ReceiptDelivery.ProfileA,
                    "POST", "/v1/tickets", TicketRequest()))
                {
                    yield return ticket.SendWebRequest();
                    Assert.That(ticket.responseCode, Is.EqualTo(201), ticket.error);
                    delivery.SaveTicket(ReceiptDelivery.ProfileA, ticket.downloadHandler.text);
                }
                delivery.QueuePuzzle(ReceiptDelivery.ProfileA, "PUZ-001",
                    new[] { "D", "D", "D", "R", "R", "R" }, Guid.NewGuid(), DateTimeOffset.UtcNow);
                using (UnityWebRequest zero = transport.CreateRequest(ReceiptDelivery.ProfileA,
                    "POST", "/v1/completions", delivery.PendingRequest(ReceiptDelivery.ProfileA)))
                {
                    yield return zero.SendWebRequest();
                    Assert.That(zero.responseCode, Is.EqualTo(200), zero.error);
                    ReceiptProbe receipt = JsonUtility.FromJson<ReceiptProbe>(zero.downloadHandler.text);
                    Assert.That(receipt.xp_delta, Is.Zero);
                    Assert.That(receipt.sparks_delta, Is.Zero);
                    delivery.AcceptReceipt(ReceiptDelivery.ProfileA, zero.downloadHandler.text);
                }
                using (UnityWebRequest state = transport.CreateRequest(ReceiptDelivery.ProfileA, "GET",
                    "/v1/profiles/" + ReceiptDelivery.ProfileA.ToString("D") + "/state", null))
                {
                    yield return state.SendWebRequest();
                    Assert.That(state.responseCode, Is.EqualTo(200), state.error);
                    StateProbe snapshot = JsonUtility.FromJson<StateProbe>(state.downloadHandler.text);
                    Assert.That(snapshot.revision, Is.EqualTo(3));
                    Assert.That(snapshot.wallet_sparks, Is.EqualTo(3));
                    Assert.That(snapshot.outbox_count, Is.EqualTo(2));
                    delivery.AcceptState(ReceiptDelivery.ProfileA, state.downloadHandler.text);
                }
                delivery.Acknowledge(ReceiptDelivery.ProfileA);
            }
            finally
            {
                PlayerPrefs.DeleteKey(key);
                PlayerPrefs.Save();
            }
        }

        private static string TicketRequest() => "{\"profile_id\":\"" + ReceiptDelivery.ProfileA +
            "\",\"kind\":\"puzzle_completed\",\"content_id\":\"PUZ-001\"}";

        [Serializable] private sealed class StateProbe
        {
            public long revision, wallet_sparks;
            public int outbox_count;
        }

        [Serializable] private sealed class ReceiptProbe
        {
            public long xp_delta, sparks_delta;
        }
    }
}
