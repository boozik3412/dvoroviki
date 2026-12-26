#nullable enable
#if UNITY_EDITOR
using System;
using System.IO;
using Dvoroviki.Headquarters.Client;
using Dvoroviki.HeadquartersDelivery.Client;
using Dvoroviki.HeadquartersDelivery.Client.Editor;
using Dvoroviki.WalkConsumer.Client;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Dvoroviki.HeadquartersDelivery.Tests.Editor
{
    public sealed class SyntheticRouteCompositionTests
    {
        [Test]
        public void SyntheticRouteFreshBuilderRetainsOriginalSceneAndBuildSettings()
        {
            string project = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string source = Path.Combine(project, B1HeroSceneBuilder.ScenePath);
            string settings = Path.Combine(project, "ProjectSettings/EditorBuildSettings.asset");
            byte[] before = File.ReadAllBytes(source), settingsBefore = File.ReadAllBytes(settings);
            string target = Path.Combine(project, HeadquartersDeliveryRoot.SyntheticScenePath);
            if (!File.Exists(target)) SyntheticRouteSceneBuilder.Build();
            Assert.Throws<IOException>(() => SyntheticRouteSceneBuilder.Build());
            Scene scene = EditorSceneManager.OpenScene(HeadquartersDeliveryRoot.SyntheticScenePath, OpenSceneMode.Additive);
            try
            {
                Assert.AreEqual(1, scene.rootCount);
                GameObject root = scene.GetRootGameObjects()[0];
                Assert.AreEqual("B2B3SyntheticRouteRoot", root.name);
                Assert.IsFalse(root.activeSelf, "An explicit fixture/interactive activation is required.");
                Assert.IsTrue(root.GetComponent<HeadquartersDeliveryRoot>().IsHeroScene);
                Assert.IsTrue(root.GetComponent<HeadquartersDeliveryRoot>().IsSyntheticWalkScene);
                Assert.IsNotNull(root.GetComponent<HeadquartersB0View>());
                Assert.IsNotNull(root.GetComponent<WalkConsumerDemoRoot>());
                Assert.IsNotNull(root.GetComponent<SyntheticEventPreview>());
            }
            finally { EditorSceneManager.CloseScene(scene, true); }
            CollectionAssert.AreEqual(before, File.ReadAllBytes(source));
            CollectionAssert.AreEqual(settingsBefore, File.ReadAllBytes(settings));
        }

        [Test]
        public void SyntheticRouteDuelStoreUsesSameOwnedNamespaceAndRefusesForeignSlot()
        {
            string root = WalkConsumerDemoRoot.ValidateOwnedRoot(Path.Combine(Application.temporaryCachePath,
                "DV-WALK-CONSUMER001-" + Guid.NewGuid().ToString("N")));
            try
            {
                var a = new LocalChalkDuelSaveStore(root, "A", true, true);
                var b = new LocalChalkDuelSaveStore(root, "B", true, true);
                a.Write("{\"test_payload\":true}");
                Assert.IsTrue(a.TryRead(out string? json)); Assert.AreEqual("{\"test_payload\":true}", json);
                Assert.IsFalse(b.TryRead(out _));
                byte[] raw = File.ReadAllBytes(Path.Combine(root, "chalk-duel-A.json"));
                File.WriteAllBytes(Path.Combine(root, "chalk-duel-B.json"), raw);
                Assert.Throws<InvalidDataException>(() => b.TryRead(out _));
                CollectionAssert.AreEqual(raw, File.ReadAllBytes(Path.Combine(root, "chalk-duel-B.json")));
                Assert.Throws<System.Security.SecurityException>(() => new LocalChalkDuelSaveStore(Path.Combine(root, "child"), "A", true, true));
            }
            finally
            {
                if (WalkConsumerDemoRoot.ValidateOwnedRoot(root) != root) throw new IOException("Fixture root changed.");
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }
    }
}
#endif
