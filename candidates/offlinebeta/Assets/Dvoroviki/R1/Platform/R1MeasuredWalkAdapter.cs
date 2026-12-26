#nullable enable
using System;
using System.IO;
using System.Linq;
using Dvoroviki.Activity.Client;
using Dvoroviki.ActivityDelivery.Client;
using Dvoroviki.R1.Wire;
using Newtonsoft.Json.Linq;

namespace Dvoroviki.R1.Platform
{
    /// <summary>Existing measured recorder validation, adapted to the pinned R1 lease wire. No sensor simulation.</summary>
    public static class R1MeasuredWalkAdapter
    {
        public static ActivityStart PrepareStart(Guid command, long revision, string deviceKey, string region, CounterAvailability capability)
        {
            if (capability != CounterAvailability.Ready) throw new InvalidOperationException("Измеритель шагов не готов; ручной ввод не заменяет измерения.");
            return new ActivityStart { command_id = command.ToString("D"), expected_revision = revision, device_key = deviceKey,
                region_id = region, capability = "android.step_counter.ready" };
        }
        public static ActivityFinish PrepareFinish(Guid command, Guid eventId, long revision, string leaseId,
            SyntheticCarrier boundCarrier, LocalStepSegment[] closedSegments)
        {
            if (!Guid.TryParseExact(leaseId, "D", out _) || command == Guid.Empty || eventId == Guid.Empty || closedSegments == null ||
                closedSegments.Length == 0 || closedSegments.Length > 256) throw new ArgumentException("Invalid bound activity completion.");
            Segment[] mapped = closedSegments.Select(segment =>
            {
                ActivitySegmentMapping accepted = ActivitySegmentMapper.Map(segment, boundCarrier);
                if (!accepted.CanSend) throw new InvalidDataException("Измеренный интервал не подтверждён: " + accepted.Blocker);
                JObject wire = JObject.Parse(accepted.WireJson);
                return new Segment
                {
                    segment_id = wire["segment_id"]!.Value<string>()!, source = "android.step_counter",
                    boot_id = wire["boot_id"]!.Value<string>()!, phase = segment.phase == "Completed" ? "measured" : "gap",
                    gap_reason = wire["gap_reason"]!.Value<string>()!, start_utc_ms = wire["start_utc_ms"]!.Value<long>(),
                    end_utc_ms = wire["end_utc_ms"]!.Value<long>(), measured_steps = wire["measured_steps"]!.Value<long>(),
                    unattributed_steps = wire["unattributed_steps"]!.Value<long>(),
                    checkpoints = ((JArray)wire["checkpoints"]!).Select(point => new Checkpoint
                    { counter = point["counter"]!.Value<long>(), event_elapsed_nanos = point["event_elapsed_nanos"]!.Value<long>(),
                        observed_elapsed_nanos = point["observed_elapsed_nanos"]!.Value<long>(), observed_utc_ms = point["observed_utc_ms"]!.Value<long>() }).ToArray()
                };
            }).ToArray();
            if (mapped.Select(x => x.segment_id).Distinct().Count() != mapped.Length) throw new InvalidDataException("Duplicate measured interval.");
            return new ActivityFinish { command_id = command.ToString("D"), event_id = eventId.ToString("D"),
                expected_revision = revision, lease_id = leaseId, segments = mapped };
        }
    }
}
