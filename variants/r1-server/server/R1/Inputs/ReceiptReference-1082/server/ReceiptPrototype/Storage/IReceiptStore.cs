using System;
using System.Threading;
using System.Threading.Tasks;

namespace Dvoroviki.ReceiptPrototype
{
    internal interface IReceiptStore : IAsyncDisposable
    {
        ValueTask<TicketRecord> CreateTicketAsync(
            Guid scope, TicketInput input, CancellationToken cancellationToken);
        ValueTask<ReceiptRecord> CompleteAsync(
            Guid scope, CompletionInput input, CancellationToken cancellationToken);
        ValueTask<ActivityLeaseRecord> CreateActivityLeaseAsync(
            Guid scope, ActivityStartInput input, CancellationToken cancellationToken);
        ValueTask<ActivityReceiptRecord> FinishActivityAsync(
            Guid scope, ActivityFinishInput input, CancellationToken cancellationToken);
        ValueTask<ReceiptRecord> GetReceiptAsync(
            Guid scope, Guid receiptId, CancellationToken cancellationToken);
        ValueTask<ProfileStateSnapshot> GetProfileAsync(
            Guid scope, Guid profileId, CancellationToken cancellationToken);
        ValueTask<StoreDiagnostics> GetDiagnosticsAsync(CancellationToken cancellationToken);
        ValueTask<bool> IsReadyAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return new ValueTask<bool>(true);
        }
    }

    internal interface IReceiptStoreTestControl
    {
        void SetUtcNow(DateTimeOffset value);
        void SetCurrentVersions(string contentVersion, string balanceVersion);
        void ReplaceCurrentPuzzleRules(
            string version, long xp, long sparks, int dailyLimit, int catalogUnique, int primarySharePercent);
        void ReplacePuzzle(string id, int size, int[] start, int[] goal, int[][] blockedCells);
        void SeedRewardedPuzzleCount(Guid profileId, string dayKey, int count);
    }
}
