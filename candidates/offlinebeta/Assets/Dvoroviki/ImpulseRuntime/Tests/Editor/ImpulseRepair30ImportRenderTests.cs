#nullable enable
using System;
using System.Collections;
using System.IO;
using Dvoroviki.ImpulseRuntime.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Dvoroviki.ImpulseRuntime.Tests.Editor
{
    public sealed class ImpulseRepair30ImportRenderTests
    {
        [UnityTest]
        public IEnumerator ActualRepairedCanonicalImportFullBodyAndShading() => Run(false);
        [UnityTest]
        public IEnumerator ActualArmfix31CanonicalImportFullBodyAndShading() => Run(true);
        private IEnumerator Run(bool armfix31)
        {
            Assert.IsFalse(Application.isPlaying);
            string pin = EntryPin(armfix31);
            var entry = ImpulseNeutralSourceImporter.ReadRepair30Entry(pin, armfix31);
            ImpulseNeutralFullCornerProof.VerifyRepair30ExactPredicateCases();
            ImpulseNeutralFullCornerProof.VerifyRepair30ProximityCases();
            ImpulseNeutralSourceImporter.VerifyRepair30RendererInventoryCases();
            ImpulseNeutralBinding binding = ImpulseNeutralSourceImporter.ImportRepair30(entry, armfix31);
            Assert.IsTrue(binding.TryValidate(out string reason), reason);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();
            // Re-read exact entry after domain reload; no stale iterator Unity references.
            entry = ImpulseNeutralSourceImporter.ReadRepair30Entry(EntryPin(armfix31), armfix31);
            binding = AssetDatabase.LoadAssetAtPath<ImpulseNeutralBinding>(armfix31 ? ImpulseNeutralProductionPrefab.Armfix31BindingPath : ImpulseNeutralProductionPrefab.Repair30BindingPath);
            Assert.IsNotNull(binding);
            string directory = ImpulseNeutralSourceImporter.Repair30EvidenceDirectory(entry, armfix31);
            var node = new GameObject("Repair30OwnedFullBody", typeof(RectTransform), typeof(RawImage));
            ImpulseNeutralPreviewBridge bridge = node.AddComponent<ImpulseNeutralPreviewBridge>();
            try
            {
                node.GetComponent<RectTransform>().sizeDelta = new Vector2(412, 640);
                bridge.Bind(binding); bridge.ConfigureFullBodyFraming(true); bridge.Show(true);
                yield return null; yield return null; yield return null;
                Assert.IsTrue(bridge.IsReady, bridge.FailureCode + " " + bridge.LastFailureDetailsForTests);
                Assert.AreEqual("static_neutral_fullbody", bridge.PresentationMode);
                Assert.IsTrue(bridge.HasOwnedRig && bridge.HasOwnedCamera && bridge.HasOwnedTarget);
                var target = node.GetComponent<RawImage>().texture as RenderTexture;
                Assert.IsNotNull(target); WritePng(target!, Path.Combine(directory, "fullbody.png"));
                bridge.HideAndRelease(); yield return null;
                Assert.IsFalse(bridge.HasOwnedRig || bridge.HasOwnedCamera || bridge.HasOwnedTarget);
                CapturePatchViews(binding.NeutralPrefab!, entry, directory);
                Debug.Log((armfix31 ? "ARMFIX31" : "REPAIR30") + "_AFFECTED_IMPORT_RENDER_PASS canonical_revision=1 png=3; persisted_contact_gate=PASS_SCOPED; artistic acceptance remains separate");
            }
            finally { bridge.HideAndRelease(); UnityEngine.Object.Destroy(node); }
            yield return new ExitPlayMode();
        }
        private static string EntryPin(bool armfix31)
        {
            string[] args = Environment.GetCommandLineArgs(); string? pin = null;
            for (int i = 0; i < args.Length; i++) if (args[i] == (armfix31 ? "--armfix31-entry-sha256" : "--repair30-entry-sha256"))
            {
                if (pin != null || i + 1 >= args.Length) throw new InvalidDataException("Repair30 entry argument duplicated/missing.");
                pin = args[++i];
            }
            if (!ImpulseNeutralBinding.IsLowerSha256(pin)) throw new InvalidDataException("Fresh exact Repair30 entry SHA required.");
            return pin!;
        }
        // Same explicit RenderTexture/Camera.Render pattern as the existing production showcase.
        private static void CapturePatchViews(GameObject prefab, ImpulseNeutralSourceImporter.Repair30Entry entry, string directory)
        {
            GameObject model = UnityEngine.Object.Instantiate(prefab);
            var cameraObject = new GameObject("Repair30PatchCamera", typeof(Camera));
            Camera camera = cameraObject.GetComponent<Camera>();
            var target = new RenderTexture(entry.capture_width, entry.capture_height, 24, RenderTextureFormat.ARGB32);
            RenderTexture previous = RenderTexture.active;
            try
            {
                foreach (Transform item in model.GetComponentsInChildren<Transform>(true)) item.gameObject.layer = 30;
                camera.enabled = false; camera.cullingMask = 1 << 30;
                camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = Color.clear;
                camera.orthographic = true; camera.aspect = entry.capture_width / (float)entry.capture_height;
                camera.nearClipPlane = .001f; camera.farClipPlane = 100;
                camera.targetTexture = target; Assert.IsTrue(target.Create());
                foreach (var view in entry.captures)
                {
                    Assert.IsTrue(view.distance > .01f && view.distance < 50 && view.orthographic_size > 0 && view.orthographic_size < 10);
                    Assert.IsTrue(Finite(view.center) && Finite(view.direction) && Finite(view.up));
                    Assert.Greater(view.direction.sqrMagnitude, .01f); Assert.Greater(Vector3.Cross(view.direction, view.up).sqrMagnitude, .001f);
                    camera.transform.position = view.center + view.direction.normalized * view.distance;
                    camera.transform.LookAt(view.center, view.up); camera.orthographicSize = view.orthographic_size;
                    Vector3 travel = (-view.direction.normalized + Vector3.down * .45f + camera.transform.right * .2f).normalized;
                    foreach (MeshRenderer renderer in model.GetComponentsInChildren<MeshRenderer>(true))
                    {
                        var props = new MaterialPropertyBlock(); renderer.GetPropertyBlock(props);
                        props.SetFloat("_PreviewLightingEnabled", 1); props.SetVector("_PreviewKeyDirection", -travel);
                        props.SetColor("_PreviewKeyColor", Color.white); props.SetFloat("_PreviewAmbient", .5f);
                        renderer.SetPropertyBlock(props);
                    }
                    camera.Render(); WritePng(target, Path.Combine(directory, view.name + ".png"));
                }
            }
            finally
            {
                RenderTexture.active = previous; camera.targetTexture = null; target.Release();
                UnityEngine.Object.Destroy(target); UnityEngine.Object.Destroy(cameraObject); UnityEngine.Object.Destroy(model);
            }
        }
        private static bool Finite(Vector3 v) => !float.IsNaN(v.x) && !float.IsNaN(v.y) && !float.IsNaN(v.z) &&
            !float.IsInfinity(v.x) && !float.IsInfinity(v.y) && !float.IsInfinity(v.z);
        private static void WritePng(RenderTexture target, string path)
        {
            RenderTexture previous = RenderTexture.active;
            var pixels = new Texture2D(target.width, target.height, TextureFormat.RGBA32, false);
            try
            {
                RenderTexture.active = target; pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0); pixels.Apply();
                Color32[] values = pixels.GetPixels32(); int visible = 0;
                foreach (Color32 pixel in values) if (pixel.a > 0 && (pixel.r > 0 || pixel.g > 0 || pixel.b > 0)) visible++;
                Assert.Greater(visible, values.Length / 100, "Actual render is empty or almost empty.");
                byte[] png = ImageConversion.EncodeToPNG(pixels);
                using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write)) { file.Write(png, 0, png.Length); file.Flush(true); }
            }
            finally { RenderTexture.active = previous; UnityEngine.Object.Destroy(pixels); }
        }
    }
}
