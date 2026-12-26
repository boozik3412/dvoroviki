#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Dvoroviki.Progression;
using NUnit.Framework;
using UnityEngine;

namespace Dvoroviki.Headquarters.Client.Tests.Editor
{
    public sealed class HeadquartersBridgeContractTests
    {
        [Test]
        public void BothPinnedAssembliesHaveTheExpectedIdentityAndDependencyBoundary()
        {
            Assert.That(typeof(HeadquartersHost).Assembly.GetName().Name, Is.EqualTo("Headquarters"));
            Assert.That(typeof(BalanceRules).Assembly.GetName().Name, Is.EqualTo("Progression"));
            Assert.That(typeof(HeadquartersHost).Assembly.GetReferencedAssemblies().Select(item => item.Name),
                Does.Contain("Progression"));
            Assert.That(typeof(HeadquartersHost).Assembly.GetReferencedAssemblies()
                .Any(item => item.Name != null && item.Name.StartsWith("UnityEngine", StringComparison.Ordinal)), Is.False);
            Assert.That(typeof(BalanceRules).Assembly.GetReferencedAssemblies()
                .Any(item => item.Name != null && item.Name.StartsWith("UnityEngine", StringComparison.Ordinal)), Is.False);
        }

        [Test]
        public void MaterializedManifestMatchesAllFourImportedArtifacts()
        {
            string modelRoot = Path.Combine(Application.dataPath, "Dvoroviki", "Headquarters", "Model");
            ModelBuildManifest manifest = JsonUtility.FromJson<ModelBuildManifest>(
                File.ReadAllText(Path.Combine(modelRoot, "Headquarters.model-build.json")));
            Assert.That(manifest, Is.Not.Null);
            Assert.That(manifest.state, Is.EqualTo("source_materialized_editor_not_run"));
            Assert.That(manifest.source.revision, Is.EqualTo("1f5b063709cf14a58f0bab9194985fa1d19d611a"));
            Assert.That(manifest.client_source.revision, Is.EqualTo("56b64b087e66dcb5c0c649298fe66a814dd0d2b1"));
            Assert.That(manifest.artifacts, Has.Length.EqualTo(4));
            foreach (ArtifactPin artifact in manifest.artifacts)
            {
                string path = Path.Combine(modelRoot, Path.GetFileName(artifact.relative_path));
                Assert.That(File.Exists(path), Is.True, artifact.relative_path);
                Assert.That(new FileInfo(path).Length, Is.EqualTo(artifact.size_bytes), artifact.relative_path);
                Assert.That(Sha256(path), Is.EqualTo(artifact.sha256), artifact.relative_path);
            }
            Assert.That(manifest.proof.Unity_Editor_import_compiled, Is.False,
                "The tracked source manifest must not pre-claim this Editor run.");
        }

        [Test]
        public void SyntheticProfilesStayIsolatedAcrossDiskReload()
        {
            string root = CreateOwnedRoot("profiles");
            try
            {
                var profiles = new SyntheticProfileProvider();
                HeadquartersRules rules = Rules();
                var codec = new HeadquartersLocalCodec(profiles, rules);
                SyntheticProfile a = profiles.Get(SyntheticProfileSlot.A);
                SyntheticProfile b = profiles.Get(SyntheticProfileSlot.B);
                var store = new HeadquartersLocalStore(root, profiles, codec);
                var hostA = new HeadquartersHost(a.ProfileId, store, rules);
                var hostB = new HeadquartersHost(b.ProfileId, store, rules);
                Assert.That(hostA.EnsureArrival(a.Assignment, Utc(0)).Succeeded, Is.True);
                Assert.That(hostB.EnsureArrival(b.Assignment, Utc(0)).Succeeded, Is.True);
                HeadquartersResponse cared = hostA.ApplyCare(
                    new CareCommand(new CareEventId("editor-a-feed"), a.ProfileId, a.Assignment.HeroId,
                        CareKind.Feed, Utc(1)), Utc(1));
                Assert.That(cared.Succeeded, Is.True);

                var reopenedA = new HeadquartersHost(a.ProfileId,
                    new HeadquartersLocalStore(root, profiles, codec), rules);
                var reopenedB = new HeadquartersHost(b.ProfileId,
                    new HeadquartersLocalStore(root, profiles, codec), rules);
                Assert.That(reopenedA.Reload().Succeeded, Is.True);
                Assert.That(reopenedB.Reload().Succeeded, Is.True);
                Assert.That(reopenedA.CurrentSnapshot!.Revision, Is.EqualTo(2));
                Assert.That(reopenedB.CurrentSnapshot!.Revision, Is.EqualTo(1));
                Assert.That(reopenedA.CurrentSnapshot.ProfileId, Is.Not.EqualTo(reopenedB.CurrentSnapshot.ProfileId));
                Assert.That(reopenedA.CurrentSnapshot.HeroId, Is.Not.EqualTo(reopenedB.CurrentSnapshot.HeroId));
            }
            finally
            {
                DeleteOwnedRoot(root);
            }
        }

        private static DateTimeOffset Utc(int minute) =>
            new DateTimeOffset(2026, 9, 23, 9, minute, 0, TimeSpan.Zero);

        internal static HeadquartersRules Rules()
        {
            var progression = new BalanceRules("balance-0.1.0", new HeroRules(30, 100, 80),
                new StepRules(new[] { new StepBand(1000, 4) }, 100, 200),
                new StoryRules(new long[] { 20, 10, 5 }, 1, 1, 3), new PuzzleRules(10, 1, 1, 6),
                new LegacyCompetitionRules(0, 0, 0, 0, 0), new LegacyCompetitionRules(0, 0, 0, 0, 0),
                new CareRules(0, 0, 10));
            return new HeadquartersRules(progression, 0, 100, 70, TimeSpan.FromMinutes(10), 1,
                TimeSpan.FromHours(1), 60, 80, 70, 20, 20, 10, 100, 2, 6, new[] { 20, 60, 120 });
        }

        internal static string CreateOwnedRoot(string suffix)
        {
            string root = Path.Combine(Application.temporaryCachePath,
                "dvoroviki-hq-bridge-" + suffix + "-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            return root;
        }

        internal static void DeleteOwnedRoot(string root)
        {
            string full = Path.GetFullPath(root);
            string parent = Path.GetFullPath(Application.temporaryCachePath)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            Assert.That(full.StartsWith(parent, StringComparison.OrdinalIgnoreCase), Is.True);
            foreach (string entry in Directory.EnumerateFileSystemEntries(full, "*", SearchOption.AllDirectories))
                Assert.That((File.GetAttributes(entry) & FileAttributes.ReparsePoint) == 0, Is.True, entry);
            Directory.Delete(full, true);
        }

        private static string Sha256(string path)
        {
            using SHA256 sha = SHA256.Create();
            using FileStream stream = File.OpenRead(path);
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", string.Empty).ToLowerInvariant();
        }

        [Serializable]
        private sealed class ModelBuildManifest
        {
            public string state = string.Empty;
            public SourcePin source = new SourcePin();
            public SourcePin client_source = new SourcePin();
            public ArtifactPin[] artifacts = Array.Empty<ArtifactPin>();
            public Proof proof = new Proof();
        }

        [Serializable]
        private sealed class SourcePin { public string revision = string.Empty; }

        [Serializable]
        private sealed class ArtifactPin
        {
            public string relative_path = string.Empty;
            public long size_bytes;
            public string sha256 = string.Empty;
        }

        [Serializable]
        private sealed class Proof { public bool Unity_Editor_import_compiled; }
    }
}
