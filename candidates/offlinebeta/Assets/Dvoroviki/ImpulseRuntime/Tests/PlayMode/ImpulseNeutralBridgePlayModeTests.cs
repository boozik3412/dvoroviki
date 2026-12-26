#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using Dvoroviki.Headquarters;
using Dvoroviki.Headquarters.Client;
using Dvoroviki.Progression;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Dvoroviki.ImpulseRuntime.Tests.PlayMode
{
    public sealed class ImpulseNeutralBridgePlayModeTests
    {
        [UnityTest]
        public IEnumerator BoundModelUsesTheG3RectAndKeepsCareProfilesAndReopen()
        {
            var fixture = new Fixture();
            try
            {
                fixture.CreateView(withBinding: true);
                fixture.Controller.CompleteReveal();
                yield return null;
                yield return null; // Test Runner does not evoke WaitForEndOfFrame in batchmode.
                yield return null;
                ImpulseNeutralPreviewBridge bridge = fixture.Bridge;
                Assert.IsTrue(fixture.View.LayoutFits);
                Assert.IsTrue(bridge.IsReady, bridge.FailureCode);
                Assert.IsTrue(bridge.HasOwnedCamera && bridge.HasOwnedTarget && bridge.HasOwnedRig);
                Assert.IsFalse(fixture.Silhouette.gameObject.activeSelf);
                RawImage image = bridge.GetComponent<RawImage>();
                Assert.IsTrue(image.enabled && image.texture is RenderTexture);
                Assert.IsFalse(image.raycastTarget);
                AssertG3Rect(fixture, HeadquartersV2Profile.GalaxyS26Ultra, 1f);

                HeroId firstHero = fixture.Controller.State.Snapshot!.HeroId;
                fixture.View.OpenCare();
                Assert.AreEqual(HeadquartersG3Panel.Care, fixture.View.OpenPanel);
                Assert.IsTrue(fixture.Controller.ApplyCare(CareKind.Feed));
                fixture.View.ClosePanel();
                Assert.AreEqual(1, fixture.Controller.State.Snapshot!.CareEventCount);
                Assert.IsTrue(bridge.IsReady, "Care must not recreate a static model every render.");

                fixture.Controller.SelectProfile(SyntheticProfileSlot.B);
                fixture.Controller.CompleteReveal();
                yield return null;
                yield return null;
                yield return null;
                Assert.IsTrue(bridge.IsReady, bridge.FailureCode);
                Assert.AreNotEqual(firstHero, fixture.Controller.State.Snapshot!.HeroId);
                fixture.Controller.SelectProfile(SyntheticProfileSlot.A);
                yield return null;
                yield return null;
                yield return null;
                Assert.AreEqual(firstHero, fixture.Controller.State.Snapshot!.HeroId);
                Assert.AreEqual(1, fixture.Controller.State.Snapshot.CareEventCount);
                Assert.IsTrue(bridge.IsReady, bridge.FailureCode);

                fixture.DestroyView();
                yield return null;
                fixture.CreateView(withBinding: true);
                yield return null;
                yield return null;
                yield return null;
                Assert.AreEqual(firstHero, fixture.Controller.State.Snapshot!.HeroId);
                Assert.AreEqual(1, fixture.Controller.State.Snapshot.CareEventCount);
                Assert.IsTrue(fixture.Bridge.IsReady, fixture.Bridge.FailureCode);
                AssertG3Rect(fixture, HeadquartersV2Profile.GalaxyS26Ultra, 1f);
            }
            finally { fixture.Dispose(); }
            yield return null;
        }

        [UnityTest]
        public IEnumerator MissingInvalidBindingAndNoHeroUseTheExistingFallbackGate()
        {
            var fixture = new Fixture(missingProfileB: true);
            ImpulseNeutralBinding invalid = ScriptableObject.CreateInstance<ImpulseNeutralBinding>();
            try
            {
                fixture.CreateView(withBinding: true);
                fixture.Controller.CompleteReveal();
                yield return null;
                yield return null;
                yield return null;
                Assert.IsTrue(fixture.Bridge.IsReady, fixture.Bridge.FailureCode);

                fixture.Controller.SelectProfile(SyntheticProfileSlot.B);
                Assert.IsNull(fixture.Controller.State.Snapshot);
                Assert.IsFalse(fixture.Silhouette.gameObject.activeSelf);
                Assert.IsFalse(fixture.Bridge.gameObject.activeSelf);
                Assert.IsFalse(fixture.Bridge.HasOwnedRig || fixture.Bridge.HasOwnedTarget ||
                    fixture.Bridge.HasOwnedCamera);

                fixture.Controller.SelectProfile(SyntheticProfileSlot.A);
                fixture.View.SetNeutralPreviewBinding(invalid);
                Assert.IsTrue(fixture.Silhouette.gameObject.activeSelf);
                Assert.IsFalse(fixture.Bridge.gameObject.activeSelf);
                Assert.IsFalse(fixture.Bridge.HasOwnedRig || fixture.Bridge.HasOwnedTarget ||
                    fixture.Bridge.HasOwnedCamera);
                fixture.View.SetNeutralPreviewBinding(null);
                Assert.IsTrue(fixture.Silhouette.gameObject.activeSelf);
                Assert.IsFalse(fixture.Bridge.HasOwnedTarget);
            }
            finally
            {
                fixture.Dispose();
                UnityEngine.Object.Destroy(invalid);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator AllSixProfilesAt100And150PercentKeepTheSameHeroSlotRect()
        {
            var fixture = new Fixture();
            try
            {
                fixture.CreateView(withBinding: false);
                fixture.Controller.CompleteReveal();
                foreach (HeadquartersV2Profile profile in Enum.GetValues(typeof(HeadquartersV2Profile)))
                {
                    foreach (float scale in new[] { 1f, 1.5f })
                    {
                        HeadquartersG3Layout layout = HeadquartersG3Layout.For(profile, scale);
                        fixture.View.ConfigureLayoutSimulation(profile,
                            new Rect(0f, layout.SafeTop, layout.Width,
                                layout.Height - layout.SafeTop - layout.SafeBottom), scale);
                        yield return null;
                        Assert.IsTrue(fixture.View.LayoutFits, profile + " at " + scale);
                        AssertG3Rect(fixture, profile, scale);
                        Assert.IsTrue(fixture.Silhouette.gameObject.activeSelf);
                        Assert.IsFalse(fixture.Bridge.gameObject.activeSelf);
                        Assert.IsFalse(fixture.Bridge.HasOwnedTarget);
                    }
                }
            }
            finally { fixture.Dispose(); }
            yield return null;
        }

        [UnityTest]
        public IEnumerator Home29FullBodyFrameIncludesAllRenderersAndPreservesExplicitRetry()
        {
            var fixture = new Fixture();
            try
            {
                fixture.CreateView(withBinding: true, fullBodyFraming: true);
                ImpulseNeutralPreviewBridge bridge = fixture.Bridge;
                bridge.ConfigureFullBodyFraming(true);
                fixture.Controller.CompleteReveal();
                yield return null; yield return null; yield return null;
#if UNITY_EDITOR
                TestContext.WriteLine("Home29 preview prepare: " + bridge.FailureCode + "\n" + bridge.LastFailureDetailsForTests);
                Assert.IsTrue(bridge.IsReady, bridge.FailureCode + "\n" + bridge.LastFailureDetailsForTests);
#else
                Assert.IsTrue(bridge.IsReady, bridge.FailureCode);
#endif
                Assert.AreEqual("static_neutral_fullbody", bridge.PresentationMode);
                const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                Camera camera = (Camera)typeof(ImpulseNeutralPreviewBridge).GetField("previewCamera", flags)!.GetValue(bridge)!;
                GameObject rig = (GameObject)typeof(ImpulseNeutralPreviewBridge).GetField("rig", flags)!.GetValue(bridge)!;
                MeshRenderer[] renderers = rig.GetComponentsInChildren<MeshRenderer>(true);
                Assert.AreEqual(2, renderers.Length);
                foreach (MeshRenderer renderer in renderers)
                {
                    Bounds bounds = renderer.bounds;
                    foreach (float x in new[] { bounds.min.x, bounds.max.x })
                        foreach (float y in new[] { bounds.min.y, bounds.max.y })
                            foreach (float z in new[] { bounds.min.z, bounds.max.z })
                            {
                                Vector3 projected = camera.WorldToViewportPoint(new Vector3(x, y, z));
                                Assert.That(projected.x, Is.InRange(0f, 1f)); Assert.That(projected.y, Is.InRange(0f, 1f));
                                Assert.Greater(projected.z, camera.nearClipPlane); Assert.Less(projected.z, camera.farClipPlane);
                            }
                }
                bridge.ConfigureFullBodyFraming(true);
                Assert.AreSame(camera, typeof(ImpulseNeutralPreviewBridge).GetField("previewCamera", flags)!.GetValue(bridge),
                    "Idempotent same framing does not recreate owned render resources.");
#if UNITY_EDITOR
                bridge.InjectRenderFailureOnceForTests(); bridge.HideAndRelease(); bridge.Show(true);
                yield return null; yield return null; yield return null;
                Assert.IsTrue(bridge.RequiresExplicitRetry);
                bridge.ConfigureFullBodyFraming(false);
                Assert.IsTrue(bridge.RequiresExplicitRetry, "Framing is not a new retry authorization.");
                Assert.IsFalse(bridge.Show(true));
                Assert.IsFalse(bridge.HasOwnedCamera || bridge.HasOwnedTarget || bridge.HasOwnedRig);
#endif
            }
            finally { fixture.Dispose(); }
            yield return null;
        }

        private static void AssertG3Rect(Fixture fixture, HeadquartersV2Profile profile, float scale)
        {
            Rect expected = HeadquartersG3Layout.For(profile, scale).Silhouette;
            RectTransform preview = (RectTransform)fixture.Bridge.transform;
            RectTransform fallback = (RectTransform)fixture.Silhouette.transform;
            Assert.That(preview.anchoredPosition.x, Is.EqualTo(expected.x).Within(0.01f));
            Assert.That(preview.anchoredPosition.y, Is.EqualTo(-expected.y).Within(0.01f));
            Assert.That(preview.rect.width, Is.EqualTo(expected.width).Within(0.01f));
            Assert.That(preview.rect.height, Is.EqualTo(expected.height).Within(0.01f));
            Assert.AreEqual(fallback.anchoredPosition, preview.anchoredPosition);
            Assert.AreEqual(fallback.sizeDelta, preview.sizeDelta);
        }

        private sealed class Fixture : IDisposable
        {
            private readonly SyntheticProfileProvider profiles = new SyntheticProfileProvider();
            private readonly Dictionary<ProfileId, MemoryStore> stores = new Dictionary<ProfileId, MemoryStore>();
            private readonly Acknowledgements acknowledgements = new Acknowledgements();
            private readonly Texture2D texture = new Texture2D(16, 16);
            private readonly Mesh mesh = BuildMesh();
            private readonly Material material;
            private readonly GameObject sourceModel = new GameObject("StaticNeutralTestSource");
            private readonly Sprite sprite;
            private readonly ImpulseNeutralBinding binding;
            private GameObject? root;

            public Fixture(bool missingProfileB = false)
            {
                Shader? shader = Shader.Find("Universal Render Pipeline/Unlit") ??
                    Shader.Find("UI/Default");
                if (shader == null) throw new InvalidOperationException("A test shader is required.");
                material = new Material(shader);
                AddPart("Body", Vector3.zero);
                AddPart("Hair", new Vector3(0f, 0.9f, 0f));
                sourceModel.SetActive(false); // The clone is activated only inside the owned preview rig.
                binding = ScriptableObject.CreateInstance<ImpulseNeutralBinding>();
                binding.Configure(sourceModel, new string('a', 64), "Body", "Hair", Vector3.forward);
                sprite = Sprite.Create(texture, new Rect(0, 0, 16, 16), new Vector2(.5f, .5f));
                Controller = new HeadquartersB0Controller(Rules(), new FixedClock(), profile =>
                {
                    if (!stores.TryGetValue(profile.ProfileId, out MemoryStore? store))
                    { store = new MemoryStore(); stores.Add(profile.ProfileId, store); }
                    return store;
                }, acknowledgements, slot => missingProfileB && slot == SyntheticProfileSlot.B ?
                    null : profiles.Get(slot));
            }

            public HeadquartersB0Controller Controller { get; }
            public HeadquartersB0View View => root!.GetComponent<HeadquartersB0View>();
            public ImpulseNeutralPreviewBridge Bridge => root!.transform
                .Find("HeadquartersB0Canvas/NeutralImpulsePreview")
                .GetComponent<ImpulseNeutralPreviewBridge>();
            public TemporaryImpulseSilhouette Silhouette => root!.transform
                .Find("HeadquartersB0Canvas/TemporaryImpulse")
                .GetComponent<TemporaryImpulseSilhouette>();

            public void CreateView(bool withBinding, bool fullBodyFraming = false)
            {
                root = new GameObject("NeutralG3Fixture");
                root.SetActive(false);
                HeadquartersB0View view = root.AddComponent<HeadquartersB0View>();
                if (withBinding) view.SetNeutralPreviewBinding(binding);
                root.SetActive(true);
                view.SetCourtyardV4(sprite);
                HeadquartersG3Layout layout = HeadquartersG3Layout.For(
                    HeadquartersV2Profile.GalaxyS26Ultra, 1f);
                view.ConfigureLayoutSimulation(HeadquartersV2Profile.GalaxyS26Ultra,
                    new Rect(0f, layout.SafeTop, layout.Width,
                        layout.Height - layout.SafeTop - layout.SafeBottom), 1f);
                // Configure before Select/Revealing can request the first preview. The synthetic
                // Body/Hair model has no Head node and intentionally only supports fullbody framing.
                if (fullBodyFraming) Bridge.ConfigureFullBodyFraming(true);
                view.Configure(Controller);
            }

            public void DestroyView()
            {
                if (root != null) UnityEngine.Object.Destroy(root);
                root = null;
            }

            public void Dispose()
            {
                DestroyView();
                UnityEngine.Object.Destroy(binding);
                UnityEngine.Object.Destroy(sourceModel);
                UnityEngine.Object.Destroy(material);
                UnityEngine.Object.Destroy(mesh);
                UnityEngine.Object.Destroy(sprite);
                UnityEngine.Object.Destroy(texture);
            }

            private void AddPart(string name, Vector3 position)
            {
                var part = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
                part.transform.SetParent(sourceModel.transform, false);
                part.transform.localPosition = position;
                part.GetComponent<MeshFilter>().sharedMesh = mesh;
                part.GetComponent<MeshRenderer>().sharedMaterial = material;
            }

            private static Mesh BuildMesh()
            {
                var result = new Mesh();
                result.vertices = new[]
                {
                    new Vector3(-.25f, -.25f, 0f), new Vector3(.25f, -.25f, 0f),
                    new Vector3(.25f, .25f, 0f), new Vector3(-.25f, .25f, 0f)
                };
                result.triangles = new[] { 0, 1, 2, 0, 2, 3 };
                result.RecalculateNormals();
                return result;
            }
        }

        private sealed class FixedClock : IUtcClock
        {
            public DateTimeOffset UtcNow { get; } =
                new DateTimeOffset(2026, 9, 23, 12, 0, 0, TimeSpan.Zero);
        }

        private sealed class Acknowledgements : IHeadquartersRevealAcknowledgementStore
        {
            private readonly HashSet<ProfileId> confirmed = new HashSet<ProfileId>();
            public RevealAcknowledgementStatus Read(SyntheticProfile profile, HeadquartersSnapshot? snapshot) =>
                !confirmed.Contains(profile.ProfileId) ? RevealAcknowledgementStatus.Missing :
                snapshot == null ? RevealAcknowledgementStatus.Orphaned :
                RevealAcknowledgementStatus.Confirmed;
            public RevealAcknowledgementWriteStatus Confirm(SyntheticProfile profile,
                HeadquartersSnapshot snapshot)
            {
                confirmed.Add(profile.ProfileId);
                return RevealAcknowledgementWriteStatus.Confirmed;
            }
        }

        private sealed class MemoryStore : IHeadquartersStore
        {
            private HeadquartersSnapshot? snapshot;
            public StoreLoadResult Load(ProfileId id) => snapshot == null ?
                StoreLoadResult.NotFound() : StoreLoadResult.Found(snapshot);
            public StoreSaveStatus TrySave(ProfileId id, HeadquartersSnapshot candidate,
                long expectedRevision)
            {
                if (candidate.ProfileId != id || (snapshot?.Revision ?? 0) != expectedRevision)
                    return StoreSaveStatus.Conflict;
                snapshot = candidate.DeepCopy();
                return StoreSaveStatus.Saved;
            }
        }

        private static HeadquartersRules Rules()
        {
            var progression = new BalanceRules("balance-0.1.0", new HeroRules(30, 100, 80),
                new StepRules(new[] { new StepBand(1000, 4) }, 100, 200),
                new StoryRules(new long[] { 20, 10, 5 }, 1, 1, 3),
                new PuzzleRules(10, 1, 1, 6),
                new LegacyCompetitionRules(0, 0, 0, 0, 0),
                new LegacyCompetitionRules(0, 0, 0, 0, 0), new CareRules(0, 0, 10));
            return new HeadquartersRules(progression, 0, 100, 70, TimeSpan.FromMinutes(10), 1,
                TimeSpan.FromHours(1), 60, 80, 70, 20, 20, 10, 100, 2, 6,
                new[] { 20, 60, 120 });
        }
    }
}
