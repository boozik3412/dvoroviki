#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Dvoroviki.R1.Content
{
    public enum AnswerKind { Invalid, Unsolved, Solved }
    public sealed class PuzzleAnswer
    {
        public PuzzleAnswer(AnswerKind kind, string message) { Kind = kind; Message = message; }
        public AnswerKind Kind { get; }
        public string Message { get; }
    }
    public sealed class R1Puzzle
    {
        private R1Puzzle(JObject document)
        {
            StrictContentJson.Keys(document, "schema_version", "content_version", "locale", "free", "status", "puzzle_id", "puzzle_type", "difficulty", "title", "prompt", "definition", "hints", "author_solution", "walkthrough", "fixtures", "legacy_source");
            StrictContentJson.Common(document);
            Id = StrictContentJson.Text(document["puzzle_id"], 16);
            if (!System.Text.RegularExpressions.Regex.IsMatch(Id, "^PUZ-0(0[1-9]|[12][0-9]|3[0-6])$")) throw new InvalidDataException("Puzzle ID outside canonical content range.");
            Type = StrictContentJson.Text(document["puzzle_type"], 32);
            Difficulty = StrictContentJson.Text(document["difficulty"], 16);
            if (Difficulty != "intro" && Difficulty != "practice" && Difficulty != "challenge") throw new InvalidDataException("Unknown difficulty.");
            Title = StrictContentJson.Text(document["title"], 200); Prompt = StrictContentJson.Text(document["prompt"]);
            Hints = System.Array.AsReadOnly(StrictContentJson.Strings(document["hints"], 2, 2));
            Walkthrough = System.Array.AsReadOnly(StrictContentJson.Array(document["walkthrough"], 1, 64).Select((item, i) =>
            { JObject step = StrictContentJson.Obj(item); StrictContentJson.Keys(step, "step", "text");
                if (StrictContentJson.Integer(step["step"], 1, 64) != i + 1) throw new InvalidDataException("Unordered walkthrough.");
                return StrictContentJson.Text(step["text"]); }).ToArray());
            if (Type == "energy_network") Energy = EnergyPuzzle.Parse(StrictContentJson.Obj(document["definition"]));
            else if (Type == "route") Route = RoutePuzzle.Parse(StrictContentJson.Obj(document["definition"]), Id);
            else if (Type == "lyuma_sequence") Sequence = SequencePuzzle.Parse(StrictContentJson.Obj(document["definition"]));
            else throw new NotSupportedException("This typed puzzle kind is not integrated yet.");
            if (Evaluate(document["author_solution"]!.ToString(Formatting.None)).Kind != AnswerKind.Solved)
                throw new InvalidDataException("Author solution does not satisfy the declared rules.");
        }
        public string Id { get; }
        public string Type { get; }
        public string Difficulty { get; }
        public string Title { get; }
        public string Prompt { get; }
        public IReadOnlyList<string> Hints { get; }
        public IReadOnlyList<string> Walkthrough { get; }
        public EnergyPuzzle? Energy { get; }
        public RoutePuzzle? Route { get; }
        public SequencePuzzle? Sequence { get; }
        public bool IsProductionApproved => false; // This exact producer contract contains draft-only statuses.
        public static R1Puzzle Parse(byte[] bytes, string expectedSha256) => new R1Puzzle(StrictContentJson.Pinned(bytes, expectedSha256));
        public PuzzleAnswer Evaluate(string answerJson)
        {
            try { JObject answer = StrictContentJson.Object(answerJson); return Route != null ? Route.Evaluate(answer) : Sequence != null ? Sequence.Evaluate(answer) : Energy!.Evaluate(answer); }
            catch (Exception error) when (error is InvalidDataException || error is JsonException || error is OverflowException)
            { return new PuzzleAnswer(AnswerKind.Invalid, "Ответ не соответствует правилам задачи. Попробуй ещё раз."); }
        }
    }

    public sealed class EnergyPuzzle
    {
        public sealed class Node
        {
            public Node(string id, int x, int y) { Id = id; X = x; Y = y; }
            public string Id { get; } public int X { get; } public int Y { get; }
        }
        public sealed class Edge
        {
            public Edge(string a, string b) { A = a; B = b; }
            public string A { get; } public string B { get; }
            internal string Key => string.CompareOrdinal(A, B) < 0 ? A + ":" + B : B + ":" + A;
        }
        private EnergyPuzzle(string source, string[] targets, Node[] nodes, Edge[] edges, int maximum)
        { Source = source; Targets = System.Array.AsReadOnly(targets); Nodes = System.Array.AsReadOnly(nodes); Edges = System.Array.AsReadOnly(edges); MaximumEdges = maximum; }
        public string Source { get; }
        public IReadOnlyList<string> Targets { get; }
        public IReadOnlyList<Node> Nodes { get; }
        public IReadOnlyList<Edge> Edges { get; }
        public int MaximumEdges { get; }
        internal static EnergyPuzzle Parse(JObject definition)
        {
            StrictContentJson.Keys(definition, "nodes", "source", "targets", "edges", "positions", "max_edges");
            string[] ids = StrictContentJson.Strings(definition["nodes"], 4, 12);
            if (ids.Distinct(StringComparer.Ordinal).Count() != ids.Length || ids.Any(x => x.Length != 1 || x[0] < 'A' || x[0] > 'L')) throw new InvalidDataException("Invalid light nodes.");
            string source = StrictContentJson.Text(definition["source"]);
            string[] targets = StrictContentJson.Strings(definition["targets"], 1, 11);
            if (!ids.Contains(source) || targets.Distinct().Count() != targets.Length || targets.Any(x => x == source || !ids.Contains(x))) throw new InvalidDataException("Invalid light source/targets.");
            Edge[] edges = ReadEdges(definition["edges"], ids, 1, 66);
            int maximum = StrictContentJson.Integer(definition["max_edges"], 1, edges.Length);
            Node[] nodes = StrictContentJson.Array(definition["positions"], ids.Length, ids.Length).Select(value =>
            { JObject position = StrictContentJson.Obj(value); StrictContentJson.Keys(position, "id", "x", "y");
                return new Node(StrictContentJson.Text(position["id"]), StrictContentJson.Integer(position["x"], 0, 100), StrictContentJson.Integer(position["y"], 0, 100)); }).ToArray();
            if (nodes.Select(x => x.Id).Distinct().Count() != ids.Length || nodes.Any(x => !ids.Contains(x.Id)) ||
                nodes.Select(x => x.X + ":" + x.Y).Distinct().Count() != nodes.Length) throw new InvalidDataException("Invalid node positions.");
            return new EnergyPuzzle(source, targets, nodes, edges, maximum);
        }
        private static Edge[] ReadEdges(JToken? value, IEnumerable<string> ids, int minimum, int maximum)
        {
            Edge[] edges = StrictContentJson.Array(value, minimum, maximum).Select(item =>
            { string[] pair = StrictContentJson.Strings(item, 2, 2);
                if (pair[0] == pair[1] || pair.Any(x => !ids.Contains(x))) throw new InvalidDataException("Invalid edge endpoint.");
                return new Edge(pair[0], pair[1]); }).ToArray();
            if (edges.Select(x => x.Key).Distinct().Count() != edges.Length) throw new InvalidDataException("Duplicate undirected edge.");
            return edges;
        }
        internal PuzzleAnswer Evaluate(JObject answer)
        {
            StrictContentJson.Keys(answer, "edges");
            Edge[] selected = ReadEdges(answer["edges"], Nodes.Select(x => x.Id), 0, MaximumEdges);
            if (selected.Any(x => !Edges.Any(allowed => allowed.Key == x.Key))) throw new InvalidDataException("Unlisted edge.");
            var reached = new HashSet<string>(StringComparer.Ordinal) { Source }; var queue = new Queue<string>(); queue.Enqueue(Source);
            while (queue.Count > 0)
            {
                string node = queue.Dequeue();
                foreach (Edge edge in selected)
                {
                    string? next = edge.A == node ? edge.B : edge.B == node ? edge.A : null;
                    if (next != null && reached.Add(next)) queue.Enqueue(next);
                }
            }
            bool solved = Targets.All(reached.Contains);
            return new PuzzleAnswer(solved ? AnswerKind.Solved : AnswerKind.Unsolved,
                solved ? "Все отмеченные огоньки соединены с источником!" : "Не все огоньки соединены. Проверь дорожки от источника.");
        }
    }
}
