using System;
using System.Collections.Generic;

namespace Dvoroviki.ChalkDuel
{
    public sealed class Game
    {
        public const string RulesVersion = "chalk-duel-0.1.0";
        public static string RuntimeRulesVersion => RulesVersion;
        private readonly Mark[] cells;
        private readonly Move[] moves;
        private readonly Cell[] winningLine;

        private Game(GameMode mode, Mark[] cells, Move[] moves, GameOutcome outcome, Cell[] winningLine)
        {
            Mode = mode;
            this.cells = cells;
            this.moves = moves;
            this.winningLine = (Cell[])winningLine.Clone();
            History = Array.AsReadOnly(moves);
            WinningLine = Array.AsReadOnly(this.winningLine);
            Outcome = outcome;
        }

        public GameMode Mode { get; }
        public int Size => Mode == GameMode.Tutorial ? 3 : 5;
        public int LineLength => Mode == GameMode.Tutorial ? 3 : 4;
        public Mark NextPlayer => Outcome != GameOutcome.InProgress ? Mark.Empty : moves.Length % 2 == 0 ? Mark.X : Mark.O;
        public GameOutcome Outcome { get; }
        public IReadOnlyList<Move> History { get; }
        public IReadOnlyList<Cell> WinningLine { get; }

        public static Game Create(GameMode mode)
        {
            if (mode != GameMode.Tutorial && mode != GameMode.Main)
                throw new ArgumentOutOfRangeException(nameof(mode));
            int size = mode == GameMode.Tutorial ? 3 : 5;
            return new Game(mode, new Mark[size * size], Array.Empty<Move>(), GameOutcome.InProgress, Array.Empty<Cell>());
        }

        public Mark GetCell(int row, int column)
        {
            if (row < 0 || row >= Size) throw new ArgumentOutOfRangeException(nameof(row));
            if (column < 0 || column >= Size) throw new ArgumentOutOfRangeException(nameof(column));
            return cells[row * Size + column];
        }

        public MoveResult Play(Move move)
        {
            MoveRejection rejection = Validate(move);
            if (rejection != MoveRejection.None) return new MoveResult(this, rejection);

            var nextCells = (Mark[])cells.Clone();
            nextCells[move.Row * Size + move.Column] = move.Mark;
            var nextMoves = new Move[moves.Length + 1];
            Array.Copy(moves, nextMoves, moves.Length);
            nextMoves[moves.Length] = move;
            Cell[] nextWinningLine = FindWinningLineAt(move.Row, move.Column, move.Mark);
            GameOutcome outcome = nextWinningLine.Length > 0
                ? move.Mark == Mark.X ? GameOutcome.XWins : GameOutcome.OWins
                : nextMoves.Length == cells.Length ? GameOutcome.Draw : GameOutcome.InProgress;
            var next = new Game(Mode, nextCells, nextMoves, outcome, nextWinningLine);
            return new MoveResult(next, MoveRejection.None);
        }

        // The caller supplies a legal empty cell; only its neighbours are read.
        internal bool WouldWinAt(int row, int column, Mark mark)
        {
            return FindWinningLineAt(row, column, mark).Length > 0;
        }

        private Cell[] FindWinningLineAt(int row, int column, Mark mark)
        {
            foreach ((int rowStep, int columnStep) in new[] { (0, 1), (1, 0), (1, 1), (1, -1) })
            {
                int before = CountDirection(row, column, mark, -rowStep, -columnStep);
                int after = CountDirection(row, column, mark, rowStep, columnStep);
                int length = before + 1 + after;
                if (length < LineLength) continue;
                var line = new Cell[length];
                for (int index = 0; index < length; index++)
                {
                    int offset = index - before;
                    line[index] = new Cell(row + offset * rowStep, column + offset * columnStep);
                }
                return line;
            }
            return Array.Empty<Cell>();
        }

        private int CountDirection(int row, int column, Mark mark, int rowStep, int columnStep)
        {
            int count = 0;
            row += rowStep;
            column += columnStep;
            while (row >= 0 && row < Size && column >= 0 && column < Size && cells[row * Size + column] == mark)
            {
                count++;
                row += rowStep;
                column += columnStep;
            }
            return count;
        }

        private MoveRejection Validate(Move move)
        {
            if (Outcome != GameOutcome.InProgress) return MoveRejection.GameFinished;
            if (move.Mark != Mark.X && move.Mark != Mark.O) return MoveRejection.InvalidMark;
            if (move.Mark != NextPlayer) return MoveRejection.WrongTurn;
            if (move.Row < 0 || move.Row >= Size || move.Column < 0 || move.Column >= Size)
                return MoveRejection.OutOfBounds;
            return cells[move.Row * Size + move.Column] == Mark.Empty ? MoveRejection.None : MoveRejection.Occupied;
        }
    }
}
