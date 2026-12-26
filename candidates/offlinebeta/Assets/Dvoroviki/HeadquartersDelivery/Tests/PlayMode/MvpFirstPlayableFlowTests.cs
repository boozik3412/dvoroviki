#nullable enable
#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using Dvoroviki.HeadquartersDelivery.Client;
using Dvoroviki.Headquarters.Client;
using Dvoroviki.StoriesPuzzles.Client;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using NUnit.Framework;

namespace Dvoroviki.HeadquartersDelivery.Tests.PlayMode
{
    public sealed class MvpFirstPlayableFlowTests
    {
        [UnityTest]
        public IEnumerator MvpUi002ScrollableReadingAndAllPuzzleControlsAtBothTextSizes()
        {
            string repo = Path.GetFullPath(Path.Combine(Application.dataPath, "../.."));
            string saves = Path.Combine(repo, "reports/DV-MVP002-UI", "body-fixture-" + Guid.NewGuid().ToString("N"));
            var root = new GameObject("MvpUi002Reader", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster), typeof(StoriesPuzzlesPanel));
            root.SetActive(false);
            try
            {
                var panel = root.GetComponent<StoriesPuzzlesPanel>();
                panel.Configure(StoryPuzzleContent.LoadFromResources(), saves, () => { }, () => { });
                foreach (int width in new[] { 320, 360, 412 })
                    foreach (float scale in new[] { 1f, 1.5f })
                    {
                        int height = width == 320 ? 740 : width == 360 ? 780 : 915;
                        Rect safe = new Rect(0, 32, width, height - 56);
                        panel.OpenStory(StoryPuzzleSlot.A, width, height, safe, scale);
                        Assert.IsTrue(panel.LayoutFits);
                        CheckButtons(root, "catalog");
                        foreach (StoryFixture story in panel.Session.Stories)
                        {
                            panel.SelectStory(story.story_id);
                            for (int page = 0; page < panel.Session.PageCount; page++)
                                Find(root, "StoryNext").onClick.Invoke();
                            CheckButtons(root, story.story_id + " factual " + scale);
                            string correct = panel.Session.FactualOptions.First(x => x.is_correct).id;
                            Find(root, "Factual" + correct).onClick.Invoke();
                            Find(root, "FactualContinue").onClick.Invoke();
                            CheckButtons(root, "personal");
                            root.GetComponentsInChildren<InputField>(true).Single().text = "MVP002_PRIVATE_SENTINEL";
                            Find(root, "SkipPersonal").onClick.Invoke();
                            Assert.AreEqual(string.Empty, root.GetComponentsInChildren<InputField>(true).Single().text);
                            Find(root, "StoryResultBack").onClick.Invoke();
                        }
                        panel.Close(); panel.OpenPuzzle(StoryPuzzleSlot.A, width, height, safe, scale);
                        CheckButtons(root, "puzzle catalog");
                        panel.SelectPuzzle("PUZ-001");
                        CheckButtons(root, "puzzle " + width + " " + scale);
                        ScrollRect scroll = root.GetComponentsInChildren<ScrollRect>(false).First(x => x.name == "BodyViewport");
                        scroll.content.anchoredPosition = new Vector2(0, 120);
                        Find(root, "CommandD").onClick.Invoke();
                        Assert.That(scroll.content.anchoredPosition.y, Is.EqualTo(120).Within(1), "Command must not reset reading position");
                        panel.Close();
                    }
                foreach (string file in Directory.GetFiles(saves, "*.json"))
                    Assert.That(File.ReadAllText(file), Does.Not.Contain("MVP002_PRIVATE_SENTINEL"));
            }
            finally { UnityEngine.Object.Destroy(root); }
            yield return null;
        }

        private static Button Find(GameObject root, string name) => root.GetComponentsInChildren<Button>(true).Single(x => x.name == name);
        private static void CheckButtons(GameObject root, string context)
        {
            Canvas.ForceUpdateCanvases();
            foreach (Button button in root.GetComponentsInChildren<Button>(false))
            {
                Rect bounds = ((RectTransform)button.transform).rect;
                Assert.GreaterOrEqual(bounds.width, 48, context + " " + button.name);
                Assert.GreaterOrEqual(bounds.height, 48, context + " " + button.name);
                Text label = button.GetComponentInChildren<Text>();
                Assert.LessOrEqual(label.preferredHeight, label.rectTransform.rect.height + 1, context + " " + button.name + " text clips");
            }
        }

        [UnityTest]
        public IEnumerator MvpFirstPlayableCompleteRouteAndSceneReopen()
        {
            const string scenePath = "Assets/Dvoroviki/HeadquartersDelivery/Scenes/MvpFirstPlayable.unity";
            string repo = Path.GetFullPath(Path.Combine(Application.dataPath, "../.."));
            string evidence = Path.Combine(repo, "reports/DV-MVP002-UI", "flow-" + Guid.NewGuid().ToString("N"));
            for (int pass = 0; pass < 2; pass++)
            {
                Scene scene = EditorSceneManager.LoadSceneInPlayMode(scenePath, new LoadSceneParameters(LoadSceneMode.Additive));
                for (int i = 0; i < 120 && !scene.isLoaded; i++) yield return null;
                Assert.IsTrue(scene.isLoaded);
                var root = scene.GetRootGameObjects().Single(x => x.name == "DvorovikiMvpRoot");
                var layout = HeadquartersV2Layout.For(HeadquartersV2Profile.GalaxyS26Ultra);
                root.GetComponent<HeadquartersB0View>().ConfigureLayoutSimulation(HeadquartersV2Profile.GalaxyS26Ultra,
                    new Rect(0, layout.SafeTop, layout.Width, layout.Height - layout.SafeTop - layout.SafeBottom), 1);
                var proof = root.GetComponent<MvpPlaythroughProof>();
                yield return proof.Run(pass == 1, evidence + "-" + pass, false);
                Assert.IsTrue(proof.Completed, proof.Failure);
                yield return SceneManager.UnloadSceneAsync(scene);
            }
            Assert.IsFalse(SceneManager.GetSceneByPath(StoriesPuzzlesDuelBridge.ChalkScenePath).isLoaded);
        }
    }
}
#endif
