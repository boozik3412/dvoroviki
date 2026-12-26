#nullable enable
using System;
using System.IO;
using System.Security;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;

namespace Dvoroviki.StoriesPuzzles.Client
{
    public enum StoryPuzzleSlot { A, B }

    [Serializable] public sealed class StoryProgress
    {
        public int schema_version = StoryPuzzleContent.LocalVersion;
        public string content_id = StoryPuzzleContent.StoryContentId;
        public string content_sha256 = StoryPuzzleContent.StorySha256;
        public string synthetic_slot = string.Empty;
        public int page_index;
        public bool completed;
    }

    [Serializable] public sealed class PuzzleProgress
    {
        public int schema_version = StoryPuzzleContent.LocalVersion;
        public string content_id = StoryPuzzleContent.PuzzleId;
        public string content_sha256 = StoryPuzzleContent.PuzzleSha256;
        public string synthetic_slot = string.Empty;
        public int hints_used;
        public int mistakes;
        public bool solved;
    }

    /// <summary>Private synthetic-only local progress; never stores answers, rewards or account identifiers.</summary>
    public sealed class StoryPuzzleLocalStore
    {
        private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);
        private readonly string root;

        public StoryPuzzleLocalStore(string absoluteRoot)
        {
            if (string.IsNullOrWhiteSpace(absoluteRoot) || !Path.IsPathFullyQualified(absoluteRoot))
                throw new ArgumentException("A qualified owned local root is required.", nameof(absoluteRoot));
            root = Path.GetFullPath(absoluteRoot);
            if (string.Equals(root, Path.GetPathRoot(root), StringComparison.OrdinalIgnoreCase))
                throw new SecurityException("The local root cannot be a filesystem root.");
            VerifyNoReparse(root);
        }

        public string Root => root;
        public StoryProgress LoadStory(StoryPuzzleSlot slot) =>
            LoadStory(slot, StoryPuzzleContent.StoryId);

        public StoryProgress LoadStory(StoryPuzzleSlot slot, string storyId)
        {
            StorySpec spec = StoryPuzzleContent.GetStorySpec(storyId);
            string path = StoryPath(slot, storyId);
            if (!File.Exists(path)) return NewStory(slot, storyId);
            StoryProgress? state = Read<StoryProgress>(path, "schema_version", "content_id",
                "content_sha256", "synthetic_slot", "page_index", "completed");
            if (state == null || state.schema_version != StoryPuzzleContent.LocalVersion ||
                state.content_id != spec.ContentId || state.content_sha256 != spec.Sha256 ||
                state.synthetic_slot != slot.ToString() || state.page_index < 0 ||
                state.page_index >= spec.PageCount)
                throw new InvalidDataException("The local story progress is not trusted: " + storyId);
            return state;
        }

        public PuzzleProgress LoadPuzzle(StoryPuzzleSlot slot) =>
            LoadPuzzle(slot, StoryPuzzleContent.PuzzleId);

        public PuzzleProgress LoadPuzzle(StoryPuzzleSlot slot, string puzzleId)
        {
            string path = PuzzlePath(slot, puzzleId);
            if (!File.Exists(path)) return NewPuzzle(slot, puzzleId);
            PuzzleProgress? state = Read<PuzzleProgress>(path, "schema_version", "content_id",
                "content_sha256", "synthetic_slot", "hints_used", "mistakes", "solved");
            if (state == null || state.schema_version != StoryPuzzleContent.LocalVersion ||
                state.content_id != puzzleId ||
                state.content_sha256 != StoryPuzzleContent.PuzzleSha256 ||
                state.synthetic_slot != slot.ToString() || state.hints_used < 0 ||
                state.hints_used > 2 || state.mistakes < 0 || state.mistakes > 999)
                throw new InvalidDataException("The local puzzle progress is not trusted: " + puzzleId);
            return state;
        }

        public void SaveStory(StoryPuzzleSlot slot, StoryProgress state) =>
            SaveStory(slot, StoryPuzzleContent.StoryId, state);

        public void SaveStory(StoryPuzzleSlot slot, string storyId, StoryProgress state)
        {
            StorySpec spec = StoryPuzzleContent.GetStorySpec(storyId);
            string path = StoryPath(slot, storyId);
            if (state == null || state.schema_version != StoryPuzzleContent.LocalVersion ||
                state.content_id != spec.ContentId || state.content_sha256 != spec.Sha256 ||
                state.synthetic_slot != slot.ToString() || state.page_index < 0 ||
                state.page_index >= spec.PageCount)
                throw new ArgumentException("Invalid local story progress.", nameof(state));
            if (File.Exists(path)) LoadStory(slot, storyId); // Preserve unknown/malformed legacy bytes.
            Write(path, JsonUtility.ToJson(state));
        }

        public void SavePuzzle(StoryPuzzleSlot slot, PuzzleProgress state)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            SavePuzzle(slot, state.content_id, state);
        }

        public void SavePuzzle(StoryPuzzleSlot slot, string puzzleId, PuzzleProgress state)
        {
            string path = PuzzlePath(slot, puzzleId);
            if (state == null || state.schema_version != StoryPuzzleContent.LocalVersion ||
                state.content_id != puzzleId ||
                state.content_sha256 != StoryPuzzleContent.PuzzleSha256 ||
                state.synthetic_slot != slot.ToString() || state.hints_used < 0 ||
                state.hints_used > 2 || state.mistakes < 0 || state.mistakes > 999)
                throw new ArgumentException("Invalid local puzzle progress.", nameof(state));
            if (File.Exists(path)) LoadPuzzle(slot, puzzleId); // Never replace malformed/unknown legacy bytes.
            Write(path, JsonUtility.ToJson(state));
        }

        public static StoryProgress NewStory(StoryPuzzleSlot slot) =>
            NewStory(slot, StoryPuzzleContent.StoryId);
        public static StoryProgress NewStory(StoryPuzzleSlot slot, string storyId)
        {
            StorySpec spec = StoryPuzzleContent.GetStorySpec(storyId);
            return new StoryProgress { synthetic_slot = SlotToken(slot), content_id = spec.ContentId,
                content_sha256 = spec.Sha256 };
        }
        public static PuzzleProgress NewPuzzle(StoryPuzzleSlot slot) =>
            NewPuzzle(slot, StoryPuzzleContent.PuzzleId);
        public static PuzzleProgress NewPuzzle(StoryPuzzleSlot slot, string puzzleId)
        {
            PuzzleCatalog.Get(puzzleId);
            return new PuzzleProgress { synthetic_slot = SlotToken(slot), content_id = puzzleId };
        }

        public string StoryPath(StoryPuzzleSlot slot) => StoryPath(slot, StoryPuzzleContent.StoryId);
        public string StoryPath(StoryPuzzleSlot slot, string storyId)
        {
            StorySpec spec = StoryPuzzleContent.GetStorySpec(storyId);
            return Path.Combine(root, spec.ContentId + ".local-v1." + SlotToken(slot) + ".json");
        }
        public string PuzzlePath(StoryPuzzleSlot slot) => PuzzlePath(slot, StoryPuzzleContent.PuzzleId);
        public string PuzzlePath(StoryPuzzleSlot slot, string puzzleId)
        {
            PuzzleCatalog.Get(puzzleId);
            return Path.Combine(root, puzzleId + ".local-v1." + SlotToken(slot) + ".json");
        }

        private static string SlotToken(StoryPuzzleSlot slot)
        {
            if (slot != StoryPuzzleSlot.A && slot != StoryPuzzleSlot.B)
                throw new ArgumentOutOfRangeException(nameof(slot));
            return slot.ToString();
        }

        private static T? Read<T>(string path, params string[] requiredFields) where T : class
        {
            VerifyNoReparse(path);
            FileInfo file = new FileInfo(path);
            if (file.Length <= 0 || file.Length > 4096)
                throw new InvalidDataException("The local progress size is invalid.");
            string json;
            try { json = StrictUtf8.GetString(File.ReadAllBytes(path)); }
            catch (DecoderFallbackException error)
            { throw new InvalidDataException("The local progress cannot be decoded.", error); }
            foreach (string field in requiredFields)
                if (Regex.Matches(json, "\"" + Regex.Escape(field) + "\"\\s*:").Count != 1)
                    throw new InvalidDataException("The local progress has missing or duplicate fields.");
            try { return JsonUtility.FromJson<T>(json); }
            catch (Exception error) when (error is ArgumentException || error is DecoderFallbackException)
            { throw new InvalidDataException("The local progress cannot be decoded.", error); }
        }

        private void Write(string path, string json)
        {
            VerifyNoReparse(root);
            Directory.CreateDirectory(root);
            VerifyNoReparse(path);
            byte[] bytes = StrictUtf8.GetBytes(json);
            if (bytes.Length > 4096) throw new InvalidDataException("The local progress is too large.");
            using (var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true);
            }
        }

        private static void VerifyNoReparse(string path)
        {
            FileSystemInfo? cursor = File.Exists(path) ? (FileSystemInfo)new FileInfo(path) : new DirectoryInfo(path);
            while (cursor != null)
            {
                if (cursor.Exists && (cursor.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new SecurityException("Local progress through a reparse point is forbidden.");
                cursor = cursor is DirectoryInfo directory ? directory.Parent :
                    new FileInfo(cursor.FullName).Directory;
            }
        }
    }
}
