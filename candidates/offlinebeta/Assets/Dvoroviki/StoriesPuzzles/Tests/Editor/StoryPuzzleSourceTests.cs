#nullable enable
using System;
using System.IO;
using System.Security.Cryptography;
using Dvoroviki.StoriesPuzzles.Client;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Dvoroviki.StoriesPuzzles.Client.Tests.Editor
{
    public sealed class StoryPuzzleSourceTests
    {
        private const string StoryPath = "Assets/Dvoroviki/StoriesPuzzles/Resources/StoriesPuzzles/Story001.json";
        private const string PuzzlePath = "Assets/Dvoroviki/StoriesPuzzles/Resources/StoriesPuzzles/PuzzleFixtures.json";

        [Test]
        public void ExactAcceptedAssetsKeepFivePagesExplanationsAndDraftBoundary()
        {
            TextAsset story = AssetDatabase.LoadAssetAtPath<TextAsset>(StoryPath);
            TextAsset puzzles = AssetDatabase.LoadAssetAtPath<TextAsset>(PuzzlePath);
            Assert.IsNotNull(story); Assert.IsNotNull(puzzles);
            Assert.AreEqual(StoryPuzzleContent.StorySha256, Sha(story.bytes));
            Assert.AreEqual(StoryPuzzleContent.PuzzleSha256, Sha(puzzles.bytes));
            StoryPuzzleContent content = StoryPuzzleContent.Load(story, puzzles);
            Assert.AreEqual(5, content.Story.pages!.Length);
            Assert.AreEqual("page-01", content.Story.pages[0].id);
            Assert.AreEqual("page-05", content.Story.pages[4].id);
            Assert.AreEqual("STORY-001", content.Story.story_id);
            Assert.AreEqual("story_bridge", content.Story.content_id);
            Assert.AreEqual("draft", content.Story.status);
            Assert.AreEqual("not_approved", content.Story.editorial_status);
            Assert.AreEqual("rights_review_pending", content.Story.rights_status);
            Assert.AreEqual("A", content.Story.factual_question!.options![0].id);
            Assert.IsTrue(content.Story.factual_question.options[0].is_correct);
            Assert.IsFalse(content.Story.factual_question.options[1].is_correct);
            Assert.IsNotEmpty(content.Story.factual_question.options[1].explanation);
            Assert.IsTrue(content.Story.open_question!.skippable);
            Assert.AreEqual("none", content.Story.open_question.answer_storage);
            Assert.AreEqual("Сначала попробуй вниз.", Puzzle001Fixture.FirstHint);
            Assert.AreEqual("Первые две команды могут быть D, D. После них герой окажется в (0, 2)",
                Puzzle001Fixture.SecondHint);
        }

        [Test]
        public void MutatedFixtureBytesFailClosedBeforeJsonConsumption()
        {
            TextAsset story = AssetDatabase.LoadAssetAtPath<TextAsset>(StoryPath);
            TextAsset puzzles = AssetDatabase.LoadAssetAtPath<TextAsset>(PuzzlePath);
            var changedStory = new TextAsset(story.text + " ");
            var changedPuzzle = new TextAsset(puzzles.text + " ");
            try
            {
                Assert.Throws<InvalidDataException>(() => StoryPuzzleContent.Load(changedStory, puzzles));
                Assert.Throws<InvalidDataException>(() => StoryPuzzleContent.Load(story, changedPuzzle));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(changedStory);
                UnityEngine.Object.DestroyImmediate(changedPuzzle);
            }
        }

        [Test]
        public void PuzzleAcceptsAlternativeValidRouteAndRejectsInvalidOrOverlongRoutes()
        {
            Puzzle001Fixture puzzle = StoryPuzzleContent.LoadFromResources().Puzzle;
            Assert.IsTrue(puzzle.Evaluate(Puzzle001Fixture.AuthorSolution).Solved);
            Assert.IsTrue(puzzle.Evaluate("DDRDRR").Solved, "Any valid path is accepted.");
            PuzzlePathResult blocked = puzzle.Evaluate("R");
            Assert.IsFalse(blocked.Solved); Assert.AreEqual(0, blocked.X); Assert.AreEqual(0, blocked.Y);
            Assert.IsFalse(puzzle.Evaluate(string.Empty).Solved);
            Assert.IsFalse(puzzle.Evaluate("DDDDDDDDDDDDD").Solved);
            Assert.IsFalse(puzzle.Evaluate("X").Solved);
            Assert.IsFalse(puzzle.Evaluate("DDD").Solved);
        }

        [Test]
        public void AllSixMapsMatchPinnedSourcesAndAcceptAlternatePaths()
        {
            string repository = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            string canonical = Path.Combine(repository, "data", "puzzle_fixtures.json");
            string editorial = Path.Combine(repository, "content", "p1", "editorial-v001", "PUZZLES.md");
            Assert.AreEqual(StoryPuzzleContent.PuzzleSha256, Sha(File.ReadAllBytes(canonical)));
            Assert.AreEqual(StoryPuzzleContent.EditorialPuzzleSha256, Sha(File.ReadAllBytes(editorial)));
            string source = File.ReadAllText(editorial);
            Assert.AreEqual(6, PuzzleCatalog.All.Count);
            string[] solutions = { "DDDRRR", "UUURRR", "RRRDDD", "DDDLLL", "DRRRDD", "URRRUU" };
            int[][] starts = { new[] { 0, 0 }, new[] { 0, 3 }, new[] { 0, 0 },
                new[] { 3, 0 }, new[] { 0, 0 }, new[] { 0, 3 } };
            int[][] goals = { new[] { 3, 3 }, new[] { 3, 0 }, new[] { 3, 3 },
                new[] { 0, 3 }, new[] { 3, 3 }, new[] { 3, 0 } };
            string[] blockedFirst = { "R", "R", "D", "L", "R", "R" };
            string[] boards = { "S#··\n·#··\n··#·\n···G", "···G\n·##·\n····\nS#··",
                "S···\n###·\n····\n···G", "··#S\n··#·\n·#··\nG···",
                "S#·#\n····\n·##·\n···G", "···G\n·##·\n····\nS#·#" };
            for (int i = 0; i < 6; i++)
            {
                PuzzleMap map = PuzzleCatalog.All[i];
                Assert.AreEqual("PUZ-00" + (i + 1), map.Id);
                Assert.AreEqual(4, map.Size);
                Assert.AreEqual(starts[i][0], map.Start.x); Assert.AreEqual(starts[i][1], map.Start.y);
                Assert.AreEqual(goals[i][0], map.Goal.x); Assert.AreEqual(goals[i][1], map.Goal.y);
                Assert.AreEqual(solutions[i], map.AuthorSolution);
                Assert.AreEqual(boards[i], map.Board().Replace("  ", string.Empty), map.Id);
                Assert.IsTrue(map.Evaluate(map.AuthorSolution).Solved, map.Id);
                char inverse = map.AuthorSolution[0] == 'D' ? 'U' :
                    map.AuthorSolution[0] == 'U' ? 'D' : 'L';
                string alternate = map.AuthorSolution[0] + inverse.ToString() + map.AuthorSolution;
                Assert.IsTrue(map.Evaluate(alternate).Solved, map.Id + " alternate");
                PuzzlePathResult wall = map.Evaluate(blockedFirst[i]);
                Assert.IsFalse(wall.Solved); Assert.AreEqual(map.Start.x, wall.X);
                Assert.AreEqual(map.Start.y, wall.Y);
                PuzzlePathResult edge = map.Evaluate(map.Start.x == 0 ? "L" : "R");
                Assert.IsFalse(edge.Solved); Assert.AreEqual(map.Start.x, edge.X);
                Assert.AreEqual(map.Start.y, edge.Y);
                Assert.IsFalse(map.Evaluate(string.Empty).Solved);
                Assert.IsFalse(map.Evaluate("RRRRRRRRRRRRR").Solved);
                Assert.IsFalse(map.Evaluate("X").Solved);
                Assert.That(source, Does.Contain(map.FirstHint));
                Assert.That(source, Does.Contain(map.SecondHint));
                foreach (string note in map.StepNotes) Assert.That(source, Does.Contain(note));
                Assert.That(map.Walkthrough(), Does.Contain("Цель"));
                Assert.That(map.SecondHint, Does.Not.Contain(map.AuthorSolution));
            }
        }

        [Test]
        public void SixPuzzleProgressIsolatedBySlotAndIdAndLegacyBytesRemainReadable()
        {
            Guid nonce = Guid.NewGuid(); string root = OwnedRoot(nonce);
            Assert.IsFalse(Directory.Exists(root));
            try
            {
                var store = new StoryPuzzleLocalStore(root);
                var legacy = StoryPuzzleLocalStore.NewPuzzle(StoryPuzzleSlot.A);
                legacy.hints_used = 1; legacy.mistakes = 2; legacy.solved = true;
                store.SavePuzzle(StoryPuzzleSlot.A, legacy);
                string legacyPath = store.PuzzlePath(StoryPuzzleSlot.A);
                byte[] before = File.ReadAllBytes(legacyPath);
                var session = new StoryPuzzleSession(StoryPuzzleContent.LoadFromResources(), store,
                    StoryPuzzleSlot.A);
                Assert.IsTrue(session.PuzzleSolved); Assert.AreEqual(1, session.HintCount);
                CollectionAssert.AreEqual(before, File.ReadAllBytes(legacyPath), "Read must not migrate/replace legacy bytes.");
                for (int i = 1; i < 6; i++)
                {
                    PuzzleMap map = PuzzleCatalog.All[i];
                    session.SelectPuzzle(map.Id);
                    Assert.IsFalse(session.PuzzleSolved, map.Id);
                    Assert.AreEqual(0, session.HintCount); Assert.AreEqual(0, session.MistakeCount);
                    Assert.Throws<InvalidOperationException>(() => session.GetWalkthrough());
                    Assert.AreEqual(map.FirstHint, session.UseNextHint());
                    Assert.AreEqual(map.SecondHint, session.UseNextHint());
                    Assert.AreEqual("Обе бесплатные подсказки уже открыты.", session.UseNextHint());
                    Assert.IsFalse(session.RunPuzzle().Solved);
                    Assert.IsFalse(session.RunPuzzle().Solved);
                    Assert.IsFalse(session.RunPuzzle().Solved);
                    Assert.AreEqual(3, session.MistakeCount);
                    Assert.That(session.GetWalkthrough(), Does.Contain("Цель"));
                    foreach (char direction in map.AuthorSolution) Assert.IsTrue(session.AddCommand(direction));
                    Assert.IsTrue(session.RunPuzzle().Solved, map.Id);
                    session.Replay(); Assert.IsTrue(session.PuzzleSolved);
                }
                session.SwitchSlot(StoryPuzzleSlot.B);
                foreach (PuzzleMap map in PuzzleCatalog.All)
                {
                    session.SelectPuzzle(map.Id);
                    Assert.IsFalse(session.PuzzleSolved, "B " + map.Id);
                    Assert.AreEqual(0, session.HintCount, "B " + map.Id);
                }
                var reopened = new StoryPuzzleSession(StoryPuzzleContent.LoadFromResources(), store,
                    StoryPuzzleSlot.A);
                Assert.IsTrue(reopened.PuzzleSolved, "PUZ-001 legacy");
                for (int i = 1; i < 6; i++)
                {
                    reopened.SelectPuzzle(PuzzleCatalog.All[i].Id);
                    Assert.IsTrue(reopened.PuzzleSolved);
                    Assert.AreEqual(2, reopened.HintCount);
                    Assert.AreEqual(3, reopened.MistakeCount);
                }
                CollectionAssert.AreEqual(before, File.ReadAllBytes(legacyPath));
                Assert.Throws<ArgumentOutOfRangeException>(() => store.LoadPuzzle(StoryPuzzleSlot.A, "PUZ-999"));
            }
            finally { CleanupOwned(root, nonce); }
        }

        [Test]
        public void MalformedOrUnknownVersionSaveIsNeverReplaced()
        {
            Guid nonce = Guid.NewGuid(); string root = OwnedRoot(nonce);
            try
            {
                var store = new StoryPuzzleLocalStore(root);
                string path = store.PuzzlePath(StoryPuzzleSlot.A, "PUZ-004");
                Directory.CreateDirectory(root);
                foreach (string bad in new[] { "{bad json", "{\"schema_version\":99}",
                    "{\"schema_version\":1,\"content_id\":\"PUZ-004\"}",
                    "{\"schema_version\":1,\"schema_version\":1,\"content_id\":\"PUZ-004\"}" })
                {
                    File.WriteAllText(path, bad);
                    byte[] original = File.ReadAllBytes(path);
                    Assert.Throws<InvalidDataException>(() => store.LoadPuzzle(StoryPuzzleSlot.A, "PUZ-004"));
                    Assert.Throws<InvalidDataException>(() => store.SavePuzzle(StoryPuzzleSlot.A,
                        "PUZ-004", StoryPuzzleLocalStore.NewPuzzle(StoryPuzzleSlot.A, "PUZ-004")));
                    CollectionAssert.AreEqual(original, File.ReadAllBytes(path));
                }
            }
            finally { CleanupOwned(root, nonce); }
        }

        [Test]
        public void LocalProgressRestartsPerSyntheticSlotWithoutPrivateAnswerOrRewards()
        {
            Guid nonce = Guid.NewGuid();
            string root = OwnedRoot(nonce);
            Assert.IsFalse(Directory.Exists(root));
            try
            {
                var store = new StoryPuzzleLocalStore(root);
                StoryPuzzleContent content = StoryPuzzleContent.LoadFromResources();
                var session = new StoryPuzzleSession(content, store, StoryPuzzleSlot.A);
                Assert.AreEqual(0, session.PageIndex);
                session.SetPage(4);
                Assert.IsFalse(session.StoryCompleted);
                Assert.Throws<InvalidOperationException>(() => session.GetWalkthrough());
                Assert.AreEqual(Puzzle001Fixture.FirstHint, session.UseNextHint());
                Assert.AreEqual(Puzzle001Fixture.SecondHint, session.UseNextHint());
                Assert.AreEqual(2, session.HintCount);
                Assert.IsFalse(session.RunPuzzle().Solved);
                Assert.IsFalse(session.RunPuzzle().Solved);
                Assert.IsFalse(session.RunPuzzle().Solved);
                Assert.AreEqual(3, session.MistakeCount);
                Assert.IsTrue(session.WalkthroughAvailable);
                Assert.That(session.GetWalkthrough(), Does.Contain("(3, 3)"));
                session.SwitchSlot(StoryPuzzleSlot.B);
                Assert.AreEqual(0, session.PageIndex);
                Assert.AreEqual(0, session.HintCount);
                Assert.AreEqual(0, session.MistakeCount);
                Assert.IsFalse(session.StoryCompleted);
                session.SetPage(2);
                session.SwitchSlot(StoryPuzzleSlot.A);
                Assert.AreEqual(4, session.PageIndex);
                Assert.AreEqual(2, session.HintCount);
                session.ChooseFactualOption("B");
                session.FinishStory();
                foreach (char command in "DDRDRR") Assert.IsTrue(session.AddCommand(command));
                Assert.IsTrue(session.RunPuzzle().Solved);
                session.Replay();
                Assert.AreEqual(string.Empty, session.Commands);
                Assert.IsTrue(session.PuzzleSolved, "Replay must not erase first local solve.");
                var reopened = new StoryPuzzleSession(content, store, StoryPuzzleSlot.A);
                Assert.AreEqual(4, reopened.PageIndex);
                Assert.IsTrue(reopened.StoryCompleted);
                Assert.IsTrue(reopened.PuzzleSolved);
                reopened.SwitchSlot(StoryPuzzleSlot.B);
                Assert.AreEqual(2, reopened.PageIndex);
                Assert.IsFalse(reopened.PuzzleSolved);
                foreach (string path in new[] { store.StoryPath(StoryPuzzleSlot.A),
                    store.PuzzlePath(StoryPuzzleSlot.A) })
                {
                    string json = File.ReadAllText(path);
                    Assert.That(json, Does.Not.Contain("answer"));
                    Assert.That(json, Does.Not.Contain("xp"));
                    Assert.That(json, Does.Not.Contain("sparks"));
                    Assert.That(json, Does.Not.Contain("ticket"));
                }
            }
            finally { CleanupOwned(root, nonce); }
        }

        private static string Sha(byte[] bytes)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
        }

        private static string OwnedRoot(Guid nonce)
        {
            string project = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            string parent = Path.GetFullPath(Path.Combine(project, "reports", "DV-M3-READING002", "Fixtures"));
            string owned = Path.GetFullPath(Path.Combine(parent, nonce.ToString("N")));
            if (!owned.StartsWith(parent + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new IOException("Fixture escaped its owned parent.");
            return owned;
        }

        private static void CleanupOwned(string root, Guid nonce)
        {
            if (root != OwnedRoot(nonce)) throw new IOException("Only the exact owned fixture may be removed.");
            if (!Directory.Exists(root)) return;
            DirectoryInfo? current = new DirectoryInfo(root);
            string parent = Path.GetDirectoryName(root)!;
            while (current != null)
            {
                if (current.Exists && (current.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Fixture cleanup through a reparse point is forbidden.");
                if (current.FullName == parent) break;
                current = current.Parent;
            }
            if (current == null) throw new IOException("Owned fixture parent was not found.");
            Directory.Delete(root, true);
        }
    }
}
