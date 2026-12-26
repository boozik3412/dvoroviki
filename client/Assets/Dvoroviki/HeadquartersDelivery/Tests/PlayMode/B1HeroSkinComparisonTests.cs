#nullable enable
#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Dvoroviki.ImpulseRuntime;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace Dvoroviki.HeadquartersDelivery.Tests.PlayMode
{
    public sealed class B1HeroSkinComparisonTests
    {
        private const string BeforeBindingPath =
            "Assets/Dvoroviki/ImpulseRuntime/Art/Derived/Impulse_Neutral_Binding.asset";
        private const string AfterBindingPath =
            "Assets/Dvoroviki/HeadquartersDelivery/HeroContent/B1HeroBinding.asset";
        private static readonly Vector3 Stage = new Vector3(4000f, 4000f, 4000f);

        [UnityTest]
        public IEnumerator MatchedStaticCameraShowsChosenSkinWithoutGeometryOrHairSwap()
        {
            string output = RequiredOutput();
            Assert.IsFalse(Directory.Exists(output));
            ImpulseNeutralBinding before =
                AssetDatabase.LoadAssetAtPath<ImpulseNeutralBinding>(BeforeBindingPath) ??
                throw new InvalidDataException("Accepted before binding is missing.");
            ImpulseNeutralBinding after =
                AssetDatabase.LoadAssetAtPath<ImpulseNeutralBinding>(AfterBindingPath) ??
                throw new InvalidDataException("Installed skin2 binding is missing.");
            Assert.IsTrue(before.TryValidate(out string beforeReason), beforeReason);
            Assert.IsTrue(after.TryValidate(out string afterReason), afterReason);
            AssertSameMeshesAndNonSkinMaterials(before.NeutralPrefab!, after.NeutralPrefab!);
            Directory.CreateDirectory(output);

            var cameras = new[]
            {
                new View("full", new Vector3(.0014f, .4998f, 3f),
                    new Vector3(.0014f, .4998f, 0f), .70f),
                new View("face", new Vector3(.008f, .806f, 3f),
                    new Vector3(.008f, .806f, 0f), .23f),
                new View("left-hand", new Vector3(-.42f, .76f, 3f),
                    new Vector3(-.42f, .76f, 0f), .13f),
                new View("left-hand-angle2", new Vector3(-2.8f, 1.0f, .9f),
                    new Vector3(-.42f, .76f, 0f), .13f),
                new View("right-hand", new Vector3(.42f, .76f, 3f),
                    new Vector3(.42f, .76f, 0f), .13f),
                new View("right-hand-angle2", new Vector3(2.8f, 1.0f, .9f),
                    new Vector3(.42f, .76f, 0f), .13f)
            };
            var beforePixels = new Dictionary<string, Color32[]>();
            GameObject? beforeClone = null;
            GameObject? afterClone = null;
            try
            {
                beforeClone = CreateOwnedClone(before.NeutralPrefab!);
                foreach (View camera in cameras)
                    beforePixels.Add(camera.Name, Capture(beforeClone, camera,
                        Path.Combine(output, camera.Name + "-before.png")));
                beforeClone.SetActive(false);
                UnityEngine.Object.Destroy(beforeClone);
                beforeClone = null;
                yield return null;

                afterClone = CreateOwnedClone(after.NeutralPrefab!);
                var comparison = new Dictionary<string, int>();
                foreach (View camera in cameras)
                {
                    Color32[] current = Capture(afterClone, camera,
                        Path.Combine(output, camera.Name + "-skin2.png"));
                    Color32[] old = beforePixels[camera.Name];
                    Assert.AreEqual(old.Length, current.Length);
                    int changed = 0;
                    for (int index = 0; index < old.Length; index++)
                        if (old[index].r != current[index].r || old[index].g != current[index].g ||
                            old[index].b != current[index].b) changed++;
                    comparison.Add(camera.Name, changed);
                }
                Assert.Greater(comparison["face"], 0,
                    "The chosen skin direction must cause an actual face pixel change.");
                WriteNew(Path.Combine(output, "comparison.json"),
                    "{\"state\":\"SAME_GEOMETRY_CAMERA_LIGHT_STATIC_MATERIAL_COMPARISON\"," +
                    "\"stage_origin\":[4000,4000,4000]," +
                    "\"camera_offsets\":{\"full\":[0.0014,0.4998,3]," +
                    "\"face\":[0.008,0.806,3]," +
                    "\"left-hand\":[-0.42,0.76,3]," +
                    "\"left-hand-angle2\":[-2.8,1.0,0.9]," +
                    "\"right-hand\":[0.42,0.76,3]," +
                    "\"right-hand-angle2\":[2.8,1.0,0.9]}," +
                    "\"focus_offsets\":{\"full\":[0.0014,0.4998,0]," +
                    "\"face\":[0.008,0.806,0]," +
                    "\"left-hand\":[-0.42,0.76,0]," +
                    "\"left-hand-angle2\":[-0.42,0.76,0]," +
                    "\"right-hand\":[0.42,0.76,0]," +
                    "\"right-hand-angle2\":[0.42,0.76,0]}," +
                    "\"orthographic_half_heights\":[0.70,0.23,0.13,0.13,0.13,0.13]," +
                    "\"full_changed_pixels\":" + comparison["full"] + "," +
                    "\"preview_key_direction\":[0.2,0.5,1],\"preview_ambient\":0.5," +
                    "\"face_changed_pixels\":" + comparison["face"] + "," +
                    "\"left_hand_changed_pixels\":" + comparison["left-hand"] + "," +
                    "\"left_hand_angle2_changed_pixels\":" +
                        comparison["left-hand-angle2"] + "," +
                    "\"right_hand_changed_pixels\":" + comparison["right-hand"] + "," +
                    "\"right_hand_angle2_changed_pixels\":" +
                        comparison["right-hand-angle2"] + "," +
                    "\"canvas_pixels\":262144,\"art_approved\":false}");
            }
            finally
            {
                if (beforeClone != null) { beforeClone.SetActive(false); UnityEngine.Object.Destroy(beforeClone); }
                if (afterClone != null) { afterClone.SetActive(false); UnityEngine.Object.Destroy(afterClone); }
            }
            yield return null;
        }

        private static void AssertSameMeshesAndNonSkinMaterials(GameObject before, GameObject after)
        {
            MeshRenderer[] old = before.GetComponentsInChildren<MeshRenderer>(true);
            MeshRenderer[] next = after.GetComponentsInChildren<MeshRenderer>(true);
            Assert.AreEqual(26, old.Length);
            Assert.AreEqual(old.Length, next.Length);
            var mapped = next.ToDictionary(renderer => renderer.name, StringComparer.Ordinal);
            int skinChanges = 0;
            foreach (MeshRenderer prior in old)
            {
                Assert.IsTrue(mapped.TryGetValue(prior.name, out MeshRenderer current));
                MeshRenderer owned = current ??
                    throw new InvalidDataException("Matched hero mesh is missing.");
                Assert.AreSame(prior.GetComponent<MeshFilter>().sharedMesh,
                    owned.GetComponent<MeshFilter>().sharedMesh);
                Assert.AreEqual(prior.transform.localPosition, owned.transform.localPosition);
                Assert.AreEqual(prior.transform.localRotation, owned.transform.localRotation);
                Assert.AreEqual(prior.transform.localScale, owned.transform.localScale);
                Material[] oldSlots = prior.sharedMaterials;
                Material[] newSlots = owned.sharedMaterials;
                Assert.AreEqual(oldSlots.Length, newSlots.Length);
                for (int index = 0; index < oldSlots.Length; index++)
                {
                    if (oldSlots[index] == newSlots[index]) continue;
                    Assert.AreEqual("Neutral_Impulse_Base", prior.name);
                    Assert.AreEqual(0, index);
                    StringAssert.Contains("Skin_And_Neutral_Underlayer", oldSlots[index].name);
                    Assert.AreEqual("B1_Impulse_Skin2_Composite", newSlots[index].name);
                    skinChanges++;
                }
            }
            Assert.AreEqual(1, skinChanges,
                "EyeSurface and every other shared source material must remain untouched.");
        }

        private static GameObject CreateOwnedClone(GameObject source)
        {
            GameObject clone = UnityEngine.Object.Instantiate(source);
            clone.name = "B1HeroComparisonClone";
            clone.transform.position = Stage;
            clone.SetActive(true);
            SetLayer(clone.transform);
            var block = new MaterialPropertyBlock();
            foreach (MeshRenderer renderer in clone.GetComponentsInChildren<MeshRenderer>(true))
            {
                renderer.GetPropertyBlock(block);
                block.SetFloat("_PreviewLightingEnabled", 1f);
                block.SetVector("_PreviewKeyDirection", new Vector4(.2f, .5f, 1f, 0f).normalized);
                block.SetColor("_PreviewKeyColor", Color.white);
                block.SetFloat("_PreviewAmbient", .5f);
                renderer.SetPropertyBlock(block);
            }
            return clone;
        }

        private static void SetLayer(Transform root)
        {
            root.gameObject.layer = 30;
            for (int index = 0; index < root.childCount; index++) SetLayer(root.GetChild(index));
        }

        private static Color32[] Capture(GameObject model, View view, string path)
        {
            if (!model.activeInHierarchy || model.transform.position != Stage)
                throw new InvalidOperationException("Matched hero clone is not on its owned stage.");
            var cameraObject = new GameObject("B1HeroMatchedCamera", typeof(Camera));
            Camera camera = cameraObject.GetComponent<Camera>();
            var target = new RenderTexture(512, 512, 24, RenderTextureFormat.ARGB32);
            Texture2D? pixels = null;
            RenderTexture? prior = RenderTexture.active;
            try
            {
                camera.enabled = false;
                camera.cullingMask = 1 << 30;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(.02f, .04f, .06f);
                camera.allowHDR = false;
                camera.allowMSAA = false;
                camera.orthographic = true;
                camera.orthographicSize = view.HalfHeight;
                camera.nearClipPlane = .01f;
                camera.farClipPlane = 20f;
                camera.transform.position = Stage + view.CameraOffset;
                camera.transform.LookAt(Stage + view.FocusOffset, Vector3.up);
                camera.targetTexture = target;
                Assert.IsTrue(target.Create());
                camera.Render();
                RenderTexture.active = target;
                pixels = new Texture2D(512, 512, TextureFormat.RGB24, false);
                pixels.ReadPixels(new Rect(0, 0, 512, 512), 0, 0);
                pixels.Apply(false, false);
                Color32[] colors = pixels.GetPixels32();
                var unique = new HashSet<int>();
                foreach (Color32 color in colors)
                    unique.Add(color.r * 65536 + color.g * 256 + color.b);
                WriteNew(path, pixels.EncodeToPNG());
                Assert.Greater(unique.Count, 12);
                return colors;
            }
            finally
            {
                RenderTexture.active = prior;
                camera.targetTexture = null;
                target.Release();
                UnityEngine.Object.Destroy(target);
                UnityEngine.Object.Destroy(cameraObject);
                if (pixels != null) UnityEngine.Object.Destroy(pixels);
            }
        }

        private static string RequiredOutput()
        {
            string? requested = Environment.GetEnvironmentVariable("DV_B1_HERO001_COMPARISON_ROOT");
            string project = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            string expected = Path.Combine(project, "builds", "DV-B1-HERO001", "runtime",
                "skin-comparison-attempt01");
            if (string.IsNullOrWhiteSpace(requested) || !Path.IsPathFullyQualified(requested) ||
                !string.Equals(Path.GetFullPath(requested), expected,
                    StringComparison.OrdinalIgnoreCase))
                throw new IOException("Exact B1 hero comparison output required.");
            return expected;
        }

        private static void WriteNew(string path, string value) =>
            WriteNew(path, new System.Text.UTF8Encoding(false, true).GetBytes(value + "\n"));

        private static void WriteNew(string path, byte[] bytes)
        {
            using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            file.Write(bytes, 0, bytes.Length);
            file.Flush(true);
        }

        private readonly struct View
        {
            public View(string name, Vector3 cameraOffset, Vector3 focusOffset, float halfHeight)
            { Name = name; CameraOffset = cameraOffset; FocusOffset = focusOffset;
                HalfHeight = halfHeight; }
            public string Name { get; }
            public Vector3 CameraOffset { get; }
            public Vector3 FocusOffset { get; }
            public float HalfHeight { get; }
        }
    }
}
#endif
