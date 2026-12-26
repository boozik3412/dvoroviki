using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using Dvoroviki.Progression;

namespace Dvoroviki.ReceiptPrototype
{
    internal sealed class ActivityReceiptService
    {
        private static readonly Regex RegionPattern = new Regex(
            "^[A-Za-z0-9][A-Za-z0-9._-]{0,63}$", RegexOptions.CultureInvariant);
        private static readonly HashSet<string> GapReasons = new HashSet<string>(StringComparer.Ordinal)
        {
            "None", "MissingBaseline", "PermissionLost", "SensorUnavailable", "BootUnavailable",
            "NativeFailure", "BootChanged", "CounterRegressed", "EventTimeRegressed",
            "UnknownInterval", "UtcClockChanged", "UtcBoundaryAmbiguous",
            "ProcessRestartUnproven", "StorageCapacity"
        };
        private const long MaxCounter = 16_777_216;
        private const long MaxUtcMs = 253_402_300_799_999L;
        // INTERNAL conservative clock check, aligned with the client recorder's technical limit.
        private const long MaxUtcDriftMs = 120_000L;

        internal void ValidateStart(ActivityStartInput input)
        {
            if (input == null) throw new ArgumentNullException(nameof(input));
            if (input.SchemaVersion != ActivityPrototypeContract.SchemaVersion ||
                input.ProfileId == Guid.Empty || input.DeviceId == Guid.Empty ||
                input.Revision < 1 || !RegionPattern.IsMatch(input.RegionId))
                throw ApiException.BadRequest("schema_invalid");
            if (input.Capability != "ready") throw ApiException.Conflict("capability_unavailable");
        }

        internal ActivityMutation Evaluate(ProfileRecord current, ActivityStateDocument state,
            ActivityLeaseRecord lease, ActivityFinishInput input, Guid receiptId,
            DateTimeOffset serverNow, IReadOnlyList<ActivityIntervalRecord> historical)
        {
            if (current == null || state == null || lease == null || input == null ||
                historical == null) throw new ArgumentNullException(nameof(current));
            if (input.SchemaVersion != ActivityPrototypeContract.SchemaVersion ||
                input.EventId == Guid.Empty || input.Segments.Length == 0)
                throw ApiException.BadRequest("schema_invalid");
            if (lease.ProfileId != input.ProfileId || current.Id != input.ProfileId ||
                lease.DeviceId != input.DeviceId)
                throw ApiException.Forbidden("forbidden");
            if (lease.Id != input.LeaseId) throw ApiException.Conflict("authorization_invalid");
            if (lease.CompletedEventId.HasValue) throw ApiException.Conflict("lease_completed");
            DateTimeOffset now = serverNow.ToUniversalTime();
            if (now > lease.IssuedAt.AddHours(72)) throw ApiException.Conflict("delivery_expired");
            if (current.Heroes.Length != lease.HeroIds.Length ||
                current.ActiveHeroIndex != lease.ActiveHeroIndex)
                throw ApiException.Conflict("bound_squad_changed");
            for (int index = 0; index < current.Heroes.Length; index++)
                if (current.Heroes[index].Id != lease.HeroIds[index])
                    throw ApiException.Conflict("bound_squad_changed");
            state.Validate();

            string? review = null;
            string? firstBoot = null;
            string? firstDay = null;
            long measured = 0;
            var newIntervals = new List<ActivityIntervalRecord>();
            var segmentIds = new HashSet<Guid>();
            foreach (ActivitySegmentInput segment in input.Segments)
            {
                if (!segmentIds.Add(segment.SegmentId)) throw ApiException.Conflict("overlap");
                bool missingBaseline = IsMissingBaselineSentinel(segment);
                if (segment.Source != ActivityPrototypeContract.AndroidStepCounter ||
                    segment.SegmentId == Guid.Empty ||
                    (!missingBaseline && !ValidBoot(segment.BootId)) ||
                    !GapReasons.Contains(segment.GapReason) ||
                    segment.MeasuredSteps < 0 || segment.UnattributedSteps < 0 ||
                    segment.StartUtcMs < -1 || segment.EndUtcMs < -1)
                    throw ApiException.BadRequest("source_invalid");
                if (missingBaseline)
                {
                    review ??= "missing_baseline";
                    continue;
                }
                if (segment.Phase != "Completed" || segment.GapReason != "None")
                    review ??= "gap_unproven";
                if (segment.Checkpoints.Length == 0)
                {
                    if (segment.MeasuredSteps != 0) throw ApiException.BadRequest("source_invalid");
                    review ??= "missing_baseline";
                    continue;
                }
                ActivityCheckpointInput first = segment.Checkpoints[0];
                ActivityCheckpointInput last = first;
                CheckPoint(first);
                for (int index = 1; index < segment.Checkpoints.Length; index++)
                {
                    ActivityCheckpointInput next = segment.Checkpoints[index];
                    CheckPoint(next);
                    if (next.Counter < last.Counter ||
                        next.ObservedElapsedNanos <= last.ObservedElapsedNanos ||
                        next.ObservedUtcMs <= last.ObservedUtcMs ||
                        next.EventElapsedNanos < last.EventElapsedNanos ||
                        next.Counter > last.Counter &&
                        next.EventElapsedNanos <= last.EventElapsedNanos)
                        throw ApiException.BadRequest("source_invalid");
                    long delta = next.Counter - last.Counter;
                    long elapsed = next.ObservedElapsedNanos - last.ObservedElapsedNanos;
                    long utcDeltaMs = next.ObservedUtcMs - last.ObservedUtcMs;
                    long elapsedMs = elapsed / 1_000_000L;
                    if (utcDeltaMs > elapsedMs + MaxUtcDriftMs ||
                        utcDeltaMs + MaxUtcDriftMs < elapsedMs)
                        review ??= "utc_clock_changed";
                    if (delta > 0 && (decimal)delta * 60_000_000_000m >
                        (decimal)elapsed * 300m)
                        review ??= "rate_review";
                    last = next;
                }
                if (segment.MeasuredSteps != last.Counter - first.Counter ||
                    segment.StartUtcMs != first.ObservedUtcMs ||
                    segment.EndUtcMs != last.ObservedUtcMs)
                    throw ApiException.BadRequest("source_invalid");
                if (segment.Checkpoints.Length == 1 && segment.MeasuredSteps != 0)
                    throw ApiException.BadRequest("source_invalid");
                if (segment.UnattributedSteps != 0) review ??= "gap_unproven";
                if (firstBoot != null && firstBoot != segment.BootId) review ??= "boot_changed";
                firstBoot ??= segment.BootId;
                DateTimeOffset start = DateTimeOffset.FromUnixTimeMilliseconds(first.ObservedUtcMs);
                DateTimeOffset end = DateTimeOffset.FromUnixTimeMilliseconds(last.ObservedUtcMs);
                string day = DayKey(start);
                if (firstDay != null && firstDay != day) review ??= "utc_boundary_ambiguous";
                firstDay ??= day;
                if (DayKey(end) != day) review ??= "utc_boundary_ambiguous";
                if (start < lease.IssuedAt || end > lease.ExpiresAt || end > now)
                    review ??= "time_unproven";
                measured = checked(measured + segment.MeasuredSteps);
                if (last.ObservedUtcMs > first.ObservedUtcMs)
                    newIntervals.Add(new ActivityIntervalRecord(segment.SegmentId,
                        input.ProfileId, input.DeviceId, input.LeaseId, receiptId,
                        segment.Source, segment.BootId, first.ObservedUtcMs, last.ObservedUtcMs));
            }
            for (int left = 0; left < newIntervals.Count; left++)
            {
                for (int right = left + 1; right < newIntervals.Count; right++)
                    if (newIntervals[left].Overlaps(newIntervals[right]))
                        throw ApiException.Conflict("overlap");
                foreach (ActivityIntervalRecord previous in historical)
                    if ((previous.ProfileId == input.ProfileId ||
                         previous.DeviceId == input.DeviceId &&
                         previous.Source == newIntervals[left].Source) &&
                        previous.Overlaps(newIntervals[left]))
                        throw ApiException.Conflict("overlap");
            }

            string dayKey = firstDay ?? DayKey(lease.IssuedAt);
            long before = state.Days.TryGetValue(dayKey, out long oldSteps) ? oldSteps : 0;
            long regionBefore = state.Regions.TryGetValue(lease.RegionId, out long oldProgress)
                ? oldProgress : 0;
            BalanceRules rules = lease.RulesSnapshot.ToDomain();
            bool accepted = review == null;
            long addition = accepted ? measured : 0;
            RewardDelta reward = StepRewards.Delta(before, addition, rules);
            SquadDistribution shares = SquadXp.Distribute(reward.Xp,
                lease.HeroIds.Length, lease.ActiveHeroIndex, rules);
            var heroes = new HeroRecord[current.Heroes.Length];
            var heroDeltas = new ActivityHeroDelta[current.Heroes.Length];
            for (int index = 0; index < heroes.Length; index++)
            {
                long nextXp = HeroProgression.ApplyXp(
                    current.Heroes[index].TotalXp, shares.Shares[index], rules).TotalXp;
                heroes[index] = current.Heroes[index].WithTotalXp(nextXp);
                heroDeltas[index] = new ActivityHeroDelta(current.Heroes[index].Id,
                    shares.Shares[index], nextXp, HeroProgression.LevelFor(nextXp, rules));
            }
            long revision = checked(current.Revision + 1);
            var nextProfile = new ProfileRecord(current.Id, revision,
                WalletMath.Apply(current.WalletSparks, reward.Sparks), heroes,
                current.ActiveHeroIndex, current.SolvedPuzzleIds, current.RewardedPuzzlesByDay);
            ActivityStateDocument nextState = state.Clone();
            if (accepted)
            {
                nextState.Days[dayKey] = checked(before + addition);
                nextState.Regions[lease.RegionId] = checked(regionBefore + reward.ExpeditionProgress);
            }
            nextState.Intervals.AddRange(newIntervals);
            var receipt = new ActivityReceiptRecord(receiptId, input.ProfileId, input.DeviceId,
                input.LeaseId, input.EventId, accepted ? "accepted" : "pending_review",
                reward.Xp, reward.Sparks, reward.ExpeditionProgress, addition,
                accepted ? checked(before + addition) : before,
                accepted ? checked(regionBefore + reward.ExpeditionProgress) : regionBefore,
                heroDeltas, new[] { review ?? (addition == 0 ? "zero_steps" : "measured_steps") },
                rules.Version, dayKey, revision);
            return new ActivityMutation(nextProfile, nextState, lease.Complete(input.EventId), receipt);
        }

        private static void CheckPoint(ActivityCheckpointInput point)
        {
            if (point.Counter < 0 || point.Counter >= MaxCounter ||
                point.EventElapsedNanos <= 0 ||
                point.ObservedElapsedNanos < point.EventElapsedNanos ||
                point.ObservedUtcMs <= 0 || point.ObservedUtcMs > MaxUtcMs)
                throw ApiException.BadRequest("source_invalid");
        }

        internal static bool IsMissingBaselineSentinel(ActivitySegmentInput segment) =>
            segment.SegmentId != Guid.Empty &&
            segment.Source == ActivityPrototypeContract.AndroidStepCounter &&
            segment.BootId == string.Empty && segment.Phase == "Gap" &&
            segment.GapReason == "MissingBaseline" &&
            segment.StartUtcMs == -1 && segment.EndUtcMs == -1 &&
            segment.MeasuredSteps == 0 && segment.UnattributedSteps == 0 &&
            segment.Checkpoints.Length == 0;

        private static bool ValidBoot(string value) =>
            value != null && value.StartsWith("android-boot-count:", StringComparison.Ordinal) &&
            int.TryParse(value.Substring("android-boot-count:".Length),
                NumberStyles.None, CultureInfo.InvariantCulture, out int count) && count >= 0;

        private static string DayKey(DateTimeOffset value) =>
            value.UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }
}
