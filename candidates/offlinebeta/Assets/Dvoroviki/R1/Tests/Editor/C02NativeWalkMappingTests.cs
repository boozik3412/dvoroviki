#nullable enable
using System;
using System.IO;
using Dvoroviki.Activity.Client;
using Dvoroviki.R1.Platform;
using Dvoroviki.R1.Wire;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Dvoroviki.R1.Tests
{
    /// <summary>Synthetic wire fixtures, not device/service/physical acceptance.</summary>
    public sealed class C02NativeWalkMappingTests
    {
        private static JObject Binding() => new JObject { ["schema"] = 2, ["capture_id"] = "10000000000000000000000000000001", ["slot"] = "A",
            ["profile_scope"] = new string('a', 64), ["lease_id"] = "10000000-0000-0000-0000-000000000002", ["device_key"] = new string('b', 64),
            ["expires_utc_ms"] = 1800086400000L, ["remaining_ms"] = 86400000L, ["rules_version"] = "synthetic-test-only" };
        private static JObject Point(long counter, long evt, long observed, long utc) => new JObject { ["counter"] = counter,
            ["event_elapsed_nanos"] = evt, ["observed_elapsed_nanos"] = observed, ["observed_utc_ms"] = utc };
        private static JObject Journal()
        {
            JObject value = Binding(); value["state"] = "stopped"; value["service_alive"] = false; value["measured_steps"] = 200;
            value["gaps"] = new JArray(); value["segments"] = new JArray(new JObject {
                ["segment_id"] = "10000000000000000000000000000003", ["source"] = "android.step_counter", ["synthetic_carrier"] = "A",
                ["boot_id"] = "android-boot-count:10", ["registration_elapsed_nanos"] = 999999999L, ["state"] = "stopped", ["gap_reason"] = "", ["measured_steps"] = 200,
                ["checkpoints"] = new JArray(Point(500, 1000000000L, 1000000100L, 1800000000000L),
                    Point(500, 1000000000L, 61000000100L, 1800000060000L), Point(700, 120000000000L, 121000000100L, 1800000120000L)) });
            return value;
        }
        private static JObject Segment(JObject journal) => (JObject)journal["segments"]![0]!;
        [Test] public void RealShapedPeriodicObservationDoesNotInventSensorTimestamp()
        {
            Segment[] result = C02NativeWalkMapping.Map(Journal(), Binding());
            Assert.That(result.Length, Is.EqualTo(1)); Assert.That(result[0].measured_steps, Is.EqualTo(200));
            Assert.That(result[0].phase, Is.EqualTo("measured")); Assert.That(result[0].gap_reason, Is.EqualTo("None"));
            Assert.That(result[0].checkpoints[1].event_elapsed_nanos, Is.EqualTo(result[0].checkpoints[0].event_elapsed_nanos));
            Assert.That(result[0].checkpoints[1].observed_elapsed_nanos, Is.GreaterThan(result[0].checkpoints[0].observed_elapsed_nanos));
        }
        [TestCase("capture_id")][TestCase("slot")][TestCase("profile_scope")][TestCase("lease_id")][TestCase("device_key")][TestCase("rules_version")]
        public void AnotherBindingCannotAdoptJournal(string field)
        { JObject value = Journal(); value[field] = "other"; Assert.Throws<InvalidDataException>(() => C02NativeWalkMapping.Map(value, Binding())); }
        [Test] public void ExpiryBindingIsImmutable()
        { JObject value = Journal(); value["expires_utc_ms"] = 1800086400001L; Assert.Throws<InvalidDataException>(() => C02NativeWalkMapping.Map(value, Binding())); }
        [Test] public void LiveMeasuringJournalCannotBecomeFinish()
        { JObject value = Journal(); value["state"] = "measuring"; value["service_alive"] = true; Assert.Throws<InvalidDataException>(() => C02NativeWalkMapping.Map(value, Binding())); }
        [Test] public void InterruptedKnownIntervalIsRetainedAsGapNotDropped()
        {
            JObject value = Journal(); value["state"] = "interrupted";
            Segment[] result = C02NativeWalkMapping.Map(value, Binding());
            Assert.That(result[0].measured_steps, Is.EqualTo(200)); Assert.That(result[0].phase, Is.EqualTo("gap"));
            Assert.That(result[0].gap_reason, Is.EqualTo("ProcessRestartUnproven"));
        }
        [Test] public void GapHistoryCannotBeSilentlyOmittedFromReceipt()
        {
            JObject value = Journal(); ((JArray)value["gaps"]!).Add(new JObject { ["reason"] = "BootChanged" });
            Assert.That(C02NativeWalkMapping.Map(value, Binding())[0].phase, Is.EqualTo("gap"));
        }
        [Test] public void WrongCarrierAndCounterDifferenceRefused()
        {
            JObject value = Journal(); Segment(value)["synthetic_carrier"] = "B";
            Assert.Throws<InvalidDataException>(() => C02NativeWalkMapping.Map(value, Binding()));
            value = Journal(); Segment(value)["measured_steps"] = 201;
            Assert.Throws<InvalidDataException>(() => C02NativeWalkMapping.Map(value, Binding()));
        }
        [Test] public void RegressingOrInventedTimingRefused()
        {
            JObject value = Journal(); Segment(value)["checkpoints"]![1]!["observed_utc_ms"] = 1800000000000L;
            Assert.Throws<InvalidDataException>(() => C02NativeWalkMapping.Map(value, Binding()));
            value = Journal(); Segment(value)["checkpoints"]![2]!["event_elapsed_nanos"] = 1000000000L;
            Assert.Throws<InvalidDataException>(() => C02NativeWalkMapping.Map(value, Binding()));
        }
        [Test] public void NoBaselineUsesCanonicalSentinelNeverTypedSteps()
        {
            JObject value = Journal(); value["measured_steps"] = 0; Segment(value)["measured_steps"] = 0; Segment(value)["checkpoints"] = new JArray();
            Segment[] mapped = C02NativeWalkMapping.Map(value, Binding());
            Assert.That(mapped[0].gap_reason, Is.EqualTo("MissingBaseline")); Assert.That(mapped[0].start_utc_ms, Is.EqualTo(-1));
            Assert.That(mapped[0].boot_id, Is.Empty); Assert.That(mapped[0].measured_steps, Is.Zero);
        }
        [Test] public void DuplicateSegmentsOrTotalMismatchRefused()
        {
            JObject value = Journal(); ((JArray)value["segments"]!).Add(Segment(value).DeepClone()); value["measured_steps"] = 400;
            Assert.Throws<InvalidDataException>(() => C02NativeWalkMapping.Map(value, Binding()));
            value = Journal(); value["measured_steps"] = 0; Assert.Throws<InvalidDataException>(() => C02NativeWalkMapping.Map(value, Binding()));
        }
        [Test] public void DesktopDoesNotPretendToHaveNativeSensor()
        { Assert.That(new C02NativeWalk().Capability, Is.EqualTo(CounterAvailability.UnsupportedPlatform)); }
        [Test] public void MissingRegistrationEvidenceIsNotAcceptedAsFreshBaseline()
        { JObject value = Journal(); Segment(value).Remove("registration_elapsed_nanos"); Assert.Throws<InvalidDataException>(() => C02NativeWalkMapping.Map(value, Binding())); }
        [Test] public void CachedPreRegistrationEventCannotBecomeWireBaseline()
        { JObject value = Journal(); Segment(value)["registration_elapsed_nanos"] = 1000000001L; Assert.Throws<InvalidDataException>(() => C02NativeWalkMapping.Map(value, Binding())); }
    }
}
