using System;
using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Dvoroviki.ReceiptPrototype;
using Npgsql;

namespace Dvoroviki.ReceiptPrototype.PostgresChecks
{
    internal static partial class Program
    {
        // Nested in an existing owned persistence cluster: no extra PostgreSQL lifecycle or runner-count drift.
        private static async Task RunActivityPersistenceScenario(PostgresTestCluster cluster, string content)
        {
            Guid profile = SyntheticProfiles.ProfileB;
            Guid device = TestGuid(4700);
            Guid eventId = TestGuid(4701);
            Guid segmentId = TestGuid(4702);
            Guid leaseId;
            Guid receiptId;
            string finishBody;
            await using (HttpFixtureClient first = await HttpFixtureClient.StartAsync(cluster, content))
            {
                HttpFixtureResult started = await first.ActivityStartAsync(profile, profile, device, 1);
                PersistenceStatus(HttpStatusCode.Created, started, "activity lease before restart");
                JsonObject lease = PersistenceObject(started);
                leaseId = PersistenceValue<Guid>(lease["lease_id"], "activity lease id");
                Equal(1, (lease["bound_hero_ids"] as JsonArray)?.Count ?? -1,
                    "profile B binds exactly its one hero");
            }

            // Owned disposable fixture only: stable prior UTC noon avoids a midnight race
            // while exercising the 72-hour offline delivery window without waiting 100 seconds.
            DateTimeOffset start = new DateTimeOffset(
                DateTime.UtcNow.Date.AddDays(-1).AddHours(12), TimeSpan.Zero);
            DateTimeOffset end = start.AddMinutes(2);
            await using (NpgsqlDataSource dataSource = cluster.CreateDataSource())
            {
                await PersistenceExecuteAsync(dataSource,
                    "UPDATE dvoroviki_receipt.activity_leases " +
                    "SET issued_at=@issued_at,expires_at=@expires_at WHERE lease_id=@lease_id",
                    new NpgsqlParameter<DateTimeOffset>("issued_at", start.AddMinutes(-1)),
                    new NpgsqlParameter<DateTimeOffset>("expires_at", start.AddHours(23).AddMinutes(59)),
                    new NpgsqlParameter<Guid>("lease_id", leaseId));
            }
            finishBody = ActivityFinishJson(eventId, profile, device,
                ActivitySegment(segmentId, start, end, 100, 600));
            await using (HttpFixtureClient first = await HttpFixtureClient.StartAsync(cluster, content))
            {
                HttpFixtureResult completed = await first.ActivityFinishAsync(profile, leaseId, finishBody);
                PersistenceStatus(HttpStatusCode.OK, completed, "activity completion before restart");
                JsonObject receipt = PersistenceObject(completed);
                receiptId = PersistenceValue<Guid>(receipt["receipt_id"], "activity receipt id");
                Equal("accepted", PersistenceValue<string>(receipt["status"], "activity status"),
                    "activity accepted");
                Equal(50L, PersistenceValue<long>(receipt["xp_delta"], "activity XP"), "500-step XP");
                Equal(5L, PersistenceValue<long>(receipt["sparks_delta"], "activity sparks"),
                    "500-step sparks");
                Equal(500L, PersistenceValue<long>(receipt["accepted_steps_today"], "day steps"),
                    "accepted steps persisted");
                Console.WriteLine("PASS activity PG validation: aligned 120s retains 50XP/5sparks");
            }

            await using (HttpFixtureClient second = await HttpFixtureClient.StartAsync(cluster, content))
            {
                HttpFixtureResult replay = await second.ActivityFinishAsync(profile, leaseId, finishBody);
                PersistenceStatus(HttpStatusCode.OK, replay, "activity replay after process restart");
                Equal(receiptId, PersistenceValue<Guid>(PersistenceObject(replay)["receipt_id"],
                    "replayed receipt id"), "immutable activity receipt");
                string changed = ActivityFinishJson(eventId, profile, device,
                    ActivitySegment(TestGuid(4703), start, end, 100, 600));
                HttpFixtureResult conflict = await second.ActivityFinishAsync(profile, leaseId, changed);
                PersistenceStatus(HttpStatusCode.Conflict, conflict, "changed payload after restart");
                Equal("duplicate_payload", PersistenceValue<string>(PersistenceObject(conflict)["code"],
                    "payload conflict"), "activity payload conflict");
                JsonObject state = PersistenceObject(await second.GetStateAsync(profile));
                Equal(2L, PersistenceValue<long>(state["revision"], "activity revision"),
                    "activity profile revision");
                Equal(5L, PersistenceValue<long>(state["wallet_sparks"], "activity wallet"),
                    "activity wallet persisted");
                Equal(1, PersistenceValue<int>(state["outbox_count"], "activity outbox"),
                    "activity outbox exactly once");

                await using (NpgsqlDataSource dataSource = cluster.CreateDataSource())
                {
                    Equal(1L, await PersistenceScalarAsync<long>(dataSource,
                        "SELECT count(*) FROM dvoroviki_receipt.activity_receipts"),
                        "one activity receipt row");
                    Equal(1L, await PersistenceScalarAsync<long>(dataSource,
                        "SELECT count(*) FROM dvoroviki_receipt.activity_outbox"),
                        "one activity outbox row");
                    Equal(1L, await PersistenceScalarAsync<long>(dataSource,
                        "SELECT count(*) FROM dvoroviki_receipt.receipts"),
                        "old puzzle receipt preserved");
                    Equal(1L, await PersistenceScalarAsync<long>(dataSource,
                        "SELECT count(*) FROM dvoroviki_receipt.outbox"),
                        "old puzzle outbox preserved");
                    Equal("500", await PersistenceScalarAsync<string>(dataSource,
                        "SELECT activity_json -> 'days' ->> @day_key " +
                        "FROM dvoroviki_receipt.profiles WHERE profile_id=@profile_id",
                        new NpgsqlParameter<string>("day_key", start.UtcDateTime.ToString("yyyy-MM-dd")),
                        new NpgsqlParameter<Guid>("profile_id", profile)),
                        "accepted day state persisted");
                }

                HttpFixtureResult driftStarted = await second.ActivityStartAsync(
                    profile, profile, device, 2);
                PersistenceStatus(HttpStatusCode.Created, driftStarted, "drift lease");
                Guid driftLease = PersistenceValue<Guid>(PersistenceObject(driftStarted)["lease_id"],
                    "drift lease id");
                DateTimeOffset driftStart = start.AddMinutes(20);
                DateTimeOffset driftEnd = driftStart.AddMinutes(10);
                await using (NpgsqlDataSource dataSource = cluster.CreateDataSource())
                {
                    await PersistenceExecuteAsync(dataSource,
                        "UPDATE dvoroviki_receipt.activity_leases " +
                        "SET issued_at=@issued_at,expires_at=@expires_at WHERE lease_id=@lease_id",
                        new NpgsqlParameter<DateTimeOffset>("issued_at", driftStart.AddMinutes(-1)),
                        new NpgsqlParameter<DateTimeOffset>("expires_at", driftStart.AddHours(23)),
                        new NpgsqlParameter<Guid>("lease_id", driftLease));
                }
                Guid driftEvent = TestGuid(4710);
                JsonNode driftSegment = ActivitySegment(TestGuid(4711), driftStart, driftEnd,
                    100, 600, observedSeconds: 120);
                JsonArray driftPoints = (JsonArray)(driftSegment["checkpoints"]
                    ?? throw new InvalidOperationException("Drift checkpoints missing."));
                Equal(600_000L,
                    PersistenceValue<long>(driftPoints[1]?["observed_utc_ms"], "drift UTC end") -
                    PersistenceValue<long>(driftPoints[0]?["observed_utc_ms"], "drift UTC start"),
                    "drift fixture UTC delta");
                Equal(120_000_000_000L,
                    PersistenceValue<long>(driftPoints[1]?["observed_elapsed_nanos"], "drift elapsed end") -
                    PersistenceValue<long>(driftPoints[0]?["observed_elapsed_nanos"], "drift elapsed start"),
                    "drift fixture observed elapsed delta");
                string driftBody = ActivityFinishJson(driftEvent, profile, device, driftSegment);
                HttpFixtureResult driftResult = await second.ActivityFinishAsync(
                    profile, driftLease, driftBody);
                PersistenceStatus(HttpStatusCode.OK, driftResult, "clock drift pending");
                JsonObject driftReceipt = PersistenceObject(driftResult);
                AssertActivityPending(driftReceipt, "utc_clock_changed", 500L, 500L);
                Guid driftReceiptId = PersistenceValue<Guid>(driftReceipt["receipt_id"],
                    "drift receipt id");
                await using (HttpFixtureClient driftReplay = await HttpFixtureClient.StartAsync(cluster, content))
                {
                    HttpFixtureResult driftReplayResult = await driftReplay.ActivityFinishAsync(
                        profile, driftLease, driftBody);
                    PersistenceStatus(HttpStatusCode.OK, driftReplayResult, "clock drift replay");
                    Equal(driftReceiptId,
                        PersistenceValue<Guid>(PersistenceObject(driftReplayResult)["receipt_id"],
                            "drift replay receipt id"),
                        "clock drift replay is immutable");
                }
                await AssertActivityStateAndRows(cluster, second, profile, start, 3L, 2);
                Console.WriteLine("PASS activity PG validation: UTC600s/elapsed120s pending0, replay one receipt/outbox");

                HttpFixtureResult gapStarted = await second.ActivityStartAsync(
                    profile, profile, device, 3);
                PersistenceStatus(HttpStatusCode.Created, gapStarted, "MissingBaseline lease");
                Guid gapLease = PersistenceValue<Guid>(PersistenceObject(gapStarted)["lease_id"],
                    "MissingBaseline lease id");
                Guid gapEvent = TestGuid(4712);
                JsonNode gapSegment = ActivityMissingBaselineSegment(TestGuid(4713));
                JsonObject wrongPhase = (JsonObject)gapSegment.DeepClone();
                wrongPhase["phase"] = "Completed";
                AssertActivityMalformed(await second.ActivityFinishAsync(profile, gapLease,
                    ActivityFinishJson(gapEvent, profile, device, wrongPhase)),
                    "empty boot Completed");
                JsonObject wrongCount = (JsonObject)gapSegment.DeepClone();
                wrongCount["measured_steps"] = 1;
                AssertActivityMalformed(await second.ActivityFinishAsync(profile, gapLease,
                    ActivityFinishJson(gapEvent, profile, device, wrongCount)),
                    "empty boot nonzero count");
                JsonObject wrongTime = (JsonObject)gapSegment.DeepClone();
                wrongTime["end_utc_ms"] = 0;
                AssertActivityMalformed(await second.ActivityFinishAsync(profile, gapLease,
                    ActivityFinishJson(gapEvent, profile, device, wrongTime)),
                    "empty boot fabricated UTC");
                string gapBody = ActivityFinishJson(gapEvent, profile, device, gapSegment);
                HttpFixtureResult gapResult = await second.ActivityFinishAsync(profile, gapLease, gapBody);
                PersistenceStatus(HttpStatusCode.OK, gapResult, "actual MissingBaseline pending");
                JsonObject gapReceipt = PersistenceObject(gapResult);
                // No observed UTC: the receipt uses today's lease day, while the prior
                // accepted 500 steps remain stored under yesterday's day key.
                AssertActivityPending(gapReceipt, "missing_baseline", 0L, 500L);
                Guid gapReceiptId = PersistenceValue<Guid>(gapReceipt["receipt_id"],
                    "MissingBaseline receipt id");
                HttpFixtureResult gapReplay = await second.ActivityFinishAsync(profile, gapLease, gapBody);
                PersistenceStatus(HttpStatusCode.OK, gapReplay, "MissingBaseline replay");
                Equal(gapReceiptId,
                    PersistenceValue<Guid>(PersistenceObject(gapReplay)["receipt_id"],
                        "MissingBaseline replay receipt id"),
                    "MissingBaseline replay is immutable");
                await AssertActivityStateAndRows(cluster, second, profile, start, 4L, 3);
                Console.WriteLine("PASS activity PG validation: exact MissingBaseline pending0/replay1; malformed rejected");

                Guid raceDevice = TestGuid(4704);
                await using HttpFixtureClient third = await HttpFixtureClient.StartAsync(cluster, content);
                Task<HttpFixtureResult> raceA = second.ActivityStartAsync(
                    SyntheticProfiles.ProfileA, SyntheticProfiles.ProfileA, raceDevice, 2);
                Task<HttpFixtureResult> raceB = third.ActivityStartAsync(profile, profile, raceDevice, 4);
                HttpFixtureResult[] raced = await Task.WhenAll(raceA, raceB);
                int winners = 0;
                foreach (HttpFixtureResult candidate in raced)
                {
                    if (candidate.StatusCode == HttpStatusCode.Created) winners++;
                    else
                    {
                        PersistenceStatus(HttpStatusCode.Conflict, candidate,
                            "cross-process device lease race loser");
                        Equal("active_lease", PersistenceValue<string>(
                            PersistenceObject(candidate)["code"], "active lease code"),
                            "device lease conflict");
                    }
                }
                Equal(1, winners, "one device lease across two processes/profiles");

                Guid overlapDevice = raced[1].StatusCode == HttpStatusCode.Created
                    ? raceDevice : TestGuid(4705);
                Guid secondLease;
                if (raced[1].StatusCode == HttpStatusCode.Created)
                    secondLease = PersistenceValue<Guid>(PersistenceObject(raced[1])["lease_id"],
                        "second lease from race");
                else
                {
                    HttpFixtureResult newLease = await second.ActivityStartAsync(
                        profile, profile, overlapDevice, 4);
                    PersistenceStatus(HttpStatusCode.Created, newLease, "second B activity lease");
                    secondLease = PersistenceValue<Guid>(PersistenceObject(newLease)["lease_id"],
                        "second B lease id");
                }
                HttpFixtureResult overlap = await second.ActivityFinishAsync(profile, secondLease,
                    ActivityFinishJson(TestGuid(4706), profile, overlapDevice,
                        ActivitySegment(TestGuid(4707), start, end, 100, 600)));
                PersistenceStatus(HttpStatusCode.Conflict, overlap, "new event overlap");
                Equal("overlap", PersistenceValue<string>(PersistenceObject(overlap)["code"],
                    "overlap code"), "new event id cannot repay interval");
            }
        }

        private static string ActivityFinishJson(Guid eventId, Guid profile,
            Guid device, JsonNode segment) => JsonSerializer.Serialize(new
            {
                schema_version = 1, event_id = eventId, profile_id = profile,
                device_id = device, segments = new[] { segment }
            });

        private static JsonNode ActivitySegment(Guid id, DateTimeOffset start,
            DateTimeOffset end, long startCounter, long endCounter, long? observedSeconds = null)
        {
            long first = start.ToUnixTimeMilliseconds();
            long last = end.ToUnixTimeMilliseconds();
            long seconds = observedSeconds ?? (long)(end - start).TotalSeconds;
            return JsonSerializer.SerializeToNode(new
            {
                segment_id = id, source = "android.step_counter",
                boot_id = "android-boot-count:7", phase = "Completed", gap_reason = "None",
                start_utc_ms = first, end_utc_ms = last,
                measured_steps = endCounter - startCounter, unattributed_steps = 0,
                checkpoints = new[]
                {
                    new { counter = startCounter, event_elapsed_nanos = 1_000_000_000L,
                        observed_elapsed_nanos = 2_000_000_000L, observed_utc_ms = first },
                    new { counter = endCounter, event_elapsed_nanos = (seconds + 1) * 1_000_000_000L,
                        observed_elapsed_nanos = (seconds + 2) * 1_000_000_000L,
                        observed_utc_ms = last }
                }
            }) ?? throw new InvalidOperationException("Synthetic activity segment is unavailable.");
        }

        private static JsonNode ActivityMissingBaselineSegment(Guid id) =>
            JsonSerializer.SerializeToNode(new
            {
                segment_id = id.ToString("N"), source = "android.step_counter",
                boot_id = "", phase = "Gap", gap_reason = "MissingBaseline",
                start_utc_ms = -1L, end_utc_ms = -1L,
                measured_steps = 0L, unattributed_steps = 0L,
                checkpoints = Array.Empty<object>()
            }) ?? throw new InvalidOperationException("MissingBaseline segment is unavailable.");

        private static void AssertActivityMalformed(HttpFixtureResult result, string context)
        {
            PersistenceStatus(HttpStatusCode.BadRequest, result, context);
            Equal("source_invalid", PersistenceValue<string>(PersistenceObject(result)["code"],
                context + " code"), context + " source rejection");
        }

        private static void AssertActivityPending(JsonObject receipt, string reason,
            long expectedDay, long expectedRegion)
        {
            Equal("pending_review", PersistenceValue<string>(receipt["status"], "pending status"),
                "pending review status");
            Equal(0L, PersistenceValue<long>(receipt["xp_delta"], "pending XP"), "pending XP");
            Equal(0L, PersistenceValue<long>(receipt["sparks_delta"], "pending sparks"),
                "pending sparks");
            Equal(0L, PersistenceValue<long>(receipt["expedition_delta"], "pending expedition"),
                "pending expedition progress");
            Equal(0L, PersistenceValue<long>(receipt["accepted_steps_delta"], "pending steps"),
                "pending accepted steps");
            Equal(expectedDay,
                PersistenceValue<long>(receipt["accepted_steps_today"], "pending daily steps"),
                "pending daily total unchanged");
            Equal(expectedRegion,
                PersistenceValue<long>(receipt["region_progress"], "pending region"),
                "pending region unchanged");
            JsonArray reasons = receipt["reasons"] as JsonArray
                ?? throw new InvalidOperationException("Pending reasons missing.");
            Equal(reason, PersistenceValue<string>(reasons[0], "pending reason"),
                "pending review reason");
        }

        private static async Task AssertActivityStateAndRows(PostgresTestCluster cluster,
            HttpFixtureClient client, Guid profile, DateTimeOffset day, long revision, int outbox)
        {
            JsonObject state = PersistenceObject(await client.GetStateAsync(profile));
            Equal(revision, PersistenceValue<long>(state["revision"], "pending revision"),
                "pending receipt advances revision");
            Equal(5L, PersistenceValue<long>(state["wallet_sparks"], "pending wallet"),
                "pending cannot grow wallet");
            JsonArray heroes = state["heroes"] as JsonArray
                ?? throw new InvalidOperationException("Pending heroes missing.");
            Equal(50L, PersistenceValue<long>(heroes[0]?["total_xp"], "pending hero XP"),
                "pending cannot grow hero XP");
            Equal(outbox, PersistenceValue<int>(state["outbox_count"], "pending outbox"),
                "exactly one new pending outbox");
            await using NpgsqlDataSource dataSource = cluster.CreateDataSource();
            Equal((long)outbox, await PersistenceScalarAsync<long>(dataSource,
                "SELECT count(*) FROM dvoroviki_receipt.activity_receipts"),
                "one activity receipt per committed event");
            Equal((long)outbox, await PersistenceScalarAsync<long>(dataSource,
                "SELECT count(*) FROM dvoroviki_receipt.activity_outbox"),
                "one activity outbox per committed event");
            Equal("500", await PersistenceScalarAsync<string>(dataSource,
                "SELECT activity_json -> 'days' ->> @day_key " +
                "FROM dvoroviki_receipt.profiles WHERE profile_id=@profile_id",
                new NpgsqlParameter<string>("day_key", day.UtcDateTime.ToString("yyyy-MM-dd")),
                new NpgsqlParameter<Guid>("profile_id", profile)),
                "pending daily state unchanged");
            Equal("500", await PersistenceScalarAsync<string>(dataSource,
                "SELECT activity_json -> 'regions' ->> 'region-fixture-01' " +
                "FROM dvoroviki_receipt.profiles WHERE profile_id=@profile_id",
                new NpgsqlParameter<Guid>("profile_id", profile)),
                "pending region state unchanged");
        }
    }
}
