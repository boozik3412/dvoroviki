#nullable enable
using System;
using System.Collections.Generic;

namespace Dvoroviki.StoriesPuzzles.Client
{
    /// <summary>Local practice state only. No XP, sparks, server ticket or personal-answer field exists.</summary>
    public sealed class StoryPuzzleSession
    {
        private readonly StoryPuzzleContent content;
        private readonly StoryPuzzleLocalStore store;
        private readonly List<char> commands = new List<char>(12);
        private StoryProgress story;
        private PuzzleProgress puzzle;
        private StoryPuzzleSlot slot;
        private string storyId = StoryPuzzleContent.StoryId;
        private string puzzleId = StoryPuzzleContent.PuzzleId;
        private string? selectedOption;

        public StoryPuzzleSession(StoryPuzzleContent content, StoryPuzzleLocalStore store, StoryPuzzleSlot slot)
        {
            this.content = content ?? throw new ArgumentNullException(nameof(content));
            this.store = store ?? throw new ArgumentNullException(nameof(store));
            story = StoryPuzzleLocalStore.NewStory(slot);
            puzzle = StoryPuzzleLocalStore.NewPuzzle(slot);
            SwitchSlot(slot);
        }

        public StoryPuzzleSlot Slot => slot;
        public string StoryId => storyId;
        public IReadOnlyList<StoryFixture> Stories => content.Stories;
        public StoryFixture ActiveStory => content.GetStory(storyId);
        public StoryProgress ProgressForStory(string id) => store.LoadStory(slot, id);
        public int PageIndex => story.page_index;
        public int PageCount => ActiveStory.pages!.Length;
        public StoryPage CurrentPage => ActiveStory.pages![story.page_index];
        public bool StoryCompleted => story.completed;
        public string StoryTitle => ActiveStory.title;
        public string FactualPrompt => ActiveStory.factual_question!.prompt;
        public StoryOption[] FactualOptions => ActiveStory.factual_question!.options!;
        public string PersonalPrompt => ActiveStory.open_question!.prompt;
        public bool CanFinishStory => story.page_index == PageCount - 1 && selectedOption != null;
        public int HintCount => puzzle.hints_used;
        public int MistakeCount => puzzle.mistakes;
        public bool PuzzleSolved => puzzle.solved;
        public bool WalkthroughAvailable => puzzle.mistakes >= 3;
        public string Commands => new string(commands.ToArray());
        public PuzzleMap Puzzle => content.GetPuzzle(puzzleId);
        public string PuzzleId => puzzleId;
        public IReadOnlyList<PuzzleMap> Puzzles => content.Puzzles;
        public PuzzleProgress ProgressFor(string id) => store.LoadPuzzle(slot, id);

        public void SelectStory(string id)
        {
            content.GetStory(id);
            StoryProgress next = store.LoadStory(slot, id);
            storyId = id;
            story = next;
            selectedOption = null;
        }

        public void RepeatStory()
        {
            if (!story.completed) throw new InvalidOperationException("Only a completed story can restart.");
            SetPage(0); // Local read status remains; replay never grants another reward.
        }

        public void SelectPuzzle(string id)
        {
            content.GetPuzzle(id);
            PuzzleProgress next = store.LoadPuzzle(slot, id);
            puzzleId = id;
            puzzle = next;
            commands.Clear();
        }

        public void SwitchSlot(StoryPuzzleSlot next)
        {
            if (next != StoryPuzzleSlot.A && next != StoryPuzzleSlot.B)
                throw new ArgumentOutOfRangeException(nameof(next));
            StoryProgress newStory = store.LoadStory(next, storyId);
            PuzzleProgress newPuzzle = store.LoadPuzzle(next, puzzleId);
            slot = next;
            story = newStory;
            puzzle = newPuzzle;
            selectedOption = null;
            commands.Clear();
        }

        public void SetPage(int index)
        {
            if (index < 0 || index >= PageCount) throw new ArgumentOutOfRangeException(nameof(index));
            story.page_index = index;
            selectedOption = null;
            store.SaveStory(slot, storyId, story);
        }

        public StoryOption ChooseFactualOption(string optionId)
        {
            foreach (StoryOption option in FactualOptions)
            {
                if (option.id != optionId) continue;
                selectedOption = optionId; // Ephemeral UI feedback, never saved.
                return option;
            }
            throw new ArgumentOutOfRangeException(nameof(optionId));
        }

        public void FinishStory()
        {
            if (!CanFinishStory) throw new InvalidOperationException("Read page five and try the factual question first.");
            story.completed = true;
            store.SaveStory(slot, storyId, story);
        }

        public bool AddCommand(char command)
        {
            if (command != 'U' && command != 'R' && command != 'D' && command != 'L')
                throw new ArgumentOutOfRangeException(nameof(command));
            if (commands.Count >= 12) return false;
            commands.Add(command);
            return true;
        }

        public void RemoveLastCommand()
        { if (commands.Count > 0) commands.RemoveAt(commands.Count - 1); }
        public void Replay() => commands.Clear();

        public PuzzlePathResult RunPuzzle()
        {
            PuzzlePathResult result = Puzzle.Evaluate(Commands);
            if (result.Solved)
            {
                puzzle.solved = true;
                store.SavePuzzle(slot, puzzleId, puzzle);
            }
            else
            {
                puzzle.mistakes = Math.Min(999, puzzle.mistakes + 1);
                store.SavePuzzle(slot, puzzleId, puzzle);
            }
            return result;
        }

        public string UseNextHint()
        {
            if (puzzle.hints_used >= 2) return "Обе бесплатные подсказки уже открыты.";
            puzzle.hints_used++;
            store.SavePuzzle(slot, puzzleId, puzzle);
            return puzzle.hints_used == 1 ? Puzzle.FirstHint : Puzzle.SecondHint;
        }

        public string GetWalkthrough()
        {
            if (!WalkthroughAvailable) throw new InvalidOperationException("Разбор открывается после трёх ошибок.");
            return Puzzle.Walkthrough();
        }
    }
}
