#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Dvoroviki.ImpulseMobile.Tests.PlayMode
{
    public sealed class MobileDqOwnershipTests
    {
        private const string PackagePin =
            "a1f99b7fba255f17ccb0d1850a458f35a67b4e14a2176c97915d701457c6f4f3";

        [UnityTest]
        public IEnumerator PartialConstructorFaultsReleaseOwnedBuffersAndPreserveBorrowedMaterial()
        {
            string packageRoot = RequiredPackageRoot();
            MobilePosePackage poses = MobilePoseLoader.LoadInterchange(packageRoot, PackagePin);
            using MobileGeometryPackage geometry = MobileGeometryReader.Open(packageRoot, PackagePin);
            MobileMeshSource[] sources = LoadSources(geometry);
            Shader? shader = Shader.Find("Dvoroviki/ImpulseMobile/DualQuaternionDiagnostic");
            Assert.IsNotNull(shader);
            var parent = new GameObject("MOBILE001OwnershipFaultParent");
            MobileDiagnosticMaterialOwner? materialOwner = null;
            try
            {
                materialOwner = new MobileDiagnosticMaterialOwner(shader!,
                    new Color(0.68f, 0.79f, 0.94f, 1f));
                Material borrowed = materialOwner.Material;
                var paletteBefore = borrowed.GetBuffer("_DQPalette");
                var postBefore = borrowed.GetBuffer("_PostNormalPalette");
                int baseline = MobileDqPrototype.LiveOwnedGpuBuffers;
                foreach (MobileDqInitCheckpoint checkpoint in Enum.GetValues(
                    typeof(MobileDqInitCheckpoint)))
                {
                    var error = Assert.Throws<InvalidOperationException>(() =>
                        new MobileDqPrototype(poses, sources, parent.transform, borrowed,
                            initializationProbe: at =>
                            {
                                if (at == checkpoint)
                                    throw new InvalidOperationException("Injected " + at);
                            }));
                    StringAssert.Contains("Injected", error!.Message);
                    Assert.AreEqual(baseline, MobileDqPrototype.LiveOwnedGpuBuffers,
                        "Partial constructor must not retain either owned GPU buffer.");
                    Assert.AreEqual(paletteBefore, borrowed.GetBuffer("_DQPalette"));
                    Assert.AreEqual(postBefore, borrowed.GetBuffer("_PostNormalPalette"));
                    yield return null;
                    Assert.IsNull(GameObject.Find("MOBILE001DqRigRoot"),
                        "Partially created rig must not survive the owned cleanup.");
                }
                var candidate = new MobileDqPrototype(poses, sources,
                    parent.transform, borrowed);
                Assert.AreEqual(baseline + 2, MobileDqPrototype.LiveOwnedGpuBuffers);
                candidate.Dispose();
                candidate.Dispose();
                Assert.AreEqual(baseline, MobileDqPrototype.LiveOwnedGpuBuffers);
                Assert.AreEqual(paletteBefore, borrowed.GetBuffer("_DQPalette"));
                Assert.AreEqual(postBefore, borrowed.GetBuffer("_PostNormalPalette"));
                yield return null;
                Assert.IsNull(GameObject.Find("MOBILE001DqRigRoot"));
                using (var reused = new MobileDqPrototype(poses, sources,
                    parent.transform, borrowed))
                    Assert.AreEqual(baseline + 2, MobileDqPrototype.LiveOwnedGpuBuffers);
                Assert.AreEqual(baseline, MobileDqPrototype.LiveOwnedGpuBuffers);
                Assert.AreEqual(paletteBefore, borrowed.GetBuffer("_DQPalette"));
                Assert.AreEqual(postBefore, borrowed.GetBuffer("_PostNormalPalette"));
            }
            finally
            {
                materialOwner?.Dispose();
                UnityEngine.Object.Destroy(parent);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator SmallRendererStillDrawsWithCallerMaterialAfterDqDisposal()
        {
            string packageRoot = RequiredPackageRoot();
            string output = RequiredOwnedOutput();
            Assert.IsFalse(Directory.Exists(output));
            MobilePosePackage poses = MobilePoseLoader.LoadInterchange(packageRoot, PackagePin);
            using MobileGeometryPackage geometry = MobileGeometryReader.Open(packageRoot, PackagePin);
            MobileMeshSource[] sources = LoadSources(geometry);
            Shader? shader = Shader.Find("Dvoroviki/ImpulseMobile/DualQuaternionDiagnostic");
            Assert.IsNotNull(shader);
            var parent = new GameObject("MOBILE001OwnershipRenderParent");
            var cameraObject = new GameObject("MOBILE001OwnershipRenderCamera", typeof(Camera));
            var lightObject = new GameObject("MOBILE001OwnershipRenderLight", typeof(Light));
            MobileDiagnosticMaterialOwner? materialOwner = null;
            MobileSkinnedPrototype? lbs = null;
            MobileDqPrototype? dq = null;
            RenderTexture? target = null;
            Texture2D? pixels = null;
            try
            {
                materialOwner = new MobileDiagnosticMaterialOwner(shader!,
                    new Color(0.68f, 0.79f, 0.94f, 1f));
                Material borrowed = materialOwner.Material;
                var paletteBefore = borrowed.GetBuffer("_DQPalette");
                var postBefore = borrowed.GetBuffer("_PostNormalPalette");
                lbs = new MobileSkinnedPrototype(poses, sources,
                    parent.transform, borrowed);
                dq = new MobileDqPrototype(poses, sources,
                    parent.transform, borrowed);
                for (int index = 1; index < 25; index++)
                {
                    lbs.Renderer(index).enabled = false;
                    dq.Renderer(index).enabled = false;
                }
                lbs.ApplyFrame(36);
                dq.ApplyFrame(36);
                Camera camera = cameraObject.GetComponent<Camera>();
                camera.enabled = false;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(0.025f, 0.035f, 0.055f);
                camera.orthographic = true;
                camera.nearClipPlane = 0.01f;
                camera.farClipPlane = 10000f;
                camera.orthographicSize = 1f;
                camera.transform.position = new Vector3(0f, 0f, 4f);
                camera.transform.LookAt(Vector3.zero);
                target = new RenderTexture(256, 256, 24, RenderTextureFormat.ARGB32);
                Assert.IsTrue(target.Create());
                camera.targetTexture = target;
                pixels = new Texture2D(256, 256, TextureFormat.RGB24, false);
                Light light = lightObject.GetComponent<Light>();
                light.type = LightType.Directional;
                light.intensity = 1.4f;
                light.transform.rotation = Quaternion.Euler(38f, -25f, 0f);
                Directory.CreateDirectory(output);
                var counts = new Dictionary<string, int>();
                foreach (MeshRenderer renderer in parent.GetComponentsInChildren<MeshRenderer>())
                    renderer.enabled = false;
                foreach (SkinnedMeshRenderer renderer in parent.GetComponentsInChildren<SkinnedMeshRenderer>())
                    renderer.enabled = false;
                lbs.Renderer(0).enabled = true;
                yield return null;
                counts.Add("lbs_before", Capture(camera, target, pixels,
                    Path.Combine(output, "lbs-before.png")));
                lbs.Renderer(0).enabled = false;
                dq.Renderer(0).enabled = true;
                yield return null;
                counts.Add("dq", Capture(camera, target, pixels,
                    Path.Combine(output, "dq.png")));
                dq.Dispose();
                dq = null;
                Assert.AreEqual(paletteBefore, borrowed.GetBuffer("_DQPalette"));
                Assert.AreEqual(postBefore, borrowed.GetBuffer("_PostNormalPalette"));
                lbs.Renderer(0).enabled = true;
                yield return null;
                counts.Add("lbs_after", Capture(camera, target, pixels,
                    Path.Combine(output, "lbs-after.png")));
                WriteNew(Path.Combine(output, "counts.json"),
                    "{\"state\":\"OWNED_BINDINGS_AND_BORROWED_MATERIAL_REUSE\"," +
                    "\"lbs_before_colors\":" + counts["lbs_before"] + "," +
                    "\"dq_colors\":" + counts["dq"] + "," +
                    "\"lbs_after_colors\":" + counts["lbs_after"] + "," +
                    "\"owned_gpu_buffers_after_dispose\":" +
                    MobileDqPrototype.LiveOwnedGpuBuffers + "}");
                Assert.Greater(counts["lbs_before"], 12);
                Assert.Greater(counts["dq"], 12);
                Assert.Greater(counts["lbs_after"], 12);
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
                UnityEngine.Object.Destroy(parent);
                UnityEngine.Object.Destroy(cameraObject);
                UnityEngine.Object.Destroy(lightObject);
            }
            yield return null;
        }

        private static MobileMeshSource[] LoadSources(MobileGeometryPackage geometry)
        {
            var sources = new MobileMeshSource[25];
            for (int index = 0; index < sources.Length; index++)
                sources[index] = MobileMeshSourceReader.Load(geometry, index);
            return sources;
        }

        private static int Capture(Camera camera, RenderTexture target,
            Texture2D pixels, string path)
        {
            RenderTexture? prior = RenderTexture.active;
            try
            {
                camera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                pixels.Apply(false, false);
                byte[] png = pixels.EncodeToPNG();
                WriteNew(path, png);
                var colors = new HashSet<int>();
                foreach (Color32 color in pixels.GetPixels32())
                    colors.Add(color.r * 65536 + color.g * 256 + color.b);
                return colors.Count;
            }
            finally { RenderTexture.active = prior; }
        }

        private static void WriteNew(string path, string text) =>
            WriteNew(path, new System.Text.UTF8Encoding(false, true).GetBytes(text + "\n"));

        private static void WriteNew(string path, byte[] bytes)
        {
            using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            file.Write(bytes, 0, bytes.Length);
            file.Flush(true);
        }

        private static string RequiredPackageRoot()
        {
            string? value = Environment.GetEnvironmentVariable("DV_IMPULSE_MOBILE_PACKAGE_ROOT");
            if (string.IsNullOrWhiteSpace(value) || !Path.IsPathFullyQualified(value))
                throw new IOException("Exact absolute package root required.");
            return Path.GetFullPath(value);
        }

        private static string RequiredOwnedOutput()
        {
            string? value = Environment.GetEnvironmentVariable("DV_IMPULSE_POST_QA_RENDER_OUTPUT_ROOT");
            if (string.IsNullOrWhiteSpace(value) || !Path.IsPathFullyQualified(value))
                throw new IOException("Exact absolute post-QA output required.");
            string path = Path.GetFullPath(value);
            string repo = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            string parent = Path.Combine(repo, "builds", "DV-IMPULSE-MOBILE001-UNITY",
                "runtime03", "post-qa");
            if (!path.StartsWith(parent + Path.DirectorySeparatorChar,
                    StringComparison.OrdinalIgnoreCase))
                throw new IOException("Post-QA output escaped the owned root.");
            return path;
        }
    }
}
