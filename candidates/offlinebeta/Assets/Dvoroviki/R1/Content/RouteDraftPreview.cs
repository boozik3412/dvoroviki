#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace Dvoroviki.R1.Content
{
    public enum RouteStepFailure { None, Wall, Outside }

    // Immutable projection only: no answer mutation, saves, completion, reward or network.
    public sealed class RouteDraftPreview
    {
        private readonly RoutePuzzle map;
        internal RouteDraftPreview(RoutePuzzle map, string[] commands, List<GridPoint> path,
            int failureStep, GridPoint? attemptedCell, RouteStepFailure failure)
        {
            this.map = map;
            Commands = Array.AsReadOnly((string[])commands.Clone());
            Path = Array.AsReadOnly(path.ToArray());
            FailureStep = failureStep; AttemptedCell = attemptedCell; Failure = failure;
        }
        public IReadOnlyList<string> Commands { get; }
        // Includes start and every valid move, including revisits. Does not include a rejected move.
        public IReadOnlyList<GridPoint> Path { get; }
        public GridPoint Current => Path[Path.Count - 1];
        public int FailureStep { get; }
        public GridPoint? AttemptedCell { get; }
        public RouteStepFailure Failure { get; }
        public string FailureMessage => Failure == RouteStepFailure.Outside
            ? "Шаг " + FailureStep + ": дальше край поля. Исправь маршрут."
            : Failure == RouteStepFailure.Wall
                ? "Шаг " + FailureStep + ": здесь стена. Выбери другой путь." : string.Empty;
        public string StatusText
        {
            get
            {
                string position = " Позиция: столбец " + (Current.X + 1) + ", строка " + (Current.Y + 1) + ".";
                if (FailureStep != 0)
                    return "Черновик. " + FailureMessage + " Путь показан до шага " + (FailureStep - 1) + ". Команды сохранены." + position;
                if (Commands.Count == 0) return "Черновик: выбери первый шаг." + position;
                return (Current.Equals(map.Goal)
                    ? "Черновик: путь заканчивается у цели. Нажми «Проверить решение»."
                    : "Черновик: показано шагов " + Commands.Count + ". До цели ещё нужно дойти.") + position;
            }
        }
        public string CellCaption(GridPoint cell)
        {
            if (cell.X < 0 || cell.Y < 0 || cell.X >= map.Size || cell.Y >= map.Size)
                throw new ArgumentOutOfRangeException(nameof(cell));
            string terrain = cell.Equals(map.Start) ? "СТ" : cell.Equals(map.Goal) ? "Ц" : map.Blocked.Contains(cell) ? "■" : "□";
            string mark = cell.Equals(Current) ? "●" : AttemptedCell.HasValue && AttemptedCell.Value.Equals(cell) ? "!" : Path.Contains(cell) ? "·" : " ";
            return terrain + "\n" + mark;
        }
    }
}
