using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Dvoroviki.ReceiptPrototype
{
    internal sealed partial class InMemoryReceiptStore
    {
        private readonly ActivityReceiptService activityService = new ActivityReceiptService();
        private readonly Dictionary<Guid, ActivityLeaseRecord> activityLeases =
            new Dictionary<Guid, ActivityLeaseRecord>();
        private readonly Dictionary<Guid, ActivityStateDocument> activityStates =
            new Dictionary<Guid, ActivityStateDocument>
            {
                [SyntheticProfiles.ProfileA] = new ActivityStateDocument(),
                [SyntheticProfiles.ProfileB] = new ActivityStateDocument()
            };
        private readonly Dictionary<Guid, ActivityReceiptRecord> activityReceipts =
            new Dictionary<Guid, ActivityReceiptRecord>();
        private readonly Dictionary<string, CompletionRecord> activityCompletions =
            new Dictionary<string, CompletionRecord>(StringComparer.Ordinal);
        private readonly List<(Guid receiptId, Guid profileId)> activityOutbox =
            new List<(Guid receiptId, Guid profileId)>();

        public ValueTask<ActivityLeaseRecord> CreateActivityLeaseAsync(
            Guid scope, ActivityStartInput input, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            RequireScope(scope, input.ProfileId);
            activityService.ValidateStart(input);
            lock (gate)
            {
                ThrowIfDisposed();
                DateTimeOffset now = clock.UtcNow.ToUniversalTime();
                if (activityLeases.Values.Any(lease => !lease.CompletedEventId.HasValue &&
                    now < lease.ExpiresAt &&
                    (lease.ProfileId == input.ProfileId || lease.DeviceId == input.DeviceId)))
                    throw ApiException.Conflict("active_lease");
                ProfileRecord profile = profiles[input.ProfileId];
                if (profile.Revision != input.Revision)
                    throw ApiException.Conflict("revision_conflict");
                Guid[] heroes = profile.Heroes.Select(hero => hero.Id).ToArray();
                var result = new ActivityLeaseRecord(Guid.NewGuid(), profile.Id, input.DeviceId,
                    input.RegionId, profile.Revision, now, now.AddHours(24), heroes,
                    profile.ActiveHeroIndex, BalanceRulesSnapshot.FromDomain(currentRules));
                activityLeases.Add(result.Id, result);
                return new ValueTask<ActivityLeaseRecord>(result);
            }
        }

        public ValueTask<ActivityReceiptRecord> FinishActivityAsync(
            Guid scope, ActivityFinishInput input, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            RequireScope(scope, input.ProfileId);
            lock (gate)
            {
                ThrowIfDisposed();
                string key = CompletionKey(input.ProfileId, input.EventId);
                if (activityCompletions.TryGetValue(key, out CompletionRecord? existing))
                {
                    if (existing.PayloadHash != input.PayloadHash)
                        throw ApiException.Conflict("duplicate_payload");
                    return new ValueTask<ActivityReceiptRecord>(activityReceipts[existing.ReceiptId]);
                }
                if (completions.ContainsKey(key)) throw ApiException.Conflict("duplicate_payload");
                if (!activityLeases.TryGetValue(input.LeaseId, out ActivityLeaseRecord? lease))
                    throw ApiException.Conflict("authorization_invalid");
                var history = activityStates.Values.SelectMany(state => state.Intervals).ToArray();
                ActivityMutation mutation = activityService.Evaluate(
                    profiles[input.ProfileId], activityStates[input.ProfileId], lease,
                    input, Guid.NewGuid(), clock.UtcNow.ToUniversalTime(), history);
                profiles[input.ProfileId] = mutation.Profile;
                activityStates[input.ProfileId] = mutation.State;
                activityLeases[lease.Id] = mutation.Lease;
                activityReceipts.Add(mutation.Receipt.ReceiptId, mutation.Receipt);
                activityCompletions.Add(key, new CompletionRecord(input.PayloadHash,
                    mutation.Receipt.ReceiptId));
                activityOutbox.Add((mutation.Receipt.ReceiptId, input.ProfileId));
                return new ValueTask<ActivityReceiptRecord>(mutation.Receipt);
            }
        }
    }
}
