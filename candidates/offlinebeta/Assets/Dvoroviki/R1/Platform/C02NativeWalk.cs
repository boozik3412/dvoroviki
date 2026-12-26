#nullable enable
using System;
using System.IO;
using System.Linq;
using Dvoroviki.Activity.Client;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.Wire;
using Newtonsoft.Json.Linq;
#if UNITY_ANDROID && !UNITY_EDITOR
using UnityEngine;
using UnityEngine.Android;
#endif

namespace Dvoroviki.R1.Platform
{
    /// <summary>Native production boundary only. Desktop support is explicitly unavailable.</summary>
    public sealed class C02NativeWalk
    {
        private const string ActivityPermission = "android.permission.ACTIVITY_RECOGNITION";
        private const string NoticePermission = "android.permission.POST_NOTIFICATIONS";
        public CounterAvailability Capability
        {
            get
            {
#if UNITY_ANDROID && !UNITY_EDITOR
                JObject value = Call("capability");
                if (value["sensor_available"]?.Value<bool>() != true) return CounterAvailability.SensorUnavailable;
                return value["activity_permission"]?.Value<bool>() == true ? CounterAvailability.Ready : CounterAvailability.PermissionRequired;
#else
                return CounterAvailability.UnsupportedPlatform;
#endif
            }
        }
        public bool NotificationGranted
        {
            get
            {
#if UNITY_ANDROID && !UNITY_EDITOR
                return Call("capability")["notification_permission"]?.Value<bool>() == true;
#else
                return false;
#endif
            }
        }
        // Both methods are bound only to explicit user buttons. No consent automation.
        public CounterAvailability RequestActivityPermission()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (!Permission.HasUserAuthorizedPermission(ActivityPermission)) Permission.RequestUserPermission(ActivityPermission);
#endif
            return Capability;
        }
        public void RequestNotificationPermission()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (!NotificationGranted) Permission.RequestUserPermission(NoticePermission);
#endif
        }
        public void Start(JObject binding) => Call("start", binding.ToString(Newtonsoft.Json.Formatting.None));
        public JObject Snapshot(string capture, bool full = false) => Call("snapshot", capture, full);
        public JObject Stop(string capture, string reason) => Call("stop", capture, reason);
        public static void CarrierSelected(string slot)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            Call("carrier", slot);
#endif
        }
        private static JObject Call(string method, params object[] args)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            string encoded = R1PlatformSecurity.JavaCall(() =>
            {
                using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using AndroidJavaObject activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                using var bridge = new AndroidJavaClass("com.dvoroviki.r1.c02.C02WalkBridge");
                object[] arguments = new object[args.Length + 1]; arguments[0] = activity; Array.Copy(args, 0, arguments, 1, args.Length);
                return bridge.CallStatic<string>(method, arguments);
            });
            JObject result = JObject.Parse(encoded);
            if (result["schema"]?.Value<int>() != 2 || result["error"] != null || result["state"]?.Value<string>() == "unavailable")
                throw new InvalidDataException("Native protected journal unavailable; original retained.");
            return result;
#else
            throw new PlatformNotSupportedException("Native screen-off measurement requires Android.");
#endif
        }
    }

    /// <summary>Selective canonical mapping of the authenticated native journal.
    /// Never accepts typed steps and never invents an event timestamp for a timer.</summary>
    public static class C02NativeWalkMapping
    {
        private static readonly string[] KnownGaps = { "None", "MissingBaseline", "PermissionLost", "SensorUnavailable", "BootUnavailable", "NativeFailure", "BootChanged", "CounterRegressed", "EventTimeRegressed", "UnknownInterval", "UtcClockChanged", "UtcBoundaryAmbiguous", "ProcessRestartUnproven", "StorageCapacity" };
        public static void ValidateBinding(JObject journal, JObject binding)
        {
            if (journal["schema"]?.Value<int>() != 2) throw new InvalidDataException("Native journal version mismatch.");
            foreach (string name in new[] { "capture_id", "slot", "profile_scope", "lease_id", "device_key", "expires_utc_ms", "rules_version" })
                if (journal[name] == null || !JToken.DeepEquals(journal[name], binding[name]))
                    throw new InvalidDataException("Native carrier/lease binding mismatch.");
        }
        public static Segment[] Map(JObject journal, JObject binding)
        {
            ValidateBinding(journal, binding);
            if (journal["service_alive"]?.Value<bool>() == true && journal["state"]?.Value<string>() is "starting" or "measuring" or "closing")
                throw new InvalidDataException("Explicit closed native intervals required.");
            if (journal["segments"] is not JArray rows || rows.Count > 256) throw new InvalidDataException("Bounded native journal required.");
            bool interrupted = journal["state"]?.Value<string>() == "interrupted" || (journal["gaps"] as JArray)?.Count > 0;
            Segment[] result = rows.Select(row => MapSegment((JObject)row, binding, interrupted)).ToArray();
            if (result.Length == 0) result = new[] { MissingBaseline(Guid.NewGuid().ToString("D")) };
            if (result.Select(x => x.segment_id).Distinct().Count() != result.Length) throw new InvalidDataException("Duplicate native segment.");
            long total = result.Sum(x => x.measured_steps);
            if (journal["measured_steps"]?.Value<long>() != total) throw new InvalidDataException("Native total mismatch.");
            return result;
        }
        private static Segment MapSegment(JObject row, JObject binding, bool interrupted)
        {
            string id = row["segment_id"]?.Value<string>() ?? "";
            if (!Guid.TryParseExact(id, "N", out Guid parsed) || row["source"]?.Value<string>() != "android.step_counter" ||
                row["synthetic_carrier"]?.Value<string>() != binding["slot"]!.Value<string>() || row["checkpoints"] is not JArray points || points.Count > 512)
                throw new InvalidDataException("Native segment scope invalid.");
            if (points.Count == 0)
            {
                if (row["measured_steps"]?.Value<long>() != 0) throw new InvalidDataException("Unbased native count.");
                return MissingBaseline(parsed.ToString("D"));
            }
            string boot = row["boot_id"]?.Value<string>() ?? "";
            if (!System.Text.RegularExpressions.Regex.IsMatch(boot, "^android-boot-count:[0-9]+$")) throw new InvalidDataException("Native boot identity invalid.");
            Checkpoint[] mapped = points.Select(point => new Checkpoint { counter = RequiredLong(point, "counter"),
                event_elapsed_nanos = RequiredLong(point, "event_elapsed_nanos"), observed_elapsed_nanos = RequiredLong(point, "observed_elapsed_nanos"), observed_utc_ms = RequiredLong(point, "observed_utc_ms") }).ToArray();
            long registration = RequiredLong(row, "registration_elapsed_nanos");
            if (registration <= 0 || mapped[0].event_elapsed_nanos < registration) throw new InvalidDataException("Cached pre-registration event is not a genuine baseline.");
            for (int index = 0; index < mapped.Length; index++)
            {
                Checkpoint p = mapped[index];
                if (p.counter < 0 || p.counter >= 16_777_216 || p.event_elapsed_nanos <= 0 || p.observed_elapsed_nanos < p.event_elapsed_nanos || p.observed_utc_ms <= 0 || p.observed_utc_ms > 253_402_300_799_999L)
                    throw new InvalidDataException("Invalid real native checkpoint.");
                if (index == 0) continue;
                Checkpoint before = mapped[index - 1];
                if (p.counter < before.counter || p.observed_elapsed_nanos <= before.observed_elapsed_nanos || p.observed_utc_ms <= before.observed_utc_ms ||
                    p.event_elapsed_nanos < before.event_elapsed_nanos || p.counter > before.counter && p.event_elapsed_nanos <= before.event_elapsed_nanos)
                    throw new InvalidDataException("Native chronology mismatch.");
            }
            long measured = mapped[mapped.Length - 1].counter - mapped[0].counter;
            if (row["measured_steps"]?.Value<long>() != measured) throw new InvalidDataException("Native difference mismatch.");
            string reason = row["gap_reason"]?.Value<string>() ?? "NativeFailure";
            if (reason == "") reason = "None";
            if (reason == "LeaseExpired") reason = "UnknownInterval"; // truthful technical stop; no fabricated post-expiry point
            if (!KnownGaps.Contains(reason)) throw new InvalidDataException("Unknown native interruption; retained.");
            bool gap = interrupted || row["state"]?.Value<string>() != "stopped" || reason != "None" && reason != "";
            if (gap && (reason == "None" || reason == "")) reason = "ProcessRestartUnproven";
            return new Segment { segment_id = parsed.ToString("D"), source = "android.step_counter", boot_id = boot,
                phase = gap ? "gap" : "measured", gap_reason = gap ? reason : "None", start_utc_ms = mapped[0].observed_utc_ms,
                end_utc_ms = mapped[mapped.Length - 1].observed_utc_ms, measured_steps = measured, unattributed_steps = 0, checkpoints = mapped };
        }
        private static long RequiredLong(JToken row, string key) => row[key]?.Type == JTokenType.Integer ? row[key]!.Value<long>() : throw new InvalidDataException("Integer native checkpoint required.");
        private static Segment MissingBaseline(string id) => new Segment { segment_id = id, source = "android.step_counter", boot_id = "", phase = "gap", gap_reason = "MissingBaseline", start_utc_ms = -1, end_utc_ms = -1, measured_steps = 0, unattributed_steps = 0, checkpoints = Array.Empty<Checkpoint>() };
    }
}
