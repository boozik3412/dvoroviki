#nullable enable
using System;
using System.IO;
using UnityEngine;
#if UNITY_ANDROID && !UNITY_EDITOR
using UnityEngine.Android;
#endif

namespace Dvoroviki.Activity.Client
{
    /// <summary>Only the native TYPE_STEP_COUNTER bridge; no manual/synthetic production path.</summary>
    public sealed class AndroidStepCounterSource : IStepCounterSource, IDisposable
    {
        public const string PermissionName = "android.permission.ACTIVITY_RECOGNITION";
        public const string JavaClassName = "com.dvoroviki.activity.StepCounterBridge";
#if UNITY_ANDROID && !UNITY_EDITOR
        private AndroidJavaObject? bridge;
#endif

        public CounterAvailability Probe()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                if (!Permission.HasUserAuthorizedPermission(PermissionName))
                    return CounterAvailability.PermissionRequired;
                return FromNative(EnsureBridge().Call<int>("probe"));
            }
            catch (Exception) { return CounterAvailability.NativeFailure; }
#else
            return CounterAvailability.UnsupportedPlatform;
#endif
        }

        public CounterAvailability RequestPermission()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                if (Permission.HasUserAuthorizedPermission(PermissionName)) return Probe();
                Permission.RequestUserPermission(PermissionName); // Async; a caller must recheck.
                return CounterAvailability.PermissionRequired;
            }
            catch (Exception) { return CounterAvailability.NativeFailure; }
#else
            return CounterAvailability.UnsupportedPlatform;
#endif
        }

        public CounterAvailability Start()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            CounterAvailability capability = Probe();
            if (capability != CounterAvailability.Ready) return capability;
            try { return FromNative(EnsureBridge().Call<int>("start")); }
            catch (Exception) { return CounterAvailability.NativeFailure; }
#else
            return CounterAvailability.UnsupportedPlatform;
#endif
        }

        public CounterRead Read()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (bridge == null) return new CounterRead(CounterAvailability.NativeFailure);
            try
            {
                using (AndroidJavaObject result = bridge.Call<AndroidJavaObject>("readWithTiming"))
                {
                    CounterAvailability status = FromNative(result.Get<int>("availability"));
                    CounterTimingProvenance? timing = ReadTiming(result);
                    if (status != CounterAvailability.Ready) return new CounterRead(status, timing: timing);
                    using AndroidJavaObject? sample = result.Get<AndroidJavaObject>("sample");
                    if (sample == null) return new CounterRead(CounterAvailability.AwaitingEvent);
                    return new CounterRead(CounterAvailability.Ready, new CounterSample(
                        sample.Get<string>("bootId"), sample.Get<long>("counter"),
                        sample.Get<long>("eventElapsedNanos"),
                        sample.Get<long>("observedElapsedNanos"), sample.Get<long>("observedUtcMs"), timing));
                }
            }
            catch (ArgumentException) { return new CounterRead(CounterAvailability.InvalidReading); }
            catch (Exception) { return new CounterRead(CounterAvailability.NativeFailure); }
#else
            return new CounterRead(CounterAvailability.UnsupportedPlatform);
#endif
        }

        public void Stop()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (bridge == null) return;
            try { bridge.Call("finish"); }
            catch (Exception) { /* The recorder retains an explicit local gap/finish state. */ }
            bridge.Dispose();
            bridge = null;
#endif
        }

        public void Dispose() => Stop();

#if UNITY_ANDROID && !UNITY_EDITOR
        private static CounterTimingProvenance? ReadTiming(AndroidJavaObject result)
        {
            // Metadata/JNI failures are diagnostic absence, never sensor admission failures.
            try
            {
                using AndroidJavaObject? timing = result.Get<AndroidJavaObject>("timing");
                if (timing == null) return null;
                long sequence = timing.Get<long>("callbackSequence");
                return new CounterTimingProvenance(timing.Get<string>("registrationId"),
                    timing.Get<long>("registrationBegin"), timing.Get<long>("registrationConfirmed"),
                    sequence, sequence == 0 ? (long?)null : timing.Get<long>("receipt"),
                    timing.Get<bool>("hasReportedEvent") ? timing.Get<long>("reportedEvent") : (long?)null,
                    timing.Get<bool>("accepted"), timing.Get<string>("rejection"), timing.Get<int>("sensorType"),
                    timing.Get<string>("sensorName"), timing.Get<string>("sensorVendor"),
                    timing.Get<int>("sensorVersion"), timing.Get<int>("reportingMode"));
            }
            catch (Exception) { return null; }
        }

        private AndroidJavaObject EnsureBridge()
        {
            if (bridge != null) return bridge;
            using (var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (AndroidJavaObject activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
                bridge = new AndroidJavaObject(JavaClassName, activity);
            return bridge;
        }

        private static CounterAvailability FromNative(int status)
        {
            switch (status)
            {
                case 0: return CounterAvailability.Ready;
                case 1: return CounterAvailability.PermissionRequired;
                case 2: return CounterAvailability.SensorUnavailable;
                case 3: return CounterAvailability.BootUnavailable;
                case 4: return CounterAvailability.InvalidReading;
                case 6: return CounterAvailability.AwaitingEvent;
                default: return CounterAvailability.NativeFailure;
            }
        }
#endif
    }

    public static class MeasuredActivityFactory
    {
        public static MeasuredActivityRecorder CreateProduction(Action<MeasuredActivityObservation>? observer = null)
        {
            string root = Path.GetFullPath(Path.Combine(Application.persistentDataPath,
                "DvorovikiActivity-local-v1"));
            return new MeasuredActivityRecorder(new AndroidStepCounterSource(),
                new MeasuredActivityStore(root), observer);
        }
    }
}
