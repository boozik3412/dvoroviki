#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Dvoroviki.ImpulseMotion;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Dvoroviki.ImpulseMobile.Tests.PlayMode
{
    public sealed class MobileNeutralNormalCaptureTests
    {
        private const string ManifestPin =
            "a1f99b7fba255f17ccb0d1850a458f35a67b4e14a2176c97915d701457c6f4f3";
        private const string ReferencePin =
            "27099a36e42a9734b8cb042b92a27146c0d2911105b65d13e86737de46f39fa3";
        private const string CompressedSha =
            "a472403714b82e1dbe7e39c70963184eddde92b502d9267402cf4a194c01dfdb";
        private const string RawSha =
            "8286187e316faea5369c77abf41e99addd5f02d212cfc7aec29ecb2c62bfa8e2";
        private const string BaseSha =
            "24b8980fc956b7e977883f3fdcef8b41b503b312c11547c2e376f84cca76aec6";
        private const string TargetSha =
            "31266d3feb52a0490bb17e112b94d3d7674ba35ac95148231abd72eec5739ed4";

        [UnityTest]
        public IEnumerator NeutralPreNormalAlternativeGetsMatchedNativeTechnicalCaptures()
        {
            string package = RequiredAbsolute("DV_IMPULSE_MOBILE_PACKAGE_ROOT");
            string corrective = RequiredAbsolute("DV_IMPULSE_FIDELITY_CORRECTIVE_ROOT");
            string referencePath = RequiredAbsolute("DV_IMPULSE_MOTION_PRIMARY");
            string output = OwnedOutput();
            Assert.AreEqual(ManifestPin, Environment.GetEnvironmentVariable(
                "DV_IMPULSE_MOBILE_MANIFEST_SHA256"));
            Assert.AreEqual(ReferencePin, Environment.GetEnvironmentVariable(
                "DV_IMPULSE_MOTION_PRIMARY_SHA256"));
            Assert.IsFalse(Directory.Exists(output));
            MobilePosePackage poses = MobilePoseLoader.LoadInterchange(package, ManifestPin);
            using MobileGeometryPackage geometry = MobileGeometryReader.Open(package, ManifestPin);
            var sources = new MobileMeshSource[25];
            for (int index = 0; index < sources.Length; index++)
                sources[index] = MobileMeshSourceReader.Load(geometry, index);
            Vector3[] corrected = MobileNeutralNormalCorrection.LoadRigNormals(corrective,
                CompressedSha, RawSha, BaseSha, TargetSha, geometry, sources[0]);

            var baselineRoot = new GameObject("MOBILE001BaseNormals");
            var correctedRoot = new GameObject("MOBILE001EvaluatedPreNormals");
            var referenceRoot = new GameObject("MOBILE001NativeReference");
            var cameraObject = new GameObject("MOBILE001NormalMatchCamera", typeof(Camera));
            var lightObject = new GameObject("MOBILE001NormalMatchLight", typeof(Light));
            Material? material = null;
            RenderTexture? target = null;
            MobileSkinnedPrototype? baseline = null;
            MobileSkinnedPrototype? alternative = null;
            ImpulseMotionPreviewHost? native = null;
            try
            {
                Shader? shader = Shader.Find("Universal Render Pipeline/Lit");
                Assert.IsNotNull(shader, "The same technical URP Lit shader is required.");
                material = new Material(shader!);
                Color color = new Color(0.68f, 0.79f, 0.94f, 1f);
                if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
                else material.color = color;
                baseline = new MobileSkinnedPrototype(poses, sources, baselineRoot.transform, material);
                alternative = new MobileSkinnedPrototype(poses, sources,
                    correctedRoot.transform, material, corrected);
                for (int index = 1; index < 25; index++)
                {
                    baseline.Renderer(index).enabled = false;
                    alternative.Renderer(index).enabled = false;
                }
                native = new ImpulseMotionPreviewHost();
                Assert.IsTrue(native.TryAttach(referencePath,
                    new ImpulseMotionExpectedPin(ReferencePin), out ImpulseMotionError attachError),
                    "Native reference attach failed: " + attachError);
                var referenceRenderer = referenceRoot.AddComponent<MeshRenderer>();
                var referenceFilter = referenceRoot.AddComponent<MeshFilter>();
                referenceRenderer.sharedMaterial = material;
                referenceFilter.sharedMesh = native.CurrentMesh;
                referenceRoot.SetActive(false);
                baselineRoot.SetActive(false);
                correctedRoot.SetActive(false);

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
                float distance = Mathf.Max(3f, body.size.magnitude * 1.5f);
                Directory.CreateDirectory(output);
                var views = new List<string>();
                CaptureTriplet("full-001", 0, -1, 1.4f, new Vector3(0f, 0f, 1f),
                    baseline, alternative, native, baselineRoot, correctedRoot,
                    referenceRoot, referenceFilter, camera, target, body, distance, output, views);
                CaptureTriplet("head-front-024", 23, 24, 0.16f, new Vector3(0f, 0f, 1f),
                    baseline, alternative, native, baselineRoot, correctedRoot,
                    referenceRoot, referenceFilter, camera, target, body, distance, output, views);
                CaptureTriplet("head-front-058", 57, 24, 0.16f, new Vector3(0f, 0f, 1f),
                    baseline, alternative, native, baselineRoot, correctedRoot,
                    referenceRoot, referenceFilter, camera, target, body, distance, output, views);
                CaptureTriplet("head-profile-037", 36, 24, 0.17f, new Vector3(1f, 0f, 0f),
                    baseline, alternative, native, baselineRoot, correctedRoot,
                    referenceRoot, referenceFilter, camera, target, body, distance, output, views);
                CaptureTriplet("left-hand-041", 40, 30, 0.11f, new Vector3(0f, 0f, 1f),
                    baseline, alternative, native, baselineRoot, correctedRoot,
                    referenceRoot, referenceFilter, camera, target, body, distance, output, views);
                CaptureTriplet("right-hand-041", 40, 40, 0.11f, new Vector3(0f, 0f, 1f),
                    baseline, alternative, native, baselineRoot, correctedRoot,
                    referenceRoot, referenceFilter, camera, target, body, distance, output, views);
                WriteTextNew(Path.Combine(output, "capture-manifest.json"),
                    "{\"state\":\"SIX_NATIVE_BASE_DEFAULT_VS_NEUTRAL_PRE_TRIPLETS\"," +
                    "\"material\":\"same neutral URP Lit technical material\"," +
                    "\"other_24_meshes\":\"hidden for all three views\"," +
                    "\"normal_sidecar_sha256\":\"" + CompressedSha + "\"," +
                    "\"normal_stage\":\"evaluated pre-Armature, not native post-skin\"," +
                    "\"reference_sha256\":\"" + ReferencePin + "\"," +
                    "\"views\":[" + string.Join(",", views) + "]}");
            }
            finally
            {
                referenceRoot.SetActive(false);
                native?.Dispose();
                alternative?.Dispose();
                baseline?.Dispose();
                if (target != null)
                {
                    cameraObject.GetComponent<Camera>().targetTexture = null;
                    target.Release();
                    UnityEngine.Object.Destroy(target);
                }
                if (material != null) UnityEngine.Object.Destroy(material);
                UnityEngine.Object.Destroy(referenceRoot);
                UnityEngine.Object.Destroy(correctedRoot);
                UnityEngine.Object.Destroy(baselineRoot);
                UnityEngine.Object.Destroy(lightObject);
                UnityEngine.Object.Destroy(cameraObject);
            }
            yield return null;
        }

        private static void CaptureTriplet(string label, int ordinal, int bone,
            float sizeRatio, Vector3 direction, MobileSkinnedPrototype baseline,
            MobileSkinnedPrototype alternative, ImpulseMotionPreviewHost native,
            GameObject baselineRoot, GameObject correctedRoot, GameObject referenceRoot,
            MeshFilter referenceFilter, Camera camera, RenderTexture target, Bounds body,
            float distance, string output, List<string> views)
        {
            baseline.ApplyFrame(ordinal);
            alternative.ApplyFrame(ordinal);
            Vector3 center = bone < 0 ? body.center : baseline.Renderer(0).bones[bone].position;
            camera.orthographicSize = bone < 0 ?
                Mathf.Max(body.extents.y, body.extents.x) * sizeRatio :
                Mathf.Max(0.08f, body.size.y * sizeRatio);
            camera.transform.position = center + direction.normalized * distance;
            camera.transform.LookAt(center);
            Assert.IsTrue(native.TrySetTime((ordinal + 0.25d) / 30d,
                out ImpulseMotionError error), "Native frame failed: " + error);
            referenceFilter.sharedMesh = native.CurrentMesh;
            referenceRoot.SetActive(true);
            Capture(camera, target, Path.Combine(output, "ref-" + label + ".png"));
            referenceRoot.SetActive(false);
            baselineRoot.SetActive(true);
            Capture(camera, target, Path.Combine(output, "base-" + label + ".png"));
            baselineRoot.SetActive(false);
            correctedRoot.SetActive(true);
            Capture(camera, target, Path.Combine(output, "neutral-" + label + ".png"));
            correctedRoot.SetActive(false);
            views.Add("{\"label\":\"" + label + "\",\"frame\":" + (ordinal + 1) +
                ",\"bone\":" + bone + ",\"ortho_size\":" +
                camera.orthographicSize.ToString("R", CultureInfo.InvariantCulture) +
                ",\"reference_ordinal\":" + native.CurrentOrdinal + "}");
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
                Assert.Greater(colors.Count, 12);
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
                throw new IOException("Exact absolute input required: " + name);
            return Path.GetFullPath(value);
        }

        private static string OwnedOutput()
        {
            string output = RequiredAbsolute("DV_IMPULSE_MOBILE_RUNTIME02_OUTPUT_ROOT");
            string repo = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            string parent = Path.Combine(repo, "builds", "DV-IMPULSE-MOBILE001-UNITY", "runtime02");
            if (!output.StartsWith(parent + Path.DirectorySeparatorChar,
                    StringComparison.OrdinalIgnoreCase))
                throw new IOException("Runtime02 output escaped the owned root.");
            return output;
        }
    }
}
