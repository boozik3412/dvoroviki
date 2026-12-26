using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Dvoroviki.Progression;

namespace Dvoroviki.ReceiptPrototype
{
    internal sealed class CompletionRecord
    {
        internal CompletionRecord(string payloadHash, Guid receiptId)
        {
            PayloadHash = payloadHash;
            ReceiptId = receiptId;
        }

        internal string PayloadHash { get; }
        internal Guid ReceiptId { get; }
    }

    internal sealed partial class InMemoryReceiptStore : IReceiptStore, IReceiptStoreTestControl
    {
        private readonly object gate = new object();
        private readonly Dictionary<string, PuzzleDefinition> puzzles;
        private readonly Dictionary<Guid, ProfileRecord> profiles;
        private readonly Dictionary<Guid, TicketRecord> tickets = new Dictionary<Guid, TicketRecord>();
        private readonly Dictionary<string, CompletionRecord> completions =
            new Dictionary<string, CompletionRecord>(StringComparer.Ordinal);
        private readonly Dictionary<Guid, ReceiptRecord> receipts = new Dictionary<Guid, ReceiptRecord>();
        private readonly List<(Guid receiptId, Guid profileId)> outbox = new List<(Guid receiptId, Guid profileId)>();
        private readonly IPrototypeClock clock;
        private readonly PuzzleReceiptService receiptService;
        private BalanceRules currentRules;
        private string currentContentVersion;
        private long nextTicket = 200;
        private long nextReceipt = 300;
        private bool disposed;

        internal InMemoryReceiptStore(FixtureData data, IPrototypeClock clock)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            this.clock = clock ?? throw new ArgumentNullException(nameof(clock));
            receiptService = new PuzzleReceiptService();
            puzzles = new Dictionary<string, PuzzleDefinition>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, PuzzleDefinition> item in data.Puzzles) puzzles.Add(item.Key, item.Value);
            currentRules = data.Rules;
            currentContentVersion = FixtureData.ContentVersion;
            profiles = new Dictionary<Guid, ProfileRecord>
            {
                [SyntheticProfiles.ProfileA] = new ProfileRecord(SyntheticProfiles.ProfileA, 1, 0,
                    new[] { new HeroRecord(SyntheticProfiles.HeroA1, 0), new HeroRecord(SyntheticProfiles.HeroA2, 0) }, 0),
                [SyntheticProfiles.ProfileB] = new ProfileRecord(SyntheticProfiles.ProfileB, 1, 0,
                    new[] { new HeroRecord(SyntheticProfiles.HeroB1, 0) }, 0)
            };
        }

        public ValueTask<TicketRecord> CreateTicketAsync(
            Guid scope, TicketInput input, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            RequireScope(scope, input.ProfileId);
            if (input.Kind != "puzzle_completed") throw ApiException.BadRequest("unsupported_kind");
            lock (gate)
            {
                ThrowIfDisposed();
                if (!puzzles.TryGetValue(input.ContentId, out PuzzleDefinition? puzzle))
                    throw ApiException.BadRequest("content_unavailable");
                DateTimeOffset utcNow = clock.UtcNow.ToUniversalTime();
                if (tickets.Values.Any(item => item.ProfileId == input.ProfileId && item.Kind == input.Kind &&
                    !item.CompletedEventId.HasValue && utcNow < item.ExpiresAt))
                    throw ApiException.Conflict("ticket_in_progress");
                ProfileRecord profile = profiles[input.ProfileId];
                var heroIds = new Guid[profile.Heroes.Length];
                for (int index = 0; index < heroIds.Length; index++) heroIds[index] = profile.Heroes[index].Id;
                DateTimeOffset issuedAt = utcNow;
                var ticket = new TicketRecord(
                    NextGuid(ref nextTicket),
                    profile.Id,
                    input.Kind,
                    input.ContentId,
                    currentContentVersion,
                    BalanceRulesSnapshot.FromDomain(currentRules),
                    PuzzleSnapshot.FromDomain(puzzle),
                    DayKey(issuedAt),
                    issuedAt,
                    issuedAt.AddHours(24),
                    heroIds,
                    profile.ActiveHeroIndex);
                tickets.Add(ticket.Id, ticket);
                return new ValueTask<TicketRecord>(ticket);
            }
        }

        public ValueTask<ReceiptRecord> CompleteAsync(
            Guid scope, CompletionInput input, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            RequireScope(scope, input.ProfileId);
            lock (gate)
            {
                ThrowIfDisposed();
                string completionKey = CompletionKey(input.ProfileId, input.EventId);
                if (completions.TryGetValue(completionKey, out CompletionRecord? existing))
                {
                    if (existing.PayloadHash != input.PayloadHash) throw ApiException.Conflict("duplicate_payload");
                    return new ValueTask<ReceiptRecord>(receipts[existing.ReceiptId]);
                }
                if (activityCompletions.ContainsKey(completionKey))
                    throw ApiException.Conflict("duplicate_payload");

                receiptService.ValidateNewCompletionEnvelope(input);
                if (!tickets.TryGetValue(input.AuthorizationId, out TicketRecord? ticket))
                    throw ApiException.Conflict("authorization_invalid");
                ProfileRecord current = profiles[input.ProfileId];
                long candidateReceiptCounter = checked(nextReceipt + 1);
                Guid receiptId = GuidForCounter(candidateReceiptCounter);
                CompletionMutation mutation = receiptService.EvaluateNewCompletion(
                    current, ticket, input, receiptId, clock.UtcNow.ToUniversalTime());

                nextReceipt = candidateReceiptCounter;
                profiles[current.Id] = mutation.Profile;
                tickets[ticket.Id] = mutation.Ticket;
                receipts.Add(mutation.Receipt.Id, mutation.Receipt);
                completions.Add(completionKey, new CompletionRecord(input.PayloadHash, mutation.Receipt.Id));
                outbox.Add((mutation.Receipt.Id, current.Id));
                return new ValueTask<ReceiptRecord>(mutation.Receipt);
            }
        }

        public ValueTask<ReceiptRecord> GetReceiptAsync(
            Guid scope, Guid receiptId, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            RequireKnownScope(scope);
            lock (gate)
            {
                ThrowIfDisposed();
                if (!receipts.TryGetValue(receiptId, out ReceiptRecord? receipt))
                    throw ApiException.NotFound("receipt_not_found");
                if (receipt.ProfileId != scope) throw ApiException.Forbidden("forbidden");
                return new ValueTask<ReceiptRecord>(receipt);
            }
        }

        public ValueTask<ProfileStateSnapshot> GetProfileAsync(
            Guid scope, Guid profileId, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            RequireScope(scope, profileId);
            lock (gate)
            {
                ThrowIfDisposed();
                ProfileRecord profile = profiles[profileId];
                return new ValueTask<ProfileStateSnapshot>(new ProfileStateSnapshot(
                    profile,
                    currentRules,
                    outbox.Count(item => item.profileId == profileId) +
                    activityOutbox.Count(item => item.profileId == profileId)));
            }
        }

        public ValueTask<StoreDiagnostics> GetDiagnosticsAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            lock (gate)
            {
                ThrowIfDisposed();
                return new ValueTask<StoreDiagnostics>(new StoreDiagnostics(
                    tickets.Count, completions.Count + activityCompletions.Count,
                    receipts.Count + activityReceipts.Count,
                    outbox.Count + activityOutbox.Count));
            }
        }

        public void SetUtcNow(DateTimeOffset value)
        {
            lock (gate)
            {
                ThrowIfDisposed();
                if (clock is not ManualPrototypeClock manualClock)
                    throw new InvalidOperationException("The system clock cannot be changed.");
                manualClock.SetUtcNow(value);
            }
        }

        public void SetCurrentVersions(string contentVersion, string balanceVersion)
        {
            if (string.IsNullOrWhiteSpace(contentVersion)) throw new ArgumentException(nameof(contentVersion));
            if (string.IsNullOrWhiteSpace(balanceVersion)) throw new ArgumentException(nameof(balanceVersion));
            lock (gate)
            {
                ThrowIfDisposed();
                currentContentVersion = contentVersion;
                currentRules = new BalanceRules(
                    balanceVersion,
                    currentRules.Hero,
                    currentRules.Steps,
                    currentRules.Stories,
                    currentRules.Puzzles,
                    currentRules.Active,
                    currentRules.Automatic,
                    currentRules.Care);
            }
        }

        public void ReplaceCurrentPuzzleRules(
            string version, long xp, long sparks, int dailyLimit, int catalogUnique, int primarySharePercent)
        {
            lock (gate)
            {
                ThrowIfDisposed();
                currentRules = new BalanceRules(
                    version,
                    new HeroRules(currentRules.Hero.MaxLevel, currentRules.Hero.XpCoefficient, primarySharePercent),
                    currentRules.Steps,
                    currentRules.Stories,
                    new PuzzleRules(xp, sparks, dailyLimit, catalogUnique),
                    currentRules.Active,
                    currentRules.Automatic,
                    currentRules.Care);
            }
        }

        public void ReplacePuzzle(string id, int size, int[] start, int[] goal, int[][] blockedCells)
        {
            var replacement = new PuzzleDefinition(id, size, start, goal, blockedCells);
            lock (gate)
            {
                ThrowIfDisposed();
                if (!puzzles.ContainsKey(id)) throw new ArgumentOutOfRangeException(nameof(id));
                puzzles[id] = replacement;
            }
        }

        public void SeedRewardedPuzzleCount(Guid profileId, string dayKey, int count)
        {
            if (!SyntheticProfiles.Contains(profileId)) throw new ArgumentOutOfRangeException(nameof(profileId));
            if (string.IsNullOrWhiteSpace(dayKey)) throw new ArgumentException(nameof(dayKey));
            if (count < 0) throw new ArgumentOutOfRangeException(nameof(count));
            lock (gate)
            {
                ThrowIfDisposed();
                profiles[profileId].RewardedPuzzlesByDay[dayKey] = count;
            }
        }

        public ValueTask DisposeAsync()
        {
            lock (gate) disposed = true;
            return ValueTask.CompletedTask;
        }

        private void ThrowIfDisposed()
        {
            if (disposed) throw new ObjectDisposedException(nameof(InMemoryReceiptStore));
        }

        private static void RequireScope(Guid scope, Guid profileId)
        {
            RequireKnownScope(scope);
            if (scope != profileId) throw ApiException.Forbidden("forbidden");
        }

        private static void RequireKnownScope(Guid scope)
        {
            if (!SyntheticProfiles.Contains(scope)) throw ApiException.Forbidden("test_profile_required");
        }

        private static string CompletionKey(Guid profileId, Guid eventId) =>
            profileId.ToString("N") + ":" + eventId.ToString("N");

        private static string DayKey(DateTimeOffset value) =>
            value.UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        private static Guid NextGuid(ref long counter)
        {
            counter = checked(counter + 1);
            return GuidForCounter(counter);
        }

        private static Guid GuidForCounter(long counter) =>
            Guid.Parse($"00000000-0000-4000-8000-{counter:000000000000}");
    }

    public sealed class PrototypeTestControl
    {
        private readonly IReceiptStore store;
        private readonly IReceiptStoreTestControl? storeControl;
        private readonly PrototypeFaultController faultController;

        internal PrototypeTestControl(IReceiptStore store, PrototypeFaultController faultController)
        {
            this.store = store ?? throw new ArgumentNullException(nameof(store));
            storeControl = store as IReceiptStoreTestControl;
            this.faultController = faultController ?? throw new ArgumentNullException(nameof(faultController));
        }

        public void SetUtcNow(DateTimeOffset value) => RequiredStoreControl().SetUtcNow(value);
        public void SetCurrentVersions(string contentVersion, string balanceVersion) =>
            RequiredStoreControl().SetCurrentVersions(contentVersion, balanceVersion);
        public void ReplaceCurrentPuzzleRules(
            string version, long xp, long sparks, int dailyLimit, int catalogUnique, int primarySharePercent) =>
            RequiredStoreControl().ReplaceCurrentPuzzleRules(
                version, xp, sparks, dailyLimit, catalogUnique, primarySharePercent);
        public void ReplacePuzzle(string id, int size, int[] start, int[] goal, int[][] blockedCells) =>
            RequiredStoreControl().ReplacePuzzle(id, size, start, goal, blockedCells);
        public void ArmAfterCommitFault(Guid eventId) => faultController.ArmAfterCommitFault(eventId);
        public void SeedRewardedPuzzleCount(Guid profileId, string dayKey, int count) =>
            RequiredStoreControl().SeedRewardedPuzzleCount(profileId, dayKey, count);
        public StoreDiagnostics GetDiagnostics() =>
            store.GetDiagnosticsAsync(CancellationToken.None).AsTask().GetAwaiter().GetResult();

        private IReceiptStoreTestControl RequiredStoreControl() => storeControl ??
            throw new InvalidOperationException("The configured storage backend does not support this test control.");
    }
}
