#nullable enable
namespace Dvoroviki.R1.Client
{
    public sealed class MatchNoticeScope
    {
        public string ProfileKey { get; } public string MatchId { get; } public string Page { get; } public long Operation { get; } public string ContextId { get; } public string CommandId { get; }
        public MatchNoticeScope(string profileKey, string matchId, string page, long operation, string contextId, string commandId = "")
        { ProfileKey = profileKey; MatchId = matchId; Page = page; Operation = operation; ContextId = contextId; CommandId = commandId; }
        public MatchNoticeScope BindCommand(string commandId) => new MatchNoticeScope(ProfileKey, MatchId, Page, Operation, ContextId, commandId);
    }
}
