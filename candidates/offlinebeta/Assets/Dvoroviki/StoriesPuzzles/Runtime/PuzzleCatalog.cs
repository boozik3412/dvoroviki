#nullable enable
using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace Dvoroviki.StoriesPuzzles.Client
{
    /// <summary>Six local draft maps transcribed from the SHA-pinned fixture/editorial sources.</summary>
    public sealed class PuzzleMap
    {
        private readonly Vector2Int[] blocked;
        private readonly string[] stepNotes;

        internal PuzzleMap(string id, int number, Vector2Int start, Vector2Int goal,
            Vector2Int[] blockedCells, string solution, string firstHint, string secondHint,
            string[] authoredStepNotes)
        {
            Id = id; Number = number; Start = start; Goal = goal;
            blocked = blockedCells; AuthorSolution = solution;
            FirstHint = firstHint; SecondHint = secondHint; stepNotes = authoredStepNotes;
            if (number < 1 || number > 6 || id != "PUZ-00" + number ||
                blocked.Length < 3 || stepNotes.Length != solution.Length ||
                string.IsNullOrWhiteSpace(firstHint) || string.IsNullOrWhiteSpace(secondHint) ||
                !Evaluate(solution).Solved)
                throw new InvalidOperationException("The pinned local puzzle definition is invalid: " + id);
        }

        public string Id { get; }
        public int Number { get; }
        public string DisplayName => "Маршрут " + Number;
        public int Size => 4;
        public Vector2Int Start { get; }
        public Vector2Int Goal { get; }
        public string AuthorSolution { get; }
        public string FirstHint { get; }
        public string SecondHint { get; }
        public IReadOnlyList<string> StepNotes => Array.AsReadOnly(stepNotes);

        public bool IsBlocked(int x, int y)
        {
            foreach (Vector2Int cell in blocked)
                if (cell.x == x && cell.y == y) return true;
            return false;
        }

        public string Board()
        {
            var text = new StringBuilder();
            for (int y = 0; y < Size; y++)
            {
                if (y > 0) text.Append('\n');
                for (int x = 0; x < Size; x++)
                {
                    if (x > 0) text.Append("  ");
                    text.Append(Start.x == x && Start.y == y ? 'S' :
                        Goal.x == x && Goal.y == y ? 'G' : IsBlocked(x, y) ? '#' : '·');
                }
            }
            return text.ToString();
        }

        public PuzzlePathResult Evaluate(string? commands)
        {
            int x = Start.x, y = Start.y;
            if (commands == null || commands.Length == 0 || commands.Length > 12)
                return new PuzzlePathResult(false, x, y, 0, "Нужно от 1 до 12 команд.");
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
            return x == Goal.x && y == Goal.y ?
                new PuzzlePathResult(true, x, y, commands.Length,
                    "Цель достигнута. Локально решено — награды не начисляются.") :
                new PuzzlePathResult(false, x, y, commands.Length,
                    "Маршрут закончился до цели. Попробуй снова.");
        }

        public string Walkthrough()
        {
            var text = new StringBuilder("Авторский разбор (открыт после трёх ошибок):\nСтарт (");
            text.Append(Start.x).Append(", ").Append(Start.y).Append(")\n");
            int x = Start.x, y = Start.y;
            for (int i = 0; i < AuthorSolution.Length; i++)
            {
                switch (AuthorSolution[i])
                {
                    case 'U': y--; break;
                    case 'R': x++; break;
                    case 'D': y++; break;
                    case 'L': x--; break;
                }
                text.Append(i + 1).Append(". ").Append(AuthorSolution[i]).Append(" → (")
                    .Append(x).Append(", ").Append(y).Append(") — ").Append(stepNotes[i]);
                if (i + 1 < AuthorSolution.Length) text.Append('\n');
            }
            return text.ToString();
        }
    }

    public static class PuzzleCatalog
    {
        // Exact geometry/first hints: data/puzzle_fixtures.json SHA 2c5968af…; second hints
        // and step notes: editorial-v001/PUZZLES.md SHA 48533286… (draft/not approved).
        private static readonly PuzzleMap[] Maps =
        {
            new PuzzleMap("PUZ-001", 1, new Vector2Int(0, 0), new Vector2Int(3, 3),
                new[] { new Vector2Int(1, 0), new Vector2Int(1, 1), new Vector2Int(2, 2) },
                Puzzle001Fixture.AuthorSolution, Puzzle001Fixture.FirstHint,
                Puzzle001Fixture.SecondHint, new[] { "Клетка свободна", "Клетка свободна",
                    "Достигнут нижний ряд", "Клетка свободна", "Клетка свободна", "Цель" }),
            new PuzzleMap("PUZ-002", 2, new Vector2Int(0, 3), new Vector2Int(3, 0),
                new[] { new Vector2Int(1, 3), new Vector2Int(1, 1), new Vector2Int(2, 1) },
                "UUURRR", "Левая колонка свободна.",
                "Первые две команды могут быть U, U. После них герой окажется в (0, 1)",
                new[] { "Клетка свободна", "Клетка свободна", "Достигнут верхний ряд",
                    "Клетка свободна", "Клетка свободна", "Цель" }),
            new PuzzleMap("PUZ-003", 3, new Vector2Int(0, 0), new Vector2Int(3, 3),
                new[] { new Vector2Int(0, 1), new Vector2Int(1, 1), new Vector2Int(2, 1) },
                "RRRDDD", "Пройди по верхнему ряду.",
                "Первые две команды могут быть R, R. После них герой окажется в (2, 0)",
                new[] { "Клетка свободна", "Клетка свободна", "Достигнут правый край",
                    "Единственный проход через ряд препятствий", "Клетка свободна", "Цель" }),
            new PuzzleMap("PUZ-004", 4, new Vector2Int(3, 0), new Vector2Int(0, 3),
                new[] { new Vector2Int(2, 0), new Vector2Int(2, 1), new Vector2Int(1, 2) },
                "DDDLLL", "Начни вдоль правого края.",
                "Первые две команды могут быть D, D. После них герой окажется в (3, 2)",
                new[] { "Клетка свободна", "Клетка свободна", "Достигнут нижний ряд",
                    "Клетка свободна", "Клетка свободна", "Цель" }),
            new PuzzleMap("PUZ-005", 5, new Vector2Int(0, 0), new Vector2Int(3, 3),
                new[] { new Vector2Int(1, 0), new Vector2Int(1, 2), new Vector2Int(2, 2),
                    new Vector2Int(3, 0) },
                "DRRRDD", "Во втором ряду есть проход.",
                "Первые две команды могут быть D, R. После них герой окажется в (1, 1)",
                new[] { "Выход во второй ряд", "Клетка свободна", "Клетка свободна",
                    "Достигнута правая колонка", "Клетка свободна", "Цель" }),
            new PuzzleMap("PUZ-006", 6, new Vector2Int(0, 3), new Vector2Int(3, 0),
                new[] { new Vector2Int(1, 3), new Vector2Int(1, 1), new Vector2Int(2, 1),
                    new Vector2Int(3, 3) },
                "URRRUU", "Поднимись на одну клетку.",
                "Первые две команды могут быть U, R. После них герой окажется в (1, 2)",
                new[] { "Клетка свободна", "Клетка свободна", "Клетка свободна",
                    "Достигнута правая колонка", "Клетка свободна", "Цель" })
        };

        public static IReadOnlyList<PuzzleMap> All => Array.AsReadOnly(Maps);
        public static PuzzleMap Get(string id)
        {
            foreach (PuzzleMap map in Maps)
                if (map.Id == id) return map;
            throw new ArgumentOutOfRangeException(nameof(id), "Unknown local puzzle ID.");
        }
    }
}
