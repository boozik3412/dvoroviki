#if UNITY_EDITOR
#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using Dvoroviki.Headquarters.Client;
using Dvoroviki.Progression;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Dvoroviki.Headquarters.Tests.PlayMode
{
    public sealed class HeadquartersHomePresentationTests
    {
        [UnityTest]
        public IEnumerator InlineCareInvokesExistingControllerAndProfileModalBlocksBackground()
        {
            using var fixture = new Fixture();
            fixture.View.ConfigureHomePresentation();
            yield return null;
            Assert.IsTrue(fixture.View.LayoutFits);
            Assert.IsFalse(fixture.Find("CareLauncher").activeSelf);
            Assert.IsFalse(fixture.Find("MoreLauncher").activeSelf);
            long count = fixture.Store.Snapshot!.CareEventCount
                ?? throw new AssertionException("Fresh fixture must have a confirmed care-event count.");
            // Home36: exercise the real visual component without dispatching a second Button action.
            Button route = fixture.Button("Route0");
            Assert.IsFalse(route.IsInteractable(), "An unbound synthetic route must remain disabled.");
            int syntheticOpens = 0;
            var rootRect = route.GetComponent<RectTransform>();
            Vector2 hitPosition = rootRect.anchoredPosition, hitSize = rootRect.sizeDelta;
            var faceNode = new GameObject("HomeShape27", typeof(RectTransform), typeof(CanvasRenderer),
                typeof(HeadquartersHomeShape27Graphic));
            faceNode.transform.SetParent(route.transform, false);
            var face = faceNode.GetComponent<HeadquartersHomeShape27Graphic>();
            face.Configure("primary-walk", "gold"); face.RefreshGeometry(24f);
            HeadquartersButtonMotion26.Install(route, fixture.View, true, 0);
            var motion = route.GetComponent<HeadquartersButtonMotion26>();
            Canvas.ForceUpdateCanvases();
            var pointer = new PointerEventData(EventSystem.current) { pointerId = 7 };
            Vector2 neutralFacePosition = face.rectTransform.anchoredPosition;
            motion.OnPointerDown(pointer);
            motion.OnSubmit(new BaseEventData(EventSystem.current));
            yield return null;
            Assert.AreEqual(Vector3.one, face.rectTransform.localScale, "A disabled route must not animate pointer or keyboard feedback.");
            Assert.AreEqual(neutralFacePosition, face.rectTransform.anchoredPosition);
            fixture.View.BindSyntheticWalkRoute(_ => true, _ => syntheticOpens++, () => true, _ => { });
            Assert.IsTrue(route.IsInteractable(), "Bind the existing synthetic route before testing enabled press feedback.");
            motion.OnPointerDown(pointer);
            yield return new WaitForSecondsRealtime(.12f);
            Assert.Less(face.rectTransform.localScale.x, 1f, "A visible enabled route must respond to press.");
            Assert.AreEqual(hitPosition, rootRect.anchoredPosition);
            Assert.AreEqual(hitSize, rootRect.sizeDelta);
            Assert.AreEqual(count, fixture.Store.Snapshot!.CareEventCount, "Visual feedback must not dispatch care.");
            Vector2 movedLayout = face.rectTransform.anchoredPosition + new Vector2(.001f, .002f);
            face.rectTransform.anchoredPosition = movedLayout;
            yield return null; yield return null;
            fixture.View.ConfigureReducedEffects(true);
            yield return null;
            Assert.AreEqual(movedLayout, face.rectTransform.anchoredPosition, "Restore the new layout exactly, including subpixel changes.");
            Assert.AreEqual(Vector3.one, face.rectTransform.localScale);
            fixture.View.ConfigureReducedEffects(false);
            face.enabled = false;
            motion.OnPointerDown(pointer);
            yield return null;
            Assert.AreEqual(Vector3.one, face.rectTransform.localScale, "Hidden face must not animate.");
            face.enabled = true; Canvas.ForceUpdateCanvases();
            motion.OnSubmit(new BaseEventData(EventSystem.current));
            yield return null;
            Assert.Less(face.rectTransform.localScale.x, 1f, "Keyboard submit keeps the same visual response.");
            motion.OnDeselect(new BaseEventData(EventSystem.current));
            Assert.AreEqual(movedLayout, face.rectTransform.anchoredPosition);
            Assert.AreEqual(Vector3.one, face.rectTransform.localScale);
            motion.OnPointerDown(pointer);
            yield return null;
            HeadquartersButtonMotion26.Install(route, fixture.View, true, 0);
            Assert.AreEqual(movedLayout, face.rectTransform.anchoredPosition, "Rebind must not accumulate press offsets.");
            Assert.AreEqual(Vector3.one, face.rectTransform.localScale);
            Assert.AreEqual(0, syntheticOpens, "Visual pointer/keyboard feedback must not open the synthetic route.");
            fixture.Button("Care0").onClick.Invoke();
            Assert.AreEqual(count + 1, fixture.Store.Snapshot!.CareEventCount);
            Assert.AreEqual(HeadquartersG3Panel.Closed, fixture.View.OpenPanel);
            Assert.IsNotEmpty(fixture.Find("Reaction").GetComponent<Text>().text);
            fixture.Button("ProfileOptions").onClick.Invoke();
            Assert.AreEqual(HeadquartersG3Panel.Profile, fixture.View.OpenPanel);
            fixture.Button("Care1").onClick.Invoke(); // Direct invocation must still respect the modal guard.
            Assert.AreEqual(count + 1, fixture.Store.Snapshot!.CareEventCount);
            Assert.Less(fixture.Find("Care1").transform.GetSiblingIndex(), fixture.Find("ModalScrim").transform.GetSiblingIndex());
            fixture.View.HandleBack();
            Assert.IsTrue(fixture.Button("Care1").IsInteractable());
        }

        [UnityTest]
        public IEnumerator ActivityReturnRefreshesConfirmedStateButNeverRetriesUncertainCare()
        {
            using var fixture = new Fixture();
            fixture.View.ConfigureHomePresentation();
            yield return null;
            fixture.View.SetActivityPresentation(true);
            Assert.IsFalse(fixture.Button("Care0").interactable);
            Assert.IsTrue(fixture.Controller.ApplyCare(CareKind.Clean)); // Existing selected local controller changes during route.
            long count = fixture.Store.Snapshot!.CareEventCount
                ?? throw new AssertionException("Fresh fixture must have a confirmed care-event count.");
            fixture.View.SetActivityPresentation(false);
            Assert.AreEqual(count, fixture.Store.Snapshot!.CareEventCount);
            Assert.IsTrue(fixture.Button("Care0").interactable);
            Assert.IsEmpty(fixture.Find("Reaction").GetComponent<Text>().text, "Returning must not replay a previous positive cue.");
            fixture.Store.FailAfterWrite = true;
            fixture.Button("Care0").onClick.Invoke();
            Assert.IsTrue(fixture.Controller.State.HasPending);
            CareEventId original = fixture.Controller.PendingCommand!.EventId;
            long written = fixture.Store.Snapshot!.Revision;
            fixture.View.SetActivityPresentation(true);
            fixture.View.SetActivityPresentation(false);
            Assert.AreEqual(original, fixture.Controller.PendingCommand!.EventId);
            Assert.AreEqual(written, fixture.Store.Snapshot!.Revision);
            Assert.IsFalse(fixture.Button("Care1").interactable);
        }

        [UnityTest]
        public IEnumerator SixAcceptedProfilesKeepOneCareRowAndVisibleDirectRoutes()
        {
            using var fixture = new Fixture();
            fixture.View.ConfigureHomePresentation();
            foreach (HeadquartersV2Profile profile in Enum.GetValues(typeof(HeadquartersV2Profile)))
            {
                var accepted = HeadquartersV2Layout.For(profile);
                fixture.View.ConfigureLayoutSimulation(profile,
                    new Rect(0, accepted.SafeTop, accepted.Width, accepted.Height - accepted.SafeTop - accepted.SafeBottom), 1f);
                yield return null;
                Canvas.ForceUpdateCanvases();
                Assert.IsTrue(fixture.View.LayoutFits, profile.ToString());
                RectTransform first = fixture.Button("Care0").GetComponent<RectTransform>();
                for (int i = 0; i < 4; i++)
                {
                    Button button = fixture.Button("Care" + i);
                    RectTransform rect = button.GetComponent<RectTransform>();
                    Assert.IsTrue(button.gameObject.activeInHierarchy);
                    Assert.AreEqual(first.anchoredPosition.y, rect.anchoredPosition.y, .01f);
                    Assert.GreaterOrEqual(rect.rect.width, 48f);
                    Assert.GreaterOrEqual(rect.rect.height, 48f);
                    Assert.AreEqual(accepted.CareLabels, !string.IsNullOrEmpty(button.GetComponentInChildren<Text>(true).text));
                    if (i > 0) Assert.Greater(rect.anchoredPosition.x, fixture.Button("Care" + (i - 1)).GetComponent<RectTransform>().anchoredPosition.x);
                }
                Assert.IsTrue(fixture.Find("Route2").activeSelf);
                Assert.IsTrue(fixture.Find("Route3").activeSelf);
                Assert.AreEqual(-accepted.Stories.y, fixture.Find("Route2").GetComponent<RectTransform>().anchoredPosition.y, .01f);
                Assert.AreEqual(-accepted.Care.y, first.anchoredPosition.y, .01f);
            }
        }

        private sealed class Fixture : IDisposable
        {
            public readonly MemoryStore Store = new MemoryStore();
            public readonly GameObject Root = new GameObject("HomePresentationFixture");
            public readonly HeadquartersB0Controller Controller;
            public readonly HeadquartersB0View View;
            public Fixture()
            {
                TextAsset baseline = AssetDatabase.LoadAssetAtPath<TextAsset>(HeadquartersB0Composition.BaselineAssetPath);
                Assert.IsTrue(HeadquartersB0Composition.TryBuildRules(baseline.bytes, out HeadquartersRules? rules, out _));
                Controller = new HeadquartersB0Controller(rules!, new Clock(), _ => Store, new Acknowledgements());
                View = Root.AddComponent<HeadquartersB0View>();
                var profile = HeadquartersV2Layout.For(HeadquartersV2Profile.GalaxyA17);
                View.ConfigureLayoutSimulation(HeadquartersV2Profile.GalaxyA17,
                    new Rect(0, profile.SafeTop, profile.Width, profile.Height - profile.SafeTop - profile.SafeBottom), 1f);
                View.SetCourtyardV4(AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Dvoroviki/Headquarters/Art/ModernCourtyardV4.png"));
                View.Configure(Controller); Controller.CompleteReveal();
            }
            public GameObject Find(string name) => Root.transform.Find("HeadquartersB0Canvas/" + name).gameObject;
            public Button Button(string name) => Find(name).GetComponent<Button>();
            public void Dispose() => UnityEngine.Object.DestroyImmediate(Root);
        }
        private sealed class Clock : IUtcClock
        { public DateTimeOffset UtcNow => new DateTimeOffset(2026, 11, 8, 12, 0, 0, TimeSpan.Zero); }
        private sealed class Acknowledgements : IHeadquartersRevealAcknowledgementStore
        {
            private readonly HashSet<ProfileId> saved = new HashSet<ProfileId>();
            public RevealAcknowledgementStatus Read(SyntheticProfile profile, HeadquartersSnapshot? snapshot) =>
                saved.Contains(profile.ProfileId) ? RevealAcknowledgementStatus.Confirmed : RevealAcknowledgementStatus.Missing;
            public RevealAcknowledgementWriteStatus Confirm(SyntheticProfile profile, HeadquartersSnapshot snapshot)
            { saved.Add(profile.ProfileId); return RevealAcknowledgementWriteStatus.Confirmed; }
        }
        private sealed class MemoryStore : IHeadquartersStore
        {
            public HeadquartersSnapshot? Snapshot;
            public bool FailAfterWrite;
            public StoreLoadResult Load(ProfileId id) => Snapshot == null ? StoreLoadResult.NotFound() : StoreLoadResult.Found(Snapshot);
            public StoreSaveStatus TrySave(ProfileId id, HeadquartersSnapshot candidate, long expectedRevision)
            {
                if ((Snapshot?.Revision ?? 0) != expectedRevision || candidate.ProfileId != id) return StoreSaveStatus.Conflict;
                Snapshot = candidate.DeepCopy();
                if (FailAfterWrite) { FailAfterWrite = false; return StoreSaveStatus.Failure; }
                return StoreSaveStatus.Saved;
            }
        }
    }
}
#endif
