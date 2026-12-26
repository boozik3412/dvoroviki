using System;
using Dvoroviki.ReceiptPrototype.Client;
using NUnit.Framework;
using UnityEngine.Networking;

namespace Dvoroviki.ReceiptPrototype.Tests.Editor
{
    public sealed class ReceiptHttpTransportTests
    {
        [Test]
        public void CompletionUsesOnlyTheCapturedLoopbackOriginAndSyntheticScope()
        {
            var transport = new ReceiptHttpTransport("http://127.0.0.1:18081/", 18081);
            using (UnityWebRequest request = transport.CreateRequest(ReceiptDelivery.ProfileA,
                "POST", "/v1/completions", "{\"schema_version\":1}"))
            {
                Assert.That(request.url, Is.EqualTo("http://127.0.0.1:18081/v1/completions"));
                Assert.That(request.method, Is.EqualTo("POST"));
                Assert.That(request.redirectLimit, Is.Zero);
                Assert.That(request.timeout, Is.GreaterThan(0));
                Assert.That(request.GetRequestHeader("X-Dvoroviki-Test-Profile"), Is.EqualTo(ReceiptDelivery.ProfileA.ToString("D")));
                Assert.That(request.GetRequestHeader("Content-Type"), Does.StartWith("application/json"));
            }
        }

        [Test]
        public void ExternalOriginsRedirectRoutesAndForeignProfilePathsAreRejectedBeforeNetwork()
        {
            foreach (string origin in new[] {
                "http://192.0.2.1:18081/", "http://localhost:18081/", "https://127.0.0.1:18081/",
                "http://127.0.0.1:18082/", "http://127.0.0.1:18081/path",
                "http://127.0.0.1:18081/?x=1", "http://user@127.0.0.1:18081/" })
                Assert.Throws<InvalidOperationException>(() => new ReceiptHttpTransport(origin, 18081), origin);

            var transport = new ReceiptHttpTransport("http://127.0.0.1:18081/", 18081);
            foreach (string route in new[] {
                "http://example.com/v1/completions", "/v1/completions?x=1", "/v1/../admin",
                "/v1/profiles/00000000-0000-4000-8000-000000000002/state", "/health/ready" })
                Assert.Throws<InvalidOperationException>(() => transport.CreateRequest(
                    ReceiptDelivery.ProfileA, "GET", route, null), route);
            Assert.Throws<InvalidOperationException>(() => transport.CreateRequest(Guid.NewGuid(),
                "POST", "/v1/tickets", "{}"));
        }

        [Test]
        public void OnlyTheFourExistingMethodAndRoutePairsCanBeConstructed()
        {
            var transport = new ReceiptHttpTransport("http://127.0.0.1:18081/", 18081);
            using (transport.CreateRequest(ReceiptDelivery.ProfileA, "POST", "/v1/tickets", "{}")) { }
            using (transport.CreateRequest(ReceiptDelivery.ProfileA, "POST", "/v1/completions", "{}")) { }
            using (transport.CreateRequest(ReceiptDelivery.ProfileA, "GET",
                "/v1/receipts/40000000-0000-4000-8000-000000000001", null)) { }
            using (transport.CreateRequest(ReceiptDelivery.ProfileA, "GET",
                "/v1/profiles/00000000-0000-4000-8000-000000000001/state", null)) { }
            Assert.Throws<InvalidOperationException>(() => transport.CreateRequest(ReceiptDelivery.ProfileA,
                "POST", "/v1/profiles/00000000-0000-4000-8000-000000000001/state", "{}"));
            Assert.Throws<InvalidOperationException>(() => transport.CreateRequest(ReceiptDelivery.ProfileA,
                "GET", "/v1/receipts/not-a-guid", null));
        }
    }
}
