#nullable enable
using System;
using System.Text;
using System.Threading.Tasks;
using Dvoroviki.Activity.Client;
using NUnit.Framework;

namespace Dvoroviki.ActivityDelivery.Client.Tests.Editor
{
    public sealed class ActivityDeliveryFlowTests
    {
        private static readonly DateTimeOffset Start =
            new DateTimeOffset(2026, 9, 12, 8, 0, 0, TimeSpan.Zero);

        [Test]
        public async Task OfflineFinishRestartAndPostCommitTimeoutReplayOneImmutableReceipt()
        {
            using var root = new OwnedDeliveryTestRoot();
            var source = new FakeCounterSource();
            var transport = new FakeActivityTransport();
            transport.Starts.Enqueue(Http(201, ActivityTestJson.Lease(SyntheticCarrier.A)));
            transport.Finishes.Enqueue(ActivityTransportReply.Uncertain()); // Server may have committed.
            transport.Finishes.Enqueue(Http(200, ActivityTestJson.Receipt(SyntheticCarrier.A)));
            var measured = new MeasuredActivityStore(root.Measured);
            var delivery = new ActivityDeliveryJournalStore(root.Delivery);
            var flow = new ActivityDeliveryCoordinator(new MeasuredActivityRecorder(source, measured),
                delivery, transport, () => ActivityTestJson.EventId);
            Assert.AreEqual(ActivityDeliveryPhase.Capturing,
                (await flow.BeginAsync(SyntheticCarrier.A, 1, online: true)).Phase);
            Assert.AreEqual(1, source.Starts);
            Assert.AreEqual(1, transport.StartBodies.Count);

            long first = Start.AddMinutes(1).ToUnixTimeMilliseconds();
            long last = Start.AddMinutes(3).ToUnixTimeMilliseconds();
            source.Reads.Enqueue(ActivityTestJson.Sample(100, 1_000_000_000L,
                2_000_000_000L, first));
            source.Reads.Enqueue(ActivityTestJson.Sample(600, 121_000_000_000L,
                122_000_000_000L, last));
            // Same native event, later observation: recorder does not invent a checkpoint.
            source.Reads.Enqueue(ActivityTestJson.Sample(600, 121_000_000_000L,
                123_000_000_000L, last + 1000));
            Assert.AreEqual(CaptureCode.BaselineStored, flow.ReadSensor().Code);
            Assert.AreEqual(CaptureCode.ReadingStored, flow.ReadSensor().Code);
            Assert.AreEqual(ActivityDeliveryPhase.PendingSend, flow.FinishToPending().Phase);
            ActivityDeliveryJournal pending = delivery.Load();
            Assert.That(pending.mapping_note, Does.StartWith("trimmed_unpaid_tail:"));
            Assert.That(pending.source_segment_json, Does.Contain("end_utc_ms\":" + (last + 1000)));
            Assert.That(pending.wire_segment_json, Does.Contain("end_utc_ms\":" + last));
            Assert.AreEqual(2, measured.Load().segments[0].checkpoints.Length);
            string exactPendingBytes = pending.request_base64;
            Assert.AreEqual(0, transport.FinishBodies.Count, "Offline finish must not send.");

            var reopened = new ActivityDeliveryCoordinator(
                new MeasuredActivityRecorder(new FakeCounterSource(),
                    new MeasuredActivityStore(root.Measured)),
                new ActivityDeliveryJournalStore(root.Delivery), transport,
                () => throw new InvalidOperationException("Replay must not create another event."));
            Assert.AreEqual(ActivityDeliveryPhase.PendingSend,
                (await reopened.SyncAsync(online: false)).Phase);
            Assert.AreEqual(ActivityDeliveryPhase.PendingSend,
                (await reopened.SyncAsync(online: true)).Phase);
            Assert.AreEqual(exactPendingBytes, new ActivityDeliveryJournalStore(root.Delivery)
                .Load().request_base64, "Timeout cannot rewrite the pending payload.");
            ActivityDeliveryView acknowledged = await reopened.SyncAsync(online: true);
            Assert.AreEqual(ActivityDeliveryPhase.Acknowledged, acknowledged.Phase);
            Assert.AreEqual(ActivityTestJson.ReceiptId, acknowledged.Receipt!.ReceiptId);
            Assert.AreEqual(50, acknowledged.Receipt.XpDelta);
            Assert.AreEqual(5, acknowledged.Receipt.SparksDelta);
            Assert.AreEqual(2, transport.FinishBodies.Count);
            CollectionAssert.AreEqual(transport.FinishBodies[0], transport.FinishBodies[1]);
            Assert.AreEqual(1, new ActivityDeliveryJournalStore(root.Delivery)
                .Load().accepted_result_count);
            Assert.AreEqual(ActivityDeliveryPhase.Acknowledged,
                (await reopened.SyncAsync(online: true)).Phase);
            Assert.AreEqual(2, transport.FinishBodies.Count, "Acknowledged result never resends.");
        }

        [Test]
        public async Task OfflineCapabilityAndUnknownStartNeverCreateASecondLeaseOrSensorStart()
        {
            using var root = new OwnedDeliveryTestRoot();
            var source = new FakeCounterSource();
            var transport = new FakeActivityTransport();
            var flow = new ActivityDeliveryCoordinator(
                new MeasuredActivityRecorder(source, new MeasuredActivityStore(root.Measured)),
                new ActivityDeliveryJournalStore(root.Delivery), transport);
            ActivityDeliveryView offline = await flow.BeginAsync(SyntheticCarrier.A, 1, online: false);
            Assert.AreEqual("offline_start_forbidden", offline.Blocker);
            source.Capability = CounterAvailability.PermissionRequired;
            ActivityDeliveryView denied = await flow.BeginAsync(SyntheticCarrier.A, 1, online: true);
            Assert.AreEqual("capability_unavailable", denied.Blocker);
            Assert.AreEqual(0, source.Starts);
            Assert.AreEqual(0, transport.StartBodies.Count);

            source.Capability = CounterAvailability.Ready;
            transport.Starts.Enqueue(ActivityTransportReply.Uncertain());
            Assert.AreEqual(ActivityDeliveryPhase.StartUnknown,
                (await flow.BeginAsync(SyntheticCarrier.A, 1, online: true)).Phase);
            Assert.AreEqual(0, source.Starts);
            var reopened = new ActivityDeliveryCoordinator(
                new MeasuredActivityRecorder(new FakeCounterSource(),
                    new MeasuredActivityStore(root.Measured)),
                new ActivityDeliveryJournalStore(root.Delivery), transport);
            Assert.AreEqual("start_outcome_unknown_no_route", reopened.View().Blocker);
            Assert.ThrowsAsync<InvalidOperationException>(async () =>
            { await reopened.BeginAsync(SyntheticCarrier.B, 1, online: true); });
            Assert.AreEqual(1, transport.StartBodies.Count, "No invented start retry route.");
        }

        [Test]
        public async Task ForeignLeaseAndBadReceiptFailClosedWithoutLocalReward()
        {
            using (var wrongRoot = new OwnedDeliveryTestRoot())
            {
                var source = new FakeCounterSource();
                var transport = new FakeActivityTransport();
                transport.Starts.Enqueue(Http(201, ActivityTestJson.Lease(SyntheticCarrier.A,
                    profile: ActivityDeliveryFixtures.ProfileB)));
                var flow = new ActivityDeliveryCoordinator(
                    new MeasuredActivityRecorder(source, new MeasuredActivityStore(wrongRoot.Measured)),
                    new ActivityDeliveryJournalStore(wrongRoot.Delivery), transport);
                Assert.AreEqual(ActivityDeliveryPhase.StartUnknown,
                    (await flow.BeginAsync(SyntheticCarrier.A, 1, online: true)).Phase);
                Assert.AreEqual(0, source.Starts);
            }

            using var root = new OwnedDeliveryTestRoot();
            var sensor = new FakeCounterSource();
            var fake = new FakeActivityTransport();
            fake.Starts.Enqueue(Http(201, ActivityTestJson.Lease(SyntheticCarrier.A)));
            var coordinator = new ActivityDeliveryCoordinator(
                new MeasuredActivityRecorder(sensor, new MeasuredActivityStore(root.Measured)),
                new ActivityDeliveryJournalStore(root.Delivery), fake,
                () => ActivityTestJson.EventId);
            await coordinator.BeginAsync(SyntheticCarrier.A, 1, online: true);
            Assert.ThrowsAsync<InvalidOperationException>(async () =>
            { await coordinator.BeginAsync(SyntheticCarrier.B, 1, online: true); });
            long first = Start.AddMinutes(1).ToUnixTimeMilliseconds();
            long last = Start.AddMinutes(3).ToUnixTimeMilliseconds();
            sensor.Reads.Enqueue(ActivityTestJson.Sample(100, 1_000_000_000L,
                2_000_000_000L, first));
            sensor.Reads.Enqueue(ActivityTestJson.Sample(600, 121_000_000_000L,
                122_000_000_000L, last));
            sensor.Reads.Enqueue(ActivityTestJson.Sample(600, 121_000_000_000L,
                123_000_000_000L, last + 1000));
            coordinator.ReadSensor(); coordinator.ReadSensor(); coordinator.FinishToPending();
            string original = new ActivityDeliveryJournalStore(root.Delivery).Load().request_base64;
            fake.Finishes.Enqueue(Http(200, ActivityTestJson.Receipt(SyntheticCarrier.A,
                eventId: Guid.Parse("00000000-0000-4000-8000-000000009999"))));
            ActivityDeliveryView wrongEvent = await coordinator.SyncAsync(online: true);
            Assert.AreEqual(ActivityDeliveryPhase.PendingSend, wrongEvent.Phase);
            Assert.IsNull(wrongEvent.Receipt);
            fake.Finishes.Enqueue(Http(200, ActivityTestJson.Receipt(SyntheticCarrier.A, xp: -1)));
            Assert.AreEqual(ActivityDeliveryPhase.PendingSend,
                (await coordinator.SyncAsync(online: true)).Phase);
            fake.Finishes.Enqueue(Http(409, Encoding.UTF8.GetBytes("{}")));
            Assert.AreEqual(ActivityDeliveryPhase.TerminalError,
                (await coordinator.SyncAsync(online: true)).Phase);
            ActivityDeliveryJournal terminal = new ActivityDeliveryJournalStore(root.Delivery).Load();
            Assert.AreEqual(original, terminal.request_base64);
            Assert.AreEqual(0, terminal.accepted_result_count);
            Assert.IsNull(coordinator.View().Receipt);
        }

        [Test]
        public async Task ActualMissingBaselineQueuesOnlyZeroPendingReceipt()
        {
            using var root = new OwnedDeliveryTestRoot();
            var sensor = new FakeCounterSource();
            var transport = new FakeActivityTransport();
            transport.Starts.Enqueue(Http(201, ActivityTestJson.Lease(SyntheticCarrier.B)));
            transport.Finishes.Enqueue(Http(200, ActivityTestJson.Receipt(
                SyntheticCarrier.B, xp: 0, sparks: 0, status: "pending_review")));
            var coordinator = new ActivityDeliveryCoordinator(
                new MeasuredActivityRecorder(sensor, new MeasuredActivityStore(root.Measured)),
                new ActivityDeliveryJournalStore(root.Delivery), transport,
                () => ActivityTestJson.EventId);
            Assert.AreEqual(ActivityDeliveryPhase.Capturing,
                (await coordinator.BeginAsync(SyntheticCarrier.B, 1, online: true)).Phase);
            Assert.AreEqual(ActivityDeliveryPhase.PendingSend, coordinator.FinishToPending().Phase);
            ActivityDeliveryJournal pending = new ActivityDeliveryJournalStore(root.Delivery).Load();
            Assert.AreEqual("exact_missing_baseline", pending.mapping_note);
            Assert.That(pending.wire_segment_json, Does.Contain("\"boot_id\":\"\""));
            Assert.That(pending.wire_segment_json, Does.Contain("\"start_utc_ms\":-1"));
            ActivityDeliveryView received = await coordinator.SyncAsync(online: true);
            Assert.AreEqual(ActivityDeliveryPhase.Acknowledged, received.Phase);
            Assert.AreEqual("pending_review", received.Receipt!.Status);
            Assert.AreEqual(0, received.Receipt.XpDelta);
            Assert.AreEqual(0, received.Receipt.AcceptedStepsDelta);
            Assert.AreEqual(1, transport.FinishBodies.Count);
            Assert.AreEqual(1, new ActivityDeliveryJournalStore(root.Delivery)
                .Load().accepted_result_count);
        }

        private static ActivityTransportReply Http(int code, byte[] bytes) =>
            new ActivityTransportReply(ActivityTransportOutcome.Http, code, bytes);
    }
}
