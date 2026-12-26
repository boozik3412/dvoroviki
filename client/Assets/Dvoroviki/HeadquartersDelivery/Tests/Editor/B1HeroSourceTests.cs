#nullable enable
using System;
using System.IO;
using Dvoroviki.HeadquartersDelivery.Client;
using Dvoroviki.HeadquartersDelivery.Client.Editor;
using Dvoroviki.Headquarters.Client;
using Dvoroviki.ImpulseRuntime;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Dvoroviki.HeadquartersDelivery.Tests.Editor
{
    public sealed class B1HeroSourceTests
    {
        [Test]
        public void HeroSavesStayInTheirOwnFreshOutputRoot()
        {
            string project = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            string owned = Path.Combine(project, "builds", "DV-B1-HERO001", "saves", "source-check");
            Assert.AreEqual(owned, HeadquartersDeliveryRoot.ResolveHeroSaveRoot(owned));
            string old = Path.Combine(project, "builds", "DV-B1B3-LOCAL-ROUTE", "saves", "source-check");
            Assert.Throws<ArgumentException>(() => HeadquartersDeliveryRoot.ResolveHeroSaveRoot(old));
            Assert.Throws<ArgumentException>(() => HeadquartersDeliveryRoot.ResolveOwnedSaveRoot(owned));
            Assert.Throws<ArgumentException>(() => HeadquartersDeliveryRoot.ResolveHeroSaveRoot(project));
        }

        [Test]
        public void DuelStoreSelectsOnlyTheExplicitOldOrHeroSaveRoot()
        {
            string project = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            string old = Path.Combine(project, "builds", "DV-B1B3-LOCAL-ROUTE", "saves",
                "source-only-check");
            string hero = Path.Combine(project, "builds", "DV-B1-HERO001", "saves",
                "source-only-check");
            Assert.IsNotNull(new LocalChalkDuelSaveStore(old, "A"));
            Assert.IsNotNull(new LocalChalkDuelSaveStore(hero, "A", true));
            Assert.Throws<ArgumentException>(() => new LocalChalkDuelSaveStore(hero, "A"));
            Assert.Throws<ArgumentException>(() => new LocalChalkDuelSaveStore(old, "A", true));
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                new LocalChalkDuelSaveStore(hero, "C", true));
        }

        [Test]
        public void MissingOrOldPreviewAssetCannotSilentlyBecomeB1Hero()
        {
            Assert.Throws<InvalidDataException>(() => B1HeroSceneBuilder.ValidateFullHero(null));
            const string oldBinding =
                "Assets/Dvoroviki/ImpulseRuntime/Art/Derived/Impulse_Neutral_Binding.asset";
            ImpulseNeutralBinding old =
                AssetDatabase.LoadAssetAtPath<ImpulseNeutralBinding>(oldBinding) ??
                throw new InvalidDataException("Accepted static preview binding is missing.");
            Assert.IsTrue(old.TryValidate(out string reason), reason);
            Assert.Throws<InvalidDataException>(() => B1HeroSceneBuilder.ValidateFullHero(old));
        }

        [Test]
        public void OldTextureCannotBypassOwnedPinnedHeroContent()
        {
            var foreign = new B1HeroContentInstaller.PinnedTexture(
                "Assets/Dvoroviki/ImpulseRuntime/Art/textures/skin_albedo_000.png_68ff1f4cb4.png",
                2326629,
                "68ff1f4cb46f5d0e003da2cbaa1b8497e56993ec07edb5465056e83f340f15e3");
            Assert.Throws<InvalidDataException>(() =>
                B1HeroContentInstaller.InstallFresh(foreign, foreign, foreign));
            Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<ImpulseNeutralBinding>(
                B1HeroSceneBuilder.BindingPath),
                "Negative import must leave the already built B1 binding intact.");
        }

        [Test]
        public void SameSizeSkinInputWithWrongPinFailsBeforeAssetMutation()
        {
            string? path = Environment.GetEnvironmentVariable("DV_B1_HERO001_ALBEDO_ASSET_PATH");
            string? length = Environment.GetEnvironmentVariable("DV_B1_HERO001_ALBEDO_BYTES");
            if (string.IsNullOrWhiteSpace(path) || !long.TryParse(length,
                    out long bytes) || bytes < 1)
                throw new InvalidDataException("Exact B1 negative-test input is required.");
            var wrong = new B1HeroContentInstaller.PinnedTexture(
                path, bytes, new string('0', 64));
            Assert.Throws<InvalidDataException>(() =>
                B1HeroContentInstaller.InstallFresh(wrong, wrong, wrong));
            Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<ImpulseNeutralBinding>(
                B1HeroSceneBuilder.BindingPath));
        }

        [Test]
        public void InstalledSkinTextureChannelsKeepTheirDeclaredColorSpace()
        {
            Material skin = AssetDatabase.LoadAssetAtPath<Material>(
                B1HeroContentInstaller.SkinMaterialPath) ??
                throw new InvalidDataException("Installed B1 skin material is missing.");
            string? albedoPath = Environment.GetEnvironmentVariable(
                "DV_B1_HERO001_ALBEDO_ASSET_PATH");
            string? roughnessPath = Environment.GetEnvironmentVariable(
                "DV_B1_HERO001_ROUGHNESS_ASSET_PATH");
            string? maskPath = Environment.GetEnvironmentVariable(
                "DV_B1_HERO001_MASK_ASSET_PATH");
            if (string.IsNullOrWhiteSpace(albedoPath) ||
                string.IsNullOrWhiteSpace(roughnessPath) ||
                string.IsNullOrWhiteSpace(maskPath))
                throw new InvalidDataException("Exact B1 texture asset paths are required.");
            Assert.AreEqual(albedoPath, AssetDatabase.GetAssetPath(skin.GetTexture("_BaseMap")));
            Assert.AreEqual(roughnessPath,
                AssetDatabase.GetAssetPath(skin.GetTexture("_RoughnessMap")));
            TextureImporter albedo = AssetImporter.GetAtPath(albedoPath) as TextureImporter ??
                throw new InvalidDataException("B1 albedo importer is missing.");
            TextureImporter roughness = AssetImporter.GetAtPath(roughnessPath) as TextureImporter ??
                throw new InvalidDataException("B1 roughness importer is missing.");
            TextureImporter mask = AssetImporter.GetAtPath(maskPath) as TextureImporter ??
                throw new InvalidDataException("B1 mask importer is missing.");
            Assert.IsTrue(albedo.sRGBTexture);
            Assert.IsFalse(roughness.sRGBTexture);
            Assert.IsFalse(mask.sRGBTexture);
            Assert.AreEqual(1f, skin.GetFloat("_UseBaseMap"));
            Assert.AreEqual(1f, skin.GetFloat("_UseRoughnessMap"));
        }

        [Test]
        public void SavedB1SceneHasOwnedHeroAndUnchangedRouteComponents()
        {
            ImpulseNeutralBinding binding =
                AssetDatabase.LoadAssetAtPath<ImpulseNeutralBinding>(B1HeroSceneBuilder.BindingPath) ??
                throw new InvalidDataException("Installed B1 binding is missing.");
            B1HeroSceneBuilder.ValidateFullHero(binding);
            Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<SceneAsset>(B1HeroSceneBuilder.ScenePath));
            Scene previous = SceneManager.GetActiveScene();
            Scene scene = EditorSceneManager.OpenScene(B1HeroSceneBuilder.ScenePath,
                OpenSceneMode.Additive);
            try
            {
                GameObject[] roots = scene.GetRootGameObjects();
                Assert.AreEqual(1, roots.Length);
                Assert.AreEqual("B1HeroRoot", roots[0].name);
                HeadquartersDeliveryRoot delivery =
                    roots[0].GetComponent<HeadquartersDeliveryRoot>();
                HeadquartersB0View view = roots[0].GetComponent<HeadquartersB0View>();
                Assert.IsNotNull(delivery);
                Assert.IsNotNull(view);
                Assert.IsTrue(delivery.IsHeroScene);
                SerializedProperty? slot = new SerializedObject(view)
                    .FindProperty("neutralPreviewBinding");
                Assert.IsNotNull(slot);
                Assert.AreEqual(B1HeroSceneBuilder.BindingPath,
                    AssetDatabase.GetAssetPath(slot!.objectReferenceValue));
            }
            finally
            {
                if (previous.IsValid() && previous.isLoaded)
                    SceneManager.SetActiveScene(previous);
                if (scene.IsValid() && scene.isLoaded)
                    EditorSceneManager.CloseScene(scene, true);
            }
        }
    }
}
