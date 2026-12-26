#nullable enable
using System.Threading.Tasks;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.Wire;
namespace Dvoroviki.R1.Presentation
{
    public sealed partial class R1Panel
    {
        private long activeUiOperation;
        private MatchNoticeScope? activeRunMatchScope;
        private bool CurrentNotice(MatchNoticeScope scope) => credentials != null && local != null && match != null && match.ProfileKey == credentials.ProfileKey &&
            scope.ProfileKey == credentials.ProfileKey && scope.ProfileKey == local.ProfileKey && scope.MatchId == match.Projection.MatchId && scope.ContextId == feedbackState.ContextId;
        private async Task SendMatchAction(string action, IMatchPayload payload)
        {
            if (match == null || credentials == null) throw new R1ApiException("session_expired", 401);
            string originPage = page == "auto-card-editor" ? page : "match";
            long operation = activeUiOperation > 0 ? activeUiOperation : feedbackState.Begin(originPage);
            var origin = new MatchNoticeScope(credentials.ProfileKey, match.Projection.MatchId, originPage, operation, feedbackState.ContextId);
            activeRunMatchScope = origin; await match.SendActionAsync(action, payload, lifetime.Token, origin);
        }
        private void RouteMatchUpdate(MatchUpdate update)
        {
            if (credentials == null || local == null || match == null || match.ProfileKey != credentials.ProfileKey || local.ProfileKey != credentials.ProfileKey) return;
            MatchNoticeScope? origin = update.NoticeOrigin;
            if (update.ErrorCode != null)
            {
                if (origin != null && (origin.ProfileKey != credentials.ProfileKey || origin.MatchId != match.Projection.MatchId)) return;
                string target = origin != null && CurrentNotice(origin) ? origin.Page : "match";
                long operation = origin != null && CurrentNotice(origin) ? origin.Operation : feedbackState.Begin(target);
                bool visible = feedbackState.ErrorForOperation(operation, target, R1ApiException.UserMessage(update.ErrorCode));
                if (visible && page == target) LastErrorCode = update.ErrorCode;
                UnityEngine.Debug.Log("R1_MATCH_REPLY_REFUSED code=" + update.ErrorCode); // Error retained under match, never the currently unrelated page.
            }
            else if (update.Reply?.accepted == true && origin != null && CurrentNotice(origin))
            {
                bool cleared = feedbackState.Confirmed(origin.Operation, origin.Page, false);
                if (cleared && page == origin.Page) LastErrorCode = string.Empty;
            }
        }
    }
}
