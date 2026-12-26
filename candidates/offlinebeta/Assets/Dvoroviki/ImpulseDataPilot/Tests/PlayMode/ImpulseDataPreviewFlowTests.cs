#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;

namespace Dvoroviki.ImpulseDataPilot.Tests.PlayMode
{
    public sealed class ImpulseDataPreviewFlowTests
    {
        private const string PackageRoot =
            @"X:\Workspace\Source\Дворовики\art\impulse_animation_v001\data_pilot001\package";
        private const string ManifestSha =
            "551d293c70fb5b579a8ab5a277ee1cd9d0af3c076759252c522bd64d1e662bbd";
        private const string SourceCommit =
            "1b44ad73e15126158c6c84b3fedaaf2b6047d2d2";
        private const string SourceContractSha =
            "68c68bcc14c5d15e24efd191c823f7d41d9c3a7edc622748ef6209fe98960f38";
        private static readonly string[] Selected = { "B00-pre", "P0N-post", "P1F-post" };

        [UnityTest]
        public IEnumerator ThreeFrozenHeadSnapshotsRenderNeutralGeometryPngs()
        {
            string packageRoot = ExactPackageRoot();
            string outputRoot = ExactOutputRoot();
            var pins = new ImpulseDataExpectedPins(ManifestSha,
                SourceCommit, SourceContractSha);
            var timer = Stopwatch.StartNew();
            Assert.IsTrue(ImpulseDataReader.TryRead(packageRoot, pins,
                out ImpulseDataPackage? package, out ImpulseDataReadError error),
                error.ToString());
            timer.Stop();
            long firstReadMilliseconds = timer.ElapsedMilliseconds;
            Assert.IsNotNull(package);
            Assert.IsTrue(package!.TopologyReady);
            var meshes = new Mesh[Selected.Length];
            var raw = new ImpulseDataSnapshot[Selected.Length];
            long firstMeshMilliseconds = -1;
            try
            {
                for (int i = 0; i < Selected.Length; i++)
                {
                    Assert.IsTrue(package.TryGetSnapshot(Selected[i],
                        out ImpulseDataSnapshot? snapshot), Selected[i]);
                    raw[i] = snapshot!;
                    Assert.IsTrue(snapshot!.HasExactTriangles, Selected[i]);
                    Assert.That(snapshot.NativeToUnityBasis.determinant,
                        Is.EqualTo(-1f).Within(1e-3f), Selected[i] + "/reflected_basis");
                    timer.Restart();
                    Assert.IsTrue(ImpulseDataPreviewMeshBuilder.TryBuild(snapshot,
                        out Mesh? mesh, out ImpulseDataPreviewStatus status),
                        Selected[i] + "/" + status);
                    timer.Stop();
                    if (i == 0) firstMeshMilliseconds = timer.ElapsedMilliseconds;
                    meshes[i] = mesh!;
                    int[] sourceTriangles = snapshot.TriangleCornerIndices;
                    int[] renderedTriangles = mesh!.triangles;
                    Assert.AreEqual(sourceTriangles.Length, renderedTriangles.Length);
                    Assert.AreEqual(sourceTriangles[0], renderedTriangles[0]);
                    Assert.AreEqual(sourceTriangles[1], renderedTriangles[2]);
                    Assert.AreEqual(sourceTriangles[2], renderedTriangles[1]);
                    Vector3 expectedVertex = snapshot.NativeToUnityBasis.MultiplyPoint3x4(
                        snapshot.Positions[snapshot.CornerVertexIndices[0]]);
                    Assert.That(Vector3.Distance(expectedVertex, mesh.vertices[0]),
                        Is.LessThan(1e-5f), Selected[i] + "/basis_position");
                    Vector3 expectedNormal = snapshot.NativeToUnityBasis.inverse.transpose
                        .MultiplyVector(snapshot.CornerNormals[0]);
                    Assert.That(Vector3.Distance(expectedNormal, mesh.normals[0]),
                        Is.LessThan(1e-5f), Selected[i] + "/basis_normal");
                }
            }
            catch
            { foreach (Mesh mesh in meshes)
                if (mesh != null) UnityEngine.Object.DestroyImmediate(mesh);
              throw; }

            GameObject? head = null, cameraObject = null, lightObject = null;
            Material? material = null;
            RenderTexture? target = null;
            Texture2D? pixels = null;
            RenderTexture? previousTarget = RenderTexture.active;
            var captures = new List<CaptureLabel>();
            try
            {
                int layer = FreeLayer();
                head = new GameObject("DV data pilot owned head preview") { layer = layer };
                MeshFilter filter = head.AddComponent<MeshFilter>();
                MeshRenderer renderer = head.AddComponent<MeshRenderer>();
                Shader shader = Shader.Find("Universal Render Pipeline/Lit");
                Assert.IsNotNull(shader, "Pinned URP Lit shader required for neutral preview.");
                material = new Material(shader) { color = new Color(.72f, .74f, .77f) };
                renderer.sharedMaterial = material;
                cameraObject = new GameObject("DV data pilot owned camera");
                Camera camera = cameraObject.AddComponent<Camera>();
                camera.enabled = false; // The owned target is rendered explicitly in batchmode.
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(.16f, .18f, .21f);
                camera.cullingMask = 1 << layer;
                camera.orthographic = true;
                camera.allowHDR = false;
                camera.allowMSAA = false;
                lightObject = new GameObject("DV data pilot owned light") { layer = layer };
                Light light = lightObject.AddComponent<Light>();
                light.type = LightType.Directional;
                light.intensity = 1.15f;
                light.color = Color.white;
                light.cullingMask = 1 << layer;
                Bounds union = meshes[0].bounds;
                for (int i = 1; i < meshes.Length; i++)
                { union.Encapsulate(meshes[i].bounds.min); union.Encapsulate(meshes[i].bounds.max); }
                float extent = Mathf.Max(union.extents.x, union.extents.y, union.extents.z);
                Assert.Greater(extent, 0f);
                camera.orthographicSize = Mathf.Max(union.extents.x, union.extents.y) * 1.3f;
                camera.nearClipPlane = .01f;
                camera.farClipPlane = extent * 10f + 10f;
                cameraObject.transform.position = union.center +
                    new Vector3(0f, 0f, extent * 3f + 2f);
                cameraObject.transform.LookAt(union.center, Vector3.up);
                // Same neutral front-key alignment as the accepted offscreen showcase.
                Vector3 keyTravel = (Vector3.back + Vector3.down * .45f +
                    cameraObject.transform.right * .2f).normalized;
                lightObject.transform.rotation = Quaternion.LookRotation(keyTravel, Vector3.up);
                RenderPipelineAsset? activePipeline = GraphicsSettings.currentRenderPipeline;
                Assert.IsNotNull(activePipeline, "Active pinned URP asset required for explicit render.");
                string pipelineName = activePipeline!.GetType().FullName ?? string.Empty;
                Assert.That(pipelineName, Does.Contain("UniversalRenderPipelineAsset"),
                    "Explicit Camera.Render is only selected for the active project URP.");
                target = new RenderTexture(512, 512, 24, RenderTextureFormat.ARGB32);
                Assert.IsTrue(target.Create());
                camera.targetTexture = target;
                pixels = new Texture2D(512, 512, TextureFormat.RGB24, false);
                Directory.CreateDirectory(outputRoot);

                // Same owned camera and target, with the owned head hidden: real control.
                renderer.enabled = false;
                yield return null;
                camera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, 512, 512), 0, 0, false);
                pixels.Apply(false, false);
                Color32[] control = pixels.GetPixels32();
                Assert.AreEqual(512 * 512, control.Length);
                int controlBrightness = control[0].r + control[0].g + control[0].b;
                Assert.Greater(controlBrightness, 12, "Offscreen background did not render.");
                renderer.enabled = true;

                for (int i = 0; i < Selected.Length; i++)
                {
                    filter.sharedMesh = meshes[i];
                    yield return null;
                    camera.Render();
                    RenderTexture.active = target;
                    pixels.ReadPixels(new Rect(0, 0, 512, 512), 0, 0, false);
                    pixels.Apply(false, false);
                    PixelMetrics metrics = MeasureForeground(control, pixels.GetPixels32());
                    Assert.Greater(metrics.foregroundPixels, 512 * 512 / 50,
                        Selected[i] + "/foreground_vs_control");
                    Assert.Less(metrics.foregroundPixels, 512 * 512 * 85 / 100,
                        Selected[i] + "/oversized_or_clipped");
                    Assert.Greater(metrics.distinctForegroundColors, 8,
                        Selected[i] + "/solid_or_blank");
                    Assert.Less(metrics.errorPinkPixels, 32,
                        Selected[i] + "/error_shader_pink");
                    Assert.That(metrics.minX, Is.GreaterThanOrEqualTo(8),
                        Selected[i] + "/left_clip");
                    Assert.That(metrics.minY, Is.GreaterThanOrEqualTo(8),
                        Selected[i] + "/bottom_clip");
                    Assert.That(metrics.maxX, Is.LessThanOrEqualTo(503),
                        Selected[i] + "/right_clip");
                    Assert.That(metrics.maxY, Is.LessThanOrEqualTo(503),
                        Selected[i] + "/top_clip");
                    byte[] png = pixels.EncodeToPNG();
                    Assert.AreEqual(512, pixels.width);
                    Assert.AreEqual(512, pixels.height);
                    Assert.Greater(png.Length, 1024, Selected[i] + "/png_bytes");
                    string name = Selected[i] + ".png";
                    string path = Path.Combine(outputRoot, name);
                    using (var file = new FileStream(path, FileMode.CreateNew,
                        FileAccess.Write, FileShare.None))
                    { file.Write(png, 0, png.Length); file.Flush(true); }
                    captures.Add(new CaptureLabel { id = Selected[i], file = name,
                        bytes = png.Length, sha256 = Hash(png), width = 512,
                        height = 512, triangleCount = raw[i].TriangleCornerIndices.Length / 3,
                        foregroundPixels = metrics.foregroundPixels,
                        errorPinkPixels = metrics.errorPinkPixels,
                        distinctForegroundColors = metrics.distinctForegroundColors,
                        minX = metrics.minX, minY = metrics.minY,
                        maxX = metrics.maxX, maxY = metrics.maxY });
                    File.WriteAllText(Path.Combine(outputRoot, "capture-labels.json"),
                        JsonUtility.ToJson(new CaptureEvidence { state = "PARTIAL",
                            captures = captures.ToArray(),
                            controlR = control[0].r, controlG = control[0].g,
                            controlB = control[0].b, activePipeline = pipelineName,
                            firstReadMilliseconds = firstReadMilliseconds,
                            firstMeshMilliseconds = firstMeshMilliseconds }, true));
                }
                Assert.AreEqual(3, captures.Count);
                File.WriteAllText(Path.Combine(outputRoot, "capture-labels.json"),
                    JsonUtility.ToJson(new CaptureEvidence {
                        state = "PASS_THREE_GEOMETRY_ONLY_PNGS",
                        captures = captures.ToArray(),
                        controlR = control[0].r, controlG = control[0].g,
                        controlB = control[0].b, activePipeline = pipelineName,
                        firstReadMilliseconds = firstReadMilliseconds,
                        firstMeshMilliseconds = firstMeshMilliseconds }, true));
            }
            finally
            {
                RenderTexture.active = previousTarget;
                if (cameraObject != null)
                {
                    Camera? camera = cameraObject.GetComponent<Camera>();
                    if (camera != null) camera.targetTexture = null;
                }
                if (pixels != null) UnityEngine.Object.DestroyImmediate(pixels);
                if (target != null) UnityEngine.Object.DestroyImmediate(target);
                if (material != null) UnityEngine.Object.DestroyImmediate(material);
                if (head != null) UnityEngine.Object.DestroyImmediate(head);
                if (cameraObject != null) UnityEngine.Object.DestroyImmediate(cameraObject);
                if (lightObject != null) UnityEngine.Object.DestroyImmediate(lightObject);
                foreach (Mesh mesh in meshes)
                    if (mesh != null) UnityEngine.Object.DestroyImmediate(mesh);
            }
        }

        private static int FreeLayer()
        {
            var used = new HashSet<int>(UnityEngine.Object.FindObjectsOfType<Renderer>()
                .Select(x => x.gameObject.layer));
            for (int layer = 30; layer >= 8; layer--)
                if (!used.Contains(layer)) return layer;
            throw new InvalidOperationException("No unused technical preview layer.");
        }
        private static PixelMetrics MeasureForeground(Color32[] control, Color32[] image)
        {
            Assert.AreEqual(512 * 512, control.Length);
            Assert.AreEqual(control.Length, image.Length);
            var result = new PixelMetrics { minX = 512, minY = 512,
                maxX = -1, maxY = -1 };
            var colors = new HashSet<int>();
            for (int index = 0; index < image.Length; index++)
            {
                Color32 a = image[index], b = control[index];
                int difference = Math.Max(Math.Abs(a.r - b.r),
                    Math.Max(Math.Abs(a.g - b.g), Math.Abs(a.b - b.b)));
                if (difference < 10) continue;
                result.foregroundPixels++;
                int x = index % 512, y = index / 512;
                result.minX = Math.Min(result.minX, x);
                result.minY = Math.Min(result.minY, y);
                result.maxX = Math.Max(result.maxX, x);
                result.maxY = Math.Max(result.maxY, y);
                colors.Add((a.r << 16) | (a.g << 8) | a.b);
                if (a.r > 180 && a.b > 180 && a.g < 120)
                    result.errorPinkPixels++;
            }
            result.distinctForegroundColors = colors.Count;
            return result;
        }
        private static string ExactPackageRoot()
        {
            string? value = Environment.GetEnvironmentVariable(
                "DV_IMPULSE_DATA_PILOT_PACKAGE_ROOT");
            if (string.IsNullOrWhiteSpace(value) || !Path.IsPathFullyQualified(value) ||
                !string.Equals(Path.GetFullPath(value), Path.GetFullPath(PackageRoot),
                    StringComparison.OrdinalIgnoreCase))
                throw new IOException("Exact pinned package root required.");
            return Path.GetFullPath(value);
        }
        private static string ExactOutputRoot()
        {
            string? value = Environment.GetEnvironmentVariable(
                "DV_IMPULSE_DATA_PILOT_OUTPUT_ROOT");
            string repo = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            if (string.IsNullOrWhiteSpace(value) || !Path.IsPathFullyQualified(value))
                throw new IOException("Exact owned PNG output root required.");
            string root = Path.GetFullPath(value);
            bool allowed = false;
            if (string.Equals(root, Path.Combine(repo, "builds",
                "DV-IMPULSE-DATA-PILOT001", "capture-fix01", "png", "attempt01"),
                StringComparison.OrdinalIgnoreCase)) allowed = true;
            if (!allowed || Directory.Exists(root) || File.Exists(root))
                throw new IOException("Fresh authorized PNG output root required.");
            return root;
        }
        private static string Hash(byte[] bytes)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "")
                .ToLowerInvariant();
        }

        [Serializable] private sealed class CaptureLabel
        {
            public string id = string.Empty, file = string.Empty, sha256 = string.Empty;
            public int bytes, width, height, triangleCount;
            public int foregroundPixels, errorPinkPixels, distinctForegroundColors;
            public int minX, minY, maxX, maxY;
        }
        [Serializable] private sealed class CaptureEvidence
        {
            public string state = string.Empty, activePipeline = string.Empty;
            public CaptureLabel[] captures = Array.Empty<CaptureLabel>();
            public int controlR, controlG, controlB;
            public long firstReadMilliseconds, firstMeshMilliseconds;
        }
        private sealed class PixelMetrics
        {
            public int foregroundPixels, errorPinkPixels, distinctForegroundColors;
            public int minX, minY, maxX, maxY;
        }
    }
}
