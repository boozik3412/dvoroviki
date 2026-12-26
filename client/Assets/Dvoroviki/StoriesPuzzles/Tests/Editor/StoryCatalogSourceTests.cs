#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using Dvoroviki.StoriesPuzzles.Client;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Dvoroviki.StoriesPuzzles.Client.Tests.Editor
{
    public sealed class StoryCatalogSourceTests
    {
        private const string ResourceRoot = "Assets/Dvoroviki/StoriesPuzzles/Resources/StoriesPuzzles/";

        [Test]
        public void ThreeExactStoriesHaveDistinctPagesQuestionsAndPrivatePolicy()
        {
            string repository = RepositoryPath();
            string[] sources = { "content/p1/story001-source-v001/story.json",
                "content/p1/stories002003-source-v001/story002.json",
                "content/p1/stories002003-source-v001/story003.json" };
            string[] resources = { "Story001.json", "Story002.json", "Story003.json" };
            string[] titles = { "Мост, который попросил помощи", "Окно с тремя огоньками",
                "Второе место и первая находка" };
            int[] lengths = { 5, 6, 5 };
            StoryPuzzleContent content = StoryPuzzleContent.LoadFromResources();
            Assert.AreEqual(3, content.Stories.Count);
            Assert.AreEqual(3, StoryPuzzleContent.StorySpecs.Count);
            for (int i = 0; i < 3; i++)
            {
                StorySpec spec = StoryPuzzleContent.StorySpecs[i];
                byte[] original = File.ReadAllBytes(Path.Combine(repository, sources[i]));
                TextAsset asset = AssetDatabase.LoadAssetAtPath<TextAsset>(ResourceRoot + resources[i]);
                Assert.IsNotNull(asset);
                CollectionAssert.AreEqual(original, asset.bytes, spec.Id);
                Assert.AreEqual(spec.ByteLength, original.Length);
                Assert.AreEqual(spec.Sha256, Sha(original));
                StoryFixture story = content.GetStory(spec.Id);
                Assert.AreEqual(spec.Id, story.story_id);
                Assert.AreEqual(spec.ContentId, story.content_id);
                Assert.AreEqual(titles[i], story.title);
                Assert.AreEqual(lengths[i], story.pages!.Length);
                for (int p = 0; p < lengths[i]; p++)
                {
                    Assert.AreEqual("page-0" + (p + 1), story.pages[p].id);
                    Assert.AreEqual(p + 1, story.pages[p].order);
                    Assert.IsNotEmpty(story.pages[p].text);
                }
                StoryOption[] options = story.factual_question!.options!;
                Assert.AreEqual(3, options.Length);
                for (int option = 0; option < 3; option++)
                {
                    Assert.AreEqual(new[] { "A", "B", "C" }[option], options[option].id);
                    Assert.AreEqual(option == 0, options[option].is_correct);
                    Assert.IsNotEmpty(options[option].explanation);
                }
                Assert.IsTrue(story.open_question!.optional && story.open_question.skippable);
                Assert.IsFalse(story.open_question.graded);
                Assert.AreEqual("none", story.open_question.answer_storage);
                Assert.IsFalse(story.reading_policy!.time_scored);
                Assert.IsFalse(story.reading_policy.microphone_required);
                Assert.AreEqual("draft", story.status);
                Assert.AreEqual("not_approved", story.editorial_status);
                Assert.AreEqual("rights_review_pending", story.rights_status);
            }
            Assert.That(content.GetStory("STORY-002").pages![3].text,
                Does.Contain("В настоящем мире с электрическими вещами помогает взрослый"));
            Assert.That(content.GetStory("STORY-003").factual_question!.options![1].explanation,
                Does.Contain("на следующий день"));
        }

        [Test]
        public void ChangedStory002Or003BytesFailClosed()
        {
            TextAsset one = AssetDatabase.LoadAssetAtPath<TextAsset>(ResourceRoot + "Story001.json");
            TextAsset two = AssetDatabase.LoadAssetAtPath<TextAsset>(ResourceRoot + "Story002.json");
            TextAsset three = AssetDatabase.LoadAssetAtPath<TextAsset>(ResourceRoot + "Story003.json");
            TextAsset puzzle = AssetDatabase.LoadAssetAtPath<TextAsset>(ResourceRoot + "PuzzleFixtures.json");
            Assert.IsNotNull(one); Assert.IsNotNull(two); Assert.IsNotNull(three); Assert.IsNotNull(puzzle);
            var changedTwo = new TextAsset(two.text + " ");
            var changedThree = new TextAsset(three.text + " ");
            try
            {
                Assert.Throws<InvalidDataException>(() => StoryPuzzleContent.Load(
                    one, changedTwo, three, puzzle));
                Assert.Throws<InvalidDataException>(() => StoryPuzzleContent.Load(
                    one, two, changedThree, puzzle));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(changedTwo);
                UnityEngine.Object.DestroyImmediate(changedThree);
            }
        }

        [Test]
        public void ThreeStoriesPersistSeparatelyBySlotAndKeepLegacyAndPuzzleBytes()
        {
            Guid nonce = Guid.NewGuid(); string root = OwnedRoot(nonce);
            Assert.IsFalse(Directory.Exists(root));
            try
            {
                var store = new StoryPuzzleLocalStore(root);
                StoryProgress legacy = StoryPuzzleLocalStore.NewStory(StoryPuzzleSlot.A);
                legacy.page_index = 4; legacy.completed = true;
                store.SaveStory(StoryPuzzleSlot.A, legacy);
                byte[] originalLegacy = File.ReadAllBytes(store.StoryPath(StoryPuzzleSlot.A));
                var originalPuzzles = new Dictionary<string, byte[]>();
                for (int i = 0; i < PuzzleCatalog.All.Count; i++)
                {
                    string id = PuzzleCatalog.All[i].Id;
                    PuzzleProgress state = StoryPuzzleLocalStore.NewPuzzle(StoryPuzzleSlot.A, id);
                    state.hints_used = i % 3; state.solved = i % 2 == 0;
                    store.SavePuzzle(StoryPuzzleSlot.A, id, state);
                    originalPuzzles.Add(id, File.ReadAllBytes(store.PuzzlePath(StoryPuzzleSlot.A, id)));
                }
                StoryPuzzleContent content = StoryPuzzleContent.LoadFromResources();
                var session = new StoryPuzzleSession(content, store, StoryPuzzleSlot.A);
                Assert.AreEqual(4, session.PageIndex); Assert.IsTrue(session.StoryCompleted);
                for (int i = 1; i < 3; i++)
                {
                    StoryFixture item = content.Stories[i];
                    session.SelectStory(item.story_id);
                    Assert.AreEqual(0, session.PageIndex);
                    Assert.IsFalse(session.StoryCompleted);
                    session.SetPage(item.pages!.Length - 1);
                    Assert.AreEqual(item.pages.Length, session.PageCount);
                    Assert.AreEqual(item.factual_question!.options![1].explanation,
                        session.ChooseFactualOption("B").explanation);
                    session.FinishStory();
                    Assert.IsTrue(session.StoryCompleted);
                    session.RepeatStory();
                    Assert.AreEqual(0, session.PageIndex);
                    Assert.IsTrue(session.StoryCompleted);
                }
                session.SwitchSlot(StoryPuzzleSlot.B);
                foreach (StoryFixture item in content.Stories)
                {
                    session.SelectStory(item.story_id);
                    Assert.IsFalse(session.StoryCompleted, "B " + item.story_id);
                    Assert.AreEqual(0, session.PageIndex, "B " + item.story_id);
                }
                var reopened = new StoryPuzzleSession(content, store, StoryPuzzleSlot.A);
                Assert.IsTrue(reopened.StoryCompleted);
                for (int i = 1; i < 3; i++)
                {
                    reopened.SelectStory(content.Stories[i].story_id);
                    Assert.IsTrue(reopened.StoryCompleted);
                    Assert.AreEqual(0, reopened.PageIndex);
                }
                CollectionAssert.AreEqual(originalLegacy, File.ReadAllBytes(store.StoryPath(StoryPuzzleSlot.A)));
                foreach (PuzzleMap map in PuzzleCatalog.All)
                    CollectionAssert.AreEqual(originalPuzzles[map.Id],
                        File.ReadAllBytes(store.PuzzlePath(StoryPuzzleSlot.A, map.Id)), map.Id);
                Assert.Throws<ArgumentOutOfRangeException>(() => session.SelectStory("STORY-999"));
            }
            finally { CleanupOwned(root, nonce); }
        }

        [Test]
        public void MalformedOrUnknownStoryProgressNeverReplacesExistingBytes()
        {
            Guid nonce = Guid.NewGuid(); string root = OwnedRoot(nonce);
            try
            {
                var store = new StoryPuzzleLocalStore(root);
                Directory.CreateDirectory(root);
                foreach (string id in new[] { "STORY-002", "STORY-003" })
                {
                    string path = store.StoryPath(StoryPuzzleSlot.A, id);
                    string valid = JsonUtility.ToJson(StoryPuzzleLocalStore.NewStory(StoryPuzzleSlot.A, id));
                    foreach (string bad in new[] { "{bad json", "{\"schema_version\":1}",
                        valid.Replace("\"schema_version\":1", "\"schema_version\":99") })
                    {
                        File.WriteAllText(path, bad);
                        byte[] original = File.ReadAllBytes(path);
                        Assert.Throws<InvalidDataException>(() => store.LoadStory(StoryPuzzleSlot.A, id));
                        Assert.Throws<InvalidDataException>(() => store.SaveStory(StoryPuzzleSlot.A,
                            id, StoryPuzzleLocalStore.NewStory(StoryPuzzleSlot.A, id)));
                        CollectionAssert.AreEqual(original, File.ReadAllBytes(path));
                    }
                }
            }
            finally { CleanupOwned(root, nonce); }
        }

        private static string RepositoryPath() =>
            Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));

        private static string Sha(byte[] bytes)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
        }

        private static string OwnedRoot(Guid nonce)
        {
            string parent = Path.GetFullPath(Path.Combine(RepositoryPath(), "reports",
                "DV-M3-READING002", "Fixtures"));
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
