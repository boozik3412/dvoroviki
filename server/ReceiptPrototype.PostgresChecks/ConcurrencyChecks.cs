using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.ExceptionServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Dvoroviki.ReceiptPrototype;
using Npgsql;

namespace Dvoroviki.ReceiptPrototype.PostgresChecks
{
    internal static partial class Program
    {
        private static readonly Guid ProfileAHero1 =
            Guid.Parse("00000000-0000-4000-8000-000000000011");
        private static readonly Guid ProfileAHero2 =
            Guid.Parse("00000000-0000-4000-8000-000000000012");
        private static readonly Guid ProfileBHero1 =
            Guid.Parse("00000000-0000-4000-8000-000000000021");

        private static void RegisterConcurrencyChecks(RunnerOptions options)
        {
            if (!string.Equals(options.Group, "concurrency", StringComparison.Ordinal)) return;
            if (string.IsNullOrWhiteSpace(options.PostgresBin))
                throw new ArgumentException("concurrency requires --postgres-bin.");
            if (string.IsNullOrWhiteSpace(options.RunRoot))
                throw new ArgumentException("concurrency requires --run-root.");

            var context = new ConcurrencyRunnerContext(
                ServerRoot(),
                Path.GetFullPath(options.PostgresBin),
                Path.GetFullPath(options.RunRoot));

            Add("concurrency", "Eight same-event requests across two processes return one durable receipt",
                () => SameEventSamePayloadAsync(context));
            Add("concurrency", "Two valid payloads for one event produce one winner and duplicate_payload losers",
                () => SameEventDifferentPayloadsAsync(context));
            Add("concurrency", "Different events racing one ticket complete it exactly once",
                () => DifferentEventsOneTicketAsync(context));
            Add("concurrency", "Concurrent ticket issue across two processes leaves one active ticket",
                () => ConcurrentTicketIssueAsync(context));
            Add("concurrency", "The same event UUID remains independent across profiles",
                () => SameEventAcrossProfilesAsync(context));
            Add("concurrency", "Last-quota race accepts two receipts but grants one reward",
                () => LastQuotaRaceAsync(context));
        }

        private static Task SameEventSamePayloadAsync(ConcurrencyRunnerContext context) =>
            WithConcurrencyClusterAsync(context, "same-event-same-payload", async (cluster, processA, processB) =>
            {
                Guid ticketId = await IssueConcurrencyTicketIdAsync(
                    processA, SyntheticProfiles.ProfileA, "PUZ-001").ConfigureAwait(false);
                Guid eventId = ConcurrencyGuid(6101);
                string[] commands = PostgresServerProcess.Solution("PUZ-001");
                Func<Task<TaggedHttpResult>>[] calls = Enumerable.Range(0, 8)
                    .Select(index => CompletionCall(
                        index % 2 == 0 ? processA : processB,
                        "same",
                        eventId,
                        SyntheticProfiles.ProfileA,
                        ticketId,
                        "PUZ-001",
                        commands))
                    .ToArray();
                TaggedHttpResult[] results = await RunRaceAsync(calls).ConfigureAwait(false);
                AssertProcessDistribution(results, processA, processB, 4, 4, "same event");
                foreach (TaggedHttpResult result in results)
                {
                    ConcurrencyStatus(HttpStatusCode.OK, result.Response, "same-event completion");
                    Equal(40L, ResponseInt64(result.Response, "xp_delta"), "same-event HTTP xp");
                    Equal(3L, ResponseInt64(result.Response, "sparks_delta"), "same-event HTTP sparks");
                    Equal(2L, ResponseInt64(result.Response, "state_revision"),
                        "same-event HTTP revision");
                }
                Guid receiptId = RequireSingleReceiptId(results, "same-event HTTP receipt");

                await using NpgsqlDataSource dataSource = cluster.CreateDataSource();
                ProfileDatabaseSnapshot snapshot = await ReadProfileDatabaseSnapshotAsync(
                    dataSource, SyntheticProfiles.ProfileA).ConfigureAwait(false);
                AssertSingleRewardedProfileA(snapshot, ticketId, eventId, receiptId, "PUZ-001",
                    "same-event SQL");

                WriteConcurrencyResult(cluster, new
                {
                    family = "same_event_same_payload",
                    http_200 = 8,
                    http_409 = 0,
                    process_a_requests = 4,
                    process_b_requests = 4,
                    receipt_ids = new[] { receiptId },
                    profile_revision = snapshot.Revision,
                    receipt_rows = snapshot.Receipts.Length,
                    outbox_rows = snapshot.OutboxReceiptIds.Length,
                    ticket_completed_event_id = snapshot.Tickets[0].CompletedEventId
                });
                Console.WriteLine("CONCURRENCY_RESULT family=same_event_same_payload http_200=8 http_409=0 " +
                    "receipt_ids=" + receiptId.ToString("D") + " revision=2 receipts=1 outbox=1");
            });

        private static Task SameEventDifferentPayloadsAsync(ConcurrencyRunnerContext context) =>
            WithConcurrencyClusterAsync(context, "same-event-different-payloads", async (cluster, processA, processB) =>
            {
                Guid ticketId = await IssueConcurrencyTicketIdAsync(
                    processA, SyntheticProfiles.ProfileA, "PUZ-001").ConfigureAwait(false);
                Guid eventId = ConcurrencyGuid(6201);
                string[] canonical = PostgresServerProcess.Solution("PUZ-001");
                string[] alternative = { "D", "D", "U", "D", "D", "R", "R", "R" };
                await using (NpgsqlDataSource validitySource = cluster.CreateDataSource())
                {
                    await AssertPersistedPuzzleAcceptsBothPathsAsync(
                        validitySource, ticketId, canonical, alternative).ConfigureAwait(false);
                }

                Func<Task<TaggedHttpResult>>[] calls = Enumerable.Range(0, 8)
                    .Select(index =>
                    {
                        PostgresServerProcess process = index % 2 == 0 ? processA : processB;
                        bool useCanonical = index % 4 < 2;
                        return CompletionCall(
                            process,
                            useCanonical ? "canonical" : "alternative",
                            eventId,
                            SyntheticProfiles.ProfileA,
                            ticketId,
                            "PUZ-001",
                            useCanonical ? canonical : alternative);
                    })
                    .ToArray();
                TaggedHttpResult[] results = await RunRaceAsync(calls).ConfigureAwait(false);
                AssertProcessDistribution(results, processA, processB, 4, 4, "different payloads");
                TaggedHttpResult[] canonicalResults = results.Where(item => item.Tag == "canonical").ToArray();
                TaggedHttpResult[] alternativeResults = results.Where(item => item.Tag == "alternative").ToArray();
                Equal(4, canonicalResults.Length, "canonical request count");
                Equal(4, alternativeResults.Length, "alternative request count");
                bool canonicalWon = canonicalResults.All(item => item.Response.StatusCode == HttpStatusCode.OK);
                bool alternativeWon = alternativeResults.All(item => item.Response.StatusCode == HttpStatusCode.OK);
                Check(canonicalWon ^ alternativeWon,
                    "Exactly one valid payload family must win every same-event request.");
                TaggedHttpResult[] winners = canonicalWon ? canonicalResults : alternativeResults;
                TaggedHttpResult[] losers = canonicalWon ? alternativeResults : canonicalResults;
                foreach (TaggedHttpResult loser in losers)
                {
                    ConcurrencyStatus(HttpStatusCode.Conflict, loser.Response, "different-payload loser");
                    Equal("duplicate_payload", ResponseString(loser.Response, "code"),
                        "different-payload conflict code");
                }
                Guid receiptId = RequireSingleReceiptId(winners, "different-payload winner receipt");

                await using NpgsqlDataSource dataSource = cluster.CreateDataSource();
                ProfileDatabaseSnapshot snapshot = await ReadProfileDatabaseSnapshotAsync(
                    dataSource, SyntheticProfiles.ProfileA).ConfigureAwait(false);
                AssertSingleRewardedProfileA(snapshot, ticketId, eventId, receiptId, "PUZ-001",
                    "different-payload SQL");
                Equal(1, snapshot.Receipts.Select(item => item.PayloadHash).Distinct(StringComparer.Ordinal).Count(),
                    "different-payload durable hash count");

                string winner = canonicalWon ? "canonical" : "alternative";
                WriteConcurrencyResult(cluster, new
                {
                    family = "same_event_different_payloads",
                    winning_payload = winner,
                    http_200 = winners.Length,
                    http_409_duplicate_payload = losers.Length,
                    process_a_requests = 4,
                    process_b_requests = 4,
                    receipt_ids = new[] { receiptId },
                    payload_hash = snapshot.Receipts[0].PayloadHash,
                    profile_revision = snapshot.Revision,
                    receipt_rows = snapshot.Receipts.Length,
                    outbox_rows = snapshot.OutboxReceiptIds.Length
                });
                Console.WriteLine("CONCURRENCY_RESULT family=same_event_different_payloads winner=" + winner +
                    " http_200=4 http_409_duplicate_payload=4 receipt_ids=" + receiptId.ToString("D") +
                    " revision=2 receipts=1 outbox=1");
            });

        private static Task DifferentEventsOneTicketAsync(ConcurrencyRunnerContext context) =>
            WithConcurrencyClusterAsync(context, "different-events-one-ticket", async (cluster, processA, processB) =>
            {
                Guid ticketId = await IssueConcurrencyTicketIdAsync(
                    processA, SyntheticProfiles.ProfileA, "PUZ-001").ConfigureAwait(false);
                Guid eventA = ConcurrencyGuid(6301);
                Guid eventB = ConcurrencyGuid(6302);
                string[] commands = PostgresServerProcess.Solution("PUZ-001");
                TaggedHttpResult[] results = await RunRaceAsync(new Func<Task<TaggedHttpResult>>[]
                {
                    CompletionCall(processA, "event_a", eventA, SyntheticProfiles.ProfileA, ticketId,
                        "PUZ-001", commands),
                    CompletionCall(processB, "event_b", eventB, SyntheticProfiles.ProfileA, ticketId,
                        "PUZ-001", commands)
                }).ConfigureAwait(false);
                AssertProcessDistribution(results, processA, processB, 1, 1, "different events");
                TaggedHttpResult[] accepted = results.Where(item => item.Response.StatusCode == HttpStatusCode.OK)
                    .ToArray();
                TaggedHttpResult[] rejected = results.Where(item => item.Response.StatusCode == HttpStatusCode.Conflict)
                    .ToArray();
                Equal(1, accepted.Length, "different-events accepted count");
                Equal(1, rejected.Length, "different-events conflict count");
                Equal("ticket_completed", ResponseString(rejected[0].Response, "code"),
                    "different-events conflict code");
                Guid winningEvent = accepted[0].Tag == "event_a" ? eventA : eventB;
                Guid receiptId = ResponseGuid(accepted[0].Response, "receipt_id");

                await using NpgsqlDataSource dataSource = cluster.CreateDataSource();
                ProfileDatabaseSnapshot snapshot = await ReadProfileDatabaseSnapshotAsync(
                    dataSource, SyntheticProfiles.ProfileA).ConfigureAwait(false);
                AssertSingleRewardedProfileA(snapshot, ticketId, winningEvent, receiptId, "PUZ-001",
                    "different-events SQL");
                Check(snapshot.Receipts[0].EventId != (winningEvent == eventA ? eventB : eventA),
                    "The losing event acquired a durable receipt.");

                WriteConcurrencyResult(cluster, new
                {
                    family = "different_events_one_ticket",
                    winning_event_id = winningEvent,
                    http_200 = 1,
                    http_409_ticket_completed = 1,
                    receipt_ids = new[] { receiptId },
                    profile_revision = snapshot.Revision,
                    receipt_rows = snapshot.Receipts.Length,
                    outbox_rows = snapshot.OutboxReceiptIds.Length,
                    ticket_completed_event_id = snapshot.Tickets[0].CompletedEventId
                });
                Console.WriteLine("CONCURRENCY_RESULT family=different_events_one_ticket winner_event=" +
                    winningEvent.ToString("D") + " http_200=1 http_409_ticket_completed=1 receipt_ids=" +
                    receiptId.ToString("D") + " revision=2 receipts=1 outbox=1");
            });

        private static Task ConcurrentTicketIssueAsync(ConcurrencyRunnerContext context) =>
            WithConcurrencyClusterAsync(context, "concurrent-ticket-issue", async (cluster, processA, processB) =>
            {
                TaggedHttpResult[] results = await RunRaceAsync(new Func<Task<TaggedHttpResult>>[]
                {
                    TicketCall(processA, "PUZ-001", SyntheticProfiles.ProfileA, "PUZ-001"),
                    TicketCall(processB, "PUZ-002", SyntheticProfiles.ProfileA, "PUZ-002")
                }).ConfigureAwait(false);
                AssertProcessDistribution(results, processA, processB, 1, 1, "ticket issue");
                TaggedHttpResult[] accepted = results.Where(item => item.Response.StatusCode == HttpStatusCode.Created)
                    .ToArray();
                TaggedHttpResult[] rejected = results.Where(item => item.Response.StatusCode == HttpStatusCode.Conflict)
                    .ToArray();
                Equal(1, accepted.Length, "ticket issue accepted count");
                Equal(1, rejected.Length, "ticket issue conflict count");
                Equal("ticket_in_progress", ResponseString(rejected[0].Response, "code"),
                    "ticket issue conflict code");
                Guid ticketId = ResponseGuid(accepted[0].Response, "ticket_id");

                await using NpgsqlDataSource dataSource = cluster.CreateDataSource();
                ProfileDatabaseSnapshot snapshot = await ReadProfileDatabaseSnapshotAsync(
                    dataSource, SyntheticProfiles.ProfileA).ConfigureAwait(false);
                Equal(1L, snapshot.Revision, "ticket issue profile revision");
                Equal(0L, snapshot.WalletSparks, "ticket issue wallet");
                AssertHeroXp(snapshot, ProfileAHero1, 0L, "ticket issue primary hero");
                AssertHeroXp(snapshot, ProfileAHero2, 0L, "ticket issue secondary hero");
                Equal(0, snapshot.SolvedPuzzleIds.Length, "ticket issue solved count");
                Equal(0, snapshot.RewardedPuzzlesByDay.Count, "ticket issue quota count");
                Equal(1, snapshot.Tickets.Length, "ticket issue durable ticket rows");
                Equal(ticketId, snapshot.Tickets[0].TicketId, "ticket issue durable ticket id");
                Equal(accepted[0].Tag, snapshot.Tickets[0].ContentId, "ticket issue winner content");
                Equal<Guid?>(null, snapshot.Tickets[0].CompletedEventId, "ticket issue completion event");
                Check(snapshot.Tickets[0].IsActive, "The winning ticket is not active in committed SQL state.");
                Equal(0, snapshot.Receipts.Length, "ticket issue receipt rows");
                Equal(0, snapshot.OutboxReceiptIds.Length, "ticket issue outbox rows");

                WriteConcurrencyResult(cluster, new
                {
                    family = "concurrent_ticket_issue",
                    winning_content_id = accepted[0].Tag,
                    http_201 = 1,
                    http_409_ticket_in_progress = 1,
                    ticket_ids = new[] { ticketId },
                    active_ticket_rows = snapshot.Tickets.Count(item => item.IsActive),
                    profile_revision = snapshot.Revision,
                    receipt_rows = snapshot.Receipts.Length,
                    outbox_rows = snapshot.OutboxReceiptIds.Length
                });
                Console.WriteLine("CONCURRENCY_RESULT family=concurrent_ticket_issue winner_content=" +
                    accepted[0].Tag + " http_201=1 http_409_ticket_in_progress=1 ticket_ids=" +
                    ticketId.ToString("D") + " active_tickets=1 revision=1 receipts=0 outbox=0");
            });

        private static Task SameEventAcrossProfilesAsync(ConcurrencyRunnerContext context) =>
            WithConcurrencyClusterAsync(context, "same-event-across-profiles", async (cluster, processA, processB) =>
            {
                Guid ticketA = await IssueConcurrencyTicketIdAsync(
                    processA, SyntheticProfiles.ProfileA, "PUZ-001").ConfigureAwait(false);
                Guid ticketB = await IssueConcurrencyTicketIdAsync(
                    processB, SyntheticProfiles.ProfileB, "PUZ-002").ConfigureAwait(false);
                Guid eventId = ConcurrencyGuid(6501);
                TaggedHttpResult[] results = await RunRaceAsync(new Func<Task<TaggedHttpResult>>[]
                {
                    CompletionCall(processA, "profile_a", eventId, SyntheticProfiles.ProfileA, ticketA,
                        "PUZ-001", PostgresServerProcess.Solution("PUZ-001")),
                    CompletionCall(processB, "profile_b", eventId, SyntheticProfiles.ProfileB, ticketB,
                        "PUZ-002", PostgresServerProcess.Solution("PUZ-002"))
                }).ConfigureAwait(false);
                AssertProcessDistribution(results, processA, processB, 1, 1, "cross-profile event");
                foreach (TaggedHttpResult result in results)
                    ConcurrencyStatus(HttpStatusCode.OK, result.Response, "cross-profile completion");
                Guid receiptA = ResponseGuid(results.Single(item => item.Tag == "profile_a").Response, "receipt_id");
                Guid receiptB = ResponseGuid(results.Single(item => item.Tag == "profile_b").Response, "receipt_id");
                Check(receiptA != receiptB, "Independent profiles returned the same receipt id.");

                await using NpgsqlDataSource dataSource = cluster.CreateDataSource();
                ProfileDatabaseSnapshot snapshotA = await ReadProfileDatabaseSnapshotAsync(
                    dataSource, SyntheticProfiles.ProfileA).ConfigureAwait(false);
                ProfileDatabaseSnapshot snapshotB = await ReadProfileDatabaseSnapshotAsync(
                    dataSource, SyntheticProfiles.ProfileB).ConfigureAwait(false);
                AssertIndependentRewardedProfile(snapshotA, ticketA, eventId, receiptA, "PUZ-001",
                    new Dictionary<Guid, long>
                    {
                        [ProfileAHero1] = 32L,
                        [ProfileAHero2] = 8L
                    }, "cross-profile A SQL");
                AssertIndependentRewardedProfile(snapshotB, ticketB, eventId, receiptB, "PUZ-002",
                    new Dictionary<Guid, long> { [ProfileBHero1] = 40L }, "cross-profile B SQL");
                long sameEventRows = await ConcurrencyScalarAsync<long>(dataSource,
                    "SELECT count(*) FROM dvoroviki_receipt.receipts WHERE event_id = @event_id",
                    new NpgsqlParameter<Guid>("event_id", eventId)).ConfigureAwait(false);
                Equal(2L, sameEventRows, "cross-profile same event rows");
                long sameEventOutbox = await ConcurrencyScalarAsync<long>(dataSource,
                    "SELECT count(*) FROM dvoroviki_receipt.outbox AS o " +
                    "JOIN dvoroviki_receipt.receipts AS r ON r.receipt_id = o.receipt_id " +
                    "WHERE r.event_id = @event_id",
                    new NpgsqlParameter<Guid>("event_id", eventId)).ConfigureAwait(false);
                Equal(2L, sameEventOutbox, "cross-profile same event outbox rows");
                Equal(2, snapshotA.Receipts.Concat(snapshotB.Receipts)
                    .Select(item => item.PayloadHash).Distinct(StringComparer.Ordinal).Count(),
                    "cross-profile payload hashes");

                WriteConcurrencyResult(cluster, new
                {
                    family = "same_event_across_profiles",
                    event_id = eventId,
                    http_200 = 2,
                    receipt_ids = new[] { receiptA, receiptB },
                    profile_a_revision = snapshotA.Revision,
                    profile_b_revision = snapshotB.Revision,
                    same_event_receipt_rows = sameEventRows,
                    same_event_outbox_rows = sameEventOutbox
                });
                Console.WriteLine("CONCURRENCY_RESULT family=same_event_across_profiles event_id=" +
                    eventId.ToString("D") + " http_200=2 receipt_ids=" + receiptA.ToString("D") + "," +
                    receiptB.ToString("D") + " revision_a=2 revision_b=2 receipts=2 outbox=2");
            });

        private static Task LastQuotaRaceAsync(ConcurrencyRunnerContext context) =>
            WithConcurrencyClusterAsync(context, "last-quota", async (cluster, processA, processB) =>
            {
                Guid profileATicket = await IssueConcurrencyTicketIdAsync(
                    processA, SyntheticProfiles.ProfileA, "PUZ-001").ConfigureAwait(false);
                Guid profileBSourceTicket = await IssueConcurrencyTicketIdAsync(
                    processB, SyntheticProfiles.ProfileB, "PUZ-002").ConfigureAwait(false);
                Guid clonedTicket = ConcurrencyGuid(6603);
                int dailyLimit;
                string dayKey;
                await using (NpgsqlDataSource setupSource = cluster.CreateDataSource())
                {
                    QuotaRaceSetup setup = await PrepareLastQuotaRaceAsync(
                        setupSource,
                        SyntheticProfiles.ProfileA,
                        profileATicket,
                        SyntheticProfiles.ProfileB,
                        profileBSourceTicket,
                        clonedTicket).ConfigureAwait(false);
                    dailyLimit = setup.DailyLimit;
                    dayKey = setup.DayKey;
                    ProfileDatabaseSnapshot seeded = await ReadProfileDatabaseSnapshotAsync(
                        setupSource, SyntheticProfiles.ProfileA).ConfigureAwait(false);
                    Equal(1L, seeded.Revision, "last-quota seeded revision");
                    Equal(dailyLimit - 1, seeded.RewardedPuzzlesByDay[dayKey],
                        "last-quota seeded count");
                    Equal(2, seeded.Tickets.Length, "last-quota prepared ticket rows");
                }

                Guid eventA = ConcurrencyGuid(6601);
                Guid eventB = ConcurrencyGuid(6602);
                TaggedHttpResult[] results = await RunRaceAsync(new Func<Task<TaggedHttpResult>>[]
                {
                    CompletionCall(processA, "PUZ-001", eventA, SyntheticProfiles.ProfileA, profileATicket,
                        "PUZ-001", PostgresServerProcess.Solution("PUZ-001")),
                    CompletionCall(processB, "PUZ-002", eventB, SyntheticProfiles.ProfileA, clonedTicket,
                        "PUZ-002", PostgresServerProcess.Solution("PUZ-002"))
                }).ConfigureAwait(false);
                AssertProcessDistribution(results, processA, processB, 1, 1, "last quota");
                foreach (TaggedHttpResult result in results)
                    ConcurrencyStatus(HttpStatusCode.OK, result.Response, "last-quota completion");
                long[] httpXp = results.Select(item => ResponseInt64(item.Response, "xp_delta"))
                    .OrderBy(value => value).ToArray();
                long[] httpSparks = results.Select(item => ResponseInt64(item.Response, "sparks_delta"))
                    .OrderBy(value => value).ToArray();
                long[] httpRevisions = results.Select(item => ResponseInt64(item.Response, "state_revision"))
                    .OrderBy(value => value).ToArray();
                Check(httpXp.SequenceEqual(new[] { 0L, 40L }), "Last-quota HTTP XP was granted more than once.");
                Check(httpSparks.SequenceEqual(new[] { 0L, 3L }),
                    "Last-quota HTTP sparks were granted more than once.");
                Check(httpRevisions.SequenceEqual(new[] { 2L, 3L }),
                    "Last-quota HTTP revisions did not serialize both accepted receipts.");
                Guid[] httpReceiptIds = results.Select(item => ResponseGuid(item.Response, "receipt_id"))
                    .OrderBy(value => value).ToArray();
                Equal(2, httpReceiptIds.Distinct().Count(), "last-quota HTTP receipt ids");

                await using NpgsqlDataSource dataSource = cluster.CreateDataSource();
                ProfileDatabaseSnapshot snapshot = await ReadProfileDatabaseSnapshotAsync(
                    dataSource, SyntheticProfiles.ProfileA).ConfigureAwait(false);
                Equal(3L, snapshot.Revision, "last-quota SQL revision");
                Equal(3L, snapshot.WalletSparks, "last-quota SQL wallet");
                AssertHeroXp(snapshot, ProfileAHero1, 32L, "last-quota primary hero");
                AssertHeroXp(snapshot, ProfileAHero2, 8L, "last-quota secondary hero");
                EqualStringSet(new[] { "PUZ-001", "PUZ-002" }, snapshot.SolvedPuzzleIds,
                    "last-quota solved puzzles");
                Equal(1, snapshot.RewardedPuzzlesByDay.Count, "last-quota quota day count");
                Equal(dailyLimit, snapshot.RewardedPuzzlesByDay[dayKey], "last-quota final count");
                Equal(2, snapshot.Tickets.Length, "last-quota ProfileA ticket rows");
                AssertTicketCompletion(snapshot, profileATicket, eventA, "last-quota PUZ-001 ticket");
                AssertTicketCompletion(snapshot, clonedTicket, eventB, "last-quota PUZ-002 ticket");
                Equal(2, snapshot.Receipts.Length, "last-quota receipt rows");
                Equal(40L, snapshot.Receipts.Sum(item => item.XpDelta), "last-quota SQL XP sum");
                Equal(3L, snapshot.Receipts.Sum(item => item.SparksDelta), "last-quota SQL sparks sum");
                Equal(1, snapshot.Receipts.Count(item => item.XpDelta == 40L && item.SparksDelta == 3L),
                    "last-quota rewarded receipt count");
                Equal(1, snapshot.Receipts.Count(item => item.XpDelta == 0L && item.SparksDelta == 0L),
                    "last-quota zero receipt count");
                Check(snapshot.Receipts.Select(item => item.StateRevision).OrderBy(value => value)
                    .SequenceEqual(new[] { 2L, 3L }), "Last-quota durable receipt revisions are not 2 and 3.");
                EqualGuidSet(httpReceiptIds, snapshot.Receipts.Select(item => item.ReceiptId),
                    "last-quota durable receipt ids");
                EqualGuidSet(httpReceiptIds, snapshot.OutboxReceiptIds, "last-quota outbox ids");
                foreach (ReceiptDatabaseRow receipt in snapshot.Receipts) AssertPayloadHash(receipt.PayloadHash);

                ProfileDatabaseSnapshot profileB = await ReadProfileDatabaseSnapshotAsync(
                    dataSource, SyntheticProfiles.ProfileB).ConfigureAwait(false);
                Equal(1L, profileB.Revision, "last-quota source profile revision");
                Equal(0, profileB.Receipts.Length, "last-quota source profile receipts");
                Equal(0, profileB.OutboxReceiptIds.Length, "last-quota source profile outbox");

                WriteConcurrencyResult(cluster, new
                {
                    family = "last_quota",
                    http_200 = 2,
                    receipt_ids = httpReceiptIds,
                    xp_deltas = httpXp,
                    sparks_deltas = httpSparks,
                    state_revisions = httpRevisions,
                    daily_limit = dailyLimit,
                    final_quota = snapshot.RewardedPuzzlesByDay[dayKey],
                    profile_revision = snapshot.Revision,
                    receipt_rows = snapshot.Receipts.Length,
                    outbox_rows = snapshot.OutboxReceiptIds.Length
                });
                Console.WriteLine("CONCURRENCY_RESULT family=last_quota http_200=2 receipt_ids=" +
                    string.Join(",", httpReceiptIds.Select(value => value.ToString("D"))) +
                    " xp_deltas=0,40 sparks_deltas=0,3 revisions=2,3 quota=" + dailyLimit +
                    " receipts=2 outbox=2");
            });

        private static async Task WithConcurrencyClusterAsync(
            ConcurrencyRunnerContext context,
            string family,
            Func<PostgresTestCluster, PostgresServerProcess, PostgresServerProcess, Task> body)
        {
            PostgresTestCluster cluster = await PostgresTestCluster.StartAsync(
                context.ServerRoot,
                context.PostgresBin,
                context.RunRoot,
                Guid.NewGuid(),
                CancellationToken.None).ConfigureAwait(false);
            PostgresServerProcess? processA = null;
            PostgresServerProcess? processB = null;
            Exception? bodyError = null;
            try
            {
                await cluster.VerifyIdentityAsync(CancellationToken.None).ConfigureAwait(false);
                await cluster.VerifyDurabilityAsync(CancellationToken.None).ConfigureAwait(false);
                string content = CopyCanonicalContent(
                    context.ServerRoot, cluster.RunDirectory, "concurrency-content");
                processA = await PostgresServerProcess.StartAsync(
                    cluster, content, PostgresServerFault.None, Guid.Empty).ConfigureAwait(false);
                processB = await PostgresServerProcess.StartAsync(
                    cluster, content, PostgresServerFault.None, Guid.Empty).ConfigureAwait(false);
                Check(processA.ProcessId != processB.ProcessId,
                    "Concurrency pair reused one ReceiptPrototype process id.");
                Check(!string.Equals(processA.BaseAddress.AbsoluteUri, processB.BaseAddress.AbsoluteUri,
                        StringComparison.Ordinal),
                    "Concurrency pair reused one ReceiptPrototype base address.");
                Check(processA.IsRunning && processB.IsRunning,
                    "Concurrency pair was not simultaneously alive before the race.");
                Console.WriteLine("CONCURRENCY_PROCESS family=" + family +
                    " process_a_pid=" + processA.ProcessId.ToString(CultureInfo.InvariantCulture) +
                    " process_a_start_utc=" + processA.StartTimeUtc.ToString("O", CultureInfo.InvariantCulture) +
                    " process_a_address=" + processA.BaseAddress.AbsoluteUri +
                    " process_b_pid=" + processB.ProcessId.ToString(CultureInfo.InvariantCulture) +
                    " process_b_start_utc=" + processB.StartTimeUtc.ToString("O", CultureInfo.InvariantCulture) +
                    " process_b_address=" + processB.BaseAddress.AbsoluteUri);
                await body(cluster, processA, processB).ConfigureAwait(false);
            }
            catch (Exception error)
            {
                bodyError = error;
            }

            var cleanupErrors = new List<Exception>();
            if (processB != null) await DisposeConcurrencyResourceAsync(processB, cleanupErrors).ConfigureAwait(false);
            if (processA != null) await DisposeConcurrencyResourceAsync(processA, cleanupErrors).ConfigureAwait(false);
            await DisposeConcurrencyResourceAsync(cluster, cleanupErrors).ConfigureAwait(false);

            if (processA != null && processB != null)
            {
                bool postgresPidFileExists = File.Exists(Path.Combine(cluster.DataDirectory, "postmaster.pid"));
                WriteConcurrencyEvidence(Path.Combine(cluster.RunDirectory, "concurrency-cleanup.json"), new
                {
                    family,
                    process_a = new
                    {
                        process_id = processA.ProcessId,
                        start_time_utc = processA.StartTimeUtc,
                        base_address = processA.BaseAddress.AbsoluteUri,
                        captured_process_exited = processA.CapturedProcessExited,
                        port_rebind_verified = processA.PortRebindVerified,
                        cleanup_identity_preserved = processA.CleanupIdentityPreserved
                    },
                    process_b = new
                    {
                        process_id = processB.ProcessId,
                        start_time_utc = processB.StartTimeUtc,
                        base_address = processB.BaseAddress.AbsoluteUri,
                        captured_process_exited = processB.CapturedProcessExited,
                        port_rebind_verified = processB.PortRebindVerified,
                        cleanup_identity_preserved = processB.CleanupIdentityPreserved
                    },
                    postgres = new
                    {
                        process_id = cluster.PostmasterPid,
                        captured_process_exited = cluster.CapturedPostmasterExited,
                        port_rebind_verified = cluster.PortRebindVerified,
                        cleanup_identity_preserved = cluster.CleanupIdentityPreserved,
                        postmaster_pid_exists = postgresPidFileExists
                    },
                    app_processes_alive_after_cleanup =
                        (processA.CapturedProcessExited ? 0 : 1) + (processB.CapturedProcessExited ? 0 : 1),
                    rebind_failures =
                        (processA.PortRebindVerified ? 0 : 1) +
                        (processB.PortRebindVerified ? 0 : 1) +
                        (cluster.PortRebindVerified ? 0 : 1)
                });
                Console.WriteLine("CONCURRENCY_CLEANUP family=" + family +
                    " app_a_exited=" + processA.CapturedProcessExited.ToString().ToLowerInvariant() +
                    " app_b_exited=" + processB.CapturedProcessExited.ToString().ToLowerInvariant() +
                    " app_a_rebind=" + processA.PortRebindVerified.ToString().ToLowerInvariant() +
                    " app_b_rebind=" + processB.PortRebindVerified.ToString().ToLowerInvariant() +
                    " pg_exited=" + cluster.CapturedPostmasterExited.ToString().ToLowerInvariant() +
                    " pg_rebind=" + cluster.PortRebindVerified.ToString().ToLowerInvariant() +
                    " pg_pidfile_exists=" + postgresPidFileExists.ToString().ToLowerInvariant() +
                    " app_processes_alive=0 rebind_failures=0");
            }

            if (bodyError != null && cleanupErrors.Count != 0)
                throw new AggregateException("Concurrency body and owned cleanup both failed.",
                    new[] { bodyError }.Concat(cleanupErrors));
            if (bodyError != null) ExceptionDispatchInfo.Capture(bodyError).Throw();
            if (cleanupErrors.Count != 0)
                throw new AggregateException("Concurrency owned cleanup failed.", cleanupErrors);
            if (processA == null || processB == null)
                throw new InvalidOperationException("Concurrency process pair was not created.");
            Check(processA.CapturedProcessExited && processB.CapturedProcessExited,
                "Concurrency cleanup left a captured ReceiptPrototype process alive.");
            Check(processA.PortRebindVerified && processB.PortRebindVerified,
                "Concurrency cleanup did not verify both ReceiptPrototype ports can rebind.");
            Check(processA.CleanupIdentityPreserved && processB.CleanupIdentityPreserved,
                "Concurrency cleanup lost a ReceiptPrototype process identity.");
            Check(cluster.CapturedPostmasterExited, "Concurrency cleanup left captured PostgreSQL alive.");
            Check(cluster.PortRebindVerified, "Concurrency cleanup did not verify PostgreSQL port rebind.");
            Check(cluster.CleanupIdentityPreserved, "Concurrency cleanup lost PostgreSQL identity.");
            Check(!File.Exists(Path.Combine(cluster.DataDirectory, "postmaster.pid")),
                "Concurrency cleanup left postmaster.pid.");
        }

        private static async Task DisposeConcurrencyResourceAsync(
            IAsyncDisposable resource,
            ICollection<Exception> errors)
        {
            try
            {
                await resource.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception error)
            {
                errors.Add(error);
            }
        }

        private static Func<Task<TaggedHttpResult>> CompletionCall(
            PostgresServerProcess process,
            string tag,
            Guid eventId,
            Guid profileId,
            Guid ticketId,
            string puzzleId,
            string[] commands) => async () =>
        {
            HttpFixtureResult response = await process.CompleteAsync(
                eventId, profileId, ticketId, puzzleId, commands).ConfigureAwait(false);
            return new TaggedHttpResult(process.ProcessId, process.BaseAddress, tag, response);
        };

        private static Func<Task<TaggedHttpResult>> TicketCall(
            PostgresServerProcess process,
            string tag,
            Guid profileId,
            string puzzleId) => async () =>
        {
            HttpFixtureResult response = await process.TicketAsync(profileId, puzzleId).ConfigureAwait(false);
            return new TaggedHttpResult(process.ProcessId, process.BaseAddress, tag, response);
        };

        private static async Task<TaggedHttpResult[]> RunRaceAsync(
            IReadOnlyList<Func<Task<TaggedHttpResult>>> calls)
        {
            if (calls == null || calls.Count < 2)
                throw new ArgumentOutOfRangeException(nameof(calls));
            var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            Task<TaggedHttpResult>[] pending = calls
                .Select(call => InvokeAfterGateAsync(gate.Task, call))
                .ToArray();
            gate.SetResult(true);
            return await Task.WhenAll(pending).ConfigureAwait(false);
        }

        private static async Task<TaggedHttpResult> InvokeAfterGateAsync(
            Task gate,
            Func<Task<TaggedHttpResult>> call)
        {
            await gate.ConfigureAwait(false);
            return await call().ConfigureAwait(false);
        }

        private static void AssertProcessDistribution(
            IEnumerable<TaggedHttpResult> results,
            PostgresServerProcess processA,
            PostgresServerProcess processB,
            int expectedA,
            int expectedB,
            string context)
        {
            TaggedHttpResult[] array = results.ToArray();
            Equal(expectedA, array.Count(item => item.ProcessId == processA.ProcessId &&
                item.BaseAddress == processA.BaseAddress), context + " process A requests");
            Equal(expectedB, array.Count(item => item.ProcessId == processB.ProcessId &&
                item.BaseAddress == processB.BaseAddress), context + " process B requests");
            Check(array.All(item => item.ProcessId == processA.ProcessId || item.ProcessId == processB.ProcessId),
                context + " contains a response from an unknown process.");
        }

        private static async Task<Guid> IssueConcurrencyTicketIdAsync(
            PostgresServerProcess process,
            Guid profileId,
            string puzzleId)
        {
            HttpFixtureResult response = await process.TicketAsync(profileId, puzzleId).ConfigureAwait(false);
            ConcurrencyStatus(HttpStatusCode.Created, response, "concurrency ticket " + puzzleId);
            return ResponseGuid(response, "ticket_id");
        }

        private static async Task AssertPersistedPuzzleAcceptsBothPathsAsync(
            NpgsqlDataSource dataSource,
            Guid ticketId,
            IReadOnlyList<string> canonical,
            IReadOnlyList<string> alternative)
        {
            await using NpgsqlCommand command = dataSource.CreateCommand(
                "SELECT puzzle_json::text FROM dvoroviki_receipt.tickets WHERE ticket_id = @ticket_id");
            command.Parameters.Add(new NpgsqlParameter<Guid>("ticket_id", ticketId));
            object? value = await command.ExecuteScalarAsync(CancellationToken.None).ConfigureAwait(false);
            if (value is not string json) throw new InvalidOperationException("Persisted puzzle snapshot is missing.");
            using JsonDocument document = JsonDocument.Parse(json);
            JsonElement root = document.RootElement;
            int size = root.GetProperty("size").GetInt32();
            int[] start = root.GetProperty("start").EnumerateArray().Select(item => item.GetInt32()).ToArray();
            int[] goal = root.GetProperty("goal").EnumerateArray().Select(item => item.GetInt32()).ToArray();
            int[][] blocked = root.GetProperty("blocked").EnumerateArray()
                .Select(cell => cell.EnumerateArray().Select(item => item.GetInt32()).ToArray())
                .ToArray();
            Check(!canonical.SequenceEqual(alternative, StringComparer.Ordinal),
                "Different-payload race used identical command lists.");
            Check(PuzzlePathIsValid(size, start, goal, blocked, canonical),
                "Canonical path is invalid against the persisted puzzle snapshot.");
            Check(PuzzlePathIsValid(size, start, goal, blocked, alternative),
                "Alternative path is invalid against the persisted puzzle snapshot.");
        }

        private static bool PuzzlePathIsValid(
            int size,
            IReadOnlyList<int> start,
            IReadOnlyList<int> goal,
            IEnumerable<int[]> blocked,
            IReadOnlyList<string> commands)
        {
            if (size <= 0 || start.Count != 2 || goal.Count != 2 || commands.Count < 1 || commands.Count > 12)
                return false;
            var blockedKeys = new HashSet<int>(blocked.Select(cell => cell[0] * size + cell[1]));
            int x = start[0];
            int y = start[1];
            foreach (string command in commands)
            {
                switch (command)
                {
                    case "U": y--; break;
                    case "R": x++; break;
                    case "D": y++; break;
                    case "L": x--; break;
                    default: return false;
                }
                if (x < 0 || x >= size || y < 0 || y >= size || blockedKeys.Contains(x * size + y))
                    return false;
            }
            return x == goal[0] && y == goal[1];
        }

        private static async Task<QuotaRaceSetup> PrepareLastQuotaRaceAsync(
            NpgsqlDataSource dataSource,
            Guid targetProfileId,
            Guid targetHeroTicketId,
            Guid sourceProfileId,
            Guid sourcePuzzleTicketId,
            Guid clonedTicketId)
        {
            const string sourceSql =
                "SELECT day_key::text, (rules_json #>> '{puzzles,daily_limit}')::integer " +
                "FROM dvoroviki_receipt.tickets WHERE ticket_id = @ticket_id AND profile_id = @profile_id";
            string dayKey;
            int dailyLimit;
            await using (NpgsqlCommand sourceCommand = dataSource.CreateCommand(sourceSql))
            {
                sourceCommand.Parameters.Add(new NpgsqlParameter<Guid>("ticket_id", targetHeroTicketId));
                sourceCommand.Parameters.Add(new NpgsqlParameter<Guid>("profile_id", targetProfileId));
                await using NpgsqlDataReader reader = await sourceCommand.ExecuteReaderAsync(CancellationToken.None)
                    .ConfigureAwait(false);
                Check(await reader.ReadAsync(CancellationToken.None).ConfigureAwait(false),
                    "Last-quota target ticket is missing.");
                dayKey = reader.GetString(0);
                dailyLimit = reader.GetInt32(1);
                Check(!await reader.ReadAsync(CancellationToken.None).ConfigureAwait(false),
                    "Last-quota target ticket is ambiguous.");
            }
            Check(dailyLimit > 1, "Last-quota fixture daily limit must be greater than one.");

            const string cloneSql =
                "INSERT INTO dvoroviki_receipt.tickets (" +
                "ticket_id, profile_id, kind, content_id, content_version, balance_version, day_key, " +
                "issued_at, expires_at, hero_ids, active_hero_index, rules_json, puzzle_json, completed_event_id) " +
                "SELECT @cloned_ticket_id, @target_profile_id, source.kind, source.content_id, " +
                "source.content_version, source.balance_version, target.day_key, target.issued_at, target.expires_at, " +
                "target.hero_ids, target.active_hero_index, source.rules_json, source.puzzle_json, NULL " +
                "FROM dvoroviki_receipt.tickets AS source " +
                "CROSS JOIN dvoroviki_receipt.tickets AS target " +
                "WHERE source.ticket_id = @source_ticket_id AND source.profile_id = @source_profile_id " +
                "AND target.ticket_id = @target_ticket_id AND target.profile_id = @target_profile_id";
            await using (NpgsqlCommand clone = dataSource.CreateCommand(cloneSql))
            {
                clone.Parameters.Add(new NpgsqlParameter<Guid>("cloned_ticket_id", clonedTicketId));
                clone.Parameters.Add(new NpgsqlParameter<Guid>("target_profile_id", targetProfileId));
                clone.Parameters.Add(new NpgsqlParameter<Guid>("source_ticket_id", sourcePuzzleTicketId));
                clone.Parameters.Add(new NpgsqlParameter<Guid>("source_profile_id", sourceProfileId));
                clone.Parameters.Add(new NpgsqlParameter<Guid>("target_ticket_id", targetHeroTicketId));
                Equal(1, await clone.ExecuteNonQueryAsync(CancellationToken.None).ConfigureAwait(false),
                    "last-quota cloned ticket rows");
            }

            const string quotaSql =
                "UPDATE dvoroviki_receipt.profiles " +
                "SET state_json = jsonb_set(state_json, '{rewarded_puzzles_by_day}', " +
                "jsonb_build_object(@day_key, @rewarded_count), true) " +
                "WHERE profile_id = @profile_id AND revision = @revision";
            await using (NpgsqlCommand quota = dataSource.CreateCommand(quotaSql))
            {
                quota.Parameters.Add(new NpgsqlParameter<string>("day_key", dayKey));
                quota.Parameters.Add(new NpgsqlParameter<int>("rewarded_count", dailyLimit - 1));
                quota.Parameters.Add(new NpgsqlParameter<Guid>("profile_id", targetProfileId));
                quota.Parameters.Add(new NpgsqlParameter<long>("revision", 1L));
                Equal(1, await quota.ExecuteNonQueryAsync(CancellationToken.None).ConfigureAwait(false),
                    "last-quota seeded profile rows");
            }
            return new QuotaRaceSetup(dayKey, dailyLimit);
        }

        private static async Task<ProfileDatabaseSnapshot> ReadProfileDatabaseSnapshotAsync(
            NpgsqlDataSource dataSource,
            Guid profileId)
        {
            long revision;
            long wallet;
            HeroDatabaseRow[] heroes;
            string[] solved;
            Dictionary<string, int> quota;
            await using (NpgsqlCommand profile = dataSource.CreateCommand(
                "SELECT revision, state_json::text FROM dvoroviki_receipt.profiles WHERE profile_id = @profile_id"))
            {
                profile.Parameters.Add(new NpgsqlParameter<Guid>("profile_id", profileId));
                await using NpgsqlDataReader reader = await profile.ExecuteReaderAsync(CancellationToken.None)
                    .ConfigureAwait(false);
                Check(await reader.ReadAsync(CancellationToken.None).ConfigureAwait(false),
                    "Concurrency profile snapshot returned no row.");
                revision = reader.GetInt64(0);
                using JsonDocument document = JsonDocument.Parse(reader.GetString(1));
                JsonElement root = document.RootElement;
                wallet = root.GetProperty("wallet_sparks").GetInt64();
                heroes = root.GetProperty("heroes").EnumerateArray()
                    .Select(item => new HeroDatabaseRow(
                        item.GetProperty("hero_id").GetGuid(),
                        item.GetProperty("total_xp").GetInt64()))
                    .ToArray();
                solved = root.GetProperty("solved_puzzle_ids").EnumerateArray()
                    .Select(item => item.GetString() ?? throw new InvalidOperationException("Solved id is null."))
                    .ToArray();
                quota = root.GetProperty("rewarded_puzzles_by_day").EnumerateObject()
                    .ToDictionary(item => item.Name, item => item.Value.GetInt32(), StringComparer.Ordinal);
                Check(!await reader.ReadAsync(CancellationToken.None).ConfigureAwait(false),
                    "Concurrency profile snapshot returned more than one row.");
            }

            var tickets = new List<TicketDatabaseRow>();
            await using (NpgsqlCommand command = dataSource.CreateCommand(
                "SELECT ticket_id, content_id, day_key::text, completed_event_id, " +
                "completed_event_id IS NULL AND expires_at > CURRENT_TIMESTAMP " +
                "FROM dvoroviki_receipt.tickets WHERE profile_id = @profile_id ORDER BY ticket_id"))
            {
                command.Parameters.Add(new NpgsqlParameter<Guid>("profile_id", profileId));
                await using NpgsqlDataReader reader = await command.ExecuteReaderAsync(CancellationToken.None)
                    .ConfigureAwait(false);
                while (await reader.ReadAsync(CancellationToken.None).ConfigureAwait(false))
                    tickets.Add(new TicketDatabaseRow(
                        reader.GetGuid(0),
                        reader.GetString(1),
                        reader.GetString(2),
                        reader.IsDBNull(3) ? (Guid?)null : reader.GetGuid(3),
                        reader.GetBoolean(4)));
            }

            var receipts = new List<ReceiptDatabaseRow>();
            await using (NpgsqlCommand command = dataSource.CreateCommand(
                "SELECT receipt_id, ticket_id, event_id, payload_hash, " +
                "(receipt_json ->> 'xp_delta')::bigint, " +
                "(receipt_json ->> 'sparks_delta')::bigint, state_revision " +
                "FROM dvoroviki_receipt.receipts WHERE profile_id = @profile_id " +
                "ORDER BY event_id, receipt_id"))
            {
                command.Parameters.Add(new NpgsqlParameter<Guid>("profile_id", profileId));
                await using NpgsqlDataReader reader = await command.ExecuteReaderAsync(CancellationToken.None)
                    .ConfigureAwait(false);
                while (await reader.ReadAsync(CancellationToken.None).ConfigureAwait(false))
                    receipts.Add(new ReceiptDatabaseRow(
                        reader.GetGuid(0),
                        reader.GetGuid(1),
                        reader.GetGuid(2),
                        reader.GetString(3),
                        reader.GetInt64(4),
                        reader.GetInt64(5),
                        reader.GetInt64(6)));
            }

            var outbox = new List<Guid>();
            await using (NpgsqlCommand command = dataSource.CreateCommand(
                "SELECT receipt_id FROM dvoroviki_receipt.outbox WHERE profile_id = @profile_id ORDER BY receipt_id"))
            {
                command.Parameters.Add(new NpgsqlParameter<Guid>("profile_id", profileId));
                await using NpgsqlDataReader reader = await command.ExecuteReaderAsync(CancellationToken.None)
                    .ConfigureAwait(false);
                while (await reader.ReadAsync(CancellationToken.None).ConfigureAwait(false))
                    outbox.Add(reader.GetGuid(0));
            }

            return new ProfileDatabaseSnapshot(
                profileId, revision, wallet, heroes, solved, quota, tickets.ToArray(), receipts.ToArray(),
                outbox.ToArray());
        }

        private static void AssertSingleRewardedProfileA(
            ProfileDatabaseSnapshot snapshot,
            Guid ticketId,
            Guid eventId,
            Guid receiptId,
            string puzzleId,
            string context)
        {
            AssertIndependentRewardedProfile(snapshot, ticketId, eventId, receiptId, puzzleId,
                new Dictionary<Guid, long>
                {
                    [ProfileAHero1] = 32L,
                    [ProfileAHero2] = 8L
                }, context);
        }

        private static void AssertIndependentRewardedProfile(
            ProfileDatabaseSnapshot snapshot,
            Guid ticketId,
            Guid eventId,
            Guid receiptId,
            string puzzleId,
            IReadOnlyDictionary<Guid, long> heroXp,
            string context)
        {
            Equal(2L, snapshot.Revision, context + " profile revision");
            Equal(3L, snapshot.WalletSparks, context + " wallet");
            foreach (KeyValuePair<Guid, long> hero in heroXp)
                AssertHeroXp(snapshot, hero.Key, hero.Value, context + " hero");
            EqualStringSet(new[] { puzzleId }, snapshot.SolvedPuzzleIds, context + " solved puzzles");
            Equal(1, snapshot.Tickets.Length, context + " ticket rows");
            TicketDatabaseRow ticket = snapshot.Tickets[0];
            Equal(ticketId, ticket.TicketId, context + " ticket id");
            Equal(puzzleId, ticket.ContentId, context + " ticket puzzle");
            Equal(eventId, ticket.CompletedEventId, context + " ticket completion event");
            Check(!ticket.IsActive, context + " completed ticket remained active.");
            Equal(1, snapshot.RewardedPuzzlesByDay.Count, context + " quota day count");
            Equal(1, snapshot.RewardedPuzzlesByDay[ticket.DayKey], context + " rewarded quota");
            Equal(1, snapshot.Receipts.Length, context + " receipt rows");
            ReceiptDatabaseRow receipt = snapshot.Receipts[0];
            Equal(receiptId, receipt.ReceiptId, context + " receipt id");
            Equal(ticketId, receipt.TicketId, context + " receipt ticket id");
            Equal(eventId, receipt.EventId, context + " receipt event id");
            Equal(40L, receipt.XpDelta, context + " receipt xp");
            Equal(3L, receipt.SparksDelta, context + " receipt sparks");
            Equal(2L, receipt.StateRevision, context + " receipt revision");
            AssertPayloadHash(receipt.PayloadHash);
            EqualGuidSet(new[] { receiptId }, snapshot.OutboxReceiptIds, context + " outbox ids");
        }

        private static void AssertTicketCompletion(
            ProfileDatabaseSnapshot snapshot,
            Guid ticketId,
            Guid eventId,
            string context)
        {
            TicketDatabaseRow ticket = snapshot.Tickets.Single(item => item.TicketId == ticketId);
            Equal(eventId, ticket.CompletedEventId, context + " completed event");
            Check(!ticket.IsActive, context + " remained active.");
            ReceiptDatabaseRow receipt = snapshot.Receipts.Single(item => item.TicketId == ticketId);
            Equal(eventId, receipt.EventId, context + " receipt event");
        }

        private static void AssertHeroXp(
            ProfileDatabaseSnapshot snapshot,
            Guid heroId,
            long expectedXp,
            string context)
        {
            HeroDatabaseRow hero = snapshot.Heroes.Single(item => item.HeroId == heroId);
            Equal(expectedXp, hero.TotalXp, context + " total_xp");
        }

        private static void AssertPayloadHash(string value)
        {
            Equal(64, value.Length, "payload hash length");
            Check(value.All(character =>
                    (character >= '0' && character <= '9') || (character >= 'a' && character <= 'f')),
                "Payload hash is not lowercase hexadecimal.");
        }

        private static Guid RequireSingleReceiptId(IEnumerable<TaggedHttpResult> results, string context)
        {
            Guid[] ids = results.Select(item => ResponseGuid(item.Response, "receipt_id"))
                .Distinct().ToArray();
            Equal(1, ids.Length, context);
            return ids[0];
        }

        private static Guid ResponseGuid(HttpFixtureResult response, string property) =>
            PersistenceValue<Guid>(PersistenceObject(response)[property], property);

        private static long ResponseInt64(HttpFixtureResult response, string property) =>
            PersistenceValue<long>(PersistenceObject(response)[property], property);

        private static string ResponseString(HttpFixtureResult response, string property) =>
            PersistenceValue<string>(PersistenceObject(response)[property], property);

        private static void ConcurrencyStatus(HttpStatusCode expected, HttpFixtureResult actual, string context)
        {
            if (actual.StatusCode != expected)
                throw new InvalidOperationException(context + ": expected " + expected + ", got " +
                    actual.StatusCode + " body=" + actual.Body);
        }

        private static async Task<T> ConcurrencyScalarAsync<T>(
            NpgsqlDataSource dataSource,
            string sql,
            params NpgsqlParameter[] parameters)
        {
            await using NpgsqlCommand command = dataSource.CreateCommand(sql);
            foreach (NpgsqlParameter parameter in parameters) command.Parameters.Add(parameter);
            object? value = await command.ExecuteScalarAsync(CancellationToken.None).ConfigureAwait(false);
            if (value == null || value is DBNull)
                throw new InvalidOperationException("Concurrency scalar query returned no value.");
            return (T)value;
        }

        private static void EqualGuidSet(IEnumerable<Guid> expected, IEnumerable<Guid> actual, string context)
        {
            Guid[] expectedArray = expected.ToArray();
            Guid[] actualArray = actual.ToArray();
            var expectedSet = new HashSet<Guid>(expectedArray);
            var actualSet = new HashSet<Guid>(actualArray);
            if (expectedArray.Length != actualArray.Length ||
                expectedSet.Count != expectedArray.Length ||
                actualSet.Count != actualArray.Length ||
                !expectedSet.SetEquals(actualSet))
                throw new InvalidOperationException(context + ": GUID sets differ.");
        }

        private static void EqualStringSet(IEnumerable<string> expected, IEnumerable<string> actual, string context)
        {
            string[] expectedArray = expected.ToArray();
            string[] actualArray = actual.ToArray();
            var expectedSet = new HashSet<string>(expectedArray, StringComparer.Ordinal);
            var actualSet = new HashSet<string>(actualArray, StringComparer.Ordinal);
            if (expectedArray.Length != actualArray.Length ||
                expectedSet.Count != expectedArray.Length ||
                actualSet.Count != actualArray.Length ||
                !expectedSet.SetEquals(actualSet))
                throw new InvalidOperationException(context + ": string sets differ.");
        }

        private static Guid ConcurrencyGuid(int value) =>
            Guid.Parse($"00000000-0000-4000-8000-{value:000000000000}");

        private static void WriteConcurrencyResult(PostgresTestCluster cluster, object value) =>
            WriteConcurrencyEvidence(Path.Combine(cluster.RunDirectory, "concurrency-result.json"), value);

        private static void WriteConcurrencyEvidence(string path, object value)
        {
            using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            JsonSerializer.Serialize(stream, value, new JsonSerializerOptions { WriteIndented = true });
        }

        private sealed class ConcurrencyRunnerContext
        {
            internal ConcurrencyRunnerContext(string serverRoot, string postgresBin, string runRoot)
            {
                ServerRoot = serverRoot;
                PostgresBin = postgresBin;
                RunRoot = runRoot;
            }

            internal string ServerRoot { get; }
            internal string PostgresBin { get; }
            internal string RunRoot { get; }
        }

        private sealed class TaggedHttpResult
        {
            internal TaggedHttpResult(int processId, Uri baseAddress, string tag, HttpFixtureResult response)
            {
                ProcessId = processId;
                BaseAddress = baseAddress;
                Tag = tag;
                Response = response;
            }

            internal int ProcessId { get; }
            internal Uri BaseAddress { get; }
            internal string Tag { get; }
            internal HttpFixtureResult Response { get; }
        }

        private sealed class QuotaRaceSetup
        {
            internal QuotaRaceSetup(string dayKey, int dailyLimit)
            {
                DayKey = dayKey;
                DailyLimit = dailyLimit;
            }

            internal string DayKey { get; }
            internal int DailyLimit { get; }
        }

        private sealed class ProfileDatabaseSnapshot
        {
            internal ProfileDatabaseSnapshot(
                Guid profileId,
                long revision,
                long walletSparks,
                HeroDatabaseRow[] heroes,
                string[] solvedPuzzleIds,
                Dictionary<string, int> rewardedPuzzlesByDay,
                TicketDatabaseRow[] tickets,
                ReceiptDatabaseRow[] receipts,
                Guid[] outboxReceiptIds)
            {
                ProfileId = profileId;
                Revision = revision;
                WalletSparks = walletSparks;
                Heroes = heroes;
                SolvedPuzzleIds = solvedPuzzleIds;
                RewardedPuzzlesByDay = rewardedPuzzlesByDay;
                Tickets = tickets;
                Receipts = receipts;
                OutboxReceiptIds = outboxReceiptIds;
            }

            internal Guid ProfileId { get; }
            internal long Revision { get; }
            internal long WalletSparks { get; }
            internal HeroDatabaseRow[] Heroes { get; }
            internal string[] SolvedPuzzleIds { get; }
            internal Dictionary<string, int> RewardedPuzzlesByDay { get; }
            internal TicketDatabaseRow[] Tickets { get; }
            internal ReceiptDatabaseRow[] Receipts { get; }
            internal Guid[] OutboxReceiptIds { get; }
        }

        private sealed class HeroDatabaseRow
        {
            internal HeroDatabaseRow(Guid heroId, long totalXp)
            {
                HeroId = heroId;
                TotalXp = totalXp;
            }

            internal Guid HeroId { get; }
            internal long TotalXp { get; }
        }

        private sealed class TicketDatabaseRow
        {
            internal TicketDatabaseRow(
                Guid ticketId,
                string contentId,
                string dayKey,
                Guid? completedEventId,
                bool isActive)
            {
                TicketId = ticketId;
                ContentId = contentId;
                DayKey = dayKey;
                CompletedEventId = completedEventId;
                IsActive = isActive;
            }

            internal Guid TicketId { get; }
            internal string ContentId { get; }
            internal string DayKey { get; }
            internal Guid? CompletedEventId { get; }
            internal bool IsActive { get; }
        }

        private sealed class ReceiptDatabaseRow
        {
            internal ReceiptDatabaseRow(
                Guid receiptId,
                Guid ticketId,
                Guid eventId,
                string payloadHash,
                long xpDelta,
                long sparksDelta,
                long stateRevision)
            {
                ReceiptId = receiptId;
                TicketId = ticketId;
                EventId = eventId;
                PayloadHash = payloadHash;
                XpDelta = xpDelta;
                SparksDelta = sparksDelta;
                StateRevision = stateRevision;
            }

            internal Guid ReceiptId { get; }
            internal Guid TicketId { get; }
            internal Guid EventId { get; }
            internal string PayloadHash { get; }
            internal long XpDelta { get; }
            internal long SparksDelta { get; }
            internal long StateRevision { get; }
        }
    }
}
