#nullable enable
using System;
using System.Collections;
using System.IO;
using Dvoroviki.Progression;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Dvoroviki.Headquarters.Client.Tests.PlayMode
{
    public sealed class HeadquartersBridgeLifecycleTests
    {
        [UnityTest]
        public IEnumerator SaveYieldReloadAndRetryKeepOneCommittedCareEvent()
        {
            string root = CreateOwnedRoot("reload");
            try
            {
                var profiles = new SyntheticProfileProvider();
                HeadquartersRules rules = Rules();
                var codec = new HeadquartersLocalCodec(profiles, rules);
                SyntheticProfile profile = profiles.Get(SyntheticProfileSlot.A);
                var host = new HeadquartersHost(profile.ProfileId,
                    new HeadquartersLocalStore(root, profiles, codec), rules);
                Assert.That(host.EnsureArrival(profile.Assignment, Utc(0)).Succeeded, Is.True);
                var command = new CareCommand(new CareEventId("playmode-retry"), profile.ProfileId,
                    profile.Assignment.HeroId, CareKind.PlayWithHero, Utc(1));
                HeadquartersResponse first = host.ApplyCare(command, Utc(1));
                Assert.That(first.Succeeded, Is.True);
                yield return null;

                var reopened = new HeadquartersHost(profile.ProfileId,
                    new HeadquartersLocalStore(root, profiles, codec), rules);
                Assert.That(reopened.Reload().Succeeded, Is.True);
                HeadquartersResponse retry = reopened.ApplyCare(command, Utc(2));
                Assert.That(retry.Succeeded, Is.True);
                Assert.That(retry.IdempotentReplay, Is.True);
                Assert.That(retry.Changed, Is.False);
                Assert.That(retry.Snapshot!.Revision, Is.EqualTo(2));
                Assert.That(retry.Snapshot.EventLedger, Has.Count.EqualTo(1));
            }
            finally
            {
                DeleteOwnedRoot(root);
            }
        }

        [UnityTest]
        public IEnumerator LostAcknowledgementPublishesNoCueUntilReloadReconciles()
        {
            string root = CreateOwnedRoot("lost-ack");
            try
            {
                var profiles = new SyntheticProfileProvider();
                HeadquartersRules rules = Rules();
                var codec = new HeadquartersLocalCodec(profiles, rules);
                SyntheticProfile profile = profiles.Get(SyntheticProfileSlot.A);
                var faultFiles = new ThrowAfterPromotionFiles();
                var faultStore = new HeadquartersLocalStore(root, profiles, codec, faultFiles);
                var host = new HeadquartersHost(profile.ProfileId, faultStore, rules);
                HeadquartersResponse lost = host.EnsureArrival(profile.Assignment, Utc(0));
                Assert.That(lost.Succeeded, Is.False);
                Assert.That(lost.Snapshot, Is.Null);
                Assert.That(host.CurrentSnapshot, Is.Null);
                Assert.That(faultStore.LastSaveState, Is.EqualTo(LocalSaveState.CompletionUnknown));
                Assert.That(host.EnsureArrival(profile.Assignment, Utc(1)).Failure,
                    Is.EqualTo(HeadquartersFailure.ReloadRequired));
                yield return null;

                var reopened = new HeadquartersHost(profile.ProfileId,
                    new HeadquartersLocalStore(root, profiles, codec), rules);
                Assert.That(reopened.Reload().Succeeded, Is.True);
                HeadquartersResponse retry = reopened.EnsureArrival(profile.Assignment, Utc(1));
                Assert.That(retry.Succeeded, Is.True);
                Assert.That(retry.Changed, Is.False);
                Assert.That(retry.Snapshot!.Revision, Is.EqualTo(1));
            }
            finally
            {
                DeleteOwnedRoot(root);
            }
        }

        private static DateTimeOffset Utc(int minute) =>
            new DateTimeOffset(2026, 9, 23, 9, minute, 0, TimeSpan.Zero);

        private static HeadquartersRules Rules()
        {
            var progression = new BalanceRules("balance-0.1.0", new HeroRules(30, 100, 80),
                new StepRules(new[] { new StepBand(1000, 4) }, 100, 200),
                new StoryRules(new long[] { 20, 10, 5 }, 1, 1, 3), new PuzzleRules(10, 1, 1, 6),
                new LegacyCompetitionRules(0, 0, 0, 0, 0), new LegacyCompetitionRules(0, 0, 0, 0, 0),
                new CareRules(0, 0, 10));
            return new HeadquartersRules(progression, 0, 100, 70, TimeSpan.FromMinutes(10), 1,
                TimeSpan.FromHours(1), 60, 80, 70, 20, 20, 10, 100, 2, 6, new[] { 20, 60, 120 });
        }

        private static string CreateOwnedRoot(string suffix)
        {
            string root = Path.Combine(Application.temporaryCachePath,
                "dvoroviki-hq-bridge-" + suffix + "-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            return root;
        }

        private static void DeleteOwnedRoot(string root)
        {
            string full = Path.GetFullPath(root);
            string parent = Path.GetFullPath(Application.temporaryCachePath)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            Assert.That(full.StartsWith(parent, StringComparison.OrdinalIgnoreCase), Is.True);
            foreach (string entry in Directory.EnumerateFileSystemEntries(full, "*", SearchOption.AllDirectories))
                Assert.That((File.GetAttributes(entry) & FileAttributes.ReparsePoint) == 0, Is.True, entry);
            Directory.Delete(full, true);
        }

        private sealed class ThrowAfterPromotionFiles : IHeadquartersLocalFiles
        {
            private readonly SystemHeadquartersLocalFiles inner = new SystemHeadquartersLocalFiles();
            public void VerifyRoot(string root) => inner.VerifyRoot(root);
            public void EnsureDirectory(string path) => inner.EnsureDirectory(path);
            public IDisposable AcquireWriter(string directory) => inner.AcquireWriter(directory);
            public bool Exists(string path) => inner.Exists(path);
            public bool HasPending(string directory) => inner.HasPending(directory);
            public byte[] Read(string path, int maximumBytes) => inner.Read(path, maximumBytes);
            public void WriteNewAndFlush(string path, byte[] bytes, out bool created) =>
                inner.WriteNewAndFlush(path, bytes, out created);
            public void PromoteNew(string temporaryPath, string destinationPath)
            {
                inner.PromoteNew(temporaryPath, destinationPath);
                throw new IOException("simulated acknowledgement loss after durable promotion");
            }
            public void Replace(string temporaryPath, string destinationPath) =>
                inner.Replace(temporaryPath, destinationPath);
            public void DeleteOwnedTemporary(string path) => inner.DeleteOwnedTemporary(path);
        }
    }
}
