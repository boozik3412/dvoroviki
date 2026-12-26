using System;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Dvoroviki.Tests.Editor
{
    public sealed class BootstrapContractTests
    {
        [Test]
        public void ButtonRectIsDeterministicForReferencePortraitBounds()
        {
            Type type = FindBootstrapViewType();
            Assert.That(type, Is.Not.Null, "Dvoroviki.BootstrapView must exist.");

            MethodInfo method = type.GetMethod(
                "CalculateButtonRect",
                BindingFlags.Public | BindingFlags.Static);
            Assert.That(method, Is.Not.Null, "CalculateButtonRect must be public and static.");

            Rect rect = (Rect)method.Invoke(null, new object[] { new Rect(0f, 0f, 1080f, 2280f) });
            Assert.That(rect.x, Is.EqualTo(86.4f).Within(0.01f));
            Assert.That(rect.y, Is.EqualTo(1869.6f).Within(0.01f));
            Assert.That(rect.width, Is.EqualTo(907.2f).Within(0.01f));
            Assert.That(rect.height, Is.EqualTo(228f).Within(0.01f));
        }

        [Test]
        public void SafeAreaConvertsToTopLeftGuiBounds()
        {
            Type type = FindBootstrapViewType();
            Assert.That(type, Is.Not.Null, "Dvoroviki.BootstrapView must exist.");

            MethodInfo method = type.GetMethod(
                "CalculateGuiBounds",
                BindingFlags.Public | BindingFlags.Static);
            Assert.That(method, Is.Not.Null, "CalculateGuiBounds must be public and static.");

            Rect bounds = (Rect)method.Invoke(
                null,
                new object[] { new Rect(0f, 132f, 1080f, 2148f), 2280f });
            Assert.That(bounds.x, Is.EqualTo(0f));
            Assert.That(bounds.y, Is.EqualTo(0f));
            Assert.That(bounds.width, Is.EqualTo(1080f));
            Assert.That(bounds.height, Is.EqualTo(2148f));
        }

        [Test]
        public void SurfaceBoundsMatchUiTreeRootDimensions()
        {
            Type type = FindBootstrapViewType();
            Assert.That(type, Is.Not.Null, "Dvoroviki.BootstrapView must exist.");

            MethodInfo method = type.GetMethod(
                "CalculateSurfaceBounds",
                BindingFlags.Public | BindingFlags.Static);
            Assert.That(method, Is.Not.Null, "CalculateSurfaceBounds must be public and static.");

            Rect bounds = (Rect)method.Invoke(null, new object[] { 1080f, 2148f });
            Assert.That(bounds, Is.EqualTo(new Rect(0f, 0f, 1080f, 2148f)));
        }

        [Test]
        public void AndroidWindowInsetsProduceUiTreeRootBounds()
        {
            Type type = FindBootstrapViewType();
            Assert.That(type, Is.Not.Null, "Dvoroviki.BootstrapView must exist.");

            MethodInfo method = type.GetMethod(
                "CalculateInsetBounds",
                BindingFlags.Public | BindingFlags.Static);
            Assert.That(method, Is.Not.Null, "CalculateInsetBounds must be public and static.");

            Rect bounds = (Rect)method.Invoke(
                null,
                new object[] { 1080f, 2280f, 0f, 0f, 0f, 132f });
            Assert.That(bounds, Is.EqualTo(new Rect(0f, 0f, 1080f, 2148f)));
        }

        [Test]
        public void BottomLeftScreenPointConvertsToTopLeftGuiPoint()
        {
            Type type = FindBootstrapViewType();
            Assert.That(type, Is.Not.Null, "Dvoroviki.BootstrapView must exist.");

            MethodInfo method = type.GetMethod(
                "CalculateGuiPoint",
                BindingFlags.Public | BindingFlags.Static);
            Assert.That(method, Is.Not.Null, "CalculateGuiPoint must be public and static.");

            Vector2 point = (Vector2)method.Invoke(
                null,
                new object[] { new Vector2(540f, 411f), 2280f });
            Assert.That(point.x, Is.EqualTo(540f).Within(0.01f));
            Assert.That(point.y, Is.EqualTo(1869f).Within(0.01f));
        }

        [Test]
        public void TechnicalUrpLitShaderIsSupported()
        {
            Type type = FindBootstrapViewType();
            Assert.That(type, Is.Not.Null, "Dvoroviki.BootstrapView must exist.");

            MethodInfo method = type.GetMethod(
                "IsUsableTechnicalShader",
                BindingFlags.Public | BindingFlags.Static);
            Assert.That(method, Is.Not.Null, "IsUsableTechnicalShader must be public and static.");

            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            Assert.That(shader, Is.Not.Null, "URP/Lit must resolve in the selected Unity/URP toolchain.");
            Assert.That((bool)method.Invoke(null, new object[] { shader }), Is.True);
        }

        [Test]
        public void CounterStartsAtZeroAndTenChecksYieldTen()
        {
            Type type = FindBootstrapViewType();
            Assert.That(type, Is.Not.Null, "Dvoroviki.BootstrapView must exist.");

            GameObject host = new GameObject("BootstrapViewTestHost");
            try
            {
                Component component = host.AddComponent(type);
                PropertyInfo counter = type.GetProperty("Counter", BindingFlags.Public | BindingFlags.Instance);
                MethodInfo simulateCheck = type.GetMethod("SimulateCheck", BindingFlags.Public | BindingFlags.Instance);

                Assert.That(counter, Is.Not.Null, "Counter must be public.");
                Assert.That(simulateCheck, Is.Not.Null, "SimulateCheck must be public.");
                Assert.That((int)counter.GetValue(component), Is.EqualTo(0));

                for (int index = 0; index < 10; index++)
                {
                    simulateCheck.Invoke(component, null);
                }

                Assert.That((int)counter.GetValue(component), Is.EqualTo(10));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void BuildLabelIncludesExactApplicationVersion()
        {
            Type type = FindBootstrapViewType();
            Assert.That(type, Is.Not.Null, "Dvoroviki.BootstrapView must exist.");

            MethodInfo method = type.GetMethod("BuildLabelFor", BindingFlags.Public | BindingFlags.Static);
            Assert.That(method, Is.Not.Null, "BuildLabelFor must be public and static.");
            Assert.That(method.Invoke(null, new object[] { "dv-t001-1234-run-a" }),
                Is.EqualTo("Build: dv-t001-1234-run-a"));
        }

        [Test]
        public void Arm64TargetArchitectureContractIsAvailable()
        {
            MethodInfo parser = FindSmokeBuildMethod("ParseTargetArchitecture");
            Assert.That(parser.Invoke(null, new object[] { "ARM64" }),
                Is.EqualTo(AndroidArchitecture.ARM64));
        }

        [Test]
        public void X86TargetArchitectureRemainsAvailable()
        {
            MethodInfo parser = FindSmokeBuildMethod("ParseTargetArchitecture");
            Assert.That(parser.Invoke(null, new object[] { "X86_64" }),
                Is.EqualTo(AndroidArchitecture.X86_64));
            AssertInvocationFails(parser, new object[] { "arm64" }, "Unsupported target architecture");
        }

        [Test]
        public void OptionalArchitectureArgumentIsSingleValuedAndDefaultsToX86()
        {
            MethodInfo resolver = FindSmokeBuildMethod("ResolveSingleOptionalArgument");
            Assert.That(resolver.Invoke(
                    null,
                    new object[] { new[] { "Unity.exe" }, "-dvTargetArchitecture", "X86_64", false }),
                Is.EqualTo("X86_64"));
            Assert.That(resolver.Invoke(
                    null,
                    new object[]
                    {
                        new[] { "Unity.exe", "-dvTargetArchitecture", "ARM64" },
                        "-dvTargetArchitecture",
                        "X86_64",
                        false
                    }),
                Is.EqualTo("ARM64"));
            AssertInvocationFails(
                resolver,
                new object[]
                {
                    new[]
                    {
                        "Unity.exe", "-dvTargetArchitecture", "ARM64",
                        "-dvTargetArchitecture", "X86_64"
                    },
                    "-dvTargetArchitecture",
                    "X86_64",
                    false
                },
                "single-valued");
            AssertInvocationFails(
                resolver,
                new object[]
                {
                    new[] { "Unity.exe", "-dvTargetArchitecture", "" },
                    "-dvTargetArchitecture",
                    "X86_64",
                    false
                },
                "one non-empty value");
        }

        [Test]
        public void BuildIdentityUsesOneFormula()
        {
            MethodInfo method = FindSmokeBuildMethod("CreateBuildId");
            Assert.That(method.Invoke(
                    null,
                    new object[]
                    {
                        "1234567890abcdef1234567890abcdef12345678",
                        "physical-primary"
                    }),
                Is.EqualTo("dv-t001-12345678-physical-primary"));

            MethodInfo legacyVersion = FindSmokeBuildMethod("CreateVersionCode");
            Assert.That(legacyVersion.Invoke(
                    null,
                    new object[]
                    {
                        "1234567890abcdef1234567890abcdef12345678",
                        "legacy-run"
                    }),
                Is.EqualTo(1151890023));
        }

        [Test]
        public void PhysicalReproductionVersionCodeIsPrimaryPlusOne()
        {
            Type smokeBuild = FindSmokeBuildType();
            Type roleType = smokeBuild.GetNestedType("BuildArtifactRole", BindingFlags.NonPublic);
            Assert.That(roleType, Is.Not.Null, "BuildArtifactRole must exist.");
            MethodInfo method = smokeBuild.GetMethod(
                "CreatePhysicalVersionCode",
                BindingFlags.NonPublic | BindingFlags.Static);
            Assert.That(method, Is.Not.Null, "CreatePhysicalVersionCode must exist.");
            object primaryRole = Enum.Parse(roleType, "PhysicalPrimary");
            object reproductionRole = Enum.Parse(roleType, "PhysicalReproduction");
            string revision = "1234567890abcdef1234567890abcdef12345678";
            int primary = (int)method.Invoke(null, new[] { (object)revision, primaryRole });
            int reproduction = (int)method.Invoke(null, new[] { (object)revision, reproductionRole });
            Assert.That(reproduction, Is.EqualTo(primary + 1));
            Assert.That(primary, Is.GreaterThan(0).And.LessThan(2100000000));
        }

        [Test]
        public void Arm64BuildRequestMappingsAreExact()
        {
            MethodInfo method = FindSmokeBuildMethod("ValidateBuildRequest");
            Assert.DoesNotThrow(() => method.Invoke(
                null,
                new object[]
                {
                    "Bootstrap", "ARM64", "PhysicalPrimary", "physical-primary", "None", false
                }));
            Assert.DoesNotThrow(() => method.Invoke(
                null,
                new object[]
                {
                    "Bootstrap", "ARM64", "PhysicalPrimary", "source-check-arm64", "None", true
                }));
            Assert.DoesNotThrow(() => method.Invoke(
                null,
                new object[]
                {
                    "Bootstrap", "ARM64", "PhysicalPrimary", "failure-after-settings",
                    "AfterArm64Settings", false
                }));
            Assert.DoesNotThrow(() => method.Invoke(
                null,
                new object[]
                {
                    "Bootstrap", "ARM64", "PhysicalPrimary", "failure-before-info",
                    "BeforeWriteBuildInfo", false
                }));
        }

        [TestCase("ChalkDuel", "ARM64", "PhysicalPrimary", "physical-primary", "None", false)]
        [TestCase("Bootstrap", "X86_64", "PhysicalPrimary", "physical-primary", "None", false)]
        [TestCase("Bootstrap", "ARM64", "Legacy", "physical-primary", "None", false)]
        [TestCase("Bootstrap", "ARM64", "PhysicalPrimary", "wrong-run", "None", false)]
        public void InvalidArchitectureRoleRequestsAreRejectedBeforeBuild(
            string profile,
            string architecture,
            string role,
            string runId,
            string failure,
            bool verifySourceOnly)
        {
            MethodInfo method = FindSmokeBuildMethod("ValidateBuildRequest");
            AssertInvocationFails(
                method,
                new object[] { profile, architecture, role, runId, failure, verifySourceOnly },
                string.Empty);
        }

        [Test]
        public void ArchitectureLockRequiresExactSetAndLegacyOmission()
        {
            MethodInfo method = FindSmokeBuildMethod("ValidateArchitectureLock");
            Assert.DoesNotThrow(() => method.Invoke(
                null,
                new object[] { "X86_64", new[] { "X86_64", "ARM64" }, "ARM64", true }));
            Assert.DoesNotThrow(() => method.Invoke(
                null,
                new object[] { "X86_64", null, "X86_64", false }));
            AssertInvocationFails(
                method,
                new object[] { "X86_64", null, "X86_64", true },
                "omitted/default X86_64");
            AssertInvocationFails(
                method,
                new object[] { "X86_64", new[] { "X86_64", "X86_64" }, "X86_64", true },
                "duplicate value");
        }

        [Test]
        public void FailureAndRestorationReceiptSchemaIsPresent()
        {
            Type smokeBuild = FindSmokeBuildType();
            Type snapshot = smokeBuild.GetNestedType("BuildStateSnapshot", BindingFlags.NonPublic);
            Assert.That(snapshot, Is.Not.Null, "BuildStateSnapshot must exist.");
            Assert.That(snapshot.GetMethod("Capture", BindingFlags.Public | BindingFlags.Static), Is.Not.Null);
            Assert.That(snapshot.GetMethod("RestoreAndVerify", BindingFlags.Public | BindingFlags.Instance),
                Is.Not.Null);

            Type buildInfo = smokeBuild.GetNestedType("BuildInfo", BindingFlags.NonPublic);
            Assert.That(buildInfo, Is.Not.Null, "BuildInfo must exist.");
            foreach (string fieldName in new[]
                     {
                         "distributable", "failure_stage", "primary_error", "restoration_state",
                         "partial_apk_exists", "partial_apk_sha256", "target_architecture",
                         "artifact_role", "version_code", "requested_injected_failure",
                         "injection_reached", "reached_stage", "observed_target_architectures"
                     })
            {
                Assert.That(buildInfo.GetField(fieldName, BindingFlags.Public | BindingFlags.Instance),
                    Is.Not.Null,
                    fieldName + " must be serialized in UnityInfo.");
            }
        }

        [Test]
        public void FailureStageUsesReachedStateUnlessInjectionWasActuallyThrown()
        {
            Type smokeBuild = FindSmokeBuildType();
            MethodInfo resolver = FindSmokeBuildMethod("ResolveFailureStage");
            Assert.That(resolver.Invoke(
                    null,
                    new object[] { new InvalidOperationException("early"), "BeforeArm64Settings" }),
                Is.EqualTo("BeforeArm64Settings"));

            Type injectedType = smokeBuild.GetNestedType(
                "InjectedBuildFailureException",
                BindingFlags.NonPublic);
            Assert.That(injectedType, Is.Not.Null);
            Exception injected = (Exception)Activator.CreateInstance(
                injectedType,
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                null,
                new object[] { "AfterArm64Settings" },
                null);
            Assert.That(resolver.Invoke(null, new object[] { injected, "AfterArm64Settings" }),
                Is.EqualTo("AfterArm64Settings"));
            Assert.That(injected.Message, Is.EqualTo("Injected failure: AfterArm64Settings"));
        }

        [Test]
        public void UnityInfoSerializationPreservesNullAndLowercaseShaSemantics()
        {
            Type smokeBuild = FindSmokeBuildType();
            Type buildInfoType = smokeBuild.GetNestedType("BuildInfo", BindingFlags.NonPublic);
            Assert.That(buildInfoType, Is.Not.Null);
            MethodInfo serializer = FindSmokeBuildMethod("SerializeBuildInfo");

            object absent = Activator.CreateInstance(buildInfoType, true);
            SetPublicField(buildInfoType, absent, "state", "Failed");
            SetPublicField(buildInfoType, absent, "primary_error", "Injected failure: AfterArm64Settings");
            SetPublicField(buildInfoType, absent, "partial_apk_exists", false);
            SetPublicField(buildInfoType, absent, "partial_apk_sha256", null);
            SetPublicField(buildInfoType, absent, "distributable", false);
            SetPublicField(buildInfoType, absent, "apk_sha256", null);
            string absentJson = (string)serializer.Invoke(null, new[] { absent });
            Assert.That(absentJson, Does.Contain("\"partial_apk_sha256\": null"));
            Assert.That(absentJson, Does.Contain("\"apk_sha256\": null"));
            Assert.That(absentJson, Does.Contain("Injected failure: AfterArm64Settings"));

            string sha = new string('a', 64);
            object present = Activator.CreateInstance(buildInfoType, true);
            SetPublicField(buildInfoType, present, "partial_apk_exists", true);
            SetPublicField(buildInfoType, present, "partial_apk_sha256", sha);
            SetPublicField(buildInfoType, present, "distributable", false);
            SetPublicField(buildInfoType, present, "apk_sha256", null);
            string presentJson = (string)serializer.Invoke(null, new[] { present });
            Assert.That(presentJson, Does.Contain("\"partial_apk_sha256\": \"" + sha + "\""));

            SetPublicField(buildInfoType, present, "partial_apk_sha256", "ABC");
            AssertInvocationFails(serializer, new[] { present }, "lowercase SHA-256");
        }

        [Test]
        public void SourceAttestationAcceptsMatchingRevisionAndProject()
        {
            MethodInfo method = FindSourceAttestationMatchMethod();

            Assert.That((bool)method.Invoke(
                null,
                new object[] { "abc123", "V:/client", "abc123", "V:/client" }),
                Is.True);
        }

        [Test]
        public void SourceAttestationRejectsRevisionMismatch()
        {
            MethodInfo method = FindSourceAttestationMatchMethod();

            Assert.That((bool)method.Invoke(
                null,
                new object[] { "abc123", "V:/client", "def456", "V:/client" }),
                Is.False);
        }

        [Test]
        public void SourceAttestationRejectsProjectMismatch()
        {
            MethodInfo method = FindSourceAttestationMatchMethod();

            Assert.That((bool)method.Invoke(
                null,
                new object[] { "abc123", "V:/client", "abc123", "V:/other-client" }),
                Is.False);
        }

        private static Type FindBootstrapViewType()
        {
            return FindType("Dvoroviki.BootstrapView");
        }

        private static MethodInfo FindSourceAttestationMatchMethod()
        {
            MethodInfo method = FindSmokeBuildType().GetMethod(
                "SourceAttestationMatches",
                BindingFlags.Public | BindingFlags.Static);
            Assert.That(method, Is.Not.Null, "SourceAttestationMatches must be public and static.");
            return method;
        }

        private static Type FindSmokeBuildType()
        {
            Type type = FindType("Dvoroviki.Editor.SmokeBuild");
            Assert.That(type, Is.Not.Null, "Dvoroviki.Editor.SmokeBuild must exist.");
            return type;
        }

        private static MethodInfo FindSmokeBuildMethod(string name)
        {
            MethodInfo method = FindSmokeBuildType().GetMethod(
                name,
                BindingFlags.NonPublic | BindingFlags.Static);
            Assert.That(method, Is.Not.Null, name + " must exist.");
            return method;
        }

        private static void AssertInvocationFails(
            MethodInfo method,
            object[] arguments,
            string messageFragment)
        {
            TargetInvocationException exception = Assert.Throws<TargetInvocationException>(
                () => method.Invoke(null, arguments));
            Assert.That(exception.InnerException, Is.Not.Null);
            if (!string.IsNullOrEmpty(messageFragment))
            {
                Assert.That(exception.InnerException.Message, Does.Contain(messageFragment));
            }
        }

        private static void SetPublicField(Type type, object instance, string name, object value)
        {
            FieldInfo field = type.GetField(name, BindingFlags.Public | BindingFlags.Instance);
            Assert.That(field, Is.Not.Null, name + " field must exist.");
            field.SetValue(instance, value);
        }

        private static Type FindType(string fullName)
        {
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type type = assembly.GetType(fullName, false);
                if (type != null)
                {
                    return type;
                }
            }

            return null;
        }
    }
}
