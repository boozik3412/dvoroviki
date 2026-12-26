#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Dvoroviki.Activity.Client;
using NUnit.Framework;

namespace Dvoroviki.ActivityDelivery.Client.Tests.Editor
{
    public sealed class ActivityDeliveryJournalStoreTests
    {
        [Test]
        public void AtomicRevisionAndReopenRetainPrimaryAndPreviousBytes()
        {
            using var root = new OwnedDeliveryTestRoot();
            var store = new ActivityDeliveryJournalStore(root.Delivery);
            ActivityDeliveryJournal first = StartPending();
            store.Save(first);
            string original = File.ReadAllText(store.JournalPath);
            Assert.AreEqual(ActivityDeliveryPhase.StartPending.ToString(),
                new ActivityDeliveryJournalStore(root.Delivery).Load().phase);
            ActivityDeliveryJournal next = store.Load();
            next.revision = 2;
            next.phase = ActivityDeliveryPhase.StartUnknown.ToString();
            next.last_error = "start_outcome_unknown_no_route";
            store.Save(next);
            Assert.AreEqual(2, new ActivityDeliveryJournalStore(root.Delivery).Load().revision);
            string[] backups = Directory.GetFiles(root.Delivery,
                ActivityDeliveryJournalStore.FileName + ".*.previous.json");
            Assert.AreEqual(1, backups.Length);
            Assert.AreEqual(original, File.ReadAllText(backups[0]));
        }

        [Test]
        public void CorruptForeignAndPartialJournalsFailClosedWithoutReplacement()
        {
            using (var root = new OwnedDeliveryTestRoot())
            {
                var store = new ActivityDeliveryJournalStore(root.Delivery);
                ActivityDeliveryJournal foreign = StartPending();
                foreign.profile_id = ActivityDeliveryFixtures.ProfileB.ToString("D");
                Assert.Throws<InvalidDataException>(() => store.Save(foreign));
                Assert.IsFalse(File.Exists(store.JournalPath));
                store.Save(StartPending());
                File.WriteAllText(store.JournalPath, "{broken", new UTF8Encoding(false));
                byte[] corrupt = File.ReadAllBytes(store.JournalPath);
                Assert.Throws<InvalidDataException>(() => new ActivityDeliveryJournalStore(root.Delivery).Load());
                Assert.Throws<InvalidDataException>(() => store.Save(NextUnknown()));
                CollectionAssert.AreEqual(corrupt, File.ReadAllBytes(store.JournalPath));
            }
            using (var root = new OwnedDeliveryTestRoot())
            {
                var store = new ActivityDeliveryJournalStore(root.Delivery);
                store.Save(StartPending());
                string original = File.ReadAllText(store.JournalPath);
                File.WriteAllText(store.JournalPath,
                    original.Replace("\"schema_version\":1", "\"schema_version\":2"),
                    new UTF8Encoding(false));
                Assert.Throws<InvalidDataException>(() => store.Load());
            }
            using (var root = new OwnedDeliveryTestRoot())
            {
                var store = new ActivityDeliveryJournalStore(root.Delivery);
                store.Save(StartPending());
                string temp = Path.Combine(root.Delivery,
                    ActivityDeliveryJournalStore.FileName + "." + Guid.NewGuid().ToString("N") + ".tmp");
                File.WriteAllText(temp, "partial", new UTF8Encoding(false));
                Assert.Throws<InvalidDataException>(() => store.Load());
                Assert.IsTrue(File.Exists(temp), "A partial attempt must remain inspectable.");
            }
        }

        [Test]
        public void OccupiedForeignBackupIsNeverOverwrittenOrDeleted()
        {
            using var root = new OwnedDeliveryTestRoot();
            Guid firstTemp = Guid.Parse("00000000-0000-4000-8000-000000005001");
            Guid backupId = Guid.Parse("00000000-0000-4000-8000-000000005002");
            Guid secondTemp = Guid.Parse("00000000-0000-4000-8000-000000005003");
            var ids = new Queue<Guid>(new[] { firstTemp, backupId, secondTemp });
            var store = new ActivityDeliveryJournalStore(root.Delivery, () => ids.Dequeue());
            store.Save(StartPending());
            string primary = File.ReadAllText(store.JournalPath);
            string foreign = Path.Combine(root.Delivery,
                ActivityDeliveryJournalStore.FileName + "." + backupId.ToString("N") +
                ".previous.json");
            File.WriteAllText(foreign, "foreign preserved", new UTF8Encoding(false));
            Assert.Throws<InvalidDataException>(() => store.Load());
            Assert.Throws<InvalidDataException>(() => store.Save(NextUnknown()));
            Assert.AreEqual("foreign preserved", File.ReadAllText(foreign));
            Assert.AreEqual(primary, File.ReadAllText(store.JournalPath));
            Assert.IsFalse(File.Exists(Path.Combine(root.Delivery,
                ActivityDeliveryJournalStore.FileName + "." + secondTemp.ToString("N") + ".tmp")));
        }

        private static ActivityDeliveryJournal StartPending() => new ActivityDeliveryJournal
        {
            revision = 1,
            phase = ActivityDeliveryPhase.StartPending.ToString(),
            profile_id = ActivityDeliveryFixtures.ProfileA.ToString("D"),
            device_id = ActivityDeliveryFixtures.Device.ToString("D"),
            carrier = SyntheticCarrier.A.ToString(), profile_revision = 1,
            region_id = ActivityDeliveryFixtures.Region,
            start_request_json = Encoding.UTF8.GetString(
                ActivityWireCodec.StartBytes(SyntheticCarrier.A, 1))
        };

        private static ActivityDeliveryJournal NextUnknown()
        {
            ActivityDeliveryJournal next = StartPending();
            next.revision = 2;
            next.phase = ActivityDeliveryPhase.StartUnknown.ToString();
            next.last_error = "start_outcome_unknown_no_route";
            return next;
        }
    }
}
