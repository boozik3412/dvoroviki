using System;
using System.Collections;
using System.IO;
using Dvoroviki.ReceiptPrototype.Client;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.TestTools;

namespace Dvoroviki.ReceiptPrototype.Tests.Editor
{
    public sealed class ReceiptHttpExpiryIntegrationTests
    {
        [UnityTest]
        public IEnumerator AcceptedEventRetriesAfterExpiryButUnacceptedEventIsRejected()
        {
            string baseUrl = Environment.GetEnvironmentVariable("DV_Q012_EXPIRY_BASE_URL");
            string triggerPath = Environment.GetEnvironmentVariable("DV_Q012_EXPIRY_TRIGGER");
            string advancedPath = Environment.GetEnvironmentVariable("DV_Q012_EXPIRY_ADVANCED");
            Assert.That(Uri.TryCreate(baseUrl, UriKind.Absolute, out Uri uri), Is.True,
                "The owned manual-clock Q011 host is required.");
            Assert.That(triggerPath, Is.Not.Null.And.Not.Empty);
            Assert.That(advancedPath, Is.Not.Null.And.Not.Empty);
            Assert.That(File.Exists(triggerPath), Is.False);
            Assert.That(File.Exists(advancedPath), Is.False);
            var transport = new ReceiptHttpTransport(baseUrl, uri.Port);
            string prefix = "dv-q012-expiry-test-" + Guid.NewGuid().ToString("N") + "/";
            Guid a = ReceiptDelivery.ProfileA;
            Guid b = ReceiptDelivery.ProfileB;
            var delivery = new ReceiptDelivery(new PlayerPrefsReceiptJournalStore(prefix));
            try
            {
                foreach (Guid profile in new[] { a, b })
                {
                    using (UnityWebRequest ticket = transport.CreateRequest(profile, "POST", "/v1/tickets",
                        "{\"profile_id\":\"" + profile.ToString("D") +
                        "\",\"kind\":\"puzzle_completed\",\"content_id\":\"PUZ-001\"}"))
                    {
                        yield return ticket.SendWebRequest();
                        Assert.That(ticket.responseCode, Is.EqualTo(201), ticket.error);
                        delivery.SaveTicket(profile, ticket.downloadHandler.text);
                    }
                }

                DateTimeOffset occurred = DateTimeOffset.Parse("2026-09-14T08:05:00Z");
                Guid eventA = Guid.NewGuid();
                Guid eventB = Guid.NewGuid();
                delivery.QueuePuzzle(a, "PUZ-001", new[] { "D", "D", "D", "R", "R", "R" },
                    eventA, occurred);
                delivery.QueuePuzzle(b, "PUZ-001", new[] { "D", "D", "D", "R", "R", "R" },
                    eventB, occurred);
                string originalA = delivery.PendingRequest(a);
                string originalB = delivery.PendingRequest(b);
                string acceptedReceipt;
                using (UnityWebRequest first = transport.CreateRequest(a, "POST", "/v1/completions", originalA))
                {
                    yield return first.SendWebRequest();
                    Assert.That(first.responseCode, Is.EqualTo(200), first.error);
                    acceptedReceipt = first.downloadHandler.text;
                }

                // Deliberately drop the committed response. The fixture advances only after this signal.
                delivery = new ReceiptDelivery(new PlayerPrefsReceiptJournalStore(prefix));
                Assert.That(delivery.PendingRequest(a), Is.EqualTo(originalA));
                Assert.That(delivery.PendingRequest(b), Is.EqualTo(originalB));
                File.WriteAllText(triggerPath, "advance-after-accepted-response-loss");
                DateTime deadline = DateTime.UtcNow.AddSeconds(15);
                while (!File.Exists(advancedPath) && DateTime.UtcNow < deadline) yield return null;
                Assert.That(File.Exists(advancedPath), Is.True, "Manual clock did not pass ticket expiry.");

                using (UnityWebRequest retry = transport.CreateRequest(a, "POST", "/v1/completions",
                    delivery.PendingRequest(a)))
                {
                    yield return retry.SendWebRequest();
                    Assert.That(retry.responseCode, Is.EqualTo(200), retry.error);
                    Assert.That(retry.downloadHandler.text, Is.EqualTo(acceptedReceipt));
                    delivery.AcceptReceipt(a, retry.downloadHandler.text);
                }
                using (UnityWebRequest state = transport.CreateRequest(a, "GET",
                    "/v1/profiles/" + a.ToString("D") + "/state", null))
                {
                    yield return state.SendWebRequest();
                    Assert.That(state.responseCode, Is.EqualTo(200), state.error);
                    delivery.AcceptState(a, state.downloadHandler.text);
                }
                delivery.Acknowledge(a);
                Assert.That(delivery.View(a).Revision, Is.EqualTo(2));
                Assert.That(delivery.View(a).WalletSparks, Is.EqualTo(3));

                using (UnityWebRequest unaccepted = transport.CreateRequest(b, "POST", "/v1/completions",
                    delivery.PendingRequest(b)))
                {
                    yield return unaccepted.SendWebRequest();
                    Assert.That(unaccepted.responseCode, Is.EqualTo(409), unaccepted.error);
                    Assert.That(unaccepted.downloadHandler.text, Does.Contain("ticket_expired"));
                    delivery.RecordError(b, 409, "ticket_expired");
                }
                Assert.That(delivery.View(b).Phase, Is.EqualTo("terminal_error"));
                Assert.That(delivery.View(b).EventId, Is.EqualTo(eventB.ToString("D")));
                Assert.That(delivery.View(b).WalletSparks, Is.Zero);
            }
            finally
            {
                PlayerPrefs.DeleteKey(prefix + a.ToString("D"));
                PlayerPrefs.DeleteKey(prefix + b.ToString("D"));
                PlayerPrefs.Save();
            }
        }
    }
}
