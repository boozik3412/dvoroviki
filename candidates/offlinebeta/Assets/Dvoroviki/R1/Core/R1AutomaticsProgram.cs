#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Dvoroviki.R1.Wire;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
namespace Dvoroviki.R1.Client
{
    /// <summary>Approved equal free build and exact canonical submission, never local combat authority.</summary>
    public sealed class AutomaticsDraftCheck
    {
        public int Spent { get; }
        public bool KnownBudget { get; }
        public IReadOnlyList<string> Problems { get; }
        public IReadOnlyList<IReadOnlyList<string>> CardProblems { get; }
        public bool Valid => Problems.Count == 0;
        internal AutomaticsDraftCheck(int spent, bool knownBudget, string[] problems, string[][] cards)
        {
            Spent = spent; KnownBudget = knownBudget; Problems = Array.AsReadOnly(problems);
            CardProblems = Array.AsReadOnly(cards.Select(card => (IReadOnlyList<string>)Array.AsReadOnly(card)).ToArray());
        }
    }
    public static class R1AutomaticsProgram
    {
        public static readonly string[] Actions = { "move", "impulse", "shield", "repair", "dash" };
        public static readonly string[] Conditions = { "always", "hp_at_most", "enemy_within2", "energy_at_least" };
        public static readonly IReadOnlyDictionary<string, int> BudgetCosts = new Dictionary<string, int> { ["move"] = 2, ["impulse"] = 3, ["shield"] = 2, ["repair"] = 3, ["dash"] = 3 };
        public static AutomaticsBlueprint Default() => new AutomaticsBlueprint { modules = new[] { "move", "impulse", "shield", "repair" }, cards = new[] {
            new AutomaticsCard { condition = "enemy_within2", threshold = 0, action = "impulse" }, new AutomaticsCard { condition = "always", threshold = 0, action = "move" } } };
        public static int Budget(AutomaticsBlueprint blueprint) => blueprint.modules.Sum(module => BudgetCosts.TryGetValue(module, out int cost) ? cost : throw new InvalidDataException("Unknown approved module."));
        public static void SetCondition(AutomaticsCard card, string condition)
        {
            if (!Conditions.Contains(condition)) throw new InvalidDataException("Unknown approved condition.");
            card.condition = condition; NormalizeThreshold(card);
        }
        public static void NormalizeThreshold(AutomaticsCard card)
        { if (!Conditions.Contains(card.condition)) throw new InvalidDataException("Unknown approved condition retained."); card.threshold = card.condition == "hp_at_most" ? Math.Max(1, Math.Min(12, card.threshold)) : card.condition == "energy_at_least" ? Math.Max(1, Math.Min(6, card.threshold)) : 0; }
        public static void CycleThreshold(AutomaticsCard card)
        { NormalizeThreshold(card); card.threshold = card.condition == "hp_at_most" ? card.threshold % 12 + 1 : card.condition == "energy_at_least" ? card.threshold % 6 + 1 : 0; }
        public static AutomaticsDraftCheck Check(AutomaticsBlueprint? blueprint)
        {
            var problems = new List<string>();
            string[] modules = blueprint?.modules ?? Array.Empty<string>();
            AutomaticsCard[] cards = blueprint?.cards ?? Array.Empty<AutomaticsCard>();
            int spent = 0; bool knownBudget = true;
            foreach (string module in modules)
                if (module != null && BudgetCosts.TryGetValue(module, out int cost)) spent += cost;
                else { knownBudget = false; problems.Add("Неизвестный модуль сохранён. Выбери утверждённый модуль."); }
            if (modules.Length < 2 || modules.Length > 4) problems.Add("Установи от 2 до 4 модулей.");
            if (modules.Distinct().Count() != modules.Length) problems.Add("Один модуль нельзя установить дважды.");
            if (!modules.Contains("move") || !modules.Contains("impulse")) problems.Add("Движение и импульс обязательны.");
            if (spent > 10) problems.Add("Бюджет превышен: убери дополнительный модуль, чтобы уложиться в 10.");
            if (cards.Length != 2) problems.Add("Нужны ровно две упорядоченные карточки.");
            var cardProblems = new string[cards.Length][];
            for (int i = 0; i < cards.Length; i++)
            {
                var errors = new List<string>(); AutomaticsCard? card = cards[i];
                if (card == null) errors.Add("Выбери условие и действие карточки.");
                else
                {
                    if (!Conditions.Contains(card.condition)) errors.Add("Выбери утверждённое условие.");
                    if (!Actions.Contains(card.action)) errors.Add("Выбери действие установленного модуля.");
                    else if (!modules.Contains(card.action)) errors.Add("Модуль действия снят. Верни его или выбери другое действие.");
                    if (card.condition == "hp_at_most" ? card.threshold < 1 || card.threshold > 12 :
                        card.condition == "energy_at_least" ? card.threshold < 1 || card.threshold > 6 : card.threshold != 0)
                        errors.Add(ThresholdMessage);
                }
                cardProblems[i] = errors.ToArray();
                problems.AddRange(errors.Select(error => "Карточка " + (i + 1) + ": " + error));
            }
            return new AutomaticsDraftCheck(spent, knownBudget, problems.ToArray(), cardProblems);
        }
        public static AutomaticSubmission Submit(AutomaticsBlueprint blueprint)
        {
            if (blueprint.modules.Length < 2 || blueprint.modules.Length > 4 || blueprint.modules.Distinct().Count() != blueprint.modules.Length ||
                !blueprint.modules.Contains("move") || !blueprint.modules.Contains("impulse") || Budget(blueprint) > 10 || blueprint.cards.Length != 2)
                throw new InvalidDataException("Равный бесплатный бюджет 10, 2–4 модуля, обязательны движение и импульс; ровно две карточки.");
            foreach (AutomaticsCard card in blueprint.cards)
                if (!Conditions.Contains(card.condition) || !Actions.Contains(card.action) || !blueprint.modules.Contains(card.action))
                    throw new InvalidDataException("Карточка должна использовать установленный модуль и утверждённое условие.");
                else if (card.condition == "hp_at_most" ? card.threshold < 1 || card.threshold > 12 : card.condition == "energy_at_least" ? card.threshold < 1 || card.threshold > 6 : card.threshold != 0)
                    throw new ArgumentException(ThresholdMessage, "automatics_threshold");
            var copy = JObject.FromObject(blueprint); string canonical = Sorted(copy).ToString(Formatting.None);
            return new AutomaticSubmission { rules_version = WireContractPin.AutomaticsRules, blueprint_sha256 = MvpMigration.Hash(Encoding.UTF8.GetBytes(canonical)), blueprint = copy.ToObject<AutomaticsBlueprint>()! };
        }
        private static JToken Sorted(JToken value) => value is JObject obj ? new JObject(obj.Properties().OrderBy(p => p.Name, StringComparer.Ordinal).Select(p => new JProperty(p.Name, Sorted(p.Value)))) :
            value is JArray array ? new JArray(array.Select(Sorted)) : value.DeepClone();
        public const string ThresholdMessage = "Порог HP — от 1 до 12, энергии — от 1 до 6. Для «Всегда» и радиуса 2 порог равен 0.";
    }
}
