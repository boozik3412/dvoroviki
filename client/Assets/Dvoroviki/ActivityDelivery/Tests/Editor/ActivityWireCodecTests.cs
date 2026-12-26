#nullable enable
using System;
using System.Text;
using Dvoroviki.Activity.Client;
using NUnit.Framework;

namespace Dvoroviki.ActivityDelivery.Client.Tests.Editor
{
    public sealed class ActivityWireCodecTests
    {
        [Test]
        public void RealTransportConstructorAllowsOnlyCapturedLoopbackOrigin()
        {
            Assert.DoesNotThrow(() => new LoopbackActivityTransport(
                "http://127.0.0.1:18123/", 18123));
            Assert.Throws<ArgumentException>(() => new LoopbackActivityTransport(
                "http://example.com:18123/", 18123));
            Assert.Throws<ArgumentException>(() => new LoopbackActivityTransport(
                "http://127.0.0.1:18124/", 18123));
            Assert.Throws<ArgumentException>(() => new LoopbackActivityTransport(
                "http://127.0.0.1:18123/private", 18123));
            Assert.Throws<ArgumentException>(() => new LoopbackActivityTransport(
                "https://127.0.0.1:18123/", 18123));
            Assert.Throws<ArgumentException>(() => new LoopbackActivityTransport(
                "http://127.0.0.1:18080/", 18080));
        }

        [Test]
        public void LeaseIsBoundToExactSyntheticProfileDeviceSquadAndRevision()
        {
            byte[] valid = ActivityTestJson.Lease(SyntheticCarrier.A);
            Assert.IsTrue(ActivityWireCodec.TryLease(valid, SyntheticCarrier.A, 1,
                out ActivityLeaseContext? lease, out string reason), reason);
            Assert.AreEqual(ActivityDeliveryFixtures.ProfileA, lease!.ProfileId);
            Assert.AreEqual(ActivityDeliveryFixtures.Device, lease.DeviceId);
            Assert.AreEqual(2, lease.HeroIds.Length);
            Assert.IsFalse(ActivityWireCodec.TryLease(valid, SyntheticCarrier.B, 1,
                out _, out _));
            Assert.IsFalse(ActivityWireCodec.TryLease(valid, SyntheticCarrier.A, 2,
                out _, out _));
            Assert.IsFalse(ActivityWireCodec.TryLease(ActivityTestJson.Lease(
                SyntheticCarrier.A, profile: ActivityDeliveryFixtures.ProfileB),
                SyntheticCarrier.A, 1, out _, out _));
            Assert.IsFalse(ActivityWireCodec.TryLease(ActivityTestJson.Lease(
                SyntheticCarrier.A, device: Guid.Parse("00000000-0000-4000-8000-000000009998")),
                SyntheticCarrier.A, 1, out _, out _));
            string extra = Encoding.UTF8.GetString(valid).Insert(1, "\"schema_version\":2,");
            Assert.IsFalse(ActivityWireCodec.TryLease(Encoding.UTF8.GetBytes(extra),
                SyntheticCarrier.A, 1, out _, out _),
                "The actual lease response has no schema_version; an invented field is rejected.");
        }

        [Test]
        public void ReceiptRejectsForeignEventNegativeDeltaAndUnknownSchema()
        {
            Assert.IsTrue(ActivityWireCodec.TryLease(ActivityTestJson.Lease(SyntheticCarrier.A),
                SyntheticCarrier.A, 1, out ActivityLeaseContext? lease, out _));
            Assert.IsTrue(ActivityWireCodec.TryReceipt(ActivityTestJson.Receipt(SyntheticCarrier.A),
                lease!, ActivityTestJson.EventId, 500, "2026-09-12",
                out ActivityReceiptView? result,
                out string reason), reason);
            Assert.AreEqual(50, result!.XpDelta);
            Assert.IsFalse(ActivityWireCodec.TryReceipt(ActivityTestJson.Receipt(
                SyntheticCarrier.A, eventId: Guid.Parse("00000000-0000-4000-8000-000000009999")),
                lease!, ActivityTestJson.EventId, 500, "2026-09-12", out _, out _));
            Assert.IsFalse(ActivityWireCodec.TryReceipt(ActivityTestJson.Receipt(
                SyntheticCarrier.A, xp: -1), lease!, ActivityTestJson.EventId, 500,
                "2026-09-12",
                out _, out _));
            Assert.IsFalse(ActivityWireCodec.TryReceipt(ActivityTestJson.Receipt(
                SyntheticCarrier.A), lease!, ActivityTestJson.EventId, 499, "2026-09-12",
                out _, out _), "The server cannot accept more steps than the frozen source.");
            Assert.IsFalse(ActivityWireCodec.TryReceipt(ActivityTestJson.Receipt(
                SyntheticCarrier.A), lease!, ActivityTestJson.EventId, 500, "2026-09-13",
                out _, out _), "A foreign UTC day cannot be acknowledged.");
            string raw = Encoding.UTF8.GetString(ActivityTestJson.Receipt(SyntheticCarrier.A));
            string unknown = raw.Insert(1, "\"schema_version\":2,");
            Assert.IsFalse(ActivityWireCodec.TryReceipt(Encoding.UTF8.GetBytes(unknown),
                lease!, ActivityTestJson.EventId, 500, "2026-09-12", out _, out _));
            string wrongType = raw.Replace("\"xp_delta\":50", "\"xp_delta\":\"50\"");
            Assert.IsFalse(ActivityWireCodec.TryReceipt(Encoding.UTF8.GetBytes(wrongType),
                lease!, ActivityTestJson.EventId, 500, "2026-09-12", out _, out _));
        }

        [Test]
        public void PendingReceiptHasNoPositiveDeltaAndNeverInventsSchemaFields()
        {
            Assert.IsTrue(ActivityWireCodec.TryLease(ActivityTestJson.Lease(SyntheticCarrier.B),
                SyntheticCarrier.B, 1, out ActivityLeaseContext? lease, out _));
            byte[] pending = ActivityTestJson.Receipt(SyntheticCarrier.B,
                xp: 0, sparks: 0, status: "pending_review");
            Assert.IsTrue(ActivityWireCodec.TryReceipt(pending, lease!, ActivityTestJson.EventId,
                0, "2026-09-12", out ActivityReceiptView? receipt, out string reason), reason);
            Assert.AreEqual("pending_review", receipt!.Status);
            Assert.AreEqual(0, receipt.XpDelta);
            byte[] positivePending = ActivityTestJson.Receipt(SyntheticCarrier.B,
                xp: 50, sparks: 5, status: "pending_review");
            Assert.IsFalse(ActivityWireCodec.TryReceipt(positivePending, lease!,
                ActivityTestJson.EventId, 500, "2026-09-12", out _, out _));
        }
    }
}
