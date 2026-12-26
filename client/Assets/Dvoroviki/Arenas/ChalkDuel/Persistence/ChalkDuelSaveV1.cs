#nullable enable

using System;

namespace Dvoroviki.Arenas.ChalkDuel
{
    [Serializable]
    internal sealed class ChalkDuelSaveV1
    {
        public int schema_version;
        public string? rules_version;
        public string? bot_policy_version;
        public string? mode;
        public int round_index;
        public string? player_mark;
        public SavedMove?[]? moves;
        public SavedSnapshot? snapshot;
    }

    [Serializable]
    internal sealed class SavedMove
    {
        public string? mark;
        public int row;
        public int column;
    }

    [Serializable]
    internal sealed class SavedSnapshot
    {
        public string? board;
        public string? next_player;
        public string? outcome;
        public int move_count;
    }
}
