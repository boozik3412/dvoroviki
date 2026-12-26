#nullable enable
using System;
using System.Collections;
using System.Diagnostics;
using System.Runtime.ExceptionServices;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Dvoroviki.ImpulseRuntime
{
    /// <summary>One owned, on-demand static 3D render into the existing G3 UI slot.</summary>
    [RequireComponent(typeof(RectTransform), typeof(RawImage))]
    public sealed class ImpulseNeutralPreviewBridge : MonoBehaviour
    {
        private const int PreviewLayer = 30; // Only the owned clone uses this bit; no layer settings change.
        private const int MaximumTargetDimension = 640;
        private static readonly Vector3 StageOrigin = new Vector3(5000f, 5000f, 5000f);

        private ImpulseNeutralBinding? binding;
        private Home33PreviewBridge? idle;
        public Home33PreviewBridge? IdlePreview => idle;
        private RawImage? image;
        private GameObject? rig;
        private Camera? previewCamera;
        private RenderTexture? target;
        private Coroutine? capture;
        private bool ready;
        private bool fullBodyFraming;
        private bool retryRequired;
#if UNITY_EDITOR
        private bool injectRenderFailureOnce;
        // Editor diagnostics only; preserve the exact cause across release/retry for the test receipt.
        public string LastFailureDetailsForTests { get; private set; } = string.Empty;
#endif

        public event Action? ReadyChanged;
        public bool IsReady => idle != null && idle.IsReady || ready && target != null && target.IsCreated();
        public bool HasOwnedRig => rig != null || idle != null && idle.HasOwnedRig;
        public string PresentationMode => idle != null && idle.IsReady ? "animated_home33_calm_b" : fullBodyFraming ? "static_neutral_fullbody" : "static_neutral_portrait"; // Same static asset; never an idle claim.
        public bool HasOwnedCamera => previewCamera != null || idle != null && idle.HasOwnedCamera;
        public bool HasOwnedTarget => target != null || idle != null && idle.HasOwnedTarget;
        public bool RequiresExplicitRetry => retryRequired || idle != null && idle.RequiresExplicitRetry;
        private string staticFailureCode = string.Empty;
        public string FailureCode => idle != null && idle.RequiresExplicitRetry ? idle.FailureCode : staticFailureCode;
        public double LastPrepareMilliseconds { get; private set; }
        public double LastRenderCallMilliseconds { get; private set; }
        private long staticTriangleCount;
        public long LastModelTriangleCount => idle != null && idle.IsReady ? idle.TriangleCount : staticTriangleCount;

        public void BindIdle(Home33IdleBinding? value)
        {
            if (value == null || idle != null && idle.Binding == value) return; // Idempotent binding preserves a held reduced-motion frame.
            ReleaseOwned();
            if (idle == null)
            {
                idle = gameObject.AddComponent<Home33PreviewBridge>();
                idle.ReadyChanged += ForwardIdleReady;
            }
            idle.Bind(value);
        }
        public void ConfigureIdlePlayback(bool allowed, bool reduced) => idle?.ConfigurePlayback(allowed, reduced);
        private void ForwardIdleReady()
        {
#if UNITY_EDITOR
            if (idle != null && idle.RequiresExplicitRetry) LastFailureDetailsForTests = idle.FailureDetails;
#endif
            ReadyChanged?.Invoke();
        }

        private void Awake()
        {
            image = GetComponent<RawImage>();
            image.raycastTarget = false;
            image.enabled = false;
            image.color = Color.white;
        }

        /// <summary>View-only framing selection. Keeps the same static mesh/materials and explicit retry policy.</summary>
        public void ConfigureFullBodyFraming(bool enabled)
        {
            if (fullBodyFraming == enabled) return;
            fullBodyFraming = enabled;
            ReleaseOwned(); // Next existing Show prepares the same accepted source with the new frame.
            // Do not clear retryRequired: a framing change is not permission to retry a failed render.
        }

        public void Bind(ImpulseNeutralBinding? value)
        {
            if (binding == value) return;
            binding = value;
            retryRequired = false;
#if UNITY_EDITOR
            injectRenderFailureOnce = false;
#endif
            HideAndRelease();
            staticFailureCode = string.Empty;
        }

#if UNITY_EDITOR
        public void InjectRenderFailureOnceForTests() => injectRenderFailureOnce = true;
#endif

        /// <summary>Only an explicit user/test action may retry a failed owned render.</summary>
        public bool RetryFailedPreview()
        {
            if (idle != null && idle.RequiresExplicitRetry)
            {
                ReleaseOwned();
                return idle.Retry();
            }
            if (!retryRequired) return false;
            retryRequired = false;
            staticFailureCode = string.Empty;
            return Show(true);
        }

        /// <summary>Returns true only after this bridge has rendered a frame.</summary>
        public bool Show(bool shouldShow)
        {
            if (!shouldShow)
            {
                if (idle != null && Application.isPlaying)
                {
                    idle.Show(false);
                    ReleaseOwned();
                    // Keep this lightweight component active so its bounded hidden-cache timer runs.
                    // Parent disable/profile switch still uses the explicit hard-release boundary.
                    return false;
                }
                HideAndRelease(); return false;
            }
            if (idle != null && !idle.RequiresExplicitRetry && Application.isPlaying)
                return idle.Show(true);
            if (retryRequired) return false;
            if (!Application.isPlaying) { staticFailureCode = "play_mode_required"; return false; }
            string reason = string.Empty;
            if (binding == null || !binding.TryValidate(out reason))
            {
                staticFailureCode = binding == null ? "binding_missing" : reason;
                HideAndRelease();
                return false;
            }
            if (!TryTargetSize(out int width, out int height))
            {
                staticFailureCode = "slot_rect_invalid";
                HideAndRelease();
                return false;
            }
            if (!gameObject.activeSelf) gameObject.SetActive(true);
            if (target != null && (target.width != width || target.height != height))
                ReleaseOwned();
            if (target == null && !Prepare(width, height))
            {
                HideAndRelease();
                return false;
            }
            return IsReady;
        }

        public void NotifyRectChanged()
        {
            if (target == null) return;
            if (!TryTargetSize(out int width, out int height) ||
                target.width != width || target.height != height)
                ReleaseOwned();
        }

        public void HideAndRelease()
        {
            idle?.Release(); // Profile/owner changes never retain a previous viewer generation.
            ReleaseOwned();
            if (gameObject.activeSelf) gameObject.SetActive(false);
        }

        private bool Prepare(int width, int height)
        {
            long started = Stopwatch.GetTimestamp();
            try
            {
                rig = new GameObject("OwnedImpulseNeutralPreviewRig");
                Scene scene = gameObject.scene;
                if (scene.IsValid() && scene.isLoaded && rig.scene != scene)
                    SceneManager.MoveGameObjectToScene(rig, scene);
                rig.transform.position = StageOrigin;
                GameObject model = Instantiate(binding!.NeutralPrefab!, rig.transform, false);
                model.name = "OwnedNeutralBodyAndHair";
                model.SetActive(true);
                SetLayer(model.transform);
                ValidateMaterials(model);
                MeshRenderer[] renderers = model.GetComponentsInChildren<MeshRenderer>(true);
                if (renderers.Length == 0) throw new InvalidOperationException("No static renderer.");
                long triangles = 0;
                foreach (MeshRenderer renderer in renderers)
                {
                    Mesh? mesh = renderer.GetComponent<MeshFilter>()?.sharedMesh;
                    if (mesh == null) throw new InvalidOperationException("Preview mesh missing.");
                    for (int submesh = 0; submesh < mesh.subMeshCount; submesh++)
                        triangles = checked(triangles + (long)(mesh.GetIndexCount(submesh) / 3));
                }
                Bounds bounds = renderers[0].bounds;
                for (int index = 1; index < renderers.Length; index++)
                    bounds.Encapsulate(renderers[index].bounds);
                // Home29 requests the actual complete static model. Historical portrait consumers keep their frame.
                if (!fullBodyFraming) bounds = PortraitBounds(model, bounds);
                if (!Finite(bounds.center) || !Finite(bounds.size) || bounds.size.sqrMagnitude < 0.0001f)
                    throw new InvalidOperationException("Neutral bounds are invalid.");

                target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32)
                {
                    name = "OwnedImpulseNeutralTarget",
                    antiAliasing = 1,
                    useMipMap = false,
                    autoGenerateMips = false,
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp
                };
                if (!target.Create()) throw new InvalidOperationException("Render target unavailable.");
                var cameraObject = new GameObject("OwnedImpulseNeutralCamera", typeof(Camera));
                cameraObject.transform.SetParent(rig.transform, false);
                previewCamera = cameraObject.GetComponent<Camera>();
                previewCamera.enabled = false;
                previewCamera.cullingMask = 1 << PreviewLayer;
                previewCamera.clearFlags = CameraClearFlags.SolidColor;
                previewCamera.backgroundColor = new Color(0f, 0f, 0f, 0f);
                previewCamera.allowHDR = false;
                previewCamera.allowMSAA = false;
                previewCamera.orthographic = true;
                previewCamera.aspect = width / (float)height;
                float distance = bounds.extents.magnitude + 3f;
                previewCamera.nearClipPlane = 0.01f;
                previewCamera.farClipPlane = distance + bounds.extents.magnitude + 3f;
                Vector3 viewDirection = binding.ViewDirection.normalized;
                previewCamera.transform.position = bounds.center + viewDirection * distance;
                previewCamera.transform.LookAt(bounds.center, Vector3.up);
                // Fit the actual world AABB in camera-space width and height.
                // A bounding sphere overcounts depth on this narrow portrait slot.
                Vector3 extents = bounds.extents;
                Vector3 right = previewCamera.transform.right;
                Vector3 up = previewCamera.transform.up;
                float halfWidth = Mathf.Abs(right.x) * extents.x +
                    Mathf.Abs(right.y) * extents.y + Mathf.Abs(right.z) * extents.z;
                float halfHeight = Mathf.Abs(up.x) * extents.x +
                    Mathf.Abs(up.y) * extents.y + Mathf.Abs(up.z) * extents.z;
                previewCamera.orthographicSize = Mathf.Max(0.1f,
                    Mathf.Max(halfHeight, halfWidth / previewCamera.aspect) * 1.12f);
                previewCamera.targetTexture = target;

                var lightObject = new GameObject("OwnedImpulseNeutralLight", typeof(Light));
                lightObject.transform.SetParent(rig.transform, false);
                // Directional lights shine along transform.forward. Aim the owned
                // key from the camera side toward the face, slightly from above.
                Vector3 keyTravel = (-viewDirection + Vector3.down * 0.45f +
                    right * 0.2f).normalized;
                lightObject.transform.rotation = Quaternion.LookRotation(keyTravel, Vector3.up);
                Light light = lightObject.GetComponent<Light>();
                light.type = LightType.Directional;
                light.color = Color.white;
                light.intensity = 1f;
                light.cullingMask = 1 << PreviewLayer;
                var previewProperties = new MaterialPropertyBlock();
                foreach (MeshRenderer renderer in renderers)
                {
                    renderer.GetPropertyBlock(previewProperties);
                    previewProperties.SetFloat("_PreviewLightingEnabled", 1f);
                    previewProperties.SetVector("_PreviewKeyDirection", new Vector4(
                        -keyTravel.x, -keyTravel.y, -keyTravel.z, 0f));
                    previewProperties.SetColor("_PreviewKeyColor", Color.white);
                    previewProperties.SetFloat("_PreviewAmbient", 0.28f); // Match the existing composite material, avoid washed-out fill.
                    renderer.SetPropertyBlock(previewProperties);
                }

                ready = false;
                image!.texture = null;
                image.enabled = false;
                staticTriangleCount = triangles;
                LastPrepareMilliseconds = (Stopwatch.GetTimestamp() - started) *
                    1000d / Stopwatch.Frequency;
                capture = StartCoroutine(CaptureOnce());
                staticFailureCode = string.Empty;
                return true;
            }
            catch (OutOfMemoryException error)
            {
#if UNITY_EDITOR
                LastFailureDetailsForTests = error.ToString();
#endif
                staticFailureCode = "preview_prepare_oom";
                retryRequired = true;
                ReleaseOwned();
                ReadyChanged?.Invoke();
                throw;
            }
            catch (Exception error)
            {
#if UNITY_EDITOR
                LastFailureDetailsForTests = error.ToString();
#endif
                staticFailureCode = "preview_prepare_exception";
                retryRequired = true;
                ReleaseOwned();
                ReadyChanged?.Invoke();
                return false;
            }
        }

        private IEnumerator CaptureOnce()
        {
            // Render the one owned frame explicitly after layout has settled.
            // WaitForEndOfFrame is not evoked by Unity Test Runner in batchmode.
            yield return null;
            if (previewCamera == null) { capture = null; yield break; }
            Exception? failure = RenderAndPublish();
            capture = null;
            if (failure != null)
            {
#if UNITY_EDITOR
                LastFailureDetailsForTests = failure.ToString();
#endif
                staticFailureCode = failure is OutOfMemoryException ?
                    "preview_render_oom" : "preview_render_exception";
                retryRequired = true;
                ReleaseOwned();
                ReadyChanged?.Invoke();
                if (failure is OutOfMemoryException)
                    ExceptionDispatchInfo.Capture(failure).Throw();
                yield break;
            }
            ReadyChanged?.Invoke();
        }

        private Exception? RenderAndPublish()
        {
            try
            {
#if UNITY_EDITOR
                if (injectRenderFailureOnce)
                {
                    injectRenderFailureOnce = false;
                    throw new InvalidOperationException("Injected B1 hero render fault.");
                }
#endif
                long started = Stopwatch.GetTimestamp();
                previewCamera!.Render();
                LastRenderCallMilliseconds = (Stopwatch.GetTimestamp() - started) *
                    1000d / Stopwatch.Frequency;
                if (previewCamera == null || target == null || !target.IsCreated())
                    throw new InvalidOperationException("Owned preview frame is unavailable.");
                image!.texture = target;
                image.enabled = true;
                ready = true;
                return null;
            }
            catch (Exception error) { return error; }
        }

        private bool TryTargetSize(out int width, out int height)
        {
            Rect rect = ((RectTransform)transform).rect;
            width = 0; height = 0;
            if (rect.width < 8f || rect.height < 8f ||
                float.IsNaN(rect.width) || float.IsNaN(rect.height) ||
                float.IsInfinity(rect.width) || float.IsInfinity(rect.height)) return false;
            float scale = Mathf.Min(1f, MaximumTargetDimension / Mathf.Max(rect.width, rect.height));
            width = Mathf.Clamp(Mathf.RoundToInt(rect.width * scale), 8, MaximumTargetDimension);
            height = Mathf.Clamp(Mathf.RoundToInt(rect.height * scale), 8, MaximumTargetDimension);
            return true;
        }

        private void ValidateMaterials(GameObject model)
        {
            foreach (MeshRenderer renderer in model.GetComponentsInChildren<MeshRenderer>(true))
                foreach (Material material in renderer.sharedMaterials)
                {
                    if (material == null || material.shader == null || !material.shader.isSupported)
                        throw new InvalidOperationException("Existing portrait material shader unavailable.");
                    if (material.HasProperty("_UseBaseMap") && material.GetFloat("_UseBaseMap") > .5f &&
                        (!material.HasProperty("_BaseMap") || material.GetTexture("_BaseMap") == null))
                        throw new InvalidOperationException("Existing portrait albedo missing; use the retained fallback.");
                }
        }
        private static Bounds PortraitBounds(GameObject model, Bounds fullBody)
        {
            Transform head = model.transform.Find("Head");
            if (head == null) throw new InvalidOperationException("Existing head reference missing.");
            MeshRenderer[] parts = head.GetComponentsInChildren<MeshRenderer>(true);
            if (parts.Length == 0) throw new InvalidOperationException("Existing head renderers missing.");
            Bounds portrait = parts[0].bounds;
            foreach (MeshRenderer part in parts) portrait.Encapsulate(part.bounds);
            // Existing eyes/oral/hair bounds supply the portrait; body mesh/UV/weights stay byte-identical.
            float headHeight = portrait.size.y;
            if (headHeight <= .01f || headHeight > fullBody.size.y)
                throw new InvalidOperationException("Portrait bounds invalid.");
            portrait.Encapsulate(new Vector3(portrait.center.x, portrait.min.y - headHeight * .25f, portrait.center.z));
            return portrait;
        }

        private static void SetLayer(Transform root)
        {
            root.gameObject.layer = PreviewLayer;
            for (int index = 0; index < root.childCount; index++) SetLayer(root.GetChild(index));
        }

        private static bool Finite(Vector3 vector) =>
            !float.IsNaN(vector.x) && !float.IsInfinity(vector.x) &&
            !float.IsNaN(vector.y) && !float.IsInfinity(vector.y) &&
            !float.IsNaN(vector.z) && !float.IsInfinity(vector.z);

        private void ReleaseOwned()
        {
            if (capture != null) { StopCoroutine(capture); capture = null; }
            ready = false;
            if (image != null) { image.texture = null; image.enabled = false; }
            if (previewCamera != null)
            {
                previewCamera.enabled = false;
                previewCamera.targetTexture = null;
                previewCamera = null;
            }
            if (target != null)
            {
                target.Release();
                DestroyOwned(target);
                target = null;
            }
            if (rig != null)
            {
                rig.SetActive(false); // Destroy is deferred in PlayMode; never draw an old clone.
                DestroyOwned(rig);
                rig = null;
            }
        }

        private void OnDisable() => ReleaseOwned();
        private void OnDestroy() { if (idle != null) idle.ReadyChanged -= ForwardIdleReady; ReadyChanged = null; ReleaseOwned(); }

        private static void DestroyOwned(UnityEngine.Object item)
        {
            if (Application.isPlaying) Destroy(item);
            else DestroyImmediate(item);
        }
    }
}
