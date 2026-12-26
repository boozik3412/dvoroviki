#nullable enable
using System;
using System.Collections;
using System.IO;
using Dvoroviki.Headquarters.Client;
using Dvoroviki.StoriesPuzzles.Client;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Dvoroviki.StoriesPuzzles.Client.Tests.PlayMode
{
    public sealed class StoryPuzzleFlowTests
    {
        [UnityTest]
        public IEnumerator SixProfilesAt100And150KeepReadableTargetsAndSafeAreaFailureVisible()
        {
            Guid nonce = Guid.NewGuid(); string owned = OwnedRoot(nonce);
            GameObject root = NewPanelRoot();
            try
            {
                StoriesPuzzlesPanel panel = root.GetComponent<StoriesPuzzlesPanel>();
                panel.Configure(StoryPuzzleContent.LoadFromResources(), owned, () => { }, () => { });
                foreach (HeadquartersV2Profile profile in Enum.GetValues(typeof(HeadquartersV2Profile)))
                {
                    HeadquartersV2Layout v2 = HeadquartersV2Layout.For(profile);
                    Rect safe = new Rect(0f, v2.SafeTop, v2.Width,
                        v2.Height - v2.SafeTop - v2.SafeBottom);
                    foreach (float scale in new[] { 1f, 1.5f })
                    {
                        panel.OpenStory(StoryPuzzleSlot.A, v2.Width, v2.Height, safe, scale);
                        yield return null;
                        Assert.IsTrue(panel.LayoutFits, profile + " story " + scale);
                        Assert.AreEqual(StoriesPuzzlesScreen.StoryCatalog, panel.Screen);
                        ScrollRect scroll = root.transform.Find("StoryPages/StoryPageScroll")
                            .GetComponent<ScrollRect>();
                        Assert.IsTrue(scroll.vertical);
                        Assert.IsNotNull(scroll.viewport.GetComponent<Mask>());
                        Text page = root.transform.Find("StoryPages/StoryPageScroll/Viewport/Content/ContentText")
                            .GetComponent<Text>();
                        foreach (StoryFixture story in panel.Session.Stories)
                        {
                            RectTransform target = root.transform.Find("StoryCatalog/Catalog" + story.story_id)
                                .GetComponent<RectTransform>();
                            Assert.GreaterOrEqual(target.rect.width, 48f);
                            Assert.GreaterOrEqual(target.rect.height, 48f);
                            panel.SelectStory(story.story_id);
                            Assert.AreEqual(StoriesPuzzlesScreen.StoryPages, panel.Screen);
                            Assert.AreEqual(story.pages!.Length, panel.Session.PageCount);
                            Assert.That(page.text, Does.Contain(story.title));
                            Assert.GreaterOrEqual(page.fontSize, scale == 1f ? 18 : 27);
                            root.transform.Find("StoryPages/StoryPrevious").GetComponent<Button>()
                                .onClick.Invoke();
                            Assert.AreEqual(StoriesPuzzlesScreen.StoryCatalog, panel.Screen);
                        }
                        Assert.GreaterOrEqual(root.transform.Find("M3Close")
                            .GetComponent<RectTransform>().rect.height, 48f);
                        panel.Close();
                        panel.OpenPuzzle(StoryPuzzleSlot.A, v2.Width, v2.Height, safe, scale);
                        yield return null;
                        Assert.IsTrue(panel.LayoutFits, profile + " catalog " + scale);
                        Assert.AreEqual(StoriesPuzzlesScreen.PuzzleCatalog, panel.Screen);
                        foreach (PuzzleMap map in PuzzleCatalog.All)
                        {
                            RectTransform target = root.transform.Find("PuzzleCatalog/Catalog" + map.Id)
                                .GetComponent<RectTransform>();
                            Assert.GreaterOrEqual(target.rect.width, 48f);
                            Assert.GreaterOrEqual(target.rect.height, 48f);
                            panel.SelectPuzzle(map.Id);
                            Assert.AreEqual(StoriesPuzzlesScreen.Puzzle, panel.Screen);
                            Assert.IsTrue(panel.LayoutFits, profile + " " + map.Id + " " + scale);
                            Assert.GreaterOrEqual(root.transform.Find("PuzzleScreen/CommandU")
                                .GetComponent<RectTransform>().rect.width, 48f);
                            Text board = root.transform.Find("PuzzleScreen/PuzzleBoard")
                                .GetComponent<Text>();
                            Assert.AreEqual(map.Board(), board.text);
                            Assert.GreaterOrEqual(board.fontSize, scale == 1f ? 24 : 36);
                            root.transform.Find("PuzzleScreen/PuzzleBackToCatalog")
                                .GetComponent<Button>().onClick.Invoke();
                            Assert.AreEqual(StoriesPuzzlesScreen.PuzzleCatalog, panel.Screen);
                        }
                        panel.Close();
                    }
                }
                HeadquartersV2Layout narrow = HeadquartersV2Layout.For(HeadquartersV2Profile.GalaxyA17);
                panel.OpenPuzzle(StoryPuzzleSlot.A, narrow.Width, narrow.Height,
                    new Rect(25f, narrow.SafeTop + 35f, narrow.Width - 50f,
                        narrow.Height - narrow.SafeTop - narrow.SafeBottom - 70f), 1.5f);
                yield return null;
                Assert.IsFalse(panel.LayoutFits);
                Assert.IsTrue(root.transform.Find("M3SafeAreaWarning").gameObject.activeSelf);
                Assert.IsFalse(root.transform.Find("PuzzleCatalog").gameObject.activeSelf);
                Assert.IsTrue(root.transform.Find("M3Close").GetComponent<Button>().interactable);
            }
            finally { UnityEngine.Object.Destroy(root); CleanupOwned(owned, nonce); }
            yield return null;
        }

        [UnityTest]
        public IEnumerator ReaderPuzzleInputIsLocalPrivateAndRestartsPerAB()
        {
            Guid nonce = Guid.NewGuid(); string owned = OwnedRoot(nonce);
            GameObject root = NewPanelRoot();
            int closes = 0;
            try
            {
                StoriesPuzzlesPanel panel = root.GetComponent<StoriesPuzzlesPanel>();
                panel.Configure(StoryPuzzleContent.LoadFromResources(), owned, () => closes++, () => { });
                HeadquartersV2Layout v2 = HeadquartersV2Layout.For(HeadquartersV2Profile.GalaxyS26Ultra);
                Rect safe = new Rect(0f, v2.SafeTop, v2.Width,
                    v2.Height - v2.SafeTop - v2.SafeBottom);
                panel.OpenStory(StoryPuzzleSlot.A, v2.Width, v2.Height, safe, 1f);
                yield return null;
                Assert.AreEqual(StoriesPuzzlesScreen.StoryCatalog, panel.Screen);
                panel.SelectStory("STORY-001");
                panel.Session.SetPage(4);
                root.transform.Find("StoryPages/StoryNext").GetComponent<Button>().onClick.Invoke();
                Assert.AreEqual(StoriesPuzzlesScreen.StoryFactual, panel.Screen);
                root.transform.Find("StoryFactual/FactualB").GetComponent<Button>().onClick.Invoke();
                Text explanation = root.transform.Find("StoryFactual/FactualExplanationScroll/Viewport/Content/ContentText")
                    .GetComponent<Text>();
                Assert.That(explanation.text, Does.Contain("Опоры оставили"));
                root.transform.Find("StoryFactual/FactualContinue").GetComponent<Button>().onClick.Invoke();
                Assert.AreEqual(StoriesPuzzlesScreen.StoryPersonal, panel.Screen);
                InputField answer = root.transform.Find("StoryPersonal/PersonalAnswer").GetComponent<InputField>();
                const string sentinel = "PRIVATE_ANSWER_SHOULD_NOT_PERSIST_63289";
                answer.text = sentinel;
                root.transform.Find("StoryPersonal/SkipPersonal").GetComponent<Button>().onClick.Invoke();
                Assert.IsTrue(panel.Session.StoryCompleted);
                Assert.AreEqual(string.Empty, answer.text);
                panel.Close();
                Assert.AreEqual(1, closes);
                panel.OpenStory(StoryPuzzleSlot.B, v2.Width, v2.Height, safe, 1f);
                panel.SelectStory("STORY-001");
                Assert.AreEqual(0, panel.Session.PageIndex);
                Assert.IsFalse(panel.Session.StoryCompleted);
                panel.Close();
                panel.OpenPuzzle(StoryPuzzleSlot.A, v2.Width, v2.Height, safe, 1f);
                Assert.AreEqual(StoriesPuzzlesScreen.PuzzleCatalog, panel.Screen);
                root.transform.Find("PuzzleCatalog/CatalogPUZ-001").GetComponent<Button>().onClick.Invoke();
                foreach (char command in "DDRDRR")
                    root.transform.Find("PuzzleScreen/Command" + command).GetComponent<Button>().onClick.Invoke();
                root.transform.Find("PuzzleScreen/RunPuzzle").GetComponent<Button>().onClick.Invoke();
                Assert.IsTrue(panel.Session.PuzzleSolved);
                root.transform.Find("PuzzleScreen/PuzzleReplay").GetComponent<Button>().onClick.Invoke();
                Assert.IsTrue(panel.Session.PuzzleSolved);
                root.transform.Find("PuzzleScreen/PuzzleBackToCatalog").GetComponent<Button>().onClick.Invoke();
                Assert.AreEqual(StoriesPuzzlesScreen.PuzzleCatalog, panel.Screen);
                root.transform.Find("PuzzleCatalog/CatalogPUZ-006").GetComponent<Button>().onClick.Invoke();
                Assert.IsFalse(panel.Session.PuzzleSolved);
                foreach (char command in "URRRUU")
                    root.transform.Find("PuzzleScreen/Command" + command).GetComponent<Button>().onClick.Invoke();
                root.transform.Find("PuzzleScreen/RunPuzzle").GetComponent<Button>().onClick.Invoke();
                Assert.IsTrue(panel.Session.PuzzleSolved);
                panel.Close();
                panel.OpenPuzzle(StoryPuzzleSlot.B, v2.Width, v2.Height, safe, 1f);
                panel.SelectPuzzle("PUZ-001");
                Assert.IsFalse(panel.Session.PuzzleSolved);
                panel.Close();
                var store = new StoryPuzzleLocalStore(owned);
                foreach (string path in new[] { store.StoryPath(StoryPuzzleSlot.A),
                    store.PuzzlePath(StoryPuzzleSlot.A) })
                {
                    string json = File.ReadAllText(path);
                    Assert.That(json, Does.Not.Contain(sentinel));
                    Assert.That(json, Does.Not.Contain("xp"));
                    Assert.That(json, Does.Not.Contain("sparks"));
                }
                var reopened = new StoryPuzzleSession(StoryPuzzleContent.LoadFromResources(), store,
                    StoryPuzzleSlot.A);
                Assert.AreEqual(4, reopened.PageIndex);
                Assert.IsTrue(reopened.StoryCompleted);
                Assert.IsTrue(reopened.PuzzleSolved);
            }
            finally { UnityEngine.Object.Destroy(root); CleanupOwned(owned, nonce); }
            yield return null;
        }

        [UnityTest]
        public IEnumerator ThreeStoryPersonalAnswersClearOnClosePauseAndProfileChange()
        {
            Guid nonce = Guid.NewGuid(); string owned = OwnedRoot(nonce);
            GameObject root = NewPanelRoot();
            const string sentinel = "PRIVATE_READING002_REDACTED";
            try
            {
                StoriesPuzzlesPanel panel = root.GetComponent<StoriesPuzzlesPanel>();
                panel.Configure(StoryPuzzleContent.LoadFromResources(), owned, () => { }, () => { });
                HeadquartersV2Layout v2 = HeadquartersV2Layout.For(HeadquartersV2Profile.GalaxyS26Ultra);
                Rect safe = new Rect(0f, v2.SafeTop, v2.Width,
                    v2.Height - v2.SafeTop - v2.SafeBottom);
                InputField answer = root.transform.Find("StoryPersonal/PersonalAnswer")
                    .GetComponent<InputField>();
                foreach (StoryFixture item in panel.Session.Stories)
                {
                    panel.OpenStory(StoryPuzzleSlot.A, v2.Width, v2.Height, safe, 1f);
                    panel.SelectStory(item.story_id);
                    panel.Session.SetPage(item.pages!.Length - 1);
                    root.transform.Find("StoryPages/StoryNext").GetComponent<Button>().onClick.Invoke();
                    root.transform.Find("StoryFactual/FactualB").GetComponent<Button>().onClick.Invoke();
                    root.transform.Find("StoryFactual/FactualContinue")
                        .GetComponent<Button>().onClick.Invoke();
                    Assert.AreEqual(StoriesPuzzlesScreen.StoryPersonal, panel.Screen);
                    answer.text = sentinel;
                    root.SendMessage("OnApplicationPause", true);
                    Assert.AreEqual(string.Empty, answer.text);
                    answer.text = sentinel;
                    panel.Close();
                    Assert.AreEqual(string.Empty, answer.text);
                }
                panel.OpenStory(StoryPuzzleSlot.B, v2.Width, v2.Height, safe, 1f);
                panel.SelectStory("STORY-002");
                Assert.AreEqual(0, panel.Session.PageIndex);
                Assert.AreEqual(string.Empty, answer.text);
                panel.CloseForStateChange();
                if (Directory.Exists(owned))
                    foreach (string path in Directory.GetFiles(owned, "*.json"))
                        Assert.That(File.ReadAllText(path), Does.Not.Contain(sentinel));
            }
            finally { UnityEngine.Object.Destroy(root); CleanupOwned(owned, nonce); }
            yield return null;
        }

        private static GameObject NewPanelRoot()
        {
            var root = new GameObject("M3OwnedPanel", typeof(RectTransform), typeof(Canvas),
                typeof(CanvasScaler), typeof(GraphicRaycaster), typeof(StoriesPuzzlesPanel));
            root.SetActive(false);
            return root;
        }

        private static string OwnedRoot(Guid nonce)
        {
            string repository = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            string parent = Path.GetFullPath(Path.Combine(repository, "reports", "DV-M3-READING002", "Fixtures"));
            string path = Path.GetFullPath(Path.Combine(parent, nonce.ToString("N")));
            if (!path.StartsWith(parent + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new IOException("Fixture escaped the owned parent.");
            return path;
        }

        private static void CleanupOwned(string path, Guid nonce)
        {
            if (path != OwnedRoot(nonce)) throw new IOException("Exact fixture identity is required.");
            if (!Directory.Exists(path)) return;
            DirectoryInfo? cursor = new DirectoryInfo(path);
            string parent = Path.GetDirectoryName(path)!;
            while (cursor != null)
            {
                if (cursor.Exists && (cursor.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Fixture cleanup through reparse point is forbidden.");
                if (cursor.FullName == parent) break;
                cursor = cursor.Parent;
            }
            if (cursor == null) throw new IOException("Owned fixture parent is missing.");
            Directory.Delete(path, true);
        }
    }
}
