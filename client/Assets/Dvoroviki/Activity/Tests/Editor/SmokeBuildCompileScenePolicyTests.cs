#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Dvoroviki.Activity.Client.Tests.Editor
{
    public sealed class SmokeBuildCompileScenePolicyTests
    {
        private const string Bootstrap = "Assets/Dvoroviki/Scenes/Bootstrap.unity";
        private const string Headquarters = "Assets/Dvoroviki/Headquarters/Scenes/HeadquartersB0.unity";
        private const string Chalk = "Assets/Dvoroviki/Arenas/ChalkDuel/Scenes/ChalkDuelTechnical.unity";
        private const string RunId = "measure001-compile-only-03";

        [Test]
        public void ActualValidatorAcceptsExactCompileThreeAndPreservesProjectBytes()
        {
            string project = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string settings = Path.Combine(project, "ProjectSettings", "ProjectSettings.asset");
            string buildSettings = Path.Combine(project, "ProjectSettings", "EditorBuildSettings.asset");
            byte[] beforeSettings = File.ReadAllBytes(settings);
            byte[] beforeBuildSettings = File.ReadAllBytes(buildSettings);
            EditorBuildSettingsScene[] configured = EditorBuildSettings.scenes;
            Assert.AreEqual(3, configured.Length);
            for (int i = 0; i < 3; i++)
            {
                Assert.IsTrue(configured[i].enabled);
                Assert.AreEqual(new[] { Bootstrap, Headquarters, Chalk }[i], configured[i].path);
            }
            Validate(configured, "Bootstrap", "X86_64", "Legacy", "None", RunId);
            CollectionAssert.AreEqual(beforeSettings, File.ReadAllBytes(settings));
            CollectionAssert.AreEqual(beforeBuildSettings, File.ReadAllBytes(buildSettings));

            string source = File.ReadAllText(Path.Combine(Application.dataPath, "Dvoroviki", "Editor",
                "SmokeBuild.cs"));
            Assert.That(source, Does.Contain("scenes = new[] { ScenePath }"),
                "The actual BuildPlayerOptions must still build Bootstrap alone.");
            Assert.That(source, Does.Contain("options.scenes = new[] { DiagnosticsScenePath }"),
                "Only the explicit diagnostics profile may replace BuildPlayerOptions scenes.");
            Assert.That(source, Does.Contain(
                "ValidateProjectInternal(buildProfile, targetArchitectureName, artifactRoleName,"),
                "BuildAndroid must call the actual selector-aware validator.");
            Assert.AreEqual(2, Regex.Matches(source, @"ValidateProjectInternal\(\);").Count,
                "Prepare and Validate must keep their strict no-selector call sites.");
        }

        [Test]
        public void DefaultAndPhysicalSelectorsStillRequireOneBootstrapScene()
        {
            EditorBuildSettingsScene[] strict = { new EditorBuildSettingsScene(Bootstrap, true) };
            Validate(strict, null, null, null, null, null);
            Validate(strict, "Bootstrap", "ARM64", "PhysicalPrimary", "None", "physical-primary");
            Validate(strict, "Bootstrap", "ARM64", "PhysicalReproduction", "None",
                "physical-reproduction");
            Validate(strict, "Bootstrap", "X86_64", "Legacy", "None", "other-run");
            Reject(strict, "MeasuredActivityDiagnostics", "ARM64", "Diagnostics", "None",
                "diagnostics-arm64");

            EditorBuildSettingsScene[] exact = ExactThree();
            Reject(exact, null, null, null, null, null);
            Reject(exact, "ChalkDuel", "X86_64", "Legacy", "None", RunId);
            Reject(exact, "Bootstrap", "ARM64", "Legacy", "None", RunId);
            Reject(exact, "Bootstrap", "X86_64", "PhysicalPrimary", "None", RunId);
            Reject(exact, "Bootstrap", "X86_64", "PhysicalReproduction", "None", RunId);
            Reject(exact, "Bootstrap", "X86_64", "Legacy", "AfterArm64Settings", RunId);
            Reject(exact, "Bootstrap", "X86_64", "Legacy", "None", "measure001-compile-only-03-extra");
            Reject(exact, "Bootstrap", "X86_64", "Legacy", "None", "measure001-compile-only-02");
            Validate(exact, "MeasuredActivityDiagnostics", "ARM64", "Diagnostics", "None",
                "diagnostics-arm64");
        }

        [Test]
        public void CompileSelectorRejectsDisabledReorderedExtraMissingAndWrongScene()
        {
            for (int i = 0; i < 3; i++)
            {
                EditorBuildSettingsScene[] disabled = ExactThree();
                disabled[i] = new EditorBuildSettingsScene(disabled[i].path, false);
                RejectCompile(disabled);
            }
            EditorBuildSettingsScene[] reversed = { new EditorBuildSettingsScene(Bootstrap, true),
                new EditorBuildSettingsScene(Chalk, true),
                new EditorBuildSettingsScene(Headquarters, true) };
            RejectCompile(reversed);
            RejectCompile(new[] { new EditorBuildSettingsScene(Bootstrap, true),
                new EditorBuildSettingsScene(Headquarters, true) });
            RejectCompile(new[] { new EditorBuildSettingsScene(Bootstrap, true),
                new EditorBuildSettingsScene(Headquarters, true),
                new EditorBuildSettingsScene(Chalk, true),
                new EditorBuildSettingsScene("Assets/Extra.unity", true) });
            RejectCompile(new[] { new EditorBuildSettingsScene(Bootstrap, true),
                new EditorBuildSettingsScene(Headquarters, true),
                new EditorBuildSettingsScene(Headquarters, true) });
            RejectCompile(new[] { new EditorBuildSettingsScene(Bootstrap, true),
                new EditorBuildSettingsScene("Assets/Dvoroviki/StoriesPuzzles/Scenes/Other.unity", true),
                new EditorBuildSettingsScene(Chalk, true) });
        }

        private static EditorBuildSettingsScene[] ExactThree() => new[]
        {
            new EditorBuildSettingsScene(Bootstrap, true),
            new EditorBuildSettingsScene(Headquarters, true),
            new EditorBuildSettingsScene(Chalk, true)
        };

        private static void RejectCompile(EditorBuildSettingsScene[] scenes) =>
            Reject(scenes, "Bootstrap", "X86_64", "Legacy", "None", RunId);

        private static void Reject(EditorBuildSettingsScene[] scenes, string? profile,
            string? architecture, string? role, string? failure, string? runId)
        {
            Assert.Throws<InvalidOperationException>(() =>
                Validate(scenes, profile, architecture, role, failure, runId));
        }

        private static void Validate(EditorBuildSettingsScene[] scenes, string? profile,
            string? architecture, string? role, string? failure, string? runId)
        {
            Type? smoke = AppDomain.CurrentDomain.GetAssemblies()
                .Select(assembly => assembly.GetType("Dvoroviki.Editor.SmokeBuild", false))
                .FirstOrDefault(type => type != null);
            Assert.IsNotNull(smoke, "Actual SmokeBuild Editor assembly must be loaded.");
            MethodInfo? validator = smoke!.GetMethod("ValidateBuildScenesForRequest",
                BindingFlags.Static | BindingFlags.NonPublic);
            Assert.IsNotNull(validator, "Invoke the production validator, not a duplicate model.");
            try { validator!.Invoke(null, new object?[] { scenes, profile, architecture, role, failure, runId }); }
            catch (TargetInvocationException error) when (error.InnerException != null)
            {
                ExceptionDispatchInfo.Capture(error.InnerException).Throw();
                throw;
            }
        }
    }
}
