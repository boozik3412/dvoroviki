#nullable enable
using System;
using System.IO;
using System.Reflection;
using Dvoroviki.Headquarters.Client;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Dvoroviki.Headquarters.Tests.Editor
{
    public sealed class HeadquartersB0CompositionTests
    {
        [Test]
        public void PinnedAssetBuildsAllAcceptedRulesWithoutTestFixtureDefaults()
        {
            TextAsset asset = AssetDatabase.LoadAssetAtPath<TextAsset>(HeadquartersB0Composition.BaselineAssetPath);
            Assert.IsNotNull(asset, "The pinned baseline TextAsset must be imported before Editor proof.");
            Assert.IsTrue(HeadquartersB0Composition.TryBuildRules(asset.bytes, out HeadquartersRules? rules,
                out HeadquartersFailure failure));
            Assert.AreEqual(HeadquartersFailure.None, failure);
            Assert.IsNotNull(rules);
            Assert.AreEqual("balance-0.1.0", rules!.ProgressionRules.Version);
            Assert.AreEqual(30, rules.ProgressionRules.Hero.MaxLevel);
            Assert.AreEqual(100, rules.ProgressionRules.Hero.XpCoefficient);
            Assert.AreEqual(80, rules.ProgressionRules.Hero.PrimarySharePercent);
            Assert.AreEqual(3, rules.ProgressionRules.Steps.Bands.Count);
            Assert.AreEqual(3000, rules.ProgressionRules.Steps.Bands[0].Count);
            Assert.AreEqual(10, rules.ProgressionRules.Steps.XpDivisor);
            Assert.AreEqual(100, rules.ProgressionRules.Steps.SparksDivisor);
            CollectionAssert.AreEqual(new long[] { 80, 50, 30 }, rules.ProgressionRules.Stories.Xp);
            Assert.AreEqual(40, rules.ProgressionRules.Puzzles.Xp);
            Assert.AreEqual(0, rules.ProgressionRules.Care.Xp);
            Assert.AreEqual(0, rules.ProgressionRules.Care.Sparks);
            Assert.AreEqual(10, rules.ProgressionRules.Care.TrustDailyCap);
            Assert.AreEqual(0, rules.NeedMinimum); Assert.AreEqual(100, rules.NeedMaximum);
            Assert.AreEqual(70, rules.InitialNeed); Assert.AreEqual(TimeSpan.FromMinutes(10), rules.ScreenDecayPeriod);
            Assert.AreEqual(1, rules.ScreenDecayAmount);
            Assert.AreEqual(TimeSpan.FromHours(1), rules.OfflineRecoveryAfter);
            Assert.AreEqual(60, rules.OfflineSatietyFloor); Assert.AreEqual(80, rules.OfflineEnergyTarget);
            Assert.AreEqual(70, rules.OfflineMoodFloor);
            Assert.AreEqual(20, rules.FeedIncrease); Assert.AreEqual(20, rules.PlayIncrease);
            Assert.AreEqual(10, rules.CleanIncrease); Assert.AreEqual(100, rules.RestTarget);
            Assert.AreEqual(2, rules.TrustPerUniqueAction); Assert.AreEqual(6, rules.CareTrustDailyCap);
            CollectionAssert.AreEqual(new[] { 20, 60, 120 }, rules.TrustMilestones);
        }

        [Test]
        public void MissingTamperedAndOversizeBaselineNeverCreatesRules()
        {
            Assert.IsFalse(HeadquartersB0Composition.TryBuildRules(null, out _, out HeadquartersFailure missing));
            Assert.AreEqual(HeadquartersFailure.UnsupportedSchema, missing);
            TextAsset asset = AssetDatabase.LoadAssetAtPath<TextAsset>(HeadquartersB0Composition.BaselineAssetPath);
            Assert.IsNotNull(asset);
            byte[] damaged = (byte[])asset.bytes.Clone(); damaged[damaged.Length - 1] ^= 1;
            Assert.IsFalse(HeadquartersB0Composition.TryBuildRules(damaged, out HeadquartersRules? invalid,
                out HeadquartersFailure altered));
            Assert.IsNull(invalid); Assert.AreEqual(HeadquartersFailure.UnsupportedSchema, altered);
            Assert.IsFalse(HeadquartersB0Composition.TryBuildRules(new byte[8193], out _, out _));
        }

        [Test]
        public void RootResolverRejectsRelativePathAndDoesNotCreateFixtureDirectories()
        {
            Assert.IsFalse(HeadquartersB0Composition.TryResolveDemoRoot("relative", out _));
            string unused = Path.Combine(Path.GetTempPath(), "owned-b0-composition-test-" + Guid.NewGuid().ToString("N"));
            Assert.IsFalse(Directory.Exists(unused));
            Assert.IsTrue(HeadquartersB0Composition.TryResolveDemoRoot(unused, out string derived));
            Assert.AreEqual(Path.Combine(unused, HeadquartersB0Composition.DemoDirectoryName), derived);
            Assert.IsFalse(Directory.Exists(unused), "Resolving a root may not perform runtime I/O.");
        }

        [Test]
        public void BuilderReferencesArePureSerializedInputsAndRequireImportedV4()
        {
            TextAsset baseline = AssetDatabase.LoadAssetAtPath<TextAsset>(HeadquartersB0Composition.BaselineAssetPath);
            Sprite courtyard = AssetDatabase.LoadAssetAtPath<Sprite>(
                "Assets/Dvoroviki/Headquarters/Art/ModernCourtyardV4.png");
            Assert.IsNotNull(baseline); Assert.IsNotNull(courtyard);
            var root = new GameObject("OwnedCompositionReferenceTest"); root.SetActive(false);
            try
            {
                HeadquartersB0View view = root.AddComponent<HeadquartersB0View>();
                HeadquartersB0Composition composer = root.AddComponent<HeadquartersB0Composition>();
                composer.BindReferences(view, baseline, courtyard);
                var serialized = new SerializedObject(composer);
                Assert.AreSame(view, serialized.FindProperty("view").objectReferenceValue);
                Assert.AreSame(baseline, serialized.FindProperty("baseline").objectReferenceValue);
                Assert.AreSame(courtyard, serialized.FindProperty("courtyardV4").objectReferenceValue);
                Assert.IsFalse(view.IsComposed, "Editor reference binding must not initialize a hero or save.");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        [Test]
        public void ActualBuilderSaveCallPathUsesFixedAssetsRelativePathAndRejectsFalse()
        {
            Type? builder = null;
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
                if (assembly.GetName().Name == "Dvoroviki.Headquarters.Editor")
                    builder = assembly.GetType("Dvoroviki.Headquarters.Client.Editor.HeadquartersB0SceneBuilder");
            Assert.IsNotNull(builder, "Editor-only scene builder assembly must be imported.");
            MethodInfo? save = builder!.GetMethod("SavePinnedScene", BindingFlags.Public | BindingFlags.Static);
            Assert.IsNotNull(save, "Build must use the pinned SavePinnedScene call path.");
            string? capturedPath = null; bool? capturedCopy = null; int calls = 0;
            Func<Scene, string, bool, bool> failedSaver = (scene, path, copy) =>
            {
                calls++; capturedPath = path; capturedCopy = copy; return false;
            };
            TargetInvocationException error = Assert.Throws<TargetInvocationException>(() =>
                save!.Invoke(null, new object[] { default(Scene), failedSaver }));
            Assert.IsInstanceOf<IOException>(error.InnerException);
            Assert.AreEqual(1, calls);
            Assert.IsNotNull(capturedPath);
            Assert.AreEqual("Assets/Dvoroviki/Headquarters/Scenes/HeadquartersB0.unity", capturedPath);
            Assert.IsFalse(Path.IsPathFullyQualified(capturedPath!));
            Assert.AreEqual(false, capturedCopy);
            Func<Scene, string, bool, bool> successfulSaver = (scene, path, copy) =>
            {
                Assert.AreEqual(capturedPath, path); Assert.IsFalse(copy); return true;
            };
            Assert.DoesNotThrow(() => save!.Invoke(null, new object[] { default(Scene), successfulSaver }));
        }
    }
}
