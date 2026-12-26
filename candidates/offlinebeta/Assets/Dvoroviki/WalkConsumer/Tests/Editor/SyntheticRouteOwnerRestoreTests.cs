#nullable enable
#if UNITY_EDITOR
using System;
using System.IO;
using System.Threading.Tasks;
using Dvoroviki.Activity.Client;
using Dvoroviki.ActivityDelivery.Client;
using Dvoroviki.Headquarters.Client;
using NUnit.Framework;
using UnityEngine;

namespace Dvoroviki.WalkConsumer.Client.Tests.Editor
{
    public sealed class SyntheticRouteOwnerRestoreTests
    {
        [TestCase(SyntheticProfileSlot.A)]
        [TestCase(SyntheticProfileSlot.B)]
        public async Task SyntheticRoutePendingOwnerReopensWithoutEffectsAndRetriesExactBytes(SyntheticProfileSlot slot)
        {
            using var root = new OwnedRoot();
            var firstSource = new WalkFixtureCounterSource();
            var firstTransport = new WalkFixtureTransport();
            var first = Create(root, firstSource, firstTransport, () => true);
            first.SelectProfile(slot);
            await first.BeginAsync();
            firstSource.EnqueueMeasuredWalk(); first.ReadSensor(); first.ReadSensor();
            Assert.AreEqual(ActivityDeliveryPhase.PendingSend, first.FinishToPending().Phase);
            var journal = root.Delivery.Load();
            byte[] pending = File.ReadAllBytes(root.Delivery.JournalPath);
            byte[] sensor = File.ReadAllBytes(root.Measured.JournalPath);
            var transport = new WalkFixtureTransport(); var source = new WalkFixtureCounterSource();
            bool online = false;
            var reopened = Create(root, source, transport, () => online);
            Assert.AreEqual(slot, reopened.Slot);
            Assert.AreEqual(first.Snapshot().EventId, reopened.Snapshot().EventId);
            Assert.IsFalse(reopened.CanSwitchProfile()); Assert.IsFalse(reopened.Snapshot().CanSync);
            Assert.Throws<InvalidOperationException>(() => reopened.SelectProfile(slot == SyntheticProfileSlot.A ? SyntheticProfileSlot.B : SyntheticProfileSlot.A));
            await reopened.SyncAsync();
            Assert.AreEqual(0, transport.StartCalls); Assert.AreEqual(0, transport.FinishBodies.Count);
            Assert.AreEqual(0, source.Starts); Assert.AreEqual(0, source.PermissionRequests);
            CollectionAssert.AreEqual(pending, File.ReadAllBytes(root.Delivery.JournalPath));
            CollectionAssert.AreEqual(sensor, File.ReadAllBytes(root.Measured.JournalPath));
            online = true; Assert.IsTrue(reopened.Snapshot().CanSync);
            Assert.AreEqual(ActivityDeliveryPhase.PendingSend, (await reopened.SyncAsync()).Phase);
            var final = await reopened.SyncAsync();
            Assert.AreEqual(ActivityDeliveryPhase.Acknowledged, final.Phase);
            Assert.AreEqual("pending_review", final.Receipt!.Status);
            Assert.AreEqual(0, final.Receipt.XpDelta); Assert.AreEqual(0, final.Receipt.SparksDelta);
            Assert.IsTrue(transport.SameFinishRequestBytes);
            CollectionAssert.AreEqual(Convert.FromBase64String(journal.request_base64), transport.FinishBodies[0]);
            Assert.AreEqual(journal.request_sha256, root.Delivery.Load().request_sha256);
            Assert.AreEqual(journal.event_id, root.Delivery.Load().event_id);
            reopened.SelectProfile(slot == SyntheticProfileSlot.A ? SyntheticProfileSlot.B : SyntheticProfileSlot.A);
            Assert.IsNull(reopened.Snapshot().Receipt, "Foreign profile must not display the first profile receipt.");
            Assert.IsFalse(reopened.Snapshot().CanStart, "No new cycle policy is introduced after acknowledgement.");
        }

        [TestCase(true)]
        [TestCase(false)]
        public async Task SyntheticRouteUnresolvedBRestoresOwnerButNeverUnlocksProfile(bool unknownStart)
        {
            using var root = new OwnedRoot();
            var source = new WalkFixtureCounterSource();
            var transport = new WalkFixtureTransport { UnknownStart = unknownStart };
            var first = Create(root, source, transport, () => true); first.SelectProfile(SyntheticProfileSlot.B);
            await first.BeginAsync();
            byte[] before = File.ReadAllBytes(root.Delivery.JournalPath);
            var newSource = new WalkFixtureCounterSource(); var newTransport = new WalkFixtureTransport();
            var next = Create(root, newSource, newTransport, () => true);
            Assert.AreEqual(SyntheticProfileSlot.B, next.Slot);
            Assert.AreEqual(unknownStart ? ActivityDeliveryPhase.StartUnknown : ActivityDeliveryPhase.Capturing, next.Snapshot().Phase);
            Assert.IsFalse(next.CanSwitchProfile()); Assert.IsFalse(next.Snapshot().CanSync);
            Assert.Throws<InvalidOperationException>(() => next.SelectProfile(SyntheticProfileSlot.A));
            Assert.AreEqual(0, newTransport.StartCalls); Assert.AreEqual(0, newTransport.FinishBodies.Count);
            Assert.AreEqual(0, newSource.Starts); Assert.AreEqual(0, newSource.PermissionRequests);
            CollectionAssert.AreEqual(before, File.ReadAllBytes(root.Delivery.JournalPath));
        }

        [Test]
        public void SyntheticRouteEmptyKeepsDefaultAAndWritesNoJournal()
        {
            using var root = new OwnedRoot();
            var source = new WalkFixtureCounterSource(); var transport = new WalkFixtureTransport();
            var controller = Create(root, source, transport, () => true);
            Assert.AreEqual(SyntheticProfileSlot.A, controller.Slot);
            Assert.AreEqual(ActivityDeliveryPhase.Empty, controller.Snapshot().Phase);
            Assert.IsFalse(File.Exists(root.Delivery.JournalPath)); Assert.IsFalse(File.Exists(root.Measured.JournalPath));
            Assert.AreEqual(0, source.Starts); Assert.AreEqual(0, transport.StartCalls);
        }

        [TestCase("malformed")]
        [TestCase("foreign")]
        public async Task SyntheticRouteCorruptOrForeignOwnerFailsWithoutRewriting(string kind)
        {
            using var root = new OwnedRoot();
            var first = Create(root, new WalkFixtureCounterSource(), new WalkFixtureTransport { UnknownStart = true }, () => true);
            first.SelectProfile(SyntheticProfileSlot.B); await first.BeginAsync();
            string json = File.ReadAllText(root.Delivery.JournalPath);
            File.WriteAllText(root.Delivery.JournalPath, kind == "malformed" ? "{broken" :
                json.Replace(ActivityDeliveryFixtures.ProfileB.ToString("D"), "ffffffff-ffff-4fff-8fff-ffffffffffff"));
            byte[] invalid = File.ReadAllBytes(root.Delivery.JournalPath);
            var source = new WalkFixtureCounterSource(); var transport = new WalkFixtureTransport();
            Assert.Throws<InvalidDataException>(() => Create(root, source, transport, () => true));
            Assert.AreEqual(0, source.Starts); Assert.AreEqual(0, transport.StartCalls);
            CollectionAssert.AreEqual(invalid, File.ReadAllBytes(root.Delivery.JournalPath));
        }

        [Test]
        public async Task SyntheticRouteTerminalErrorRetainsPendingBytesAndOwnerOnReopen()
        {
            using var root = new OwnedRoot();
            var denied = new DeniedFinish();
            var first = Create(root, new WalkFixtureCounterSource(), denied, () => true);
            first.SelectProfile(SyntheticProfileSlot.B); await first.BeginAsync();
            first.FinishToPending(); // Real MissingBaseline, no positive synthetic sample.
            var pending = root.Delivery.Load();
            Assert.AreEqual(ActivityDeliveryPhase.TerminalError, (await first.SyncAsync()).Phase);
            var next = Create(root, new WalkFixtureCounterSource(), new WalkFixtureTransport(), () => true);
            Assert.AreEqual(SyntheticProfileSlot.B, next.Slot); Assert.IsFalse(next.CanSwitchProfile());
            Assert.IsFalse(next.Snapshot().CanSync); Assert.IsNull(next.Snapshot().Receipt);
            Assert.AreEqual(pending.request_base64, root.Delivery.Load().request_base64);
            Assert.AreEqual(pending.request_sha256, root.Delivery.Load().request_sha256);
        }

        private static WalkConsumerController Create(OwnedRoot root, WalkFixtureCounterSource source,
            IActivityDeliveryTransport transport, Func<bool> online) => new WalkConsumerController(
                new MeasuredActivityRecorder(source, root.Measured), root.Delivery, transport, online, 1, () => WalkFixtureData.EventId);

        private sealed class DeniedFinish : IActivityDeliveryTransport
        {
            private readonly WalkFixtureTransport fixture = new WalkFixtureTransport();
            public Task<ActivityTransportReply> StartAsync(Guid profile, byte[] bytes) => fixture.StartAsync(profile, bytes);
            public Task<ActivityTransportReply> FinishAsync(Guid profile, Guid lease, byte[] bytes) =>
                Task.FromResult(new ActivityTransportReply(ActivityTransportOutcome.Http, 403, Array.Empty<byte>()));
        }
        private sealed class OwnedRoot : IDisposable
        {
            private readonly string path = WalkConsumerDemoRoot.ValidateOwnedRoot(Path.Combine(Application.temporaryCachePath,
                "DV-WALK-CONSUMER001-" + Guid.NewGuid().ToString("N")));
            public MeasuredActivityStore Measured => new MeasuredActivityStore(Path.Combine(path, "Measured"));
            public ActivityDeliveryJournalStore Delivery => new ActivityDeliveryJournalStore(Path.Combine(path, ActivityDeliveryJournalStore.DirectoryName));
            public void Dispose()
            {
                if (WalkConsumerDemoRoot.ValidateOwnedRoot(path) != path) throw new IOException("Fixture cleanup escaped its nonce.");
                if (Directory.Exists(path)) Directory.Delete(path, true);
            }
        }
    }
}
#endif
