using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Dvoroviki;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Dvoroviki.Editor
{
    public static class SmokeBuild
    {
        public const string ScenePath = "Assets/Dvoroviki/Scenes/Bootstrap.unity";
        public const string PipelineAssetPath = "Assets/Dvoroviki/Settings/DvorovikiURP.asset";
        public const string RendererAssetPath = "Assets/Dvoroviki/Settings/DvorovikiRenderer.asset";
        public const string TechnicalMaterialPath = "Assets/Dvoroviki/Settings/DvorovikiTechnicalMaterial.mat";
        public const string PackageIdentifier = "com.dvoroviki.prototype";
        public const string DiagnosticsPackageIdentifier = "com.dvoroviki.measurelab";
        public const string DiagnosticsProductName = "Дворовики — стенд шагов";
        public const string DiagnosticsScenePath =
            "Assets/Dvoroviki/Activity/Diagnostics/Scenes/MeasuredActivityDiagnostics.unity";
        public const string ExpectedUnityVersion = "6000.3.24f1";
        public const string ExpectedUnityChangeset = "4e7b9b5b6244";
        public const string ExpectedUrpVersion = "17.3.0";
        private const string MeasureCompileRunId = "measure001-compile-only-03";
        private const string HeadquartersScenePath =
            "Assets/Dvoroviki/Headquarters/Scenes/HeadquartersB0.unity";
        private const string ChalkTechnicalScenePath =
            "Assets/Dvoroviki/Arenas/ChalkDuel/Scenes/ChalkDuelTechnical.unity";

        private enum BuildArtifactRole
        {
            Legacy,
            PhysicalPrimary,
            PhysicalReproduction,
            Diagnostics
        }

        private enum InjectedFailureStage
        {
            None,
            AfterArm64Settings,
            BeforeWriteBuildInfo
        }

        [MenuItem("Dvoroviki/Prepare Technical Prototype")]
        public static void PrepareProject()
        {
            EnsureAssetFolders();
            ConfigurePlayerSettings();
            CreateRenderPipelineAssets();
            CreateTechnicalMaterial();
            CreateBootstrapScene();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            ValidateProjectInternal();
            Debug.Log("DV_PREPARE result=PASS scene=" + ScenePath + " urp=" + ExpectedUrpVersion);
        }

        [MenuItem("Dvoroviki/Validate Technical Prototype")]
        public static void ValidateProject()
        {
            ValidateProjectInternal();
            Debug.Log("DV_VALIDATE result=PASS scene=" + ScenePath + " package=" + PackageIdentifier);
        }

        public static void BuildAndroid()
        {
            string outputPath = RequireArgument("-dvOutput", true);
            string revision = RequireRevision(RequireArgument("-dvRevision", false));
            string runId = RequireRunId(RequireArgument("-dvRunId", false));
            string lockPath = RequireArgument("-dvLockPath", true);
            string buildInfoPath = RequireArgument("-dvBuildInfoPath", true);
            string lockHash = RequireArgument("-dvLockHash", false);
            string sourceAttestationPath = RequireArgument("-dvSourceAttestationPath", true);
            string sourceAttestationHash = RequireArgument("-dvSourceAttestationHash", false);
            bool targetArchitectureExplicit = CountArgument("-dvTargetArchitecture") == 1;
            string buildProfile = RequireSingleOptionalArgument("-dvBuildProfile", "Bootstrap", false);
            string targetArchitectureName = RequireSingleOptionalArgument(
                "-dvTargetArchitecture",
                "X86_64",
                false);
            string artifactRoleName = RequireSingleOptionalArgument("-dvArtifactRole", "Legacy", false);
            string injectedFailureName = RequireSingleOptionalArgument("-dvInjectedFailure", "None", false);

            ValidateBuildRequest(
                buildProfile,
                targetArchitectureName,
                artifactRoleName,
                runId,
                injectedFailureName,
                false);
            AndroidArchitecture targetArchitecture = ParseTargetArchitecture(targetArchitectureName);
            BuildArtifactRole artifactRole = ParseArtifactRole(artifactRoleName);
            InjectedFailureStage injectedFailure = ParseInjectedFailure(injectedFailureName);

            string projectPath = Directory.GetParent(Application.dataPath)?.FullName;
            string buildId = CreateBuildId(revision, runId, buildProfile);
            string sourceVerificationMode = ValidateSourceAttestation(
                sourceAttestationPath,
                sourceAttestationHash,
                revision,
                projectPath,
                buildProfile,
                targetArchitectureName,
                artifactRoleName,
                runId,
                buildId);

            ToolchainLock toolchain = ReadAndValidateLock(
                lockPath,
                targetArchitectureName,
                targetArchitectureExplicit);
            ValidateProjectInternal(buildProfile, targetArchitectureName, artifactRoleName,
                injectedFailureName, runId);

            int versionCode = buildProfile == "MeasuredActivityDiagnostics" ? 1 :
                targetArchitecture == AndroidArchitecture.X86_64
                ? CreateVersionCode(revision, runId)
                : CreatePhysicalVersionCode(revision, artifactRole);
            BuildStateSnapshot snapshot = BuildStateSnapshot.Capture(projectPath,
                buildProfile == "MeasuredActivityDiagnostics");
            BuildReport report = null;
            BuildInfo successfulInfo = null;
            Exception primaryError = null;
            Exception restorationError = null;
            string reachedStage = "BeforeArm64Settings";
            string observedTargetArchitectures = PlayerSettings.Android.targetArchitectures.ToString();
            DateTime startedAt = DateTime.UtcNow;
            try
            {
                if (!EditorUserBuildSettings.SwitchActiveBuildTarget(
                        BuildTargetGroup.Android,
                        BuildTarget.Android))
                {
                    throw new BuildFailedException("Unable to activate the Android build target.");
                }

                PlayerSettings.Android.targetArchitectures = targetArchitecture;
                PlayerSettings.bundleVersion = buildId;
                PlayerSettings.Android.bundleVersionCode = versionCode;
                if (buildProfile == "MeasuredActivityDiagnostics")
                {
                    PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android,
                        DiagnosticsPackageIdentifier);
                    PlayerSettings.productName = DiagnosticsProductName;
                }
                AssetDatabase.SaveAssets();
                reachedStage = "AfterArm64Settings";
                observedTargetArchitectures = PlayerSettings.Android.targetArchitectures.ToString();

                if (injectedFailure == InjectedFailureStage.AfterArm64Settings)
                {
                    throw new InjectedBuildFailureException("AfterArm64Settings");
                }

                Directory.CreateDirectory(Path.GetDirectoryName(outputPath));
                BuildPlayerOptions options = new BuildPlayerOptions
                {
                    scenes = new[] { ScenePath },
                    locationPathName = outputPath,
                    target = BuildTarget.Android,
                    options = BuildOptions.None
                };
                if (buildProfile == "MeasuredActivityDiagnostics")
                    options.scenes = new[] { DiagnosticsScenePath };

                reachedStage = "BuildPipeline";
                report = BuildPipeline.BuildPlayer(options);
                if (report.summary.result != BuildResult.Succeeded)
                {
                    throw new BuildFailedException("Android build failed: " + report.summary.result);
                }

                reachedStage = "BeforeWriteBuildInfo";
                observedTargetArchitectures = PlayerSettings.Android.targetArchitectures.ToString();
                if (injectedFailure == InjectedFailureStage.BeforeWriteBuildInfo)
                {
                    throw new InjectedBuildFailureException("BeforeWriteBuildInfo");
                }

                reachedStage = "FinalGuards";
                if (!File.Exists(outputPath))
                {
                    throw new BuildFailedException(
                        "Unity reported success but the APK is missing: " + outputPath);
                }

                if (toolchain.android_build_toolchain.compile_api != 36)
                {
                    throw new BuildFailedException("Lock compile API changed during build validation.");
                }

                string apkSha256 = ComputeSha256(outputPath);
                if (!Regex.IsMatch(apkSha256, "^[0-9a-f]{64}$", RegexOptions.CultureInvariant))
                {
                    throw new BuildFailedException("Final APK SHA-256 is invalid.");
                }

                reachedStage = "SuccessReady";
                successfulInfo = new BuildInfo
                {
                    state = "BuiltPendingValidation",
                    distributable = false,
                    failure_stage = "None",
                    primary_error = string.Empty,
                    restoration_state = "PASS",
                    restoration_error = string.Empty,
                    requested_injected_failure = injectedFailureName,
                    injection_reached = false,
                    reached_stage = "WrapperValidationPending",
                    observed_target_architectures = observedTargetArchitectures,
                    build_id = buildId,
                    revision = revision,
                    run_id = runId,
                    build_profile = buildProfile,
                    target_architecture = targetArchitectureName,
                    artifact_role = artifactRoleName,
                    version_code = versionCode,
                    lock_sha256 = lockHash,
                    source_verification_mode = sourceVerificationMode,
                    source_attestation_sha256 = sourceAttestationHash,
                    output_path = outputPath,
                    unity_version = Application.unityVersion,
                    scripting_backend = PlayerSettings.GetScriptingBackend(NamedBuildTarget.Android).ToString(),
                    target_architectures = PlayerSettings.Android.targetArchitectures.ToString(),
                    min_api = (int)PlayerSettings.Android.minSdkVersion,
                    target_api = (int)PlayerSettings.Android.targetSdkVersion,
                    started_at_utc = startedAt.ToString("O"),
                    finished_at_utc = DateTime.UtcNow.ToString("O"),
                    total_size_bytes = (long)report.summary.totalSize,
                    total_errors = report.summary.totalErrors,
                    total_warnings = report.summary.totalWarnings,
                    partial_apk_exists = false,
                    partial_apk_sha256 = null,
                    apk_sha256 = apkSha256
                };

                Debug.Log(
                    $"DV_BUILD result={report.summary.result} build={buildId} revision={revision} source={sourceVerificationMode} " +
                    $"backend={PlayerSettings.GetScriptingBackend(NamedBuildTarget.Android)} " +
                    $"architectures={PlayerSettings.Android.targetArchitectures} bytes={report.summary.totalSize}");
            }
            catch (Exception exception)
            {
                primaryError = exception;
                observedTargetArchitectures = PlayerSettings.Android.targetArchitectures.ToString();
            }
            finally
            {
                try
                {
                    snapshot.RestoreAndVerify();
                }
                catch (Exception exception)
                {
                    restorationError = exception;
                }

                if (primaryError != null || restorationError != null)
                {
                    bool partialApkExists = File.Exists(outputPath);
                    BuildInfo failedInfo = new BuildInfo
                    {
                        state = "Failed",
                        distributable = false,
                        failure_stage = ResolveFailureStage(primaryError, reachedStage),
                        primary_error = primaryError?.Message ?? string.Empty,
                        restoration_state = restorationError == null ? "PASS" : "FAIL",
                        restoration_error = restorationError?.Message ?? string.Empty,
                        requested_injected_failure = injectedFailureName,
                        injection_reached = primaryError is InjectedBuildFailureException,
                        reached_stage = reachedStage,
                        observed_target_architectures = observedTargetArchitectures,
                        build_id = buildId,
                        revision = revision,
                        run_id = runId,
                        build_profile = buildProfile,
                        target_architecture = targetArchitectureName,
                        artifact_role = artifactRoleName,
                        version_code = versionCode,
                        lock_sha256 = lockHash,
                        source_verification_mode = sourceVerificationMode,
                        source_attestation_sha256 = sourceAttestationHash,
                        output_path = outputPath,
                        unity_version = Application.unityVersion,
                        scripting_backend = PlayerSettings.GetScriptingBackend(NamedBuildTarget.Android).ToString(),
                        target_architectures = targetArchitectureName,
                        min_api = (int)PlayerSettings.Android.minSdkVersion,
                        target_api = (int)PlayerSettings.Android.targetSdkVersion,
                        started_at_utc = startedAt.ToString("O"),
                        finished_at_utc = DateTime.UtcNow.ToString("O"),
                        total_size_bytes = report == null ? 0L : (long)report.summary.totalSize,
                        total_errors = report == null ? 0 : report.summary.totalErrors,
                        total_warnings = report == null ? 0 : report.summary.totalWarnings,
                        partial_apk_exists = partialApkExists,
                        partial_apk_sha256 = partialApkExists ? ComputeSha256(outputPath) : null,
                        apk_sha256 = null
                    };

                    try
                    {
                        WriteBuildInfo(buildInfoPath, failedInfo);
                    }
                    catch (Exception exception)
                    {
                        primaryError = primaryError == null
                            ? exception
                            : new AggregateException(
                                "Primary build failure and failed UnityInfo write.",
                                primaryError,
                                exception);
                    }
                }
            }

            if (primaryError != null && restorationError != null)
            {
                throw new AggregateException(
                    "Primary build failure and restoration failure.",
                    primaryError,
                    restorationError);
            }

            if (restorationError != null)
            {
                throw restorationError;
            }

            if (primaryError != null)
            {
                throw primaryError;
            }

            WriteBuildInfo(buildInfoPath, successfulInfo);
        }

        private static void EnsureAssetFolders()
        {
            Directory.CreateDirectory("Assets/Dvoroviki/Scenes");
            Directory.CreateDirectory("Assets/Dvoroviki/Settings");
        }

        private static void ConfigurePlayerSettings()
        {
            PlayerSettings.companyName = "Dvoroviki";
            PlayerSettings.productName = "Дворовики — технический прототип";
            PlayerSettings.bundleVersion = "0.0.0-internal";
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, PackageIdentifier);
            PlayerSettings.Android.bundleVersionCode = 1;
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.Portrait;
            PlayerSettings.Android.minSdkVersion = (AndroidSdkVersions)31;
            PlayerSettings.Android.targetSdkVersion = (AndroidSdkVersions)36;
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.X86_64;
            PlayerSettings.Android.buildApkPerCpuArchitecture = false;
            PlayerSettings.Android.forceInternetPermission = false;
            PlayerSettings.Android.forceSDCardPermission = false;
            PlayerSettings.Android.useCustomKeystore = false;
            PlayerSettings.Android.startInFullscreen = true;
            PlayerSettings.resizableWindow = false;
            PlayerSettings.stripEngineCode = true;
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.OpenGLES3 });
            EditorUserBuildSettings.buildAppBundle = false;
            EditorUserBuildSettings.androidBuildSystem = AndroidBuildSystem.Gradle;
        }

        private static void CreateRenderPipelineAssets()
        {
            UniversalRendererData rendererData = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RendererAssetPath);
            if (rendererData == null)
            {
                rendererData = ScriptableObject.CreateInstance<UniversalRendererData>();
                AssetDatabase.CreateAsset(rendererData, RendererAssetPath);
            }

            UniversalRenderPipelineAsset pipeline =
                AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PipelineAssetPath);
            if (pipeline == null)
            {
                pipeline = UniversalRenderPipelineAsset.Create(rendererData);
                AssetDatabase.CreateAsset(pipeline, PipelineAssetPath);
            }

            GraphicsSettings.defaultRenderPipeline = pipeline;
            QualitySettings.renderPipeline = pipeline;
            EditorUtility.SetDirty(pipeline);
            EditorUtility.SetDirty(rendererData);
        }

        private static void CreateBootstrapScene()
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            GameObject bootstrap = new GameObject("Dvoroviki Bootstrap");
            BootstrapView view = bootstrap.AddComponent<BootstrapView>();
            Material technicalMaterial = AssetDatabase.LoadAssetAtPath<Material>(TechnicalMaterialPath);
            if (technicalMaterial == null)
            {
                throw new InvalidOperationException("Technical material is missing: " + TechnicalMaterialPath);
            }

            view.ConfigureTechnicalMaterial(technicalMaterial);
            EditorUtility.SetDirty(view);

            if (!EditorSceneManager.SaveScene(scene, ScenePath))
            {
                throw new InvalidOperationException("Unable to save Bootstrap scene.");
            }

            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        }

        private static void CreateTechnicalMaterial()
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (!BootstrapView.IsUsableTechnicalShader(shader))
            {
                throw new InvalidOperationException("URP/Lit shader is missing or unsupported.");
            }

            Material material = AssetDatabase.LoadAssetAtPath<Material>(TechnicalMaterialPath);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, TechnicalMaterialPath);
            }
            else
            {
                material.shader = shader;
            }

            Color color = new Color(0.12f, 0.64f, 1.00f, 1f);
            material.color = color;
            if (material.HasProperty("_BaseColor"))
            {
                material.SetColor("_BaseColor", color);
            }

            EditorUtility.SetDirty(material);
        }

        private static void ValidateProjectInternal(string buildProfile = null,
            string targetArchitectureName = null, string artifactRoleName = null,
            string injectedFailureName = null, string runId = null)
        {
            if (Application.unityVersion != ExpectedUnityVersion)
            {
                throw new InvalidOperationException(
                    $"Unity mismatch: expected {ExpectedUnityVersion}, actual {Application.unityVersion}.");
            }

            if (!File.Exists(ScenePath))
            {
                throw new InvalidOperationException("Bootstrap scene is missing: " + ScenePath);
            }

            UniversalRenderPipelineAsset pipeline =
                AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PipelineAssetPath);
            if (pipeline == null || GraphicsSettings.defaultRenderPipeline != pipeline)
            {
                throw new InvalidOperationException("URP pipeline asset is missing or not assigned.");
            }

            Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            BootstrapView view = UnityEngine.Object.FindFirstObjectByType<BootstrapView>();
            if (view == null)
            {
                throw new InvalidOperationException("BootstrapView is not present in the Bootstrap scene.");
            }

            Material technicalMaterial = AssetDatabase.LoadAssetAtPath<Material>(TechnicalMaterialPath);
            if (technicalMaterial == null ||
                !BootstrapView.IsUsableTechnicalShader(technicalMaterial.shader) ||
                view.TechnicalMaterial != technicalMaterial)
            {
                throw new InvalidOperationException("A supported serialized URP/Lit material must be assigned to BootstrapView.");
            }

            Color materialColor = technicalMaterial.HasProperty("_BaseColor")
                ? technicalMaterial.GetColor("_BaseColor")
                : technicalMaterial.color;
            if (materialColor.r > 0.95f && materialColor.g < 0.05f && materialColor.b > 0.95f)
            {
                throw new InvalidOperationException("Technical material resolved to a magenta fallback color.");
            }

            ValidateBuildScenesForRequest(EditorBuildSettings.scenes, buildProfile,
                targetArchitectureName, artifactRoleName, injectedFailureName, runId);

            if (buildProfile == "MeasuredActivityDiagnostics")
                ValidateDiagnosticsScene();

            if (PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android) != PackageIdentifier)
            {
                throw new InvalidOperationException("Android package identifier mismatch.");
            }

            if ((int)PlayerSettings.Android.minSdkVersion != 31 ||
                (int)PlayerSettings.Android.targetSdkVersion != 36)
            {
                throw new InvalidOperationException("Android API settings do not match the lock.");
            }

            if (PlayerSettings.GetScriptingBackend(NamedBuildTarget.Android) != ScriptingImplementation.IL2CPP)
            {
                throw new InvalidOperationException("Android scripting backend must be IL2CPP.");
            }

            if (PlayerSettings.Android.targetArchitectures != AndroidArchitecture.X86_64)
            {
                throw new InvalidOperationException("Android architecture must be X86_64 for the selected emulator.");
            }

            string manifest = File.ReadAllText("Packages/manifest.json");
            string packagesLock = File.ReadAllText("Packages/packages-lock.json");
            RequirePackageVersion(manifest, ExpectedUrpVersion, "manifest.json");
            RequirePackageVersion(packagesLock, ExpectedUrpVersion, "packages-lock.json");
        }

        internal static void ValidateBuildScenesForRequest(EditorBuildSettingsScene[] scenes,
            string buildProfile, string targetArchitectureName, string artifactRoleName,
            string injectedFailureName, string runId)
        {
            bool measureCompileOnly = buildProfile == "Bootstrap" &&
                targetArchitectureName == "X86_64" && artifactRoleName == "Legacy" &&
                injectedFailureName == "None" && runId == MeasureCompileRunId;
            bool diagnostics = buildProfile == "MeasuredActivityDiagnostics" &&
                targetArchitectureName == "ARM64" && artifactRoleName == "Diagnostics" &&
                injectedFailureName == "None" && runId == "diagnostics-arm64";
            if (measureCompileOnly || diagnostics)
            {
                if (scenes == null || scenes.Length != 3 ||
                    !scenes[0].enabled || scenes[0].path != ScenePath ||
                    !scenes[1].enabled || scenes[1].path != HeadquartersScenePath ||
                    !scenes[2].enabled || scenes[2].path != ChalkTechnicalScenePath)
                    throw new InvalidOperationException(
                        "Selected profile requires exact Bootstrap/HQ/Chalk enabled scenes.");
                Debug.Log("DV_BUILD_SCENES policy=" +
                    (diagnostics ? "MEASURE002_DIAGNOSTICS" : "MEASURE001_COMPILE_ONLY") +
                    " run_id=" + runId +
                    " configured=" + ScenePath + "," + HeadquartersScenePath + "," +
                    ChalkTechnicalScenePath + " player_options=" +
                    (diagnostics ? DiagnosticsScenePath : ScenePath));
                return;
            }

            if (scenes == null || scenes.Length != 1 ||
                !scenes[0].enabled || scenes[0].path != ScenePath)
                throw new InvalidOperationException("Bootstrap must be the only enabled build scene.");
        }

        private static void ValidateDiagnosticsScene()
        {
            if (!File.Exists(DiagnosticsScenePath))
                throw new InvalidOperationException("Diagnostic scene is missing.");
            Scene scene = EditorSceneManager.OpenScene(DiagnosticsScenePath, OpenSceneMode.Single);
            GameObject[] roots = scene.GetRootGameObjects();
            if (roots.Length != 1 || roots[0].name != "Measured Activity Diagnostics" ||
                !roots[0].activeSelf || roots[0].GetComponents<Component>().Length != 2)
                throw new InvalidOperationException("Diagnostic scene root contract mismatch.");
            MonoBehaviour[] scripts = roots[0].GetComponents<MonoBehaviour>();
            if (scripts.Length != 1 || scripts[0] == null ||
                scripts[0].GetType().FullName !=
                    "Dvoroviki.Activity.Diagnostics.MeasuredActivityDiagnosticsView")
                throw new InvalidOperationException("Production diagnostic view is absent.");
        }

        private static ToolchainLock ReadAndValidateLock(
            string lockPath,
            string requestedArchitecture,
            bool architectureWasExplicit)
        {
            if (!File.Exists(lockPath))
            {
                throw new BuildFailedException("Toolchain lock is missing: " + lockPath);
            }

            ToolchainLock toolchain = JsonUtility.FromJson<ToolchainLock>(File.ReadAllText(lockPath));
            if (toolchain == null || toolchain.unity == null || toolchain.unity.editor == null ||
                toolchain.unity.urp == null || toolchain.android_build_toolchain == null)
            {
                throw new BuildFailedException("Toolchain lock schema is incomplete.");
            }

            if (toolchain.unity.editor.version != ExpectedUnityVersion ||
                toolchain.unity.editor.changeset != ExpectedUnityChangeset ||
                toolchain.unity.urp.candidate_version != ExpectedUrpVersion)
            {
                throw new BuildFailedException("Toolchain lock does not match the selected Unity/URP versions.");
            }

            if (toolchain.android_build_toolchain.minimum_api != 31 ||
                toolchain.android_build_toolchain.compile_api != 36 ||
                toolchain.android_build_toolchain.internal_target_api != 36)
            {
                throw new BuildFailedException("Toolchain lock Android API values do not match the build contract.");
            }

            ValidateArchitectureLock(
                toolchain.android_build_toolchain.target_architecture,
                toolchain.android_build_toolchain.supported_target_architectures,
                requestedArchitecture,
                architectureWasExplicit);
            if (toolchain.android_build_toolchain.supported_target_architectures != null &&
                (toolchain.android_build_toolchain.aapt2 == null ||
                 toolchain.android_build_toolchain.apksigner == null))
            {
                throw new BuildFailedException("ARM64 tool pins are missing from the toolchain lock.");
            }

            return toolchain;
        }

        private static void RequirePackageVersion(string json, string version, string fileName)
        {
            string pattern = "\\\"com\\.unity\\.render-pipelines\\.universal\\\"[\\s\\S]{0,240}?\\\"" +
                             Regex.Escape(version) + "\\\"";
            if (!Regex.IsMatch(json, pattern, RegexOptions.CultureInvariant))
            {
                throw new InvalidOperationException($"URP {version} is not pinned in {fileName}.");
            }
        }

        public static bool SourceAttestationMatches(
            string expectedRevision,
            string expectedProjectPath,
            string attestedRevision,
            string attestedProjectPath)
        {
            if (!string.Equals(expectedRevision, attestedRevision, StringComparison.Ordinal))
            {
                return false;
            }

            if (string.IsNullOrWhiteSpace(expectedProjectPath) || string.IsNullOrWhiteSpace(attestedProjectPath))
            {
                return false;
            }

            string expected = Path.GetFullPath(expectedProjectPath)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string attested = Path.GetFullPath(attestedProjectPath)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            return string.Equals(expected, attested, StringComparison.OrdinalIgnoreCase);
        }

        private static string ValidateSourceAttestation(
            string path,
            string expectedHash,
            string expectedRevision,
            string expectedProjectPath,
            string expectedBuildProfile,
            string expectedTargetArchitecture,
            string expectedArtifactRole,
            string expectedRunId,
            string expectedBuildId)
        {
            if (!File.Exists(path))
            {
                throw new BuildFailedException("Source attestation is missing: " + path);
            }

            if (!Regex.IsMatch(expectedHash, "^[0-9a-f]{64}$", RegexOptions.CultureInvariant))
            {
                throw new BuildFailedException("Source attestation hash must be lowercase SHA-256.");
            }

            string actualHash;
            using (SHA256 sha256 = SHA256.Create())
            using (FileStream stream = File.OpenRead(path))
            {
                actualHash = BitConverter.ToString(sha256.ComputeHash(stream))
                    .Replace("-", string.Empty)
                    .ToLowerInvariant();
            }

            if (!string.Equals(expectedHash, actualHash, StringComparison.Ordinal))
            {
                throw new BuildFailedException("Source attestation SHA-256 mismatch.");
            }

            SourceAttestation attestation =
                JsonUtility.FromJson<SourceAttestation>(File.ReadAllText(path));
            if (attestation == null ||
                !attestation.verified ||
                !SourceAttestationMatches(
                    expectedRevision,
                    expectedProjectPath,
                    attestation.revision,
                    attestation.project_path) ||
                attestation.build_profile != expectedBuildProfile ||
                attestation.target_architecture != expectedTargetArchitecture ||
                attestation.artifact_role != expectedArtifactRole ||
                attestation.run_id != expectedRunId ||
                attestation.build_id != expectedBuildId)
            {
                throw new BuildFailedException("Source attestation does not match the requested revision and project.");
            }

            if (attestation.verification_mode != "git_checkout" &&
                attestation.verification_mode != "git_archive")
            {
                throw new BuildFailedException("Unsupported source verification mode.");
            }

            return attestation.verification_mode;
        }

        private static AndroidArchitecture ParseTargetArchitecture(string value)
        {
            if (value == "X86_64")
            {
                return AndroidArchitecture.X86_64;
            }

            if (value == "ARM64")
            {
                return AndroidArchitecture.ARM64;
            }

            throw new BuildFailedException("Unsupported target architecture: " + value);
        }

        private static BuildArtifactRole ParseArtifactRole(string value)
        {
            if (value == "Legacy")
            {
                return BuildArtifactRole.Legacy;
            }

            if (value == "PhysicalPrimary")
            {
                return BuildArtifactRole.PhysicalPrimary;
            }

            if (value == "PhysicalReproduction")
            {
                return BuildArtifactRole.PhysicalReproduction;
            }

            if (value == "Diagnostics")
            {
                return BuildArtifactRole.Diagnostics;
            }

            throw new BuildFailedException("Unsupported artifact role: " + value);
        }

        private static InjectedFailureStage ParseInjectedFailure(string value)
        {
            if (value == "None")
            {
                return InjectedFailureStage.None;
            }

            if (value == "AfterArm64Settings")
            {
                return InjectedFailureStage.AfterArm64Settings;
            }

            if (value == "BeforeWriteBuildInfo")
            {
                return InjectedFailureStage.BeforeWriteBuildInfo;
            }

            throw new BuildFailedException("Unsupported injected failure stage: " + value);
        }

        private static void ValidateBuildRequest(
            string buildProfile,
            string targetArchitectureName,
            string artifactRoleName,
            string runId,
            string injectedFailureName,
            bool verifySourceOnly)
        {
            if (buildProfile != "Bootstrap" && buildProfile != "ChalkDuel" &&
                buildProfile != "MeasuredActivityDiagnostics")
            {
                throw new BuildFailedException("Unsupported build profile: " + buildProfile);
            }

            AndroidArchitecture architecture = ParseTargetArchitecture(targetArchitectureName);
            BuildArtifactRole role = ParseArtifactRole(artifactRoleName);
            InjectedFailureStage injectedFailure = ParseInjectedFailure(injectedFailureName);

            if (buildProfile == "MeasuredActivityDiagnostics")
            {
                string diagnosticRunId = verifySourceOnly
                    ? "diagnostics-source-arm64" : "diagnostics-arm64";
                if (architecture != AndroidArchitecture.ARM64 ||
                    role != BuildArtifactRole.Diagnostics ||
                    injectedFailure != InjectedFailureStage.None || runId != diagnosticRunId)
                    throw new BuildFailedException(
                        "Diagnostics requires exact ARM64/Diagnostics/no-injection/run-id selector.");
                return;
            }
            if (role == BuildArtifactRole.Diagnostics)
                throw new BuildFailedException(
                    "Diagnostics role requires MeasuredActivityDiagnostics profile.");

            if (architecture == AndroidArchitecture.ARM64 && buildProfile != "Bootstrap")
            {
                throw new BuildFailedException("ARM64 is restricted to the Bootstrap build profile.");
            }

            if (architecture == AndroidArchitecture.X86_64)
            {
                if (role != BuildArtifactRole.Legacy || injectedFailure != InjectedFailureStage.None)
                {
                    throw new BuildFailedException("X86_64 requires Legacy role without injected failures.");
                }

                return;
            }

            if (role == BuildArtifactRole.Legacy)
            {
                throw new BuildFailedException("ARM64 requires a physical artifact role.");
            }

            string expectedRunId;
            if (verifySourceOnly)
            {
                if (role != BuildArtifactRole.PhysicalPrimary ||
                    injectedFailure != InjectedFailureStage.None)
                {
                    throw new BuildFailedException("ARM64 SourceCheck requires PhysicalPrimary without failure injection.");
                }

                expectedRunId = "source-check-arm64";
            }
            else if (injectedFailure == InjectedFailureStage.AfterArm64Settings)
            {
                if (role != BuildArtifactRole.PhysicalPrimary)
                {
                    throw new BuildFailedException("AfterArm64Settings requires PhysicalPrimary.");
                }

                expectedRunId = "failure-after-settings";
            }
            else if (injectedFailure == InjectedFailureStage.BeforeWriteBuildInfo)
            {
                if (role != BuildArtifactRole.PhysicalPrimary)
                {
                    throw new BuildFailedException("BeforeWriteBuildInfo requires PhysicalPrimary.");
                }

                expectedRunId = "failure-before-info";
            }
            else
            {
                expectedRunId = role == BuildArtifactRole.PhysicalPrimary
                    ? "physical-primary"
                    : "physical-reproduction";
            }

            if (!string.Equals(runId, expectedRunId, StringComparison.Ordinal))
            {
                throw new BuildFailedException(
                    $"Artifact role/failure requires RunId {expectedRunId}, actual {runId}.");
            }
        }

        private static void ValidateArchitectureLock(
            string legacyArchitecture,
            string[] supportedArchitectures,
            string requestedArchitecture,
            bool architectureWasExplicit)
        {
            if (supportedArchitectures == null || supportedArchitectures.Length == 0)
            {
                if (legacyArchitecture != "X86_64" || requestedArchitecture != "X86_64" ||
                    architectureWasExplicit)
                {
                    throw new BuildFailedException(
                        "Legacy architecture lock is valid only for omitted/default X86_64.");
                }

                return;
            }

            if (legacyArchitecture != "X86_64")
            {
                throw new BuildFailedException("Legacy lock architecture must remain X86_64.");
            }

            HashSet<string> values = new HashSet<string>(StringComparer.Ordinal);
            foreach (string value in supportedArchitectures)
            {
                if (value != "X86_64" && value != "ARM64")
                {
                    throw new BuildFailedException("Architecture lock contains an unknown value: " + value);
                }

                if (!values.Add(value))
                {
                    throw new BuildFailedException("Architecture lock contains a duplicate value: " + value);
                }
            }

            if (values.Count != 2 || !values.Contains("X86_64") || !values.Contains("ARM64") ||
                !values.Contains(requestedArchitecture))
            {
                throw new BuildFailedException("Architecture lock does not contain the exact supported set.");
            }
        }

        private static string RequireSingleOptionalArgument(
            string name,
            string defaultValue,
            bool normalizePath)
        {
            return ResolveSingleOptionalArgument(
                Environment.GetCommandLineArgs(),
                name,
                defaultValue,
                normalizePath);
        }

        private static string ResolveSingleOptionalArgument(
            string[] arguments,
            string name,
            string defaultValue,
            bool normalizePath)
        {
            string value = null;
            int count = 0;
            for (int index = 0; index < arguments.Length; index++)
            {
                if (!string.Equals(arguments[index], name, StringComparison.Ordinal))
                {
                    continue;
                }

                count++;
                if (index + 1 >= arguments.Length ||
                    string.IsNullOrWhiteSpace(arguments[index + 1]) ||
                    arguments[index + 1].StartsWith("-dv", StringComparison.Ordinal))
                {
                    throw new BuildFailedException("Argument requires one non-empty value: " + name);
                }

                value = arguments[index + 1];
            }

            if (count > 1)
            {
                throw new BuildFailedException("Argument must be single-valued: " + name);
            }

            string effective = count == 0 ? defaultValue : value;
            return normalizePath ? Path.GetFullPath(effective) : effective;
        }

        private static int CountArgument(string name)
        {
            int count = 0;
            foreach (string argument in Environment.GetCommandLineArgs())
            {
                if (string.Equals(argument, name, StringComparison.Ordinal))
                {
                    count++;
                }
            }

            return count;
        }

        private static string RequireArgument(string name, bool normalizePath)
        {
            string[] arguments = Environment.GetCommandLineArgs();
            for (int index = 0; index < arguments.Length - 1; index++)
            {
                if (arguments[index] == name)
                {
                    return normalizePath ? Path.GetFullPath(arguments[index + 1]) : arguments[index + 1];
                }
            }

            throw new BuildFailedException("Missing command-line argument: " + name);
        }

        private static string RequireRevision(string revision)
        {
            string fileName = Path.GetFileName(revision);
            if (!Regex.IsMatch(fileName, "^[0-9a-f]{40}$", RegexOptions.CultureInvariant))
            {
                throw new BuildFailedException("Revision must be a full lowercase Git commit id.");
            }

            return fileName;
        }

        private static string RequireRunId(string runId)
        {
            string fileName = Path.GetFileName(runId);
            if (!Regex.IsMatch(fileName, "^[A-Za-z0-9._-]+$", RegexOptions.CultureInvariant))
            {
                throw new BuildFailedException("Run id contains unsupported characters.");
            }

            return fileName;
        }

        private static string CreateBuildId(string revision, string runId, string buildProfile)
        {
            if (buildProfile == "MeasuredActivityDiagnostics")
                return $"dv-t002-{revision}-diagnostics-arm64";
            return $"dv-t001-{revision.Substring(0, 8)}-{runId}";
        }

        private static int CreateVersionCode(string revision, string runId)
        {
            unchecked
            {
                uint hash = 2166136261;
                string value = revision + ":" + runId;
                foreach (char character in value)
                {
                    hash ^= character;
                    hash *= 16777619;
                }

                return (int)(hash % 2000000000) + 1;
            }
        }

        private static int CreatePhysicalVersionCode(string revision, BuildArtifactRole role)
        {
            uint revisionBase = Convert.ToUInt32(revision.Substring(0, 7), 16) & 0x0FFFFFFF;
            uint ordinal;
            if (role == BuildArtifactRole.PhysicalPrimary)
            {
                ordinal = 1u;
            }
            else if (role == BuildArtifactRole.PhysicalReproduction)
            {
                ordinal = 2u;
            }
            else
            {
                throw new BuildFailedException("Physical version code requires a physical artifact role.");
            }

            return checked((int)(revisionBase * 2u + ordinal));
        }

        private static string ResolveFailureStage(Exception primaryError, string reachedStage)
        {
            InjectedBuildFailureException injected = primaryError as InjectedBuildFailureException;
            if (injected != null)
            {
                return injected.Stage;
            }

            return string.IsNullOrWhiteSpace(reachedStage) ? "Unknown" : reachedStage;
        }

        private static string ComputeSha256(string path)
        {
            using (SHA256 sha256 = SHA256.Create())
            using (FileStream stream = File.OpenRead(path))
            {
                return BitConverter.ToString(sha256.ComputeHash(stream))
                    .Replace("-", string.Empty)
                    .ToLowerInvariant();
            }
        }

        private static void WriteBuildInfo(string path, BuildInfo info)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, SerializeBuildInfo(info));
        }

        private static string SerializeBuildInfo(BuildInfo info)
        {
            if (info.partial_apk_exists)
            {
                if (!Regex.IsMatch(
                        info.partial_apk_sha256 ?? string.Empty,
                        "^[0-9a-f]{64}$",
                        RegexOptions.CultureInvariant))
                {
                    throw new BuildFailedException(
                        "Partial APK evidence requires lowercase SHA-256.");
                }
            }
            else if (info.partial_apk_sha256 != null)
            {
                throw new BuildFailedException(
                    "Partial APK SHA-256 must be null when the partial APK is absent.");
            }

            if (info.distributable && !Regex.IsMatch(
                    info.apk_sha256 ?? string.Empty,
                    "^[0-9a-f]{64}$",
                    RegexOptions.CultureInvariant))
            {
                throw new BuildFailedException(
                    "Distributable build requires lowercase APK SHA-256.");
            }

            string json = JsonUtility.ToJson(info, true);
            json = NormalizeNullableJsonString(
                json,
                "partial_apk_sha256",
                info.partial_apk_sha256);
            json = NormalizeNullableJsonString(json, "apk_sha256", info.apk_sha256);
            return json;
        }

        private static string NormalizeNullableJsonString(
            string json,
            string fieldName,
            string value)
        {
            string emptyToken = $"\"{fieldName}\": \"\"";
            if (value == null)
            {
                if (Regex.Matches(json, Regex.Escape(emptyToken)).Count != 1)
                {
                    throw new BuildFailedException(
                        "Nullable JSON field normalization precondition failed: " + fieldName);
                }

                string normalized = json.Replace(
                    emptyToken,
                    $"\"{fieldName}\": null");
                if (!normalized.Contains($"\"{fieldName}\": null"))
                {
                    throw new BuildFailedException(
                        "Nullable JSON field normalization failed: " + fieldName);
                }

                return normalized;
            }

            string valueToken = $"\"{fieldName}\": \"{value}\"";
            if (!json.Contains(valueToken))
            {
                throw new BuildFailedException(
                    "Non-null JSON field changed during serialization: " + fieldName);
            }

            return json;
        }

        private sealed class BuildStateSnapshot
        {
            private readonly AndroidArchitecture targetArchitectures;
            private readonly string bundleVersion;
            private readonly int bundleVersionCode;
            private readonly string applicationIdentifier;
            private readonly string productName;
            private readonly bool restoreDiagnosticIdentity;
            private readonly string projectSettingsPath;
            private readonly byte[] projectSettingsBytes;
            private readonly string editorBuildSettingsPath;
            private readonly byte[] editorBuildSettingsBytes;

            private BuildStateSnapshot(
                AndroidArchitecture targetArchitectures,
                string bundleVersion,
                int bundleVersionCode,
                string applicationIdentifier,
                string productName,
                bool restoreDiagnosticIdentity,
                string projectSettingsPath,
                byte[] projectSettingsBytes,
                string editorBuildSettingsPath,
                byte[] editorBuildSettingsBytes)
            {
                this.targetArchitectures = targetArchitectures;
                this.bundleVersion = bundleVersion;
                this.bundleVersionCode = bundleVersionCode;
                this.applicationIdentifier = applicationIdentifier;
                this.productName = productName;
                this.restoreDiagnosticIdentity = restoreDiagnosticIdentity;
                this.projectSettingsPath = projectSettingsPath;
                this.projectSettingsBytes = projectSettingsBytes;
                this.editorBuildSettingsPath = editorBuildSettingsPath;
                this.editorBuildSettingsBytes = editorBuildSettingsBytes;
            }

            public static BuildStateSnapshot Capture(string projectPath,
                bool restoreDiagnosticIdentity)
            {
                string projectSettingsPath = Path.Combine(
                    projectPath,
                    "ProjectSettings",
                    "ProjectSettings.asset");
                string editorBuildSettingsPath = Path.Combine(
                    projectPath,
                    "ProjectSettings",
                    "EditorBuildSettings.asset");
                return new BuildStateSnapshot(
                    PlayerSettings.Android.targetArchitectures,
                    PlayerSettings.bundleVersion,
                    PlayerSettings.Android.bundleVersionCode,
                    PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android),
                    PlayerSettings.productName,
                    restoreDiagnosticIdentity,
                    projectSettingsPath,
                    File.ReadAllBytes(projectSettingsPath),
                    editorBuildSettingsPath,
                    File.ReadAllBytes(editorBuildSettingsPath));
            }

            public void RestoreAndVerify()
            {
                PlayerSettings.Android.targetArchitectures = targetArchitectures;
                PlayerSettings.bundleVersion = bundleVersion;
                PlayerSettings.Android.bundleVersionCode = bundleVersionCode;
                if (restoreDiagnosticIdentity)
                {
                    PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android,
                        applicationIdentifier);
                    PlayerSettings.productName = productName;
                }
                AssetDatabase.SaveAssets();

                if (PlayerSettings.Android.targetArchitectures != targetArchitectures ||
                    PlayerSettings.bundleVersion != bundleVersion ||
                    PlayerSettings.Android.bundleVersionCode != bundleVersionCode ||
                    PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android) !=
                        applicationIdentifier || PlayerSettings.productName != productName)
                {
                    throw new BuildFailedException("PlayerSettings restoration mismatch.");
                }

                if (!BytesEqual(projectSettingsBytes, File.ReadAllBytes(projectSettingsPath)))
                {
                    throw new BuildFailedException(
                        "ProjectSettings.asset bytes changed after restoration.");
                }

                if (!BytesEqual(editorBuildSettingsBytes, File.ReadAllBytes(editorBuildSettingsPath)))
                {
                    throw new BuildFailedException(
                        "EditorBuildSettings.asset bytes changed after restoration.");
                }
            }

            private static bool BytesEqual(byte[] expected, byte[] actual)
            {
                if (expected.Length != actual.Length)
                {
                    return false;
                }

                for (int index = 0; index < expected.Length; index++)
                {
                    if (expected[index] != actual[index])
                    {
                        return false;
                    }
                }

                return true;
            }
        }

        private sealed class InjectedBuildFailureException : BuildFailedException
        {
            public InjectedBuildFailureException(string stage)
                : base("Injected failure: " + stage)
            {
                Stage = stage;
            }

            public string Stage { get; }
        }

        [Serializable]
        private sealed class ToolchainLock
        {
            public UnityLock unity;
            public AndroidBuildToolchain android_build_toolchain;
        }

        [Serializable]
        private sealed class UnityLock
        {
            public UnityEditorLock editor;
            public UrpLock urp;
        }

        [Serializable]
        private sealed class UnityEditorLock
        {
            public string version;
            public string changeset;
        }

        [Serializable]
        private sealed class UrpLock
        {
            public string candidate_version;
        }

        [Serializable]
        private sealed class AndroidBuildToolchain
        {
            public int minimum_api;
            public int compile_api;
            public int internal_target_api;
            public string target_architecture;
            public string[] supported_target_architectures;
            public Aapt2Lock aapt2;
            public ApksignerLock apksigner;
        }

        [Serializable]
        private sealed class Aapt2Lock
        {
            public string path;
            public string version;
            public string sha256;
        }

        [Serializable]
        private sealed class ApksignerLock
        {
            public string wrapper_path;
            public string wrapper_sha256;
            public string jar_path;
            public string jar_sha256;
            public string version;
            public string java_path;
            public string java_sha256;
            public string invocation;
        }

        [Serializable]
        private sealed class BuildInfo
        {
            public string state;
            public bool distributable;
            public string failure_stage;
            public string primary_error;
            public string restoration_state;
            public string restoration_error;
            public string requested_injected_failure;
            public bool injection_reached;
            public string reached_stage;
            public string observed_target_architectures;
            public string build_id;
            public string revision;
            public string run_id;
            public string build_profile;
            public string target_architecture;
            public string artifact_role;
            public int version_code;
            public string lock_sha256;
            public string source_verification_mode;
            public string source_attestation_sha256;
            public string output_path;
            public string unity_version;
            public string scripting_backend;
            public string target_architectures;
            public int min_api;
            public int target_api;
            public string started_at_utc;
            public string finished_at_utc;
            public long total_size_bytes;
            public int total_errors;
            public int total_warnings;
            public bool partial_apk_exists;
            public string partial_apk_sha256;
            public string apk_sha256;
        }

        [Serializable]
        private sealed class SourceAttestation
        {
            public bool verified;
            public string verification_mode;
            public string revision;
            public string project_path;
            public string build_profile;
            public string target_architecture;
            public string artifact_role;
            public string run_id;
            public string build_id;
        }
    }
}
