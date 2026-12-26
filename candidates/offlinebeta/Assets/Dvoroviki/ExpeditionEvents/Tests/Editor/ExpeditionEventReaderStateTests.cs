#nullable enable
using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;

namespace Dvoroviki.ExpeditionEvents.Client.Tests.Editor
{
    public sealed class ExpeditionEventReaderStateTests
    {
        [Test]
        public void RoundTripRestoresSeparateAandBPageChoiceScrollAndSeenWithoutProgressOrAwards()
        {
            using var root = new OwnedRoot();
            var store = new ExpeditionEventReaderStore(root.Path);
            var session = NewSession();
            session.SetSnapshot(TechnicalEventSlot.A, 5000, true);
            session.Open(3); session.Next(); session.Next(); session.Next(); session.Choose(1);
            session.SetScrollPosition(.25f);
            ExpeditionEventReaderState savedA = store.Save(session.ExportBookmark(TechnicalEventSlot.A));
            session.AcceptPersistedRevision(savedA);
            session.SetSnapshot(TechnicalEventSlot.B, 1500, true);
            session.SelectSlot(TechnicalEventSlot.B); session.Open(1); session.Next();
            ExpeditionEventReaderState savedB = store.Save(session.ExportBookmark(TechnicalEventSlot.B));
            session.AcceptPersistedRevision(savedB);
            Assert.AreEqual(1, savedA.Revision); Assert.AreEqual(1, savedB.Revision);
            Assert.AreNotEqual(store.JournalPath(TechnicalEventSlot.A), store.JournalPath(TechnicalEventSlot.B));

            var reopened = NewSession();
            reopened.SetSnapshot(TechnicalEventSlot.A, 5000, true);
            reopened.SetSnapshot(TechnicalEventSlot.B, 1500, true);
            ExpeditionEventReaderLoad a = store.Load(TechnicalEventSlot.A);
            ExpeditionEventReaderLoad b = store.Load(TechnicalEventSlot.B);
            Assert.IsTrue(a.Found); Assert.IsTrue(b.Found);
            reopened.RestoreBookmark(a.State); reopened.RestoreBookmark(b.State);
            Assert.AreEqual(TechnicalEventPage.Result, reopened.Page);
            Assert.AreEqual("DV-CONTENT002-E5000", reopened.CurrentCard!.SourceId);
            Assert.AreEqual(1, reopened.ReplyIndex);
            Assert.That(reopened.ScrollPosition, Is.EqualTo(.25f).Within(.00001f));
            Assert.IsTrue(reopened.WasSeen(TechnicalEventSlot.A, 3));
            reopened.SelectSlot(TechnicalEventSlot.B);
            Assert.AreEqual(TechnicalEventPage.Panel2, reopened.Page);
            Assert.AreEqual("DV-CONTENT002-E1500", reopened.CurrentCard!.SourceId);
            Assert.IsFalse(reopened.WasSeen(TechnicalEventSlot.B, 3));
            Assert.AreEqual(0, reopened.FindGrants);
            Assert.AreEqual(0, reopened.XpGranted); Assert.AreEqual(0, reopened.SparksGranted);
            foreach (TechnicalEventSlot slot in new[] { TechnicalEventSlot.A, TechnicalEventSlot.B })
            {
                string json = File.ReadAllText(store.JournalPath(slot));
                Assert.That(json, Does.Not.Contain("weighted_progress"));
                Assert.That(json, Does.Not.Contain("confirmed"));
                Assert.That(json, Does.Not.Contain("xp_delta"));
                Assert.That(json, Does.Not.Contain("sparks_delta"));
                Assert.That(json, Does.Not.Contain("story_fragment"));
            }
            bool[] exposed = a.State.Seen;
            exposed[3] = false;
            Assert.IsTrue(a.State.Seen[3]); // Returned state is defensive too.
        }

        [Test]
        public void UnconfirmedSnapshotHoldsBookmarkWithoutUnlockOrRewritingIt()
        {
            using var root = new OwnedRoot();
            var store = new ExpeditionEventReaderStore(root.Path);
            var initial = NewSession();
            initial.SetSnapshot(TechnicalEventSlot.A, 500, true);
            initial.Open(0); initial.Next(); initial.SetScrollPosition(.4f);
            store.Save(initial.ExportBookmark(TechnicalEventSlot.A));
            string path = store.JournalPath(TechnicalEventSlot.A);
            byte[] before = File.ReadAllBytes(path);

            var reopened = NewSession();
            reopened.SetSnapshot(TechnicalEventSlot.A, 5000, false); // Includes pending-review/unknown input.
            reopened.RestoreBookmark(store.Load(TechnicalEventSlot.A).State);
            Assert.AreEqual(TechnicalEventPage.Catalogue, reopened.Page);
            Assert.IsFalse(reopened.CanOpen(0));
            Assert.IsNull(reopened.CurrentCard);
            Assert.AreEqual(0, reopened.FindGrants);
            CollectionAssert.AreEqual(before, File.ReadAllBytes(path));
            Assert.AreEqual(TechnicalEventPage.Panel2,
                reopened.ExportBookmark(TechnicalEventSlot.A).Page); // Held, not destroyed.
            reopened.SetSnapshot(TechnicalEventSlot.A, 500, true);
            Assert.AreEqual(TechnicalEventPage.Panel2, reopened.Page);
            Assert.That(reopened.ScrollPosition, Is.EqualTo(.4f).Within(.00001f));
            CollectionAssert.AreEqual(before, File.ReadAllBytes(path));
        }

        [Test]
        public void CorruptUnknownVersionHashFieldsAndRangesRefuseWithoutRepair()
        {
            using var root = new OwnedRoot();
            var store = new ExpeditionEventReaderStore(root.Path);
            var session = NewSession();
            session.SetSnapshot(TechnicalEventSlot.A, 500, true); session.Open(0);
            store.Save(session.ExportBookmark(TechnicalEventSlot.A));
            string path = store.JournalPath(TechnicalEventSlot.A);
            byte[] good = File.ReadAllBytes(path);
            string json = Encoding.UTF8.GetString(good);
            string[] changes = {
                json.Replace("\"schema_version\":1", "\"schema_version\":2"),
                json.Replace("\"source_version\":\"expedition-events-source-v001\"",
                    "\"source_version\":\"unknown\""),
                json.Replace("EVENT-001", "EVENT-FOREIGN"),
                json.Replace("\"page\":\"Panel1\"", "\"page\":\"Unknown\""),
                Regex.Replace(json, "\"scroll_normalized\":-?[0-9.]+",
                    "\"scroll_normalized\":2"),
                json.Replace("\"reply_index\":-1", "\"reply_index\":7"),
                json.Replace("\"slot\":\"A\"", "\"slot\":\"B\""),
                json.Replace("\"slot\":\"A\"", "\"slot\":\"A\",\"slot\":\"A\""),
                json.Replace("\"source_id\":\"EVENT-001\",", "")
            };
            foreach (string changed in changes)
            {
                Assert.AreNotEqual(json, changed, "Each negative mutation must change actual bytes.");
                byte[] corrupt = Encoding.UTF8.GetBytes(changed);
                File.WriteAllBytes(path, corrupt); // Exact owned test journal only.
                Assert.Throws<InvalidDataException>(() => store.Load(TechnicalEventSlot.A));
                CollectionAssert.AreEqual(corrupt, File.ReadAllBytes(path));
            }
            byte[] invalidUtf8 = { 0xff, 0xfe, 0x00 };
            File.WriteAllBytes(path, invalidUtf8);
            Assert.Throws<InvalidDataException>(() => store.Load(TechnicalEventSlot.A));
            CollectionAssert.AreEqual(invalidUtf8, File.ReadAllBytes(path));
            File.WriteAllBytes(path, good);
            Assert.IsTrue(store.Load(TechnicalEventSlot.A).Found);
        }

        [Test]
        public void FaultAfterFlushPreservesPriorValidBookmarkAndCleansOwnedTemp()
        {
            using var root = new OwnedRoot();
            var store = new ExpeditionEventReaderStore(root.Path);
            var session = NewSession(); session.SetSnapshot(TechnicalEventSlot.A, 500, true);
            session.Open(0);
            ExpeditionEventReaderState first = store.Save(session.ExportBookmark(TechnicalEventSlot.A));
            session.AcceptPersistedRevision(first);
            string path = store.JournalPath(TechnicalEventSlot.A);
            byte[] oldBytes = File.ReadAllBytes(path);
            session.Next();
            var interrupted = new ExpeditionEventReaderStore(root.Path, point =>
            {
                if (point == "AfterFlushBeforePublish") throw new IOException("Owned injected publish stop.");
            });
            Assert.Throws<IOException>(() => interrupted.Save(session.ExportBookmark(TechnicalEventSlot.A)));
            CollectionAssert.AreEqual(oldBytes, File.ReadAllBytes(path));
            Assert.AreEqual(0, Directory.GetFiles(root.Path, "*.tmp").Length);
            ExpeditionEventReaderLoad loaded = store.Load(TechnicalEventSlot.A);
            Assert.IsTrue(loaded.Found);
            Assert.AreEqual(1, loaded.State.Revision);
            Assert.AreEqual(TechnicalEventPage.Panel1, loaded.State.Page);
        }

        [Test]
        public void SixtyFourFurtherSavesRetainOneManagedRecoveryAndPreserveLegacyOtherSlotAndInterruptedBytes()
        {
            using var root = new OwnedRoot();
            var store = new ExpeditionEventReaderStore(root.Path);
            var session = NewSession();
            session.SetSnapshot(TechnicalEventSlot.A, 500, true); session.Open(0);
            ExpeditionEventReaderState first = store.Save(session.ExportBookmark(TechnicalEventSlot.A));
            session.AcceptPersistedRevision(first);
            string aPath = store.JournalPath(TechnicalEventSlot.A);
            byte[] firstA = File.ReadAllBytes(aPath);

            session.SetSnapshot(TechnicalEventSlot.B, 500, true);
            session.SelectSlot(TechnicalEventSlot.B); session.Open(0);
            ExpeditionEventReaderState b = store.Save(session.ExportBookmark(TechnicalEventSlot.B));
            session.AcceptPersistedRevision(b);
            string bPath = store.JournalPath(TechnicalEventSlot.B);
            byte[] firstB = File.ReadAllBytes(bPath);
            session.SelectSlot(TechnicalEventSlot.A);

            session.SetScrollPosition(1f / 65f);
            ExpeditionEventReaderState second = store.Save(session.ExportBookmark(TechnicalEventSlot.A));
            session.AcceptPersistedRevision(second);
            string legacy = aPath + "." + Guid.NewGuid().ToString("N") + ".previous.json";
            File.WriteAllBytes(legacy, firstA); // Valid unmarked pre-existing copy: never prune it.

            for (int step = 2; step <= 64; step++)
            {
                session.SetScrollPosition(step / 65f);
                ExpeditionEventReaderState saved = store.Save(session.ExportBookmark(TechnicalEventSlot.A));
                session.AcceptPersistedRevision(saved);
                Assert.AreEqual(step + 1, saved.Revision, "Each changed position is a real save.");
                Assert.AreEqual(1, Directory.GetFiles(root.Path,
                    Path.GetFileName(aPath) + ".reader-owned-v1-*.previous.json").Length);
                Assert.LessOrEqual(Directory.GetFiles(root.Path,
                    Path.GetFileName(aPath) + ".*.previous.json").Length, 2);
            }
            CollectionAssert.AreEqual(firstA, File.ReadAllBytes(legacy));
            CollectionAssert.AreEqual(firstB, File.ReadAllBytes(bPath));

            var reopenedStore = new ExpeditionEventReaderStore(root.Path);
            ExpeditionEventReaderLoad latest = reopenedStore.Load(TechnicalEventSlot.A);
            Assert.IsTrue(latest.Found); Assert.AreEqual(65, latest.State.Revision);
            var reopened = NewSession();
            reopened.SetSnapshot(TechnicalEventSlot.A, 500, true);
            reopened.SetSnapshot(TechnicalEventSlot.B, 500, true);
            reopened.RestoreBookmark(latest.State);
            reopened.RestoreBookmark(reopenedStore.Load(TechnicalEventSlot.B).State);
            Assert.AreEqual(TechnicalEventPage.Panel1, reopened.Page);
            Assert.That(reopened.ScrollPosition, Is.EqualTo(64f / 65f).Within(.00001f));
            reopened.SelectSlot(TechnicalEventSlot.B);
            Assert.AreEqual(TechnicalEventPage.Panel1, reopened.Page);

            byte[] latestA = File.ReadAllBytes(aPath);
            string managed = Directory.GetFiles(root.Path,
                Path.GetFileName(aPath) + ".reader-owned-v1-*.previous.json")[0];
            byte[] recovery = File.ReadAllBytes(managed);
            session.SetScrollPosition(.99f);
            var interrupted = new ExpeditionEventReaderStore(root.Path, point =>
            {
                if (point == "AfterFlushBeforePublish") throw new IOException("Owned injected save stop.");
            });
            Assert.Throws<IOException>(() => interrupted.Save(session.ExportBookmark(TechnicalEventSlot.A)));
            CollectionAssert.AreEqual(latestA, File.ReadAllBytes(aPath));
            CollectionAssert.AreEqual(recovery, File.ReadAllBytes(managed));
            CollectionAssert.AreEqual(firstA, File.ReadAllBytes(legacy));
            CollectionAssert.AreEqual(firstB, File.ReadAllBytes(bPath));
            Assert.AreEqual(0, Directory.GetFiles(root.Path, "*.tmp").Length);
            Assert.IsTrue(store.Load(TechnicalEventSlot.A).Found);

            string foreign = aPath + ".reader-owned-v1-" + Guid.NewGuid().ToString("N") +
                ".previous.json";
            byte[] foreignBytes = Encoding.UTF8.GetBytes("{\"foreign\":true}");
            File.WriteAllBytes(foreign, foreignBytes);
            Assert.Throws<InvalidDataException>(() => store.Load(TechnicalEventSlot.A));
            Assert.Throws<InvalidDataException>(() => store.Save(session.ExportBookmark(TechnicalEventSlot.A)));
            CollectionAssert.AreEqual(foreignBytes, File.ReadAllBytes(foreign));
            CollectionAssert.AreEqual(latestA, File.ReadAllBytes(aPath));
            CollectionAssert.AreEqual(firstB, File.ReadAllBytes(bPath));

            File.Delete(foreign); // Exact test-created invalid file; next test is legacy capacity.
            File.Delete(managed); // Exact test-created managed copy; 32 valid legacy copies remain.
            for (int i = 0; i < 31; i++)
                File.WriteAllBytes(aPath + "." + Guid.NewGuid().ToString("N") +
                    ".previous.json", recovery);
            Assert.AreEqual(32, Directory.GetFiles(root.Path,
                Path.GetFileName(aPath) + ".*.previous.json").Length);
            Assert.IsTrue(store.Load(TechnicalEventSlot.A).Found);
            Assert.Throws<InvalidDataException>(() => store.Save(session.ExportBookmark(TechnicalEventSlot.A)));
            CollectionAssert.AreEqual(latestA, File.ReadAllBytes(aPath));
            CollectionAssert.AreEqual(firstA, File.ReadAllBytes(legacy));
            CollectionAssert.AreEqual(firstB, File.ReadAllBytes(bPath));
        }

        [Test]
        public void CanonicalRehashedSemanticViolationsRefuseWithoutRepair()
        {
            using var root = new OwnedRoot();
            var store = new ExpeditionEventReaderStore(root.Path);
            var session = NewSession();
            session.SetSnapshot(TechnicalEventSlot.A, 500, true); session.Open(0);
            store.Save(session.ExportBookmark(TechnicalEventSlot.A));
            string path = store.JournalPath(TechnicalEventSlot.A);
            byte[] good = File.ReadAllBytes(path);
            string json = Encoding.UTF8.GetString(good);
            foreach (Action<BookmarkWire> mutate in new Action<BookmarkWire>[] {
                wire => wire.source_id = "EVENT-FOREIGN",
                wire => wire.reply_index = 7,
                wire => wire.scroll_normalized = 2f
            })
            {
                BookmarkWire wire = JsonUtility.FromJson<BookmarkWire>(json);
                Assert.AreEqual(json, JsonUtility.ToJson(wire), "The fixture must mirror canonical field order.");
                mutate(wire);
                wire.state_sha256 = string.Empty;
                byte[] body = Encoding.UTF8.GetBytes(JsonUtility.ToJson(wire));
                using var sha = SHA256.Create();
                wire.state_sha256 = BitConverter.ToString(sha.ComputeHash(body))
                    .Replace("-", "").ToLowerInvariant();
                string invalid = JsonUtility.ToJson(wire);
                Assert.AreEqual(invalid, JsonUtility.ToJson(JsonUtility.FromJson<BookmarkWire>(invalid)));
                Assert.AreNotEqual(json, invalid);
                byte[] invalidBytes = Encoding.UTF8.GetBytes(invalid);
                File.WriteAllBytes(path, invalidBytes);
                Assert.Throws<InvalidDataException>(() => store.Load(TechnicalEventSlot.A));
                CollectionAssert.AreEqual(invalidBytes, File.ReadAllBytes(path));
            }
            File.WriteAllBytes(path, good);
            Assert.IsTrue(store.Load(TechnicalEventSlot.A).Found);
        }

        [Test]
        public void ForeignStaleAndOrphanBackupsAreRejectedWithoutOverwrite()
        {
            using var root = new OwnedRoot();
            var store = new ExpeditionEventReaderStore(root.Path);
            var session = NewSession(); session.SetSnapshot(TechnicalEventSlot.A, 500, true);
            session.Open(0);
            store.Save(session.ExportBookmark(TechnicalEventSlot.A));
            string primary = store.JournalPath(TechnicalEventSlot.A);
            byte[] good = File.ReadAllBytes(primary);
            string backup = primary + "." + Guid.NewGuid().ToString("N") + ".previous.json";
            File.WriteAllBytes(backup, good); // Same revision is stale, not a recovery authority.
            Assert.Throws<InvalidDataException>(() => store.Load(TechnicalEventSlot.A));
            CollectionAssert.AreEqual(good, File.ReadAllBytes(primary));
            CollectionAssert.AreEqual(good, File.ReadAllBytes(backup));
            File.Delete(backup); // Only this test-created exact backup.

            var bSession = NewSession(); bSession.SetSnapshot(TechnicalEventSlot.B, 500, true);
            bSession.SelectSlot(TechnicalEventSlot.B); bSession.Open(0);
            store.Save(bSession.ExportBookmark(TechnicalEventSlot.B));
            byte[] foreign = File.ReadAllBytes(store.JournalPath(TechnicalEventSlot.B));
            File.WriteAllBytes(backup, foreign);
            Assert.Throws<InvalidDataException>(() => store.Load(TechnicalEventSlot.A));
            CollectionAssert.AreEqual(good, File.ReadAllBytes(primary));
            CollectionAssert.AreEqual(foreign, File.ReadAllBytes(backup));
            File.Delete(primary); // Exact owned fault fixture: orphan backup, never automatic recovery.
            Assert.Throws<InvalidDataException>(() => store.Load(TechnicalEventSlot.A));
            CollectionAssert.AreEqual(foreign, File.ReadAllBytes(backup));
        }

        private static ExpeditionEventTechnicalSession NewSession() =>
            new ExpeditionEventTechnicalSession(ExpeditionEventCatalog.LoadPinned());

        [Serializable] private sealed class BookmarkWire
        {
            public int schema_version;
            public long revision;
            public string source_version = string.Empty;
            public string slot = string.Empty;
            public string source_id = string.Empty;
            public string source_sha256 = string.Empty;
            public string page = string.Empty;
            public int reply_index = -1;
            public float scroll_normalized = 1f;
            public bool[] seen = Array.Empty<bool>();
            public string state_sha256 = string.Empty;
        }

        private sealed class OwnedRoot : IDisposable
        {
            private readonly string temporary;
            public OwnedRoot()
            {
                temporary = System.IO.Path.GetFullPath(Application.temporaryCachePath);
                string name = "DV-EVENT-CONSUMER001-" + Guid.NewGuid().ToString("N");
                Path = System.IO.Path.GetFullPath(System.IO.Path.Combine(temporary, name));
                if (!Path.StartsWith(temporary + System.IO.Path.DirectorySeparatorChar,
                        StringComparison.OrdinalIgnoreCase) || Directory.Exists(Path))
                    throw new IOException("Fresh owned event reader root required.");
                Directory.CreateDirectory(Path);
            }
            public string Path { get; }
            public void Dispose()
            {
                if (!Path.StartsWith(temporary + System.IO.Path.DirectorySeparatorChar,
                        StringComparison.OrdinalIgnoreCase) ||
                    !System.IO.Path.GetFileName(Path).StartsWith("DV-EVENT-CONSUMER001-",
                        StringComparison.Ordinal))
                    throw new IOException("Owned event test cleanup escaped its root.");
                DirectoryInfo? cursor = new DirectoryInfo(Path);
                while (cursor != null)
                {
                    if (cursor.Exists && (cursor.Attributes & FileAttributes.ReparsePoint) != 0)
                        throw new IOException("Owned event test cleanup crosses reparse point.");
                    if (string.Equals(cursor.FullName, temporary,
                            StringComparison.OrdinalIgnoreCase)) break;
                    cursor = cursor.Parent;
                }
                if (cursor == null) throw new IOException("Owned event test parent was not found.");
                if (Directory.Exists(Path)) Directory.Delete(Path, true);
            }
        }
    }
}
