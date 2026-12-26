#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Dvoroviki.ImpulseMobile.Tests.PlayMode
{
    // One bounded diagnostic call. PASS means complete evidence, not draw/art acceptance.
    public sealed class MobileDqDrawConsistencyTests
    {
        private const string PackagePin =
            "a1f99b7fba255f17ccb0d1850a458f35a67b4e14a2176c97915d701457c6f4f3";
        private const string CorrectivePin =
            "90d35f695fe6a212ac61ed4c7393b39414d5900b9d5c999c7557d1962b068874";
        private static readonly int[] Witnesses = { 0, 35, 36, 37, 57, 82, 119 };

        [Serializable]
        private sealed class FrameRecord
        {
            public string variant = "";
            public int ordinal;
            public int submitFrame;
            public int captureFrame;
            public string sha256 = "";
            public int sampledColors;
            public string png = "";
        }

        [Serializable]
        private sealed class PixelDifference
        {
            public int pixelsOverZero;
            public int pixelsOverEight;
            public int maximumChannel;
            public float meanMaximumChannel;
        }

        [Serializable]
        private sealed class RepeatRecord
        {
            public string variant = "";
            public string activation = "";
            public string phase = "";
            public int previousOrdinal;
            public int submittedOrdinal;
            public int submitFrame;
            public int completedFrames;
            public int frameId;
            public string sha256 = "";
            public string png = "";
            public PixelDifference toOrdinal36 = new PixelDifference();
            public PixelDifference toOrdinal37 = new PixelDifference();
            public PixelDifference toOrdinal38 = new PixelDifference();
            public PixelDifference toPreviousSample = new PixelDifference();
            public int bestSavedWitnessOrdinal;
            public float bestSavedWitnessMeanDifference;
        }

        [Serializable]
        private sealed class DrawSummary
        {
            public string state = "DIAGNOSTIC_COMPLETE_NOT_DRAW_ACCEPTANCE";
            public string packageSha256 = PackagePin;
            public string correctiveSha256 = CorrectivePin;
            public int framesPerVariant = 120;
            public int[] savedWitnessOrdinals = { 1, 36, 37, 38, 58, 83, 120 };
            public FrameRecord[] lbsFrames = Array.Empty<FrameRecord>();
            public FrameRecord[] dqFrames = Array.Empty<FrameRecord>();
            public RepeatRecord[] repeats = Array.Empty<RepeatRecord>();
            public int lbsDistinctFingerprints;
            public int dqDistinctFingerprints;
            public int lbsAdjacentChanges;
            public int dqAdjacentChanges;
            public string interpretation = "No repeat threshold is applied in this diagnostic.";
        }

        [Serializable]
        private sealed class TerminalReceipt
        {
            public string state = "PARTIAL";
            public string atUtc = "";
            public int lbsFrames;
            public int dqFrames;
            public int repeatSamples;
            public bool summaryWritten;
        }

        private sealed class Snapshot
        {
            public Snapshot(Color32[] colors, string sha256, int sampledColors)
            { Colors = colors; Sha256 = sha256; SampledColors = sampledColors; }
            public Color32[] Colors { get; }
            public string Sha256 { get; }
            public int SampledColors { get; }
        }

        [UnityTest]
        public IEnumerator CaptureOrdinalAndActivationPhasesBeforeAnyDrawVerdict()
        {
            string packageRoot = RequiredAbsolute("DV_IMPULSE_MOBILE_PACKAGE_ROOT");
            string correctiveRoot = RequiredAbsolute("DV_IMPULSE_FIDELITY_CORRECTIVE_ROOT");
            string output = OwnedOutput();
            Assert.AreEqual(PackagePin, Environment.GetEnvironmentVariable(
                "DV_IMPULSE_MOBILE_MANIFEST_SHA256"));
            Assert.IsFalse(Directory.Exists(output));
            MobilePosePackage poses = MobilePoseLoader.LoadInterchange(packageRoot, PackagePin);
            using MobileGeometryPackage geometry = MobileGeometryReader.Open(packageRoot, PackagePin);
            var sources = new MobileMeshSource[25];
            for (int mesh = 0; mesh < sources.Length; mesh++)
                sources[mesh] = MobileMeshSourceReader.Load(geometry, mesh);
            MobileSparseTrianglePatch patch = MobileSparseTrianglePatch.Open(
                correctiveRoot, CorrectivePin, geometry, sources[0]);
            Shader? shader = Shader.Find("Dvoroviki/ImpulseMobile/DualQuaternionDiagnostic");
            Assert.IsNotNull(shader);
            Assert.IsTrue(shader!.isSupported);

            var lbsRoot = new GameObject("MOBILE001DrawConsistencyLbs");
            var dqRoot = new GameObject("MOBILE001DrawConsistencyDq");
            var cameraObject = new GameObject("MOBILE001DrawConsistencyCamera", typeof(Camera));
            var lightObject = new GameObject("MOBILE001DrawConsistencyLight", typeof(Light));
            Material? material = null;
            MobileDiagnosticMaterialOwner? materialOwner = null;
            RenderTexture? target = null;
            Texture2D? pixels = null;
            MobileSkinnedPrototype? lbs = null;
            MobileDqPrototype? dq = null;
            FileStream? ledgerFile = null;
            StreamWriter? ledger = null;
            var lbsFrames = new FrameRecord[120];
            var dqFrames = new FrameRecord[120];
            var repeats = new List<RepeatRecord>(16);
            var lbsWitness = new Dictionary<int, Color32[]>();
            var dqWitness = new Dictionary<int, Color32[]>();
            int lbsCompleted = 0;
            int dqCompleted = 0;
            bool summaryWritten = false;
            try
            {
                Directory.CreateDirectory(output);
                ledgerFile = new FileStream(Path.Combine(output, "draw-events.jsonl"),
                    FileMode.CreateNew, FileAccess.Write, FileShare.Read);
                ledger = new StreamWriter(ledgerFile, new UTF8Encoding(false, true));
                materialOwner = new MobileDiagnosticMaterialOwner(shader!,
                    new Color(0.68f, 0.79f, 0.94f, 1f));
                material = materialOwner.Material;
                lbs = new MobileSkinnedPrototype(poses, sources, lbsRoot.transform, material);
                dq = new MobileDqPrototype(poses, sources, dqRoot.transform, material, patch);
                Bounds body = TightBounds(lbs.Renderer(0).sharedMesh.vertices);
                Camera camera = cameraObject.GetComponent<Camera>();
                camera.enabled = false;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(0.025f, 0.035f, 0.055f);
                camera.orthographic = true;
                camera.orthographicSize = Mathf.Max(body.extents.y, body.extents.x) * 1.4f;
                camera.nearClipPlane = 0.01f;
                camera.farClipPlane = 10000f;
                float distance = Mathf.Max(3f, body.size.magnitude * 1.5f);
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

                dqRoot.SetActive(false);
                lbsRoot.SetActive(true);
                for (int ordinal = 0; ordinal < 120; ordinal++)
                {
                    int submit = Time.frameCount;
                    lbs.ApplyFrame(ordinal);
                    camera.Render();
                    yield return null;
                    string png = IsWitness(ordinal) ?
                        "lbs-sweep-" + (ordinal + 1).ToString("D3") + ".png" : "";
                    Snapshot snapshot = ReadTarget(target, pixels,
                        png.Length > 0 ? Path.Combine(output, png) : null);
                    lbsFrames[ordinal] = new FrameRecord
                    {
                        variant = "LBS",
                        ordinal = ordinal + 1,
                        submitFrame = submit,
                        captureFrame = Time.frameCount,
                        sha256 = snapshot.Sha256,
                        sampledColors = snapshot.SampledColors,
                        png = png
                    };
                    if (png.Length > 0) lbsWitness.Add(ordinal, snapshot.Colors);
                    Append(ledger!, ledgerFile!, lbsFrames[ordinal]);
                    lbsCompleted++;
                }
                yield return Probe("LBS", "same_active", 120,
                    ordinal => { lbs.ApplyFrame(ordinal); }, camera, target, pixels,
                    output, lbsWitness, repeats, ledger!, ledgerFile!);

                lbsRoot.SetActive(false);
                dqRoot.SetActive(true);
                for (int ordinal = 0; ordinal < 120; ordinal++)
                {
                    int submit = Time.frameCount;
                    dq.ApplyFrame(ordinal);
                    camera.Render();
                    yield return null;
                    string png = IsWitness(ordinal) ?
                        "dq-sweep-" + (ordinal + 1).ToString("D3") + ".png" : "";
                    Snapshot snapshot = ReadTarget(target, pixels,
                        png.Length > 0 ? Path.Combine(output, png) : null);
                    dqFrames[ordinal] = new FrameRecord
                    {
                        variant = "DQ",
                        ordinal = ordinal + 1,
                        submitFrame = submit,
                        captureFrame = Time.frameCount,
                        sha256 = snapshot.Sha256,
                        sampledColors = snapshot.SampledColors,
                        png = png
                    };
                    if (png.Length > 0) dqWitness.Add(ordinal, snapshot.Colors);
                    Append(ledger!, ledgerFile!, dqFrames[ordinal]);
                    dqCompleted++;
                }
                yield return Probe("DQ", "same_active", 120,
                    ordinal => { dq.ApplyFrame(ordinal); }, camera, target, pixels,
                    output, dqWitness, repeats, ledger!, ledgerFile!);

                dqRoot.SetActive(false);
                lbsRoot.SetActive(true);
                yield return Probe("LBS", "reactivated", 37,
                    ordinal => { lbs.ApplyFrame(ordinal); }, camera, target, pixels,
                    output, lbsWitness, repeats, ledger!, ledgerFile!);
                lbsRoot.SetActive(false);
                dqRoot.SetActive(true);
                yield return Probe("DQ", "reactivated", 37,
                    ordinal => { dq.ApplyFrame(ordinal); }, camera, target, pixels,
                    output, dqWitness, repeats, ledger!, ledgerFile!);

                var summary = new DrawSummary
                {
                    lbsFrames = lbsFrames,
                    dqFrames = dqFrames,
                    repeats = repeats.ToArray(),
                    lbsDistinctFingerprints = Distinct(lbsFrames),
                    dqDistinctFingerprints = Distinct(dqFrames),
                    lbsAdjacentChanges = AdjacentChanges(lbsFrames),
                    dqAdjacentChanges = AdjacentChanges(dqFrames),
                    interpretation = "Complete observations; exact match, same-state variability " +
                        "and ordinal alignment must be evaluated separately. No tolerance-only PASS."
                };
                WriteNew(Path.Combine(output, "draw-summary.json"),
                    JsonUtility.ToJson(summary, true));
                summaryWritten = true;
                Assert.AreEqual(120, lbsCompleted);
                Assert.AreEqual(120, dqCompleted);
                Assert.AreEqual(16, repeats.Count);
            }
            finally
            {
                if (ledger != null) ledger.Dispose();
                else ledgerFile?.Dispose();
                if (Directory.Exists(output))
                {
                    var receipt = new TerminalReceipt
                    {
                        state = summaryWritten ? "DIAGNOSTIC_COMPLETE" : "PARTIAL",
                        atUtc = DateTime.UtcNow.ToString("O"),
                        lbsFrames = lbsCompleted,
                        dqFrames = dqCompleted,
                        repeatSamples = repeats.Count,
                        summaryWritten = summaryWritten
                    };
                    WriteNew(Path.Combine(output, "terminal.json"),
                        JsonUtility.ToJson(receipt, true));
                }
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

        private static IEnumerator Probe(string variant, string activation,
            int previousOrdinal, Action<int> applyFrame, Camera camera,
            RenderTexture target, Texture2D pixels, string output,
            Dictionary<int, Color32[]> witnesses, List<RepeatRecord> records,
            StreamWriter ledger, FileStream ledgerFile)
        {
            int submit = Time.frameCount;
            applyFrame(36);
            Snapshot? prior = null;
            string[] phases = { "cold0", "duplicate0", "settled1", "settled2" };
            for (int index = 0; index < phases.Length; index++)
            {
                if (index == 2 || index == 3) yield return null;
                camera.Render();
                string png = variant.ToLowerInvariant() + "-" + activation + "-" +
                    phases[index] + "-ordinal037.png";
                Snapshot current = ReadTarget(target, pixels, Path.Combine(output, png));
                var record = new RepeatRecord
                {
                    variant = variant,
                    activation = activation,
                    phase = phases[index],
                    previousOrdinal = previousOrdinal,
                    submittedOrdinal = 37,
                    submitFrame = submit,
                    completedFrames = index < 2 ? 0 : index - 1,
                    frameId = Time.frameCount,
                    sha256 = current.Sha256,
                    png = png,
                    toOrdinal36 = Compare(witnesses[35], current.Colors),
                    toOrdinal37 = Compare(witnesses[36], current.Colors),
                    toOrdinal38 = Compare(witnesses[37], current.Colors),
                    toPreviousSample = prior == null ? new PixelDifference() :
                        Compare(prior.Colors, current.Colors)
                };
                float best = float.MaxValue;
                foreach (int witness in Witnesses)
                {
                    PixelDifference difference = Compare(witnesses[witness], current.Colors);
                    if (difference.meanMaximumChannel < best)
                    {
                        best = difference.meanMaximumChannel;
                        record.bestSavedWitnessOrdinal = witness + 1;
                        record.bestSavedWitnessMeanDifference = best;
                    }
                }
                records.Add(record);
                Append(ledger, ledgerFile, record);
                prior = current;
            }
        }

        private static Snapshot ReadTarget(RenderTexture target, Texture2D pixels,
            string? pngPath)
        {
            RenderTexture? previous = RenderTexture.active;
            try
            {
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                pixels.Apply(false, false);
                Color32[] colors = pixels.GetPixels32();
                var sampled = new byte[((colors.Length + 3) / 4) * 3];
                var distinct = new HashSet<int>();
                int destination = 0;
                for (int source = 0; source < colors.Length; source += 4)
                {
                    Color32 value = colors[source];
                    sampled[destination++] = value.r;
                    sampled[destination++] = value.g;
                    sampled[destination++] = value.b;
                    distinct.Add(value.r * 65536 + value.g * 256 + value.b);
                }
                if (pngPath != null)
                    WriteNew(pngPath, pixels.EncodeToPNG());
                using SHA256 sha = SHA256.Create();
                string hash = BitConverter.ToString(sha.ComputeHash(sampled))
                    .Replace("-", string.Empty).ToLowerInvariant();
                return new Snapshot(colors, hash, distinct.Count);
            }
            finally { RenderTexture.active = previous; }
        }

        private static PixelDifference Compare(Color32[] first, Color32[] second)
        {
            if (first.Length != second.Length)
                throw new InvalidDataException("Matched render dimensions required.");
            var result = new PixelDifference();
            long total = 0;
            for (int pixel = 0; pixel < first.Length; pixel++)
            {
                int red = Math.Abs(first[pixel].r - second[pixel].r);
                int green = Math.Abs(first[pixel].g - second[pixel].g);
                int blue = Math.Abs(first[pixel].b - second[pixel].b);
                int maximum = Math.Max(red, Math.Max(green, blue));
                if (maximum > 0) result.pixelsOverZero++;
                if (maximum > 8) result.pixelsOverEight++;
                if (maximum > result.maximumChannel) result.maximumChannel = maximum;
                total += maximum;
            }
            result.meanMaximumChannel = (float)total / first.Length;
            return result;
        }

        private static Bounds TightBounds(Vector3[] vertices)
        {
            if (vertices.Length == 0) throw new InvalidDataException("Body bounds required.");
            Vector3 minimum = vertices[0];
            Vector3 maximum = vertices[0];
            foreach (Vector3 vertex in vertices)
            {
                minimum = Vector3.Min(minimum, vertex);
                maximum = Vector3.Max(maximum, vertex);
            }
            return new Bounds((minimum + maximum) * 0.5f, maximum - minimum);
        }

        private static bool IsWitness(int ordinal)
        {
            foreach (int witness in Witnesses)
                if (ordinal == witness) return true;
            return false;
        }

        private static int Distinct(FrameRecord[] frames)
        {
            var values = new HashSet<string>();
            foreach (FrameRecord frame in frames) values.Add(frame.sha256);
            return values.Count;
        }

        private static int AdjacentChanges(FrameRecord[] frames)
        {
            int changed = 0;
            for (int index = 1; index < frames.Length; index++)
                if (frames[index].sha256 != frames[index - 1].sha256) changed++;
            return changed;
        }

        private static void Append(StreamWriter writer, FileStream file, object record)
        {
            writer.WriteLine(JsonUtility.ToJson(record));
            writer.Flush();
            file.Flush(true);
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
            string output = RequiredAbsolute("DV_IMPULSE_MOBILE_DRAW_OUTPUT_ROOT");
            string repo = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            string parent = Path.Combine(repo, "builds", "DV-IMPULSE-MOBILE001-UNITY",
                "runtime03", "draw-consistency");
            if (!output.StartsWith(parent + Path.DirectorySeparatorChar,
                    StringComparison.OrdinalIgnoreCase))
                throw new IOException("Draw-consistency output escaped the owned root.");
            return output;
        }
    }
}
