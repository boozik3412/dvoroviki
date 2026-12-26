#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Dvoroviki.Arenas.ChalkDuel;
using Dvoroviki.Headquarters;
using Dvoroviki.Headquarters.Client;
using Dvoroviki.HeadquartersDelivery.Client;
using Dvoroviki.StoriesPuzzles.Client;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Dvoroviki.HeadquartersDelivery.Tests.PlayMode
{
    public sealed class LocalRouteFlowTests
    {
        private const string ChalkScene=StoriesPuzzlesDuelBridge.ChalkScenePath;

        [UnityTest]
        public IEnumerator StageOneUsesRealUiAndPersistsCareStoryPuzzleAndDuel()
        {
            string save=ExactSaveRoot();string output=ExactOutput("attempt02");
            Assert.IsFalse(Directory.Exists(save),"Stage one must own a fresh synthetic root.");
            Assert.IsFalse(Directory.Exists(output),"Stage one output must be fresh.");
            Scene scene=LoadSceneInPlayMode(HeadquartersDeliveryRoot.ScenePath);
            for(int i=0;i<90 && (!scene.IsValid() || !scene.isLoaded);i++) yield return null;
            Assert.IsTrue(scene.IsValid() && scene.isLoaded);
            GameObject root=Root(scene);
            HeadquartersDeliveryRoot delivery=root.GetComponent<HeadquartersDeliveryRoot>();
            HeadquartersB0View view=root.GetComponent<HeadquartersB0View>();
            Assert.IsTrue(delivery.IsConfigured);
            Assert.AreEqual(save,delivery.SaveRoot);
            SimulatePortrait(view,1f);
            yield return null;
            Assert.IsTrue(view.LayoutFits);
            Assert.IsTrue(root.transform.Find("HeadquartersB0Canvas/TemporaryImpulse").gameObject.activeSelf,
                "The allowed temporary hero is shown while motion is NOT_READY.");
            Button(root,"HeadquartersB0Canvas/Reveal").onClick.Invoke();
            var provider=new SyntheticProfileProvider();
            HeadquartersLocalStore store=Store(save,provider);
            SyntheticProfile a=provider.Get(SyntheticProfileSlot.A);
            SyntheticProfile b=provider.Get(SyntheticProfileSlot.B);
            Assert.AreEqual(0,Snapshot(store,a).CareEventCount);
            for(int i=0;i<4;i++)
            {
                Button(root,"HeadquartersB0Canvas/CareLauncher").onClick.Invoke();
                Assert.AreEqual(HeadquartersG3Panel.Care,view.OpenPanel);
                Button action=Button(root,"HeadquartersB0Canvas/Care"+i);
                Assert.IsTrue(action.interactable);
                action.onClick.Invoke();
                Assert.AreEqual(HeadquartersG3Panel.Closed,view.OpenPanel);
                HeadquartersSnapshot state=Snapshot(store,a);
                Assert.AreEqual(i+1,state.CareEventCount);
                Assert.AreEqual(i+1,state.EventLedger.Count);
                Assert.AreEqual(0,state.TotalXp);Assert.AreEqual(0,state.WalletSparks);
            }
            HeadquartersSnapshot cared=Snapshot(store,a);
            Button(root,"HeadquartersB0Canvas/MoreLauncher").onClick.Invoke();
            Button(root,"HeadquartersB0Canvas/Route2").onClick.Invoke();
            StoriesPuzzlesPanel panel=Panel(root);
            Assert.AreEqual(StoriesPuzzlesScreen.StoryCatalog,panel.Screen);
            Button(panel.gameObject,"StoryCatalog/CatalogSTORY-001").onClick.Invoke();
            Button(panel.gameObject,"StoryPages/StoryNext").onClick.Invoke();
            Button(panel.gameObject,"StoryPages/StoryNext").onClick.Invoke();
            Assert.AreEqual(2,panel.Session.PageIndex);
            Button(panel.gameObject,"M3Close").onClick.Invoke();
            Assert.IsFalse(panel.IsOpen);
            Button(root,"HeadquartersB0Canvas/MoreLauncher").onClick.Invoke();
            Button(root,"HeadquartersB0Canvas/Route3").onClick.Invoke();
            Assert.AreEqual(StoriesPuzzlesScreen.PuzzleCatalog,panel.Screen);
            Button(panel.gameObject,"PuzzleCatalog/CatalogPUZ-001").onClick.Invoke();
            foreach(char command in "DDRDRR")
                Button(panel.gameObject,"PuzzleScreen/Command"+command).onClick.Invoke();
            Button(panel.gameObject,"PuzzleScreen/RunPuzzle").onClick.Invoke();
            Assert.IsTrue(panel.Session.PuzzleSolved);
            Button(panel.gameObject,"M3Close").onClick.Invoke();
            Assert.IsFalse(panel.IsOpen);
            Assert.IsTrue(Button(root,"HeadquartersB0Canvas/Route1").interactable);
            Button(root,"HeadquartersB0Canvas/Route1").onClick.Invoke();
            StoriesPuzzlesDuelBridge bridge=UnityEngine.Object.FindFirstObjectByType<StoriesPuzzlesDuelBridge>();
            Assert.IsNotNull(bridge);
            for(int i=0;i<120 && !bridge.InDuel;i++) yield return null;
            Assert.IsTrue(bridge.InDuel,"The existing technical duel scene must open.");
            Scene arena=SceneManager.GetSceneByPath(ChalkScene);
            Assert.IsTrue(arena.IsValid() && arena.isLoaded);
            ChalkDuelPresenter duel=arena.GetRootGameObjects().Single(x=>x.name=="ChalkDuelTechnicalRoot")
                .GetComponent<ChalkDuelPresenter>();
            for(int i=0;i<30 && !duel.IsInitialized;i++)yield return null;
            Assert.IsTrue(duel.IsInitialized);
            ChalkDuelCellView first=duel.View.Cells.First(x=>x.Row==0 && x.Column==0);
            first.Button.onClick.Invoke();
            duel.View.ConfirmButton.onClick.Invoke();
            string duelA=Path.Combine(save,"chalk-duel-A.json");
            Assert.IsTrue(File.Exists(duelA),"Duel A must use owned file, not default PlayerPrefs.");
            Assert.GreaterOrEqual(duel.Host.Session.Game.History.Count,1);
            Button(bridge.gameObject,"M3TechnicalReturnCanvas/ReturnToHQ").onClick.Invoke();
            for(int i=0;i<120 && bridge.InDuel;i++)yield return null;
            Assert.IsFalse(bridge.InDuel);Assert.IsTrue(root.activeInHierarchy);
            Assert.IsFalse(arena.isLoaded);
            Assert.AreEqual(HeadquartersG3Panel.Closed,view.OpenPanel);
            Assert.IsFalse(panel.IsOpen);
            Button(root,"HeadquartersB0Canvas/Profile1").onClick.Invoke();
            Assert.AreEqual(SyntheticProfileSlot.B,view.CurrentProfileSlot);
            Assert.AreEqual(0,Snapshot(store,b).CareEventCount);
            Assert.AreEqual(4,Snapshot(store,a).CareEventCount);
            Assert.IsFalse(File.Exists(Path.Combine(save,"chalk-duel-B.json")));
            var reading=new StoryPuzzleLocalStore(Path.Combine(save,"StoriesPuzzles-local-v1"));
            Assert.AreEqual(2,reading.LoadStory(StoryPuzzleSlot.A,"STORY-001").page_index);
            Assert.AreEqual(0,reading.LoadStory(StoryPuzzleSlot.B,"STORY-001").page_index);
            Assert.IsTrue(reading.LoadPuzzle(StoryPuzzleSlot.A,"PUZ-001").solved);
            Assert.IsFalse(reading.LoadPuzzle(StoryPuzzleSlot.B,"PUZ-001").solved);
            Directory.CreateDirectory(output);
            File.WriteAllText(Path.Combine(output,"stage-one.json"),
                "{\"state\":\"PASS_SYNTHETIC_ROUTE_STAGE_ONE\",\"care_events\":4,"+
                "\"story_page\":2,\"puzzle_solved\":true,\"duel_a_saved\":true,"+
                "\"xp_delta\":0,\"sparks_delta\":0}");
            AsyncOperation unload=SceneManager.UnloadSceneAsync(scene);
            if(unload!=null)yield return unload;
            Assert.IsFalse(scene.isLoaded);
            Assert.AreEqual(cared.CareEventCount,Snapshot(store,a).CareEventCount);
        }

        [UnityTest]
        public IEnumerator StageTwoReopensSameRootWithoutCrossProfileLeak()
        {
            string save=ExactSaveRoot();string output=ExactOutput("attempt03");
            Assert.IsTrue(File.Exists(Path.Combine(PreviousOutput(),"stage-one.json")),
                "Separate Editor process must retain stage-one receipt.");
            Assert.IsTrue(Directory.Exists(save));
            Assert.IsFalse(Directory.Exists(output));
            Directory.CreateDirectory(output);
            Scene scene=LoadSceneInPlayMode(HeadquartersDeliveryRoot.ScenePath);
            for(int i=0;i<90 && (!scene.IsValid() || !scene.isLoaded);i++)yield return null;
            GameObject root=Root(scene);
            HeadquartersDeliveryRoot delivery=root.GetComponent<HeadquartersDeliveryRoot>();
            HeadquartersB0View view=root.GetComponent<HeadquartersB0View>();
            Assert.IsTrue(delivery.IsConfigured);
            Assert.AreEqual(save,delivery.SaveRoot);
            SimulatePortrait(view,1f);
            yield return null;
            CaptureCanvas(root.transform.Find("HeadquartersB0Canvas").gameObject,
                Path.Combine(output,"hq-a-reopened-100.png"));
            Assert.IsFalse(Button(root,"HeadquartersB0Canvas/Reveal").gameObject.activeSelf,
                "The saved reveal acknowledgement must survive a new process.");
            var provider=new SyntheticProfileProvider();
            HeadquartersLocalStore store=Store(save,provider);
            SyntheticProfile a=provider.Get(SyntheticProfileSlot.A);
            SyntheticProfile b=provider.Get(SyntheticProfileSlot.B);
            HeadquartersSnapshot saved=Snapshot(store,a);
            Assert.AreEqual(4,saved.CareEventCount);
            Assert.AreEqual(4,saved.EventLedger.Count);
            Assert.AreEqual(0,saved.TotalXp);Assert.AreEqual(0,saved.WalletSparks);
            Button(root,"HeadquartersB0Canvas/MoreLauncher").onClick.Invoke();
            Button(root,"HeadquartersB0Canvas/Route2").onClick.Invoke();
            StoriesPuzzlesPanel panel=Panel(root);
            Button(panel.gameObject,"StoryCatalog/CatalogSTORY-001").onClick.Invoke();
            Assert.AreEqual(2,panel.Session.PageIndex);
            CaptureCanvas(panel.gameObject,Path.Combine(output,"story-001-page3.png"));
            Button(panel.gameObject,"M3Close").onClick.Invoke();
            Button(root,"HeadquartersB0Canvas/MoreLauncher").onClick.Invoke();
            Button(root,"HeadquartersB0Canvas/Route3").onClick.Invoke();
            Button(panel.gameObject,"PuzzleCatalog/CatalogPUZ-001").onClick.Invoke();
            Assert.IsTrue(panel.Session.PuzzleSolved);
            CaptureCanvas(panel.gameObject,Path.Combine(output,"puz-001-solved.png"));
            Button(panel.gameObject,"M3Close").onClick.Invoke();
            Assert.IsFalse(panel.IsOpen);
            Assert.AreEqual(1,root.GetComponentsInChildren<StoriesPuzzlesPanel>(true).Length);
            Button(root,"HeadquartersB0Canvas/Route1").onClick.Invoke();
            StoriesPuzzlesDuelBridge bridge=UnityEngine.Object.FindFirstObjectByType<StoriesPuzzlesDuelBridge>();
            for(int i=0;i<120 && !bridge.InDuel;i++)yield return null;
            Assert.IsTrue(bridge.InDuel);
            Scene arena=SceneManager.GetSceneByPath(ChalkScene);
            ChalkDuelPresenter duel=arena.GetRootGameObjects().Single(x=>x.name=="ChalkDuelTechnicalRoot")
                .GetComponent<ChalkDuelPresenter>();
            for(int i=0;i<30 && !duel.IsInitialized;i++)yield return null;
            Assert.GreaterOrEqual(duel.Host.Session.Game.History.Count,1);
            Button(bridge.gameObject,"M3TechnicalReturnCanvas/ReturnToHQ").onClick.Invoke();
            for(int i=0;i<120 && bridge.InDuel;i++)yield return null;
            Assert.IsFalse(bridge.InDuel);
            Button(root,"HeadquartersB0Canvas/Profile1").onClick.Invoke();
            Assert.AreEqual(SyntheticProfileSlot.B,view.CurrentProfileSlot);
            Assert.AreEqual(0,Snapshot(store,b).CareEventCount);
            Assert.AreEqual(4,Snapshot(store,a).CareEventCount);
            Button(root,"HeadquartersB0Canvas/Reveal").onClick.Invoke();
            SimulatePortrait(view,1.5f);
            Assert.IsTrue(view.FeedbackZonesDoNotOverlap());
            CaptureCanvas(root.transform.Find("HeadquartersB0Canvas").gameObject,
                Path.Combine(output,"hq-b-150.png"));
            Button(root,"HeadquartersB0Canvas/Route1").onClick.Invoke();
            for(int i=0;i<120 && !bridge.InDuel;i++)yield return null;
            Assert.IsTrue(bridge.InDuel);
            arena=SceneManager.GetSceneByPath(ChalkScene);
            duel=arena.GetRootGameObjects().Single(x=>x.name=="ChalkDuelTechnicalRoot")
                .GetComponent<ChalkDuelPresenter>();
            for(int i=0;i<30 && !duel.IsInitialized;i++)yield return null;
            Assert.AreEqual(0,duel.Host.Session.Game.History.Count,
                "B must not see A's technical duel result.");
            Button(bridge.gameObject,"M3TechnicalReturnCanvas/ReturnToHQ").onClick.Invoke();
            for(int i=0;i<120 && bridge.InDuel;i++)yield return null;
            Assert.IsFalse(bridge.InDuel);
            Assert.AreEqual(4,Snapshot(store,a).CareEventCount);
            Directory.CreateDirectory(output);
            File.WriteAllText(Path.Combine(output,"stage-two.json"),
                "{\"state\":\"PASS_REOPENED_SEPARATE_PROCESS\",\"care_a\":4,"+
                "\"care_b\":0,\"story_page_a\":2,\"puzzle_a\":true,"+
                "\"duel_a_restored\":true,\"duel_b_empty\":true}");
            AsyncOperation unload=SceneManager.UnloadSceneAsync(scene);
            if(unload!=null)yield return unload;
            Assert.IsFalse(scene.isLoaded);
        }

        [UnityTest]
        public IEnumerator AmbiguousLocalSaveRetriesSameCareEventAndMissingEntryStaysClosed()
        {
            string save=ExactSaveRoot();string output=ExactOutput("retry-attempt02");
            Assert.IsFalse(Directory.Exists(save));Assert.IsFalse(Directory.Exists(output));
            Directory.CreateDirectory(save);
            string baselinePath=Path.Combine(Application.dataPath,
                HeadquartersB0Composition.BaselineAssetPath.Substring(7));
            Assert.IsTrue(HeadquartersB0Composition.TryBuildRules(File.ReadAllBytes(baselinePath),
                out HeadquartersRules? rules,out _));
            var root=new GameObject("B1B3OwnedRetryRoot");root.SetActive(false);
            var texture=new Texture2D(16,16);
            Sprite sprite=Sprite.Create(texture,new Rect(0,0,16,16),Vector2.zero);
            GameObject? missing=null;
            try
            {
                HeadquartersB0View view=root.AddComponent<HeadquartersB0View>();
                view.SetCourtyardV4(sprite);SimulatePortrait(view,1f);
                FaultingStore? fault=null;
                view.ConfigureLocalDemo(rules!,new SystemUtcClock(),save,
                    (path,provider,codec)=>
                    {
                        fault=new FaultingStore(new HeadquartersLocalStore(path,provider,codec));
                        return fault;
                    });
                root.SetActive(true);yield return null;
                Assert.IsTrue(view.IsComposed);Assert.IsNotNull(fault);
                Button(root,"HeadquartersB0Canvas/Reveal").onClick.Invoke();
                var provider=new SyntheticProfileProvider();
                HeadquartersLocalStore store=Store(save,provider);
                SyntheticProfile a=provider.Get(SyntheticProfileSlot.A);
                SyntheticProfile b=provider.Get(SyntheticProfileSlot.B);
                fault!.FailAfterWriteOnce=true;
                Button(root,"HeadquartersB0Canvas/CareLauncher").onClick.Invoke();
                Button(root,"HeadquartersB0Canvas/Care0").onClick.Invoke();
                HeadquartersSnapshot committed=Snapshot(store,a);
                Assert.AreEqual(1,committed.CareEventCount);
                Assert.AreEqual(1,committed.EventLedger.Count);
                Assert.AreEqual(0,committed.TotalXp);Assert.AreEqual(0,committed.WalletSparks);
                Text status=root.transform.Find("HeadquartersB0Canvas/Status").GetComponent<Text>();
                Text reaction=root.transform.Find("HeadquartersB0Canvas/Reaction").GetComponent<Text>();
                Assert.That(status.text,Does.Contain("Итог действия неизвестен"));
                Assert.AreEqual(string.Empty,reaction.text);
                Button retry=Button(root,"HeadquartersB0Canvas/Retry");
                Assert.IsTrue(retry.gameObject.activeSelf && retry.interactable);
                retry.onClick.Invoke();
                HeadquartersSnapshot reconciled=Snapshot(store,a);
                Assert.AreEqual(committed.Revision,reconciled.Revision);
                Assert.AreEqual(committed.EventLedger[0].EventId,reconciled.EventLedger[0].EventId);
                Assert.AreEqual(1,reconciled.CareEventCount);
                Assert.That(reaction.text,Does.Contain("уже сохранено"));
                Button(root,"HeadquartersB0Canvas/Profile1").onClick.Invoke();
                Assert.AreEqual(SyntheticProfileSlot.B,view.CurrentProfileSlot);
                Assert.AreEqual(0,Snapshot(store,b).CareEventCount);
                missing=new GameObject("B1B3MissingInput");
                HeadquartersB0View blocked=missing.AddComponent<HeadquartersB0View>();
                blocked.ReportCompositionFailure(HeadquartersFailure.UnsupportedSchema,
                    "Внутренний маршрут недоступен: нет проверенных данных.");
                Assert.IsFalse(blocked.IsComposed);
                Assert.IsFalse(Button(missing,"HeadquartersB0Canvas/Care0").interactable);
                Assert.IsFalse(Button(missing,"HeadquartersB0Canvas/Retry").gameObject.activeSelf);
                Directory.CreateDirectory(output);
                File.WriteAllText(Path.Combine(output,"retry.json"),
                    "{\"state\":\"PASS_RETRY_SAME_EVENT\",\"care_events\":1,"+
                    "\"duplicate_events\":0,\"xp_delta\":0,\"sparks_delta\":0,"+
                    "\"unsupported_entry\":\"FAIL_CLOSED\"}");
            }
            finally
            {
                if(missing!=null)UnityEngine.Object.Destroy(missing);
                UnityEngine.Object.Destroy(root);
                UnityEngine.Object.Destroy(sprite);UnityEngine.Object.Destroy(texture);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator ReturningFromDuelAndContentRestoresActiveHeadquartersFocus()
        {
            string save=ExactSaveRoot();string output=ExactOutput("focus-attempt01");
            Assert.IsFalse(Directory.Exists(save));Assert.IsFalse(Directory.Exists(output));
            Scene scene=LoadSceneInPlayMode(HeadquartersDeliveryRoot.ScenePath);
            for(int i=0;i<90 && (!scene.IsValid() || !scene.isLoaded);i++)yield return null;
            GameObject root=Root(scene);
            HeadquartersB0View view=root.GetComponent<HeadquartersB0View>();
            SimulatePortrait(view,1f);yield return null;
            Button(root,"HeadquartersB0Canvas/Reveal").onClick.Invoke();
            Assert.IsFalse(Button(root,"HeadquartersB0Canvas/Route0").interactable,
                "A local route cannot claim an unmeasured walk.");
            Button(root,"HeadquartersB0Canvas/Route1").onClick.Invoke();
            StoriesPuzzlesDuelBridge bridge=UnityEngine.Object.FindFirstObjectByType<StoriesPuzzlesDuelBridge>();
            for(int i=0;i<120 && !bridge.InDuel;i++)yield return null;
            Assert.IsTrue(bridge.InDuel);
            Button(bridge.gameObject,"M3TechnicalReturnCanvas/ReturnToHQ").onClick.Invoke();
            for(int i=0;i<120 && bridge.InDuel;i++)yield return null;
            yield return null;
            Assert.IsFalse(bridge.InDuel);Assert.IsTrue(root.activeInHierarchy);
            Assert.IsNotNull(EventSystem.current);
            GameObject? selected=EventSystem.current.currentSelectedGameObject;
            Assert.IsNotNull(selected);
            Assert.AreEqual("Route1",selected!.name);
            Assert.IsTrue(selected.activeInHierarchy);
            Button(root,"HeadquartersB0Canvas/MoreLauncher").onClick.Invoke();
            Button(root,"HeadquartersB0Canvas/Route2").onClick.Invoke();
            StoriesPuzzlesPanel panel=Panel(root);
            Assert.IsTrue(panel.IsOpen);
            Button(panel.gameObject,"M3Close").onClick.Invoke();
            Assert.IsFalse(panel.IsOpen);
            Assert.AreEqual("MoreLauncher",EventSystem.current.currentSelectedGameObject!.name);
            Button(root,"HeadquartersB0Canvas/MoreLauncher").onClick.Invoke();
            Button(root,"HeadquartersB0Canvas/Route3").onClick.Invoke();
            Assert.IsTrue(panel.IsOpen);
            Button(panel.gameObject,"M3Close").onClick.Invoke();
            Assert.IsFalse(panel.IsOpen);
            Assert.AreEqual("MoreLauncher",EventSystem.current.currentSelectedGameObject!.name);
            Assert.AreEqual(1,root.GetComponentsInChildren<StoriesPuzzlesPanel>(true).Length);
            Directory.CreateDirectory(output);
            File.WriteAllText(Path.Combine(output,"focus.json"),
                "{\"state\":\"PASS_ACTIVE_HQ_FOCUS\",\"duel_return\":\"Route1\","+
                "\"story_close\":\"MoreLauncher\",\"puzzle_close\":\"MoreLauncher\","+
                "\"walk_claim\":0,\"panel_instances\":1}");
            AsyncOperation unload=SceneManager.UnloadSceneAsync(scene);
            if(unload!=null)yield return unload;
            Assert.IsFalse(scene.isLoaded);
        }

        [UnityTest]
        public IEnumerator PostQaMissingBaselineAwakeStaysClosedThenLargeTextKeepsFriendsTogether()
        {
            string save=ExactSaveRoot();
            string output=PostQaOutput();
            Assert.IsFalse(Directory.Exists(save));
            Assert.IsFalse(Directory.Exists(output));
            Scene missingScene=SceneManager.CreateScene("B1B3PostQaMissingBaseline"+Guid.NewGuid().ToString("N"));
            var missingRoot=new GameObject("B1B3PostQaMissingRoot");
            missingRoot.SetActive(false);
            SceneManager.MoveGameObjectToScene(missingRoot,missingScene);
            var missingView=missingRoot.AddComponent<HeadquartersB0View>();
            var missingDelivery=missingRoot.AddComponent<HeadquartersDeliveryRoot>();
            var texture=new Texture2D(16,16);
            var sprite=Sprite.Create(texture,new Rect(0,0,16,16),Vector2.zero);
            typeof(HeadquartersDeliveryRoot).GetField("view",BindingFlags.Instance|BindingFlags.NonPublic)!
                .SetValue(missingDelivery,missingView);
            typeof(HeadquartersDeliveryRoot).GetField("courtyardV4",BindingFlags.Instance|BindingFlags.NonPublic)!
                .SetValue(missingDelivery,sprite);
            missingRoot.SetActive(true);
            yield return null;
            Assert.IsFalse(missingDelivery.IsConfigured);
            Assert.IsNull(missingDelivery.SaveRoot);
            Assert.IsFalse(missingView.IsComposed);
            Assert.That(missingRoot.transform.Find("HeadquartersB0Canvas/Status").GetComponent<Text>().text,
                Does.Contain("недоступен"));
            Assert.IsFalse(Button(missingRoot,"HeadquartersB0Canvas/Retry").gameObject.activeSelf);
            Assert.IsFalse(Button(missingRoot,"HeadquartersB0Canvas/CareLauncher").interactable);
            for(int index=0;index<4;index++)
            {
                Assert.IsFalse(Button(missingRoot,"HeadquartersB0Canvas/Care"+index).interactable);
                Assert.IsFalse(Button(missingRoot,"HeadquartersB0Canvas/Route"+index).interactable);
            }
            Assert.IsFalse(Directory.Exists(save),"Invalid baseline must not create a save root.");
            AsyncOperation missingUnload=SceneManager.UnloadSceneAsync(missingScene);
            if(missingUnload!=null)yield return missingUnload;
            UnityEngine.Object.Destroy(sprite);
            UnityEngine.Object.Destroy(texture);
            Assert.IsFalse(Directory.Exists(save));

            Scene scene=LoadSceneInPlayMode(HeadquartersDeliveryRoot.ScenePath);
            for(int index=0;index<90 && (!scene.IsValid() || !scene.isLoaded);index++)yield return null;
            Assert.IsTrue(scene.IsValid() && scene.isLoaded);
            GameObject root=Root(scene);
            HeadquartersB0View view=root.GetComponent<HeadquartersB0View>();
            Assert.IsTrue(root.GetComponent<HeadquartersDeliveryRoot>().IsConfigured);
            Directory.CreateDirectory(output);
            SimulatePortrait(view,1f);
            yield return null;
            Assert.IsTrue(view.LayoutFits);
            Button(root,"HeadquartersB0Canvas/Reveal").onClick.Invoke();
            CaptureCanvas(root.transform.Find("HeadquartersB0Canvas").gameObject,
                Path.Combine(output,"hq-a-100.png"));
            Button(root,"HeadquartersB0Canvas/Profile1").onClick.Invoke();
            Assert.AreEqual(SyntheticProfileSlot.B,view.CurrentProfileSlot);
            Button(root,"HeadquartersB0Canvas/Reveal").onClick.Invoke();
            SimulatePortrait(view,1.5f);
            yield return null;
            Assert.IsTrue(view.LayoutFits);
            Assert.IsTrue(view.FeedbackZonesDoNotOverlap());
            Text friends=root.transform.Find("HeadquartersB0Canvas/Nav3/Label").GetComponent<Text>();
            File.WriteAllLines(Path.Combine(output,"large-text-diagnostics.txt"),
                root.GetComponentsInChildren<Text>(false).Select(label=>
                    label.name+" text="+label.text.Replace('\n','/')+
                    " preferred="+label.preferredWidth+"x"+label.preferredHeight+
                    " rect="+label.rectTransform.rect.width+"x"+label.rectTransform.rect.height));
            CaptureCanvas(root.transform.Find("HeadquartersB0Canvas").gameObject,
                Path.Combine(output,"hq-b-150.png"));
            Assert.AreEqual("Друзья",friends.text);
            Assert.AreEqual(27,friends.fontSize);
            Assert.LessOrEqual(friends.preferredWidth,friends.rectTransform.rect.width+1f,
                "The Friends label must fit as one word at the required text size.");
            Assert.LessOrEqual(friends.preferredHeight,friends.rectTransform.rect.height+1f);
            AsyncOperation unload=SceneManager.UnloadSceneAsync(scene);
            if(unload!=null)yield return unload;
            Assert.IsFalse(scene.isLoaded);
        }

        private static Scene LoadSceneInPlayMode(string path)
        {
            Type manager=Type.GetType("UnityEditor.SceneManagement.EditorSceneManager, UnityEditor.CoreModule",true)!;
            MethodInfo method=manager.GetMethod("LoadSceneInPlayMode",
                BindingFlags.Public|BindingFlags.Static,null,
                new[]{typeof(string),typeof(LoadSceneParameters)},null)!;
            Assert.IsNotNull(method);
            return (Scene)method.Invoke(null,new object[]{path,
                new LoadSceneParameters(LoadSceneMode.Additive)})!;
        }
        private static GameObject Root(Scene scene) => scene.GetRootGameObjects()
            .Single(x=>x.name=="B1B3LocalRouteRoot");
        private static Button Button(GameObject root,string path)
        {
            Transform? node=root.transform.Find(path);
            Assert.IsNotNull(node,"Missing UI path "+path);
            Button? button=node!.GetComponent<Button>();
            Assert.IsNotNull(button,"Missing button "+path);
            return button!;
        }
        private static StoriesPuzzlesPanel Panel(GameObject root)
        {
            StoriesPuzzlesPanel? panel=root.GetComponentInChildren<StoriesPuzzlesPanel>(true);
            Assert.IsNotNull(panel);
            return panel!;
        }
        private static void SimulatePortrait(HeadquartersB0View view,float scale)
        {
            HeadquartersV2Layout l=HeadquartersV2Layout.For(HeadquartersV2Profile.GalaxyS26Ultra);
            view.ConfigureLayoutSimulation(HeadquartersV2Profile.GalaxyS26Ultra,
                new Rect(0,l.SafeTop,l.Width,l.Height-l.SafeTop-l.SafeBottom),scale);
        }
        private static void CaptureCanvas(GameObject canvasRoot,string path)
        {
            Canvas canvas=canvasRoot.GetComponent<Canvas>();
            Assert.IsNotNull(canvas);
            HeadquartersV2Layout layout=HeadquartersV2Layout.For(HeadquartersV2Profile.GalaxyS26Ultra);
            var cameraObject=new GameObject("B1B3OwnedCaptureCamera",typeof(Camera));
            Camera camera=cameraObject.GetComponent<Camera>();
            var target=new RenderTexture(layout.Width,layout.Height,24,RenderTextureFormat.ARGB32);
            Texture2D? pixels=null;
            RenderTexture? previous=RenderTexture.active;
            RenderMode oldMode=canvas.renderMode;
            Camera? oldCamera=canvas.worldCamera;
            float oldDistance=canvas.planeDistance;
            try
            {
                camera.enabled=false;camera.clearFlags=CameraClearFlags.SolidColor;
                camera.backgroundColor=Color.black;camera.orthographic=true;
                camera.transform.position=new Vector3(0f,0f,-10f);
                camera.targetTexture=target;Assert.IsTrue(target.Create());
                canvas.renderMode=RenderMode.ScreenSpaceCamera;
                canvas.worldCamera=camera;canvas.planeDistance=1f;
                Canvas.ForceUpdateCanvases();camera.Render();
                RenderTexture.active=target;
                pixels=new Texture2D(layout.Width,layout.Height,TextureFormat.RGB24,false);
                pixels.ReadPixels(new Rect(0,0,layout.Width,layout.Height),0,0);
                pixels.Apply(false,false);
                var colors=new HashSet<int>();
                foreach(Color32 color in pixels.GetPixels32())
                    colors.Add(color.r*65536+color.g*256+color.b);
                Assert.Greater(colors.Count,12,"Route capture must contain readable UI, not a solid fill.");
                byte[] png=pixels.EncodeToPNG();Assert.Greater(png.Length,1024);
                using var file=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None);
                file.Write(png,0,png.Length);file.Flush(true);
            }
            finally
            {
                canvas.renderMode=oldMode;canvas.worldCamera=oldCamera;
                canvas.planeDistance=oldDistance;RenderTexture.active=previous;
                camera.targetTexture=null;target.Release();
                UnityEngine.Object.Destroy(target);UnityEngine.Object.Destroy(cameraObject);
                if(pixels!=null)UnityEngine.Object.Destroy(pixels);
            }
        }
        private static HeadquartersLocalStore Store(string root,SyntheticProfileProvider provider)
        {
            string baselinePath=Path.Combine(Application.dataPath,
                HeadquartersB0Composition.BaselineAssetPath.Substring(7));
            byte[] baseline=File.ReadAllBytes(baselinePath);
            Assert.IsTrue(HeadquartersB0Composition.TryBuildRules(baseline,
                out HeadquartersRules? rules,out _));
            return new HeadquartersLocalStore(root,provider,
                new HeadquartersLocalCodec(provider,rules!));
        }
        private static HeadquartersSnapshot Snapshot(HeadquartersLocalStore store,SyntheticProfile profile)
        {
            StoreLoadResult result=store.Load(profile.ProfileId);
            Assert.AreEqual(StoreLoadStatus.Found,result.Status);
            Assert.IsNotNull(result.Snapshot);
            return result.Snapshot!;
        }
        private static string ExactSaveRoot()
        {
            string? path=Environment.GetEnvironmentVariable(HeadquartersDeliveryRoot.SaveRootEnvironment);
            Assert.IsNotNull(path,"An exact owned save root is required.");
            return HeadquartersDeliveryRoot.ResolveOwnedSaveRoot(path);
        }
        private static string ExactOutput(string attempt)
        {
            string? path=Environment.GetEnvironmentVariable("DV_B1B3_LOCAL_OUTPUT_ROOT");
            string repo=Path.GetFullPath(Path.Combine(Application.dataPath,"..",".."));
            string expected=Path.Combine(repo,"builds","DV-B1B3-LOCAL-ROUTE","runtime",attempt);
            if(string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path) ||
                !string.Equals(Path.GetFullPath(path),expected,StringComparison.OrdinalIgnoreCase))
                throw new IOException("Exact local route output required.");
            return expected;
        }
        private static string PostQaOutput()
        {
            string? path=Environment.GetEnvironmentVariable("DV_B1B3_LOCAL_OUTPUT_ROOT");
            string repo=Path.GetFullPath(Path.Combine(Application.dataPath,"..",".."));
            string parent=Path.Combine(repo,"builds","DV-B1B3-LOCAL-ROUTE","post-qa");
            if(string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path) ||
                !Path.GetFullPath(path).StartsWith(parent+Path.DirectorySeparatorChar,
                    StringComparison.OrdinalIgnoreCase))
                throw new IOException("Fresh post-QA output path required.");
            return Path.GetFullPath(path);
        }
        private static string PreviousOutput()
        {
            string repo=Path.GetFullPath(Path.Combine(Application.dataPath,"..",".."));
            return Path.Combine(repo,"builds","DV-B1B3-LOCAL-ROUTE","runtime","attempt02");
        }
        private sealed class FaultingStore : IHeadquartersStore
        {
            private readonly IHeadquartersStore inner;
            public FaultingStore(IHeadquartersStore inner) =>
                this.inner=inner ?? throw new ArgumentNullException(nameof(inner));
            public bool FailAfterWriteOnce {get;set;}
            public StoreLoadResult Load(ProfileId id) => inner.Load(id);
            public StoreSaveStatus TrySave(ProfileId id,HeadquartersSnapshot candidate,
                long expectedRevision)
            {
                StoreSaveStatus status=inner.TrySave(id,candidate,expectedRevision);
                if(status==StoreSaveStatus.Saved && FailAfterWriteOnce)
                {FailAfterWriteOnce=false;return StoreSaveStatus.Failure;}
                return status;
            }
        }
    }
}
