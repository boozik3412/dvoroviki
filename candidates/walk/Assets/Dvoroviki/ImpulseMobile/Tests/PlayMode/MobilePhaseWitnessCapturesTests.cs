#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Dvoroviki.ImpulseMotion;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Dvoroviki.ImpulseMobile.Tests.PlayMode
{
    public sealed class MobilePhaseWitnessCapturesTests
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
        private sealed class CaptureRecord
        {
            public string view = "";
            public string variant = "";
            public string png = "";
            public int requestedOrdinal;
            public int nativeOrdinal;
            public int poseSubmitFrame;
            public int renderFrame;
            public int sampledColors;
            public Vector3 cameraPosition;
            public Vector3 focus;
            public float orthographicSize;
            public Vector3 witnessViewport;
            public bool witnessInFrustum;
            public string visibility = "FRUSTUM_ONLY_OCCLUSION_UNKNOWN";
            public bool normalRgb;
            public bool postNormalEnabled;
        }

        [Serializable]
        private sealed class Report
        {
            public string state = "TARGETED_PHASE_AND_FINGER_FRAMING_NOT_ART_ACCEPTANCE";
            public string baseDomain = "Impulse_Base only, not all25 native";
            public string shader = "Dvoroviki/ImpulseMobile/DualQuaternionDiagnostic";
            public string controller = "expression4/intensity0; exact saved ordinal";
            public string phaseCamera = "Fixed across saved frames36/37/38 and variants";
            public string light = "directional intensity1.4 Euler(38,-25,0)";
            public string rightHandDirections = "front-opposite(0.7,0.15,1), lateral(1,0.2,0.3), rear(0.7,0.2,-1)";
            public string normalWitness = "frame24 sourcevertex1662; native/C/D normal-RGB, D defaultOFF outside capture";
            public CaptureRecord[] captures = Array.Empty<CaptureRecord>();
        }

        [Serializable]
        private sealed class Terminal
        {
            public string state = "PARTIAL";
            public string atUtc = "";
            public int captureEvents;
            public bool reportWritten;
        }

        [UnityTest]
        public IEnumerator FixedCameraNeighborPosesAndObliqueRightHandAreCaptured()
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
            MobilePosePackage poses = MobilePoseLoader.LoadInterchange(packageRoot, PackagePin);
            using MobileGeometryPackage geometry = MobileGeometryReader.Open(packageRoot, PackagePin);
            var sources = new MobileMeshSource[25];
            for (int index = 0; index < sources.Length; index++)
                sources[index] = MobileMeshSourceReader.Load(geometry, index);
            MobileSparseTrianglePatch triangles = MobileSparseTrianglePatch.Open(
                correctiveRoot, CorrectivePin, geometry, sources[0]);
            MobilePostNormalDiagnostic post = MobilePostNormalDiagnostic.Open(
                postRoot, PostPin, sources[0], poses);
            Shader? shader = Shader.Find("Dvoroviki/ImpulseMobile/DualQuaternionDiagnostic");
            Assert.IsNotNull(shader);
            Assert.IsTrue(shader!.isSupported);

            var aRoot = new GameObject("MOBILE001WitnessA");
            var cRoot = new GameObject("MOBILE001WitnessCAndD");
            var nativeRoot = new GameObject("MOBILE001WitnessNative");
            var cameraObject = new GameObject("MOBILE001WitnessCamera", typeof(Camera));
            var lightObject = new GameObject("MOBILE001WitnessLight", typeof(Light));
            Material? material = null;
            MobileDiagnosticMaterialOwner? materialOwner = null;
            RenderTexture? target = null;
            Texture2D? pixels = null;
            MobileSkinnedPrototype? a = null;
            MobileDqPrototype? c = null;
            ImpulseMotionPreviewHost? native = null;
            StreamWriter? ledger = null;
            var captures = new List<CaptureRecord>();
            bool reportWritten = false;
            try
            {
                Directory.CreateDirectory(output);
                ledger = new StreamWriter(new FileStream(Path.Combine(output, "events.jsonl"),
                    FileMode.CreateNew, FileAccess.Write, FileShare.Read),
                    new UTF8Encoding(false, true)) { AutoFlush = true };
                materialOwner = new MobileDiagnosticMaterialOwner(shader!,
                    new Color(0.68f, 0.79f, 0.94f, 1f));
                material = materialOwner.Material;
                a = new MobileSkinnedPrototype(poses, sources, aRoot.transform, material);
                c = new MobileDqPrototype(poses, sources, cRoot.transform,
                    material, triangles, post);
                for (int index = 1; index < 25; index++)
                {
                    a.Renderer(index).enabled = false;
                    c.Renderer(index).enabled = false;
                }
                native = new ImpulseMotionPreviewHost();
                Assert.IsTrue(native.TryAttach(referencePath,
                    new ImpulseMotionExpectedPin(ReferencePin), out ImpulseMotionError attachError),
                    "Native reference attach failed: " + attachError);
                var nativeRenderer = nativeRoot.AddComponent<MeshRenderer>();
                var nativeFilter = nativeRoot.AddComponent<MeshFilter>();
                nativeRenderer.sharedMaterial = material;
                nativeFilter.sharedMesh = native.CurrentMesh;
                Camera camera = cameraObject.GetComponent<Camera>();
                camera.enabled = false;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(0.025f, 0.035f, 0.055f);
                camera.orthographic = true;
                camera.nearClipPlane = 0.01f;
                camera.farClipPlane = 10000f;
                Bounds body = TightBounds(a.Renderer(0).sharedMesh.vertices);
                float distance = Mathf.Max(3f, body.size.magnitude * 1.5f);
                target = new RenderTexture(512, 512, 24, RenderTextureFormat.ARGB32);
                Assert.IsTrue(target.Create());
                camera.targetTexture = target;
                pixels = new Texture2D(512, 512, TextureFormat.RGB24, false);
                Light light = lightObject.GetComponent<Light>();
                light.type = LightType.Directional;
                light.intensity = 1.4f;
                light.transform.rotation = Quaternion.Euler(38f, -25f, 0f);
                nativeRoot.SetActive(false);
                cRoot.SetActive(false);
                aRoot.SetActive(true);

                a.ApplyFrame(36);
                yield return null;
                Vector3 phaseFocus = a.Renderer(0).bones[24].position;
                camera.orthographicSize = Mathf.Max(0.08f, body.size.y * 0.23f);
                camera.transform.position = phaseFocus + Vector3.forward * distance;
                camera.transform.LookAt(phaseFocus);
                foreach (int ordinal in new[] { 35, 36, 37 })
                {
                    Assert.IsTrue(native.TrySetTime((ordinal + 0.25d) / 30d,
                        out ImpulseMotionError error), "Native phase witness failed: " + error);
                    nativeFilter.sharedMesh = native.CurrentMesh;
                    Assert.AreEqual(ordinal, native.CurrentOrdinal);
                    aRoot.SetActive(false);
                    cRoot.SetActive(false);
                    nativeRoot.SetActive(true);
                    yield return null;
                    camera.Render();
                    Save("phase-fixed", "NATIVE", ordinal, native.CurrentOrdinal,
                        Time.frameCount, camera, phaseFocus, phaseFocus, target, pixels,
                        output, captures, ledger!, false, false);
                    nativeRoot.SetActive(false);

                    aRoot.SetActive(true);
                    int aSubmitted = Time.frameCount;
                    a.ApplyFrame(ordinal);
                    yield return null;
                    camera.Render();
                    Save("phase-fixed", "A_SETTLED", ordinal, native.CurrentOrdinal,
                        aSubmitted, camera, phaseFocus, phaseFocus, target, pixels,
                        output, captures, ledger!, false, false);
                    if (ordinal == 36)
                    {
                        yield return null;
                        camera.Render();
                        Save("phase-fixed", "A_SETTLED2", ordinal, native.CurrentOrdinal,
                            aSubmitted, camera, phaseFocus, phaseFocus, target, pixels,
                            output, captures, ledger!, false, false);
                    }
                    aRoot.SetActive(false);

                    cRoot.SetActive(true);
                    int cSubmitted = Time.frameCount;
                    c.ApplyFrame(ordinal);
                    yield return null;
                    camera.Render();
                    Save("phase-fixed", "C_DQ", ordinal, native.CurrentOrdinal,
                        cSubmitted, camera, phaseFocus, phaseFocus, target, pixels,
                        output, captures, ledger!, false, false);
                    cRoot.SetActive(false);
                }

                a.ApplyFrame(40);
                yield return null;
                Vector3 handFocus = a.Renderer(0).bones[40].position;
                c.ApplyFrame(40);
                Assert.IsTrue(native.TrySetTime((40.25d) / 30d,
                    out ImpulseMotionError handError),
                    "Native right hand failed: " + handError);
                nativeFilter.sharedMesh = native.CurrentMesh;
                Vector3[] directions =
                {
                    new Vector3(0.7f, 0.15f, 1f),
                    new Vector3(1f, 0.2f, 0.3f),
                    new Vector3(0.7f, 0.2f, -1f)
                };
                for (int index = 0; index < directions.Length; index++)
                {
                    string view = "right-hand-041-angle" + (index + 1);
                    camera.orthographicSize = Mathf.Max(0.08f, body.size.y * 0.13f);
                    camera.transform.position = handFocus + directions[index].normalized * distance;
                    camera.transform.LookAt(handFocus);
                    cRoot.SetActive(false);
                    nativeRoot.SetActive(true);
                    yield return null;
                    camera.Render();
                    Save(view, "NATIVE", 40, native.CurrentOrdinal, Time.frameCount,
                        camera, handFocus, handFocus, target, pixels, output,
                        captures, ledger!, false, false);
                    nativeRoot.SetActive(false);
                    cRoot.SetActive(true);
                    yield return null;
                    camera.Render();
                    Save(view, "C_DQ", 40, native.CurrentOrdinal, Time.frameCount,
                        camera, handFocus, handFocus, target, pixels, output,
                        captures, ledger!, false, false);
                    cRoot.SetActive(false);
                }

                c.ApplyFrame(23);
                var positions = new Vector3[86374];
                c.CopySourcePositions(0, positions);
                Vector3 witness = positions[1662];
                Assert.IsTrue(native.TrySetTime((23.25d) / 30d,
                    out ImpulseMotionError normalError),
                    "Native normal witness failed: " + normalError);
                nativeFilter.sharedMesh = native.CurrentMesh;
                camera.orthographicSize = 0.08f;
                camera.transform.position = witness +
                    new Vector3(0.18f, 0.15f, 1f).normalized * distance;
                camera.transform.LookAt(witness);
                material.SetFloat("_DebugNormals", 1f);
                nativeRoot.SetActive(true);
                yield return null;
                camera.Render();
                Save("normal-witness-024", "NATIVE", 23, native.CurrentOrdinal,
                    Time.frameCount, camera, witness, witness, target, pixels,
                    output, captures, ledger!, true, false);
                nativeRoot.SetActive(false);
                cRoot.SetActive(true);
                yield return null;
                camera.Render();
                Save("normal-witness-024", "C_DQ", 23, native.CurrentOrdinal,
                    Time.frameCount, camera, witness, witness, target, pixels,
                    output, captures, ledger!, true, false);
                c.SetPostNormalDiagnosticEnabled(true);
                yield return null;
                camera.Render();
                Save("normal-witness-024", "D_POST", 23, native.CurrentOrdinal,
                    Time.frameCount, camera, witness, witness, target, pixels,
                    output, captures, ledger!, true, true);
                c.SetPostNormalDiagnosticEnabled(false);
                cRoot.SetActive(false);
                material.SetFloat("_DebugNormals", 0f);

                var report = new Report { captures = captures.ToArray() };
                WriteNew(Path.Combine(output, "captures.json"),
                    JsonUtility.ToJson(report, true));
                reportWritten = true;
                Assert.AreEqual(19, captures.Count);
                foreach (CaptureRecord item in captures)
                    Assert.Greater(item.sampledColors, 12,
                        "Saved witness surface is blank: " + item.png);
            }
            finally
            {
                if (ledger != null) ledger.Dispose();
                if (Directory.Exists(output))
                {
                    var receipt = new Terminal
                    {
                        state = reportWritten ? "COMPLETE" : "PARTIAL",
                        atUtc = DateTime.UtcNow.ToString("O"),
                        captureEvents = captures.Count,
                        reportWritten = reportWritten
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

        private static void Save(string view, string variant, int ordinal, int nativeOrdinal,
            int submitted, Camera camera, Vector3 focus, Vector3 witness,
            RenderTexture target, Texture2D pixels, string output,
            List<CaptureRecord> captures, StreamWriter ledger,
            bool normalRgb, bool postEnabled)
        {
            string png = view + "-" + (ordinal + 1).ToString("D3") + "-" +
                variant.ToLowerInvariant() + ".png";
            RenderTexture? previous = RenderTexture.active;
            int colors;
            try
            {
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                pixels.Apply(false, false);
                WriteNew(Path.Combine(output, png), pixels.EncodeToPNG());
                var sampled = new HashSet<int>();
                foreach (Color32 value in pixels.GetPixels32())
                    sampled.Add(value.r * 65536 + value.g * 256 + value.b);
                colors = sampled.Count;
            }
            finally { RenderTexture.active = previous; }
            Vector3 viewport = camera.WorldToViewportPoint(witness);
            var record = new CaptureRecord
            {
                view = view, variant = variant, png = png,
                requestedOrdinal = ordinal + 1, nativeOrdinal = nativeOrdinal,
                poseSubmitFrame = submitted, renderFrame = Time.frameCount,
                sampledColors = colors,
                cameraPosition = camera.transform.position, focus = focus,
                orthographicSize = camera.orthographicSize,
                witnessViewport = viewport,
                witnessInFrustum = viewport.z > 0f && viewport.x >= 0f &&
                    viewport.x <= 1f && viewport.y >= 0f && viewport.y <= 1f,
                normalRgb = normalRgb, postNormalEnabled = postEnabled
            };
            captures.Add(record);
            ledger.WriteLine(JsonUtility.ToJson(record));
            ledger.Flush();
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
                throw new IOException("Witness output escaped the owned root.");
            return output;
        }
    }
}
