#nullable enable
#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Dvoroviki.Activity.Client;
using Dvoroviki.ActivityDelivery.Client;
using Dvoroviki.Headquarters;
using Dvoroviki.Headquarters.Client;
using Dvoroviki.WalkConsumer.Client.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Dvoroviki.WalkConsumer.Client.Tests.Editor
{
    public sealed class WalkConsumerContractTests
    {
        [OneTimeSetUp]
        public void ReuseExactOwnedDemoScene()
        {
            string root = Path.Combine(Application.dataPath, "Dvoroviki", "WalkConsumer");
            AssertExactSceneAsset(Path.Combine(root, "Scenes.meta"), 172,
                "e04fdc20341a95856b1f7cd701181bc6c5c03340d4d3f178578ecfa377f7f7f8");
            AssertExactSceneAsset(Path.Combine(root, "Scenes", "WalkConsumerDemo.unity"), 6150,
                "55a457cd26fc00ac5ce888385a2c49a99ebd1a14e22ff651e02efd5b86ca019d");
            AssertExactSceneAsset(Path.Combine(root, "Scenes", "WalkConsumerDemo.unity.meta"), 155,
                "d51ded49522553631e2df3deb43beed93aa4ae6c3fac7aaa151843007889dded");
            Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<SceneAsset>(
                WalkConsumerDemoSceneBuilder.DemoScenePath));
        }

        private static void AssertExactSceneAsset(string path, long bytes, string expectedSha)
        {
            Assert.IsTrue(File.Exists(path), "The RUN01-owned scene asset must already exist: " + path);
            Assert.AreEqual(bytes, new FileInfo(path).Length, "The scene asset size drifted: " + path);
            using var stream = File.OpenRead(path);
            using var sha = SHA256.Create();
            string actual = BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "")
                .ToLowerInvariant();
            Assert.AreEqual(expectedSha, actual, "The existing scene asset bytes drifted: " + path);
        }

        [Test]
        public void OpeningNoEffects()
        {
            using var root = new OwnedRoot();
            var source = new WalkFixtureCounterSource();
            var transport = new WalkFixtureTransport();
            WalkConsumerController consumer = Create(root, source, transport, () => true);
            Assert.AreEqual(ActivityDeliveryPhase.Empty, consumer.Snapshot().Phase);
            Assert.IsTrue(consumer.Snapshot().CanStart);
            Assert.AreEqual(0, source.Starts);
            Assert.AreEqual(0, source.PermissionRequests);
            Assert.AreEqual(0, transport.StartCalls);
            Assert.AreEqual("Empty", new ActivityDeliveryJournalStore(root.Delivery).Load().phase);
            Assert.AreEqual(string.Empty, new MeasuredActivityStore(root.Measured).Load().active_segment_id);
        }

        [Test]
        public async Task CapabilityPermissionDeniedAndExplicitReprobe()
        {
            using var root = new OwnedRoot();
            var source = new WalkFixtureCounterSource { Availability = CounterAvailability.PermissionRequired };
            var transport = new WalkFixtureTransport();
            WalkConsumerController consumer = Create(root, source, transport, () => true);
            Assert.IsFalse(consumer.Snapshot().CanStart);
            Assert.AreEqual(CounterAvailability.PermissionRequired, consumer.RequestPermission());
            Assert.AreEqual(1, source.PermissionRequests);
            Assert.AreEqual(ActivityDeliveryPhase.Empty, (await consumer.BeginAsync()).Phase);
            Assert.AreEqual(0, source.Starts);
            Assert.AreEqual(0, transport.StartCalls);
            source.ApprovePermission();
            Assert.AreEqual(CounterAvailability.Ready, consumer.ProbeCapability());
            Assert.IsTrue(consumer.Snapshot().CanStart);
        }

        [Test]
        public async Task OfflineStartGate()
        {
            using var root = new OwnedRoot();
            bool online = false;
            var source = new WalkFixtureCounterSource();
            var transport = new WalkFixtureTransport();
            WalkConsumerController consumer = Create(root, source, transport, () => online);
            WalkConsumerState stopped = await consumer.BeginAsync();
            Assert.AreEqual(ActivityDeliveryPhase.Empty, stopped.Phase);
            Assert.That(stopped.Text, Does.Contain("нужна связь"));
            Assert.AreEqual(0, transport.StartCalls);
            Assert.AreEqual(0, source.Starts);
            Assert.AreEqual("Empty", new ActivityDeliveryJournalStore(root.Delivery).Load().phase);
        }

        [Test]
        public async Task ExplicitStartDurableLeaseAndDoubletapBusy()
        {
            using var root = new OwnedRoot();
            var source = new WalkFixtureCounterSource();
            var transport = new WalkFixtureTransport { HoldStart = true };
            WalkConsumerController consumer = Create(root, source, transport, () => true);
            Task<WalkConsumerState> first = consumer.BeginAsync();
            Assert.IsTrue(consumer.IsBusy);
            Assert.IsTrue(transport.StartIsHeld);
            Assert.ThrowsAsync<InvalidOperationException>(async () => { await consumer.BeginAsync(); });
            Assert.AreEqual(1, transport.StartCalls);
            Assert.AreEqual(0, source.Starts, "No sensor Start before server lease confirmation.");
            transport.ReleaseStart(ActivityDeliveryFixtures.ProfileA);
            WalkConsumerState confirmed = await first;
            Assert.AreEqual(ActivityDeliveryPhase.Capturing, confirmed.Phase);
            Assert.AreEqual(1, transport.StartCalls);
            Assert.AreEqual(1, source.Starts);
            ActivityDeliveryJournal journal = new ActivityDeliveryJournalStore(root.Delivery).Load();
            Assert.AreEqual(WalkFixtureData.LeaseA.ToString("D"), journal.lease_id);
            Assert.AreEqual(WalkFixtureData.EventId.ToString("D"), journal.event_id);
        }

        [Test]
        public async Task UnknownStartReopenHoldNoNewLease()
        {
            using var root = new OwnedRoot();
            var source = new WalkFixtureCounterSource();
            var transport = new WalkFixtureTransport { UnknownStart = true };
            WalkConsumerController first = Create(root, source, transport, () => true);
            Assert.AreEqual(ActivityDeliveryPhase.StartUnknown, (await first.BeginAsync()).Phase);
            Assert.AreEqual(0, source.Starts);
            var reopenedTransport = new WalkFixtureTransport();
            WalkConsumerController reopened = Create(root, new WalkFixtureCounterSource(),
                reopenedTransport, () => true);
            Assert.AreEqual(ActivityDeliveryPhase.StartUnknown, reopened.Snapshot().Phase);
            Assert.IsFalse(reopened.Snapshot().CanStart);
            Assert.ThrowsAsync<InvalidOperationException>(async () => { await reopened.BeginAsync(); });
            Assert.AreEqual(1, transport.StartCalls);
            Assert.AreEqual(0, reopenedTransport.StartCalls);
        }

        [Test]
        public async Task ProfileSwitchCapturePendingGuardAckIsolation()
        {
            using var root = new OwnedRoot();
            var source = new WalkFixtureCounterSource();
            var transport = new WalkFixtureTransport { LoseFirstFinish = false };
            WalkConsumerController consumer = Create(root, source, transport, () => true);
            await consumer.BeginAsync();
            Assert.Throws<InvalidOperationException>(() => consumer.SelectProfile(SyntheticProfileSlot.B));
            Assert.AreEqual(ActivityDeliveryPhase.PendingSend, consumer.FinishToPending().Phase);
            Assert.Throws<InvalidOperationException>(() => consumer.SelectProfile(SyntheticProfileSlot.B));
            Assert.AreEqual(ActivityDeliveryPhase.Acknowledged, (await consumer.SyncAsync()).Phase);
            Assert.AreEqual("pending_review", consumer.Snapshot().Receipt!.Status);
            Assert.AreEqual(0, consumer.Snapshot().Receipt!.XpDelta);
            consumer.SelectProfile(SyntheticProfileSlot.B);
            Assert.IsNull(consumer.Snapshot().Receipt);
            Assert.IsFalse(consumer.Snapshot().CanStart);
            Assert.That(consumer.Snapshot().Text, Does.Contain("другому тестовому профилю"));
            consumer.SelectProfile(SyntheticProfileSlot.A);
            Assert.AreEqual("pending_review", consumer.Snapshot().Receipt!.Status);
            Assert.AreEqual(1, transport.FinishBodies.Count);
        }

        [Test]
        public async Task OfflineFinishReopenUncertainRetrySameBytes()
        {
            using var root = new OwnedRoot();
            bool online = true;
            var source = new WalkFixtureCounterSource();
            var transport = new WalkFixtureTransport();
            WalkConsumerController first = Create(root, source, transport, () => online);
            await first.BeginAsync();
            source.EnqueueMeasuredWalk();
            Assert.AreEqual(CaptureCode.BaselineStored, first.ReadSensor().Code);
            Assert.AreEqual(CaptureCode.ReadingStored, first.ReadSensor().Code);
            online = false;
            Assert.AreEqual(ActivityDeliveryPhase.PendingSend, first.FinishToPending().Phase);
            string saved = new ActivityDeliveryJournalStore(root.Delivery).Load().request_base64;
            Guid eventId = first.Snapshot().EventId;
            Assert.That(first.Snapshot().Text, Does.Contain("Сохранено, ждём связь"));
            Assert.AreEqual(ActivityDeliveryPhase.PendingSend, (await first.SyncAsync()).Phase);
            Assert.AreEqual(0, transport.FinishBodies.Count);
            var reopenedTransport = new WalkFixtureTransport();
            WalkConsumerController reopened = Create(root, new WalkFixtureCounterSource(),
                reopenedTransport, () => true);
            Assert.AreEqual(ActivityDeliveryPhase.PendingSend, reopened.Snapshot().Phase);
            Assert.AreEqual(eventId, reopened.Snapshot().EventId);
            Assert.AreEqual(ActivityDeliveryPhase.PendingSend, (await reopened.SyncAsync()).Phase);
            WalkConsumerState accepted = await reopened.SyncAsync();
            Assert.AreEqual(ActivityDeliveryPhase.Acknowledged, accepted.Phase);
            Assert.AreEqual("pending_review", accepted.Receipt!.Status);
            Assert.AreEqual(0, accepted.Receipt.XpDelta);
            Assert.AreEqual(2, reopenedTransport.FinishBodies.Count);
            Assert.IsTrue(reopenedTransport.SameFinishRequestBytes);
            Assert.AreEqual(saved, new ActivityDeliveryJournalStore(root.Delivery).Load().request_base64);
            Assert.AreEqual(1, new ActivityDeliveryJournalStore(root.Delivery).Load().accepted_result_count);
        }

        [Test]
        public async Task MappingHeldCorruptJournalProjectionNoFalseSuccess()
        {
            using (var heldRoot = new OwnedRoot())
            {
                var source = new WalkFixtureCounterSource();
                var transport = new WalkFixtureTransport();
                WalkConsumerController consumer = Create(heldRoot, source, transport, () => true);
                await consumer.BeginAsync();
                source.Enqueue(new CounterRead(CounterAvailability.PermissionRequired));
                Assert.AreEqual(CaptureCode.Gap, consumer.ReadSensor().Code);
                Assert.AreEqual(ActivityDeliveryPhase.MappingHeld, consumer.Snapshot().Phase);
                Assert.IsNull(consumer.Snapshot().Receipt);
                Assert.AreEqual(0, transport.FinishBodies.Count);
            }
            using var corruptRoot = new OwnedRoot();
            var corruptTransport = new WalkFixtureTransport();
            WalkConsumerController corrupt = Create(corruptRoot,
                new WalkFixtureCounterSource(), corruptTransport, () => true);
            await corrupt.BeginAsync();
            corrupt.FinishToPending();
            string file = new ActivityDeliveryJournalStore(corruptRoot.Delivery).JournalPath;
            File.WriteAllText(file, "{\"corrupt\":true}"); // Only this owned test journal.
            byte[] before = File.ReadAllBytes(file);
            Assert.Throws<InvalidDataException>(() => corrupt.Snapshot());
            CollectionAssert.AreEqual(before, File.ReadAllBytes(file));
            Assert.AreEqual(0, corruptTransport.FinishBodies.Count);
        }

        [Test]
        public async Task AcknowledgedZeroReceiptNoHqRewardOrSecondCycle()
        {
            using var root = new OwnedRoot();
            TextAsset baseline = AssetDatabase.LoadAssetAtPath<TextAsset>(
                HeadquartersB0Composition.BaselineAssetPath);
            Assert.IsNotNull(baseline);
            Assert.IsTrue(HeadquartersB0Composition.TryBuildRules(baseline.bytes,
                out HeadquartersRules? rules, out _));
            var profiles = new SyntheticProfileProvider();
            var codec = new HeadquartersLocalCodec(profiles, rules!);
            string headquarters = root.CreateFreshHeadquartersDirectory();
            var store = new HeadquartersLocalStore(headquarters, profiles, codec);
            SyntheticProfile a = profiles.Get(SyntheticProfileSlot.A);
            var host = new HeadquartersHost(a.ProfileId, store, rules!);
            Assert.IsTrue(host.EnsureArrival(a.Assignment,
                new DateTimeOffset(2026, 5, 15, 12, 0, 0, TimeSpan.Zero)).Succeeded);
            string[] hqPaths = Directory.GetFiles(root.Headquarters, "*", SearchOption.AllDirectories);
            Array.Sort(hqPaths, StringComparer.Ordinal);
            var hqBytes = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            foreach (string path in hqPaths) hqBytes.Add(path, File.ReadAllBytes(path));
            var transport = new WalkFixtureTransport { LoseFirstFinish = false };
            WalkConsumerController consumer = Create(root, new WalkFixtureCounterSource(),
                transport, () => true);
            await consumer.BeginAsync();
            consumer.FinishToPending();
            Assert.AreEqual(ActivityDeliveryPhase.Acknowledged, (await consumer.SyncAsync()).Phase);
            Assert.AreEqual(0, consumer.Snapshot().Receipt!.XpDelta);
            Assert.AreEqual(0, consumer.Snapshot().Receipt!.SparksDelta);
            Assert.IsFalse(consumer.Snapshot().CanStart);
            Assert.ThrowsAsync<InvalidOperationException>(async () => { await consumer.BeginAsync(); });
            Assert.AreEqual(1, transport.StartCalls);
            string[] afterPaths = Directory.GetFiles(root.Headquarters, "*", SearchOption.AllDirectories);
            Array.Sort(afterPaths, StringComparer.Ordinal);
            CollectionAssert.AreEqual(hqPaths, afterPaths);
            foreach (string path in hqPaths) CollectionAssert.AreEqual(hqBytes[path], File.ReadAllBytes(path));
            Assert.AreEqual(0, host.Reload().Snapshot!.TotalXp);
            Assert.AreEqual(0, host.Reload().Snapshot!.WalletSparks);
        }

        private static WalkConsumerController Create(OwnedRoot root,
            WalkFixtureCounterSource source, WalkFixtureTransport transport,
            Func<bool> online) => new WalkConsumerController(
                new MeasuredActivityRecorder(source, new MeasuredActivityStore(root.Measured)),
                new ActivityDeliveryJournalStore(root.Delivery), transport, online, 1,
                () => WalkFixtureData.EventId);

        private sealed class OwnedRoot : IDisposable
        {
            private readonly string parent;
            private readonly string temporary;
            public OwnedRoot()
            {
                temporary = Path.GetFullPath(Application.temporaryCachePath);
                parent = Path.GetFullPath(Path.Combine(temporary,
                    "DV-WALK-CONSUMER001-EDITOR-" + Guid.NewGuid().ToString("N")));
                if (!parent.StartsWith(temporary + Path.DirectorySeparatorChar,
                        StringComparison.OrdinalIgnoreCase) || Directory.Exists(parent))
                    throw new IOException("Fresh owned consumer test root required.");
                Directory.CreateDirectory(parent);
            }
            public string Measured => Path.Combine(parent, "Measured");
            public string Delivery => Path.Combine(parent, ActivityDeliveryJournalStore.DirectoryName);
            public string Headquarters => Path.Combine(parent, "Headquarters");
            public string CreateFreshHeadquartersDirectory()
            {
                string child = Path.GetFullPath(Headquarters);
                if (!string.Equals(Path.GetDirectoryName(child), parent,
                        StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(Path.GetFileName(child), "Headquarters", StringComparison.Ordinal) ||
                    !Directory.Exists(parent) || Directory.Exists(child) || File.Exists(child))
                    throw new IOException("Fresh headquarters child of this owned test root required.");
                DirectoryInfo? cursor = new DirectoryInfo(parent);
                while (cursor != null)
                {
                    if (cursor.Exists && (cursor.Attributes & FileAttributes.ReparsePoint) != 0)
                        throw new IOException("Owned headquarters path crosses a reparse ancestor.");
                    if (string.Equals(cursor.FullName, temporary,
                            StringComparison.OrdinalIgnoreCase)) break;
                    cursor = cursor.Parent;
                }
                if (cursor == null) throw new IOException("Owned headquarters root escaped temporary cache.");
                Directory.CreateDirectory(child);
                return child;
            }
            public void Dispose()
            {
                if (!parent.StartsWith(temporary + Path.DirectorySeparatorChar,
                        StringComparison.OrdinalIgnoreCase) ||
                    !Path.GetFileName(parent).StartsWith("DV-WALK-CONSUMER001-EDITOR-",
                        StringComparison.Ordinal))
                    throw new IOException("Consumer test cleanup escaped its owned root.");
                if (Directory.Exists(parent)) Directory.Delete(parent, true);
            }
        }
    }
}
#endif
