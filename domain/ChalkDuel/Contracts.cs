namespace Dvoroviki.ChalkDuel
{
    public enum GameMode { Tutorial, Main }
    public enum Mark { Empty, X, O }
    public enum GameOutcome { InProgress, XWins, OWins, Draw }
    public enum MoveRejection { None, GameFinished, InvalidMark, WrongTurn, OutOfBounds, Occupied }

    public readonly struct Cell
    {
        public Cell(int row, int column)
        {
            Row = row;
            Column = column;
        }

        public int Row { get; }
        public int Column { get; }
    }

    public readonly struct Move
    {
        public Move(Mark mark, int row, int column)
        {
            Mark = mark;
            Row = row;
            Column = column;
        }

        public Mark Mark { get; }
        public int Row { get; }
        public int Column { get; }
    }

    public sealed class MoveResult
    {
        internal MoveResult(Game game, MoveRejection rejection)
        {
            Game = game;
            Rejection = rejection;
        }

        public bool Accepted => Rejection == MoveRejection.None;
        public Game Game { get; }
        public MoveRejection Rejection { get; }
    }
}
