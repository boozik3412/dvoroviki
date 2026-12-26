using System;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;

namespace Dvoroviki.ReceiptPrototype.Checks
{
    internal static partial class Program
    {
        private static readonly DateTimeOffset ActivityNoon =
            new DateTimeOffset(2026, 9, 12, 8, 0, 0, TimeSpan.Zero);

        private static async Task RunActivitySuite()
        {
            await ActivityCase("2x500 delta, bound squad, replay and one outbox", ActivityTwoEvents);
            await ActivityCase("concurrent profile/device start and foreign scope", ActivityStartConcurrency);
            await ActivityCase("gap, reboot and UTC boundary stay pending with zero reward", ActivityPendingCases);
            await ActivityCase("24-hour lease and 72-hour delivery", ActivityTimeLimits);
            await ActivityCase("new event id cannot repay overlapping interval", ActivityOverlap);
            await ActivityCase("daily 9000-step reward cap keeps accepted history", ActivityDailyCap);
            await ActivityCase("strict DTO and source validation cannot mint a receipt", ActivityValidation);
        }

        private static async Task ActivityCase(string name, Func<Task> body)
        {
            try { await body(); Console.WriteLine("PASS activity: " + name); }
            catch (Exception error)
            { throw new InvalidOperationException("activity " + name + ": " + error.Message, error); }
        }

        private static async Task ActivityTwoEvents()
        {
            await using HttpTestHost host = await HttpTestHost.Start(ActivityNoon);
            Guid device = HttpTestHost.Id(800);
            Guid lease1 = await StartLease(host, host.ProfileA, device, 1);
            host.Server.Control.SetCurrentVersions("content-fixture-next", "rules-fixture-next");
            host.Server.Control.SetUtcNow(ActivityNoon.AddMinutes(4));
            Guid event1 = HttpTestHost.Id(801);
            JsonNode first = Segment(HttpTestHost.Id(802), "android-boot-count:7",
                ActivityNoon.AddMinutes(1), 500, 120);
            HttpResult completed1 = await Finish(host, host.ProfileA, device, lease1, event1, first);
            Status(HttpStatusCode.OK, completed1, "first activity finish");
            JsonObject receipt1 = Object(completed1);
            Equal("accepted", Value<string>(receipt1["status"], "status"), "accepted status");
            Equal("balance-0.1.0", Value<string>(receipt1["balance_version"], "bound rules"),
                "rules bound before live version changed");
            Equal(50L, Value<long>(receipt1["xp_delta"], "first xp"), "first 500 xp");
            Equal(5L, Value<long>(receipt1["sparks_delta"], "first sparks"), "first sparks");
            Equal(500L, Value<long>(receipt1["accepted_steps_today"], "first steps"), "first daily steps");
            Equal(40L, Value<long>(Array(receipt1["hero_xp_deltas"], "heroes")[0]!["xp_delta"], "active share"),
                "bound active hero share");
            Equal(1, host.Server.Control.GetDiagnostics().OutboxCount, "one outbox after first event");

            Guid lease2 = await StartLease(host, host.ProfileA, device, 2);
            host.Server.Control.SetUtcNow(ActivityNoon.AddMinutes(8));
            Guid event2 = HttpTestHost.Id(803);
            JsonNode second = Segment(HttpTestHost.Id(804), "android-boot-count:7",
                ActivityNoon.AddMinutes(5), 500, 120, 700);
            host.Server.Control.ArmAfterCommitFault(event2);
            Error(HttpStatusCode.ServiceUnavailable, "after_commit_fault",
                await Finish(host, host.ProfileA, device, lease2, event2, second), "lost reply after commit");
            HttpResult retried = await Finish(host, host.ProfileA, device, lease2, event2, second);
            Status(HttpStatusCode.OK, retried, "same payload replay");
            JsonObject receipt2 = Object(retried);
            Equal(50L, Value<long>(receipt2["xp_delta"], "second xp"), "second 500 delta");
            Equal(1000L, Value<long>(receipt2["accepted_steps_today"], "daily steps"), "2x500=1000");
            Equal(1000L, Value<long>(receipt2["region_progress"], "region progress"), "region progress");
            Equal(2, host.Server.Control.GetDiagnostics().OutboxCount, "one outbox per committed event");
            Equal(3L, Value<long>(Object(await host.GetState(host.ProfileA, host.ProfileA))["revision"],
                "profile revision"), "two committed activity receipts");
            Error(HttpStatusCode.Conflict, "duplicate_payload",
                await Finish(host, host.ProfileA, device, lease2, event2,
                    Segment(HttpTestHost.Id(805), "android-boot-count:7",
                        ActivityNoon.AddMinutes(5), 500, 120, 700)), "changed payload replay");
            Equal(2, host.Server.Control.GetDiagnostics().OutboxCount, "conflict cannot add outbox");
        }

        private static async Task ActivityStartConcurrency()
        {
            await using HttpTestHost host = await HttpTestHost.Start(ActivityNoon);
            Guid device = HttpTestHost.Id(810);
            Error(HttpStatusCode.Conflict, "capability_unavailable",
                await Start(host, host.ProfileA, host.ProfileA, device, 1, "permission_required"),
                "denied capability");
            Task<HttpResult> left = Start(host, host.ProfileA, host.ProfileA, device, 1);
            Task<HttpResult> right = Start(host, host.ProfileA, host.ProfileA, device, 1);
            HttpResult[] results = await Task.WhenAll(left, right);
            int created = 0;
            int conflicted = 0;
            foreach (HttpResult result in results)
            {
                if (result.StatusCode == HttpStatusCode.Created) created++;
                else { Error(HttpStatusCode.Conflict, "active_lease", result, "racing start"); conflicted++; }
            }
            Equal(1, created, "one active lease winner");
            Equal(1, conflicted, "one active lease loser");
            Error(HttpStatusCode.Conflict, "active_lease",
                await Start(host, host.ProfileB, host.ProfileB, device, 1), "same device different profile");
            Guid otherDevice = HttpTestHost.Id(811);
            Guid leaseB = await StartLease(host, host.ProfileB, otherDevice, 1);
            host.Server.Control.SetUtcNow(ActivityNoon.AddMinutes(4));
            Error(HttpStatusCode.Forbidden, "forbidden",
                await Finish(host, host.ProfileA, otherDevice, leaseB, HttpTestHost.Id(812),
                    Segment(HttpTestHost.Id(813), "android-boot-count:7",
                        ActivityNoon.AddMinutes(1), 500, 120), host.ProfileB),
                "A cannot complete B's lease");
            Equal(0, host.Server.Control.GetDiagnostics().OutboxCount, "foreign finish has no outbox");
        }

        private static async Task ActivityPendingCases()
        {
            await PendingCase(ActivityNoon,
                Segment(HttpTestHost.Id(821), "android-boot-count:7",
                    ActivityNoon.AddMinutes(1), 500, 120, phase: "Gap", gap: "UnknownInterval",
                    unattributed: 4), "gap_unproven");
            await using (HttpTestHost host = await HttpTestHost.Start(ActivityNoon))
            {
                Guid device = HttpTestHost.Id(822);
                Guid lease = await StartLease(host, host.ProfileA, device, 1);
                host.Server.Control.SetUtcNow(ActivityNoon.AddMinutes(8));
                HttpResult result = await Finish(host, host.ProfileA, device, lease, HttpTestHost.Id(823),
                    Segment(HttpTestHost.Id(824), "android-boot-count:7",
                        ActivityNoon.AddMinutes(1), 500, 120),
                    Segment(HttpTestHost.Id(825), "android-boot-count:8",
                        ActivityNoon.AddMinutes(5), 100, 120, 10));
                AssertPending(result, "boot_changed");
            }
            DateTimeOffset boundary = new DateTimeOffset(2026, 9, 12, 23, 58, 0,
                TimeSpan.Zero);
            await PendingCase(boundary,
                Segment(HttpTestHost.Id(826), "android-boot-count:7",
                    boundary.AddMinutes(1), 500, 120), "utc_boundary_ambiguous");
            await PendingCase(ActivityNoon,
                Segment(HttpTestHost.Id(829), "android-boot-count:7",
                    ActivityNoon.AddMinutes(1), 500, 60), "rate_review");
            await ActivityClockDrift();
            await ActivityMissingBaseline();
        }

        private static async Task ActivityClockDrift()
        {
            await using (HttpTestHost host = await HttpTestHost.Start(ActivityNoon))
            {
                Guid device = HttpTestHost.Id(870);
                Guid lease = await StartLease(host, host.ProfileA, device, 1);
                host.Server.Control.SetUtcNow(ActivityNoon.AddMinutes(12));
                Guid eventId = HttpTestHost.Id(871);
                JsonObject drift = (JsonObject)Segment(HttpTestHost.Id(872),
                    "android-boot-count:7", ActivityNoon.AddMinutes(1), 500, 120);
                long endUtc = ActivityNoon.AddMinutes(11).ToUnixTimeMilliseconds();
                drift["end_utc_ms"] = endUtc;
                JsonArray points = (JsonArray)(drift["checkpoints"]
                    ?? throw new InvalidOperationException("Drift checkpoints missing."));
                ((JsonObject)(points[1] ?? throw new InvalidOperationException(
                    "Drift end checkpoint missing.")))["observed_utc_ms"] = endUtc;
                HttpResult pending = await Finish(host, host.ProfileA, device, lease, eventId, drift);
                AssertPending(pending, "utc_clock_changed");
                await AssertPendingUnchanged(host, pending);
                Guid receiptId = Value<Guid>(Object(pending)["receipt_id"], "drift receipt");
                HttpResult replay = await Finish(host, host.ProfileA, device, lease, eventId, drift);
                Status(HttpStatusCode.OK, replay, "clock drift replay");
                Equal(receiptId, Value<Guid>(Object(replay)["receipt_id"], "replay receipt"),
                    "clock drift receipt is immutable");
                Equal(1, host.Server.Control.GetDiagnostics().OutboxCount,
                    "clock drift replay keeps one outbox");
            }

            await using HttpTestHost aligned = await HttpTestHost.Start(ActivityNoon);
            Guid alignedDevice = HttpTestHost.Id(873);
            Guid alignedLease = await StartLease(aligned, aligned.ProfileA, alignedDevice, 1);
            aligned.Server.Control.SetUtcNow(ActivityNoon.AddMinutes(12));
            JsonObject positive = Object(await Finish(aligned, aligned.ProfileA, alignedDevice,
                alignedLease, HttpTestHost.Id(874), Segment(HttpTestHost.Id(875),
                    "android-boot-count:7", ActivityNoon.AddMinutes(1), 500, 120)));
            Equal("accepted", Value<string>(positive["status"], "aligned status"),
                "aligned interval remains accepted");
            Equal(50L, Value<long>(positive["xp_delta"], "aligned XP"),
                "aligned 500 steps retain 50 XP");
            Equal(5L, Value<long>(positive["sparks_delta"], "aligned sparks"),
                "aligned 500 steps retain 5 sparks");
            Console.WriteLine("PASS activity validation: UTC600s/elapsed120s drift pending0; aligned120s positive50XP/5sparks");
        }

        private static async Task ActivityMissingBaseline()
        {
            await using HttpTestHost host = await HttpTestHost.Start(ActivityNoon);
            Guid device = HttpTestHost.Id(880);
            Guid lease = await StartLease(host, host.ProfileA, device, 1);
            Guid eventId = HttpTestHost.Id(881);
            JsonNode exact = MissingBaselineSegment(HttpTestHost.Id(882));
            JsonObject wrongPhase = (JsonObject)exact.DeepClone();
            wrongPhase["phase"] = "Completed";
            Error(HttpStatusCode.BadRequest, "source_invalid",
                await Finish(host, host.ProfileA, device, lease, eventId, wrongPhase),
                "empty boot Completed rejected");
            JsonObject wrongReason = (JsonObject)exact.DeepClone();
            wrongReason["gap_reason"] = "None";
            Error(HttpStatusCode.BadRequest, "source_invalid",
                await Finish(host, host.ProfileA, device, lease, eventId, wrongReason),
                "empty boot without MissingBaseline rejected");
            JsonObject measured = (JsonObject)exact.DeepClone();
            measured["measured_steps"] = 1;
            Error(HttpStatusCode.BadRequest, "source_invalid",
                await Finish(host, host.ProfileA, device, lease, eventId, measured),
                "empty boot with measured steps rejected");
            JsonObject unattributed = (JsonObject)exact.DeepClone();
            unattributed["unattributed_steps"] = 1;
            Error(HttpStatusCode.BadRequest, "source_invalid",
                await Finish(host, host.ProfileA, device, lease, eventId, unattributed),
                "empty boot with unattributed steps rejected");
            JsonObject wrongStart = (JsonObject)exact.DeepClone();
            wrongStart["start_utc_ms"] = 0;
            Error(HttpStatusCode.BadRequest, "source_invalid",
                await Finish(host, host.ProfileA, device, lease, eventId, wrongStart),
                "empty boot with a fabricated start rejected");
            JsonObject wrongEnd = (JsonObject)exact.DeepClone();
            wrongEnd["end_utc_ms"] = 0;
            Error(HttpStatusCode.BadRequest, "source_invalid",
                await Finish(host, host.ProfileA, device, lease, eventId, wrongEnd),
                "empty boot with a fabricated end rejected");
            JsonObject withCheckpoint = (JsonObject)exact.DeepClone();
            JsonArray unexpectedPoints = (JsonArray)(withCheckpoint["checkpoints"]
                ?? throw new InvalidOperationException("MissingBaseline checkpoints missing."));
            unexpectedPoints.Add(JsonSerializer.SerializeToNode(new
            {
                counter = 100L, event_elapsed_nanos = 1_000_000_000L,
                observed_elapsed_nanos = 2_000_000_000L,
                observed_utc_ms = ActivityNoon.ToUnixTimeMilliseconds()
            }));
            Error(HttpStatusCode.BadRequest, "source_invalid",
                await Finish(host, host.ProfileA, device, lease, eventId, withCheckpoint),
                "empty boot with a checkpoint rejected");
            JsonObject wrongSource = (JsonObject)exact.DeepClone();
            wrongSource["source"] = "manual";
            Error(HttpStatusCode.BadRequest, "source_invalid",
                await Finish(host, host.ProfileA, device, lease, eventId, wrongSource),
                "empty boot with a foreign source rejected");
            JsonObject wrongId = (JsonObject)exact.DeepClone();
            wrongId["segment_id"] = Guid.Empty.ToString("N");
            Error(HttpStatusCode.BadRequest, "schema_invalid",
                await Finish(host, host.ProfileA, device, lease, eventId, wrongId),
                "empty boot with an empty segment id rejected");
            JsonObject whitespaceBoot = (JsonObject)exact.DeepClone();
            whitespaceBoot["boot_id"] = " ";
            Error(HttpStatusCode.BadRequest, "schema_invalid",
                await Finish(host, host.ProfileA, device, lease, eventId, whitespaceBoot),
                "whitespace boot rejected");
            Equal(0, host.Server.Control.GetDiagnostics().OutboxCount,
                "malformed MissingBaseline variants do not commit");

            HttpResult pending = await Finish(host, host.ProfileA, device, lease, eventId, exact);
            AssertPending(pending, "missing_baseline");
            await AssertPendingUnchanged(host, pending);
            Guid receiptId = Value<Guid>(Object(pending)["receipt_id"], "gap receipt");
            HttpResult replay = await Finish(host, host.ProfileA, device, lease, eventId, exact);
            Status(HttpStatusCode.OK, replay, "MissingBaseline replay");
            Equal(receiptId, Value<Guid>(Object(replay)["receipt_id"], "replay receipt"),
                "MissingBaseline receipt is immutable");
            Equal(1, host.Server.Control.GetDiagnostics().OutboxCount,
                "MissingBaseline replay keeps one outbox");
            Console.WriteLine("PASS activity validation: exact client MissingBaseline pending0/replay1; ten malformed variants rejected");
        }

        private static async Task AssertPendingUnchanged(HttpTestHost host, HttpResult result)
        {
            JsonObject receipt = Object(result);
            Equal(0L, Value<long>(receipt["accepted_steps_delta"], "pending step delta"),
                "pending cannot accept steps");
            Equal(0L, Value<long>(receipt["accepted_steps_today"], "pending daily steps"),
                "pending cannot grow daily steps");
            Equal(0L, Value<long>(receipt["region_progress"], "pending region"),
                "pending cannot grow region progress");
            JsonObject state = Object(await host.GetState(host.ProfileA, host.ProfileA));
            Equal(2L, Value<long>(state["revision"], "pending revision"),
                "pending receipt advances revision once");
            Equal(0L, Value<long>(state["wallet_sparks"], "pending wallet"),
                "pending cannot grow wallet");
            foreach (JsonNode? hero in Array(state["heroes"], "pending heroes"))
                Equal(0L, Value<long>(hero?["total_xp"], "pending hero XP"),
                    "pending cannot grow hero XP");
            Equal(1L, Value<long>(state["outbox_count"], "pending outbox"),
                "pending has one outbox");
        }

        private static JsonNode MissingBaselineSegment(Guid id) =>
            JsonSerializer.SerializeToNode(new
            {
                segment_id = id.ToString("N"), source = "android.step_counter",
                boot_id = "", phase = "Gap", gap_reason = "MissingBaseline",
                start_utc_ms = -1L, end_utc_ms = -1L,
                measured_steps = 0L, unattributed_steps = 0L,
                checkpoints = System.Array.Empty<object>()
            }) ?? throw new InvalidOperationException("MissingBaseline fixture JSON is empty.");

        private static async Task PendingCase(DateTimeOffset start, JsonNode segment, string reason)
        {
            await using HttpTestHost host = await HttpTestHost.Start(start);
            Guid device = HttpTestHost.Id(827);
            Guid lease = await StartLease(host, host.ProfileA, device, 1);
            host.Server.Control.SetUtcNow(start.AddMinutes(4));
            HttpResult result = await Finish(host, host.ProfileA, device, lease,
                HttpTestHost.Id(828), segment);
            AssertPending(result, reason);
            Equal(1, host.Server.Control.GetDiagnostics().OutboxCount, "pending has one outbox");
            Equal(0L, Value<long>(Object(await host.GetState(host.ProfileA, host.ProfileA))["wallet_sparks"],
                "pending wallet"), "pending cannot reward");
        }

        private static void AssertPending(HttpResult result, string reason)
        {
            Status(HttpStatusCode.OK, result, "pending activity result");
            JsonObject body = Object(result);
            Equal("pending_review", Value<string>(body["status"], "pending status"), "pending status");
            Equal(0L, Value<long>(body["xp_delta"], "pending xp"), "pending XP");
            Equal(0L, Value<long>(body["sparks_delta"], "pending sparks"), "pending sparks");
            Equal(0L, Value<long>(body["expedition_delta"], "pending progress"), "pending progress");
            Equal(reason, Value<string>(Array(body["reasons"], "reasons")[0], "reason"),
                "pending reason");
        }

        private static async Task ActivityTimeLimits()
        {
            await using (HttpTestHost host = await HttpTestHost.Start(ActivityNoon))
            {
                Guid device = HttpTestHost.Id(830);
                Guid lease = await StartLease(host, host.ProfileA, device, 1);
                host.Server.Control.SetUtcNow(ActivityNoon.AddHours(25));
                Guid replacement = await StartLease(host, host.ProfileA, device, 1);
                Check(replacement != lease, "Expired lease did not release the profile/device slot.");
                AssertPending(await Finish(host, host.ProfileA, device, lease, HttpTestHost.Id(831),
                    Segment(HttpTestHost.Id(832), "android-boot-count:7",
                        ActivityNoon.AddHours(24).AddMinutes(1), 500, 120)), "time_unproven");
            }
            await using (HttpTestHost host = await HttpTestHost.Start(ActivityNoon))
            {
                Guid device = HttpTestHost.Id(833);
                Guid lease = await StartLease(host, host.ProfileA, device, 1);
                host.Server.Control.SetUtcNow(ActivityNoon.AddHours(73));
                Error(HttpStatusCode.Conflict, "delivery_expired",
                    await Finish(host, host.ProfileA, device, lease, HttpTestHost.Id(834),
                        Segment(HttpTestHost.Id(835), "android-boot-count:7",
                            ActivityNoon.AddMinutes(1), 500, 120)), "72-hour cutoff");
            }
        }

        private static async Task ActivityOverlap()
        {
            await using HttpTestHost host = await HttpTestHost.Start(ActivityNoon);
            Guid device = HttpTestHost.Id(840);
            Guid lease1 = await StartLease(host, host.ProfileA, device, 1);
            JsonNode segment = Segment(HttpTestHost.Id(841), "android-boot-count:7",
                ActivityNoon.AddMinutes(1), 500, 120);
            host.Server.Control.SetUtcNow(ActivityNoon.AddMinutes(4));
            Status(HttpStatusCode.OK, await Finish(host, host.ProfileA, device, lease1,
                HttpTestHost.Id(842), segment), "first interval");
            Guid leaseB = await StartLease(host, host.ProfileB, device, 1);
            Error(HttpStatusCode.Conflict, "overlap",
                await Finish(host, host.ProfileB, device, leaseB, HttpTestHost.Id(845),
                    Segment(HttpTestHost.Id(846), "android-boot-count:7",
                        ActivityNoon.AddMinutes(1), 500, 120)),
                "same device/source cannot transfer A steps to B");
            Guid otherDevice = HttpTestHost.Id(847);
            Guid lease2 = await StartLease(host, host.ProfileA, otherDevice, 2);
            Error(HttpStatusCode.Conflict, "overlap",
                await Finish(host, host.ProfileA, otherDevice, lease2, HttpTestHost.Id(843),
                    Segment(HttpTestHost.Id(844), "android-boot-count:7",
                        ActivityNoon.AddMinutes(1), 500, 120)), "overlap under new event id");
            Equal(1, host.Server.Control.GetDiagnostics().OutboxCount, "overlap cannot add outbox");
        }

        private static async Task ActivityDailyCap()
        {
            await using HttpTestHost host = await HttpTestHost.Start(ActivityNoon);
            Guid device = HttpTestHost.Id(850);
            Guid lease1 = await StartLease(host, host.ProfileA, device, 1);
            host.Server.Control.SetUtcNow(ActivityNoon.AddMinutes(42));
            HttpResult first = await Finish(host, host.ProfileA, device, lease1, HttpTestHost.Id(851),
                Segment(HttpTestHost.Id(852), "android-boot-count:7",
                    ActivityNoon.AddMinutes(1), 9000, 2400));
            Equal(525L, Value<long>(Object(first)["xp_delta"], "capped first xp"),
                "weighted 9000-step XP");
            Guid lease2 = await StartLease(host, host.ProfileA, device, 2);
            host.Server.Control.SetUtcNow(ActivityNoon.AddMinutes(52));
            HttpResult second = await Finish(host, host.ProfileA, device, lease2,
                HttpTestHost.Id(853), Segment(HttpTestHost.Id(854), "android-boot-count:7",
                    ActivityNoon.AddMinutes(43), 1000, 360, 9200));
            JsonObject result = Object(second);
            Equal(0L, Value<long>(result["xp_delta"], "capped delta"), "no XP above 9000");
            Equal(0L, Value<long>(result["sparks_delta"], "capped sparks"), "no sparks above 9000");
            Equal(0L, Value<long>(result["expedition_delta"], "capped progress"),
                "no progress above 9000");
            Equal(10000L, Value<long>(result["accepted_steps_today"], "accepted history"),
                "accepted history retained above reward cap");
            Equal(5250L, Value<long>(result["region_progress"], "region progress"),
                "weighted region progress capped");
        }

        private static async Task ActivityValidation()
        {
            await using HttpTestHost host = await HttpTestHost.Start(ActivityNoon);
            Guid device = HttpTestHost.Id(860);
            Error(HttpStatusCode.BadRequest, "schema_invalid", await host.Send(
                HttpMethod.Post, "/v1/activity/start", host.ProfileA,
                JsonSerializer.Serialize(new { schema_version = 1, profile_id = host.ProfileA,
                    device_id = device, capability = "ready", region_id = "region-fixture-01",
                    revision = 1, xp_delta = 999 })), "client XP rejected at start");
            Guid lease = await StartLease(host, host.ProfileA, device, 1);
            host.Server.Control.SetUtcNow(ActivityNoon.AddMinutes(4));
            Guid eventId = HttpTestHost.Id(861);
            JsonObject wrongSource = (JsonObject)Segment(HttpTestHost.Id(862),
                "android-boot-count:7", ActivityNoon.AddMinutes(1), 500, 120);
            wrongSource["source"] = "manual";
            Error(HttpStatusCode.BadRequest, "source_invalid",
                await Finish(host, host.ProfileA, device, lease, eventId, wrongSource),
                "manual source rejected");
            JsonObject negative = (JsonObject)Segment(HttpTestHost.Id(863),
                "android-boot-count:7", ActivityNoon.AddMinutes(1), 500, 120);
            JsonArray points = (JsonArray)(negative["checkpoints"]
                ?? throw new InvalidOperationException("Fixture checkpoints missing."));
            JsonObject baseline = (JsonObject)(points[0]
                ?? throw new InvalidOperationException("Fixture baseline missing."));
            baseline["counter"] = -1;
            Error(HttpStatusCode.BadRequest, "source_invalid",
                await Finish(host, host.ProfileA, device, lease, eventId, negative),
                "negative counter rejected");
            Equal(0, host.Server.Control.GetDiagnostics().OutboxCount,
                "invalid payloads cannot commit");
            Status(HttpStatusCode.OK, await Finish(host, host.ProfileA, device, lease, eventId,
                Segment(HttpTestHost.Id(864), "android-boot-count:7",
                    ActivityNoon.AddMinutes(1), 500, 120)), "corrected typed payload");
            Equal(1, host.Server.Control.GetDiagnostics().OutboxCount,
                "corrected payload commits once");
        }

        private static async Task<HttpResult> Start(HttpTestHost host, Guid scope, Guid profile,
            Guid device, long revision, string capability = "ready") =>
            await host.Send(HttpMethod.Post, "/v1/activity/start", scope,
                JsonSerializer.Serialize(new { schema_version = 1, profile_id = profile,
                    device_id = device, capability, region_id = "region-fixture-01", revision }));

        private static async Task<Guid> StartLease(HttpTestHost host, Guid profile,
            Guid device, long revision)
        {
            HttpResult result = await Start(host, profile, profile, device, revision);
            Status(HttpStatusCode.Created, result, "activity start");
            JsonObject body = Object(result);
            DateTimeOffset issued = Value<DateTimeOffset>(body["issued_at"], "issued");
            DateTimeOffset expires = Value<DateTimeOffset>(body["expires_at"], "expires");
            Equal(TimeSpan.FromHours(24), expires - issued, "24-hour lease");
            Equal(issued, Value<DateTimeOffset>(body["server_time"], "server time"),
                "server-issued clock");
            return Value<Guid>(body["lease_id"], "lease id");
        }

        private static async Task<HttpResult> Finish(HttpTestHost host, Guid scope,
            Guid device, Guid lease, Guid eventId, params JsonNode[] segments) =>
            await Finish(host, scope, device, lease, eventId, segments, scope);

        private static async Task<HttpResult> Finish(HttpTestHost host, Guid scope,
            Guid device, Guid lease, Guid eventId, JsonNode segment, Guid profile) =>
            await Finish(host, scope, device, lease, eventId, new[] { segment }, profile);

        private static async Task<HttpResult> Finish(HttpTestHost host, Guid scope,
            Guid device, Guid lease, Guid eventId, JsonNode[] segments, Guid profile) =>
            await host.Send(HttpMethod.Post, "/v1/activity/" + lease + "/finish", scope,
                JsonSerializer.Serialize(new { schema_version = 1, event_id = eventId,
                    profile_id = profile, device_id = device, segments }));

        private static JsonNode Segment(Guid id, string boot, DateTimeOffset start,
            long steps, int seconds, long counterStart = 100, string phase = "Completed",
            string gap = "None", long unattributed = 0)
        {
            long utc = start.ToUnixTimeMilliseconds();
            return JsonSerializer.SerializeToNode(new
            {
                segment_id = id,
                source = "android.step_counter",
                boot_id = boot,
                phase,
                gap_reason = gap,
                start_utc_ms = utc,
                end_utc_ms = utc + seconds * 1000L,
                measured_steps = steps,
                unattributed_steps = unattributed,
                checkpoints = new[]
                {
                    new { counter = counterStart, event_elapsed_nanos = 1_000_000_000L,
                        observed_elapsed_nanos = 2_000_000_000L, observed_utc_ms = utc },
                    new { counter = counterStart + steps,
                        event_elapsed_nanos = (seconds + 1L) * 1_000_000_000L,
                        observed_elapsed_nanos = (seconds + 2L) * 1_000_000_000L,
                        observed_utc_ms = utc + seconds * 1000L }
                }
            }) ?? throw new InvalidOperationException("Activity fixture JSON is empty.");
        }
    }
}
