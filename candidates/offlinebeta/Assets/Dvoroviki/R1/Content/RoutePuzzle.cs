#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace Dvoroviki.R1.Content
{
    public readonly struct GridPoint : IEquatable<GridPoint>
    {
        public GridPoint(int x, int y) { X = x; Y = y; }
        public int X { get; } public int Y { get; }
        public bool Equals(GridPoint other) => X == other.X && Y == other.Y;
        public override bool Equals(object? other) => other is GridPoint point && Equals(point);
        public override int GetHashCode() => (X * 397) ^ Y;
    }
    public sealed class RoutePuzzle
    {
        private RoutePuzzle(int size, GridPoint start, GridPoint goal, GridPoint[] blocked)
        { Size = size; Start = start; Goal = goal; Blocked = Array.AsReadOnly(blocked); }
        public int Size { get; }
        public GridPoint Start { get; }
        public GridPoint Goal { get; }
        public IReadOnlyList<GridPoint> Blocked { get; }
        internal static RoutePuzzle Parse(JObject definition, string id)
        {
            StrictContentJson.Keys(definition, "id", "size", "start", "goal", "blocked", "solution", "hint");
            if (StrictContentJson.Text(definition["id"]) != id) throw new InvalidDataException("Route ID mismatch.");
            int size = StrictContentJson.Integer(definition["size"], 4, 6);
            GridPoint start = Point(definition["start"], size), goal = Point(definition["goal"], size);
            GridPoint[] blocked = StrictContentJson.Array(definition["blocked"], 0, size * size - 2).Select(x => Point(x, size)).ToArray();
            if (start.Equals(goal) || blocked.Distinct().Count() != blocked.Length || blocked.Contains(start) || blocked.Contains(goal)) throw new InvalidDataException("Invalid route endpoints/walls.");
            StrictContentJson.Text(definition["hint"]);
            var route = new RoutePuzzle(size, start, goal, blocked);
            if (route.Evaluate(new JObject { ["commands"] = definition["solution"]!.DeepClone() }).Kind != AnswerKind.Solved)
                throw new InvalidDataException("Route has no validated author path.");
            return route;
        }
        private static GridPoint Point(JToken? value, int size)
        {
            JArray pair = StrictContentJson.Array(value, 2, 2);
            return new GridPoint(StrictContentJson.Integer(pair[0], 0, size - 1), StrictContentJson.Integer(pair[1], 0, size - 1));
        }
        internal PuzzleAnswer Evaluate(JObject answer)
        {
            StrictContentJson.Keys(answer, "commands");
            string[] commands = StrictContentJson.Strings(answer["commands"], 1, 12);
            if (commands.Any(x => x != "U" && x != "R" && x != "D" && x != "L")) throw new InvalidDataException("Invalid direction.");
            RouteDraftPreview preview = Preview(commands);
            if (preview.FailureStep != 0) return new PuzzleAnswer(AnswerKind.Unsolved, preview.FailureMessage);
            bool solved = preview.Current.Equals(Goal);
            return new PuzzleAnswer(solved ? AnswerKind.Solved : AnswerKind.Unsolved,
                solved ? "Цель достигнута!" : "Маршрут закончился раньше цели. Можно попробовать снова.");
        }
        // The draft and final check share this walk. Empty input is a valid draft only.
        public RouteDraftPreview Preview(IReadOnlyList<string> commands)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            string[] queued = commands.ToArray();
            if (queued.Length > 12) throw new InvalidDataException("Invalid route length.");
            if (queued.Any(x => x != "U" && x != "R" && x != "D" && x != "L"))
                throw new InvalidDataException("Invalid direction.");
            var path = new List<GridPoint> { Start };
            GridPoint current = Start;
            for (int i = 0; i < queued.Length; i++)
            {
                string command = queued[i];
                var next = new GridPoint(current.X + (command == "R" ? 1 : command == "L" ? -1 : 0),
                    current.Y + (command == "D" ? 1 : command == "U" ? -1 : 0));
                if (next.X < 0 || next.Y < 0 || next.X >= Size || next.Y >= Size)
                    return new RouteDraftPreview(this, queued, path, i + 1, next, RouteStepFailure.Outside);
                if (Blocked.Contains(next))
                    return new RouteDraftPreview(this, queued, path, i + 1, next, RouteStepFailure.Wall);
                current = next; path.Add(current);
            }
            return new RouteDraftPreview(this, queued, path, 0, null, RouteStepFailure.None);
        }
    }
}
