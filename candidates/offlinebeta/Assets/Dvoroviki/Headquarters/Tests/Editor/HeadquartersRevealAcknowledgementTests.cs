#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Security;
using System.Text;
using Dvoroviki.Headquarters.Client;
using NUnit.Framework;

namespace Dvoroviki.Headquarters.Tests.Editor
{
    public sealed class HeadquartersRevealAcknowledgementTests
    {
        public enum Fault { Write, PartialWrite, TempRead, PromoteBefore, PromoteAfter, Readback, Unsupported, Security }

        [Test]
        public void ActualSidecarIsDurableIdempotentProfileBoundAndNeverTouchesDomainFiles()
        {
            var fixture = new Fixture(); SyntheticProfile a = fixture.Profiles.Get(SyntheticProfileSlot.A);
            SyntheticProfile b = fixture.Profiles.Get(SyntheticProfileSlot.B);
            HeadquartersSnapshot snapshot = Snapshot(a);
            string domain = Path.Combine(fixture.Root, a.StorageNamespace, "snapshot-v2.json");
            string foreignWriter = Path.Combine(fixture.Root, a.StorageNamespace, "writer.lock");
            string foreignPending = Path.Combine(fixture.Root, a.StorageNamespace, "pending-foreign.json");
            fixture.Files.Data[domain] = new byte[] { 9, 8, 7 };
            fixture.Files.Data[foreignWriter] = new byte[] { 6 };
            fixture.Files.Data[foreignPending] = new byte[] { 5 };
            Assert.AreEqual(RevealAcknowledgementStatus.Missing, fixture.Store.Read(a, snapshot));
            Assert.AreEqual(RevealAcknowledgementWriteStatus.Confirmed, fixture.Store.Confirm(a, snapshot));
            int writes = fixture.Files.Writes;
            var reopened = new HeadquartersRevealAcknowledgementStore(fixture.Root, fixture.Profiles, fixture.Files);
            Assert.AreEqual(RevealAcknowledgementStatus.Confirmed, reopened.Read(a, snapshot));
            Assert.AreEqual(RevealAcknowledgementWriteStatus.Confirmed, reopened.Confirm(a, snapshot));
            Assert.AreEqual(writes, fixture.Files.Writes);
            Assert.AreEqual(RevealAcknowledgementStatus.Missing, reopened.Read(b, Snapshot(b)));
            Assert.AreEqual(RevealAcknowledgementStatus.Orphaned, reopened.Read(a, null));
            Assert.AreEqual(RevealAcknowledgementStatus.Corrupt, reopened.Read(b, snapshot));
            CollectionAssert.AreEqual(new byte[] { 9, 8, 7 }, fixture.Files.Data[domain]);
            CollectionAssert.AreEqual(new byte[] { 6 }, fixture.Files.Data[foreignWriter]);
            CollectionAssert.AreEqual(new byte[] { 5 }, fixture.Files.Data[foreignPending]);
            Assert.AreEqual(1, snapshot.Revision); Assert.AreEqual(HeroBondState.Provisional, snapshot.BondState);
            Assert.AreEqual(0, snapshot.EventLedger.Count);
        }

        [TestCase("unknown")]
        [TestCase("duplicate")]
        [TestCase("schema")]
        [TestCase("type")]
        [TestCase("missing")]
        [TestCase("truncated")]
        [TestCase("foreign")]
        [TestCase("utf8")]
        public void MalformedActualAcknowledgementBytesAreErrorNotFreshOrOverwrite(string mutation)
        {
            var fixture = new Fixture(); var a = fixture.Profiles.Get(SyntheticProfileSlot.A);
            HeadquartersSnapshot snapshot = Snapshot(a);
            Assert.AreEqual(RevealAcknowledgementWriteStatus.Confirmed, fixture.Store.Confirm(a, snapshot));
            string path = fixture.Record(a); string original = Encoding.UTF8.GetString(fixture.Files.Data[path]);
            string changed;
            switch (mutation)
            {
                case "unknown": changed = original.Replace("{", "{\"unknown\":0,"); break;
                case "duplicate": changed = original.Replace("\"schema_version\":1", "\"schema_version\":1,\"schema_version\":1"); break;
                case "schema": changed = original.Replace("\"schema_version\":1", "\"schema_version\":2"); break;
                case "type": changed = original.Replace("\"schema_version\":1", "\"schema_version\":\"1\""); break;
                case "missing": changed = original.Replace("\"schema_version\":1,", ""); break;
                case "foreign": changed = original.Replace("internal-impulse-a", "internal-impulse-b"); break;
                default: changed = original.Substring(0, original.Length - 1); break;
            }
            fixture.Files.Data[path] = mutation == "utf8" ? new byte[] { 0xff, 0xfe } : Encoding.UTF8.GetBytes(changed);
            byte[] damaged = (byte[])fixture.Files.Data[path].Clone(); int writes = fixture.Files.Writes;
            Assert.AreEqual(RevealAcknowledgementStatus.Corrupt, fixture.Store.Read(a, snapshot));
            Assert.AreEqual(RevealAcknowledgementWriteStatus.Failure, fixture.Store.Confirm(a, snapshot));
            Assert.AreEqual(writes, fixture.Files.Writes);
            CollectionAssert.AreEqual(damaged, fixture.Files.Data[path]);
        }

        [TestCase(Fault.Write)]
        [TestCase(Fault.PartialWrite)]
        [TestCase(Fault.TempRead)]
        [TestCase(Fault.PromoteBefore)]
        [TestCase(Fault.PromoteAfter)]
        [TestCase(Fault.Readback)]
        [TestCase(Fault.Unsupported)]
        [TestCase(Fault.Security)]
        public void ActualWriteReadbackAndAtomicFaultsAreReconciledWithoutSilentConfirmation(Fault fault)
        {
            var fixture = new Fixture(); var a = fixture.Profiles.Get(SyntheticProfileSlot.A);
            HeadquartersSnapshot snapshot = Snapshot(a);
            string foreignTemporary = Path.Combine(fixture.Root, a.StorageNamespace, "reveal-ack-v1-tmp-foreign.json");
            fixture.Files.Data[foreignTemporary] = new byte[] { 11 };
            fixture.Files.Failure = fault;
            Assert.AreEqual(RevealAcknowledgementWriteStatus.Failure, fixture.Store.Confirm(a, snapshot));
            CollectionAssert.AreEqual(new byte[] { 11 }, fixture.Files.Data[foreignTemporary]);
            fixture.Files.Failure = null;
            RevealAcknowledgementStatus status = fixture.Store.Read(a, snapshot);
            Assert.AreEqual(fault == Fault.PromoteAfter || fault == Fault.Readback ?
                RevealAcknowledgementStatus.Confirmed : RevealAcknowledgementStatus.Missing, status);
            int beforeRetryWrites = fixture.Files.Writes;
            Assert.AreEqual(RevealAcknowledgementWriteStatus.Confirmed, fixture.Store.Confirm(a, snapshot));
            if (status == RevealAcknowledgementStatus.Confirmed) Assert.AreEqual(beforeRetryWrites, fixture.Files.Writes);
            Assert.AreEqual(RevealAcknowledgementStatus.Confirmed, fixture.Store.Read(a, snapshot));
            Assert.AreEqual(1, snapshot.Revision); Assert.AreEqual(0, snapshot.CareEventCount);
        }

        [Test]
        public void AccessFailureOnReadDoesNotMasqueradeAsMissingAndOversizeIsRejected()
        {
            var fixture = new Fixture(); var a = fixture.Profiles.Get(SyntheticProfileSlot.A);
            fixture.Files.Failure = Fault.Security;
            Assert.AreEqual(RevealAcknowledgementStatus.Failure, fixture.Store.Read(a, Snapshot(a)));
            fixture.Files.Failure = null; fixture.Files.Data[fixture.Record(a)] = new byte[513];
            Assert.AreEqual(RevealAcknowledgementStatus.Failure, fixture.Store.Read(a, Snapshot(a)));
        }

        private sealed class Fixture
        {
            public readonly SyntheticProfileProvider Profiles = new SyntheticProfileProvider();
            public readonly Files Files = new Files();
            public readonly string Root = Path.Combine(Path.GetTempPath(), "DV-UI1-FIX1-ack-" + Guid.NewGuid().ToString("N"));
            public readonly HeadquartersRevealAcknowledgementStore Store;
            public Fixture() { Store = new HeadquartersRevealAcknowledgementStore(Root, Profiles, Files); }
            public string Record(SyntheticProfile profile) => Path.Combine(Root, profile.StorageNamespace,
                HeadquartersRevealAcknowledgementStore.RecordName);
        }

        private sealed class Files : IHeadquartersRevealFiles
        {
            public readonly Dictionary<string, byte[]> Data = new Dictionary<string, byte[]>();
            public Fault? Failure;
            public int Writes;
            private bool failReadback;
            public void EnsureDirectory(string path)
            { if (Failure == Fault.Security) throw new SecurityException("Owned acknowledgement root test"); }
            public IDisposable AcquireWriter(string directory, string lockPath)
            {
                Assert.AreEqual(HeadquartersRevealAcknowledgementStore.LockName, Path.GetFileName(lockPath));
                return new Lease();
            }
            public bool Exists(string path) => Data.ContainsKey(path);
            public byte[] Read(string path, int maximumBytes)
            {
                if (failReadback) { failReadback = false; throw new IOException("Owned lost readback"); }
                byte[] bytes = Data[path];
                if (bytes.Length > maximumBytes) throw new IOException("Size bound");
                if (Failure == Fault.TempRead && Path.GetFileName(path).StartsWith(HeadquartersRevealAcknowledgementStore.TemporaryPrefix))
                    return new byte[] { 1 };
                return (byte[])bytes.Clone();
            }
            public void WriteNewAndFlush(string path, byte[] bytes, out bool created)
            {
                created = false;
                if (Failure == Fault.Write) throw new IOException("Owned pre-create fault");
                if (Data.ContainsKey(path)) throw new IOException("CreateNew collision");
                Data.Add(path, (byte[])bytes.Clone()); created = true; Writes++;
                if (Failure == Fault.PartialWrite) { Data[path] = new byte[] { 1, 2 }; throw new IOException("Owned partial write"); }
            }
            public void PromoteNew(string temporaryPath, string destinationPath)
            {
                if (Failure == Fault.PromoteBefore) throw new IOException("Owned uncertain promotion");
                if (Failure == Fault.Unsupported) throw new NotSupportedException("Owned unavailable atomic operation");
                if (Data.ContainsKey(destinationPath)) throw new IOException("No overwrite");
                Data.Add(destinationPath, Data[temporaryPath]); Data.Remove(temporaryPath);
                if (Failure == Fault.PromoteAfter) throw new IOException("Owned response lost after promotion");
                if (Failure == Fault.Readback) failReadback = true;
            }
            public void DeleteOwnedTemporary(string path)
            {
                Assert.IsTrue(Path.GetFileName(path).StartsWith(HeadquartersRevealAcknowledgementStore.TemporaryPrefix));
                Assert.IsFalse(path.EndsWith("foreign.json", StringComparison.Ordinal));
                Data.Remove(path);
            }
            private sealed class Lease : IDisposable { public void Dispose() { } }
        }

        private static HeadquartersSnapshot Snapshot(SyntheticProfile profile) => new HeadquartersSnapshot(
            HeadquartersSnapshot.CurrentSchemaVersion, profile.ProfileId, profile.Assignment.AssignmentId,
            profile.Assignment.HeroId, HeroArchetype.Impulse, HeroBondState.Provisional, 0, 1, 0, 0,
            Array.Empty<string>(), new NeedState(70, 70, 70), 1,
            new DateTimeOffset(2026, 9, 27, 12, 0, 0, TimeSpan.Zero),
            Array.Empty<PersistedCareEvent>(), Array.Empty<DailyTrustCounter>(), 0, 0,
            new DateTimeOffset(2026, 9, 27, 12, 0, 0, TimeSpan.Zero));
    }
}
