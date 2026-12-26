#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Dvoroviki.Activity.Client;
using UnityEngine;

namespace Dvoroviki.ActivityDelivery.Client.Tests.Editor
{
    internal sealed class FakeCounterSource : IStepCounterSource
    {
        internal readonly Queue<CounterRead> Reads = new Queue<CounterRead>();
        internal CounterAvailability Capability = CounterAvailability.Ready;
        internal int Starts;
        internal int Stops;
        public CounterAvailability Probe() => Capability;
        public CounterAvailability RequestPermission() =>
            throw new InvalidOperationException("Delivery must not request permission implicitly.");
        public CounterAvailability Start() { Starts++; return Capability; }
        public CounterRead Read() => Reads.Dequeue();
        public void Stop() { Stops++; }
    }

    internal sealed class FakeActivityTransport : IActivityDeliveryTransport
    {
        internal readonly Queue<ActivityTransportReply> Starts = new Queue<ActivityTransportReply>();
        internal readonly Queue<ActivityTransportReply> Finishes = new Queue<ActivityTransportReply>();
        internal readonly List<byte[]> StartBodies = new List<byte[]>();
        internal readonly List<byte[]> FinishBodies = new List<byte[]>();
        public Task<ActivityTransportReply> StartAsync(Guid profile, byte[] bytes)
        {
            StartBodies.Add((byte[])bytes.Clone());
            return Task.FromResult(Starts.Dequeue());
        }
        public Task<ActivityTransportReply> FinishAsync(Guid profile, Guid lease, byte[] bytes)
        {
            FinishBodies.Add((byte[])bytes.Clone());
            return Task.FromResult(Finishes.Dequeue());
        }
    }

    internal sealed class OwnedDeliveryTestRoot : IDisposable
    {
        private readonly string parent;
        private readonly string temporary;
        internal OwnedDeliveryTestRoot()
        {
            temporary = Path.GetFullPath(Application.temporaryCachePath);
            parent = Path.GetFullPath(Path.Combine(temporary,
                "DV-ACTIVITY-CLIENT001-" + Guid.NewGuid().ToString("N")));
            if (!parent.StartsWith(temporary + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase) || Directory.Exists(parent))
                throw new IOException("Fresh owned test root is required.");
            Directory.CreateDirectory(parent);
        }
        internal string Measured => Path.Combine(parent, "Measured");
        internal string Delivery => Path.Combine(parent, ActivityDeliveryJournalStore.DirectoryName);
        public void Dispose()
        {
            string expected = Path.GetFullPath(parent);
            if (!expected.StartsWith(temporary + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase) ||
                Path.GetFileName(expected).StartsWith("DV-ACTIVITY-CLIENT001-",
                    StringComparison.Ordinal) == false)
                throw new IOException("Test cleanup escaped its owned nonce root.");
            DirectoryInfo? cursor = new DirectoryInfo(expected);
            while (cursor != null)
            {
                if (cursor.Exists && (cursor.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Test cleanup through a reparse point is forbidden.");
                if (string.Equals(cursor.FullName, temporary,
                    StringComparison.OrdinalIgnoreCase)) break;
                cursor = cursor.Parent;
            }
            if (cursor == null) throw new IOException("Owned temporary ancestor is missing.");
            if (Directory.Exists(expected)) Directory.Delete(expected, true);
        }
    }

    internal static class ActivityTestJson
    {
        internal static readonly Guid LeaseId =
            Guid.Parse("00000000-0000-4000-8000-000000004711");
        internal static readonly Guid EventId =
            Guid.Parse("00000000-0000-4000-8000-000000004712");
        internal static readonly Guid ReceiptId =
            Guid.Parse("00000000-0000-4000-8000-000000004713");
        private static readonly Guid HeroA1 =
            Guid.Parse("00000000-0000-4000-8000-000000000011");
        private static readonly Guid HeroA2 =
            Guid.Parse("00000000-0000-4000-8000-000000000012");
        private static readonly Guid HeroB =
            Guid.Parse("00000000-0000-4000-8000-000000000021");

        internal static byte[] Lease(SyntheticCarrier carrier, Guid? profile = null,
            Guid? device = null)
        {
            Guid[] heroes = carrier == SyntheticCarrier.A ?
                new[] { HeroA1, HeroA2 } : new[] { HeroB };
            var dto = new LeaseDto
            {
                lease_id = LeaseId.ToString("D"),
                profile_id = (profile ?? ActivityDeliveryFixtures.ProfileFor(carrier)).ToString("D"),
                device_id = (device ?? ActivityDeliveryFixtures.Device).ToString("D"),
                region_id = ActivityDeliveryFixtures.Region,
                issued_at = "2026-09-12T08:00:00+00:00",
                expires_at = "2026-09-13T08:00:00+00:00",
                server_time = "2026-09-12T08:00:00+00:00",
                rules_version = "balance-0.1.0", profile_revision = 1,
                bound_hero_ids = Array.ConvertAll(heroes, id => id.ToString("D")),
                active_hero_id = heroes[0].ToString("D")
            };
            return Encoding.UTF8.GetBytes(JsonUtility.ToJson(dto));
        }

        internal static byte[] Receipt(SyntheticCarrier carrier, Guid? eventId = null,
            long xp = 50, long sparks = 5, string status = "accepted")
        {
            bool pending = status == "pending_review";
            HeroDelta[] heroes = carrier == SyntheticCarrier.A ? new[]
            {
                new HeroDelta { hero_id = HeroA1.ToString("D"), xp_delta = pending ? 0 : 40,
                    total_xp = pending ? 0 : 40, level = 1 },
                new HeroDelta { hero_id = HeroA2.ToString("D"), xp_delta = pending ? 0 : 10,
                    total_xp = pending ? 0 : 10, level = 1 }
            } : new[]
            {
                new HeroDelta { hero_id = HeroB.ToString("D"), xp_delta = pending ? 0 : 50,
                    total_xp = pending ? 0 : 50, level = 1 }
            };
            var dto = new ReceiptDto
            {
                receipt_id = ReceiptId.ToString("D"),
                event_id = (eventId ?? EventId).ToString("D"),
                lease_id = LeaseId.ToString("D"), status = status,
                xp_delta = xp, sparks_delta = sparks,
                expedition_delta = status == "accepted" ? 500 : 0,
                accepted_steps_delta = status == "accepted" ? 500 : 0,
                accepted_steps_today = status == "accepted" ? 500 : 0,
                region_progress = status == "accepted" ? 500 : 0,
                hero_xp_deltas = heroes,
                reasons = new[] { pending ? "gap_unproven" : "measured_steps" },
                balance_version = "balance-0.1.0", day_key = "2026-09-12",
                state_revision = 2
            };
            return Encoding.UTF8.GetBytes(JsonUtility.ToJson(dto));
        }

        internal static CounterRead Sample(long counter, long eventNanos,
            long observedNanos, long utcMs, string boot = "android-boot-count:7") =>
            new CounterRead(CounterAvailability.Ready,
                new CounterSample(boot, counter, eventNanos, observedNanos, utcMs));

        [Serializable] private sealed class LeaseDto
        {
            public string lease_id = string.Empty, profile_id = string.Empty, device_id = string.Empty;
            public string region_id = string.Empty, issued_at = string.Empty, expires_at = string.Empty;
            public string server_time = string.Empty, rules_version = string.Empty;
            public long profile_revision;
            public string[] bound_hero_ids = Array.Empty<string>();
            public string active_hero_id = string.Empty;
        }
        [Serializable] private sealed class HeroDelta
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
            public HeroDelta[] hero_xp_deltas = Array.Empty<HeroDelta>();
            public string[] reasons = Array.Empty<string>();
            public string balance_version = string.Empty, day_key = string.Empty;
            public long state_revision;
        }
    }
}
