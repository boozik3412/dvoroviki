#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace Dvoroviki.StoriesPuzzles.Client
{
    /// <summary>Exact local draft fixtures. This is not a server content-version decoder.</summary>
    public sealed class StoryPuzzleContent
    {
        public const string StoryId = "STORY-001";
        public const string StoryContentId = "story_bridge";
        public const string PuzzleId = "PUZ-001";
        public const int LocalVersion = 1;
        public const string StorySha256 = "04eb395fb719233d89921ab700e4289768d10bf3668aa80cfc4bbc4c417e50c4";
        public const string Story002Sha256 = "e368cdb6dfd4c49c028535fff7427aa95faf545891b46a0b324cda4beab15e45";
        public const string Story003Sha256 = "3a5cae385043d15bb75e2df0965a9ce34aa0d83de8106ee51bc651ffccb8e590";
        public const string PuzzleSha256 = "2c5968afd0cd4d9086c894e583b6189a70cca61b1af4b7efacb53a22424323b9";
        public const string EditorialPuzzleSha256 = "48533286aca82b4e6f8edac1aaa57980824f3591c45609b48524d67a420f455a";
        private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);
        private static readonly StorySpec[] Specs =
        {
            new StorySpec(StoryId, StoryContentId, StorySha256, 5199, 5),
            new StorySpec("STORY-002", "story_lights", Story002Sha256, 5172, 6),
            new StorySpec("STORY-003", "story_second", Story003Sha256, 4803, 5)
        };

        private StoryPuzzleContent(StoryFixture[] stories)
        {
            Story = stories[0];
            Stories = Array.AsReadOnly(stories);
            Puzzle = new Puzzle001Fixture();
            Puzzles = PuzzleCatalog.All;
        }

        public static IReadOnlyList<StorySpec> StorySpecs => Array.AsReadOnly(Specs);
        public static StorySpec GetStorySpec(string id)
        {
            foreach (StorySpec spec in Specs)
                if (spec.Id == id) return spec;
            throw new ArgumentOutOfRangeException(nameof(id), "Unknown local story ID.");
        }

        public StoryFixture Story { get; }
        public IReadOnlyList<StoryFixture> Stories { get; }
        public StoryFixture GetStory(string id)
        {
            for (int i = 0; i < Specs.Length; i++)
                if (Specs[i].Id == id) return Stories[i];
            throw new ArgumentOutOfRangeException(nameof(id), "Unknown local story ID.");
        }
        /// <summary>Compatibility alias for the original local PUZ-001 adapter.</summary>
        public Puzzle001Fixture Puzzle { get; }
        public IReadOnlyList<PuzzleMap> Puzzles { get; }
        public PuzzleMap GetPuzzle(string id) => PuzzleCatalog.Get(id);

        public static StoryPuzzleContent LoadFromResources() => Load(
            Resources.Load<TextAsset>("StoriesPuzzles/Story001"),
            Resources.Load<TextAsset>("StoriesPuzzles/Story002"),
            Resources.Load<TextAsset>("StoriesPuzzles/Story003"),
            Resources.Load<TextAsset>("StoriesPuzzles/PuzzleFixtures"));

        public static StoryPuzzleContent Load(TextAsset? storyAsset, TextAsset? puzzleAsset) => Load(
            storyAsset, Resources.Load<TextAsset>("StoriesPuzzles/Story002"),
            Resources.Load<TextAsset>("StoriesPuzzles/Story003"), puzzleAsset);

        public static StoryPuzzleContent Load(TextAsset? story001, TextAsset? story002,
            TextAsset? story003, TextAsset? puzzleAsset)
        {
            if (puzzleAsset == null)
                throw new InvalidDataException("The pinned local puzzle asset is missing.");
            byte[] puzzleBytes = puzzleAsset.bytes;
            if (puzzleBytes.Length != 2532 || Sha256(puzzleBytes) != PuzzleSha256)
                throw new InvalidDataException("The pinned local puzzle bytes changed.");
            TextAsset?[] assets = { story001, story002, story003 };
            var stories = new StoryFixture[Specs.Length];
            for (int i = 0; i < Specs.Length; i++)
            {
                StorySpec spec = Specs[i];
                if (assets[i] == null) throw new InvalidDataException(spec.Id + " local asset is missing.");
                byte[] bytes = assets[i]!.bytes;
                if (bytes.Length != spec.ByteLength || Sha256(bytes) != spec.Sha256)
                    throw new InvalidDataException(spec.Id + " pinned local bytes changed.");
                StoryFixture? parsed;
                try { parsed = JsonUtility.FromJson<StoryFixture>(StrictUtf8.GetString(bytes)); }
                catch (Exception error) when (error is ArgumentException || error is DecoderFallbackException)
                { throw new InvalidDataException(spec.Id + " local JSON cannot be decoded.", error); }
                if (!ValidStory(parsed, spec))
                    throw new InvalidDataException(spec.Id + " local identity is invalid.");
                stories[i] = parsed!;
            }
            return new StoryPuzzleContent(stories);
        }

        private static bool ValidStory(StoryFixture? story, StorySpec spec)
        {
            if (story == null || story.schema_version != LocalVersion ||
                story.fixture_kind != "local_story_content" || story.story_id != spec.Id ||
                story.content_id != spec.ContentId || story.story_family != spec.ContentId ||
                story.editorial_source != "editorial-v001" || story.locale != "ru" ||
                story.status != "draft" || story.editorial_status != "not_approved" ||
                story.rights_status != "rights_review_pending" ||
                string.IsNullOrWhiteSpace(story.title) || story.pages == null ||
                story.pages.Length != spec.PageCount || story.factual_question == null ||
                story.factual_question.options == null || story.factual_question.options.Length != 3 ||
                story.open_question == null || !story.open_question.optional ||
                !story.open_question.skippable || story.open_question.graded ||
                story.open_question.answer_storage != "none" || story.reading_policy == null ||
                story.reading_policy.time_scored || story.reading_policy.microphone_required)
                return false;
            for (int i = 0; i < story.pages.Length; i++)
                if (story.pages[i] == null || story.pages[i].id != "page-0" + (i + 1) ||
                    story.pages[i].order != i + 1 || string.IsNullOrWhiteSpace(story.pages[i].text))
                    return false;
            string[] ids = { "A", "B", "C" };
            for (int i = 0; i < ids.Length; i++)
            {
                StoryOption? option = story.factual_question.options[i];
                if (option == null || option.id != ids[i] || option.is_correct != (i == 0) ||
                    string.IsNullOrWhiteSpace(option.text) || string.IsNullOrWhiteSpace(option.explanation))
                    return false;
            }
            return !string.IsNullOrWhiteSpace(story.factual_question.prompt) &&
                !string.IsNullOrWhiteSpace(story.open_question.prompt);
        }

        private static string Sha256(byte[] bytes)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
        }
    }

    public sealed class StorySpec
    {
        public StorySpec(string id, string contentId, string sha256, int byteLength, int pageCount)
        { Id = id; ContentId = contentId; Sha256 = sha256; ByteLength = byteLength; PageCount = pageCount; }
        public string Id { get; }
        public string ContentId { get; }
        public string Sha256 { get; }
        public int ByteLength { get; }
        public int PageCount { get; }
    }

    [Serializable] public sealed class StoryFixture
    {
        public int schema_version;
        public string fixture_kind = string.Empty, story_id = string.Empty, content_id = string.Empty;
        public string story_family = string.Empty, editorial_source = string.Empty, title = string.Empty;
        public string locale = string.Empty, status = string.Empty, editorial_status = string.Empty;
        public string rights_status = string.Empty;
        public StoryPage[]? pages;
        public StoryQuestion? factual_question;
        public StoryOpenQuestion? open_question;
        public StoryReadingPolicy? reading_policy;
    }
    [Serializable] public sealed class StoryPage
    { public string id = string.Empty; public int order; public string text = string.Empty; }
    [Serializable] public sealed class StoryQuestion
    { public string prompt = string.Empty; public StoryOption[]? options; }
    [Serializable] public sealed class StoryOption
    { public string id = string.Empty, text = string.Empty, explanation = string.Empty; public bool is_correct; }
    [Serializable] public sealed class StoryOpenQuestion
    { public string prompt = string.Empty, answer_storage = string.Empty; public bool optional, skippable, graded; }
    [Serializable] public sealed class StoryReadingPolicy
    { public bool time_scored, microphone_required; }

    /// <summary>Fixed PUZ-001 adapter, gated by the exact six-fixture canonical JSON hash above.</summary>
    public sealed class Puzzle001Fixture
    {
        public const string FirstHint = "Сначала попробуй вниз.";
        public const string SecondHint = "Первые две команды могут быть D, D. После них герой окажется в (0, 2)";
        public const string AuthorSolution = "DDDRRR";
        public const string Walkthrough = "Старт (0, 0) → D (0, 1) → D (0, 2) → D (0, 3) → R (1, 3) → R (2, 3) → R (3, 3). Опоры пути свободны; последняя команда приводит к цели.";
        public int Size => 4;
        public int StartX => 0;
        public int StartY => 0;
        public int GoalX => 3;
        public int GoalY => 3;
        public bool IsBlocked(int x, int y) => (x == 1 && (y == 0 || y == 1)) || (x == 2 && y == 2);

        public PuzzlePathResult Evaluate(string commands)
        {
            if (string.IsNullOrEmpty(commands) || commands.Length > 12)
                return new PuzzlePathResult(false, 0, 0, 0, "Нужно от 1 до 12 команд.");
            int x = StartX, y = StartY;
            for (int i = 0; i < commands.Length; i++)
            {
                int nextX = x, nextY = y;
                switch (commands[i])
                {
                    case 'U': nextY--; break;
                    case 'R': nextX++; break;
                    case 'D': nextY++; break;
                    case 'L': nextX--; break;
                    default: return new PuzzlePathResult(false, x, y, i,
                        "Допустимы только U/R/D/L.");
                }
                if (nextX < 0 || nextX >= Size || nextY < 0 || nextY >= Size)
                    return new PuzzlePathResult(false, x, y, i, "За край поля ходить нельзя.");
                if (IsBlocked(nextX, nextY))
                    return new PuzzlePathResult(false, x, y, i, "Клетка закрыта. Герой остаётся на месте.");
                x = nextX; y = nextY;
            }
            return x == GoalX && y == GoalY ?
                new PuzzlePathResult(true, x, y, commands.Length, "Цель достигнута. Локально решено — награды не начисляются.") :
                new PuzzlePathResult(false, x, y, commands.Length, "Маршрут закончился до цели. Попробуй снова.");
        }
    }

    public sealed class PuzzlePathResult
    {
        public PuzzlePathResult(bool solved, int x, int y, int stepsApplied, string explanation)
        { Solved = solved; X = x; Y = y; StepsApplied = stepsApplied; Explanation = explanation; }
        public bool Solved { get; }
        public int X { get; }
        public int Y { get; }
        public int StepsApplied { get; }
        public string Explanation { get; }
    }
}
