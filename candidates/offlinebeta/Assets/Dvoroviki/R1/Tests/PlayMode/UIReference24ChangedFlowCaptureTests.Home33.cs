#if UNITY_EDITOR
#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using NUnit.Framework;
using UnityEngine;

namespace Dvoroviki.R1.Tests
{
    public sealed partial class UIReference24ChangedFlowCaptureTests
    {
        private IEnumerator CaptureHome33MotionAndLifecycle()
        {
            Component idle = (Component)Member(heroPreview!, "IdlePreview");
            Invoke(hq, "ConfigureReducedEffects", false);
            Assert.IsTrue((bool)Member(idle, "IsReady"));
            Camera framingCamera = (Camera)Member(idle, "camera33");
            float lockedSize = framingCamera.orthographicSize;
            Vector3 lockedPosition = framingCamera.transform.position;
            Quaternion lockedRotation = framingCamera.transform.rotation;
            Bounds framingUnion = (Bounds)Member(Member(idle, "Binding"), "framingBounds");
            long firstPreparationSteps = (long)Member(idle, "PreparationStepCount");
            double firstPreparationCpuMs = (double)Member(idle, "LastModelPreparationMilliseconds");
            double firstPreparationElapsedMs = (double)Member(idle, "LastPreparationElapsedMilliseconds");
            double firstMaximumStepMs = (double)Member(idle, "MaximumPreparationStepMilliseconds");
            long firstMaximumStepOrdinal = (long)Member(idle, "MaximumPreparationStepOrdinal");
            double firstPackageElapsedMs = (double)Member(idle, "LastPackageElapsedMilliseconds");
            double firstPackageMaximumStepMs = (double)Member(idle, "LastPackageMaximumStepMilliseconds");
            int firstPackageSteps = (int)Member(idle, "LastPackageStepCalls");
            int firstVerifiedFiles = (int)Member(idle, "LastPackageFilesVerified");
            Assert.GreaterOrEqual(firstPreparationSteps, 31, "Actual cold preparation must yield between loader/source stages.");
            Assert.AreEqual(((Array)Member(Member(idle, "Binding"), "files")).Length, firstVerifiedFiles);
            string movie = Path.Combine(folder, "home33-motion"); Directory.CreateDirectory(movie);
            var samples = new List<object>(); var poses = new HashSet<int>(); var images = new HashSet<string>();
            int captured = 0, wraps = 0, previousPose = -1;
            double started = Time.realtimeSinceStartupAsDouble, next = started;
            RenderTexture? previous = RenderTexture.active;
            var pixels = new Texture2D(width, height, TextureFormat.RGB24, false);
            try
            {
                while (Time.realtimeSinceStartupAsDouble - started < 10d)
                {
                    yield return null;
                    double now = Time.realtimeSinceStartupAsDouble;
                    if (now < next) continue;
                    next = now + 1d / 30d;
                    Assert.IsTrue((bool)Member(idle, "IsReady"), (string)Member(idle, "FailureDetails"));
                    Assert.AreEqual(lockedSize, framingCamera.orthographicSize, "No idle zoom.");
                    Assert.AreEqual(lockedPosition, framingCamera.transform.position, "No idle pan.");
                    Assert.AreEqual(lockedRotation, framingCamera.transform.rotation, "No idle orbit.");
                    int pose = (int)Member(idle, "Ordinal");
                    if (previousPose > pose) wraps++;
                    previousPose = pose; poses.Add(pose);
                    camera.Render(); RenderTexture.active = target;
                    pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0); pixels.Apply();
                    byte[] bytes = pixels.EncodeToPNG();
                    string file = "frame-" + captured.ToString("D4") + ".png";
                    using (var stream = new FileStream(Path.Combine(movie, file), FileMode.CreateNew))
                        stream.Write(bytes, 0, bytes.Length);
                    string digest;
                    using (var sha = SHA256.Create()) digest = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
                    images.Add(digest);
                    samples.Add(new { file, elapsed_seconds = now - started, ordinal = pose, sha256 = digest,
                        actor_frame_ms = Member(idle, "LastFrameMilliseconds"),
                        decode_ms = Member(idle, "LastDecodeMilliseconds"), upload_ms = Member(idle, "LastUploadMilliseconds"),
                        actor_managed_allocated_bytes = Member(idle, "LastFrameAllocatedBytes"),
                        rendering_api = SystemInfo.graphicsDeviceType.ToString() });
                    captured++;
                }
            }
            finally { RenderTexture.active = previous; UnityEngine.Object.Destroy(pixels); }
            WriteNew(Path.Combine(movie, "frames.json"), new {
                source = "Actual Home Canvas frames and actual unscaled realtime; encode variable durations from samples",
                samples, captured, distinct_poses = poses.Count, distinct_images = images.Count, wraps,
                nominal_window_seconds = 10,
                framing = new { union_min = new { x = framingUnion.min.x, y = framingUnion.min.y, z = framingUnion.min.z },
                    union_max = new { x = framingUnion.max.x, y = framingUnion.max.y, z = framingUnion.max.z },
                    orthographic_size = lockedSize, aspect = framingCamera.aspect,
                    projected_union_height_fraction = framingUnion.size.y / (2f * lockedSize),
                    projected_union_width_fraction = framingUnion.size.x / (2f * lockedSize * framingCamera.aspect),
                    camera_position = new { x = lockedPosition.x, y = lockedPosition.y, z = lockedPosition.z },
                    camera_rotation = new { x = lockedRotation.x, y = lockedRotation.y, z = lockedRotation.z, w = lockedRotation.w },
                    actual_visible_silhouette_fraction = "REVIEW_ACTUAL_FRAMES_NOT_INFERRED_FROM_CONSERVATIVE_UNION" },
                normal_working_bytes = Member(idle, "NormalWorkingBytes"),
                normal_compressed_disk_bytes = Member(idle, "CompressedNormalDiskBytes"),
                capture_cost_excluded_from_actor_frame_timing = true, device_performance = "NOT_RUN", art_acceptance = "PENDING" });
            Assert.GreaterOrEqual(poses.Count, 30); Assert.GreaterOrEqual(images.Count, 30);
            Assert.GreaterOrEqual(wraps, 2, "Actual ten-second capture must include two four-second loop boundaries.");

            Invoke(idle, "OnApplicationPause", true);
            long pausedFrames = (long)Member(idle, "RenderedFrames"); int pausedPose = (int)Member(idle, "Ordinal");
            yield return new WaitForSecondsRealtime(.2f);
            Assert.AreEqual(pausedFrames, Member(idle, "RenderedFrames")); Assert.AreEqual(pausedPose, Member(idle, "Ordinal"));
            Invoke(idle, "OnApplicationPause", false);
            Invoke(hq, "ConfigureReducedEffects", true); yield return Stable();
            Assert.AreEqual(0, Member(idle, "Ordinal"));
            long reducedFrames = (long)Member(idle, "RenderedFrames");
            yield return new WaitForSecondsRealtime(.2f); Assert.AreEqual(reducedFrames, Member(idle, "RenderedFrames"));
            Invoke(hq, "ConfigureReducedEffects", false);
            long preparationsBeforeWarm = (long)Member(idle, "ModelPreparationCount");
            long installsBeforeWarm = (long)Member(idle, "PackageInstallCount");
            long targetsBeforeWarm = (long)Member(idle, "TargetAllocationCount");
            long reusesBeforeWarm = (long)Member(idle, "WarmReuseCount");
            object actorBeforeWarm = Member(idle, "actor");
            Invoke(hq, "SetActivityPresentation", true); yield return null;
            Assert.IsTrue((bool)Member(idle, "WarmCacheHeld"));
            Assert.IsTrue((bool)Member(idle, "HasOwnedRig"));
            Assert.IsFalse(((GameObject)Member(idle, "stage")).activeSelf);
            Assert.IsFalse(((Camera)Member(idle, "camera33")).enabled);
            Assert.IsFalse(heroPreview!.GetComponent<UnityEngine.UI.RawImage>().enabled);
            long hiddenFrames = (long)Member(idle, "RenderedFrames");
            double retainedDeadline = (double)Member(idle, "warmUntil");
            Invoke(idle, "Show", false); // Repeated hidden render notifications must not extend the cache.
            Assert.AreEqual(retainedDeadline, Member(idle, "warmUntil"));
            yield return new WaitForSecondsRealtime(.2f);
            Assert.AreEqual(hiddenFrames, Member(idle, "RenderedFrames"));
            long warmStarted = System.Diagnostics.Stopwatch.GetTimestamp();
            Invoke(hq, "SetActivityPresentation", false);
            double warmReturnMilliseconds = (System.Diagnostics.Stopwatch.GetTimestamp() - warmStarted) *
                1000d / System.Diagnostics.Stopwatch.Frequency;
            bool readyInReturnCall = (bool)Member(idle, "IsReady");
            // Write the transition even on failure; do not yield/settle before the immediate assertion.
            WriteNew(Path.Combine(folder, "home35-warm-return.json"), new {
                ready_in_return_call = readyInReturnCall,
                loading_stage = Member(idle, "LoadingStage"), warm_cache_held = Member(idle, "WarmCacheHeld"),
                shown = Member(idle, "shown"), paused = Member(idle, "paused"),
                cached_frame_ready = Member(idle, "cachedFrameReady"),
                required_retry = Member(idle, "RequiresExplicitRetry"), failure = Member(idle, "FailureDetails"),
                models_before = preparationsBeforeWarm, models_after = Member(idle, "ModelPreparationCount"),
                installs_before = installsBeforeWarm, installs_after = Member(idle, "PackageInstallCount"),
                targets_before = targetsBeforeWarm, targets_after = Member(idle, "TargetAllocationCount"),
                reuse_before = reusesBeforeWarm, reuse_after = Member(idle, "WarmReuseCount"),
                same_actor = ReferenceEquals(actorBeforeWarm, idle.GetType().GetField("actor", Instance)!.GetValue(idle)),
                target_width = Member(idle, "width"), target_height = Member(idle, "height"),
                return_call_ms = warmReturnMilliseconds,
                frame_still_hidden = !heroPreview!.GetComponent<UnityEngine.UI.RawImage>().enabled,
                device = false, phone_latency_estimate_not_measurement = "owner10-30seconds separate" });
            Assert.IsTrue(readyInReturnCall, "The verified cached frame is available in the return call.");
            Assert.AreSame(actorBeforeWarm, Member(idle, "actor"));
            Assert.AreEqual(preparationsBeforeWarm, Member(idle, "ModelPreparationCount"));
            Assert.AreEqual(installsBeforeWarm, Member(idle, "PackageInstallCount"));
            Assert.AreEqual(targetsBeforeWarm, Member(idle, "TargetAllocationCount"));
            Assert.AreEqual(reusesBeforeWarm + 1, Member(idle, "WarmReuseCount"));
            yield return Stable();

            // Actual transient Home layout changes may replace the RT, never the verified model.
            var previewRect = heroPreview.GetComponent<RectTransform>();
            Vector2 priorSize = previewRect.sizeDelta;
            previewRect.sizeDelta = new Vector2(priorSize.x - 12f, priorSize.y);
            Invoke(idle, "Show", true);
            Assert.AreSame(actorBeforeWarm, Member(idle, "actor"));
            Assert.AreEqual(preparationsBeforeWarm, Member(idle, "ModelPreparationCount"));
            Assert.AreEqual(targetsBeforeWarm + 1, Member(idle, "TargetAllocationCount"));
            previewRect.sizeDelta = priorSize; Invoke(idle, "Show", true); yield return Stable();
            Assert.AreEqual(preparationsBeforeWarm, Member(idle, "ModelPreparationCount"));

            // Move only the existing private deadline in this synthetic fixture, not a long sleep.
            Invoke(hq, "SetActivityPresentation", true);
            idle.GetType().GetField("warmUntil", Instance)!.SetValue(idle, Time.realtimeSinceStartupAsDouble - 1d);
            yield return null; yield return null;
            Assert.IsFalse((bool)Member(idle, "HasOwnedRig")); Assert.IsFalse((bool)Member(idle, "HasOwnedTarget"));
            Assert.IsFalse((bool)Member(idle, "HasOwnedCamera"));
            long expiredStarted = System.Diagnostics.Stopwatch.GetTimestamp();
            Invoke(hq, "SetActivityPresentation", false);
            double expiredReturnCallMs = (System.Diagnostics.Stopwatch.GetTimestamp() - expiredStarted) *
                1000d / System.Diagnostics.Stopwatch.Frequency;
            Assert.AreEqual(0L, Member(idle, "PreparationStepCount"), "Return call must not run the cold loader chain synchronously.");
            Assert.IsFalse((bool)Member(idle, "IsReady"));
            for (int i = 0; i < 1800 && !(bool)Member(idle, "IsReady"); i++) yield return null;
            Assert.IsTrue((bool)Member(idle, "IsReady"));
            long expiredSteps = (long)Member(idle, "PreparationStepCount");
            double expiredElapsedMs = (double)Member(idle, "LastPreparationElapsedMilliseconds");
            double expiredMaximumStepMs = (double)Member(idle, "MaximumPreparationStepMilliseconds");
            Assert.GreaterOrEqual(expiredSteps, 31);
            Assert.AreEqual(preparationsBeforeWarm + 1, Member(idle, "ModelPreparationCount"));
            Invoke(hq, "SetActivityPresentation", true);
            Assert.IsTrue((bool)Member(idle, "WarmCacheHeld"));
            Invoke(idle, "OnLowMemory");
            Assert.IsFalse((bool)Member(idle, "HasOwnedRig"));
            Invoke(hq, "SetActivityPresentation", false);
            for (int i = 0; i < 1800 && !(bool)Member(idle, "IsReady"); i++) yield return null;
            Assert.IsTrue((bool)Member(idle, "IsReady"));
            Assert.AreEqual(installsBeforeWarm + 1, Member(idle, "PackageInstallCount"), "Low-memory eviction invalidates package-cache readiness.");
            Assert.AreEqual(((Array)Member(Member(idle, "Binding"), "files")).Length, Member(idle, "LastPackageFilesVerified"));
            int lowMemoryPackageSteps = (int)Member(idle, "LastPackageStepCalls");
            int lowMemoryCachedFiles = (int)Member(idle, "LastPackageCachedFiles");
            // Cancel a real incremental cold preparation before its final GPU allocation.
            Invoke(heroPreview, "HideAndRelease"); Invoke(hq, "SetActivityPresentation", false);
            Assert.IsFalse((bool)Member(idle, "IsReady"));
            yield return null;
            Invoke(hq, "SetActivityPresentation", true); yield return null;
            Assert.IsFalse((bool)Member(idle, "HasOwnedRig"));
            Assert.IsFalse((bool)Member(idle, "HasOwnedTarget"));
            Invoke(hq, "SetActivityPresentation", false);
            for (int i = 0; i < 1800 && !(bool)Member(idle, "IsReady"); i++) yield return null;
            Assert.IsTrue((bool)Member(idle, "IsReady"));
            // This is the unchanged hard boundary called by an actual profile switch/owner teardown.
            Invoke(heroPreview, "HideAndRelease");
            Assert.IsFalse((bool)Member(idle, "HasOwnedRig")); Assert.IsFalse((bool)Member(idle, "WarmCacheHeld"));
            Invoke(hq, "SetActivityPresentation", false);
            for (int i = 0; i < 1800 && !(bool)Member(idle, "IsReady"); i++) yield return null;
            Assert.IsTrue((bool)Member(idle, "IsReady"));
            Invoke(idle, "InjectFailureOnceForTests");
            for (int i = 0; i < 300 && !(bool)Member(idle, "RequiresExplicitRetry"); i++) yield return null;
            Assert.IsTrue((bool)Member(idle, "RequiresExplicitRetry"));
            Assert.IsFalse((bool)Member(idle, "HasOwnedRig"));
            for (int i = 0; i < 300 && !(bool)Member(heroPreview!, "IsReady"); i++) yield return null;
            Assert.AreEqual("static_neutral_fullbody", Member(heroPreview!, "PresentationMode"));
            string failure = (string)Member(idle, "FailureDetails");
            Click(HqButton("Retry"));
            for (int i = 0; i < 1800 && !(bool)Member(idle, "IsReady"); i++) yield return null;
            Assert.IsTrue((bool)Member(idle, "IsReady"));
            Assert.IsFalse((bool)Member(idle, "RequiresExplicitRetry"));
            WriteNew(Path.Combine(folder, "home33-lifecycle.json"), new {
                pause_freezes_actual_frames = true, reduced_effects_hold_first_pose = true,
                hidden_navigation_retains_one_inactive_actor = true, warm_return_ready_same_call = true,
                hidden_frames_unchanged = true, deadline_not_extended = true,
                warm_return_call_ms = warmReturnMilliseconds,
                first_open_preparation = new { steps = firstPreparationSteps, cpu_ms = firstPreparationCpuMs,
                    elapsed_ms = firstPreparationElapsedMs, maximum_step_ms = firstMaximumStepMs,
                    maximum_step_ordinal = firstMaximumStepOrdinal,
                    package_elapsed_ms = firstPackageElapsedMs, package_maximum_step_ms = firstPackageMaximumStepMs,
                    package_step_calls = firstPackageSteps, verified_files = firstVerifiedFiles },
                expired_return_preparation = new { return_call_ms = expiredReturnCallMs, steps = expiredSteps,
                    elapsed_ms = expiredElapsedMs, maximum_step_ms = expiredMaximumStepMs },
                low_memory_return = new { package_step_calls = lowMemoryPackageSteps, cached_files_SHA_verified = lowMemoryCachedFiles },
                cold_cancellation_releases_partial_resources = true,
                old_source_model_preparations_per_return = 1, new_measured_warm_model_preparations = 0,
                new_measured_warm_package_installs = 0, new_measured_warm_RT_allocations = 0,
                resize_preserves_model = true, expiry_releases_resources = true,
                hidden_low_memory_evicts = true, hard_profile_owner_boundary_releases = true,
                total_model_preparations = Member(idle, "ModelPreparationCount"),
                last_model_prepare_ms = Member(idle, "LastModelPreparationMilliseconds"),
                injected_failure = failure, static_fallback_verified = true, explicit_retry_recovers = true,
                source_mode = Member(heroPreview!, "PresentationMode"), device = false });
            Invoke(hq, "ConfigureReducedEffects", false);
            yield return Stable();
        }
    }
}
#endif
