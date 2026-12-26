#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using Dvoroviki.ImpulseMotion;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.TestTools;

namespace Dvoroviki.ImpulseMobile.Tests.PlayMode
{
    // A/C/D are technical variants only; this fixture does not grant art or device acceptance.
    public sealed class MobilePhaseAlignedComparisonTests
    {
        private const string PackagePin =
            "a1f99b7fba255f17ccb0d1850a458f35a67b4e14a2176c97915d701457c6f4f3";
        private const string CorrectivePin =
            "90d35f695fe6a212ac61ed4c7393b39414d5900b9d5c999c7557d1962b068874";
        private const string PostPin =
            "46419bc5806e9e311ca62487076f465c63599fe55b0ed066c921fcd192ae8ccd";
        private const string ReferencePin =
            "27099a36e42a9734b8cb042b92a27146c0d2911105b65d13e86737de46f39fa3";

        [Serializable]
        private sealed class TimingRow
        {
            public string variant = "";
            public int ordinal;
            public int submitFrame;
            public int evaluationFrame;
            public float poseMs;
            public float transformMs;
            public float paletteMs;
            public float bufferMs;
            public float indexMs;
            public int indexBytes;
            public int indexCalls;
            public float postPreparationMs;
            public float postUploadMs;
            public int postBytes;
            public float renderSubmitMs;
            public long managedHeapBytes;
            public long profilerBytes;
            public int gen0Count;
        }

        [Serializable]
        private sealed class TimingReport
        {
            public string state = "PHASE_ALIGNED_CPU_SUBMISSION_NOT_GPU_OR_FPS";
            public string shader = "Dvoroviki/ImpulseMobile/DualQuaternionDiagnostic";
            public int framesA = 120;
            public int framesC = 120;
            public int supportedSamplesD = 6;
            public int unsupportedFramesD = 6;
            public int selectedPostCorners = 4021;
            public int postBytesPerSupportedFrame = 48252;
            public bool runtimeZeroFrameRejected;
            public long managedBeforeInput;
            public long managedAfterInput;
            public long managedAfterBuild;
            public float inputMs;
            public float buildAMs;
            public float buildCMs;
            public TimingRow[] a = Array.Empty<TimingRow>();
            public TimingRow[] c = Array.Empty<TimingRow>();
            public TimingRow[] d = Array.Empty<TimingRow>();
            public string gpu = "NOT_AVAILABLE_IN_THIS_BATCH_PROTOCOL";
            public string jobs = "NOT_SEPARATELY_MEASURED";
            public string note = "Pose submit precedes a completed PlayerLoop frame; render submit follows it. " +
                "Do not sum overlapping phases into a device frame time.";
        }

        [Serializable]
        private sealed class CaptureRecord
        {
            public string view = "";
            public string variant = "";
            public string domain = "IMPULSE_BASE_ONLY";
            public string png = "";
            public int ordinal;
            public int nativeOrdinal;
            public int poseSubmitFrame;
            public int renderFrame;
            public int sampledColors;
            public Vector3 cameraPosition;
            public Vector3 cameraFocus;
            public float orthographicSize;
            public Vector3 markerViewport;
            public bool markerInFrustum;
            public string occlusion = "NOT_PROVEN_BY_FRUSTUM_MARKER";
            public bool normalRgb;
            public bool postNormalEnabled;
        }

        [Serializable]
        private sealed class CaptureReport
        {
            public string state = "MATCHED_TECHNICAL_BASE_CAPTURES_NOT_ART_ACCEPTANCE";
            public string packageSha256 = PackagePin;
            public string correctiveSha256 = CorrectivePin;
            public string postNormalSha256 = PostPin;
            public string nativeDvmSha256 = ReferencePin;
            public string shader = "Dvoroviki/ImpulseMobile/DualQuaternionDiagnostic";
            public Vector4 baseColor = new Vector4(0.68f, 0.79f, 0.94f, 1f);
            public Vector3 lightEuler = new Vector3(38f, -25f, 0f);
            public float lightIntensity = 1.4f;
            public int renderWidth = 512;
            public int renderHeight = 512;
            public string controller = "expression4/intensity0, exact saved ordinal, frozen root";
            public string a = "settled standard-skinned LBS, static frame1 triangles";
            public string c = "DQ with exact sparse triangles, post normals OFF";
            public string d = "C plus bounded native post-normal diagnostic ON only at supported frames";
            public CaptureRecord[] captures = Array.Empty<CaptureRecord>();
            public string full25Context = "separate candidate-only coverage; DVM references Base only";
        }

        [Serializable]
        private sealed class TerminalReceipt
        {
            public string state = "PARTIAL";
            public string atUtc = "";
            public bool timingWritten;
            public bool captureReportWritten;
            public int captureEvents;
        }

        private readonly struct View
        {
            public View(string id, int ordinal, int focus, float size,
                Vector3 direction, bool includeA, bool includeD,
                bool normalRgb = false, bool secondSettledA = false)
            {
                Id = id; Ordinal = ordinal; Focus = focus; Size = size;
                Direction = direction; IncludeA = includeA; IncludeD = includeD;
                NormalRgb = normalRgb; SecondSettledA = secondSettledA;
            }
            public string Id { get; }
            public int Ordinal { get; }
            public int Focus { get; }
            public float Size { get; }
            public Vector3 Direction { get; }
            public bool IncludeA { get; }
            public bool IncludeD { get; }
            public bool NormalRgb { get; }
            public bool SecondSettledA { get; }
        }

        [UnityTest]
        public IEnumerator SettledAComparedWithCAndOptionalDOnSameSavedPose()
        {
            string packageRoot = RequiredAbsolute("DV_IMPULSE_MOBILE_PACKAGE_ROOT");
            string correctiveRoot = RequiredAbsolute("DV_IMPULSE_FIDELITY_CORRECTIVE_ROOT");
            string postRoot = RequiredAbsolute("DV_IMPULSE_POST_NORMAL_ROOT");
            string referencePath = RequiredAbsolute("DV_IMPULSE_MOTION_PRIMARY");
            string output = OwnedOutput();
            Assert.AreEqual(PackagePin, Environment.GetEnvironmentVariable(
                "DV_IMPULSE_MOBILE_MANIFEST_SHA256"));
            Assert.AreEqual(ReferencePin, Environment.GetEnvironmentVariable(
                "DV_IMPULSE_MOTION_PRIMARY_SHA256"));
            Assert.IsFalse(Directory.Exists(output));
            long managedBefore = GC.GetTotalMemory(false);
            long inputStarted = Stopwatch.GetTimestamp();
            MobilePosePackage poses = MobilePoseLoader.LoadInterchange(packageRoot, PackagePin);
            using MobileGeometryPackage geometry = MobileGeometryReader.Open(packageRoot, PackagePin);
            var sources = new MobileMeshSource[25];
            for (int index = 0; index < sources.Length; index++)
                sources[index] = MobileMeshSourceReader.Load(geometry, index);
            MobileSparseTrianglePatch triangles = MobileSparseTrianglePatch.Open(
                correctiveRoot, CorrectivePin, geometry, sources[0]);
            MobilePostNormalDiagnostic post = MobilePostNormalDiagnostic.Open(
                postRoot, PostPin, sources[0], poses);
            Assert.AreEqual(6, post.UnsupportedFrameCount);
            long inputReady = Stopwatch.GetTimestamp();
            long managedAfterInput = GC.GetTotalMemory(false);
            Shader? shader = Shader.Find("Dvoroviki/ImpulseMobile/DualQuaternionDiagnostic");
            Assert.IsNotNull(shader);
            Assert.IsTrue(shader!.isSupported);

            var aRoot = new GameObject("MOBILE001PhaseAlignedA");
            var cRoot = new GameObject("MOBILE001PhaseAlignedCAndD");
            var nativeRoot = new GameObject("MOBILE001PhaseAlignedNativeBase");
            var cameraObject = new GameObject("MOBILE001PhaseAlignedCamera", typeof(Camera));
            var lightObject = new GameObject("MOBILE001PhaseAlignedLight", typeof(Light));
            Material? material = null;
            MobileDiagnosticMaterialOwner? materialOwner = null;
            RenderTexture? target = null;
            Texture2D? pixels = null;
            MobileSkinnedPrototype? a = null;
            MobileDqPrototype? c = null;
            ImpulseMotionPreviewHost? native = null;
            StreamWriter? ledger = null;
            bool timingWritten = false;
            bool capturesWritten = false;
            var captures = new List<CaptureRecord>();
            try
            {
                Directory.CreateDirectory(output);
                ledger = new StreamWriter(new FileStream(Path.Combine(output, "capture-events.jsonl"),
                    FileMode.CreateNew, FileAccess.Write, FileShare.Read),
                    new UTF8Encoding(false, true)) { AutoFlush = true };
                materialOwner = new MobileDiagnosticMaterialOwner(shader!,
                    new Color(0.68f, 0.79f, 0.94f, 1f));
                material = materialOwner.Material;
                long aBuildStart = Stopwatch.GetTimestamp();
                a = new MobileSkinnedPrototype(poses, sources, aRoot.transform, material);
                long aBuildEnd = Stopwatch.GetTimestamp();
                c = new MobileDqPrototype(poses, sources, cRoot.transform,
                    material, triangles, post);
                long cBuildEnd = Stopwatch.GetTimestamp();
                long managedAfterBuild = GC.GetTotalMemory(false);
                c.ApplyFrame(55);
                var unsupported = Assert.Throws<MobilePackageException>(() =>
                    c.SetPostNormalDiagnosticEnabled(true));
                Assert.AreEqual(MobileLoadFailure.InvalidMask, unsupported!.Code);
                Assert.IsFalse(c.PostNormalsEnabled);
                c.ApplyFrame(0);
                Camera camera = cameraObject.GetComponent<Camera>();
                camera.enabled = false;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(0.025f, 0.035f, 0.055f);
                camera.orthographic = true;
                camera.nearClipPlane = 0.01f;
                camera.farClipPlane = 10000f;
                Bounds body = TightBounds(a.Renderer(0).sharedMesh.vertices);
                float distance = Mathf.Max(3f, body.size.magnitude * 1.5f);
                camera.orthographicSize = Mathf.Max(body.extents.y, body.extents.x) * 1.4f;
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

                var aRows = new TimingRow[120];
                var cRows = new TimingRow[120];
                int[] dOrdinals = { 0, 23, 36, 40, 57, 82 };
                var dRows = new TimingRow[dOrdinals.Length];
                cRoot.SetActive(false);
                aRoot.SetActive(true);
                for (int ordinal = 0; ordinal < 120; ordinal++)
                {
                    int submitted = Time.frameCount;
                    MobileSkinnedFrameTiming poseTiming = a.ApplyFrame(ordinal);
                    yield return null;
                    int evaluated = Time.frameCount;
                    long renderStarted = Stopwatch.GetTimestamp();
                    camera.Render();
                    long rendered = Stopwatch.GetTimestamp();
                    aRows[ordinal] = new TimingRow
                    {
                        variant = "A_SETTLED_LBS", ordinal = ordinal + 1,
                        submitFrame = submitted, evaluationFrame = evaluated,
                        poseMs = (float)poseTiming.PoseMilliseconds,
                        transformMs = (float)poseTiming.TransformMilliseconds,
                        renderSubmitMs = Milliseconds(renderStarted, rendered),
                        managedHeapBytes = GC.GetTotalMemory(false),
                        profilerBytes = Profiler.GetTotalAllocatedMemoryLong(),
                        gen0Count = GC.CollectionCount(0)
                    };
                }
                aRoot.SetActive(false);
                cRoot.SetActive(true);
                for (int ordinal = 0; ordinal < 120; ordinal++)
                {
                    int submitted = Time.frameCount;
                    MobileDqFrameTiming poseTiming = c.ApplyFrame(ordinal);
                    yield return null;
                    int evaluated = Time.frameCount;
                    long renderStarted = Stopwatch.GetTimestamp();
                    camera.Render();
                    long rendered = Stopwatch.GetTimestamp();
                    cRows[ordinal] = TimedDqRow("C_DQ_EXACT", ordinal, submitted,
                        evaluated, poseTiming, renderStarted, rendered);
                }
                c.SetPostNormalDiagnosticEnabled(true);
                for (int index = 0; index < dOrdinals.Length; index++)
                {
                    int ordinal = dOrdinals[index];
                    Assert.IsTrue(post.SupportsOrdinal(ordinal));
                    int submitted = Time.frameCount;
                    MobileDqFrameTiming poseTiming = c.ApplyFrame(ordinal);
                    yield return null;
                    int evaluated = Time.frameCount;
                    long renderStarted = Stopwatch.GetTimestamp();
                    camera.Render();
                    long rendered = Stopwatch.GetTimestamp();
                    dRows[index] = TimedDqRow("D_BOUNDED_POST_NORMAL", ordinal,
                        submitted, evaluated, poseTiming, renderStarted, rendered);
                }
                c.SetPostNormalDiagnosticEnabled(false);
                var timing = new TimingReport
                {
                    managedBeforeInput = managedBefore,
                    managedAfterInput = managedAfterInput,
                    managedAfterBuild = managedAfterBuild,
                    inputMs = Milliseconds(inputStarted, inputReady),
                    buildAMs = Milliseconds(aBuildStart, aBuildEnd),
                    buildCMs = Milliseconds(aBuildEnd, cBuildEnd),
                    runtimeZeroFrameRejected = true,
                    a = aRows, c = cRows, d = dRows
                };
                WriteNew(Path.Combine(output, "phase-metrics.json"),
                    JsonUtility.ToJson(timing, true));
                timingWritten = true;

                for (int index = 1; index < 25; index++)
                {
                    a.Renderer(index).enabled = false;
                    c.Renderer(index).enabled = false;
                }
                native = new ImpulseMotionPreviewHost();
                Assert.IsTrue(native.TryAttach(referencePath,
                    new ImpulseMotionExpectedPin(ReferencePin), out ImpulseMotionError attachError),
                    "Pinned native Base attach failed: " + attachError);
                var nativeRenderer = nativeRoot.AddComponent<MeshRenderer>();
                var nativeFilter = nativeRoot.AddComponent<MeshFilter>();
                nativeRenderer.sharedMaterial = material;
                nativeFilter.sharedMesh = native.CurrentMesh;
                nativeRoot.SetActive(false);
                aRoot.SetActive(false);
                cRoot.SetActive(false);
                var views = new[]
                {
                    new View("full-001", 0, -1, 1.4f, Vector3.forward, true, false),
                    new View("head-024", 23, 24, 0.23f, Vector3.forward, false, true, true),
                    new View("phase-036", 35, 24, 0.23f, Vector3.forward, true, false),
                    new View("profile-037", 36, 24, 0.24f,
                        new Vector3(1f, 0.08f, 0.08f), true, true, false, true),
                    new View("phase-038", 37, 24, 0.23f, Vector3.forward, true, false),
                    new View("left-hand-041", 40, 30, 0.13f,
                        new Vector3(0.5f, 0.2f, 1f), false, true),
                    new View("right-hand-041", 40, 40, 0.13f,
                        new Vector3(-0.5f, 0.2f, 1f), false, true),
                    new View("shoulder-058", 57, -2, 0.16f,
                        new Vector3(0.6f, 0.2f, 1f), true, true),
                    new View("oral-083", 82, -3, 0.1f,
                        new Vector3(0.15f, 0.1f, 1f), false, true),
                    new View("full-120", 119, -1, 1.4f, Vector3.forward, false, false)
                };
                foreach (View view in views)
                    yield return CaptureView(view, a, c, native,
                        aRoot, cRoot, nativeRoot, nativeFilter, material,
                        camera, target, pixels, body, distance, output, captures, ledger!);

                c.SetPostNormalDiagnosticEnabled(false);
                int contextSubmitted = Time.frameCount;
                c.ApplyFrame(0);
                for (int index = 1; index < 25; index++) c.Renderer(index).enabled = true;
                nativeRoot.SetActive(false);
                aRoot.SetActive(false);
                cRoot.SetActive(true);
                yield return null;
                camera.orthographicSize = Mathf.Max(body.extents.y, body.extents.x) * 1.4f;
                camera.transform.position = body.center + new Vector3(0f, 0f, distance);
                camera.transform.LookAt(body.center);
                camera.Render();
                CaptureRecord context = SaveCapture("full25-context-001", "C_FULL25_ONLY",
                    "ALL_25_MESHES_NO_NATIVE_PAIR", 0, -1, contextSubmitted,
                    Time.frameCount, camera, body.center, body.center, target, pixels,
                    output, false, false);
                captures.Add(context);
                Append(ledger!, context);
                var report = new CaptureReport { captures = captures.ToArray() };
                WriteNew(Path.Combine(output, "captures.json"),
                    JsonUtility.ToJson(report, true));
                capturesWritten = true;
                Assert.AreEqual(120, aRows.Length);
                Assert.AreEqual(120, cRows.Length);
                Assert.AreEqual(6, dRows.Length);
                Assert.Greater(captures.Count, 20);
                foreach (CaptureRecord captured in captures)
                    Assert.Greater(captured.sampledColors, 12,
                        "Saved technical surface is blank: " + captured.png);
            }
            finally
            {
                if (ledger != null) ledger.Dispose();
                if (Directory.Exists(output))
                {
                    var receipt = new TerminalReceipt
                    {
                        state = timingWritten && capturesWritten ? "COMPLETE" : "PARTIAL",
                        atUtc = DateTime.UtcNow.ToString("O"),
                        timingWritten = timingWritten,
                        captureReportWritten = capturesWritten,
                        captureEvents = captures.Count
                    };
                    WriteNew(Path.Combine(output, "terminal.json"),
                        JsonUtility.ToJson(receipt, true));
                }
                native?.Dispose();
                c?.Dispose();
                a?.Dispose();
                if (target != null)
                {
                    cameraObject.GetComponent<Camera>().targetTexture = null;
                    target.Release();
                    UnityEngine.Object.Destroy(target);
                }
                if (pixels != null) UnityEngine.Object.Destroy(pixels);
                materialOwner?.Dispose();
                UnityEngine.Object.Destroy(nativeRoot);
                UnityEngine.Object.Destroy(cRoot);
                UnityEngine.Object.Destroy(aRoot);
                UnityEngine.Object.Destroy(cameraObject);
                UnityEngine.Object.Destroy(lightObject);
            }
            yield return null;
        }

        private static IEnumerator CaptureView(View view,
            MobileSkinnedPrototype a, MobileDqPrototype c, ImpulseMotionPreviewHost native,
            GameObject aRoot, GameObject cRoot, GameObject nativeRoot, MeshFilter nativeFilter,
            Material material, Camera camera, RenderTexture target, Texture2D pixels,
            Bounds body, float distance, string output, List<CaptureRecord> captures,
            StreamWriter ledger)
        {
            c.SetPostNormalDiagnosticEnabled(false);
            c.ApplyFrame(view.Ordinal);
            a.ApplyFrame(view.Ordinal);
            Vector3 focus;
            Vector3 marker;
            if (view.Focus == -1) focus = body.center;
            else if (view.Focus == -2 || view.Focus == -3 || view.Focus == -4)
            {
                var positions = new Vector3[86374];
                c.CopySourcePositions(0, positions);
                focus = positions[view.Focus == -2 ? 16902 : view.Focus == -3 ? 85949 : 1662];
            }
            else focus = a.Renderer(0).bones[view.Focus].position;
            marker = focus;
            if (view.Id == "head-024")
            {
                var positions = new Vector3[86374];
                c.CopySourcePositions(0, positions);
                marker = positions[1662];
            }
            camera.orthographicSize = view.Focus == -1 ?
                Mathf.Max(body.extents.y, body.extents.x) * view.Size :
                Mathf.Max(0.08f, body.size.y * view.Size);
            camera.transform.position = focus + view.Direction.normalized * distance;
            camera.transform.LookAt(focus);
            Assert.IsTrue(native.TrySetTime((view.Ordinal + 0.25d) / 30d,
                out ImpulseMotionError nativeError),
                "Pinned native frame failed: " + nativeError);
            nativeFilter.sharedMesh = native.CurrentMesh;
            Assert.AreEqual(view.Ordinal, native.CurrentOrdinal);
            aRoot.SetActive(false);
            cRoot.SetActive(false);
            nativeRoot.SetActive(true);
            yield return null;
            camera.Render();
            CaptureRecord reference = SaveCapture(view.Id, "NATIVE", "IMPULSE_BASE_ONLY",
                view.Ordinal, native.CurrentOrdinal, Time.frameCount, Time.frameCount,
                camera, focus, marker, target, pixels, output, false, false);
            captures.Add(reference);
            Append(ledger, reference);
            nativeRoot.SetActive(false);

            if (view.IncludeA)
            {
                aRoot.SetActive(true);
                int submitted = Time.frameCount;
                a.ApplyFrame(view.Ordinal);
                yield return null;
                camera.Render();
                CaptureRecord aRecord = SaveCapture(view.Id, "A_SETTLED_LBS",
                    "IMPULSE_BASE_ONLY", view.Ordinal, native.CurrentOrdinal,
                    submitted, Time.frameCount, camera, focus, marker,
                    target, pixels, output, false, false);
                captures.Add(aRecord);
                Append(ledger, aRecord);
                if (view.SecondSettledA)
                {
                    yield return null;
                    camera.Render();
                    CaptureRecord repeat = SaveCapture(view.Id, "A_SETTLED2_LBS",
                        "IMPULSE_BASE_ONLY", view.Ordinal, native.CurrentOrdinal,
                        submitted, Time.frameCount, camera, focus, marker,
                        target, pixels, output, false, false);
                    captures.Add(repeat);
                    Append(ledger, repeat);
                }
                aRoot.SetActive(false);
            }
            cRoot.SetActive(true);
            int cSubmitted = Time.frameCount;
            c.ApplyFrame(view.Ordinal);
            yield return null;
            camera.Render();
            CaptureRecord cRecord = SaveCapture(view.Id, "C_DQ_EXACT",
                "IMPULSE_BASE_ONLY", view.Ordinal, native.CurrentOrdinal,
                cSubmitted, Time.frameCount, camera, focus, marker,
                target, pixels, output, false, false);
            captures.Add(cRecord);
            Append(ledger, cRecord);
            if (view.IncludeD)
            {
                int dSubmitted = Time.frameCount;
                c.SetPostNormalDiagnosticEnabled(true);
                yield return null;
                camera.Render();
                CaptureRecord dRecord = SaveCapture(view.Id, "D_POST_NORMAL",
                    "IMPULSE_BASE_ONLY", view.Ordinal, native.CurrentOrdinal,
                    dSubmitted, Time.frameCount, camera, focus, marker,
                    target, pixels, output, false, true);
                captures.Add(dRecord);
                Append(ledger, dRecord);
                c.SetPostNormalDiagnosticEnabled(false);
            }
            cRoot.SetActive(false);

            if (view.NormalRgb)
            {
                material.SetFloat("_DebugNormals", 1f);
                nativeRoot.SetActive(true);
                yield return null;
                camera.Render();
                CaptureRecord normalNative = SaveCapture(view.Id, "NATIVE_NORMAL_RGB",
                    "IMPULSE_BASE_ONLY", view.Ordinal, native.CurrentOrdinal,
                    Time.frameCount, Time.frameCount, camera, focus, marker,
                    target, pixels, output, true, false);
                captures.Add(normalNative);
                Append(ledger, normalNative);
                nativeRoot.SetActive(false);
                cRoot.SetActive(true);
                yield return null;
                camera.Render();
                CaptureRecord normalC = SaveCapture(view.Id, "C_NORMAL_RGB",
                    "IMPULSE_BASE_ONLY", view.Ordinal, native.CurrentOrdinal,
                    cSubmitted, Time.frameCount, camera, focus, marker,
                    target, pixels, output, true, false);
                captures.Add(normalC);
                Append(ledger, normalC);
                if (view.IncludeD)
                {
                    int dNormalSubmitted = Time.frameCount;
                    c.SetPostNormalDiagnosticEnabled(true);
                    yield return null;
                    camera.Render();
                    CaptureRecord normalD = SaveCapture(view.Id, "D_NORMAL_RGB",
                        "IMPULSE_BASE_ONLY", view.Ordinal, native.CurrentOrdinal,
                        dNormalSubmitted, Time.frameCount, camera, focus, marker,
                        target, pixels, output, true, true);
                    captures.Add(normalD);
                    Append(ledger, normalD);
                    c.SetPostNormalDiagnosticEnabled(false);
                }
                cRoot.SetActive(false);
                material.SetFloat("_DebugNormals", 0f);
            }
        }

        private static TimingRow TimedDqRow(string variant, int ordinal,
            int submitted, int evaluated, MobileDqFrameTiming phase,
            long renderStarted, long rendered) => new TimingRow
        {
            variant = variant, ordinal = ordinal + 1,
            submitFrame = submitted, evaluationFrame = evaluated,
            paletteMs = (float)phase.PaletteMilliseconds,
            bufferMs = (float)phase.BufferMilliseconds,
            indexMs = (float)phase.Triangles.Milliseconds,
            indexBytes = phase.Triangles.SubmittedIndexBytes,
            indexCalls = phase.Triangles.SetIndexCalls,
            postPreparationMs = (float)phase.PostNormalPreparationMilliseconds,
            postUploadMs = (float)phase.PostNormalUploadMilliseconds,
            postBytes = phase.PostNormalSubmittedBytes,
            renderSubmitMs = Milliseconds(renderStarted, rendered),
            managedHeapBytes = GC.GetTotalMemory(false),
            profilerBytes = Profiler.GetTotalAllocatedMemoryLong(),
            gen0Count = GC.CollectionCount(0)
        };

        private static CaptureRecord SaveCapture(string view, string variant,
            string domain, int ordinal, int nativeOrdinal, int submitted,
            int rendered, Camera camera, Vector3 focus, Vector3 marker,
            RenderTexture target, Texture2D pixels, string output,
            bool normalRgb, bool postEnabled)
        {
            string png = view + "-" + variant.ToLowerInvariant() + ".png";
            RenderTexture? previous = RenderTexture.active;
            int colors;
            try
            {
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                pixels.Apply(false, false);
                byte[] bytes = pixels.EncodeToPNG();
                WriteNew(Path.Combine(output, png), bytes);
                var sampled = new HashSet<int>();
                foreach (Color32 color in pixels.GetPixels32())
                    sampled.Add(color.r * 65536 + color.g * 256 + color.b);
                colors = sampled.Count;
            }
            finally { RenderTexture.active = previous; }
            Vector3 viewport = camera.WorldToViewportPoint(marker);
            return new CaptureRecord
            {
                view = view, variant = variant, domain = domain, png = png,
                ordinal = ordinal + 1, nativeOrdinal = nativeOrdinal,
                poseSubmitFrame = submitted, renderFrame = rendered,
                sampledColors = colors,
                cameraPosition = camera.transform.position,
                cameraFocus = focus,
                orthographicSize = camera.orthographicSize,
                markerViewport = viewport,
                markerInFrustum = viewport.z > 0f && viewport.x >= 0f &&
                    viewport.x <= 1f && viewport.y >= 0f && viewport.y <= 1f,
                normalRgb = normalRgb, postNormalEnabled = postEnabled
            };
        }

        private static Bounds TightBounds(Vector3[] vertices)
        {
            if (vertices.Length == 0) throw new InvalidDataException("Bounds required.");
            Vector3 minimum = vertices[0];
            Vector3 maximum = vertices[0];
            foreach (Vector3 value in vertices)
            {
                minimum = Vector3.Min(minimum, value);
                maximum = Vector3.Max(maximum, value);
            }
            return new Bounds((minimum + maximum) * 0.5f, maximum - minimum);
        }

        private static float Milliseconds(long start, long end) =>
            (float)((end - start) * 1000d / Stopwatch.Frequency);

        private static void Append(StreamWriter writer, CaptureRecord record)
        {
            writer.WriteLine(JsonUtility.ToJson(record));
            writer.Flush();
        }

        private static void WriteNew(string path, string text) =>
            WriteNew(path, new UTF8Encoding(false, true).GetBytes(text + "\n"));

        private static void WriteNew(string path, byte[] bytes)
        {
            using var file = new FileStream(path, FileMode.CreateNew,
                FileAccess.Write, FileShare.None);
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
            string output = RequiredAbsolute("DV_IMPULSE_MOBILE_FINAL_OUTPUT_ROOT");
            string repo = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            string parent = Path.Combine(repo, "builds", "DV-IMPULSE-MOBILE001-UNITY",
                "runtime03", "final-comparison");
            if (!output.StartsWith(parent + Path.DirectorySeparatorChar,
                    StringComparison.OrdinalIgnoreCase))
                throw new IOException("Final comparison output escaped the owned root.");
            return output;
        }
    }
}
