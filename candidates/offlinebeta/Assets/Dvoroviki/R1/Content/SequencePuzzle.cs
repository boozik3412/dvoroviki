#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace Dvoroviki.R1.Content
{
    public sealed class SequencePuzzle
    {
        public sealed class Card
        {
            public Card(string id, string label) { Id = id; Label = label; }
            public string Id { get; } public string Label { get; }
        }
        public sealed class Constraint
        {
            public Constraint(string before, string after) { Before = before; After = after; }
            public string Before { get; } public string After { get; }
        }
        private SequencePuzzle(Card[] cards, Constraint[] precedence, string[] initial, string[] clues)
        { Cards = Array.AsReadOnly(cards); Precedence = Array.AsReadOnly(precedence); InitialOrder = Array.AsReadOnly(initial); Clues = Array.AsReadOnly(clues); }
        public IReadOnlyList<Card> Cards { get; }
        public IReadOnlyList<Constraint> Precedence { get; }
        public IReadOnlyList<string> InitialOrder { get; }
        public IReadOnlyList<string> Clues { get; }
        internal static SequencePuzzle Parse(JObject definition)
        {
            StrictContentJson.Keys(definition, "cards", "precedence", "initial_order", "clues");
            Card[] cards = StrictContentJson.Array(definition["cards"], 2, 12).Select(item =>
            { JObject card = StrictContentJson.Obj(item); StrictContentJson.Keys(card, "id", "label");
                return new Card(StrictContentJson.Text(card["id"], 64), StrictContentJson.Text(card["label"], 200)); }).ToArray();
            string[] ids = cards.Select(x => x.Id).ToArray();
            if (ids.Distinct().Count() != ids.Length) throw new InvalidDataException("Duplicate sequence card.");
            Constraint[] precedence = StrictContentJson.Array(definition["precedence"], 1, 66).Select(item =>
            { string[] pair = StrictContentJson.Strings(item, 2, 2);
                if (!ids.Contains(pair[0]) || !ids.Contains(pair[1]) || pair[0] == pair[1]) throw new InvalidDataException("Invalid precedence relation.");
                return new Constraint(pair[0], pair[1]); }).ToArray();
            if (precedence.Select(x => x.Before + "\0" + x.After).Distinct().Count() != precedence.Length) throw new InvalidDataException("Duplicate precedence relation.");
            string[] initial = StrictContentJson.Strings(definition["initial_order"], ids.Length, ids.Length);
            ValidatePermutation(initial, ids);
            string[] clues = StrictContentJson.Strings(definition["clues"], precedence.Length, precedence.Length);
            var remaining = new HashSet<string>(ids, StringComparer.Ordinal);
            while (remaining.Count > 0)
            {
                string? next = remaining.FirstOrDefault(id => !precedence.Any(p => p.After == id && remaining.Contains(p.Before)));
                if (next == null) throw new InvalidDataException("Cyclic sequence cannot be solved.");
                remaining.Remove(next);
            }
            return new SequencePuzzle(cards, precedence, initial, clues);
        }
        private static void ValidatePermutation(string[] order, string[] ids)
        {
            if (order.Distinct().Count() != ids.Length || order.Length != ids.Length || order.Any(x => !ids.Contains(x)))
                throw new InvalidDataException("Answer is not a permutation of all cards.");
        }
        internal PuzzleAnswer Evaluate(JObject answer)
        {
            StrictContentJson.Keys(answer, "order");
            string[] order = StrictContentJson.Strings(answer["order"], Cards.Count, Cards.Count);
            ValidatePermutation(order, Cards.Select(x => x.Id).ToArray());
            bool solved = Precedence.All(p => Array.IndexOf(order, p.Before) < Array.IndexOf(order, p.After));
            return new PuzzleAnswer(solved ? AnswerKind.Solved : AnswerKind.Unsolved,
                solved ? "Порядок подходит ко всем подсказкам Люмы!" : "Одна из подсказок пока не выполнена. Попробуй переставить карточки.");
        }
    }
}
