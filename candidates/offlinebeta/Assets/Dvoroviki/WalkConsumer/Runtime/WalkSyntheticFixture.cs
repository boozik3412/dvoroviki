#nullable enable
#if UNITY_EDITOR || DV_OFFLINE_MVP
using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using Dvoroviki.Activity.Client;
using Dvoroviki.ActivityDelivery.Client;
using UnityEngine;

namespace Dvoroviki.WalkConsumer.Client
{
    /// <summary>Editor-only counter; no manual source is compiled into Android Player.</summary>
    public sealed class WalkFixtureCounterSource : IStepCounterSource
    {
        private readonly Queue<CounterRead> readings = new Queue<CounterRead>();
        public CounterAvailability Availability { get; set; } = CounterAvailability.Ready;
        public int PermissionRequests { get; private set; }
        public int Starts { get; private set; }
        public int Stops { get; private set; }
        public void Enqueue(CounterRead read) => readings.Enqueue(read);
        public void ApprovePermission() => Availability = CounterAvailability.Ready;
        public CounterAvailability Probe() => Availability;
        public CounterAvailability RequestPermission()
        {
            PermissionRequests++;
            return Availability; // Explicit later ApprovePermission models Android's async callback.
        }
        public CounterAvailability Start()
        {
            if (Availability == CounterAvailability.Ready) Starts++;
            return Availability;
        }
        public CounterRead Read() => readings.Count == 0 ?
            new CounterRead(CounterAvailability.AwaitingEvent) : readings.Dequeue();
        public void Stop() => Stops++;

        public void EnqueueMeasuredWalk()
        {
            Enqueue(WalkFixtureData.Sample(100, 1, 2, WalkFixtureData.NoonUtc));
            Enqueue(WalkFixtureData.Sample(600, 121, 122, WalkFixtureData.NoonUtc + 120_000));
            Enqueue(WalkFixtureData.Sample(600, 121, 123, WalkFixtureData.NoonUtc + 121_000));
        }
    }

    /// <summary>Editor-only server-shaped replies; visibly synthetic, never an HTTP acceptance.</summary>
    public sealed class WalkFixtureTransport : IActivityDeliveryTransport
    {
        private TaskCompletionSource<ActivityTransportReply>? heldStart;
        private byte[]? firstFinish;
        private byte[]? receipt;
        public bool UnknownStart { get; set; }
        public bool HoldStart { get; set; }
        public bool LoseFirstFinish { get; set; } = true;
        public int StartCalls { get; private set; }
        public readonly List<byte[]> FinishBodies = new List<byte[]>();
        public bool SameFinishRequestBytes => firstFinish != null &&
            FinishBodies.Count >= 2 && Equal(firstFinish, FinishBodies[1]);
        public bool StartIsHeld => heldStart != null;

        public Task<ActivityTransportReply> StartAsync(Guid profileId, byte[] exactRequest)
        {
            StartCalls++;
            if (profileId != ActivityDeliveryFixtures.ProfileA &&
                profileId != ActivityDeliveryFixtures.ProfileB)
                throw new ArgumentException("Only synthetic A/B can start.");
            if (HoldStart)
            {
                heldStart = new TaskCompletionSource<ActivityTransportReply>(
                    TaskCreationOptions.RunContinuationsAsynchronously);
                return heldStart.Task;
            }
            return Task.FromResult(UnknownStart ? ActivityTransportReply.Uncertain() :
                new ActivityTransportReply(ActivityTransportOutcome.Http, 201,
                    WalkFixtureData.Lease(profileId)));
        }

        public void ReleaseStart(Guid profileId)
        {
            if (heldStart == null) throw new InvalidOperationException("No start is held.");
            heldStart.SetResult(new ActivityTransportReply(ActivityTransportOutcome.Http, 201,
                WalkFixtureData.Lease(profileId)));
            heldStart = null;
        }

        public Task<ActivityTransportReply> FinishAsync(Guid profileId, Guid leaseId,
            byte[] exactRequest)
        {
            FinishBodies.Add((byte[])exactRequest.Clone());
            if (receipt == null)
            {
                firstFinish = (byte[])exactRequest.Clone();
                receipt = WalkFixtureData.Receipt(profileId, leaseId, exactRequest);
            }
            if (LoseFirstFinish && FinishBodies.Count == 1)
                return Task.FromResult(ActivityTransportReply.Uncertain());
            return Task.FromResult(new ActivityTransportReply(ActivityTransportOutcome.Http,
                200, receipt));
        }

        private static bool Equal(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }
    }

    public static class WalkFixtureData
    {
        public const long NoonUtc = 1_778_846_400_000L; // 2026-05-15T12:00:00Z, fixture only.
        public static readonly Guid EventId = Guid.Parse("00000000-0000-4000-8000-000000004712");
        public static readonly Guid LeaseA = Guid.Parse("00000000-0000-4000-8000-000000004711");
        public static readonly Guid LeaseB = Guid.Parse("00000000-0000-4000-8000-000000004721");
        private static readonly Guid ReceiptId = Guid.Parse("00000000-0000-4000-8000-000000004713");
        private static readonly Guid HeroA1 = Guid.Parse("00000000-0000-4000-8000-000000000011");
        private static readonly Guid HeroA2 = Guid.Parse("00000000-0000-4000-8000-000000000012");
        private static readonly Guid HeroB = Guid.Parse("00000000-0000-4000-8000-000000000021");

        public static CounterRead Sample(long counter, long eventSeconds,
            long observedSeconds, long utcMs) => new CounterRead(CounterAvailability.Ready,
                new CounterSample("android-boot-count:7", counter,
                    eventSeconds * 1_000_000_000L, observedSeconds * 1_000_000_000L, utcMs));

        public static byte[] Lease(Guid profileId)
        {
            bool a = profileId == ActivityDeliveryFixtures.ProfileA;
            if (!a && profileId != ActivityDeliveryFixtures.ProfileB)
                throw new ArgumentException("Only synthetic A/B lease is supported.");
            Guid[] heroes = a ? new[] { HeroA1, HeroA2 } : new[] { HeroB };
            var dto = new LeaseDto
            {
                lease_id = (a ? LeaseA : LeaseB).ToString("D"),
                profile_id = profileId.ToString("D"),
                device_id = ActivityDeliveryFixtures.Device.ToString("D"),
                region_id = ActivityDeliveryFixtures.Region,
                issued_at = "2026-05-15T12:00:00+00:00",
                expires_at = "2026-05-16T12:00:00+00:00",
                server_time = "2026-05-15T12:00:00+00:00",
                rules_version = "balance-0.1.0", profile_revision = 1,
                bound_hero_ids = Array.ConvertAll(heroes, id => id.ToString("D")),
                active_hero_id = heroes[0].ToString("D")
            };
            return Encoding.UTF8.GetBytes(JsonUtility.ToJson(dto));
        }

        public static byte[] Receipt(Guid profileId, Guid leaseId, byte[] request)
        {
            var eventField = JsonUtility.FromJson<FinishEventDto>(Encoding.UTF8.GetString(request));
            if (eventField == null || !Guid.TryParseExact(eventField.event_id, "D", out Guid eventId))
                throw new ArgumentException("Synthetic finish event ID is invalid.");
            Guid[] heroes = profileId == ActivityDeliveryFixtures.ProfileA ?
                new[] { HeroA1, HeroA2 } : new[] { HeroB };
            var deltas = new HeroDeltaDto[heroes.Length];
            for (int i = 0; i < heroes.Length; i++)
                deltas[i] = new HeroDeltaDto { hero_id = heroes[i].ToString("D"),
                    xp_delta = 0, total_xp = 0, level = 1 };
            var dto = new ReceiptDto
            {
                receipt_id = ReceiptId.ToString("D"),
                event_id = eventId.ToString("D"), lease_id = leaseId.ToString("D"),
                status = "pending_review", xp_delta = 0, sparks_delta = 0,
                expedition_delta = 0, accepted_steps_delta = 0,
                accepted_steps_today = 0, region_progress = 0,
                hero_xp_deltas = deltas, reasons = new[] { "technical_review" },
                balance_version = "balance-0.1.0", day_key = "2026-05-15",
                state_revision = 2
            };
            return Encoding.UTF8.GetBytes(JsonUtility.ToJson(dto));
        }

        [Serializable] private sealed class FinishEventDto { public string event_id = string.Empty; }
        [Serializable] private sealed class LeaseDto
        {
            public string lease_id = string.Empty, profile_id = string.Empty, device_id = string.Empty;
            public string region_id = string.Empty, issued_at = string.Empty, expires_at = string.Empty;
            public string server_time = string.Empty, rules_version = string.Empty;
            public long profile_revision;
            public string[] bound_hero_ids = Array.Empty<string>();
            public string active_hero_id = string.Empty;
        }
        [Serializable] private sealed class HeroDeltaDto
        {
            public string hero_id = string.Empty;
            public long xp_delta, total_xp;
            public int level;
        }
        [Serializable] private sealed class ReceiptDto
        {
            public string receipt_id = string.Empty, event_id = string.Empty, lease_id = string.Empty;
            public string status = string.Empty;
            public long xp_delta, sparks_delta, expedition_delta, accepted_steps_delta;
            public long accepted_steps_today, region_progress;
            public HeroDeltaDto[] hero_xp_deltas = Array.Empty<HeroDeltaDto>();
            public string[] reasons = Array.Empty<string>();
            public string balance_version = string.Empty, day_key = string.Empty;
            public long state_revision;
        }
    }
}
#endif
