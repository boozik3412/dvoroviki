#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Dvoroviki.R1.Content
{
    public sealed class EnergyDraftPreview
    {
        private readonly EnergyPuzzle map;
        private readonly HashSet<string> connected;
        private EnergyDraftPreview(EnergyPuzzle map, EnergyPuzzle.Edge[] selected)
        {
            this.map = map; Selected = Array.AsReadOnly(selected);
            connected = new HashSet<string>(StringComparer.Ordinal) { map.Source };
            var queue = new Queue<string>(); queue.Enqueue(map.Source);
            while (queue.Count > 0)
            {
                string node = queue.Dequeue();
                foreach (EnergyPuzzle.Edge edge in selected)
                {
                    string? next = edge.A == node ? edge.B : edge.B == node ? edge.A : null;
                    if (next != null && connected.Add(next)) queue.Enqueue(next);
                }
            }
        }
        public IReadOnlyList<EnergyPuzzle.Edge> Selected { get; }
        public bool AtLimit => Selected.Count >= map.MaximumEdges;
        public int ConnectedTargets => map.Targets.Count(connected.Contains);
        public bool IsConnected(string id) => connected.Contains(id);
        public bool IsSelected(EnergyPuzzle.Edge edge) => Selected.Any(x => x.Key == edge.Key);
        public static EnergyDraftPreview Create(EnergyPuzzle map, IReadOnlyList<EnergyPuzzle.Edge> selected)
        {
            if (map == null || selected == null) throw new ArgumentNullException();
            if (selected.Count > map.MaximumEdges || selected.Any(x => x == null) ||
                selected.Select(x => x.Key).Distinct(StringComparer.Ordinal).Count() != selected.Count ||
                selected.Any(x => !map.Edges.Any(e => e.Key == x.Key)))
                throw new InvalidDataException("Invalid energy draft.");
            return new EnergyDraftPreview(map, selected.Select(x => map.Edges.Single(e => e.Key == x.Key)).ToArray());
        }
        // Actual source coordinate bounds, not an assumed 0..100 drawing scale.
        public float Horizontal(string id) => Coordinate(map.Nodes.Single(n => n.Id == id).X, map.Nodes.Min(n => n.X), map.Nodes.Max(n => n.X));
        public float Vertical(string id) => Coordinate(map.Nodes.Single(n => n.Id == id).Y, map.Nodes.Min(n => n.Y), map.Nodes.Max(n => n.Y));
        private static float Coordinate(int value, int minimum, int maximum) => maximum == minimum ? .5f : (float)(value - minimum) / (maximum - minimum);
    }

    public sealed class SequenceDraftPreview
    {
        private SequenceDraftPreview(SequencePuzzle map, string[] order)
        { Order = Array.AsReadOnly(order); Remaining = map.Cards.Count - order.Length; }
        public IReadOnlyList<string> Order { get; }
        public int Remaining { get; }
        public int Position(string id)
        {
            for (int i = 0; i < Order.Count; i++) if (Order[i] == id) return i + 1;
            return 0;
        }
        public static SequenceDraftPreview Create(SequencePuzzle map, IReadOnlyList<string> order)
        {
            if (map == null || order == null) throw new ArgumentNullException();
            if (order.Count > map.Cards.Count || order.Distinct(StringComparer.Ordinal).Count() != order.Count ||
                order.Any(id => !map.Cards.Any(card => card.Id == id)))
                throw new InvalidDataException("Invalid sequence draft.");
            return new SequenceDraftPreview(map, order.ToArray());
        }
    }

    public static class PuzzleDraftEditing
    {
        // False means a full draft: no silent truncation, replacement or save.
        public static bool ToggleEdge(EnergyPuzzle map, List<EnergyPuzzle.Edge> selected, EnergyPuzzle.Edge choice)
        {
            EnergyDraftPreview preview = EnergyDraftPreview.Create(map, selected);
            EnergyPuzzle.Edge? canonical = choice == null ? null : map.Edges.SingleOrDefault(e => e.Key == choice.Key);
            if (canonical == null) throw new InvalidDataException("Unknown edge.");
            int index = selected.FindIndex(e => e.Key == canonical.Key);
            if (index >= 0) { selected.RemoveAt(index); return true; }
            if (preview.AtLimit) return false;
            selected.Add(canonical); return true;
        }
        public static void ToggleCard(SequencePuzzle map, List<string> order, string id)
        {
            SequenceDraftPreview.Create(map, order);
            if (!map.Cards.Any(card => card.Id == id)) throw new InvalidDataException("Unknown card.");
            int index = order.IndexOf(id);
            if (index >= 0) order.RemoveAt(index); else order.Add(id);
        }
    }
}
