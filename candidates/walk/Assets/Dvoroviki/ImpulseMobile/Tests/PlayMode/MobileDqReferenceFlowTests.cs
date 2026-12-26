#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Dvoroviki.ImpulseMotion;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Dvoroviki.ImpulseMobile.Tests.PlayMode
{
    public sealed class MobileDqReferenceFlowTests
    {
        private const string PackagePin =
            "a1f99b7fba255f17ccb0d1850a458f35a67b4e14a2176c97915d701457c6f4f3";
        private const string CorrectivePin =
            "90d35f695fe6a212ac61ed4c7393b39414d5900b9d5c999c7557d1962b068874";
        private const string ReferencePin =
            "27099a36e42a9734b8cb042b92a27146c0d2911105b65d13e86737de46f39fa3";

        [UnityTest]
        public IEnumerator OriginalBodyDqMatches120NativeFramesAndCapturesSharedStage()
        {
            string packageRoot = RequiredAbsolute("DV_IMPULSE_MOBILE_PACKAGE_ROOT");
            string correctiveRoot = RequiredAbsolute("DV_IMPULSE_FIDELITY_CORRECTIVE_ROOT");
            string referencePath = RequiredAbsolute("DV_IMPULSE_MOTION_PRIMARY");
            string output = OwnedOutput();
            Assert.AreEqual(PackagePin, Environment.GetEnvironmentVariable(
                "DV_IMPULSE_MOBILE_MANIFEST_SHA256"));
            Assert.AreEqual(ReferencePin, Environment.GetEnvironmentVariable(
                "DV_IMPULSE_MOTION_PRIMARY_SHA256"));
            Assert.IsFalse(Directory.Exists(output));
            MobilePosePackage poses = MobilePoseLoader.LoadInterchange(packageRoot, PackagePin);
            using MobileGeometryPackage geometry = MobileGeometryReader.Open(packageRoot, PackagePin);
            var sources = new MobileMeshSource[25];
            for (int index = 0; index < sources.Length; index++)
                sources[index] = MobileMeshSourceReader.Load(geometry, index);
            MobileSparseTrianglePatch trianglePatch = MobileSparseTrianglePatch.Open(
                correctiveRoot, CorrectivePin, geometry, sources[0]);
            Shader? shader = Shader.Find("Dvoroviki/ImpulseMobile/DualQuaternionDiagnostic");
            Assert.IsNotNull(shader, "Owned diagnostic shader is required.");
            Assert.IsTrue(shader!.isSupported);

            var dqRoot = new GameObject("MOBILE001DqReferenceCandidate");
            var lbsRoot = new GameObject("MOBILE001LbsReferenceCandidate");
            var nativeRoot = new GameObject("MOBILE001NativeReferenceBase");
            var cameraObject = new GameObject("MOBILE001DqMatchedCamera", typeof(Camera));
            var lightObject = new GameObject("MOBILE001DqMatchedLight", typeof(Light));
            Material? material = null;
            MobileDiagnosticMaterialOwner? materialOwner = null;
            RenderTexture? target = null;
            MobileDqPrototype? dq = null;
            MobileSkinnedPrototype? lbs = null;
            ImpulseMotionPreviewHost? native = null;
            try
            {
                materialOwner = new MobileDiagnosticMaterialOwner(shader!,
                    new Color(0.68f, 0.79f, 0.94f, 1f));
                material = materialOwner.Material;
                dq = new MobileDqPrototype(poses, sources, dqRoot.transform,
                    material, trianglePatch);
                lbs = new MobileSkinnedPrototype(poses, sources, lbsRoot.transform, material);
                Assert.AreEqual(25, dq.MeshCount);
                Assert.AreEqual(25, lbs.MeshCount);
                Assert.IsNotNull(dq.TriangleState);
                Assert.IsTrue(ImpulseMotionReader.TryOpen(referencePath,
                    new ImpulseMotionExpectedPin(ReferencePin),
                    out ImpulseMotionReader? reference, out ImpulseMotionError openError),
                    "Pinned reference open failed: " + openError);
                double[] maxAll = new double[120];
                double[] maxProtected = new double[120];
                double[] maxHead = new double[120];
                double[] maxLeft = new double[120];
                double[] maxRight = new double[120];
                var positions = new Vector3[86374];
                byte[] mask = poses.CopyProtectedMask();
                Assert.AreEqual(positions.Length, mask.Length);
                Matrix4x4 nativeToUnity = poses.CoordinateBasis;
                int topFrame = 0;
                int topVertex = 0;
                double topError = 0d;
                int triangleHashesEqual = 0;
                using (reference!)
                {
                    for (int ordinal = 0; ordinal < 120; ordinal++)
                    {
                        ImpulseMotionFrame? decoded;
                        ImpulseMotionError readError;
                        bool accepted = ordinal == 0
                            ? reference!.TrySeek(0, out decoded, out readError)
                            : reference!.TryAdvanceOne(out decoded, out readError);
                        Assert.IsTrue(accepted,
                            "Reference frame " + (ordinal + 1) + " failed: " + readError);
                        ImpulseMotionFrame frame = decoded!;
                        dq.ApplyFrame(ordinal);
                        dq.CopySourcePositions(0, positions);
                        byte[] nativePositions = frame.PositionsFloat32x3;
                        Assert.AreEqual(positions.Length * 12, nativePositions.Length);
                        for (int vertex = 0; vertex < positions.Length; vertex++)
                        {
                            int offset = vertex * 12;
                            Vector3 nativePoint = new Vector3(
                                BitConverter.ToSingle(nativePositions, offset),
                                BitConverter.ToSingle(nativePositions, offset + 4),
                                BitConverter.ToSingle(nativePositions, offset + 8));
                            double distance = Vector3.Distance(positions[vertex],
                                nativeToUnity.MultiplyPoint3x4(nativePoint));
                            if (distance > maxAll[ordinal]) maxAll[ordinal] = distance;
                            if (distance > topError)
                            { topError = distance; topFrame = ordinal; topVertex = vertex; }
                            byte bits = mask[vertex];
                            if (bits != 0 && distance > maxProtected[ordinal])
                                maxProtected[ordinal] = distance;
                            if ((bits & 1) != 0 && distance > maxHead[ordinal])
                                maxHead[ordinal] = distance;
                            if ((bits & 2) != 0 && distance > maxLeft[ordinal])
                                maxLeft[ordinal] = distance;
                            if ((bits & 4) != 0 && distance > maxRight[ordinal])
                                maxRight[ordinal] = distance;
                        }
                        using SHA256 sha = SHA256.Create();
                        string nativeTriangleSha = BitConverter.ToString(
                            sha.ComputeHash(frame.TriangleCornersUInt32)).Replace("-", string.Empty)
                            .ToLowerInvariant();
                        if (nativeTriangleSha == trianglePatch.ExpectedTriangleSha(ordinal))
                            triangleHashesEqual++;
                        if (ordinal % 16 == 15) yield return null;
                    }
                }
                Assert.AreEqual(120, triangleHashesEqual);
                Directory.CreateDirectory(output);
                WriteTextNew(Path.Combine(output, "dq-reference-metrics.json"),
                    "{\"state\":\"CPU_DQ_REFERENCE_QUALITY_OUTSIDE_TIMED_RENDER_LOOP\"," +
                    "\"frames\":120,\"source_vertices\":86374," +
                    "\"triangle_sha_equal_frames\":" + triangleHashesEqual + "," +
                    "\"max_all\":" + Number(Max(maxAll)) + "," +
                    "\"max_protected\":" + Number(Max(maxProtected)) + "," +
                    "\"max_mask_bit1\":" + Number(Max(maxHead)) + "," +
                    "\"max_mask_bit2\":" + Number(Max(maxLeft)) + "," +
                    "\"max_mask_bit4\":" + Number(Max(maxRight)) + "," +
                    "\"top_frame\":" + (topFrame + 1) + "," +
                    "\"top_source_vertex\":" + topVertex + "," +
                    "\"max_all_by_frame\":[" + Numbers(maxAll) + "]," +
                    "\"max_protected_by_frame\":[" + Numbers(maxProtected) + "]}");
                Assert.Less(Max(maxAll), 0.00001d,
                    "DQ position residual must stay below the diagnostic gate.");

                for (int index = 1; index < 25; index++)
                {
                    dq.Renderer(index).enabled = false;
                    lbs.Renderer(index).enabled = false;
                }
                native = new ImpulseMotionPreviewHost();
                Assert.IsTrue(native.TryAttach(referencePath,
                    new ImpulseMotionExpectedPin(ReferencePin), out ImpulseMotionError attachError),
                    "Native preview attach failed: " + attachError);
                var referenceRenderer = nativeRoot.AddComponent<MeshRenderer>();
                var referenceFilter = nativeRoot.AddComponent<MeshFilter>();
                referenceRenderer.sharedMaterial = material;
                referenceFilter.sharedMesh = native.CurrentMesh;
                nativeRoot.SetActive(false);
                dqRoot.SetActive(false);
                lbsRoot.SetActive(false);

                Camera camera = cameraObject.GetComponent<Camera>();
                camera.enabled = false;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(0.025f, 0.035f, 0.055f);
                camera.orthographic = true;
                camera.nearClipPlane = 0.01f;
                camera.farClipPlane = 10000f;
                target = new RenderTexture(512, 512, 24, RenderTextureFormat.ARGB32);
                Assert.IsTrue(target.Create());
                camera.targetTexture = target;
                Light light = lightObject.GetComponent<Light>();
                light.type = LightType.Directional;
                light.intensity = 1.4f;
                light.transform.rotation = Quaternion.Euler(38f, -25f, 0f);
                Bounds body = native.CurrentMesh!.bounds;
                float cameraDistance = Mathf.Max(3f, body.size.magnitude * 1.5f);
                var captures = new List<string>();
                yield return CaptureTriplet("full-001", 0, -1, 1.4f,
                    new Vector3(0f, 0f, 1f), dq, lbs, native, dqRoot, lbsRoot,
                    nativeRoot, referenceFilter, camera, target, body, cameraDistance, output, captures);
                yield return CaptureTriplet("head-024", 23, 24, 0.23f,
                    new Vector3(0f, 0f, 1f), dq, lbs, native, dqRoot, lbsRoot,
                    nativeRoot, referenceFilter, camera, target, body, cameraDistance, output, captures);
                yield return CaptureTriplet("profile-037", 36, 24, 0.24f,
                    new Vector3(1f, 0.08f, 0.08f), dq, lbs, native, dqRoot, lbsRoot,
                    nativeRoot, referenceFilter, camera, target, body, cameraDistance, output, captures);
                yield return CaptureTriplet("left-hand-041", 40, 30, 0.13f,
                    new Vector3(0.5f, 0.2f, 1f), dq, lbs, native, dqRoot, lbsRoot,
                    nativeRoot, referenceFilter, camera, target, body, cameraDistance, output, captures);
                yield return CaptureTriplet("right-hand-041", 40, 40, 0.13f,
                    new Vector3(-0.5f, 0.2f, 1f), dq, lbs, native, dqRoot, lbsRoot,
                    nativeRoot, referenceFilter, camera, target, body, cameraDistance, output, captures);
                yield return CaptureTriplet("shoulder-058", 57, -2, 0.16f,
                    new Vector3(0.6f, 0.2f, 1f), dq, lbs, native, dqRoot, lbsRoot,
                    nativeRoot, referenceFilter, camera, target, body, cameraDistance, output, captures);
                yield return CaptureTriplet("oral-083", 82, -3, 0.1f,
                    new Vector3(0.15f, 0.1f, 1f), dq, lbs, native, dqRoot, lbsRoot,
                    nativeRoot, referenceFilter, camera, target, body, cameraDistance, output, captures);
                yield return CaptureTriplet("full-120", 119, -1, 1.4f,
                    new Vector3(0f, 0f, 1f), dq, lbs, native, dqRoot, lbsRoot,
                    nativeRoot, referenceFilter, camera, target, body, cameraDistance, output, captures);
                WriteTextNew(Path.Combine(output, "captures.json"),
                    "{\"state\":\"SELECTED_MATCHED_NATIVE_A_B_C_BASE_CAPTURES\"," +
                    "\"shader\":\"Dvoroviki/ImpulseMobile/DualQuaternionDiagnostic\"," +
                    "\"same_material_camera_light_per_triplet\":true," +
                    "\"base_color\":[0.68,0.79,0.94,1]," +
                    "\"light_euler\":[38,-25,0],\"light_intensity\":1.4," +
                    "\"render_target\":[512,512]," +
                    "\"other_24_meshes\":\"hidden for all three views\"," +
                    "\"A\":\"LBS with frame1 static indices\"," +
                    "\"B\":\"DQ with frame1 static indices; selected shoulder/oral views\"," +
                    "\"C\":\"DQ with exact sparse indices\"," +
                    "\"normal_rgb\":\"native vs C, localized vertex1662 frame24\"," +
                    "\"oral_surface_occlusion\":\"NOT_PROVEN_BY_FRUSTUM_MARKER\"," +
                    "\"views\":[" + string.Join(",", captures) + "]}");

                // Release the reference fixture before the independent PlayerLoop benchmark.
                nativeRoot.SetActive(false);
                lbsRoot.SetActive(false);
                dqRoot.SetActive(false);
                native.Dispose();
                native = null;
                dq.Dispose();
                dq = null;
                lbs.Dispose();
                lbs = null;
                camera.targetTexture = null;
                target.Release();
                UnityEngine.Object.Destroy(target);
                target = null;
                materialOwner.Dispose();
                materialOwner = null;
                material = null;
                yield return null;
                string priorOutput = Environment.GetEnvironmentVariable(
                    "DV_IMPULSE_MOBILE_RUNTIME03_OUTPUT_ROOT")!;
                try
                {
                    Environment.SetEnvironmentVariable("DV_IMPULSE_MOBILE_RUNTIME03_OUTPUT_ROOT",
                        Path.Combine(output, "playerloop"));
                    yield return new MobileDqPlayerLoopBenchmarkTests()
                        .LbsAndDqUseSeparatePlayerLoopFramesWithVisibleChangingPoses();
                }
                finally
                {
                    Environment.SetEnvironmentVariable("DV_IMPULSE_MOBILE_RUNTIME03_OUTPUT_ROOT",
                        priorOutput);
                }
            }
            finally
            {
                nativeRoot.SetActive(false);
                native?.Dispose();
                dq?.Dispose();
                lbs?.Dispose();
                if (target != null)
                {
                    cameraObject.GetComponent<Camera>().targetTexture = null;
                    target.Release();
                    UnityEngine.Object.Destroy(target);
                }
                materialOwner?.Dispose();
                UnityEngine.Object.Destroy(nativeRoot);
                UnityEngine.Object.Destroy(lbsRoot);
                UnityEngine.Object.Destroy(dqRoot);
                UnityEngine.Object.Destroy(cameraObject);
                UnityEngine.Object.Destroy(lightObject);
            }
            yield return null;
        }

        private static IEnumerator CaptureTriplet(string label, int ordinal, int bone,
            float sizeRatio, Vector3 direction, MobileDqPrototype dq,
            MobileSkinnedPrototype lbs, ImpulseMotionPreviewHost native,
            GameObject dqRoot, GameObject lbsRoot, GameObject nativeRoot,
            MeshFilter referenceFilter, Camera camera, RenderTexture target,
            Bounds body, float distance, string output, List<string> captures)
        {
            dq.ApplyFrame(ordinal);
            lbs.ApplyFrame(ordinal);
            Vector3 center;
            if (bone == -1) center = body.center;
            else if (bone == -2 || bone == -3)
            {
                var positions = new Vector3[86374];
                dq.CopySourcePositions(0, positions);
                center = positions[bone == -2 ? 16902 : 85949];
            }
            else center = lbs.Renderer(0).bones[bone].position;
            camera.orthographicSize = bone == -1 ?
                Mathf.Max(body.extents.y, body.extents.x) * sizeRatio :
                Mathf.Max(0.08f, body.size.y * sizeRatio);
            camera.transform.position = center + direction.normalized * distance;
            camera.transform.LookAt(center);
            Assert.IsTrue(native.TrySetTime((ordinal + 0.25d) / 30d,
                out ImpulseMotionError error), "Native capture failed: " + error);
            referenceFilter.sharedMesh = native.CurrentMesh;
            nativeRoot.SetActive(true);
            yield return null;
            Capture(camera, target, Path.Combine(output, "native-" + label + ".png"));
            nativeRoot.SetActive(false);
            lbsRoot.SetActive(true);
            yield return null;
            Capture(camera, target, Path.Combine(output, "lbs-" + label + ".png"));
            lbsRoot.SetActive(false);
            dqRoot.SetActive(true);
            yield return null;
            Capture(camera, target, Path.Combine(output, "dq-exact-" + label + ".png"));
            dqRoot.SetActive(false);
            if (label == "shoulder-058" || label == "oral-083")
            {
                Assert.IsNotNull(dq.TriangleState);
                dq.TriangleState!.ApplyFrame(0);
                dqRoot.SetActive(true);
                yield return null;
                Capture(camera, target, Path.Combine(output, "dq-static-" + label + ".png"));
                dqRoot.SetActive(false);
                dq.TriangleState.ApplyFrame(ordinal);
            }
            Vector3 captureCamera = camera.transform.position;
            float captureSize = camera.orthographicSize;
            Vector3 marker = camera.WorldToViewportPoint(center);
            captures.Add("{\"label\":\"" + label + "\",\"frame\":" +
                (ordinal + 1) + ",\"bone\":" + bone + ",\"reference_ordinal\":" +
                native.CurrentOrdinal + ",\"camera_position\":" + Vec(captureCamera) +
                ",\"focus\":" + Vec(center) + ",\"ortho_size\":" + Number(captureSize) +
                ",\"viewport_marker\":" + Vec(marker) +
                ",\"marker_in_frustum\":" +
                (marker.z > 0f && marker.x >= 0f && marker.x <= 1f &&
                    marker.y >= 0f && marker.y <= 1f ? "true" : "false") + "}");
            if (label == "head-024")
            {
                var positions = new Vector3[86374];
                dq.CopySourcePositions(0, positions);
                Vector3 witness = positions[1662];
                camera.orthographicSize = 0.08f;
                camera.transform.position = witness +
                    new Vector3(0.18f, 0.15f, 1f).normalized * distance;
                camera.transform.LookAt(witness);
                Material diagnostic = nativeRoot.GetComponent<MeshRenderer>().sharedMaterial;
                diagnostic.SetFloat("_DebugNormals", 1f);
                nativeRoot.SetActive(true);
                yield return null;
                Capture(camera, target, Path.Combine(output, "native-normal-rgb-024.png"));
                nativeRoot.SetActive(false);
                dqRoot.SetActive(true);
                yield return null;
                Capture(camera, target, Path.Combine(output, "dq-normal-rgb-024.png"));
                dqRoot.SetActive(false);
                diagnostic.SetFloat("_DebugNormals", 0f);
                Vector3 normalMarker = camera.WorldToViewportPoint(witness);
                captures.Add("{\"label\":\"normal-rgb-024\",\"frame\":24," +
                    "\"source_vertex\":1662,\"camera_position\":" +
                    Vec(camera.transform.position) + ",\"focus\":" + Vec(witness) +
                    ",\"ortho_size\":" + Number(camera.orthographicSize) +
                    ",\"viewport_marker\":" + Vec(normalMarker) + "}");
            }
        }

        private static void Capture(Camera camera, RenderTexture target, string path)
        {
            RenderTexture? previous = RenderTexture.active;
            Texture2D? pixels = null;
            try
            {
                camera.Render();
                RenderTexture.active = target;
                pixels = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
                pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                pixels.Apply(false, false);
                var colors = new HashSet<int>();
                foreach (Color32 color in pixels.GetPixels32())
                    colors.Add(color.r * 65536 + color.g * 256 + color.b);
                Assert.Greater(colors.Count, 12, "The technical surface is not visible.");
                byte[] png = pixels.EncodeToPNG();
                Assert.Greater(png.Length, 1024);
                using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                file.Write(png, 0, png.Length);
                file.Flush(true);
            }
            finally
            {
                RenderTexture.active = previous;
                if (pixels != null) UnityEngine.Object.Destroy(pixels);
            }
        }

        private static double Max(double[] values)
        {
            double result = 0d;
            foreach (double value in values) if (value > result) result = value;
            return result;
        }

        private static string Numbers(double[] values) =>
            string.Join(",", Array.ConvertAll(values, Number));

        private static string Vec(Vector3 value) =>
            "[" + Number(value.x) + "," + Number(value.y) + "," + Number(value.z) + "]";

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
