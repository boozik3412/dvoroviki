using System;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;
using Dvoroviki.Arenas.ChalkDuel.Editor;

namespace Dvoroviki.Arenas.ChalkDuel.Tests.Editor
{
    public sealed class ChalkDuelBuildContractTests
    {
        [Test]
        public void BuildProfileUsesTheIsolatedChalkDuelSceneAndPackage()
        {
            Assert.That(ChalkDuelBuild.ScenePath,
                Is.EqualTo("Assets/Dvoroviki/Arenas/ChalkDuel/Scenes/ChalkDuelTechnical.unity"));
            Assert.That(ChalkDuelBuild.PackageIdentifier,
                Is.EqualTo("com.dvoroviki.prototype.chalkduel"));
            Assert.That(ChalkDuelBuild.PackageIdentifier,
                Is.Not.EqualTo("com.dvoroviki.prototype"));
            Assert.That(ChalkDuelBuild.BuildPrefix, Is.EqualTo("dv-t011"));
        }

        [Test]
        public void GeneratedModelWithAnotherRevisionIsRejectedBeforeBuild()
        {
            string modelRoot = Path.Combine(Application.dataPath, "Dvoroviki", "Arenas", "ChalkDuel", "Model");
            string dllPath = Path.Combine(modelRoot, "ChalkDuel.dll");
            string manifestPath = Path.Combine(modelRoot, "ChalkDuel.model-build.json");
            Assert.That(File.Exists(dllPath), Is.True, "The materialized model DLL is required for this contract test.");
            Assert.That(File.Exists(manifestPath), Is.True, "The materialized model manifest is required for this contract test.");

            ModelManifest manifest = JsonUtility.FromJson<ModelManifest>(File.ReadAllText(manifestPath));
            string testRoot = Path.Combine(Application.dataPath, "..", "Library", "ChalkDuelBuildContractTests");
            Directory.CreateDirectory(testRoot);
            string invalidManifest = Path.Combine(testRoot, "wrong-revision.json");
            File.WriteAllText(invalidManifest,
                "{\"state\":\"materialized\",\"revision\":\"0000000000000000000000000000000000000000\",\"model_tree\":\"" +
                manifest.model_tree + "\",\"dll_sha256\":\"" + manifest.dll_sha256 + "\",\"rules_version\":\"chalk-duel-0.1.0\",\"bot_policy_version\":\"teaching-bot-0.1.0\"}");

            Assert.Throws<BuildFailedException>(() => ChalkDuelBuild.ValidateGeneratedModel(
                invalidManifest, dllPath, manifest.revision, manifest.model_tree, manifest.dll_sha256));
        }

        [Test]
        public void ExistingBuildOutputIsRejectedWithoutChangingItsBytes()
        {
            string root = Path.Combine(Application.dataPath, "..", "Library", "ChalkDuelBuildContractTests");
            Directory.CreateDirectory(root);
            string output = Path.Combine(root, "existing.apk");
            byte[] sentinel = { 1, 2, 3, 4 };
            File.WriteAllBytes(output, sentinel);

            Assert.Throws<BuildFailedException>(() => ChalkDuelBuild.EnsureFreshOutputPaths(
                output, Path.Combine(root, "fresh.build-info.json")));
            CollectionAssert.AreEqual(sentinel, File.ReadAllBytes(output));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void DirtyMainAndSubAssetsAreRefusedWithoutSavingOrClearingThem(bool subAsset)
        {
            string path = "Assets/DvQ010DirtySentinel-" + Guid.NewGuid().ToString("N") + ".asset";
            BuildAssetSentinel main = ScriptableObject.CreateInstance<BuildAssetSentinel>();
            BuildAssetSentinel child = ScriptableObject.CreateInstance<BuildAssetSentinel>();
            try
            {
                AssetDatabase.CreateAsset(main, path);
                AssetDatabase.AddObjectToAsset(child, main);
                AssetDatabase.SaveAssetIfDirty(main);
                byte[] before = File.ReadAllBytes(path);
                BuildAssetSentinel dirty = subAsset ? child : main;
                dirty.Value = 739;
                EditorUtility.SetDirty(dirty);
                Assert.That(EditorUtility.IsDirty(dirty), Is.True);
                string package = PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android);
                string version = PlayerSettings.bundleVersion;
                int code = PlayerSettings.Android.bundleVersionCode;
                Assert.Throws<BuildFailedException>(() => InvokeBuild("AssertNoDirtyProjectAssets"));
                bool buildStarted = false;
                Assert.Throws<BuildFailedException>(() => InvokeBuild("WithTemporaryPlayerSettings", "must-not-start", 17,
                    (Action)(() => { buildStarted = true; })));
                Assert.That(buildStarted, Is.False, "Dirty preflight allowed build side effects.");
                Assert.That(EditorUtility.IsDirty(dirty), Is.True, "Preflight cleared the user's dirty asset.");
                Assert.That(dirty.Value, Is.EqualTo(739));
                CollectionAssert.AreEqual(before, File.ReadAllBytes(path));
                Assert.That(PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android), Is.EqualTo(package));
                Assert.That(PlayerSettings.bundleVersion, Is.EqualTo(version));
                Assert.That(PlayerSettings.Android.bundleVersionCode, Is.EqualTo(code));
            }
            finally { AssetDatabase.DeleteAsset(path); }
        }

        [Test]
        public void FailedBuildRestoresAllTemporaryPlayerSettings()
        {
            string package = PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android);
            string version = PlayerSettings.bundleVersion;
            int code = PlayerSettings.Android.bundleVersionCode;
            int calls = 0;
            InvalidOperationException expected = new InvalidOperationException("injected build failure");
            Assert.That(Assert.Throws<InvalidOperationException>(() => InvokeBuild("WithTemporaryPlayerSettings",
                "dv-t011-contract-failure", 1739, (Action)(() =>
                {
                    calls++;
                    Assert.That(PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android), Is.EqualTo("com.dvoroviki.prototype.chalkduel"));
                    Assert.That(PlayerSettings.bundleVersion, Is.EqualTo("dv-t011-contract-failure"));
                    Assert.That(PlayerSettings.Android.bundleVersionCode, Is.EqualTo(1739));
                    throw expected;
                }))), Is.SameAs(expected));
            Assert.That(calls, Is.EqualTo(1));
            Assert.That(PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android), Is.EqualTo(package));
            Assert.That(PlayerSettings.bundleVersion, Is.EqualTo(version));
            Assert.That(PlayerSettings.Android.bundleVersionCode, Is.EqualTo(code));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void BuildRestoresSerializedPlayerSettingsAfterBuildSerialization(bool fail)
        {
            string path = Path.Combine(Application.dataPath, "..", "ProjectSettings", "ProjectSettings.asset");
            byte[] original = File.ReadAllBytes(path);
            try
            {
                Action operation = () => InvokeBuild("WithTemporaryPlayerSettings", "dv-t011-disk-contract", 1740,
                    (Action)(() =>
                    {
                        // BuildPipeline saves these temporary values before Android tooling runs.
                        AssetDatabase.SaveAssets();
                        Assert.That(File.ReadAllText(path), Does.Contain("dv-t011-disk-contract"));
                        if (fail) throw new InvalidOperationException("serialized build failure");
                    }));
                if (fail) Assert.Throws<InvalidOperationException>(() => operation());
                else operation();
                CollectionAssert.AreEqual(original, File.ReadAllBytes(path),
                    "Temporary Android identity remained serialized after the build scope ended.");
            }
            finally { File.WriteAllBytes(path, original); }
        }

        [Test]
        public void DirtyPreflightDoesNotLoadAnUnloadedMaterialAsset()
        {
            string path = "Assets/DvQ010UnloadedSentinel-" + Guid.NewGuid().ToString("N") + ".mat";
            Shader shader = Shader.Find("Hidden/InternalErrorShader");
            Assert.That(shader, Is.Not.Null);
            Material sentinel = new Material(shader);
            try
            {
                AssetDatabase.CreateAsset(sentinel, path);
                AssetDatabase.SaveAssetIfDirty(sentinel);
                Resources.UnloadAsset(sentinel);
                sentinel = null;
                Assert.That(AssetDatabase.IsMainAssetAtPathLoaded(path), Is.False, "Fixture asset did not unload.");
                foreach (Material loaded in Resources.FindObjectsOfTypeAll<Material>())
                    Assert.That(AssetDatabase.GetAssetPath(loaded), Is.Not.EqualTo(path));
                byte[] before = File.ReadAllBytes(path);
                InvokeBuild("AssertNoDirtyProjectAssets");
                Assert.That(AssetDatabase.IsMainAssetAtPathLoaded(path), Is.False, "Preflight loaded the sentinel asset.");
                foreach (Material loaded in Resources.FindObjectsOfTypeAll<Material>())
                    Assert.That(AssetDatabase.GetAssetPath(loaded), Is.Not.EqualTo(path), "Preflight activated a previously unloaded persistent asset.");
                CollectionAssert.AreEqual(before, File.ReadAllBytes(path));
            }
            finally { AssetDatabase.DeleteAsset(path); }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void BuildInfoBindsExactCheckoutAndArchiveSourceMetadata(bool archive)
        {
            BindingFixture fixture = NewBindingFixture(archive);
            string infoPath = Path.Combine(fixture.Root, "build-info.json");
            InvokeBuild("WriteBuildInfo", infoPath, CreateBoundInfo(fixture));
            BuildInfoSnapshot info = JsonUtility.FromJson<BuildInfoSnapshot>(File.ReadAllText(infoPath));
            Assert.That(info.build_profile, Is.EqualTo("ChalkDuel"));
            Assert.That(info.revision, Is.EqualTo(fixture.Model.revision));
            Assert.That(info.repository_tree, Is.EqualTo(fixture.Model.repository_tree));
            Assert.That(info.model_tree, Is.EqualTo(fixture.Model.model_tree));
            Assert.That(info.generated_dll_sha256, Is.EqualTo(Hash(fixture.DllPath)));
            Assert.That(info.source_archive_sha256, Is.EqualTo(archive ? fixture.ArchiveHash : string.Empty));
            Assert.That(info.source_evidence_sha256, Is.EqualTo(archive ? fixture.EvidenceHash : string.Empty));
            Assert.That(info.rules_version, Is.EqualTo("chalk-duel-0.1.0"));
            Assert.That(info.bot_policy_version, Is.EqualTo("teaching-bot-0.1.0"));
            Assert.That(info.source_verification_mode, Is.EqualTo(archive ? "git_archive" : "git_checkout"));
        }

        [TestCase("repository-tree")]
        [TestCase("missing-archive-sha")]
        [TestCase("missing-evidence-sha")]
        [TestCase("archive-sha")]
        [TestCase("evidence-sha")]
        [TestCase("evidence-revision")]
        [TestCase("evidence-root")]
        [TestCase("manifest-evidence")]
        [TestCase("manifest-archive")]
        [TestCase("rules-version")]
        [TestCase("bot-version")]
        public void ArchiveBuildInfoRejectsIncompleteOrMismatchedBinding(string mutation)
        {
            BindingFixture fixture = NewBindingFixture(true);
            switch (mutation)
            {
                case "repository-tree": fixture.Attestation.repository_tree = new string('a', 40); break;
                case "missing-archive-sha": fixture.Attestation.source_archive_sha256 = null; break;
                case "missing-evidence-sha": fixture.Attestation.source_evidence_sha256 = null; break;
                case "archive-sha": File.AppendAllText(fixture.Attestation.source_archive_path, "tamper"); break;
                case "evidence-sha": File.AppendAllText(fixture.Attestation.source_evidence_path, " "); break;
                case "evidence-revision":
                case "evidence-root":
                    Evidence evidence = JsonUtility.FromJson<Evidence>(File.ReadAllText(fixture.Attestation.source_evidence_path));
                    if (mutation == "evidence-revision") evidence.revision = new string('a', 40);
                    else evidence.canonical_extraction_root = fixture.Root;
                    File.WriteAllText(fixture.Attestation.source_evidence_path, JsonUtility.ToJson(evidence));
                    fixture.EvidenceHash = Hash(fixture.Attestation.source_evidence_path);
                    fixture.Attestation.source_evidence_sha256 = fixture.EvidenceHash;
                    fixture.Model.source_evidence_sha256 = fixture.EvidenceHash;
                    break;
                case "manifest-evidence": fixture.Model.source_evidence_sha256 = new string('b', 64); break;
                case "manifest-archive": fixture.Model.archive_sha256 = new string('c', 64); break;
                case "rules-version": fixture.Attestation.rules_version = "foreign-rules"; break;
                case "bot-version": fixture.Attestation.bot_policy_version = "foreign-bot"; break;
            }
            SaveBindingFixture(fixture);
            Assert.Throws<BuildFailedException>(() => CreateBoundInfo(fixture));
        }

        [Test]
        public void GeneratedModelRejectsDllShaMismatch()
        {
            BindingFixture fixture = NewBindingFixture(false);
            string corrupt = Path.Combine(fixture.Root, "corrupt.dll");
            File.Copy(fixture.DllPath, corrupt);
            using (FileStream stream = File.Open(corrupt, FileMode.Append)) stream.WriteByte(17);
            Assert.Throws<BuildFailedException>(() => ChalkDuelBuild.ValidateGeneratedModel(fixture.ManifestPath,
                corrupt, fixture.Model.revision, fixture.Model.model_tree, fixture.Model.dll_sha256));
        }

        [Test]
        public void SelfConsistentForeignRevisionDllAndManifestAreRejectedAgainstExpectedRevision()
        {
            BindingFixture fixture = NewBindingFixture(false);
            // This real DLL and its untouched manifest form a self-consistent source candidate A.
            // Requesting a distinct source revision B must reject A even when its internal SHA is valid.
            Assert.That(Hash(fixture.DllPath), Is.EqualTo(fixture.Model.dll_sha256));
            Assert.That(System.Diagnostics.FileVersionInfo.GetVersionInfo(fixture.DllPath).ProductVersion,
                Is.EqualTo("1.0.0+" + fixture.Model.revision));
            const string expectedOtherRevision = "1e81fdedb150738cdddc8f6c48bcfe8194afbe03";
            Assert.That(fixture.Model.revision, Is.Not.EqualTo(expectedOtherRevision));
            Assert.Throws<BuildFailedException>(() => ChalkDuelBuild.ValidateGeneratedModel(fixture.ManifestPath,
                fixture.DllPath, expectedOtherRevision, fixture.Model.model_tree, fixture.Model.dll_sha256));
            Assert.Throws<BuildFailedException>(() => CreateBoundInfo(fixture, expectedOtherRevision));
        }

        [TestCase("x86")]
        [TestCase("manifest")]
        public void LockedEmulatorBuildAcceptsOnlyExactReviewedWarnings(string kind)
        {
            string warning = kind == "x86"
                ? "Target Architecture x86-64 (Magic Leap) is deprecated and will be fully removed in a future version of Unity. Support for Magic Leap is now limited."
                : "Library\\Bee\\artifacts\\Android\\Manifest\\IntermediateLauncherManifestDiag.txt: Unity is trying to add element uses-permission#android.permission.INTERNET but it is already declared by the user in Assets/Plugins/Android\\AndroidManifest.xml.";
            Assert.DoesNotThrow(() => InvokeBuild("ValidateBuildDiagnostics", 0, 1, new[] { warning },
                ValidBadging, "932feaf9d7c378e26e19609a2dddcc4c8ec42802e25e725134cb3e9cb56acdc4",
                "6000.3.24f1", "X86_64"));
        }

        [TestCase("unknown")]
        [TestCase("similar")]
        [TestCase("count")]
        [TestCase("errors")]
        [TestCase("internet")]
        [TestCase("abi")]
        [TestCase("manifest")]
        [TestCase("unity")]
        [TestCase("target")]
        public void ReviewedWarningPolicyRejectsAnyUnprovenBuild(string mutation)
        {
            string warning = "Target Architecture x86-64 (Magic Leap) is deprecated and will be fully removed in a future version of Unity. Support for Magic Leap is now limited.";
            string badging = ValidBadging;
            string manifest = "932feaf9d7c378e26e19609a2dddcc4c8ec42802e25e725134cb3e9cb56acdc4";
            string unity = "6000.3.24f1";
            string target = "X86_64";
            int errors = 0, count = 1;
            switch (mutation)
            {
                case "unknown": warning = "An unreviewed build warning"; break;
                case "similar": warning += " Additional warning."; break;
                case "count": count = 2; break;
                case "errors": errors = 1; break;
                case "internet": badging += "\nuses-permission: name='android.permission.INTERNET'"; break;
                case "abi": badging = badging.Replace("x86_64", "arm64-v8a"); break;
                case "manifest": manifest = new string('a', 64); break;
                case "unity": unity = "6000.3.25f1"; break;
                case "target": target = "ARM64"; break;
            }
            Assert.Throws<BuildFailedException>(() => InvokeBuild("ValidateBuildDiagnostics", errors, count,
                new[] { warning }, badging, manifest, unity, target));
        }

        private const string ValidBadging = "package: name='com.dvoroviki.prototype.chalkduel' versionCode='1'\n" +
            "minSdkVersion:'31'\ntargetSdkVersion:'36'\nnative-code: 'x86_64'\n";

        private static object InvokeBuild(string method, params object[] arguments)
        {
            MethodInfo callable = typeof(ChalkDuelBuild).GetMethod(method, BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(callable, Is.Not.Null, "Missing production build boundary: " + method);
            try { return callable.Invoke(null, arguments); }
            catch (TargetInvocationException exception) { throw exception.InnerException; }
        }

        private static object CreateBoundInfo(BindingFixture fixture, string expectedRevision = null)
        {
            return InvokeBuild("CreateBuildInfo", fixture.AttestationPath, Hash(fixture.AttestationPath),
                expectedRevision ?? fixture.Model.revision, Path.GetFullPath(Path.Combine(Application.dataPath, "..")),
                fixture.Model.model_tree, Hash(fixture.DllPath), fixture.ManifestPath, fixture.DllPath,
                fixture.Model.repository_tree, fixture.ArchiveHash, fixture.EvidenceHash, fixture.LockHash);
        }

        private static BindingFixture NewBindingFixture(bool archive)
        {
            string project = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string source = Path.GetFullPath(Path.Combine(project, ".."));
            string modelRoot = Path.Combine(Application.dataPath, "Dvoroviki/Arenas/ChalkDuel/Model");
            BindingFixture fixture = new BindingFixture
            {
                Root = Path.Combine(project, "Library/ChalkDuelBuildContractTests/" + Guid.NewGuid().ToString("N")),
                DllPath = Path.Combine(modelRoot, "ChalkDuel.dll"),
                Model = JsonUtility.FromJson<ModelManifest>(File.ReadAllText(Path.Combine(modelRoot, "ChalkDuel.model-build.json"))),
                LockHash = Hash(Path.Combine(source, "toolchain-lock.json"))
            };
            Directory.CreateDirectory(fixture.Root);
            fixture.Model.source_mode = archive ? "git_archive" : "git_checkout";
            fixture.ManifestPath = Path.Combine(fixture.Root, "model.json");
            fixture.AttestationPath = Path.Combine(fixture.Root, "attestation.json");
            fixture.Attestation = new Attestation
            {
                verified = true, verification_mode = fixture.Model.source_mode, build_profile = "ChalkDuel",
                revision = fixture.Model.revision, repository_tree = fixture.Model.repository_tree,
                project_path = project, model_tree = fixture.Model.model_tree, generated_dll_sha256 = fixture.Model.dll_sha256,
                rules_version = "chalk-duel-0.1.0", bot_policy_version = "teaching-bot-0.1.0"
            };
            if (archive)
            {
                fixture.Attestation.source_archive_path = Path.Combine(fixture.Root, "archive.fixture");
                fixture.Attestation.source_evidence_path = Path.Combine(fixture.Root, "evidence.json");
                File.WriteAllBytes(fixture.Attestation.source_archive_path, new byte[] { 27, 39, 48 });
                fixture.ArchiveHash = Hash(fixture.Attestation.source_archive_path);
                fixture.Attestation.source_archive_sha256 = fixture.ArchiveHash;
                fixture.Model.archive_sha256 = fixture.ArchiveHash;
                fixture.Attestation.archive_embedded_commit = fixture.Model.revision;
                fixture.Attestation.archive_lock_sha256 = fixture.LockHash;
                fixture.Attestation.supplied_lock_sha256 = fixture.LockHash;
                File.WriteAllText(fixture.Attestation.source_evidence_path, JsonUtility.ToJson(new Evidence
                {
                    schema_version = 2, source_mode = "git_archive", revision = fixture.Model.revision,
                    repository_tree = fixture.Model.repository_tree, model_tree = fixture.Model.model_tree,
                    archive_embedded_commit = fixture.Model.revision, archive_sha256 = fixture.ArchiveHash,
                    canonical_extraction_root = source, archive_lock_sha256 = fixture.LockHash,
                    supplied_lock_sha256 = fixture.LockHash
                }));
                fixture.EvidenceHash = Hash(fixture.Attestation.source_evidence_path);
                fixture.Attestation.source_evidence_sha256 = fixture.EvidenceHash;
                fixture.Model.source_evidence_sha256 = fixture.EvidenceHash;
            }
            SaveBindingFixture(fixture);
            return fixture;
        }

        private static void SaveBindingFixture(BindingFixture fixture)
        {
            File.WriteAllText(fixture.ManifestPath, JsonUtility.ToJson(fixture.Model));
            File.WriteAllText(fixture.AttestationPath, JsonUtility.ToJson(fixture.Attestation));
        }

        private static string Hash(string path)
        {
            using (SHA256 sha = SHA256.Create())
            using (FileStream stream = File.OpenRead(path))
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        }

        private sealed class BindingFixture
        {
            public string Root, DllPath, ManifestPath, AttestationPath, ArchiveHash, EvidenceHash, LockHash;
            public ModelManifest Model;
            public Attestation Attestation;
        }

        [Serializable] private sealed class Attestation
        {
            public bool verified;
            public string verification_mode, build_profile, revision, repository_tree, project_path, model_tree,
                generated_dll_sha256, rules_version, bot_policy_version, source_archive_path, source_archive_sha256,
                source_evidence_path, source_evidence_sha256, archive_embedded_commit, archive_lock_sha256, supplied_lock_sha256;
        }

        [Serializable] private sealed class Evidence
        {
            public int schema_version;
            public string source_mode, revision, repository_tree, model_tree, archive_embedded_commit, archive_sha256,
                canonical_extraction_root, archive_lock_sha256, supplied_lock_sha256;
        }

        [Serializable] private sealed class BuildInfoSnapshot
        {
            public string build_profile, revision, repository_tree, model_tree, generated_dll_sha256, source_archive_sha256,
                source_evidence_sha256, rules_version, bot_policy_version, source_verification_mode;
        }

        [Serializable]
        private sealed class ModelManifest
        {
            public string state;
            public string source_mode;
            public string revision;
            public string repository_tree;
            public string model_tree;
            public string dll_sha256;
            public string rules_version;
            public string bot_policy_version;
            public string source_evidence_sha256;
            public string archive_sha256;
        }
    }

    public sealed class BuildAssetSentinel : ScriptableObject
    {
        public int Value;
    }
}
