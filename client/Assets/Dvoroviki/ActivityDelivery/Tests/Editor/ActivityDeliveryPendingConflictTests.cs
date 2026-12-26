#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Dvoroviki.Activity.Client;
using NUnit.Framework;

namespace Dvoroviki.ActivityDelivery.Client.Tests.Editor
{
    /// <summary>One real-journal pending-byte conflict, never an injected HTTP 409.</summary>
    public sealed class ActivityDeliveryPendingConflictTests
    {
        [Test]
        public async Task ChangedPendingPayloadWithSameEventIdFailsBeforeTransportAndPreservesJournal()
        {
            using var root = new OwnedDeliveryTestRoot();
            var source = new FakeCounterSource();
            var transport = new FakeActivityTransport();
            transport.Starts.Enqueue(new ActivityTransportReply(ActivityTransportOutcome.Http,
                201, ActivityTestJson.Lease(SyntheticCarrier.A)));
            var delivery = new ActivityDeliveryJournalStore(root.Delivery);
            var flow = new ActivityDeliveryCoordinator(
                new MeasuredActivityRecorder(source, new MeasuredActivityStore(root.Measured)),
                delivery, transport, () => ActivityTestJson.EventId);
            Assert.AreEqual(ActivityDeliveryPhase.Capturing,
                (await flow.BeginAsync(SyntheticCarrier.A, 1, online: true)).Phase);
            Assert.AreEqual(ActivityDeliveryPhase.PendingSend, flow.FinishToPending().Phase);
            ActivityDeliveryJournal original = delivery.Load();
            Assert.AreEqual(ActivityTestJson.EventId.ToString("D"), original.event_id);
            Assert.AreEqual(0, original.accepted_result_count);
            Assert.AreEqual(0, transport.FinishBodies.Count);
            byte[] originalJournalBytes = File.ReadAllBytes(delivery.JournalPath);
            byte[] originalRequest = Convert.FromBase64String(original.request_base64);
            string originalJson = Encoding.UTF8.GetString(originalRequest);
            string eventField = "\"event_id\":\"" + original.event_id + "\"";
            string oldProfileField = "\"profile_id\":\"" +
                ActivityDeliveryFixtures.ProfileA.ToString("D") + "\"";
            string changedProfileField = "\"profile_id\":\"" +
                ActivityDeliveryFixtures.ProfileB.ToString("D") + "\"";
            Assert.That(originalJson, Does.Contain(eventField));
            Assert.That(originalJson, Does.Contain(oldProfileField));
            Assert.AreEqual(originalJson.IndexOf(oldProfileField, StringComparison.Ordinal),
                originalJson.LastIndexOf(oldProfileField, StringComparison.Ordinal));
            string changedJson = originalJson.Replace(oldProfileField, changedProfileField);
            Assert.That(changedJson, Does.Contain(eventField),
                "The event ID must remain identical while a different payload is saved.");
            byte[] changedRequest = Encoding.UTF8.GetBytes(changedJson);
            Assert.AreEqual(originalRequest.Length, changedRequest.Length);
            Assert.AreNotEqual(Convert.ToBase64String(originalRequest),
                Convert.ToBase64String(changedRequest));

            original.revision = checked(original.revision + 1);
            original.request_base64 = Convert.ToBase64String(changedRequest);
            original.request_sha256 = Hash(changedRequest);
            delivery.Save(original); // Real CAS/atomic publish, with the old primary as backup.
            ActivityDeliveryJournal pending = delivery.Load(); // Integrity validation must pass.
            Assert.AreEqual(ActivityDeliveryPhase.PendingSend.ToString(), pending.phase);
            Assert.AreEqual(ActivityTestJson.EventId.ToString("D"), pending.event_id);
            Assert.AreEqual(Hash(changedRequest), pending.request_sha256);
            Assert.AreNotEqual(Hash(originalRequest), pending.request_sha256);
            Assert.AreEqual(0, pending.accepted_result_count);
            Assert.AreEqual(string.Empty, pending.receipt_json);
            byte[] beforeSync = File.ReadAllBytes(delivery.JournalPath);
            string beforeSyncSha256 = Hash(beforeSync);
            string[] backupPaths = Directory.GetFiles(root.Delivery,
                ActivityDeliveryJournalStore.FileName + ".*.previous.json");
            Array.Sort(backupPaths, StringComparer.Ordinal);
            var backupBytes = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            var backupSha256 = new Dictionary<string, string>(StringComparer.Ordinal);
            bool originalPrimaryBackedUp = false;
            foreach (string path in backupPaths)
            {
                byte[] bytes = File.ReadAllBytes(path);
                backupBytes.Add(path, bytes);
                backupSha256.Add(path, Hash(bytes));
                if (Equal(bytes, originalJournalBytes)) originalPrimaryBackedUp = true;
            }
            Assert.IsTrue(originalPrimaryBackedUp,
                "The original pending journal must remain in an untouched backup.");

            var reopened = new ActivityDeliveryCoordinator(
                new MeasuredActivityRecorder(new FakeCounterSource(),
                    new MeasuredActivityStore(root.Measured)),
                new ActivityDeliveryJournalStore(root.Delivery), transport,
                () => throw new InvalidOperationException("Sync must not create another event."));
            InvalidDataException failure = Assert.ThrowsAsync<InvalidDataException>(async () =>
            { await reopened.SyncAsync(online: true); })!;
            Assert.AreEqual("Pending activity bytes are not reproducible.", failure.Message,
                "The coordinator rebuilt-byte comparison, not journal hash validation, must reject.");
            Assert.AreEqual(0, transport.FinishBodies.Count,
                "No conflicting payload may reach FinishAsync.");
            ActivityDeliveryJournal after = delivery.Load();
            Assert.AreEqual(ActivityDeliveryPhase.PendingSend.ToString(), after.phase);
            Assert.AreEqual(ActivityTestJson.EventId.ToString("D"), after.event_id);
            Assert.AreEqual(pending.request_base64, after.request_base64);
            Assert.AreEqual(pending.request_sha256, after.request_sha256);
            Assert.AreEqual(pending.source_segment_json, after.source_segment_json);
            Assert.AreEqual(pending.wire_segment_json, after.wire_segment_json);
            Assert.AreEqual(0, after.accepted_result_count);
            Assert.AreEqual(string.Empty, after.receipt_json);
            Assert.AreEqual(ActivityDeliveryPhase.PendingSend, reopened.View().Phase);
            Assert.AreEqual(ActivityTestJson.EventId, reopened.View().EventId);
            Assert.IsNull(reopened.View().Receipt);
            byte[] afterSync = File.ReadAllBytes(delivery.JournalPath);
            CollectionAssert.AreEqual(beforeSync, afterSync,
                "Sync refusal must not rewrite the mutated pending primary.");
            Assert.AreEqual(beforeSyncSha256, Hash(afterSync));
            string[] afterBackupPaths = Directory.GetFiles(root.Delivery,
                ActivityDeliveryJournalStore.FileName + ".*.previous.json");
            Array.Sort(afterBackupPaths, StringComparer.Ordinal);
            CollectionAssert.AreEqual(backupPaths, afterBackupPaths);
            foreach (string path in backupPaths)
            {
                byte[] afterBackup = File.ReadAllBytes(path);
                CollectionAssert.AreEqual(backupBytes[path], afterBackup,
                    "Sync refusal must not remove or rewrite a previous journal backup.");
                Assert.AreEqual(backupSha256[path], Hash(afterBackup));
            }
        }

        private static string Hash(byte[] bytes)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "")
                .ToLowerInvariant();
        }

        private static bool Equal(byte[] left, byte[] right)
        {
            if (left.Length != right.Length) return false;
            for (int index = 0; index < left.Length; index++)
                if (left[index] != right[index]) return false;
            return true;
        }
    }
}
