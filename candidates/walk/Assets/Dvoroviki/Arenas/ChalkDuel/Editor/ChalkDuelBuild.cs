using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Dvoroviki.ChalkDuel;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;

namespace Dvoroviki.Arenas.ChalkDuel.Editor
{
    public static class ChalkDuelBuild
    {
        public const string ScenePath = "Assets/Dvoroviki/Arenas/ChalkDuel/Scenes/ChalkDuelTechnical.unity";
        public const string PackageIdentifier = "com.dvoroviki.prototype.chalkduel";
        public const string BuildPrefix = "dv-t011";
        private const string ExpectedUnityVersion = "6000.3.24f1";
        private const string ExpectedUnityChangeset = "4e7b9b5b6244";
        private const string ExpectedUrpVersion = "17.3.0";
        private const string ProtectedManifestSha256 = "932feaf9d7c378e26e19609a2dddcc4c8ec42802e25e725134cb3e9cb56acdc4";
        private const string ReviewedX86Warning = "Target Architecture x86-64 (Magic Leap) is deprecated and will be fully removed in a future version of Unity. Support for Magic Leap is now limited.";
        private const string ReviewedManifestWarning = "Library\\Bee\\artifacts\\Android\\Manifest\\IntermediateLauncherManifestDiag.txt: Unity is trying to add element uses-permission#android.permission.INTERNET but it is already declared by the user in Assets/Plugins/Android\\AndroidManifest.xml.";

        public static void BuildAndroid()
        {
            string outputPath = RequireArgument("-dvOutput", true);
            string revision = RequireRevision(RequireArgument("-dvRevision", false));
            string runId = RequireRunId(RequireArgument("-dvRunId", false));
            string lockPath = RequireArgument("-dvLockPath", true);
            string lockHash = RequireSha256(RequireArgument("-dvLockHash", false), "Toolchain lock");
            string buildInfoPath = RequireArgument("-dvBuildInfoPath", true);
            string sourceAttestationPath = RequireArgument("-dvSourceAttestationPath", true);
            string sourceAttestationHash = RequireSha256(RequireArgument("-dvSourceAttestationHash", false), "Source attestation");
            string modelTree = RequireRevision(RequireArgument("-dvModelTree", false));
            string generatedDllSha256 = RequireSha256(RequireArgument("-dvGeneratedDllSha", false), "Generated DLL");
            string repositoryTree = RequireRevision(RequireArgument("-dvRepositoryTree", false));
            string sourceMode = RequireArgument("-dvSourceMode", false);
            if (sourceMode != "git_checkout" && sourceMode != "git_archive") throw new BuildFailedException("Unknown source mode.");
            string archiveSha = sourceMode == "git_archive" ? RequireSha256(RequireArgument("-dvArchiveSha", false), "Archive") : null;
            string evidenceSha = sourceMode == "git_archive" ? RequireSha256(RequireArgument("-dvSourceEvidenceSha", false), "Source evidence") : null;
            string buildProfile = RequireArgument("-dvBuildProfile", false);
            if (buildProfile != "ChalkDuel") throw new BuildFailedException("ChalkDuel build requires the ChalkDuel profile.");
            EnsureFreshOutputPaths(outputPath, buildInfoPath);

            string projectPath = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            ToolchainLock toolchain = ReadAndValidateLock(lockPath, lockHash);
            ValidateProjectConfiguration();

            string modelRoot = Path.Combine(Application.dataPath, "Dvoroviki", "Arenas", "ChalkDuel", "Model");
            string manifestPath = Path.Combine(modelRoot, "ChalkDuel.model-build.json");
            string dllPath = Path.Combine(modelRoot, "ChalkDuel.dll");
            BuildInfo info = CreateBuildInfo(sourceAttestationPath, sourceAttestationHash, revision, projectPath,
                modelTree, generatedDllSha256, manifestPath, dllPath, repositoryTree, archiveSha, evidenceSha, lockHash);

            string buildId = BuildPrefix + "-" + revision.Substring(0, 8) + "-" + runId;
            int versionCode = CreateVersionCode(revision, runId);
            DateTime startedAt = DateTime.UtcNow;
            WithTemporaryPlayerSettings(buildId, versionCode, () =>
            {
                if (!EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android))
                    throw new BuildFailedException("Unable to activate the Android build target.");
                BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = new[] { ScenePath },
                    locationPathName = outputPath,
                    target = BuildTarget.Android,
                    options = BuildOptions.None
                });
                info.state = report.summary.result.ToString();
                info.build_id = buildId;
                info.output_path = outputPath;
                info.apk_sha256 = File.Exists(outputPath) ? Sha256(outputPath) : null;
                info.unity_version = Application.unityVersion;
                info.urp_version = ExpectedUrpVersion;
                info.scripting_backend = PlayerSettings.GetScriptingBackend(NamedBuildTarget.Android).ToString();
                info.target_architectures = PlayerSettings.Android.targetArchitectures.ToString();
                info.min_api = (int)PlayerSettings.Android.minSdkVersion;
                info.target_api = (int)PlayerSettings.Android.targetSdkVersion;
                info.total_errors = report.summary.totalErrors;
                info.total_warnings = report.summary.totalWarnings;
                info.warning_policy = "C-WARN-01";
                info.warning_messages = report.steps.SelectMany(step => step.messages)
                    .Where(message => message.type == LogType.Warning).Select(message => message.content).ToArray();
                info.expected_warnings = info.warning_messages.Count(IsReviewedWarning);
                info.unexpected_warnings = info.warning_messages.Length - info.expected_warnings;
                info.protected_manifest_sha256 = Sha256(Path.Combine(Application.dataPath, "Plugins", "Android", "AndroidManifest.xml"));
                info.aapt2_path = Path.Combine(toolchain.android_build_toolchain.sdk.path, "build-tools",
                    toolchain.android_build_toolchain.sdk.build_tools_version, "aapt2.exe");
                info.apk_badging = File.Exists(outputPath) ? ReadApkBadging(info.aapt2_path, outputPath) : string.Empty;
                info.started_at_utc = startedAt.ToString("O");
                info.finished_at_utc = DateTime.UtcNow.ToString("O");
                WriteBuildInfo(buildInfoPath, info);
                if (report.summary.result != BuildResult.Succeeded)
                    throw new BuildFailedException("ChalkDuel Android build failed: " + report.summary.result);
                ValidateBuildDiagnostics(info.total_errors, info.total_warnings, info.warning_messages,
                    info.apk_badging, info.protected_manifest_sha256, Application.unityVersion,
                    PlayerSettings.Android.targetArchitectures.ToString());
                if (!File.Exists(outputPath))
                    throw new BuildFailedException("Unity reported success but the ChalkDuel APK is missing: " + outputPath);
            });
        }

        private static void WithTemporaryPlayerSettings(string buildId, int versionCode, Action build)
        {
            AssertNoDirtyProjectAssets();
            string settingsPath = Path.Combine(Application.dataPath, "..", "ProjectSettings", "ProjectSettings.asset");
            byte[] originalSerializedSettings = File.ReadAllBytes(settingsPath);
            string originalPackage = PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android);
            string originalVersion = PlayerSettings.bundleVersion;
            int originalVersionCode = PlayerSettings.Android.bundleVersionCode;
            try
            {
                PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, PackageIdentifier);
                PlayerSettings.bundleVersion = buildId;
                PlayerSettings.Android.bundleVersionCode = versionCode;
                build();
            }
            finally
            {
                PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, originalPackage);
                PlayerSettings.bundleVersion = originalVersion;
                PlayerSettings.Android.bundleVersionCode = originalVersionCode;
                // BuildPipeline persists the temporary Android identity. Restore only
                // this owned file, without saving unrelated dirty assets or settings.
                File.WriteAllBytes(settingsPath, originalSerializedSettings);
            }
        }

        public static void ValidateGeneratedModel(
            string manifestPath,
            string dllPath,
            string expectedRevision,
            string expectedModelTree,
            string expectedDllSha256)
        {
            if (!File.Exists(manifestPath) || !File.Exists(dllPath))
                throw new BuildFailedException("ChalkDuel generated model manifest or DLL is missing.");
            ModelBuildManifest manifest = JsonUtility.FromJson<ModelBuildManifest>(File.ReadAllText(manifestPath));
            if (manifest == null || manifest.state != "materialized" ||
                manifest.revision != expectedRevision || manifest.model_tree != expectedModelTree ||
                manifest.dll_sha256 != expectedDllSha256 || manifest.dll_sha256 != Sha256(dllPath) ||
                manifest.rules_version != Game.RulesVersion || manifest.bot_policy_version != TeachingBot.PolicyVersion)
                throw new BuildFailedException("ChalkDuel generated model does not match the requested source contract.");
            if (FileVersionInfo.GetVersionInfo(dllPath).ProductVersion != "1.0.0+" + expectedRevision)
                throw new BuildFailedException("ChalkDuel generated DLL ProductVersion does not match the requested revision.");
        }

        public static void EnsureFreshOutputPaths(string outputPath, string buildInfoPath)
        {
            foreach (string path in new[] { outputPath, buildInfoPath })
                if (File.Exists(path) || Directory.Exists(path))
                    throw new BuildFailedException("ChalkDuel build output must be fresh: " + path);
        }

        private static void ValidateProjectConfiguration()
        {
            if (!File.Exists(ScenePath)) throw new BuildFailedException("ChalkDuel technical scene is missing: " + ScenePath);
            if ((int)PlayerSettings.Android.minSdkVersion != 31 || (int)PlayerSettings.Android.targetSdkVersion != 36 ||
                PlayerSettings.GetScriptingBackend(NamedBuildTarget.Android) != ScriptingImplementation.IL2CPP ||
                PlayerSettings.Android.targetArchitectures != AndroidArchitecture.X86_64)
                throw new BuildFailedException("ChalkDuel Android player settings do not match the locked contract.");
            GraphicsDeviceType[] graphics = PlayerSettings.GetGraphicsAPIs(BuildTarget.Android);
            if (graphics.Length != 1 || graphics[0] != GraphicsDeviceType.OpenGLES3)
                throw new BuildFailedException("ChalkDuel Android graphics API must be OpenGLES3.");
        }

        private static void AssertNoDirtyProjectAssets()
        {
            for (int index = 0; index < UnityEngine.SceneManagement.SceneManager.sceneCount; index++)
            {
                UnityEngine.SceneManagement.Scene scene = UnityEngine.SceneManagement.SceneManager.GetSceneAt(index);
                if (scene.isDirty) throw new BuildFailedException("ChalkDuel build refuses a dirty loaded scene: " + scene.path);
            }
            foreach (UnityEngine.Object asset in Resources.FindObjectsOfTypeAll<UnityEngine.Object>())
            {
                if (asset == null || !EditorUtility.IsPersistent(asset) || !EditorUtility.IsDirty(asset)) continue;
                string path = AssetDatabase.GetAssetPath(asset);
                if (path.StartsWith("Assets/", StringComparison.Ordinal))
                    throw new BuildFailedException("ChalkDuel build refuses a dirty project asset or sub-asset: " + path);
            }
        }

        private static bool IsReviewedWarning(string message)
        {
            return string.Equals(message, ReviewedX86Warning, StringComparison.Ordinal) ||
                string.Equals(message, ReviewedManifestWarning, StringComparison.Ordinal);
        }

        private static void ValidateBuildDiagnostics(int errors, int warningCount, string[] warnings,
            string badging, string manifestHash, string unityVersion, string target)
        {
            if (errors != 0 || warnings == null || warnings.Length != warningCount || warnings.Any(message => !IsReviewedWarning(message)))
                throw new BuildFailedException("ChalkDuel build has errors, unexpected warnings, or a warning-count mismatch.");
            if (unityVersion != ExpectedUnityVersion || target != "X86_64" || manifestHash != ProtectedManifestSha256)
                throw new BuildFailedException("Reviewed warnings require the exact pinned emulator toolchain and unchanged manifest.");
            if (string.IsNullOrEmpty(badging) ||
                !Regex.IsMatch(badging, @"(?m)^package: name='com\.dvoroviki\.prototype\.chalkduel' ") ||
                !Regex.IsMatch(badging, @"(?m)^native-code: 'x86_64'\r?$") ||
                !Regex.IsMatch(badging, @"(?m)^minSdkVersion:'31'\r?$") ||
                !Regex.IsMatch(badging, @"(?m)^targetSdkVersion:'36'\r?$") ||
                Regex.IsMatch(badging, @"(?m)^uses-permission[^\r\n]*name='android\.permission\.INTERNET'"))
                throw new BuildFailedException("Pinned aapt2 must prove the ChalkDuel package, x86_64, API31/36, and absence of INTERNET.");
        }

        private static string ReadApkBadging(string executable, string apk)
        {
            if (!File.Exists(executable)) throw new BuildFailedException("Pinned aapt2 is missing: " + executable);
            var start = new ProcessStartInfo(executable, "dump badging \"" + apk + "\"")
            {
                UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
            };
            using (Process process = Process.Start(start))
            {
                string output = process.StandardOutput.ReadToEnd();
                string error = process.StandardError.ReadToEnd();
                process.WaitForExit();
                if (process.ExitCode != 0) throw new BuildFailedException("Pinned aapt2 failed: " + error);
                return output;
            }
        }

        private static ToolchainLock ReadAndValidateLock(string lockPath, string expectedHash)
        {
            if (!File.Exists(lockPath) || Sha256(lockPath) != expectedHash)
                throw new BuildFailedException("Toolchain lock is missing or its SHA-256 does not match.");
            ToolchainLock toolchain = JsonUtility.FromJson<ToolchainLock>(File.ReadAllText(lockPath));
            if (toolchain == null || toolchain.unity == null || toolchain.unity.editor == null || toolchain.unity.urp == null || toolchain.android_build_toolchain == null ||
                toolchain.unity.editor.version != ExpectedUnityVersion || toolchain.unity.editor.changeset != ExpectedUnityChangeset || toolchain.unity.urp.candidate_version != ExpectedUrpVersion ||
                toolchain.android_build_toolchain.minimum_api != 31 || toolchain.android_build_toolchain.compile_api != 36 || toolchain.android_build_toolchain.internal_target_api != 36 ||
                toolchain.android_build_toolchain.sdk == null || toolchain.android_build_toolchain.sdk.build_tools_version != "36.0.0" ||
                string.IsNullOrWhiteSpace(toolchain.android_build_toolchain.sdk.path))
                throw new BuildFailedException("Toolchain lock does not match the ChalkDuel build contract.");
            return toolchain;
        }

        private static SourceAttestation ValidateSourceAttestation(string path, string expectedHash, string revision, string projectPath, string modelTree, string dllSha)
        {
            if (!File.Exists(path) || Sha256(path) != expectedHash) throw new BuildFailedException("Source attestation is missing or its SHA-256 does not match.");
            SourceAttestation attestation = JsonUtility.FromJson<SourceAttestation>(File.ReadAllText(path));
            if (attestation == null || !attestation.verified || attestation.build_profile != "ChalkDuel" ||
                attestation.revision != revision || attestation.model_tree != modelTree || attestation.generated_dll_sha256 != dllSha ||
                attestation.rules_version != Game.RulesVersion || attestation.bot_policy_version != TeachingBot.PolicyVersion ||
                !SamePath(projectPath, attestation.project_path) ||
                !Regex.IsMatch(attestation.repository_tree ?? string.Empty, "^[0-9a-f]{40}$", RegexOptions.CultureInvariant) ||
                (attestation.verification_mode == "git_archive" &&
                    (!Regex.IsMatch(attestation.source_archive_sha256 ?? string.Empty, "^[0-9a-f]{64}$", RegexOptions.CultureInvariant) ||
                     !Regex.IsMatch(attestation.source_evidence_sha256 ?? string.Empty, "^[0-9a-f]{64}$", RegexOptions.CultureInvariant))) ||
                (attestation.verification_mode != "git_checkout" && attestation.verification_mode != "git_archive"))
                throw new BuildFailedException("Source attestation does not match the ChalkDuel build contract.");
            return attestation;
        }

        private static BuildInfo CreateBuildInfo(string attestationPath, string attestationHash, string revision,
            string projectPath, string modelTree, string dllSha, string manifestPath, string dllPath,
            string repositoryTree, string archiveSha, string evidenceSha, string lockHash)
        {
            RequireRevision(repositoryTree);
            SourceAttestation source = ValidateSourceAttestation(attestationPath, attestationHash, revision, projectPath, modelTree, dllSha);
            ValidateGeneratedModel(manifestPath, dllPath, revision, modelTree, dllSha);
            ModelBuildManifest model = JsonUtility.FromJson<ModelBuildManifest>(File.ReadAllText(manifestPath));
            bool archive = source.verification_mode == "git_archive";
            if (source.repository_tree != repositoryTree || model.repository_tree != repositoryTree ||
                model.source_mode != source.verification_mode)
                throw new BuildFailedException("Source attestation and model repository tree/mode do not match the requested build.");
            if (archive)
            {
                RequireSha256(archiveSha ?? string.Empty, "Archive");
                RequireSha256(evidenceSha ?? string.Empty, "Source evidence");
                if (source.source_archive_sha256 != archiveSha || source.source_evidence_sha256 != evidenceSha ||
                    model.archive_sha256 != archiveSha || model.source_evidence_sha256 != evidenceSha ||
                    source.archive_embedded_commit != revision || source.archive_lock_sha256 != lockHash ||
                    source.supplied_lock_sha256 != lockHash || !File.Exists(source.source_archive_path) ||
                    Sha256(source.source_archive_path) != archiveSha || !File.Exists(source.source_evidence_path) ||
                    Sha256(source.source_evidence_path) != evidenceSha)
                    throw new BuildFailedException("Archive, source evidence, and generated model binding do not match.");
                SourceEvidence evidence = JsonUtility.FromJson<SourceEvidence>(File.ReadAllText(source.source_evidence_path));
                if (evidence == null || evidence.schema_version != 2 || evidence.source_mode != "git_archive" ||
                    evidence.revision != revision || evidence.repository_tree != repositoryTree || evidence.model_tree != modelTree ||
                    evidence.archive_embedded_commit != revision || evidence.archive_sha256 != archiveSha ||
                    evidence.archive_lock_sha256 != lockHash || evidence.supplied_lock_sha256 != lockHash ||
                    !SamePath(evidence.canonical_extraction_root, Path.Combine(projectPath, "..")))
                    throw new BuildFailedException("Archive source evidence does not bind the requested source and extraction root.");
            }
            else if (!string.IsNullOrEmpty(archiveSha) || !string.IsNullOrEmpty(evidenceSha) ||
                !string.IsNullOrEmpty(source.source_archive_sha256) || !string.IsNullOrEmpty(source.source_evidence_sha256) ||
                !string.IsNullOrEmpty(model.archive_sha256) || !string.IsNullOrEmpty(model.source_evidence_sha256))
                throw new BuildFailedException("Checkout binding must not claim archive evidence.");
            return new BuildInfo
            {
                build_profile = "ChalkDuel", revision = revision, repository_tree = repositoryTree,
                model_tree = modelTree, generated_dll_sha256 = dllSha, source_archive_sha256 = archiveSha,
                source_evidence_sha256 = evidenceSha, rules_version = source.rules_version,
                bot_policy_version = source.bot_policy_version, source_verification_mode = source.verification_mode,
                source_attestation_sha256 = attestationHash, lock_sha256 = lockHash
            };
        }

        private static string RequireArgument(string name, bool normalizePath)
        {
            string[] arguments = Environment.GetCommandLineArgs();
            for (int index = 0; index < arguments.Length - 1; index++)
                if (arguments[index] == name) return normalizePath ? Path.GetFullPath(arguments[index + 1]) : arguments[index + 1];
            throw new BuildFailedException("Missing command-line argument: " + name);
        }

        private static string RequireRevision(string value)
        {
            if (!Regex.IsMatch(value, "^[0-9a-f]{40}$", RegexOptions.CultureInvariant)) throw new BuildFailedException("Revision must be a full lowercase Git commit id.");
            return value;
        }

        private static string RequireSha256(string value, string label)
        {
            if (!Regex.IsMatch(value, "^[0-9a-f]{64}$", RegexOptions.CultureInvariant)) throw new BuildFailedException(label + " SHA-256 must be lowercase.");
            return value;
        }

        private static string RequireRunId(string value)
        {
            if (!Regex.IsMatch(value, "^[A-Za-z0-9._-]+$", RegexOptions.CultureInvariant)) throw new BuildFailedException("Run id contains unsupported characters.");
            return value;
        }

        private static bool SamePath(string left, string right)
        {
            return !string.IsNullOrWhiteSpace(left) && !string.IsNullOrWhiteSpace(right) &&
                string.Equals(Path.GetFullPath(left).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                    Path.GetFullPath(right).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar), StringComparison.OrdinalIgnoreCase);
        }

        private static int CreateVersionCode(string revision, string runId)
        {
            unchecked
            {
                uint hash = 2166136261;
                foreach (char character in revision + ":" + runId) { hash ^= character; hash *= 16777619; }
                return (int)(hash % 2000000000) + 1;
            }
        }

        private static string Sha256(string path)
        {
            using (SHA256 sha = SHA256.Create())
            using (FileStream stream = File.OpenRead(path))
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", string.Empty).ToLowerInvariant();
        }

        private static void WriteBuildInfo(string path, BuildInfo info)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, JsonUtility.ToJson(info, true));
        }

        [Serializable] private sealed class ToolchainLock { public UnityLock unity; public AndroidBuildToolchain android_build_toolchain; }
        [Serializable] private sealed class UnityLock { public UnityEditorLock editor; public UrpLock urp; }
        [Serializable] private sealed class UnityEditorLock { public string version; public string changeset; }
        [Serializable] private sealed class UrpLock { public string candidate_version; }
        [Serializable] private sealed class AndroidBuildToolchain { public int minimum_api; public int compile_api; public int internal_target_api; public AndroidSdk sdk; }
        [Serializable] private sealed class AndroidSdk { public string path; public string build_tools_version; }
        [Serializable] private sealed class ModelBuildManifest { public string state; public string revision; public string model_tree; public string dll_sha256; public string rules_version; public string bot_policy_version; public string repository_tree; public string source_mode; public string archive_sha256; public string source_evidence_sha256; }
        [Serializable] private sealed class SourceAttestation { public bool verified; public string verification_mode; public string build_profile; public string revision; public string project_path; public string repository_tree; public string source_archive_sha256; public string source_evidence_sha256; public string model_tree; public string generated_dll_sha256; public string rules_version; public string bot_policy_version; public string source_archive_path; public string source_evidence_path; public string archive_embedded_commit; public string archive_lock_sha256; public string supplied_lock_sha256; }
        [Serializable] private sealed class SourceEvidence { public int schema_version; public string source_mode; public string revision; public string repository_tree; public string model_tree; public string archive_embedded_commit; public string archive_sha256; public string canonical_extraction_root; public string archive_lock_sha256; public string supplied_lock_sha256; }
        [Serializable] private sealed class BuildInfo { public string state; public string build_profile; public string build_id; public string revision; public string repository_tree; public string source_archive_sha256; public string source_evidence_sha256; public string model_tree; public string generated_dll_sha256; public string rules_version; public string bot_policy_version; public string source_verification_mode; public string source_attestation_sha256; public string lock_sha256; public string output_path; public string apk_sha256; public string unity_version; public string urp_version; public string scripting_backend; public string target_architectures; public int min_api; public int target_api; public int total_errors; public int total_warnings; public string warning_policy; public string[] warning_messages; public int expected_warnings; public int unexpected_warnings; public string protected_manifest_sha256; public string aapt2_path; public string apk_badging; public string started_at_utc; public string finished_at_utc; }
    }
}
