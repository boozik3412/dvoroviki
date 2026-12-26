using System;
using System.Collections.Generic;
using Dvoroviki.Progression;

namespace Dvoroviki.ReceiptPrototype
{
    internal sealed class PuzzleReceiptService
    {
        internal void ValidateNewCompletionEnvelope(CompletionInput input)
        {
            if (input == null) throw new ArgumentNullException(nameof(input));
            if (input.SchemaVersion != 1) throw ApiException.BadRequest("schema_invalid");
            if (input.Kind != "puzzle_completed") throw ApiException.BadRequest("unsupported_kind");
        }

        internal CompletionMutation EvaluateNewCompletion(
            ProfileRecord current,
            TicketRecord ticket,
            CompletionInput input,
            Guid receiptId,
            DateTimeOffset utcNow)
        {
            if (current == null) throw new ArgumentNullException(nameof(current));
            if (ticket == null) throw new ArgumentNullException(nameof(ticket));
            if (input == null) throw new ArgumentNullException(nameof(input));
            ValidateNewCompletionEnvelope(input);
            if (ticket.ProfileId != input.ProfileId) throw ApiException.Forbidden("forbidden");
            if (ticket.Kind != input.Kind || ticket.ContentId != input.PuzzleId)
                throw ApiException.Conflict("authorization_invalid");
            if (ticket.CompletedEventId.HasValue) throw ApiException.Conflict("ticket_completed");
            if (utcNow.ToUniversalTime() >= ticket.ExpiresAt) throw ApiException.Conflict("ticket_expired");

            PuzzleDefinition puzzle = ticket.PuzzleSnapshot.ToDomain();
            if (!puzzle.IsSolvedBy(input.Commands)) throw ApiException.BadRequest("answer_invalid");
            BalanceRules rules = ticket.RulesSnapshot.ToDomain();
            bool firstSolve = !current.SolvedPuzzleIds.Contains(input.PuzzleId);
            int rewardedToday = current.RewardedPuzzlesByDay.TryGetValue(ticket.DayKey, out int value) ? value : 0;
            RewardDecision decision = PuzzleRewards.Evaluate(
                firstSolve, current.SolvedPuzzleIds.Count, rewardedToday, rules);
            SquadDistribution shares = SquadXp.Distribute(
                decision.Reward.Xp, ticket.HeroIds.Length, ticket.ActiveHeroIndex, rules);
            var nextHeroes = new HeroRecord[current.Heroes.Length];
            var heroDeltas = new HeroDeltaResponse[current.Heroes.Length];
            for (int index = 0; index < current.Heroes.Length; index++)
            {
                long nextXp = HeroProgression.ApplyXp(
                    current.Heroes[index].TotalXp, shares.Shares[index], rules).TotalXp;
                nextHeroes[index] = current.Heroes[index].WithTotalXp(nextXp);
                heroDeltas[index] = new HeroDeltaResponse(
                    current.Heroes[index].Id,
                    shares.Shares[index],
                    nextXp,
                    HeroProgression.LevelFor(nextXp, rules));
            }

            var solved = new HashSet<string>(current.SolvedPuzzleIds, StringComparer.Ordinal) { input.PuzzleId };
            var quota = new Dictionary<string, int>(current.RewardedPuzzlesByDay, StringComparer.Ordinal);
            if (decision.Granted) quota[ticket.DayKey] = rewardedToday + 1;
            long nextRevision = checked(current.Revision + 1);
            long nextWallet = WalletMath.Apply(current.WalletSparks, decision.Reward.Sparks);
            var nextProfile = new ProfileRecord(
                current.Id, nextRevision, nextWallet, nextHeroes, current.ActiveHeroIndex, solved, quota);
            var receipt = new ReceiptRecord(
                receiptId,
                current.Id,
                input.EventId,
                decision.Reward.Xp,
                decision.Reward.Sparks,
                heroDeltas,
                new[] { Reason(decision.BlockReason) },
                rules.Version,
                ticket.ContentVersion,
                ticket.DayKey,
                nextRevision);
            return new CompletionMutation(nextProfile, ticket.Complete(input.EventId), receipt);
        }

        private static string Reason(RewardBlockReason reason)
        {
            return reason switch
            {
                RewardBlockReason.None => "first_solution",
                RewardBlockReason.AlreadyRewarded => "repeat_solution",
                RewardBlockReason.DailyLimitReached => "daily_limit",
                RewardBlockReason.CatalogExhausted => "catalog_exhausted",
                _ => throw new ArgumentOutOfRangeException(nameof(reason))
            };
        }
    }
}
