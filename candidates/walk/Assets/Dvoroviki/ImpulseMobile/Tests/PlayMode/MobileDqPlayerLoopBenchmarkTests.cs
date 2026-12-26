#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.Rendering;
using UnityEngine.TestTools;

namespace Dvoroviki.ImpulseMobile.Tests.PlayMode
{
    public sealed class MobileDqPlayerLoopBenchmarkTests
    {
        private const string PackagePin =
            "a1f99b7fba255f17ccb0d1850a458f35a67b4e14a2176c97915d701457c6f4f3";
        private const string CorrectivePin =
            "90d35f695fe6a212ac61ed4c7393b39414d5900b9d5c999c7557d1962b068874";

        [UnityTest]
        public IEnumerator LbsAndDqUseSeparatePlayerLoopFramesWithVisibleChangingPoses()
        {
            string packageRoot = RequiredAbsolute("DV_IMPULSE_MOBILE_PACKAGE_ROOT");
            string correctiveRoot = RequiredAbsolute("DV_IMPULSE_FIDELITY_CORRECTIVE_ROOT");
            string output = OwnedOutput();
            Assert.AreEqual(PackagePin, Environment.GetEnvironmentVariable(
                "DV_IMPULSE_MOBILE_MANIFEST_SHA256"));
            Assert.IsFalse(Directory.Exists(output));
            long inputStart = Stopwatch.GetTimestamp();
            MobilePosePackage poses = MobilePoseLoader.LoadInterchange(packageRoot, PackagePin);
            using MobileGeometryPackage geometry = MobileGeometryReader.Open(packageRoot, PackagePin);
            var sources = new MobileMeshSource[25];
            for (int index = 0; index < sources.Length; index++)
                sources[index] = MobileMeshSourceReader.Load(geometry, index);
            MobileSparseTrianglePatch patch = MobileSparseTrianglePatch.Open(
                correctiveRoot, CorrectivePin, geometry, sources[0]);
            long inputReady = Stopwatch.GetTimestamp();
            Shader? shader = Shader.Find("Dvoroviki/ImpulseMobile/DualQuaternionDiagnostic");
            Assert.IsNotNull(shader);
            Assert.IsTrue(shader!.isSupported);

            var lbsRoot = new GameObject("MOBILE001LbsPlayerLoop");
            var dqRoot = new GameObject("MOBILE001DqPlayerLoop");
            var cameraObject = new GameObject("MOBILE001PlayerLoopCamera", typeof(Camera));
            var lightObject = new GameObject("MOBILE001PlayerLoopLight", typeof(Light));
            Material? material = null;
            MobileDiagnosticMaterialOwner? materialOwner = null;
            RenderTexture? target = null;
            Texture2D? pixels = null;
            MobileSkinnedPrototype? lbs = null;
            MobileDqPrototype? dq = null;
            try
            {
                materialOwner = new MobileDiagnosticMaterialOwner(shader!,
                    new Color(0.68f, 0.79f, 0.94f, 1f));
                material = materialOwner.Material;
                long lbsBuildStart = Stopwatch.GetTimestamp();
                lbs = new MobileSkinnedPrototype(poses, sources, lbsRoot.transform, material);
                long lbsBuildEnd = Stopwatch.GetTimestamp();
                dq = new MobileDqPrototype(poses, sources, dqRoot.transform, material, patch);
                long dqBuildEnd = Stopwatch.GetTimestamp();
                Assert.AreEqual(25, lbs.MeshCount);
                Assert.AreEqual(25, dq.MeshCount);
                Bounds body = TightBounds(lbs.Renderer(0).sharedMesh.vertices);
                float distance = Mathf.Max(3f, body.size.magnitude * 1.5f);
                Camera camera = cameraObject.GetComponent<Camera>();
                camera.enabled = false;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(0.025f, 0.035f, 0.055f);
                camera.orthographic = true;
                camera.orthographicSize = Mathf.Max(body.extents.y, body.extents.x) * 1.4f;
                camera.nearClipPlane = 0.01f;
                camera.farClipPlane = 10000f;
                camera.transform.position = body.center + new Vector3(0f, 0f, distance);
                camera.transform.LookAt(body.center);
                target = new RenderTexture(512, 512, 24, RenderTextureFormat.ARGB32);
                Assert.IsTrue(target.Create());
                camera.targetTexture = target;
                pixels = new Texture2D(512, 512, TextureFormat.RGB24, false);
                Light light = lightObject.GetComponent<Light>();
                light.type = LightType.Directional;
                light.intensity = 1.4f;
                light.transform.rotation = Quaternion.Euler(38f, -25f, 0f);

                var lbsPose = new double[120];
                var lbsTransform = new double[120];
                var lbsCall = new double[120];
                var dqPalette = new double[120];
                var dqBuffer = new double[120];
                var dqPatch = new double[120];
                var dqCall = new double[120];
                var dqIndexBytes = new int[120];
                var dqIndexCalls = new int[120];
                var lbsHeap = new long[120];
                var dqHeap = new long[120];
                var lbsProfiler = new long[120];
                var dqProfiler = new long[120];
                var lbsGen0 = new int[120];
                var dqGen0 = new int[120];
                var lbsGpu = new double[120];
                var dqGpu = new double[120];
                var lbsFrames = new int[120];
                var dqFrames = new int[120];

                dqRoot.SetActive(false);
                lbsRoot.SetActive(true);
                for (int ordinal = 0; ordinal < 120; ordinal++)
                {
                    lbsFrames[ordinal] = Time.frameCount;
                    long started = Stopwatch.GetTimestamp();
                    MobileSkinnedFrameTiming phase = lbs.ApplyFrame(ordinal);
                    camera.Render();
                    long finished = Stopwatch.GetTimestamp();
                    lbsPose[ordinal] = phase.PoseMilliseconds;
                    lbsTransform[ordinal] = phase.TransformMilliseconds;
                    lbsCall[ordinal] = Milliseconds(started, finished);
                    lbsHeap[ordinal] = GC.GetTotalMemory(false);
                    lbsProfiler[ordinal] = Profiler.GetTotalAllocatedMemoryLong();
                    lbsGen0[ordinal] = GC.CollectionCount(0);
                    TryCaptureGpu();
                    yield return null;
                    Assert.Greater(Time.frameCount, lbsFrames[ordinal],
                        "Each measured pose must advance the Unity PlayerLoop.");
                    lbsGpu[ordinal] = LatestGpuSample();
                }
                lbsRoot.SetActive(false);
                dqRoot.SetActive(true);
                for (int ordinal = 0; ordinal < 120; ordinal++)
                {
                    dqFrames[ordinal] = Time.frameCount;
                    long started = Stopwatch.GetTimestamp();
                    MobileDqFrameTiming phase = dq.ApplyFrame(ordinal);
                    camera.Render();
                    long finished = Stopwatch.GetTimestamp();
                    dqPalette[ordinal] = phase.PaletteMilliseconds;
                    dqBuffer[ordinal] = phase.BufferMilliseconds;
                    dqPatch[ordinal] = phase.Triangles.Milliseconds;
                    dqIndexBytes[ordinal] = phase.Triangles.SubmittedIndexBytes;
                    dqIndexCalls[ordinal] = phase.Triangles.SetIndexCalls;
                    dqCall[ordinal] = Milliseconds(started, finished);
                    dqHeap[ordinal] = GC.GetTotalMemory(false);
                    dqProfiler[ordinal] = Profiler.GetTotalAllocatedMemoryLong();
                    dqGen0[ordinal] = GC.CollectionCount(0);
                    Assert.LessOrEqual(dqIndexBytes[ordinal], 12000,
                        "Only the bounded index patch may be uploaded.");
                    TryCaptureGpu();
                    yield return null;
                    Assert.Greater(Time.frameCount, dqFrames[ordinal],
                        "Each measured DQ pose must advance the Unity PlayerLoop.");
                    dqGpu[ordinal] = LatestGpuSample();
                }
                Directory.CreateDirectory(output);
                WriteTextNew(Path.Combine(output, "playerloop-metrics.json"),
                    MetricsJson(inputStart, inputReady, lbsBuildStart, lbsBuildEnd,
                        dqBuildEnd, lbsPose, lbsTransform, lbsCall, dqPalette,
                        dqBuffer, dqPatch, dqCall, dqIndexBytes, dqIndexCalls,
                        lbsHeap, dqHeap, lbsProfiler, dqProfiler, lbsGen0, dqGen0,
                        lbsGpu, dqGpu, lbsFrames, dqFrames));

                string[] lbsFingerprints = new string[120];
                string[] dqFingerprints = new string[120];
                int[] lbsDrawFrames = new int[120];
                int[] dqDrawFrames = new int[120];
                dqRoot.SetActive(false);
                lbsRoot.SetActive(true);
                for (int ordinal = 0; ordinal < 120; ordinal++)
                {
                    lbsDrawFrames[ordinal] = Time.frameCount;
                    lbs.ApplyFrame(ordinal);
                    camera.Render();
                    yield return null;
                    Assert.Greater(Time.frameCount, lbsDrawFrames[ordinal]);
                    lbsFingerprints[ordinal] = Fingerprint(target, pixels,
                        SelectedCapturePath(output, "lbs", ordinal));
                }
                lbsRoot.SetActive(false);
                dqRoot.SetActive(true);
                for (int ordinal = 0; ordinal < 120; ordinal++)
                {
                    dqDrawFrames[ordinal] = Time.frameCount;
                    dq.ApplyFrame(ordinal);
                    camera.Render();
                    yield return null;
                    Assert.Greater(Time.frameCount, dqDrawFrames[ordinal]);
                    dqFingerprints[ordinal] = Fingerprint(target, pixels,
                        SelectedCapturePath(output, "dq", ordinal));
                }
                int lbsDistinct = new HashSet<string>(lbsFingerprints).Count;
                int dqDistinct = new HashSet<string>(dqFingerprints).Count;
                int lbsAdjacent = AdjacentChanges(lbsFingerprints);
                int dqAdjacent = AdjacentChanges(dqFingerprints);
                Assert.Greater(lbsDistinct, 10,
                    "The actual skinned draw path must change across poses.");
                Assert.Greater(dqDistinct, 10,
                    "The actual DQ draw path must change across poses.");
                Assert.Greater(lbsAdjacent, 10);
                Assert.Greater(dqAdjacent, 10);
                dqRoot.SetActive(false);
                lbsRoot.SetActive(true);
                lbs.ApplyFrame(36);
                camera.Render();
                yield return null;
                string lbsRepeat = Fingerprint(target, pixels, null);
                Assert.AreEqual(lbsFingerprints[36], lbsRepeat,
                    "Returning to ordinal 37 must reproduce the actual skinned draw.");
                lbsRoot.SetActive(false);
                dqRoot.SetActive(true);
                dq.ApplyFrame(36);
                camera.Render();
                yield return null;
                string dqRepeat = Fingerprint(target, pixels, null);
                Assert.AreEqual(dqFingerprints[36], dqRepeat,
                    "Returning to ordinal 37 must reproduce the DQ and sparse-index draw.");
                WriteTextNew(Path.Combine(output, "draw-pose-verification.json"),
                    "{\"state\":\"ACTUAL_RENDER_TARGET_AFTER_SEPARATE_PLAYERLOOP_FRAMES\"," +
                    "\"sample_stride_pixels\":4,\"frames_per_variant\":120," +
                    "\"lbs_distinct\":" + lbsDistinct + ",\"dq_distinct\":" + dqDistinct +
                    ",\"lbs_adjacent_changes\":" + lbsAdjacent +
                    ",\"dq_adjacent_changes\":" + dqAdjacent +
                    ",\"lbs_repeat_ordinal37_equal\":true," +
                    "\"dq_repeat_ordinal37_equal\":true" +
                    ",\"lbs_fingerprints\":[" + Quoted(lbsFingerprints) + "]," +
                    "\"dq_fingerprints\":[" + Quoted(dqFingerprints) + "]," +
                    "\"lbs_playerloop_frame_ids\":[" + string.Join(",", lbsDrawFrames) + "]," +
                    "\"dq_playerloop_frame_ids\":[" + string.Join(",", dqDrawFrames) + "]}");
            }
            finally
            {
                dq?.Dispose();
                lbs?.Dispose();
                if (target != null)
                {
                    cameraObject.GetComponent<Camera>().targetTexture = null;
                    target.Release();
                    UnityEngine.Object.Destroy(target);
                }
                if (pixels != null) UnityEngine.Object.Destroy(pixels);
                materialOwner?.Dispose();
                UnityEngine.Object.Destroy(dqRoot);
                UnityEngine.Object.Destroy(lbsRoot);
                UnityEngine.Object.Destroy(cameraObject);
                UnityEngine.Object.Destroy(lightObject);
            }
            yield return null;
        }

        private static Bounds TightBounds(Vector3[] vertices)
        {
            Assert.Greater(vertices.Length, 0);
            Vector3 minimum = vertices[0];
            Vector3 maximum = vertices[0];
            foreach (Vector3 vertex in vertices)
            {
                minimum = Vector3.Min(minimum, vertex);
                maximum = Vector3.Max(maximum, vertex);
            }
            return new Bounds((minimum + maximum) * 0.5f, maximum - minimum);
        }

        private static double LatestGpuSample()
        {
            try
            {
                var timing = new FrameTiming[1];
                uint count = FrameTimingManager.GetLatestTimings(1, timing);
                return count > 0 && timing[0].gpuFrameTime > 0d ?
                    timing[0].gpuFrameTime : -1d;
            }
            catch (Exception) { return -1d; }
        }

        private static void TryCaptureGpu()
        {
            try { FrameTimingManager.CaptureFrameTimings(); }
            catch (Exception) { /* GPU timing is optional in batch mode. */ }
        }

        private static string Fingerprint(RenderTexture target, Texture2D pixels, string? pngPath)
        {
            RenderTexture? previous = RenderTexture.active;
            try
            {
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                pixels.Apply(false, false);
                Color32[] colors = pixels.GetPixels32();
                var sampled = new byte[((colors.Length + 3) / 4) * 3];
                int destination = 0;
                for (int source = 0; source < colors.Length; source += 4)
                {
                    sampled[destination++] = colors[source].r;
                    sampled[destination++] = colors[source].g;
                    sampled[destination++] = colors[source].b;
                }
                if (pngPath != null)
                {
                    byte[] png = pixels.EncodeToPNG();
                    Assert.Greater(png.Length, 1024);
                    using var file = new FileStream(pngPath, FileMode.CreateNew,
                        FileAccess.Write, FileShare.None);
                    file.Write(png, 0, png.Length);
                    file.Flush(true);
                }
                using SHA256 sha = SHA256.Create();
                return BitConverter.ToString(sha.ComputeHash(sampled))
                    .Replace("-", string.Empty).ToLowerInvariant();
            }
            finally { RenderTexture.active = previous; }
        }

        private static string? SelectedCapturePath(string output, string variant, int ordinal)
        {
            if (ordinal != 0 && ordinal != 36 && ordinal != 57 &&
                ordinal != 82 && ordinal != 119) return null;
            return Path.Combine(output, variant + "-frame-" +
                (ordinal + 1).ToString("D3") + ".png");
        }

        private static int AdjacentChanges(string[] values)
        {
            int changes = 0;
            for (int index = 1; index < values.Length; index++)
                if (values[index] != values[index - 1]) changes++;
            return changes;
        }

        private static string MetricsJson(long inputStart, long inputReady,
            long lbsBuildStart, long lbsBuildEnd, long dqBuildEnd,
            double[] lbsPose, double[] lbsTransform, double[] lbsCall,
            double[] dqPalette, double[] dqBuffer, double[] dqPatch, double[] dqCall,
            int[] dqIndexBytes, int[] dqIndexCalls, long[] lbsHeap, long[] dqHeap,
            long[] lbsProfiler, long[] dqProfiler, int[] lbsGen0, int[] dqGen0,
            double[] lbsGpu, double[] dqGpu, int[] lbsFrames, int[] dqFrames)
        {
            return "{\"state\":\"SEPARATE_PLAYERLOOP_CPU_SUBMISSION_NOT_DEVICE_FPS\"," +
                "\"frames_per_variant\":120,\"same_camera_light_shader\":true," +
                "\"gpu_samples_may_include_other_editor_work\":true," +
                "\"dq_palette_upload_bytes_per_frame\":1312," +
                "\"startup_input_ms\":" + Number(Milliseconds(inputStart, inputReady)) + "," +
                "\"startup_lbs_mesh_ms\":" + Number(Milliseconds(lbsBuildStart, lbsBuildEnd)) + "," +
                "\"startup_dq_mesh_ms\":" + Number(Milliseconds(lbsBuildEnd, dqBuildEnd)) + "," +
                "\"lbs_cpu_call_median_ms\":" + Number(Percentile(lbsCall, 0.5)) + "," +
                "\"lbs_cpu_call_p95_ms\":" + Number(Percentile(lbsCall, 0.95)) + "," +
                "\"dq_cpu_call_median_ms\":" + Number(Percentile(dqCall, 0.5)) + "," +
                "\"dq_cpu_call_p95_ms\":" + Number(Percentile(dqCall, 0.95)) + "," +
                "\"dq_patch_median_ms\":" + Number(Percentile(dqPatch, 0.5)) + "," +
                "\"dq_patch_p95_ms\":" + Number(Percentile(dqPatch, 0.95)) + "," +
                "\"dq_index_bytes_max\":" + dqIndexBytes.Max() + "," +
                "\"dq_index_calls_max\":" + dqIndexCalls.Max() + "," +
                "\"lbs_gpu_sample_count\":" + lbsGpu.Count(value => value > 0d) + "," +
                "\"dq_gpu_sample_count\":" + dqGpu.Count(value => value > 0d) + "," +
                "\"lbs_pose_ms\":[" + Numbers(lbsPose) + "]," +
                "\"lbs_transform_ms\":[" + Numbers(lbsTransform) + "]," +
                "\"lbs_cpu_call_ms\":[" + Numbers(lbsCall) + "]," +
                "\"dq_palette_ms\":[" + Numbers(dqPalette) + "]," +
                "\"dq_buffer_ms\":[" + Numbers(dqBuffer) + "]," +
                "\"dq_patch_ms\":[" + Numbers(dqPatch) + "]," +
                "\"dq_cpu_call_ms\":[" + Numbers(dqCall) + "]," +
                "\"dq_index_bytes\":[" + string.Join(",", dqIndexBytes) + "]," +
                "\"dq_index_calls\":[" + string.Join(",", dqIndexCalls) + "]," +
                "\"lbs_heap_bytes\":[" + string.Join(",", lbsHeap) + "]," +
                "\"dq_heap_bytes\":[" + string.Join(",", dqHeap) + "]," +
                "\"lbs_profiler_bytes\":[" + string.Join(",", lbsProfiler) + "]," +
                "\"dq_profiler_bytes\":[" + string.Join(",", dqProfiler) + "]," +
                "\"lbs_gen0\":[" + string.Join(",", lbsGen0) + "]," +
                "\"dq_gen0\":[" + string.Join(",", dqGen0) + "]," +
                "\"lbs_gpu_samples_ms\":[" + Numbers(lbsGpu) + "]," +
                "\"dq_gpu_samples_ms\":[" + Numbers(dqGpu) + "]," +
                "\"lbs_playerloop_frame_ids\":[" + string.Join(",", lbsFrames) + "]," +
                "\"dq_playerloop_frame_ids\":[" + string.Join(",", dqFrames) + "]}";
        }

        private static double Milliseconds(long start, long end) =>
            (end - start) * 1000d / Stopwatch.Frequency;

        private static double Percentile(double[] values, double quantile)
        {
            double[] sorted = (double[])values.Clone();
            Array.Sort(sorted);
            return sorted[(int)Math.Ceiling((sorted.Length - 1) * quantile)];
        }

        private static string Numbers(double[] values) =>
            string.Join(",", Array.ConvertAll(values, Number));

        private static string Quoted(string[] values) =>
            string.Join(",", Array.ConvertAll(values, value => "\"" + value + "\""));

        private static string Number(double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value))
                throw new InvalidDataException("Finite metric required.");
            return value.ToString("R", CultureInfo.InvariantCulture);
        }

        private static void WriteTextNew(string path, string value)
        {
            using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            byte[] bytes = new UTF8Encoding(false, true).GetBytes(value + "\n");
            file.Write(bytes, 0, bytes.Length);
            file.Flush(true);
        }

        private static string RequiredAbsolute(string name)
        {
            string? value = Environment.GetEnvironmentVariable(name);
            if (string.IsNullOrWhiteSpace(value) || !Path.IsPathFullyQualified(value))
                throw new IOException("An exact absolute input is required: " + name);
            return Path.GetFullPath(value);
        }

        private static string OwnedOutput()
        {
            string output = RequiredAbsolute("DV_IMPULSE_MOBILE_RUNTIME03_OUTPUT_ROOT");
            string repo = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            string parent = Path.Combine(repo, "builds", "DV-IMPULSE-MOBILE001-UNITY", "runtime03");
            if (!output.StartsWith(parent + Path.DirectorySeparatorChar,
                    StringComparison.OrdinalIgnoreCase))
                throw new IOException("Runtime03 output escaped the owned root.");
            return output;
        }
    }
}
