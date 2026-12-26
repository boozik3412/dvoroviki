#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace Dvoroviki.R1.Client
{
    /// <summary>Pass-and-play guests; never a step, XP, currency or account source.</summary>
    public sealed class NearbyCodeGame
    {
        private static readonly string[] symbols = { "Солнце", "Лист", "Капля", "Звезда", "Мяч", "Дом" };
        private readonly string[] solution;
        private readonly List<string> answer = new List<string>();
        public NearbyCodeGame(int guests, int seed)
        {
            if (guests < 2 || guests > 6) throw new ArgumentOutOfRangeException(nameof(guests));
            Guests = guests; solution = (string[])symbols.Clone(); var random = new Random(seed);
            for (int i = solution.Length - 1; i > 0; i--) { int j = random.Next(i + 1); (solution[i], solution[j]) = (solution[j], solution[i]); }
        }
        public int Guests { get; }
        public int NextGuest { get; private set; }
        public bool CardVisible { get; private set; }
        public bool Ready => NextGuest == Guests;
        public bool Solved { get; private set; }
        public IReadOnlyList<string> Symbols => Array.AsReadOnly(symbols);
        public IReadOnlyList<string> Answer => answer.AsReadOnly();
        public string RevealCard()
        {
            if (Ready || CardVisible) throw new InvalidOperationException("Сначала передай устройство следующему участнику.");
            CardVisible = true;
            var clues = new List<string>();
            for (int i = NextGuest; i < solution.Length; i += Guests) clues.Add((i + 1) + ": " + solution[i]);
            return string.Join("\n", clues);
        }
        public void HideAndPass()
        { if (!CardVisible) throw new InvalidOperationException("Сначала посмотри свою карточку."); CardVisible = false; NextGuest++; }
        // Volatile privacy operation: pause/closed view must not count as passing to another guest.
        public void ConcealCard() => CardVisible = false;
        public void Add(string symbol)
        {
            if (!Ready || !symbols.Contains(symbol) || answer.Contains(symbol) || answer.Count >= 6) throw new InvalidOperationException("Выбери ещё не добавленный символ.");
            answer.Add(symbol);
        }
        public void Undo() { if (answer.Count > 0) answer.RemoveAt(answer.Count - 1); }
        public bool Check()
        { if (!Ready || answer.Count != 6) return false; Solved = answer.SequenceEqual(solution); return Solved; }
        public string Hint => "Первый символ — " + solution[0] + ". Вспомните карточки вместе, без спешки.";
    }
}
