#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Dvoroviki.Activity.Diagnostics.Tests.Editor
{
    public sealed class MeasuredActivityDiagnosticsBuildPolicyTests
    {
        [Test]
        public void CommittedSceneContainsOnlyTheProductionDiagnosticView()
        {
            byte[] buildSettings = File.ReadAllBytes(Path.Combine(Application.dataPath,
                "..", "ProjectSettings", "EditorBuildSettings.asset"));
            Dvoroviki.Activity.Diagnostics.Editor.MeasuredActivityDiagnosticsSceneBuilder
                .ValidateCommittedScene();
            CollectionAssert.AreEqual(buildSettings, File.ReadAllBytes(Path.Combine(
                Application.dataPath, "..", "ProjectSettings", "EditorBuildSettings.asset")));
        }

        [Test]
        public void DiagnosticsSelectorIsExactAndOldPhysicalSelectorsStillHold()
        {
            Accept("MeasuredActivityDiagnostics", "ARM64", "Diagnostics",
                "diagnostics-arm64", "None", false);
            Accept("MeasuredActivityDiagnostics", "ARM64", "Diagnostics",
                "diagnostics-source-arm64", "None", true);
            Accept("Bootstrap", "ARM64", "PhysicalPrimary", "physical-primary", "None", false);
            Accept("Bootstrap", "ARM64", "PhysicalPrimary", "source-check-arm64", "None", true);
            Reject("MeasuredActivityDiagnostics", "X86_64", "Diagnostics",
                "diagnostics-arm64", "None", false);
            Reject("MeasuredActivityDiagnostics", "ARM64", "PhysicalPrimary",
                "diagnostics-arm64", "None", false);
            Reject("MeasuredActivityDiagnostics", "ARM64", "Diagnostics",
                "physical-primary", "None", false);
            Reject("Bootstrap", "ARM64", "Diagnostics", "physical-reproduction", "None", false);
            Reject("MeasuredActivityDiagnostics", "ARM64", "Diagnostics",
                "diagnostics-arm64", "AfterArm64Settings", false);
        }

        [Test]
        public void ProfileHasPrivateIdentityWithoutChangingSharedSettings()
        {
            Type smoke = SmokeType();
            Assert.AreEqual("com.dvoroviki.measurelab",
                smoke.GetField("DiagnosticsPackageIdentifier")!.GetRawConstantValue());
            Assert.AreEqual("Дворовики — стенд шагов",
                smoke.GetField("DiagnosticsProductName")!.GetRawConstantValue());
            Assert.AreEqual("Assets/Dvoroviki/Activity/Diagnostics/Scenes/MeasuredActivityDiagnostics.unity",
                smoke.GetField("DiagnosticsScenePath")!.GetRawConstantValue());
            string source = File.ReadAllText(Path.Combine(Application.dataPath,
                "Dvoroviki", "Editor", "SmokeBuild.cs"));
            Assert.That(source, Does.Contain("options.scenes = new[] { DiagnosticsScenePath }"));
            Assert.That(source, Does.Contain("snapshot.RestoreAndVerify()"));
            Assert.That(source, Does.Contain("PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android,"));
            Assert.That(source, Does.Contain("PlayerSettings.productName = productName"));
            Assert.AreEqual("com.dvoroviki.prototype",
                PlayerSettings.GetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.Android));
        }

        private static Type SmokeType() => AppDomain.CurrentDomain.GetAssemblies()
            .Select(assembly => assembly.GetType("Dvoroviki.Editor.SmokeBuild", false))
            .First(type => type != null)!;

        private static void Accept(string profile, string architecture, string role,
            string runId, string failure, bool sourceOnly) =>
            Invoke(profile, architecture, role, runId, failure, sourceOnly);

        private static void Reject(string profile, string architecture, string role,
            string runId, string failure, bool sourceOnly) =>
            Assert.Throws<UnityEditor.Build.BuildFailedException>(() =>
                Invoke(profile, architecture, role, runId, failure, sourceOnly));

        private static void Invoke(string profile, string architecture, string role,
            string runId, string failure, bool sourceOnly)
        {
            MethodInfo method = SmokeType().GetMethod("ValidateBuildRequest",
                BindingFlags.NonPublic | BindingFlags.Static)!;
            try { method.Invoke(null, new object[] { profile, architecture, role,
                runId, failure, sourceOnly }); }
            catch (TargetInvocationException error) when (error.InnerException != null)
            {
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error.InnerException).Throw();
                throw;
            }
        }
    }
}
