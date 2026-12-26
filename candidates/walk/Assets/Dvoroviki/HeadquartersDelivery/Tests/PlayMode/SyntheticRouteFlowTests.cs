#nullable enable
#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using Dvoroviki.ActivityDelivery.Client;
using Dvoroviki.Arenas.ChalkDuel;
using Dvoroviki.ExpeditionEvents.Client;
using Dvoroviki.Headquarters;
using Dvoroviki.Headquarters.Client;
using Dvoroviki.HeadquartersDelivery.Client;
using Dvoroviki.StoriesPuzzles.Client;
using Dvoroviki.WalkConsumer.Client;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Dvoroviki.HeadquartersDelivery.Tests.PlayMode
{
    public sealed class SyntheticRouteFlowTests
    {
        private Scene scene;
        private GameObject? root;
        private string? owned;
        private bool duelOwned;
        private HeadquartersB0View View => root!.GetComponent<HeadquartersB0View>();
        private WalkConsumerDemoRoot Walk => root!.GetComponent<WalkConsumerDemoRoot>();
        private SyntheticEventPreview Events => root!.GetComponent<SyntheticEventPreview>();

        [UnityTest]
        public IEnumerator SyntheticRouteCareReceiptStoryPuzzleEventDuelAndReopen()
        {
            Guid nonce = Guid.NewGuid(); yield return Open(nonce, false); Reveal();
            View.OpenCare(); Click(root!, "HeadquartersB0Canvas/Care0");
            HeadquartersSnapshot cared = HqSnapshot(SyntheticProfileSlot.A);
            Assert.AreEqual(1, cared.CareEventCount);
            Click(root!, "HeadquartersB0Canvas/Route0");
            Assert.IsTrue(Walk.PanelOpen); Assert.AreEqual(0, Walk.Transport.StartCalls);
            View.OpenMore(); Assert.AreEqual(HeadquartersG3Panel.Closed, View.OpenPanel);
            var begin = Walk.BeginForFixtureAsync(); yield return Wait(begin);
            Walk.Source.EnqueueMeasuredWalk(); Walk.Controller.ReadSensor(); Walk.Controller.ReadSensor();
            Walk.SetOnlineForFixture(false); Assert.AreEqual(ActivityDeliveryPhase.PendingSend, Walk.FinishForFixture().Phase);
            var store = Delivery(); var pending = store.Load();
            Assert.AreEqual(0, Walk.Transport.FinishBodies.Count);
            Assert.IsTrue(View.HandleBack()); Assert.IsFalse(Walk.PanelOpen);
            Assert.IsFalse(Button(root!, "HeadquartersB0Canvas/ProfileCard").interactable);
            yield return Open(nonce, true); Reveal();
            Assert.AreEqual(0, Walk.Source.Starts); Assert.AreEqual(0, Walk.Transport.StartCalls);
            Assert.AreEqual(pending.request_base64, Delivery().Load().request_base64);
            Assert.AreEqual(pending.event_id, Delivery().Load().event_id);
            Click(root!, "HeadquartersB0Canvas/Route0");
            yield return Wait(Walk.SyncForFixtureAsync());
            Assert.AreEqual(ActivityDeliveryPhase.PendingSend, Walk.Controller.Snapshot().Phase);
            yield return Wait(Walk.SyncForFixtureAsync());
            var receipt = Walk.Controller.Snapshot().Receipt;
            Assert.AreEqual("pending_review", receipt!.Status); Assert.AreEqual(0, receipt.XpDelta); Assert.AreEqual(0, receipt.SparksDelta);
            Assert.IsTrue(Walk.Transport.SameFinishRequestBytes);
            CollectionAssert.AreEqual(Convert.FromBase64String(pending.request_base64), Walk.Transport.FinishBodies[0]);
            Walk.Close();
            byte[] acknowledged = File.ReadAllBytes(Delivery().JournalPath);
            View.OpenMore(); View.OpenStory();
            var panel = root!.GetComponentInChildren<StoriesPuzzlesPanel>(true);
            Assert.AreEqual(3, panel.Session.Stories.Count);
            Click(panel.gameObject, "StoryCatalog/CatalogSTORY-001");
            Click(panel.gameObject, "StoryPages/StoryNext"); Click(panel.gameObject, "StoryPages/StoryNext");
            Assert.AreEqual(2, panel.Session.PageIndex); Click(panel.gameObject, "M3Close");
            View.OpenMore(); View.OpenPuzzle(); Assert.AreEqual(6, panel.Session.Puzzles.Count);
            Click(panel.gameObject, "PuzzleCatalog/CatalogPUZ-001");
            foreach (char command in "DDRDRR") Click(panel.gameObject, "PuzzleScreen/Command" + command);
            Click(panel.gameObject, "PuzzleScreen/RunPuzzle"); Assert.IsTrue(panel.Session.PuzzleSolved);
            Click(panel.gameObject, "M3Close");
            Assert.IsFalse(Events.Reader.Confirmed, "Receipt never confirms weighted event progress.");
            Click(root!, "HeadquartersB0Canvas/Nav1"); Assert.IsTrue(Events.IsOpen);
            Assert.AreEqual(4, Events.Reader.Cards.Length);
            Click(root!, "SyntheticEventPreviewCanvas/Panel/TechnicalNode3");
            Assert.AreEqual(5000, Events.Reader.WeightedProgress);
            for (int i = 0; i < 3; i++) Click(root!, "SyntheticEventPreviewCanvas/Panel/Next");
            Click(root!, "SyntheticEventPreviewCanvas/Panel/Reply0");
            Assert.AreEqual(TechnicalEventPage.Result, Events.Reader.Page);
            Assert.IsTrue(Events.Reader.CurrentCard!.HasFragment);
            Assert.AreEqual(0, Events.Reader.XpGranted); Assert.AreEqual(0, Events.Reader.FindGrants);
            Assert.IsTrue(View.HandleBack());
            Assert.AreEqual(cared.TotalXp, HqSnapshot(SyntheticProfileSlot.A).TotalXp);
            Assert.AreEqual(cared.WalletSparks, HqSnapshot(SyntheticProfileSlot.A).WalletSparks);
            CollectionAssert.AreEqual(acknowledged, File.ReadAllBytes(Delivery().JournalPath));

            Assert.IsTrue(Application.CanStreamedLevelBeLoaded(StoriesPuzzlesDuelBridge.ChalkScenePath),
                "Accepted duel scene must already be available; this test never edits BuildSettings.");
            View.OpenTechnicalArena();
            var bridge = UnityEngine.Object.FindFirstObjectByType<StoriesPuzzlesDuelBridge>();
            for (int i = 0; i < 180 && !bridge.InDuel; i++) yield return null;
            Assert.IsTrue(bridge.InDuel); duelOwned = true;
            Scene duelScene = SceneManager.GetSceneByPath(StoriesPuzzlesDuelBridge.ChalkScenePath);
            var duel = duelScene.GetRootGameObjects().Single(x => x.name == "ChalkDuelTechnicalRoot").GetComponent<ChalkDuelPresenter>();
            for (int i = 0; i < 60 && !duel.IsInitialized; i++) yield return null;
            Assert.IsTrue(duel.IsInitialized);
            duel.View.Cells.First(x => x.Row == 0 && x.Column == 0).Button.onClick.Invoke();
            duel.View.ConfirmButton.onClick.Invoke();
            Assert.IsTrue(File.Exists(Path.Combine(owned!, "chalk-duel-A.json")));
            bridge.ReturnToHeadquarters();
            for (int i = 0; i < 180 && bridge.InDuel; i++) yield return null;
            Assert.IsFalse(bridge.InDuel); duelOwned = false;
            Assert.IsTrue(root!.activeInHierarchy); Assert.AreEqual(SyntheticProfileSlot.A, View.CurrentProfileSlot);
            CollectionAssert.AreEqual(acknowledged, File.ReadAllBytes(Delivery().JournalPath));
            yield return Open(nonce, true); Reveal();
            Assert.IsFalse(Events.Reader.WasSeen(TechnicalEventSlot.A, 3), "Event cursor is memory-only.");
            View.OpenMore(); View.OpenStory(); panel = root!.GetComponentInChildren<StoriesPuzzlesPanel>(true);
            Click(panel.gameObject, "StoryCatalog/CatalogSTORY-001"); Assert.AreEqual(2, panel.Session.PageIndex); panel.Close();
            View.OpenMore(); View.OpenPuzzle(); Click(panel.gameObject, "PuzzleCatalog/CatalogPUZ-001");
            Assert.IsTrue(panel.Session.PuzzleSolved); panel.Close();
            Assert.IsTrue(new LocalChalkDuelSaveStore(owned!, "A", true, true).TryRead(out _));
            Assert.AreEqual(1, HqSnapshot(SyntheticProfileSlot.A).CareEventCount);
            Click(root!, "HeadquartersB0Canvas/ProfileCard"); Reveal();
            Assert.AreEqual(SyntheticProfileSlot.B, View.CurrentProfileSlot); Assert.AreEqual(SyntheticProfileSlot.B, Walk.Controller.Slot);
            Assert.IsNull(Walk.Controller.Snapshot().Receipt); Assert.IsFalse(Walk.Controller.Snapshot().CanStart);
            View.OpenMore(); View.OpenStory(); Click(panel.gameObject, "StoryCatalog/CatalogSTORY-001");
            Assert.AreEqual(StoryPuzzleSlot.B, panel.Session.Slot); Assert.AreEqual(0, panel.Session.PageIndex); panel.Close();
            Assert.AreEqual(0, HqSnapshot(SyntheticProfileSlot.B).CareEventCount);
        }

        [UnityTest]
        public IEnumerator SyntheticRoutePendingBRestoresBeforeHqBindingAndBackDoesNotSend()
        {
            Guid nonce = Guid.NewGuid(); yield return Open(nonce, false); Reveal();
            Click(root!, "HeadquartersB0Canvas/ProfileCard"); Reveal();
            Click(root!, "HeadquartersB0Canvas/Route0"); yield return Wait(Walk.BeginForFixtureAsync());
            Walk.SetOnlineForFixture(false); Walk.FinishForFixture();
            byte[] before = File.ReadAllBytes(Delivery().JournalPath);
            Assert.IsTrue(View.HandleBack()); Assert.AreEqual(0, Walk.Transport.FinishBodies.Count);
            yield return Open(nonce, true);
            Assert.AreEqual(SyntheticProfileSlot.B, View.CurrentProfileSlot); Assert.AreEqual(SyntheticProfileSlot.B, Walk.Controller.Slot);
            Assert.IsFalse(Button(root!, "HeadquartersB0Canvas/ProfileCard").interactable);
            Walk.SetOnlineForFixture(false); Assert.IsFalse(Walk.Controller.Snapshot().CanSync);
            Assert.AreEqual(0, Walk.Transport.StartCalls); Assert.AreEqual(0, Walk.Transport.FinishBodies.Count);
            CollectionAssert.AreEqual(before, File.ReadAllBytes(Delivery().JournalPath));
            Walk.SetOnlineForFixture(true); Assert.IsTrue(Walk.Controller.Snapshot().CanSync);
        }

        [UnityTest]
        public IEnumerator SyntheticRouteBusyAndUnknownProfileLocksSurviveCloseAndReentry()
        {
            Guid nonce = Guid.NewGuid(); yield return Open(nonce, false); Reveal();
            Walk.Transport.HoldStart = true;
            Click(root!, "HeadquartersB0Canvas/Route0"); var pending = Walk.BeginForFixtureAsync(); Walk.Refresh();
            Assert.IsTrue(Walk.Controller.IsBusy); Assert.IsTrue(View.HandleBack());
            Assert.IsFalse(Button(root!, "HeadquartersB0Canvas/ProfileCard").interactable);
            Walk.Transport.ReleaseStart(ActivityDeliveryFixtures.ProfileA); yield return Wait(pending);
            Assert.IsFalse(Walk.Controller.CanSwitchProfile());
            // A separate fresh nonce tests the accepted unknown-start fixture without inventing recovery.
            yield return DisposeCurrent(); CleanupOwned();
            nonce = Guid.NewGuid(); yield return Open(nonce, false); Reveal();
            Walk.Transport.UnknownStart = true;
            Click(root!, "HeadquartersB0Canvas/Route0"); yield return Wait(Walk.BeginForFixtureAsync());
            Assert.AreEqual(ActivityDeliveryPhase.StartUnknown, Walk.Controller.Snapshot().Phase);
            Walk.Close(); byte[] unknown = File.ReadAllBytes(Delivery().JournalPath);
            yield return Open(nonce, true); Reveal();
            Assert.IsFalse(Button(root!, "HeadquartersB0Canvas/ProfileCard").interactable);
            Assert.IsFalse(Walk.Controller.Snapshot().CanSync); Assert.IsFalse(Walk.Controller.Snapshot().CanStart);
            CollectionAssert.AreEqual(unknown, File.ReadAllBytes(Delivery().JournalPath));
        }

        [UnityTest]
        public IEnumerator SyntheticRouteModalBackAndTechnicalControlsAt100And150Percent()
        {
            yield return Open(Guid.NewGuid(), false); Reveal();
            foreach (float scale in new[] { 1f, 1.5f })
            {
                Walk.SetTextScaleForFixture(scale); yield return null;
                Assert.IsTrue(View.LayoutFits); Assert.IsTrue(View.NavigationLabelsReadable());
                Click(root!, "HeadquartersB0Canvas/Route0");
                Assert.IsTrue(Walk.PanelOpen); Assert.IsFalse(Button(root!, "HeadquartersB0Canvas/ProfileCard").interactable);
                Assert.IsTrue(View.HandleBack()); Assert.IsFalse(Walk.PanelOpen);
                Click(root!, "HeadquartersB0Canvas/Nav1"); yield return null;
                Assert.IsTrue(Events.IsOpen); Assert.IsFalse(Button(root!, "HeadquartersB0Canvas/Route1").interactable);
                foreach (Button button in root!.transform.Find("SyntheticEventPreviewCanvas").GetComponentsInChildren<Button>(false))
                {
                    Text label = button.GetComponentInChildren<Text>();
                    Assert.LessOrEqual(label.preferredHeight, label.rectTransform.rect.height + 1, label.text);
                }
                RectTransform panel = root.transform.Find("SyntheticEventPreviewCanvas/Panel").GetComponent<RectTransform>();
                Assert.AreEqual(Screen.safeArea.xMin / Screen.width, panel.anchorMin.x, .001);
                Assert.AreEqual(Screen.safeArea.yMax / Screen.height, panel.anchorMax.y, .001);
                Assert.IsTrue(View.HandleBack()); Assert.IsFalse(Events.IsOpen);
            }
            Assert.AreEqual(0, Walk.Transport.StartCalls); Assert.AreEqual(0, Walk.Source.PermissionRequests);
        }

        [UnityTest]
        public IEnumerator SyntheticRouteMalformedWalkSaveRefusesCompositionAndPreservesRaw()
        {
            Guid nonce = Guid.NewGuid();
            owned = WalkConsumerDemoRoot.ValidateOwnedRoot(Path.Combine(Application.temporaryCachePath,
                "DV-WALK-CONSUMER001-" + nonce.ToString("N")));
            string path = Path.Combine(owned, ActivityDeliveryJournalStore.DirectoryName, ActivityDeliveryJournalStore.FileName);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "{broken fixture"); byte[] raw = File.ReadAllBytes(path);
            scene = EditorSceneManager.LoadSceneInPlayMode(HeadquartersDeliveryRoot.SyntheticScenePath, new LoadSceneParameters(LoadSceneMode.Additive));
            for (int i = 0; i < 120 && !scene.isLoaded; i++) yield return null;
            root = scene.GetRootGameObjects().Single(x => x.name == "B2B3SyntheticRouteRoot");
            Walk.SetOwnedFixture(nonce, true); root.SetActive(true); yield return null;
            Assert.IsFalse(root.GetComponent<HeadquartersDeliveryRoot>().IsConfigured);
            Assert.IsFalse(Walk.IsReady); Assert.IsFalse(Walk.enabled);
            Assert.IsFalse(View.IsComposed);
            Assert.AreEqual(0, Walk.Transport.StartCalls); Assert.AreEqual(0, Walk.Source.Starts);
            Assert.IsFalse(Button(root, "HeadquartersB0Canvas/CareLauncher").interactable);
            CollectionAssert.AreEqual(raw, File.ReadAllBytes(path));
        }

        private IEnumerator Open(Guid nonce, bool reopen)
        {
            yield return DisposeCurrent();
            Assert.IsFalse(SceneManager.GetSceneByPath(StoriesPuzzlesDuelBridge.ChalkScenePath).isLoaded, "No foreign duel scene may be adopted.");
            Assert.IsTrue(File.Exists(Path.Combine(Application.dataPath, HeadquartersDeliveryRoot.SyntheticScenePath.Substring(7))),
                "Run the separately authorized synthetic scene builder before this PlayMode suite.");
            scene = EditorSceneManager.LoadSceneInPlayMode(HeadquartersDeliveryRoot.SyntheticScenePath, new LoadSceneParameters(LoadSceneMode.Additive));
            for (int i = 0; i < 120 && !scene.isLoaded; i++) yield return null;
            Assert.IsTrue(scene.isLoaded); root = scene.GetRootGameObjects().Single(x => x.name == "B2B3SyntheticRouteRoot");
            Assert.IsFalse(root.activeSelf);
            root.GetComponent<WalkConsumerDemoRoot>().SetOwnedFixture(nonce, reopen);
            var layout = HeadquartersV2Layout.For(HeadquartersV2Profile.GalaxyS26Ultra);
            root.GetComponent<HeadquartersB0View>().ConfigureLayoutSimulation(HeadquartersV2Profile.GalaxyS26Ultra,
                new Rect(0, layout.SafeTop, layout.Width, layout.Height - layout.SafeTop - layout.SafeBottom), 1);
            root.SetActive(true); yield return null;
            Assert.IsTrue(root.GetComponent<HeadquartersDeliveryRoot>().IsConfigured);
            Assert.IsTrue(Walk.IsReady); Assert.IsTrue(View.LayoutFits);
            owned = Walk.OwnedRoot;
            Assert.AreEqual(owned, root.GetComponent<HeadquartersDeliveryRoot>().SaveRoot);
        }
        private static IEnumerator Wait(System.Threading.Tasks.Task task)
        {
            for (int i = 0; i < 180 && !task.IsCompleted; i++) yield return null;
            Assert.IsTrue(task.IsCompleted, "Bounded synthetic task did not finish."); task.GetAwaiter().GetResult();
        }
        private void Reveal()
        { var button = Button(root!, "HeadquartersB0Canvas/Reveal"); if (button.gameObject.activeSelf) button.onClick.Invoke(); }
        private static Button Button(GameObject parent, string path) => parent.transform.Find(path).GetComponent<Button>();
        private static void Click(GameObject parent, string path)
        { var button = Button(parent, path); Assert.IsTrue(button.interactable, path); button.onClick.Invoke(); }
        private ActivityDeliveryJournalStore Delivery() => new ActivityDeliveryJournalStore(Path.Combine(owned!, ActivityDeliveryJournalStore.DirectoryName));
        private HeadquartersSnapshot HqSnapshot(SyntheticProfileSlot slot)
        {
            var provider = new SyntheticProfileProvider();
            Assert.IsTrue(HeadquartersB0Composition.TryBuildRules(File.ReadAllBytes(Path.Combine(Application.dataPath,
                HeadquartersB0Composition.BaselineAssetPath.Substring(7))), out HeadquartersRules? rules, out _));
            var store = new HeadquartersLocalStore(owned!, provider, new HeadquartersLocalCodec(provider, rules!));
            var result = store.Load(provider.Get(slot).ProfileId);
            Assert.AreEqual(StoreLoadStatus.Found, result.Status); return result.Snapshot!;
        }
        private IEnumerator DisposeCurrent()
        {
            if (duelOwned)
            {
                Scene duel = SceneManager.GetSceneByPath(StoriesPuzzlesDuelBridge.ChalkScenePath);
                if (duel.IsValid() && duel.isLoaded) yield return SceneManager.UnloadSceneAsync(duel);
                duelOwned = false;
            }
            if (scene.IsValid() && scene.isLoaded) yield return SceneManager.UnloadSceneAsync(scene);
            root = null;
        }
        private void CleanupOwned()
        {
            if (owned == null) return;
            string exact = WalkConsumerDemoRoot.ValidateOwnedRoot(owned);
            if (exact != owned) throw new IOException("Fixture cleanup path changed.");
            if (Directory.Exists(exact)) Directory.Delete(exact, true);
            owned = null;
        }
        [UnityTearDown] public IEnumerator TearDown() { yield return DisposeCurrent(); CleanupOwned(); }
    }
}
#endif
