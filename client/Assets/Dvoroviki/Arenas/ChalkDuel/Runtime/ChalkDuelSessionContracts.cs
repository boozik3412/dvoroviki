#nullable enable

using Dvoroviki.ChalkDuel;

namespace Dvoroviki.Arenas.ChalkDuel
{
    public enum TrainingPhase { PlayerTurn, BotTurnPending, Finished }
    public enum HeroReactionCue { Welcome, Thinking, Celebrate, Encourage, Draw }
    public enum SessionActionCode
    {
        Accepted,
        NoSelection,
        NotPlayerTurn,
        OutOfBounds,
        Occupied,
        GameFinished,
        BotMoveUnavailable,
        HostNotReady
    }

    public enum TrainingHostStatus { Ready, CorruptSave, UnsupportedVersion }

    public sealed class SessionActionResult
    {
        internal SessionActionResult(bool accepted, SessionActionCode code, Move? appliedMove, HeroReactionCue reaction)
        {
            Accepted = accepted;
            Code = code;
            AppliedMove = appliedMove;
            Reaction = reaction;
        }

        public bool Accepted { get; }
        public SessionActionCode Code { get; }
        public Move? AppliedMove { get; }
        public HeroReactionCue Reaction { get; }

        internal static SessionActionResult Accept(Move? move, HeroReactionCue reaction)
        {
            return new SessionActionResult(true, SessionActionCode.Accepted, move, reaction);
        }

        internal static SessionActionResult Reject(SessionActionCode code, HeroReactionCue reaction)
        {
            return new SessionActionResult(false, code, null, reaction);
        }
    }
}
