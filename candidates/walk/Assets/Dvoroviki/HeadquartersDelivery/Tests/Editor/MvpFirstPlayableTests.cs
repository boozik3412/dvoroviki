#nullable enable
using System;
using System.IO;
using Dvoroviki.Headquarters.Client;
using Dvoroviki.HeadquartersDelivery.Client;
using Dvoroviki.HeadquartersDelivery.Client.Editor;
using Dvoroviki.WalkConsumer.Client;
using NUnit.Framework;
using UnityEditor;

namespace Dvoroviki.HeadquartersDelivery.Tests.Editor
{
    public sealed class MvpFirstPlayableTests
    {
        [Test]
        public void MvpFirstPlayableFreshSceneAndProfileRoundTrip()
        {
            MvpFirstPlayableBuild.PrepareScene();
            Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<SceneAsset>(MvpFirstPlayableBuild.ScenePath));
            string root = MvpLocalState.ValidateRoot(Path.Combine(MvpLocalState.BaseRoot, "proof-" + Guid.NewGuid().ToString("N")));
            Assert.AreEqual(SyntheticProfileSlot.A, MvpLocalState.LoadProfile(root));
            MvpLocalState.SaveProfile(root, SyntheticProfileSlot.B);
            Assert.AreEqual(SyntheticProfileSlot.B, MvpLocalState.LoadProfile(root));
            MvpLocalState.SaveProfile(root, SyntheticProfileSlot.A);
            Assert.AreEqual(SyntheticProfileSlot.A, MvpLocalState.LoadProfile(root));
            Assert.Throws<IOException>(() => MvpLocalState.ValidateRoot(Path.Combine(root, "outside")));
        }

        [Test]
        public void MvpFirstPlayableCorruptSelectionIsPreserved()
        {
            string root = MvpLocalState.ValidateRoot(Path.Combine(MvpLocalState.BaseRoot, "proof-" + Guid.NewGuid().ToString("N")));
            Directory.CreateDirectory(root);
            string file = Path.Combine(root, "selected-profile.txt"); File.WriteAllText(file, "foreign");
            Assert.Throws<InvalidDataException>(() => MvpLocalState.LoadProfile(root));
            Assert.Throws<InvalidDataException>(() => MvpLocalState.SaveProfile(root, SyntheticProfileSlot.A));
            Assert.AreEqual("foreign", File.ReadAllText(file));
        }
    }
}
