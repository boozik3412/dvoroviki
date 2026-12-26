#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Dvoroviki.R1.Content;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Dvoroviki.R1.Tests
{
    public sealed class PuzzleDraftEditingTests
    {
        private static R1Puzzle Puzzle(string id, string hash)
        {
#if UNITY_EDITOR
            byte[] bytes = UnityEngine.Resources.Load<UnityEngine.TextAsset>("R1Content/puzzles/" + id).bytes;
#else
            byte[] bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "puzzle-usability-fixtures", id + ".json"));
#endif
            return R1Puzzle.Parse(bytes, hash);
        }
        private static R1Puzzle Energy() => Puzzle("PUZ-013", "8ce5e9e0d610d2cfa9c10b9726ecf871f211a81e810a09e5bcb1b867a5105647");
        private static R1Puzzle Sequence() => Puzzle("PUZ-025", "63691decd6900842de86210c7f4a3706dba2b1f90130431638f484e564fdc948");
        private static string SaveEdges(IEnumerable<EnergyPuzzle.Edge> edges) => new JObject
            { ["edges"] = JArray.FromObject(edges.Select(e => new[] { e.A, e.B }).ToArray()) }.ToString(Formatting.None);

        [Test] public void EnergyCapRefusesAdditionButAllowsRemovalAndReplacement()
        {
            EnergyPuzzle map = Energy().Energy!; var edges = new List<EnergyPuzzle.Edge>();
            Assert.That(PuzzleDraftEditing.ToggleEdge(map, edges, new EnergyPuzzle.Edge("A", "B")), Is.True);
            Assert.That(PuzzleDraftEditing.ToggleEdge(map, edges, new EnergyPuzzle.Edge("B", "D")), Is.True);
            var full = EnergyDraftPreview.Create(map, edges); string before = SaveEdges(edges);
            Assert.That(full.AtLimit, Is.True); Assert.That(full.ConnectedTargets, Is.EqualTo(1));
            Assert.That(PuzzleDraftEditing.ToggleEdge(map, edges, new EnergyPuzzle.Edge("A", "C")), Is.False);
            Assert.That(SaveEdges(edges), Is.EqualTo(before));
            Assert.That(PuzzleDraftEditing.ToggleEdge(map, edges, new EnergyPuzzle.Edge("B", "A")), Is.True);
            Assert.That(edges.Count, Is.EqualTo(1)); Assert.That(edges[0].A, Is.EqualTo("B"));
            Assert.That(EnergyDraftPreview.Create(map, edges).ConnectedTargets, Is.Zero);
            Assert.That(PuzzleDraftEditing.ToggleEdge(map, edges, new EnergyPuzzle.Edge("A", "C")), Is.True);
            Assert.That(full.Selected.Count, Is.EqualTo(2)); Assert.That(full.IsConnected("D"), Is.True);
        }
        [Test] public void SelectedGraphAndReopenedGraphAgreeWithActualEnergyValidator()
        {
            R1Puzzle puzzle = Energy(); EnergyPuzzle map = puzzle.Energy!;
            // All admissible subsets of the actual four-edge task, not a new graph rule oracle.
            for (int mask = 0; mask < (1 << map.Edges.Count); mask++)
            {
                var selected = map.Edges.Where((e, i) => (mask & (1 << i)) != 0).ToList();
                if (selected.Count > map.MaximumEdges) continue;
                var p = EnergyDraftPreview.Create(map, selected); string saved = SaveEdges(selected);
                Assert.That(p.ConnectedTargets == map.Targets.Count, Is.EqualTo(puzzle.Evaluate(saved).Kind == AnswerKind.Solved));
                var reopened = ((JArray)JObject.Parse(saved)["edges"]!).Select(x => new EnergyPuzzle.Edge((string)x[1]!, (string)x[0]!)).ToList();
                var restored = EnergyDraftPreview.Create(map, reopened);
                Assert.That(restored.ConnectedTargets, Is.EqualTo(p.ConnectedTargets));
                foreach (var node in map.Nodes) Assert.That(restored.IsConnected(node.Id), Is.EqualTo(p.IsConnected(node.Id)));
                foreach (var edge in map.Edges) Assert.That(restored.IsSelected(edge), Is.EqualTo(p.IsSelected(edge)));
            }
            var empty = EnergyDraftPreview.Create(map, Array.Empty<EnergyPuzzle.Edge>());
            Assert.That(empty.Horizontal("A"), Is.Zero); Assert.That(empty.Horizontal("D"), Is.EqualTo(1f));
            Assert.That(empty.Horizontal("B"), Is.EqualTo(.5f)); Assert.That(empty.Vertical("B"), Is.Zero);
            Assert.That(empty.Vertical("C"), Is.EqualTo(1f));
        }
        [Test] public void InvalidEnergyInputIsRejectedWithoutChangingSelection()
        {
            EnergyPuzzle map = Energy().Energy!; var valid = new List<EnergyPuzzle.Edge> { map.Edges[0] };
            string before = SaveEdges(valid);
            Assert.Throws<InvalidDataException>(() => PuzzleDraftEditing.ToggleEdge(map, valid, new EnergyPuzzle.Edge("A", "D")));
            Assert.That(SaveEdges(valid), Is.EqualTo(before));
            Assert.Throws<InvalidDataException>(() => EnergyDraftPreview.Create(map, new[] { new EnergyPuzzle.Edge("A", "B"), new EnergyPuzzle.Edge("B", "A") }));
            Assert.Throws<InvalidDataException>(() => EnergyDraftPreview.Create(map, map.Edges.Take(3).ToArray()));
            Assert.Throws<InvalidDataException>(() => EnergyDraftPreview.Create(map, new[] { new EnergyPuzzle.Edge("A", "D") }));
        }
        [Test] public void RemovingMiddleCardPreservesOtherOrderAndAppendUsesLastSlot()
        {
            SequencePuzzle map = Sequence().Sequence!; var order = new List<string> { "draw", "look", "notice" };
            var full = SequenceDraftPreview.Create(map, order);
            Assert.That(full.Remaining, Is.Zero); Assert.That(full.Position("look"), Is.EqualTo(2));
            PuzzleDraftEditing.ToggleCard(map, order, "look");
            Assert.That(order, Is.EqualTo(new[] { "draw", "notice" }));
            var removed = SequenceDraftPreview.Create(map, order);
            Assert.That(removed.Position("notice"), Is.EqualTo(2)); Assert.That(removed.Remaining, Is.EqualTo(1));
            PuzzleDraftEditing.ToggleCard(map, order, "look");
            Assert.That(order, Is.EqualTo(new[] { "draw", "notice", "look" }));
            Assert.That(SequenceDraftPreview.Create(map, order).Position("look"), Is.EqualTo(3));
            Assert.That(full.Order, Is.EqualTo(new[] { "draw", "look", "notice" }));
        }
        [Test] public void ReopenedSequenceKeepsNumberingAndExistingUndoRemovesOnlyLast()
        {
            SequencePuzzle map = Sequence().Sequence!; var order = new List<string> { "draw", "notice" };
            string saved = new JObject { ["order"] = new JArray(order) }.ToString(Formatting.None);
            var restored = JObject.Parse(saved)["order"]!.Values<string>().Select(x => x!).ToList();
            var preview = SequenceDraftPreview.Create(map, restored);
            Assert.That(preview.Position("draw"), Is.EqualTo(1)); Assert.That(preview.Position("notice"), Is.EqualTo(2));
            Assert.That(preview.Position("look"), Is.Zero); Assert.That(preview.Remaining, Is.EqualTo(1));
            restored.RemoveAt(restored.Count - 1); // Existing panel UndoSequence operation, unchanged.
            Assert.That(SequenceDraftPreview.Create(map, restored).Order, Is.EqualTo(new[] { "draw" }));
            Assert.That(order, Is.EqualTo(new[] { "draw", "notice" }));
        }
        [Test] public void InvalidSequenceInputCannotRemoveOrInsertCards()
        {
            SequencePuzzle map = Sequence().Sequence!; var order = new List<string> { "look", "draw" };
            Assert.Throws<InvalidDataException>(() => PuzzleDraftEditing.ToggleCard(map, order, "foreign"));
            Assert.That(order, Is.EqualTo(new[] { "look", "draw" }));
            Assert.Throws<InvalidDataException>(() => SequenceDraftPreview.Create(map, new[] { "look", "look" }));
            Assert.Throws<InvalidDataException>(() => SequenceDraftPreview.Create(map, new[] { "foreign" }));
            var duplicate = new List<string> { "look", "look" };
            Assert.Throws<InvalidDataException>(() => PuzzleDraftEditing.ToggleCard(map, duplicate, "look"));
            Assert.That(duplicate, Is.EqualTo(new[] { "look", "look" }));
        }
    }
}
